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

    /// <summary>Breiten, die auf volle Minuten und Stunden fallen, damit Balken zur Achse passen.</summary>
    private static readonly int[] BucketWidths = [1, 5, 15, 60, 300, 900, 1800, 3600, 7200, 14_400];

    /// <summary>Ab diesem Zeitraum kommen Tageswerte, sonst läse eine Jahresansicht Millionen Pulswerte.</summary>
    private static readonly TimeSpan DailyFrom = TimeSpan.FromDays(45);

    public IReadOnlyList<MetricOverview> GetMetrics()
    {
        using var connection = database.Open();
        return connection.Query(
            """
            SELECT m.key, m.label, m.unit, m.aggregation, m.group_name, r.first, r.last,
                   CASE m.aggregation WHEN 'Sum' THEN d.sum ELSE d.avg END
            FROM metric m
            JOIN (SELECT metric_id, min(day) AS first, max(day) AS last FROM daily GROUP BY metric_id) r ON r.metric_id = m.id
            JOIN daily d ON d.metric_id = m.id AND d.day = r.last
            ORDER BY m.id
            """,
            r => new MetricOverview(ReadMetric(r), r.GetString(4), r.GetString(5).ToDay(), r.GetString(6).ToDay(), r.GetDouble(7)));
    }

    public Series? GetSeries(string metricKey, DateTime localFrom, DateTime localTo, int maxPoints)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPoints, 1);
        using var connection = database.Open();
        if (FindMetric(connection, metricKey) is not var (id, metric))
        {
            return null;
        }

        var span = localTo - localFrom;
        return span >= DailyFrom || HasOneValuePerDay(connection, id)
            ? ReadDaily(connection, id, metric, localFrom, localTo)
            : ReadBuckets(connection, id, metric, localFrom, localTo, ChooseBucket(metric, span, maxPoints));
    }

    public IReadOnlyList<StoredRecord> GetRecords(string dataTypeId, DayRange range, int limit)
    {
        using var connection = database.Open();
        return connection.Query(
            """
            SELECT name, local_start, local_end, json,
                   EXISTS (SELECT 1 FROM track WHERE exercise_name = name AND tcx IS NOT NULL)
            FROM record WHERE data_type = $type AND day >= $from AND day < $to
            ORDER BY local_start DESC LIMIT $limit
            """,
            r => new StoredRecord(r.TextOrNull(0), r.GetInt64(1).ToLocalTime(), r.GetInt64(2).ToLocalTime(), r.GetString(3), r.GetBoolean(4)),
            ("$type", dataTypeId),
            ("$from", range.Start.ToText()),
            ("$to", range.End.ToText()),
            ("$limit", limit));
    }

    public string? GetTrack(string exerciseName)
    {
        using var connection = database.Open();
        return connection.Scalar<string>("SELECT tcx FROM track WHERE exercise_name = $name", ("$name", exerciseName));
    }

    public IEnumerable<ExportRow> Export(string metricKey, DayRange range)
    {
        using var connection = database.Open();
        using var command = connection.Command(
            """
            SELECT local_ts, offset_min, value FROM sample
            WHERE metric_id = (SELECT id FROM metric WHERE key = $key) AND local_ts >= $from AND local_ts < $to
            ORDER BY local_ts, seq
            """,
            null,
            ("$key", metricKey),
            ("$from", range.Start.ToSeconds()),
            ("$to", range.End.ToSeconds()));
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var time = new DateTimeOffset(reader.GetInt64(0).ToLocalTime(), TimeSpan.FromMinutes(reader.GetInt32(1)));
            yield return new ExportRow(time, reader.GetDouble(2));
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
        var busiest = connection.Query(
            """
            SELECT m.data_type, d.metric_id, d.day, d.n, t.total, max(d.n)
            FROM daily d
            JOIN metric m ON m.id = d.metric_id
            JOIN (SELECT metric_id, max(day) AS day, sum(n) AS total FROM daily GROUP BY metric_id) t
              ON t.metric_id = d.metric_id AND t.day = d.day
            GROUP BY m.data_type ORDER BY m.data_type
            """,
            r => (Type: r.GetString(0), MetricId: r.GetInt64(1), Day: r.GetString(2).ToDay(), Count: r.GetInt64(3), Total: r.GetInt64(4)));
        return
        [
            .. busiest.Select(b => new Cadence(b.Type, b.Count, ReadUsualGap(connection, b.MetricId, b.Day), b.Total)),
        ];
    }

    private static long? ReadUsualGap(SqliteConnection connection, long metricId, DateOnly day) => connection.Query(
        """
        SELECT gap FROM (
            SELECT local_ts - lag(local_ts) OVER (ORDER BY local_ts) AS gap
            FROM sample WHERE metric_id = $id AND local_ts >= $from AND local_ts < $to)
        WHERE gap > 0 GROUP BY gap ORDER BY count(*) DESC, gap LIMIT 1
        """,
        r => (long?)r.GetInt64(0),
        ("$id", metricId),
        ("$from", day.ToSeconds()),
        ("$to", day.AddDays(1).ToSeconds())).SingleOrDefault();

    private static int ChooseBucket(Metric metric, TimeSpan span, int maxPoints)
    {
        // Summen unter einer Minute wären kleiner als die Quelle sie misst.
        var smallest = metric.Aggregation == Aggregation.Sum ? 60 : 1;
        var wanted = span.TotalSeconds / maxPoints;
        return BucketWidths.FirstOrDefault(w => w >= smallest && w >= wanted, BucketWidths[^1]);
    }

    /// <summary>Ruhepuls oder Gewicht ergeben in Stundenabschnitten kein sinnvolles Bild.</summary>
    private static bool HasOneValuePerDay(SqliteConnection connection, long metricId) =>
        connection.Scalar<double>("SELECT avg(n) FROM daily WHERE metric_id = $id", ("$id", metricId)) < 4;

    private static Series ReadDaily(SqliteConnection connection, long id, Metric metric, DateTime from, DateTime to)
    {
        var value = metric.Aggregation == Aggregation.Sum ? "sum" : "avg";
        var points = connection.Query(
            $"SELECT day, {value}, min, max FROM daily WHERE metric_id = $id AND day >= $from AND day < $to ORDER BY day",
            r => new SeriesPoint(r.GetString(0).ToDay().ToDateTime(TimeOnly.MinValue), r.GetDouble(1), r.GetDouble(2), r.GetDouble(3)),
            ("$id", id),
            ("$from", DateOnly.FromDateTime(from).ToText()),
            ("$to", DateOnly.FromDateTime(to.AddDays(1).AddTicks(-1)).ToText()));
        return new Series(metric, SecondsPerDay, points);
    }

    private static Series ReadBuckets(SqliteConnection connection, long id, Metric metric, DateTime from, DateTime to, int bucket)
    {
        var (table, sum, count, min, max) = bucket % CondensedSeconds == 0
            ? ("five_minutes", "sum(sum)", "sum(n)", "min(min)", "max(max)")
            : ("sample", "sum(value)", "count(*)", "min(value)", "max(value)");
        var value = metric.Aggregation == Aggregation.Sum ? sum : $"{sum} / {count}";
        var points = connection.Query(
            $"""
            SELECT local_ts / $bucket * $bucket AS start, {value}, {min}, {max}
            FROM {table} WHERE metric_id = $id AND local_ts >= $from AND local_ts < $to
            GROUP BY start ORDER BY start
            """,
            r => new SeriesPoint(r.GetInt64(0).ToLocalTime(), r.GetDouble(1), r.GetDouble(2), r.GetDouble(3)),
            ("$bucket", bucket),
            ("$id", id),
            // Auf ganze Abschnitte erweitern, sonst wäre der erste Balken zu klein.
            ("$from", from.ToSeconds() / bucket * bucket),
            ("$to", to.ToSeconds()));
        return new Series(metric, bucket, points);
    }

    private static (long Id, Metric Metric)? FindMetric(SqliteConnection connection, string key)
    {
        var rows = connection.Query(
            "SELECT key, label, unit, aggregation, id FROM metric WHERE key = $key",
            r => (r.GetInt64(4), ReadMetric(r)),
            ("$key", key));
        return rows.Count == 0 ? null : rows[0];
    }

    private static Metric ReadMetric(SqliteDataReader reader) =>
        new(reader.GetString(0), reader.GetString(1), reader.GetString(2), Enum.Parse<Aggregation>(reader.GetString(3)));
}
