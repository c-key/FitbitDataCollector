namespace HealthDataCollector.Core.Domain;

/// <summary>Zeitraum in ganzen Ortstagen, <paramref name="End"/> zählt nicht mehr dazu.</summary>
public readonly record struct DayRange(DateOnly Start, DateOnly End)
{
    /// <summary>Alle Tage, die der Zeitraum berührt.</summary>
    public static DayRange Covering(DateTime from, DateTime to) =>
        new(DateOnly.FromDateTime(from), DateOnly.FromDateTime(to.AddDays(1).AddTicks(-1)));

    public bool IsEmpty => Start >= End;

    public bool Contains(DateOnly day) => day >= Start && day < End;

    public IEnumerable<DayRange> ChunksAscending(int days)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(days, 1);
        for (var start = Start; start < End; start = start.AddDays(days))
        {
            yield return new DayRange(start, Min(start.AddDays(days), End));
        }
    }

    public IEnumerable<DayRange> ChunksDescending(int days)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(days, 1);
        for (var end = End; end > Start; end = end.AddDays(-days))
        {
            yield return new DayRange(Max(end.AddDays(-days), Start), end);
        }
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
}
