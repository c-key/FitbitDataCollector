using System.Globalization;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using Microsoft.Data.Sqlite;

namespace HealthDataCollector.Sqlite;

public sealed class SqliteHealthArchive(HealthDatabase database) : IHealthArchive
{
    public void ReplaceDays(DataType type, IReadOnlyList<DataPoint> points)
    {
        if (points.Count == 0)
        {
            return;
        }

        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var metricIds = ReadMetricIds(connection, transaction, "data_type", type.Id);
        var days = points.Select(p => p.Day).Distinct().ToList();

        DeleteDays(connection, transaction, type.Id, metricIds.Values, days);
        InsertSamples(connection, transaction, metricIds, points);
        InsertRecords(connection, transaction, type.Id, points);
        UpdateCondensedValues(connection, transaction, metricIds.Values, days);
        transaction.Commit();
    }

    public void ReplaceImport(string source, IReadOnlyList<DataPoint> points, IReadOnlyList<Note> notes)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(notes);
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        if (points.Count > 0)
        {
            ReplacePoints(connection, transaction, source, points);
        }

        ReplaceNotes(connection, transaction, source, points, notes);
        transaction.Commit();
    }

    private static void ReplacePoints(SqliteConnection connection, SqliteTransaction transaction, string source, IReadOnlyList<DataPoint> points)
    {
        var used = points.SelectMany(p => p.Values).Select(v => v.MetricKey).ToHashSet();
        var metricIds = ReadMetricIds(connection, transaction, "source", source).Where(m => used.Contains(m.Key)).ToDictionary();
        var days = points.Select(p => p.Day).Distinct().ToList();
        foreach (var id in metricIds.Values)
        {
            connection.Execute(
                """
                DELETE FROM sample WHERE metric_id = $id AND local_ts >= $start AND local_ts < $end;
                DELETE FROM five_minutes WHERE metric_id = $id AND local_ts >= $start AND local_ts < $end;
                DELETE FROM daily WHERE metric_id = $id AND day >= $first AND day <= $last;
                """,
                transaction,
                ("$id", id),
                ("$start", days.Min().ToSeconds()),
                ("$end", days.Max().AddDays(1).ToSeconds()),
                ("$first", days.Min().ToText()),
                ("$last", days.Max().ToText()));
        }

        InsertSamples(connection, transaction, metricIds, points);
        UpdateCondensedValues(connection, transaction, metricIds.Values, days);
    }

    private static void ReplaceNotes(
        SqliteConnection connection, SqliteTransaction transaction, string source, IReadOnlyList<DataPoint> points, IReadOnlyList<Note> notes)
    {
        if (notes.Count == 0)
        {
            return;
        }

        var days = notes.Select(n => DateOnly.FromDateTime(n.LocalTime)).Concat(points.Select(p => p.Day)).ToList();
        foreach (var topic in notes.Select(n => n.Topic).Distinct())
        {
            connection.Execute(
                "DELETE FROM note WHERE source = $source AND topic = $topic AND local_ts >= $start AND local_ts < $end",
                transaction,
                ("$source", source),
                ("$topic", topic),
                ("$start", days.Min().ToSeconds()),
                ("$end", days.Max().AddDays(1).ToSeconds()));
        }

        foreach (var note in notes)
        {
            connection.Execute(
                "INSERT INTO note (source, local_ts, offset_min, topic, text) VALUES ($source, $time, $offset, $topic, $text)",
                transaction,
                ("$source", source),
                ("$time", note.LocalTime.ToSeconds()),
                ("$offset", note.OffsetMinutes),
                ("$topic", note.Topic),
                ("$text", note.Text));
        }
    }

    public void PreferSource(string metricKey, string source)
    {
        using var connection = database.Open();
        connection.Execute(
            """
            INSERT INTO preference (metric_key, source) VALUES ($key, $source)
            ON CONFLICT (metric_key) DO UPDATE SET source = excluded.source
            """,
            null,
            ("$key", metricKey),
            ("$source", source));
    }

    public DateOnly? GetLastDayWithData(DataType type)
    {
        using var connection = database.Open();
        return connection.Scalar<string>(
            """
            SELECT max(day) FROM (
                SELECT max(d.day) AS day FROM daily d JOIN metric m ON m.id = d.metric_id WHERE m.data_type = $type
                UNION ALL
                SELECT max(day) FROM record WHERE data_type = $type)
            """,
            ("$type", type.Id))?.ToDay();
    }

    public SyncProgress? GetProgress(string dataTypeId)
    {
        using var connection = database.Open();
        return connection.Query(
            "SELECT from_day, until_day FROM sync_state WHERE data_type = $type AND from_day IS NOT NULL",
            r => new SyncProgress(r.GetString(0).ToDay(), r.GetString(1).ToDay()),
            ("$type", dataTypeId)).SingleOrDefault();
    }

    public void SaveProgress(string dataTypeId, SyncProgress progress)
    {
        using var connection = database.Open();
        connection.Execute(
            """
            INSERT INTO sync_state (data_type, from_day, until_day) VALUES ($type, $from, $until)
            ON CONFLICT (data_type) DO UPDATE SET from_day = excluded.from_day, until_day = excluded.until_day
            """,
            null,
            ("$type", dataTypeId),
            ("$from", progress.From.ToText()),
            ("$until", progress.Until.ToText()));
    }

    public void SaveOutcome(string dataTypeId, DateTimeOffset at, string? error)
    {
        using var connection = database.Open();
        connection.Execute(
            """
            INSERT INTO sync_state (data_type, last_success, last_error) VALUES ($type, $success, $error)
            ON CONFLICT (data_type) DO UPDATE SET
                last_success = coalesce(excluded.last_success, last_success), last_error = excluded.last_error
            """,
            null,
            ("$type", dataTypeId),
            ("$success", error is null ? at.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) : null),
            ("$error", error));
    }

    public IReadOnlyList<string> GetExercisesWithoutTrack(int limit)
    {
        using var connection = database.Open();
        return connection.Query(
            """
            SELECT name FROM record
            WHERE data_type = 'exercise' AND name IS NOT NULL
              AND has_track = 1
              AND NOT EXISTS (SELECT 1 FROM track WHERE exercise_name = name)
            ORDER BY day DESC LIMIT $limit
            """,
            r => r.GetString(0),
            ("$limit", limit));
    }

    public void SaveTrack(string exerciseName, string? tcx)
    {
        using var connection = database.Open();
        connection.Execute(
            "INSERT OR REPLACE INTO track (exercise_name, tcx) VALUES ($name, $tcx)",
            null,
            ("$name", exerciseName),
            ("$tcx", tcx));
    }

    private static Dictionary<string, long> ReadMetricIds(
        SqliteConnection connection, SqliteTransaction transaction, string column, string value)
    {
        using var command = connection.Command($"SELECT key, id FROM metric WHERE {column} = $value", transaction, ("$value", value));
        using var reader = command.ExecuteReader();
        var ids = new Dictionary<string, long>();
        while (reader.Read())
        {
            ids.Add(reader.GetString(0), reader.GetInt64(1));
        }

        return ids;
    }

    private static void DeleteDays(
        SqliteConnection connection, SqliteTransaction transaction, string dataTypeId, IEnumerable<long> metricIds, List<DateOnly> days)
    {
        var ids = metricIds.ToList();
        foreach (var day in days)
        {
            connection.Execute(
                "DELETE FROM record WHERE data_type = $type AND day = $day",
                transaction,
                ("$type", dataTypeId),
                ("$day", day.ToText()));
            foreach (var id in ids)
            {
                connection.Execute(
                    "DELETE FROM sample WHERE metric_id = $id AND local_ts >= $start AND local_ts < $end",
                    transaction,
                    ("$id", id),
                    ("$start", day.ToSeconds()),
                    ("$end", day.AddDays(1).ToSeconds()));
            }
        }
    }

    private static void InsertSamples(
        SqliteConnection connection, SqliteTransaction transaction, Dictionary<string, long> metricIds, IReadOnlyList<DataPoint> points)
    {
        using var command = connection.Command(
            "INSERT INTO sample (metric_id, local_ts, seq, offset_min, value) VALUES ($id, $ts, $seq, $offset, $value)",
            transaction,
            ("$id", 0L),
            ("$ts", 0L),
            ("$seq", 0),
            ("$offset", 0),
            ("$value", 0.0));
        command.Prepare();
        var used = new Dictionary<(long, long), int>();
        foreach (var point in points)
        {
            var timestamp = point.LocalTime.ToSeconds();
            foreach (var value in point.Values)
            {
                var key = (metricIds[value.MetricKey], timestamp);
                var sequence = used.GetValueOrDefault(key);
                used[key] = sequence + 1;
                command.Parameters["$id"].Value = key.Item1;
                command.Parameters["$ts"].Value = timestamp;
                command.Parameters["$seq"].Value = sequence;
                command.Parameters["$offset"].Value = point.OffsetMinutes;
                command.Parameters["$value"].Value = value.Value;
                command.ExecuteNonQuery();
            }
        }
    }

    private static void InsertRecords(
        SqliteConnection connection, SqliteTransaction transaction, string dataTypeId, IReadOnlyList<DataPoint> points)
    {
        foreach (var point in points.Where(p => p.Json is not null))
        {
            connection.Execute(
                """
                INSERT INTO record (data_type, day, name, local_start, local_end, offset_min, has_track, json)
                VALUES ($type, $day, $name, $start, $end, $offset, $track, $json)
                """,
                transaction,
                ("$type", dataTypeId),
                ("$day", point.Day.ToText()),
                ("$name", point.Name),
                ("$start", point.LocalStart.ToSeconds()),
                ("$end", point.LocalEnd.ToSeconds()),
                ("$offset", point.OffsetMinutes),
                ("$track", point.HasTrack ? 1 : 0),
                ("$json", point.Json));
        }
    }

    private static void UpdateCondensedValues(
        SqliteConnection connection, SqliteTransaction transaction, IEnumerable<long> metricIds, List<DateOnly> days)
    {
        var ids = metricIds.ToList();
        foreach (var day in days)
        {
            foreach (var id in ids)
            {
                connection.Execute(
                    """
                    DELETE FROM five_minutes WHERE metric_id = $id AND local_ts >= $start AND local_ts < $end;
                    INSERT INTO five_minutes (metric_id, local_ts, n, min, max, sum)
                    SELECT metric_id, local_ts / 300 * 300, count(*), min(value), max(value), sum(value)
                    FROM sample WHERE metric_id = $id AND local_ts >= $start AND local_ts < $end
                    GROUP BY 1, 2;
                    -- avg: Abschnitte statt Werte mitteln, damit eine Stunde mit dichterem Takt nicht mehr zählt als eine andere.
                    DELETE FROM daily WHERE metric_id = $id AND day = $day;
                    INSERT INTO daily (metric_id, day, n, min, max, avg, sum, cadence_seconds)
                    SELECT metric_id, $day, count(*), min(value), max(value), (
                        SELECT avg(sum / n) FROM five_minutes WHERE metric_id = $id AND local_ts >= $start AND local_ts < $end), sum(value), (
                        SELECT gap FROM (
                            SELECT local_ts - lag(local_ts) OVER (ORDER BY local_ts) AS gap
                            FROM sample WHERE metric_id = $id AND local_ts >= $start AND local_ts < $end)
                        WHERE gap > 0 GROUP BY gap ORDER BY count(*) DESC, gap LIMIT 1)
                    FROM sample WHERE metric_id = $id AND local_ts >= $start AND local_ts < $end
                    GROUP BY metric_id;
                    """,
                    transaction,
                    ("$id", id),
                    ("$day", day.ToText()),
                    ("$start", day.ToSeconds()),
                    ("$end", day.AddDays(1).ToSeconds()));
            }
        }
    }
}
