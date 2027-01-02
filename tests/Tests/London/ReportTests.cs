using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using NSubstitute;

namespace HealthDataCollector.Tests.London;

public class ReportTests
{
    private static readonly Metric Steps = new("steps", "Schritte", "", Aggregation.Sum);
    private static readonly Metric RestingHeartRate = new("resting_heart_rate", "Ruhepuls", "bpm", Aggregation.Average);
    private static readonly Metric Exercise = new("exercise_minutes", "Trainingsdauer", "min", Aggregation.Sum);

    private static readonly DateOnly Monday = new(2026, 6, 15);
    private static readonly DateOnly NextMonday = Monday.AddDays(7);
    private static readonly DateTime Night = Monday.ToDateTime(TimeOnly.MinValue);

    private readonly IHealthQueries _queries = Substitute.For<IHealthQueries>();
    private readonly IRecordReader _records = Substitute.For<IRecordReader>();
    private readonly List<MetricOverview> _metrics = [];

    public ReportTests()
    {
        _queries.GetMetrics().Returns(_metrics);
        _queries.GetRecords(default!, default, default).ReturnsForAnyArgs([]);
    }

    [Fact]
    public void Week_is_compared_with_earlier_weeks()
    {
        // Jede Woche davor 100 mehr, im Vorjahr 9000.
        Have(Steps, Days(Monday.AddDays(-56), 63, d => 5000 + (100 * ((NextMonday.DayNumber - 1 - d.DayNumber) / 7)))
            .Concat(Days(Monday.AddDays(-364), 7, _ => 9000)));

        var week = Report(NextMonday.AddDays(-1), NextMonday);

        var steps = Assert.Single(week.Metrics);
        Assert.Equal((Monday, 7), (week.Start, week.Days));
        Assert.Equal(new WeekMetric(Steps, false, 5000, 7, 5100, 5100, 5800, 9000), steps);
    }

