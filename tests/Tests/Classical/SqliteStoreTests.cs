using HealthDataCollector.Core.Domain;
using HealthDataCollector.Sqlite;
using Microsoft.Data.Sqlite;

namespace HealthDataCollector.Tests.Classical;

/// <summary>Schreib- und Leseseite zusammen an einer echten Datenbankdatei.</summary>
public sealed class SqliteStoreTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 6, 15);
    private static readonly DataType Heart = new("heart-rate", "Vital", 1, [new Metric("heart_rate", "Puls", "bpm", Aggregation.Average)]);
    private static readonly DataType Steps = new("steps", "Aktivität", 7, [new Metric("steps", "Schritte", "", Aggregation.Sum)]);
    private static readonly DataType Exercise = new("exercise", "Training", 30, []);

    private readonly TemporaryDirectory _directory = new();
    private readonly HealthDatabase _database;
    private readonly SqliteHealthArchive _archive;
    private readonly SqliteHealthQueries _queries;

    public SqliteStoreTests()
    {
        _database = Open();
        _archive = new SqliteHealthArchive(_database);
        _queries = new SqliteHealthQueries(_database);
    }

    public void Dispose()
    {
        _database.Dispose();
        _directory.Dispose();
    }

    [Fact]
    public void Fetching_a_day_again_replaces_it_instead_of_counting_twice()
    {
        _archive.ReplaceDays(Steps, [At(Steps, 8, 0, 100), At(Steps, 9, 0, 200)]);
        _archive.ReplaceDays(Steps, [At(Steps, 8, 0, 100), At(Steps, 9, 0, 250)]);

        Assert.Equal(350, Assert.Single(_queries.GetMetrics()).LastDayValue);
    }

    [Fact]
    public void Days_missing_in_the_answer_stay_in_the_archive()
    {
        _archive.ReplaceDays(Steps, [At(Steps, 8, 0, 100), At(Steps, 8, 1, 200)]);
        _archive.ReplaceDays(Steps, [At(Steps, 8, 1, 999)]);
        _archive.ReplaceDays(Steps, []);

        Assert.Equal([100, 999], DailyValues("steps"));
    }

    [Fact]
    public void Values_of_the_same_second_are_all_kept()
    {
        _archive.ReplaceDays(Steps, [At(Steps, 8, 0, 100), At(Steps, 8, 0, 50)]);

        Assert.Equal([150], DailyValues("steps"));
        Assert.Equal(2, _queries.Export("steps", new DayRange(Day, Day.AddDays(1))).Count());
    }

    [Fact]
    public void Short_ranges_are_condensed_with_average_and_extremes()
    {
        _archive.ReplaceDays(Heart, [.. Enumerable.Range(0, 3600).Select(s => Point(Heart, Day.ToDateTime(new TimeOnly(8, 0)).AddSeconds(s), 60 + (s % 2)))]);

        var start = Day.ToDateTime(new TimeOnly(8, 0));
        var series = _queries.GetSeries("heart_rate", start, start.AddHours(1), maxPoints: 60);

        Assert.NotNull(series);
        Assert.Equal(60, series.BucketSeconds);
        Assert.Equal(60, series.Points.Count);
        Assert.Equal(new(start, 60.5, 60, 61, "Google"), series.Points[0]);
    }

    [Fact]
    public void Dense_values_during_training_do_not_raise_the_daily_average()
    {
        // Eine Stunde mit 60 bpm im Minutentakt, dann fünf Minuten Training mit 160 bpm im Sekundentakt.
        var rest = Enumerable.Range(0, 60).Select(m => Point(Heart, Day.ToDateTime(new TimeOnly(8, 0)).AddMinutes(m), 60));
        var training = Enumerable.Range(0, 300).Select(s => Point(Heart, Day.ToDateTime(new TimeOnly(9, 0)).AddSeconds(s), 160));
        _archive.ReplaceDays(Heart, [.. rest, .. training]);
        var expected = ((12 * 60) + 160) / 13.0;

        Assert.Equal(expected, Assert.Single(DailyValues("heart_rate")), 6);
        var start = Day.ToDateTime(TimeOnly.MinValue);
        Assert.Equal(expected, _queries.GetSeries("heart_rate", start, start.AddDays(40), maxPoints: 10)!.Points.Average(p => p.Value), 0);
    }

    [Fact]
    public void New_metric_starts_the_fetch_of_its_type_again_and_keeps_the_values()
    {
        _archive.ReplaceDays(Steps, [At(Steps, 8, 0, 100)]);
        _archive.SaveProgress("steps", new SyncProgress(Day.AddDays(-30), Day));
        _archive.SaveProgress("heart-rate", new SyncProgress(Day.AddDays(-30), Day));
        var extended = Steps with { Metrics = [.. Steps.Metrics, new Metric("distance", "Distanz", "km", Aggregation.Sum)] };

        using (var database = new HealthDatabase(Path.Combine(_directory.Path, "test.db"), new SourceCatalog("Google", [Heart, extended, Exercise])))
        {
            var archive = new SqliteHealthArchive(database);
            Assert.Null(archive.GetProgress("steps"));
            Assert.NotNull(archive.GetProgress("heart-rate"));
            archive.SaveProgress("steps", new SyncProgress(Day, Day));
        }

        using var reopened = new HealthDatabase(Path.Combine(_directory.Path, "test.db"), new SourceCatalog("Google", [Heart, extended, Exercise]));
        Assert.NotNull(new SqliteHealthArchive(reopened).GetProgress("steps"));
        Assert.Equal([100], DailyValues("steps"));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(3600)]
    public void Every_five_minutes_count_the_same(int bucket)
    {
        // Drei dichte Werte in den ersten fünf Minuten, einer in den nächsten.
        var start = Day.ToDateTime(new TimeOnly(8, 0));
        double[] values = [60, 62, 64, 100];
        int[] seconds = [0, 1, 2, 400];
        _archive.ReplaceDays(Heart, [Point(Heart, start, 1)]);
        _archive.ReplaceDays(Heart, [.. values.Zip(seconds, (value, second) => Point(Heart, start.AddSeconds(second), value))]);

        var first = _queries.GetSeries("heart_rate", start, start.AddSeconds(bucket * 10), maxPoints: 10)!.Points[0];

        Assert.Equal(bucket == 300 ? new(start, 62, 60, 64, "Google") : new(start, (62 + 100) / 2.0, 60, 100, "Google"), first);
    }

    [Fact]
    public void Cadence_is_the_usual_gap_on_the_last_day()
    {
        _archive.ReplaceDays(Heart, [At(Heart, 8, 0, 60), At(Heart, 9, 1, 60), .. Enumerable.Range(0, 5).Select(s => Point(Heart, Day.AddDays(1).ToDateTime(default).AddSeconds(s * 5), 60))]);
        _archive.ReplaceDays(Steps, [At(Steps, 8, 0, 100)]);

        Assert.Equal([new("heart-rate", 6, 5, 7), new("steps", 1, null, 1)], _queries.GetCadences());
    }

    [Fact]
    public void Cadence_is_stored_with_each_day()
    {
        var nextDay = Day.AddDays(1).ToDateTime(default);
        _archive.ReplaceDays(Heart, [At(Heart, 8, 0, 60), At(Heart, 9, 0, 60), Point(Heart, nextDay, 60), Point(Heart, nextDay.AddSeconds(5), 60)]);

        Assert.Equal([3600, 5], StoredCadences());
    }

    [Fact]
    public void Cadence_of_days_from_an_older_version_is_added_when_opening()
    {
        _archive.ReplaceDays(Heart, [At(Heart, 8, 0, 60), At(Heart, 9, 0, 60), At(Heart, 8, 1, 60)]);
        _database.Dispose();
        Execute("""
            DROP TABLE note;
            DROP VIEW v_daily_merged;
            DROP VIEW v_daily;
            DROP VIEW v_metric;
            DROP TABLE preference;
            DROP TABLE setting;
            ALTER TABLE daily DROP COLUMN cadence_seconds;
            CREATE VIEW v_daily AS SELECT day FROM daily;
            PRAGMA user_version = 2;
            """);

        using var reopened = Open();

        Assert.Equal([3600, null], StoredCadences());
    }

    [Fact]
    public void Long_ranges_use_daily_values()
    {
        _archive.ReplaceDays(Heart, [.. Enumerable.Range(0, 24).Select(h => At(Heart, h, 0, 60))]);

        var series = _queries.GetSeries("heart_rate", Day.AddDays(-60).ToDateTime(default), Day.AddDays(1).ToDateTime(default), 800);

        Assert.NotNull(series);
        Assert.Equal(86_400, series.BucketSeconds);
        Assert.Single(series.Points);
    }

    [Fact]
    public void Daily_values_are_averages_or_sums_without_the_end_day()
    {
        _archive.ReplaceDays(Heart, [At(Heart, 8, 0, 60), At(Heart, 9, 0, 80), At(Heart, 8, 1, 100)]);
        _archive.ReplaceDays(Steps, [At(Steps, 8, 0, 60), At(Steps, 9, 0, 80), At(Steps, 8, 1, 100)]);
        var (from, to) = (Day.AddDays(-60).ToDateTime(default), Day.AddDays(1).ToDateTime(default));

        Assert.Equal(70, Assert.Single(_queries.GetSeries("heart_rate", from, to, 800)!.Points).Value);
        Assert.Equal(140, Assert.Single(_queries.GetSeries("steps", from, to, 800)!.Points).Value);
    }

    [Fact]
    public void Short_ranges_of_a_sum_are_added_up_per_minute_at_least()
    {
        var start = Day.ToDateTime(new TimeOnly(8, 0));
        _archive.ReplaceDays(Steps, [.. Enumerable.Range(0, 10).Select(i => Point(Steps, start.AddSeconds(i * 30), 10))]);

        var series = _queries.GetSeries("steps", start, start.AddMinutes(5), maxPoints: 1000)!;

        Assert.Equal(60, series.BucketSeconds);
        Assert.Equal([20, 20, 20, 20, 20], series.Points.Select(p => p.Value));
    }

    [Fact]
    public void Unknown_metric_has_no_series() =>
        Assert.Null(_queries.GetSeries("x'; DROP TABLE sample; --", Day.ToDateTime(default), Day.AddDays(1).ToDateTime(default), 100));

    [Fact]
    public void Export_keeps_the_original_time_zone()
    {
        _archive.ReplaceDays(Steps, [At(Steps, 8, 0, 100)]);

        var row = Assert.Single(_queries.Export("steps", new DayRange(Day, Day.AddDays(1))));

        Assert.Equal(new DateTimeOffset(Day.ToDateTime(new TimeOnly(8, 0)), TimeSpan.FromHours(2)), row.Time);
    }

    [Fact]
    public void Progress_survives_a_failed_fetch()
    {
        var at = new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
        var progress = new SyncProgress(Day.AddDays(-30), Day);
        _archive.SaveProgress("steps", progress);
        _archive.SaveOutcome("steps", at, null);
        _archive.SaveOutcome("steps", at.AddHours(1), "HTTP 500");

        var outcome = Assert.Single(_queries.GetOutcomes());

        Assert.Equal(progress, _archive.GetProgress("steps"));
        Assert.Equal(at, outcome.LastSuccess);
        Assert.Equal("HTTP 500", outcome.LastError);
    }

    [Fact]
    public void Only_error_before_first_fetch_is_no_progress()
    {
        _archive.SaveOutcome("steps", DateTimeOffset.UnixEpoch, "HTTP 403");

        Assert.Null(_archive.GetProgress("steps"));
    }

    [Fact]
    public void Track_is_requested_once_even_if_there_is_none()
    {
        _archive.ReplaceDays(Exercise, [Training("a", 8, hasTrack: true), Training("b", 9, hasTrack: true), Training("c", 10, hasTrack: false)]);
        Assert.Equal(["a", "b"], _archive.GetExercisesWithoutTrack(10).Order());

        _archive.SaveTrack("a", "<tcx/>");
        _archive.SaveTrack("b", null);

        Assert.Empty(_archive.GetExercisesWithoutTrack(10));
        Assert.Equal("<tcx/>", _queries.GetTrack("a"));
        Assert.Equal(["a"], _queries.GetRecords("exercise", new DayRange(Day, Day.AddDays(1)), 10).Where(r => r.HasTrack).Select(r => r.Name));
    }

    [Fact]
    public void Training_deleted_at_the_source_disappears_when_its_day_is_fetched_again()
    {
        _archive.ReplaceDays(Exercise, [Training("a", 8, hasTrack: false), Training("b", 9, hasTrack: false)]);
        _archive.ReplaceDays(Exercise, [Training("b", 9, hasTrack: false)]);

        Assert.Equal(["b"], _queries.GetRecords("exercise", new DayRange(Day, Day.AddDays(1)), 10).Select(r => r.Name));
    }

    [Fact]
    public void Last_day_with_data_counts_records_without_values()
    {
        Assert.Null(_archive.GetLastDayWithData(Exercise));

        _archive.ReplaceDays(Exercise, [Training("a", 8, hasTrack: false)]);

        Assert.Equal(Day, _archive.GetLastDayWithData(Exercise));
    }

    [Fact]
    public void Reopening_keeps_data()
    {
        _archive.ReplaceDays(Steps, [At(Steps, 8, 0, 100)]);

        using var reopened = Open();

        Assert.Equal(100, Assert.Single(new SqliteHealthQueries(reopened).GetMetrics()).LastDayValue);
    }

    [Fact]
    public void Database_of_a_newer_version_is_refused()
    {
        Execute("PRAGMA user_version = 999");

        Assert.Throws<InvalidOperationException>(Open);
    }

    private void Execute(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={Path.Combine(_directory.Path, "test.db")};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private List<long?> StoredCadences()
    {
        using var connection = new SqliteConnection($"Data Source={Path.Combine(_directory.Path, "test.db")};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT cadence_seconds FROM v_daily ORDER BY day";
        using var reader = command.ExecuteReader();
        var cadences = new List<long?>();
        while (reader.Read())
        {
            cadences.Add(reader.IsDBNull(0) ? null : reader.GetInt64(0));
        }

        return cadences;
    }

    private HealthDatabase Open() => new(Path.Combine(_directory.Path, "test.db"), new SourceCatalog("Google", [Heart, Steps, Exercise]));

    private IEnumerable<double> DailyValues(string metric) =>
        _queries.GetSeries(metric, Day.AddDays(-50).ToDateTime(default), Day.AddDays(10).ToDateTime(default), 800)!.Points.Select(p => p.Value);

    private static DataPoint At(DataType type, int hour, int day, double value) =>
        Point(type, Day.AddDays(day).ToDateTime(new TimeOnly(hour, 0)), value);

    private static DataPoint Point(DataType type, DateTime time, double value) =>
        new(time, time, time, 120, null, [new MetricValue(type.Metrics[0].Key, value)], null);

    private static DataPoint Training(string name, int hour, bool hasTrack)
    {
        var start = Day.ToDateTime(new TimeOnly(hour, 0));
        return new DataPoint(start, start, start.AddMinutes(30), 120, name, [], "{}", hasTrack);
    }
}
