using System.Globalization;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using Microsoft.Data.Sqlite;

namespace HealthDataCollector.Sqlite;

public sealed class SqliteHealthQueries(HealthDatabase database) : IHealthQueries
{
    private const int SecondsPerDay = 86_400;

    /// <summary>Abschnitte der Tabelle five_minutes.</summary>
    private const int CondensedSeconds = 300;

    private const string SelectRecord =
        """
        SELECT name, local_start, local_end, offset_min, json,
               EXISTS (SELECT 1 FROM track WHERE exercise_name = name AND tcx IS NOT NULL)
        FROM record WHERE data_type = $type
        """;

    /// <summary>Breiten, die auf volle Minuten und Stunden fallen, damit Balken zur Achse passen.</summary>
    private static readonly int[] BucketWidths = [1, 5, 15, 60, 300, 900, 1800, 3600, 7200, 14_400];

    /// <summary>Ab diesem Zeitraum kommen Tageswerte, sonst läse eine Jahresansicht Millionen Pulswerte.</summary>
    private static readonly TimeSpan DailyFrom = TimeSpan.FromDays(45);

    public IReadOnlyList<MetricOverview> GetMetrics()
    {
        using var connection = database.Open();
        return connection.Query(
            """
            WITH merged AS MATERIALIZED (SELECT metric, day, value FROM v_daily_merged)
            SELECT m.key, m.label, m.unit, m.aggregation, m.group_name, r.first, r.last, d.value, m.source
            FROM v_metric m
            JOIN (SELECT metric, min(day) AS first, max(day) AS last FROM merged GROUP BY metric) r ON r.metric = m.key
            JOIN merged d ON d.metric = m.key AND d.day = r.last
            ORDER BY m.id
            """,
            r => new MetricOverview(
                ReadMetric(r), r.GetString(4), r.GetString(8), r.GetString(5).ToDay(), r.GetString(6).ToDay(), r.GetDouble(7)));
    }

    public IReadOnlyList<MetricSource> GetSources()
    {
        using var connection = database.Open();
        return connection.Query(
            """
            SELECT m.key, m.source, m.imported, min(d.day), max(d.day)
            FROM metric m JOIN daily d ON d.metric_id = m.id
            GROUP BY m.id ORDER BY m.source IS (SELECT source FROM preference WHERE metric_key = m.key) DESC, m.imported, m.id
            """,
            r => new MetricSource(r.GetString(0), r.GetString(1), r.GetBoolean(2), r.GetString(3).ToDay(), r.GetString(4).ToDay()));
    }

    public Series? GetSeries(string metricKey, DateTime localFrom, DateTime localTo, int maxPoints, string? source = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPoints, 1);
        using var connection = database.Open();
        if (FindMetric(connection, metricKey) is not { } metric)
        {
            return null;
        }

