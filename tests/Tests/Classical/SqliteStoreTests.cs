using FitbitDataCollector.Core.Domain;
using FitbitDataCollector.Sqlite;

namespace FitbitDataCollector.Tests.Classical;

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
        Assert.Equal(new(start, 60.5, 60, 61), series.Points[0]);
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

    private HealthDatabase Open() => new(Path.Combine(_directory.Path, "test.db"), [Heart, Steps, Exercise]);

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
