using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <summary>Wie lange die Blutung am Anfang jedes Zyklus dauerte. Ein Tag Pause gehört dazu, das ist die Regel von Drip.</summary>
internal sealed class CalculatedBleeding(IHealthQueries stored) : ICalculatedMetric
{
    private const int LongestStep = 2;

    public string Key => CycleKeys.BleedingLength;

    public string Group => CycleMetrics.Group;

    public string BasedOn => CycleKeys.Length;

    public bool Applies(PersonalSettings personal) => true;

    public Metric Describe(PersonalSettings personal) => CycleMetrics.BleedingLength;

    public IReadOnlyList<DailyValue> GetDays(PersonalSettings personal, DayRange range, string? source)
    {
        var cycles = CalculatedCycleLength.ReadCycles(stored, source).Where(c => range.Contains(c.Start)).ToList();
        var bleeding = cycles.Select(c => c.Source).Distinct()
            .ToDictionary(s => s, s => stored.GetDays(CycleKeys.Bleeding, PersonalizedQueries.AllDays, s).Select(d => d.Day).ToHashSet());
        return
        [
            .. from cycle in cycles
               let length = Count(bleeding[cycle.Source], cycle)
               where length > 0
               select new DailyValue(cycle.Start, length, length, length, cycle.Source),
        ];
    }

    public IEnumerable<ExportRow> Export(PersonalSettings personal, DayRange range, string? source) =>
        GetDays(personal, range, source).Select(CalculatedCycleLength.ToRow);

    private static int Count(HashSet<DateOnly> bleeding, StoredCycle cycle)
    {
        var last = cycle.Start.AddDays(-1);
        for (var day = cycle.Start; day < cycle.End && day.DayNumber - last.DayNumber <= LongestStep; day = day.AddDays(1))
        {
            if (bleeding.Contains(day))
            {
                last = day;
            }
        }

        return last.DayNumber - cycle.Start.DayNumber + 1;
    }
}