        var span = localTo - localFrom;
        return span >= DailyFrom || HasOneValuePerDay(connection, metricKey, source)
            ? new Series(
                metric,
                SecondsPerDay,
                [.. ReadDays(connection, metricKey, DayRange.Covering(localFrom, localTo), source)
                    .Select(d => new SeriesPoint(d.Day.ToDateTime(TimeOnly.MinValue), d.Value, d.Min, d.Max, d.Source))])
            : ReadBuckets(connection, metric, localFrom, localTo, ChooseBucket(metric, span, maxPoints), source);
    }

    public IReadOnlyList<DailyValue> GetDays(string metricKey, DayRange range, string? source = null)
    {
        using var connection = database.Open();
        return ReadDays(connection, metricKey, range, source);
    }

    public IReadOnlyList<StoredNote> GetNotes(DayRange range, int limit)
    {
        using var connection = database.Open();
        return connection.Query(
            "SELECT local_ts, topic, text, source FROM note WHERE local_ts >= $from AND local_ts < $to ORDER BY local_ts DESC, id LIMIT $limit",
            r => new StoredNote(r.GetInt64(0).ToLocalTime(), r.GetString(1), r.GetString(2), r.GetString(3)),
            ("$from", range.Start.ToSeconds()),
            ("$to", range.End.ToSeconds()),
            ("$limit", limit));
    }

    public IReadOnlyList<StoredRecord> GetRecords(string dataTypeId, DayRange range, int limit)
    {
        using var connection = database.Open();
        return connection.Query(
            $"""
            {SelectRecord} AND day >= $from AND day < $to
            ORDER BY local_start DESC LIMIT $limit
            """,
            ReadRecord,
            ("$type", dataTypeId),
            ("$from", range.Start.ToText()),
            ("$to", range.End.ToText()),
            ("$limit", limit));
    }

    private static StoredRecord ReadRecord(SqliteDataReader r) =>
        new(r.TextOrNull(0), r.GetInt64(1).ToLocalTime(), r.GetInt64(2).ToLocalTime(), r.GetInt32(3), r.GetString(4), r.GetBoolean(5));

    public StoredRecord? GetRecord(string dataTypeId, string name)
    {
        using var connection = database.Open();
        return connection.Query($"{SelectRecord} AND name = $name LIMIT 1", ReadRecord, ("$type", dataTypeId), ("$name", name)).FirstOrDefault();
    }

    public string? GetTrack(string exerciseName)
    {
        using var connection = database.Open();
        return connection.Scalar<string>("SELECT tcx FROM track WHERE exercise_name = $name", ("$name", exerciseName));
    }

    public IEnumerable<ExportRow> Export(string metricKey, DayRange range, string? source = null)
    {
        using var connection = database.Open();
        var days = connection.Query(
            $"SELECT day, metric_id, source FROM {View(source)} WHERE metric = $key AND day >= $from AND day < $to AND ($source IS NULL OR source = $source) ORDER BY day",
            r => (Day: r.GetString(0).ToDay(), MetricId: r.GetInt64(1), Source: r.GetString(2)),
            ("$key", metricKey),
            ("$from", range.Start.ToText()),
            ("$to", range.End.ToText()),
            ("$source", source));
        using var command = connection.Command(
            "SELECT local_ts, offset_min, value FROM sample WHERE metric_id = $id AND local_ts >= $start AND local_ts < $end ORDER BY local_ts, seq",
            null,
            ("$id", 0L),
            ("$start", 0L),
            ("$end", 0L));
        foreach (var day in days)
        {
            command.Parameters["$id"].Value = day.MetricId;
            command.Parameters["$start"].Value = day.Day.ToSeconds();
            command.Parameters["$end"].Value = day.Day.AddDays(1).ToSeconds();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var time = new DateTimeOffset(reader.GetInt64(0).ToLocalTime(), TimeSpan.FromMinutes(reader.GetInt32(1)));
                yield return new ExportRow(time, reader.GetDouble(2), day.Source);
            }
        }
    }

    public IReadOnlyList<TypeOutcome> GetOutcomes()
    {
        using var connection = database.Open();
        return connection.Query(
            "SELECT data_type, from_day, until_day, last_success, last_error FROM sync_state ORDER BY data_type",
            r => new TypeOutcome(
                r.GetString(0),
                r.TextOrNull(1)?.ToDay(),
                r.TextOrNull(2)?.ToDay(),
                r.TextOrNull(3) is { } success ? DateTimeOffset.Parse(success, CultureInfo.InvariantCulture) : null,
                r.TextOrNull(4)));
    }

    public IReadOnlyList<Cadence> GetCadences()
    {
        using var connection = database.Open();
        // Je Datentyp zählt die Messreihe mit den meisten Werten, die übrigen kommen im selben Takt oder seltener.
        return connection.Query(
            """
            SELECT m.data_type, d.n, d.cadence_seconds, t.total, max(d.n)
            FROM daily d
            JOIN metric m ON m.id = d.metric_id
            JOIN (SELECT metric_id, max(day) AS day, sum(n) AS total FROM daily GROUP BY metric_id) t
              ON t.metric_id = d.metric_id AND t.day = d.day
            GROUP BY m.data_type ORDER BY m.data_type
            """,
            r => new Cadence(r.GetString(0), r.GetInt64(1), r.IsDBNull(2) ? null : r.GetInt64(2), r.GetInt64(3)));
    }

    private static int ChooseBucket(Metric metric, TimeSpan span, int maxPoints)
    {
        // Summen unter einer Minute wären kleiner als die Quelle sie misst.
        var smallest = metric.Aggregation == Aggregation.Sum ? 60 : 1;
        var wanted = span.TotalSeconds / maxPoints;
        return BucketWidths.FirstOrDefault(w => w >= smallest && w >= wanted, BucketWidths[^1]);
    }

    /// <summary>Ruhepuls oder Gewicht ergeben in Stundenabschnitten kein sinnvolles Bild.</summary>
    private static bool HasOneValuePerDay(SqliteConnection connection, string metricKey, string? source) =>
        connection.Scalar<double>(
            $"SELECT avg(n) FROM {View(source)} WHERE metric = $key AND ($source IS NULL OR source = $source)",
            ("$key", metricKey),
            ("$source", source)) < 4;

    /// <summary>Beide Sichten haben dieselben Spalten. Eine einzelne Quelle braucht auch die Tage, an denen eine andere gilt.</summary>
    private static string View(string? source) => source is null ? "v_daily_merged" : "v_daily";

    private static List<DailyValue> ReadDays(SqliteConnection connection, string metricKey, DayRange range, string? source) =>
        connection.Query(
            $"""
            SELECT day, value, min, max, source FROM {View(source)}
            WHERE metric = $key AND day >= $from AND day < $to AND ($source IS NULL OR source = $source) ORDER BY day
            """,
            r => new DailyValue(r.GetString(0).ToDay(), r.GetDouble(1), r.GetDouble(2), r.GetDouble(3), r.GetString(4)),
            ("$key", metricKey),
            ("$from", range.Start.ToText()),
            ("$to", range.End.ToText()),
            ("$source", source));

    private static Series ReadBuckets(SqliteConnection connection, Metric metric, DateTime from, DateTime to, int bucket, string? source)
    {
        // Das Mittel zählt jeden Abschnitt von fünf Minuten gleich, ebenso wie daily.avg.
        var (table, sum, average, min, max) = bucket % CondensedSeconds == 0
            ? ("five_minutes", "sum(s.sum)", "avg(s.sum / s.n)", "min(s.min)", "max(s.max)")
            : ("sample", "sum(s.value)", "avg(s.value)", "min(s.value)", "max(s.value)");
        var value = metric.Aggregation == Aggregation.Sum ? sum : average;
        // Jede Breite teilt den Tag ohne Rest, ein Abschnitt hat also immer genau eine Quelle.
        // CROSS JOIN legt fest, dass SQLite zuerst die Tage liest und nicht alle Werte der Messreihe.
        var points = connection.Query(
            $"""
            SELECT s.local_ts / $bucket * $bucket AS start, {value}, {min}, {max}, d.source
            FROM {View(source)} d
            CROSS JOIN {table} s ON s.metric_id = d.metric_id AND s.local_ts >= max(unixepoch(d.day), $from) AND s.local_ts < min(unixepoch(d.day, '+1 day'), $to)
            WHERE d.metric = $key AND d.day >= $first AND d.day < $end AND ($source IS NULL OR d.source = $source)
            GROUP BY start ORDER BY start
            """,
            r => new SeriesPoint(r.GetInt64(0).ToLocalTime(), r.GetDouble(1), r.GetDouble(2), r.GetDouble(3), r.GetString(4)),
            ("$bucket", bucket),
            ("$key", metric.Key),
            ("$source", source),
            // Auf ganze Abschnitte erweitern, sonst wäre der erste Balken zu klein.
            ("$from", from.ToSeconds() / bucket * bucket),
            ("$to", to.ToSeconds()),
            ("$first", DayRange.Covering(from, to).Start.ToText()),
            ("$end", DayRange.Covering(from, to).End.ToText()));
        return new Series(metric, bucket, points);
    }

    private static Metric? FindMetric(SqliteConnection connection, string key) =>
        connection.Query("SELECT key, label, unit, aggregation FROM v_metric WHERE key = $key", ReadMetric, ("$key", key)).SingleOrDefault();

    private static Metric ReadMetric(SqliteDataReader reader) =>
        new(reader.GetString(0), reader.GetString(1), reader.GetString(2), Enum.Parse<Aggregation>(reader.GetString(3)));
}
