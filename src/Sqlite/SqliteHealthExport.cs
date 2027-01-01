using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using Microsoft.Data.Sqlite;

namespace HealthDataCollector.Sqlite;

/// <summary>
/// Schreibt eine vollständige Kopie der Datenbank in eine einzelne Datei.
/// Ein bloßes Kopieren von health.db verlöre Daten, die noch in health.db-wal stehen.
/// </summary>
public sealed class SqliteHealthExport(HealthDatabase database, IRecordReader records)
{
    // Schlaf und Training liegen im Original als JSON der Quelle vor. Wer die Kopie liest, soll deren Format nicht kennen müssen.
    private const string Schema =
        """
        -- Zeiten sind hier Sekunden seit 1970 in UTC.
        CREATE TABLE export_info (source TEXT NOT NULL) STRICT;
        CREATE TABLE export_sleep (
            id         INTEGER PRIMARY KEY,
            start_utc  INTEGER NOT NULL,
            end_utc    INTEGER NOT NULL,
            offset_min INTEGER NOT NULL
        ) STRICT;
        CREATE TABLE export_sleep_stage (
            sleep_id  INTEGER NOT NULL REFERENCES export_sleep (id),
            start_utc INTEGER NOT NULL,
            end_utc   INTEGER NOT NULL,
            kind      TEXT NOT NULL
        ) STRICT;
        CREATE INDEX export_sleep_stage_sleep ON export_sleep_stage (sleep_id);
        CREATE TABLE export_exercise (
            start_utc  INTEGER NOT NULL,
            end_utc    INTEGER NOT NULL,
            offset_min INTEGER NOT NULL,
            title      TEXT NOT NULL
        ) STRICT;
        """;

    private static readonly DayRange AllDays = new(DateOnly.MinValue, DateOnly.MaxValue);

    /// <param name="path">Darf noch nicht existieren.</param>
    /// <param name="source">Name der Quelle, z. B. Garmin.</param>
    public void Write(string path, string source)
    {
        using (var original = database.Open())
        {
            original.Execute("VACUUM INTO $path", null, ("$path", path));
        }

        // Ohne Pool, sonst bliebe die Datei nach dem Schließen gesperrt.
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
        using var copy = new SqliteConnection(connectionString);
        copy.Open();
        copy.Execute("PRAGMA journal_mode = DELETE");
        using var transaction = copy.BeginTransaction();
        copy.Execute(Schema, transaction);
        copy.Execute("INSERT INTO export_info (source) VALUES ($source)", transaction, ("$source", source));
        InsertSleep(copy, transaction);
        InsertExercises(copy, transaction);
        transaction.Commit();
    }

    private void InsertSleep(SqliteConnection copy, SqliteTransaction transaction)
    {
        var id = 0L;
        foreach (var stored in ReadAll("sleep"))
        {
            if (records.ReadSleep(stored) is not { } sleep)
            {
                continue;
            }

            id++;
            copy.Execute(
                "INSERT INTO export_sleep (id, start_utc, end_utc, offset_min) VALUES ($id, $start, $end, $offset)",
                transaction,
                ("$id", id),
                ("$start", ToUtc(sleep.Start, stored)),
                ("$end", ToUtc(sleep.End, stored)),
                ("$offset", stored.OffsetMinutes));
            foreach (var stage in sleep.Stages)
            {
                copy.Execute(
                    "INSERT INTO export_sleep_stage (sleep_id, start_utc, end_utc, kind) VALUES ($id, $start, $end, $kind)",
                    transaction,
                    ("$id", id),
                    ("$start", ToUtc(stage.Start, stored)),
                    ("$end", ToUtc(stage.End, stored)),
                    ("$kind", stage.Kind.ToString()));
            }
        }
    }

    private void InsertExercises(SqliteConnection copy, SqliteTransaction transaction)
    {
        foreach (var stored in ReadAll("exercise"))
        {
            if (records.ReadExercise(stored) is { } exercise)
            {
                copy.Execute(
                    "INSERT INTO export_exercise (start_utc, end_utc, offset_min, title) VALUES ($start, $end, $offset, $title)",
                    transaction,
                    ("$start", ToUtc(exercise.Start, stored)),
                    ("$end", ToUtc(stored.LocalEnd, stored)),
                    ("$offset", stored.OffsetMinutes),
                    ("$title", exercise.Title));
            }
        }
    }

    private IReadOnlyList<StoredRecord> ReadAll(string dataTypeId) =>
        new SqliteHealthQueries(database).GetRecords(dataTypeId, AllDays, int.MaxValue);

    private static long ToUtc(DateTime local, StoredRecord stored) => local.ToSeconds() - (stored.OffsetMinutes * 60L);
}
