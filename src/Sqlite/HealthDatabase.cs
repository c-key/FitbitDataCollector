using HealthDataCollector.Core.Domain;
using Microsoft.Data.Sqlite;

namespace HealthDataCollector.Sqlite;

/// <summary>Öffnet Verbindungen, legt das Schema an und hält die Messreihen mit dem Katalog gleich.</summary>
public sealed class HealthDatabase : IDisposable
{
    // Jeder Eintrag hebt PRAGMA user_version um eins. Bestehende Einträge nie ändern, nur neue anhängen.
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE metric (
            id          INTEGER PRIMARY KEY,
            key         TEXT NOT NULL UNIQUE,
            data_type   TEXT NOT NULL,
            label       TEXT NOT NULL,
            unit        TEXT NOT NULL,
            aggregation TEXT NOT NULL CHECK (aggregation IN ('Average', 'Sum')),
            group_name  TEXT NOT NULL
        ) STRICT;

        -- local_ts: Sekunden seit 1970 in Ortszeit, UTC = local_ts - offset_min * 60.
        -- seq unterscheidet Punkte derselben Sekunde, z. B. zwei Lebensmittel einer Mahlzeit.
        CREATE TABLE sample (
            metric_id  INTEGER NOT NULL REFERENCES metric (id),
            local_ts   INTEGER NOT NULL,
            seq        INTEGER NOT NULL,
            offset_min INTEGER NOT NULL,
            value      REAL NOT NULL,
            PRIMARY KEY (metric_id, local_ts, seq)
        ) STRICT, WITHOUT ROWID;

        CREATE TABLE daily (
            metric_id INTEGER NOT NULL REFERENCES metric (id),
            day       TEXT NOT NULL,
            n         INTEGER NOT NULL,
            min       REAL NOT NULL,
            max       REAL NOT NULL,
            avg       REAL NOT NULL,
            sum       REAL NOT NULL,
            PRIMARY KEY (metric_id, day)
        ) STRICT, WITHOUT ROWID;

        CREATE TABLE record (
            id          INTEGER PRIMARY KEY,
            data_type   TEXT NOT NULL,
            day         TEXT NOT NULL,
            name        TEXT,
            local_start INTEGER NOT NULL,
            local_end   INTEGER NOT NULL,
            offset_min  INTEGER NOT NULL,
            has_track   INTEGER NOT NULL,
            json        TEXT NOT NULL
        ) STRICT;
        CREATE INDEX record_type_day ON record (data_type, day);

        CREATE TABLE track (
            exercise_name TEXT PRIMARY KEY,
            tcx           TEXT
        ) STRICT, WITHOUT ROWID;

        CREATE TABLE sync_state (
            data_type    TEXT PRIMARY KEY,
            from_day     TEXT,
            until_day    TEXT,
            last_success TEXT,
            last_error   TEXT
        ) STRICT, WITHOUT ROWID;

        CREATE VIEW v_sample AS
        SELECT m.key AS metric, m.unit,
               datetime(s.local_ts, 'unixepoch') AS local_time,
               datetime(s.local_ts - s.offset_min * 60, 'unixepoch') AS utc_time,
               s.value
        FROM sample s JOIN metric m ON m.id = s.metric_id;

        CREATE VIEW v_daily AS
        SELECT m.key AS metric, m.unit, d.day,
               CASE m.aggregation WHEN 'Sum' THEN d.sum ELSE d.avg END AS value,
               d.min, d.max, d.n
        FROM daily d JOIN metric m ON m.id = d.metric_id;
        """,

        // Vorverdichtet für Diagramme über Tage und Wochen: Der Puls kommt im Sekundentakt, ein Monat hat 2,6 Mio. Werte.
        """
        CREATE TABLE five_minutes (
            metric_id INTEGER NOT NULL REFERENCES metric (id),
            local_ts  INTEGER NOT NULL,
            n         INTEGER NOT NULL,
            min       REAL NOT NULL,
            max       REAL NOT NULL,
            sum       REAL NOT NULL,
            PRIMARY KEY (metric_id, local_ts)
        ) STRICT, WITHOUT ROWID;

