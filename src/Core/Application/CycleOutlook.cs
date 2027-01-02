using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <param name="AverageOvulationDay">Zyklustag, aus eingetragenen Eisprüngen und sonst nach der gewählten Formel.</param>
/// <param name="Margin">Spielraum für den Beginn in Tagen, null bei zu wenig Zyklen.</param>
/// <param name="Expected">Der laufende und die nächsten beiden Zyklen. Leer, wenn die gewählte Formel kein Ergebnis hat.</param>
public sealed record Outlook(
    CycleStatistics Statistics, double? AverageBleeding, double? AverageLutealDays, double? AverageOvulationDay, int? Margin, IReadOnlyList<ExpectedCycle> Expected);

/// <param name="FertileUntil">null, wenn sich das Ende erst im Zyklus selbst zeigt.</param>
public sealed record ExpectedCycle(DateOnly Start, DateOnly? FertileFrom, DateOnly? FertileUntil, DateOnly? Ovulation, DateOnly NextPeriod);

/// <param name="CycleDay">Zyklustag, der erste Tag ist 1.</param>
/// <param name="IsConfirmed">Von der Person eingetragen, nicht berechnet.</param>
public sealed record CycleOvulation(DateOnly Day, int CycleDay, bool IsConfirmed);

/// <param name="Length">null im laufenden Zyklus.</param>
public sealed record TemperatureCurve(DateOnly Start, int? Length, int? OvulationDay, IReadOnlyList<CycleTemperature> Values);

public readonly record struct CycleTemperature(int CycleDay, double Value);

/// <param name="Temperatures">Nur Zyklen mit Messungen, die neuesten zuerst.</param>
public sealed record CycleHistory(
    IReadOnlyList<DateOnly> Bleeding, IReadOnlyList<CycleOvulation> Ovulations, IReadOnlyList<TemperatureCurve> Temperatures);

/// <summary>Statistik der Zyklen und Vorhersage nach den gewählten Formeln. Gespeichert wird davon nichts.</summary>
public sealed class CycleOutlook(IHealthQueries stored, ISettingsStore settings)
{
    private const int ExpectedCycles = 3;

    /// <summary>Danach fehlt wahrscheinlich ein Eintrag, dann wäre jede Vorhersage falsch.</summary>
    private const int LongestRunningCycle = 99;

    private const int LatestOvulations = 5;

    /// <summary>Aus weniger Messungen ergibt sich keine Kurve.</summary>
    private const int FewestTemperatures = 3;

    /// <returns>null ohne abgeschlossenen Zyklus.</returns>
    public Outlook? Get(DateOnly today)
    {
        var personal = settings.Load();
        var cycles = CalculatedCycleLength.ReadCycles(stored, source: null);
        var lengths = cycles.Select(c => c.Length).ToList();
        if (CycleStatistics.From(lengths) is not { } statistics)
        {
            return null;
        }

        var confirmed = stored.GetDays(CycleKeys.ConfirmedOvulation, PersonalizedQueries.AllDays);
        var lutealDays = (
            from ovulation in confirmed
            let cycle = cycles.FirstOrDefault(c => c.Start <= ovulation.Day && ovulation.Day < c.End)
            where cycle is not null
            select cycle.End.DayNumber - ovulation.Day.DayNumber).ToList();
        var bleeding = new CalculatedBleeding(stored).GetDays(personal, PersonalizedQueries.AllDays, source: null);
        return new Outlook(
            statistics,
            bleeding.Count > 0 ? bleeding.Average(b => b.Value) : null,
            lutealDays.Count > 0 ? lutealDays.Average() : null,
            FindOvulations(personal, cycles) is { Count: > 0 } ovulations ? ovulations.Average(o => o.CycleDay) : null,
            CycleForecast.Margin(statistics),
            Expect(personal, cycles[^1].End, today, lengths, confirmed, lutealDays));
    }

    /// <summary>Was an welchem Tag war, für Kalender und Temperaturkurve.</summary>
    public CycleHistory GetHistory()
    {
        var cycles = CalculatedCycleLength.ReadCycles(stored, source: null);
        var ovulations = FindOvulations(settings.Load(), cycles);
        return new CycleHistory(
            [.. stored.GetDays(CycleKeys.Bleeding, PersonalizedQueries.AllDays).Select(d => d.Day)],
            ovulations,
            ReadTemperatures(cycles, ovulations));
    }

