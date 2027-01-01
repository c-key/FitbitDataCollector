using FitbitDataCollector.Core.Domain;

namespace FitbitDataCollector.Tests.Classical;

public class DayRangeTests
{
    private static readonly DateOnly Start = new(2026, 3, 1);

    [Fact]
    public void Ascending_chunks_cover_the_range_without_overlap()
    {
        var chunks = new DayRange(Start, Start.AddDays(7)).ChunksAscending(3).ToList();

        Assert.Equal(
            [new(Start, Start.AddDays(3)), new(Start.AddDays(3), Start.AddDays(6)), new(Start.AddDays(6), Start.AddDays(7))],
            chunks);
    }

    [Fact]
    public void Descending_chunks_begin_with_the_newest_days()
    {
        var chunks = new DayRange(Start, Start.AddDays(7)).ChunksDescending(3).ToList();

        Assert.Equal(
            [new(Start.AddDays(4), Start.AddDays(7)), new(Start.AddDays(1), Start.AddDays(4)), new(Start, Start.AddDays(1))],
            chunks);
    }

    [Fact]
    public void Inverted_range_is_empty_and_has_no_chunks()
    {
        var range = new DayRange(Start, Start.AddDays(-1));

        Assert.True(range.IsEmpty);
        Assert.Empty(range.ChunksAscending(3));
        Assert.Empty(range.ChunksDescending(3));
    }

    [Fact]
    public void End_day_is_excluded()
    {
        var range = new DayRange(Start, Start.AddDays(1));

        Assert.True(range.Contains(Start));
        Assert.False(range.Contains(Start.AddDays(1)));
    }
}