        INSERT INTO five_minutes (metric_id, local_ts, n, min, max, sum)
        SELECT metric_id, local_ts / 300 * 300, count(*), min(value), max(value), sum(value)
        FROM sample GROUP BY 1, 2;
        """,

        // Der Takt hängt von Quelle, Gerät und Datenalter ab. Deshalb steht er bei jedem Tag.
        """
        -- cadence_seconds: häufigster Abstand zweier Werte an diesem Tag, NULL bei nur einem Zeitpunkt.
        ALTER TABLE daily ADD COLUMN cadence_seconds INTEGER;

        UPDATE daily SET cadence_seconds = (
            SELECT gap FROM (
                SELECT local_ts - lag(local_ts) OVER (ORDER BY local_ts) AS gap
                FROM sample
                WHERE metric_id = daily.metric_id
                  AND local_ts >= unixepoch(daily.day) AND local_ts < unixepoch(daily.day, '+1 day'))
            WHERE gap > 0 GROUP BY gap ORDER BY count(*) DESC, gap LIMIT 1);

        DROP VIEW v_daily;
        CREATE VIEW v_daily AS
        SELECT m.key AS metric, m.unit, d.day,
               CASE m.aggregation WHEN 'Sum' THEN d.sum ELSE d.avg END AS value,
               d.min, d.max, d.n, d.cadence_seconds
        FROM daily d JOIN metric m ON m.id = d.metric_id;
        """,
    ];

    private readonly string _connectionString;

    public HealthDatabase(string path, IReadOnlyList<DataType> dataTypes)
    {
        ArgumentNullException.ThrowIfNull(dataTypes);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true,
            DefaultTimeout = 30,
        }.ToString();

        using var connection = Open();
        connection.Execute("PRAGMA journal_mode = WAL");
        Migrate(connection);
        SaveCatalog(connection, dataTypes);
    }

    /// <summary>Schließt die vorgehaltenen Verbindungen, damit sich die Datei verschieben oder löschen lässt.</summary>
    public void Dispose()
    {
        using var connection = new SqliteConnection(_connectionString);
        SqliteConnection.ClearPool(connection);
    }

    internal SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        connection.Execute("PRAGMA synchronous = NORMAL");
        return connection;
    }

    private static void Migrate(SqliteConnection connection)
    {
        var version = (int)connection.Scalar<long>("PRAGMA user_version");
        if (version > Migrations.Length)
        {
            throw new InvalidOperationException(
                $"Die Datenbank hat Schema {version}, diese Programmversion kennt nur {Migrations.Length}. Bitte das Programm aktualisieren.");
        }

        for (; version < Migrations.Length; version++)
        {
            using var transaction = connection.BeginTransaction();
            connection.Execute(Migrations[version], transaction);
            connection.Execute($"PRAGMA user_version = {version + 1}", transaction);
            transaction.Commit();
        }
    }

    /// <summary>
    /// Kommt zu einem Datentyp eine Messreihe dazu, fehlen ihr die schon abgerufenen Tage.
    /// Deshalb beginnt der Abruf dieses Datentyps von vorn. Die gespeicherten Werte bleiben stehen, bis neue sie ersetzen.
    /// </summary>
    private static void SaveCatalog(SqliteConnection connection, IReadOnlyList<DataType> dataTypes)
    {
        using var transaction = connection.BeginTransaction();
        foreach (var type in dataTypes)
        {
            foreach (var metric in type.Metrics)
            {
                connection.Execute(
                    """
                    UPDATE sync_state SET from_day = NULL, until_day = NULL
                    WHERE data_type = $type AND NOT EXISTS (SELECT 1 FROM metric WHERE key = $key AND data_type = $type)
                    """,
                    transaction,
                    ("$type", type.Id),
                    ("$key", metric.Key));
                connection.Execute(
                    """
                    INSERT INTO metric (key, data_type, label, unit, aggregation, group_name)
                    VALUES ($key, $type, $label, $unit, $aggregation, $group)
                    ON CONFLICT (key) DO UPDATE SET data_type = excluded.data_type, label = excluded.label,
                        unit = excluded.unit, aggregation = excluded.aggregation, group_name = excluded.group_name
                    """,
                    transaction,
                    ("$key", metric.Key),
                    ("$type", type.Id),
                    ("$label", metric.Label),
                    ("$unit", metric.Unit),
                    ("$aggregation", metric.Aggregation.ToString()),
                    ("$group", type.Group));
            }
        }

        transaction.Commit();
    }
}