    /// <summary>Ein eingetragener Eisprung ersetzt den berechneten desselben Zyklus.</summary>
    private List<CycleOvulation> FindOvulations(PersonalSettings personal, IReadOnlyList<StoredCycle> cycles)
    {
        var confirmed = stored.GetDays(CycleKeys.ConfirmedOvulation, PersonalizedQueries.AllDays)
            .Select(o => new CycleOvulation(o.Day, (int)o.Value, true)).ToList();
        var calculated = new CalculatedOvulation(stored).GetDays(personal, PersonalizedQueries.AllDays, source: null)
            .Where(o => !confirmed.Any(c => cycles.Any(cycle => cycle.Contains(c.Day) && cycle.Contains(o.Day))))
            .Select(o => new CycleOvulation(o.Day, (int)o.Value, false));
        return [.. confirmed.Concat(calculated).OrderBy(o => o.Day)];
    }

    private List<TemperatureCurve> ReadTemperatures(IReadOnlyList<StoredCycle> cycles, List<CycleOvulation> ovulations)
    {
        var temperatures = stored.GetDays(CycleKeys.Temperature, PersonalizedQueries.AllDays);
        if (temperatures.Count == 0 || cycles.Count == 0)
        {
            return [];
        }

        var running = new StoredCycle(cycles[^1].End, LongestRunningCycle, cycles[^1].Source);
        return
        [
            .. from cycle in cycles.Append(running).Reverse()
               let values = temperatures.Where(t => cycle.Contains(t.Day))
                   .Select(t => new CycleTemperature(t.Day.DayNumber - cycle.Start.DayNumber + 1, t.Value)).ToList()
               where values.Count >= FewestTemperatures
               select new TemperatureCurve(
                   cycle.Start,
                   cycle == running ? null : cycle.Length,
                   ovulations.Where(o => cycle.Contains(o.Day)).Select(o => (int?)o.CycleDay).FirstOrDefault(),
                   values),
        ];
    }

    private List<ExpectedCycle> Expect(
        PersonalSettings personal, DateOnly start, DateOnly today, List<int> lengths, IReadOnlyList<DailyValue> confirmed, List<int> lutealDays)
    {
        if (today.DayNumber - start.DayNumber > LongestRunningCycle)
        {
            return [];
        }

        var length = CycleForecast.ExpectedLength(personal.PeriodMethod, lengths);
        DateOnly? firstEnd = start.AddDays(length);
        if (personal.PeriodMethod == PeriodMethod.Ovulation)
        {
            if (lutealDays.Count == 0)
            {
                return [];
            }

            // Mensinator schneidet beide Durchschnitte ab.
            var luteal = (int)lutealDays.TakeLast(LatestOvulations).Average();
            length = (int)confirmed.TakeLast(LatestOvulations).Average(o => o.Value - 1) + luteal;
            var running = confirmed.Where(o => o.Day >= start).Select(o => (DateOnly?)o.Day).LastOrDefault();
            firstEnd = running?.AddDays(luteal) ?? start.AddDays(length);
        }

        var ovulation = new CalculatedOvulation(stored);
        var rises = ovulation.GetDays(personal with { OvulationMethod = OvulationMethod.Symptothermal }, PersonalizedQueries.AllDays, source: null)
            .Select(o => (int)o.Value + 1).ToList();
        var fertile = CycleForecast.FindFertileDays(personal.FertileMethod, lengths, rises);
        var expected = new List<ExpectedCycle>();
        for (var end = firstEnd.Value; expected.Count < ExpectedCycles; (start, end) = (end, end.AddDays(length)))
        {
            var ovulationDay = ExpectOvulation(personal, ovulation, confirmed, end.DayNumber - start.DayNumber);
            expected.Add(new ExpectedCycle(
                start,
                fertile is { } days ? start.AddDays(days.From - 1) : null,
                fertile?.Until is { } until ? start.AddDays(until - 1) : null,
                ovulationDay is { } day ? start.AddDays(day - 1) : null,
                end));
        }

        return expected;
    }

    /// <summary>Formeln, die den Eisprung erst im Nachhinein finden, geben für die Zukunft ihren Durchschnitt her.</summary>
    private static int? ExpectOvulation(PersonalSettings personal, CalculatedOvulation ovulation, IReadOnlyList<DailyValue> confirmed, int length) =>
        personal.OvulationMethod switch
        {
            OvulationMethod.FixedDays => OvulationCalculator.CycleDay(length, personal.LutealDays),
            OvulationMethod.ByCycleLength => OvulationCalculator.CycleDay(length, OvulationCalculator.LutealDaysFor(length)),
            OvulationMethod.PersonalAverage => OvulationCalculator.AverageCycleDay(confirmed.Select(o => o.Value), length),
            _ => OvulationCalculator.AverageCycleDay(ovulation.GetDays(personal, PersonalizedQueries.AllDays, source: null).Select(o => o.Value), length),
        };
}
