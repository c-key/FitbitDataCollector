using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using NSubstitute;

namespace HealthDataCollector.Tests.London;

public class ChartDataTests
{
    private static readonly Metric Steps = new("steps", "Schritte", "", Aggregation.Sum);
    private static readonly Metric Weight = new("weight", "Gewicht", "kg", Aggregation.Average);
    private static readonly Metric HeartRate = new("heart_rate", "Puls", "bpm", Aggregation.Average);
    private static readonly Metric Training = new("exercise_minutes", "Trainingsdauer", "min", Aggregation.Sum);

    /// <summary>Ein Montag.</summary>
    private static readonly DateOnly Monday = new(2026, 6, 15);
    private static readonly DateOnly Later = new(2030, 1, 1);

    private readonly IHealthQueries _queries = Substitute.For<IHealthQueries>();

    [Fact]
    public void Sum_has_a_total_and_daily_figures_without_the_running_day()
    {
        Have(Steps, 86_400, (Monday, 4000), (Monday.AddDays(1), 8000), (Monday.AddDays(2), 300));

        var chart = Get(Steps, Monday, 7, today: Monday.AddDays(2));

        Assert.Equal(new SeriesSummary(6000, 4000, 8000, 12_300), chart.Summary);
        Assert.Equal((CalendarUnit.Day, null), (chart.Unit, chart.LongestGap));
    }

    [Fact]
    public void Part_of_a_day_has_no_daily_average()
    {
        Have(Steps, 86_400, (Monday, 4000), (Monday.AddDays(1), 8000));
        var noon = Monday.ToDateTime(new TimeOnly(12, 0));

        var chart = new ChartData(_queries).GetSeries("steps", noon, noon.AddDays(1), 800, Later)!;

        Assert.Equal(new SeriesSummary(null, null, null, 12_000), chart.Summary);
        Assert.Null(Get(Steps, Monday.AddDays(30), 1).Summary);
    }

    [Fact]
    public void Long_ranges_show_the_daily_average_of_whole_weeks()
    {
        // Die Woche beginnt zwei Tage vor dem Zeitraum und zählt trotzdem ganz.
        Have(Steps, 86_400, (Monday, 3000), (Monday.AddDays(1), 6000), (Monday.AddDays(3), 9000), (Monday.AddDays(7), 1000));

        var chart = Get(Steps, Monday.AddDays(2), 150);

        Assert.Equal((CalendarUnit.Week, false), (chart.Unit, chart.IsTotal));
        Assert.Equal([(Monday, 6000.0), (Monday.AddDays(7), 1000.0)], Points(chart));
        Assert.Equal(10_000, chart.Summary!.Total);
    }

    [Fact]
    public void Training_is_added_up_per_month()
    {
        Have(Training, 86_400, (new(2026, 6, 15), 40), (new(2026, 6, 30), 30), (new(2026, 7, 1), 20));

        var chart = Get(Training, new DateOnly(2026, 1, 1), 730);

        Assert.Equal((CalendarUnit.Month, true), (chart.Unit, chart.IsTotal));
        Assert.Equal([(new DateOnly(2026, 6, 1), 70.0), (new DateOnly(2026, 7, 1), 20.0)], Points(chart));
    }

    [Fact]
    public void Trend_uses_the_days_before_the_range()
    {
        Have(Weight, 86_400, (Monday.AddDays(-20), 90), (Monday.AddDays(-4), 80), (Monday.AddDays(-2), 81), (Monday, 82), (Monday.AddDays(2), 83));

        var chart = Get(Weight, Monday, 7);

        Assert.Equal([81.0, 81.5], chart.Trend);
        Assert.Equal((14, TimeSpan.FromDays(7)), (chart.TrendDays, chart.LongestGap));
        Assert.Equal(new SeriesSummary(82.5, 82, 83, null), chart.Summary);
    }

