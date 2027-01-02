using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Tests.Classical;

public class MovingAverageTests
{
    private static readonly DateOnly Start = new(2026, 6, 15);

    [Fact]
    public void Needs_three_values_and_forgets_what_lies_outside_the_window()
    {
        var average = MovingAverage.Of([.. Days(0, 1, 2, 3, 7).Select((d, i) => (d, i * 10.0))], window: 7, longestGap: 7);

        Assert.Equal([null, null, 10, 15, 25], average);
    }

    [Fact]
    public void Starts_again_after_a_long_gap()
    {
        var average = MovingAverage.Of([.. Days(0, 1, 2, 12, 13, 14).Select((d, i) => (d, i * 10.0))], window: 14, longestGap: 7);

        Assert.Equal([null, null, 10, null, null, 40], average);
    }

    [Theory]
    [InlineData(7, 0)]
    [InlineData(7, 0, 1, 2, 30)]
    [InlineData(21, 0, 7, 14, 21, 60)]
    public void Longest_gap_follows_the_usual_distance(int expected, params int[] days) =>
        Assert.Equal(expected, MovingAverage.LongestGap(Days(days)));

    [Theory]
    [InlineData(100, CalendarUnit.Day, "2026-06-17", "2026-06-18")]
    [InlineData(101, CalendarUnit.Week, "2026-06-15", "2026-06-22")]
    [InlineData(551, CalendarUnit.Month, "2026-06-01", "2026-07-01")]
    public void Long_ranges_are_divided_into_weeks_and_months(int days, CalendarUnit unit, string start, string next)
    {
        Assert.Equal(unit, CalendarUnits.For(new DayRange(Start, Start.AddDays(days))));
        Assert.Equal(
            new DayRange(DateOnly.Parse(start, null), DateOnly.Parse(next, null)),
            unit.Widen(new DayRange(new DateOnly(2026, 6, 17), new DateOnly(2026, 6, 18))));
    }

    private static List<DateOnly> Days(params int[] offsets) => [.. offsets.Select(Start.AddDays)];
}
