using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <param name="Margin">Spielraum für den Beginn in Tagen, null bei zu wenig Zyklen.</param>
/// <param name="Expected">Der laufende und die nächsten beiden Zyklen. Leer, wenn die gewählte Formel kein Ergebnis hat.</param>
public sealed record Outlook(
    CycleStatistics Statistics, double? AverageBleeding, double? AverageLutealDays, int? Margin, IReadOnlyList<ExpectedCycle> Expected);

/// <param name="FertileUntil">null, wenn sich das Ende erst im Zyklus selbst zeigt.</param>
public sealed record ExpectedCycle(DateOnly Start, DateOnly? FertileFrom, DateOnly? FertileUntil, DateOnly? Ovulation, DateOnly NextPeriod);

/// <summary>Statistik der Zyklen und Vorhersage nach den gewählten Formeln. Gespeichert wird davon nichts.</summary>
public sealed class CycleOutlook(IHealthQueries stored, ISettingsStore settings)
{
    private const int ExpectedCycles = 3;

    /// <summary>Danach fehlt wahrscheinlich ein Eintrag, dann wäre jede Vorhersage falsch.</summary>
    private const int LongestRunningCycle = 99;

    private const int LatestOvulations = 5;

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
            CycleForecast.Margin(statistics),
            Expect(personal, cycles[^1].End, today, lengths, confirmed, lutealDays));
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