    [Fact]
    public void Course_within_a_day_breaks_after_a_quarter_of_an_hour()
    {
        Have(HeartRate, 60, (Monday, 60));

        var chart = Get(HeartRate, Monday, 1);

        Assert.Equal((null, TimeSpan.FromMinutes(15)), (chart.Unit, chart.LongestGap));
        Assert.Empty(chart.Trend);
        Assert.Null(new ChartData(_queries).GetSeries("unknown", DateTime.UnixEpoch, DateTime.UnixEpoch.AddDays(1), 800, Later));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(86_400)]
    public void Heart_rate_reaches_the_peak_of_the_day_even_if_the_curve_does_not(int bucketSeconds)
    {
        Have(HeartRate, bucketSeconds, (Monday, 120));
        Have(HeartRate with { Key = "heart_rate_low" }, 86_400, (Monday, 47));
        Have(HeartRate with { Key = "heart_rate_peak" }, 86_400, (Monday, 150), (Monday.AddDays(1), 190));

        var chart = Get(HeartRate, Monday, 7);

        // Am zweiten Tag gibt es keine Kurve, seine Spitze zählt deshalb nicht.
        Assert.Equal(new SeriesSummary(120, 47, 150, null), chart.Summary);
        Assert.Equal(bucketSeconds == 86_400 ? (47, 150) : (120, 120), (chart.Series.Points[0].Min, chart.Series.Points[0].Max));
    }

    [Fact]
    public void Peak_of_the_day_says_nothing_about_a_part_of_it()
    {
        Have(HeartRate, 300, (Monday, 120));
        Have(HeartRate with { Key = "heart_rate_peak" }, 86_400, (Monday, 150));
        var start = Monday.ToDateTime(TimeOnly.MinValue);

        var chart = new ChartData(_queries).GetSeries("heart_rate", start, start.AddHours(6), 800, Later)!;

        Assert.Equal(120, chart.Summary!.Max);
    }

    [Fact]
    public void Stack_keeps_the_parts_of_a_bar_in_proportion()
    {
        // Am zweiten Tag fehlt die zweite Zone. Beide teilen durch zwei Tage, sonst wäre sie doppelt so hoch.
        Have(Steps with { Key = "zone_light" }, 86_400, (Monday, 100), (Monday.AddDays(1), 200));
        Have(Steps with { Key = "zone_peak" }, 86_400, (Monday, 10));
        string[] keys = ["zone_light", "zone_peak"];

        var days = new ChartData(_queries).GetStack(keys, new DayRange(Monday, Monday.AddDays(7)), Later);
        var weeks = new ChartData(_queries).GetStack(keys, new DayRange(Monday, Monday.AddDays(200)), Later);

        Assert.Equal([[100, 10], [200, 0]], days.Bars.Select(b => b.Values));
        Assert.Equal([150, 5], Assert.Single(weeks.Bars).Values);
        Assert.Equal([300, 10], days.Totals);
        Assert.False(weeks.IsTotal);
    }

    [Fact]
    public void Year_is_divided_into_quarters_of_the_days_with_values()
    {
        Have(Training, 86_400, [.. Enumerable.Range(0, 9).Select(i => (Monday.AddDays(i), i * 10.0))]);

        var year = new ChartData(_queries).GetYear("exercise_minutes", 2026);

        Assert.Equal(9, year.Days.Count);
        Assert.Equal([20, 40, 60], year.Steps);
        Assert.Empty(new ChartData(_queries).GetYear("exercise_minutes", 2025).Steps);
    }

    private ChartSeries Get(Metric metric, DateOnly start, int days, DateOnly? today = null) => new ChartData(_queries).GetSeries(
        metric.Key, start.ToDateTime(TimeOnly.MinValue), start.AddDays(days).ToDateTime(TimeOnly.MinValue), 800, today ?? Later)!;

    private static IEnumerable<(DateOnly Start, double Value)> Points(ChartSeries chart) =>
        chart.Series.Points.Select(p => (DateOnly.FromDateTime(p.LocalTime), p.Value));

    private void Have(Metric metric, int bucketSeconds, params (DateOnly Day, double Value)[] days)
    {
        var values = days.Select(d => new DailyValue(d.Day, d.Value, d.Value, d.Value, "Google")).ToList();
        _queries.GetDays(metric.Key, Arg.Any<DayRange>(), Arg.Any<string?>())
            .Returns(call => [.. values.Where(v => call.Arg<DayRange>().Contains(v.Day))]);
        _queries.GetSeries(metric.Key, Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<string?>()).Returns(call => new Series(
            metric,
            bucketSeconds,
            [.. values.Where(v => DayRange.Covering(call.ArgAt<DateTime>(1), call.ArgAt<DateTime>(2)).Contains(v.Day))
                .Select(v => new SeriesPoint(v.Day.ToDateTime(TimeOnly.MinValue), v.Value, v.Min, v.Max, v.Source))]));
    }
}