    [Fact]
    public void Running_week_compares_the_same_weekdays_and_leaves_today_out()
    {
        Have(Steps, Days(Monday.AddDays(-7), 10, d => d.DayOfWeek switch
        {
            DayOfWeek.Monday => 1000,
            DayOfWeek.Tuesday => 2000,
            _ => 90000,
        }));

        var week = Report(Monday, Monday.AddDays(2));

        var steps = Assert.Single(week.Metrics);
        Assert.Equal(2, week.Days);
        Assert.Equal((1500.0, 1500.0), (steps.Value, steps.Previous));
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public void Usual_range_needs_four_weeks(int weeks, bool expected)
    {
        Have(Steps, Days(Monday.AddDays(-7 * weeks), 7 * (weeks + 1), _ => 5000));

        Assert.Equal(expected, Assert.Single(Report(Monday, NextMonday).Metrics).UsualLow is not null);
    }

    [Fact]
    public void Training_is_added_up_and_days_without_count_as_zero()
    {
        Have(Exercise, [(Monday.AddDays(-28), 30), (Monday.AddDays(1), 40), (Monday.AddDays(3), 50)]);

        var exercise = Assert.Single(Report(Monday, NextMonday).Metrics);

        Assert.Equal(new WeekMetric(Exercise, true, 90, 2, 0, 0, 30, null), exercise);
    }

    [Fact]
    public void Training_is_left_out_when_there_was_none_for_weeks()
    {
        Have(Exercise, [(Monday.AddDays(-200), 30)]);

        Assert.Empty(Report(Monday, NextMonday).Metrics);
    }

    [Theory]
    [InlineData(28, 64, 0)]
    [InlineData(28, 65, 1)]
    [InlineData(28, 55, 1)]
    [InlineData(13, 65, 0)]
    public void Unusual_days_are_three_spreads_away(int daysBefore, double value, int expected)
    {
        // 59 und 61 im Wechsel, Median 60, Streuung 1,48. Auffällig ist erst ein Abstand über 4,45.
        Have(RestingHeartRate, Days(Monday.AddDays(-daysBefore), daysBefore, d => d.DayNumber % 2 == 0 ? 59 : 61).Append((Monday, value)));

        var unusual = Report(Monday, NextMonday).UnusualDays;

        Assert.Equal(expected, unusual.Count);
        Assert.All(unusual, u => Assert.Equal((Monday, value, 60.0), (u.Day, u.Value, u.Usual)));
    }

    [Fact]
    public void Sleep_rhythm_averages_across_midnight_and_ignores_naps()
    {
        HaveSleep(
            (Night.AddHours(-1), Night.AddHours(7), false),
            (Night.AddDays(1).AddHours(1), Night.AddDays(1).AddHours(7), false),
            (Night.AddDays(2), Night.AddDays(2).AddHours(7), false),
            (Night.AddDays(2).AddHours(13), Night.AddDays(2).AddHours(14), true));

        var week = Report(Monday, NextMonday);

        Assert.Equal(new SleepRhythm(new TimeOnly(0, 0), new TimeOnly(7, 0), 60, 3), week.Sleep);
        Assert.Null(week.UsualSleep);
    }

    [Fact]
    public void Relation_is_found_on_the_next_day()
    {
        var steps = Noise(1);
        Have(Steps, steps);
        Have(RestingHeartRate, steps.Select(s => (s.Day.AddDays(1), 50 + (s.Value / 1000))));

        var found = new Relations(_queries).Find(new DayRange(Monday.AddDays(-100), Monday));

        var relation = Assert.Single(found.Relations);
        Assert.Equal((Steps, RestingHeartRate, true), (relation.Influence, relation.Outcome, relation.NextDay));
        Assert.Equal(1, found.Tested);
        Assert.InRange(relation.Strength, 0.95, 1);
        Assert.True(relation.AfterLow < 0 && relation.AfterHigh > 0);
    }

    [Fact]
    public void Independent_values_and_a_shared_trend_are_no_relation()
    {
        Have(Steps, Noise(1).Select(s => (s.Day, s.Value + (s.Day.DayNumber * 10))));
        Have(RestingHeartRate, Noise(2).Select(s => (s.Day, s.Value + (s.Day.DayNumber * 10))));

        var found = new Relations(_queries).Find(new DayRange(Monday.AddDays(-200), Monday));

        Assert.Equal(1, found.Tested);
        Assert.Empty(found.Relations);
    }

    [Theory]
    [InlineData(29, false)]
    [InlineData(30, true)]
    public void Relation_needs_thirty_common_days(int days, bool expected)
    {
        Have(Steps, Noise(1));
        Have(RestingHeartRate, Noise(2));

        var result = new Relations(_queries).Compare("steps", "resting_heart_rate", nextDay: false, new DayRange(Monday.AddDays(-days), Monday));

        Assert.NotNull(result);
        Assert.Equal(days, result.Value.Points.Count);
        Assert.Equal(expected, result.Value.Relation is not null);
    }

    [Fact]
    public void Weekdays_start_on_monday()
    {
        Have(Steps, Days(Monday.AddDays(-15), 15, d => (int)d.DayOfWeek));

        var result = new Relations(_queries).GetWeekdays("steps", new DayRange(Monday.AddDays(-15), Monday));

        Assert.NotNull(result);
        Assert.Equal(
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday],
            result.Value.Days.Select(d => d.Day));
        Assert.Equal(new WeekdayValue(DayOfWeek.Sunday, 0, 3), result.Value.Days[^1]);
    }

    private Week Report(DateOnly day, DateOnly today) => new WeekReport(_queries, _records).Get(day, today);

    private static IEnumerable<(DateOnly Day, double Value)> Days(DateOnly start, int count, Func<DateOnly, double> value) =>
        Enumerable.Range(0, count).Select(start.AddDays).Select(d => (d, value(d)));

    /// <summary>Unabhängige Werte für die 400 Tage vor und nach dem Montag, bei jedem Lauf dieselben.</summary>
    private static List<(DateOnly Day, double Value)> Noise(int seed)
    {
        var random = new Random(seed);
        return [.. Days(Monday.AddDays(-400), 800, _ => random.Next(2000, 15000))];
    }

    private void Have(Metric metric, IEnumerable<(DateOnly Day, double Value)> values)
    {
        var days = values.OrderBy(v => v.Day).Select(v => new DailyValue(v.Day, v.Value, v.Value, v.Value, "Test")).ToList();
        _metrics.Add(new MetricOverview(metric, "Gruppe", "Test", days[0].Day, days[^1].Day, days[^1].Value));
        _queries.GetDays(metric.Key, Arg.Any<DayRange>()).Returns(call => days.Where(d => call.Arg<DayRange>().Contains(d.Day)).ToList());
    }

    private void HaveSleep(params (DateTime Start, DateTime End, bool IsNap)[] sleeps)
    {
        var stored = sleeps.Select(s => new StoredRecord(null, s.Start, s.End, 0, "", false)).ToList();
        _queries.GetRecords("sleep", Arg.Any<DayRange>(), Arg.Any<int>()).Returns(stored);
        for (var i = 0; i < sleeps.Length; i++)
        {
            _records.ReadSleep(stored[i]).Returns(new SleepSession(sleeps[i].Start, sleeps[i].End, sleeps[i].IsNap, null, []));
        }
    }
}
