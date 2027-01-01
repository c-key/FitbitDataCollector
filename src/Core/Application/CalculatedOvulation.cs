using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <summary>Der Eisprung je Zyklus nach der gewählten Formel.</summary>
internal sealed class CalculatedOvulation(IHealthQueries stored) : ICalculatedMetric
{
    public string Key => CycleKeys.Ovulation;

    public string Group => CycleMetrics.Group;

    public string BasedOn => CycleKeys.Length;

    public bool Applies(PersonalSettings personal) => true;

    public Metric Describe(PersonalSettings personal) => CycleMetrics.Ovulation;

    public IReadOnlyList<DailyValue> GetDays(PersonalSettings personal, DayRange range, string? source)
    {
        var cycles = CalculatedCycleLength.ReadCycles(stored, source);
        if (cycles.Count == 0)
        {
            return [];
        }

        var find = ChooseMethod(personal, cycles);
        return
        [
            .. from cycle in cycles
               let cycleDay = find(cycle)
               where cycleDay is not null
               let day = cycle.Start.AddDays(cycleDay.Value - 1)
               where range.Contains(day)
               select new DailyValue(day, cycleDay.Value, cycleDay.Value, cycleDay.Value, cycle.Source),
        ];
    }

    public IEnumerable<ExportRow> Export(PersonalSettings personal, DayRange range, string? source) =>
        GetDays(personal, range, source).Select(CalculatedCycleLength.ToRow);

    /// <returns>Liefert zu einem Zyklus den Zyklustag des Eisprungs.</returns>
    private Func<StoredCycle, int?> ChooseMethod(PersonalSettings personal, IReadOnlyList<StoredCycle> cycles)
    {
        var all = new DayRange(cycles[0].Start, cycles[^1].End);
        switch (personal.OvulationMethod)
        {
            case OvulationMethod.FixedDays:
                return c => OvulationCalculator.CycleDay(c.Length, personal.LutealDays);

            case OvulationMethod.ByCycleLength:
                return c => OvulationCalculator.CycleDay(c.Length, OvulationCalculator.LutealDaysFor(c.Length));

            case OvulationMethod.PersonalAverage:
                var confirmed = stored.GetDays(CycleKeys.ConfirmedOvulation, PersonalizedQueries.AllDays);
                return c => OvulationCalculator.AverageCycleDay(confirmed.Where(o => o.Day < c.Start).Select(o => o.Value), c.Length);

            case OvulationMethod.Symptothermal:
                var signs = ReadSigns(all);
                return c => Symptothermal.FindOvulation([.. signs.Where(s => s.Day >= c.Start && s.Day < c.End)]) is { } day
                    ? day.DayNumber - c.Start.DayNumber + 1
                    : null;

            default:
                var fromApps = cycles.Select(c => c.Source).Distinct()
                    .ToDictionary(s => s, s => stored.GetDays(CycleKeys.Ovulation, all, s));
                return c => fromApps[c.Source].Where(o => o.Day >= c.Start && o.Day < c.End).Select(o => (int?)o.Value).FirstOrDefault();
        }
    }

    private List<BodySigns> ReadSigns(DayRange range)
    {
        Dictionary<DateOnly, double> Read(string key) => stored.GetDays(key, range).ToDictionary(d => d.Day, d => d.Value);

        var (temperature, mucus) = (Read(CycleKeys.Temperature), Read(CycleKeys.Mucus));
        var (opening, firmness) = (Read(CycleKeys.CervixOpening), Read(CycleKeys.CervixFirmness));
        double? Find(Dictionary<DateOnly, double> values, DateOnly day) => values.TryGetValue(day, out var value) ? value : null;
        return
        [
            .. temperature.Keys.Concat(mucus.Keys).Concat(opening.Keys).Distinct().Order()
                .Select(d => new BodySigns(d, Find(temperature, d), Find(mucus, d), Find(opening, d), Find(firmness, d))),
        ];
    }
}
