using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

internal sealed record StoredCycle(DateOnly Start, int Length, string Source)
{
    public DateOnly End => Start.AddDays(Length);

    public bool Contains(DateOnly day) => day >= Start && day < End;

    public bool Overlaps(StoredCycle other) => Start < other.End && other.Start < End;
}

/// <summary>
/// Führt Zyklen aus mehreren Apps zusammen. Ein Vergleich nach Tagen reicht hier nicht:
/// Steht der Beginn in zwei Apps um einen Tag versetzt, zählte derselbe Zyklus doppelt.
/// </summary>
internal sealed class CalculatedCycleLength(IHealthQueries stored) : ICalculatedMetric
{
    public string Key => CycleKeys.Length;

    public string Group => CycleMetrics.Group;

    public string BasedOn => CycleKeys.Length;

    public bool Applies(PersonalSettings personal) => true;

    public Metric Describe(PersonalSettings personal) => CycleMetrics.Length;

    public IReadOnlyList<DailyValue> GetDays(PersonalSettings personal, DayRange range, string? source) =>
        [.. ReadCycles(stored, source).Where(c => range.Contains(c.Start)).Select(c => new DailyValue(c.Start, c.Length, c.Length, c.Length, c.Source))];

    public IEnumerable<ExportRow> Export(PersonalSettings personal, DayRange range, string? source) =>
        GetDays(personal, range, source).Select(ToRow);

    /// <summary>Der Zeitpunkt ist ein Kalendertag, keine Messung. Eine Zeitzone hat er nicht.</summary>
    internal static ExportRow ToRow(DailyValue day) => new(new DateTimeOffset(day.Day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), day.Value, day.Source);

    /// <summary>Zyklen nachrangiger Quellen zählen nur dort, wo keine ranghöhere einen Zyklus hat.</summary>
    internal static IReadOnlyList<StoredCycle> ReadCycles(IHealthQueries stored, string? source)
    {
        var accepted = new List<StoredCycle>();
        foreach (var name in stored.GetSources().Where(s => s.MetricKey == CycleKeys.Length && (source is null || s.Source == source)).Select(s => s.Source))
        {
            var cycles = stored.GetDays(CycleKeys.Length, PersonalizedQueries.AllDays, name).Select(d => new StoredCycle(d.Day, (int)d.Value, name));
            accepted.AddRange(cycles.Where(c => !accepted.Any(c.Overlaps)).ToList());
        }

        return [.. accepted.OrderBy(c => c.Start)];
    }
}
