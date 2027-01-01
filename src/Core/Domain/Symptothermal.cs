namespace HealthDataCollector.Core.Domain;

/// <summary>Körperzeichen eines Zyklustags. null heißt: nicht beobachtet.</summary>
/// <param name="Temperature">Temperatur nach dem Aufwachen in °C.</param>
/// <param name="Mucus">Zervixschleim von 0 (trocken) bis 4 (spinnbar oder nass).</param>
/// <param name="CervixOpening">0 heißt geschlossen.</param>
/// <param name="CervixFirmness">0 heißt hart.</param>
public sealed record BodySigns(DateOnly Day, double? Temperature, double? Mucus, double? CervixOpening, double? CervixFirmness);

/// <summary>
/// Symptothermale Auswertung eines Zyklus nach den Regeln der natürlichen Familienplanung, wie sie auch Drip anwendet:
/// Drei höhere Messungen folgen auf sechs niedrigere, und der Zervixschleim oder der Muttermund bestätigt den Anstieg.
/// </summary>
public static class Symptothermal
{
    private const int LowMeasurements = 6;
    private const int FollowingObservations = 3;

    /// <summary>Das Thermometer zählt in Schritten von 0,05 °C.</summary>
    private const double StepsPerDegree = 20;

    private const double ClearRise = 0.2;
    private const double Tolerance = 0.0001;
    private const double FertileMucus = 2;

    /// <summary>
    /// Die Regeln selbst grenzen den Eisprung nur ein. Als Tag gilt hier der vor der ersten höheren Messung,
    /// weil die Temperatur im Mittel einen Tag nach dem Eisprung steigt.
    /// </summary>
    /// <param name="cycle">Die Tage eines Zyklus in zeitlicher Folge.</param>
    public static DateOnly? FindOvulation(IReadOnlyList<BodySigns> cycle)
    {
        ArgumentNullException.ThrowIfNull(cycle);
        var temperatures = cycle.Where(d => d.Temperature is not null)
            .Select(d => (d.Day, Value: Math.Round(d.Temperature!.Value * StepsPerDegree, MidpointRounding.AwayFromZero) / StepsPerDegree))
            .ToList();
        for (var i = LowMeasurements; i < temperatures.Count; i++)
        {
            var line = temperatures[(i - LowMeasurements)..i].Max(t => t.Value);
            if (temperatures[i].Value > line && FindEnd([.. temperatures.Skip(i + 1).Take(FollowingObservations)], line) is { } end)
            {
                return IsConfirmedByMucus(cycle, end) || IsConfirmedByCervix(cycle, end) ? temperatures[i].Day.AddDays(-1) : null;
            }
        }

        return null;
    }

    /// <summary>Sucht den Tag, an dem der Anstieg nach der ersten höheren Messung feststeht.</summary>
    private static DateOnly? FindEnd(List<(DateOnly Day, double Value)> next, double line)
    {
        bool IsClear(int index) => next[index].Value - line >= ClearRise - Tolerance;

        if (next.Count < 2)
        {
            return null;
        }

        var low = next.Take(2).Count(t => t.Value <= line);
        if (low == 0 && IsClear(1))
        {
            return next[1].Day;
        }

        // Die beiden Ausnahmen: dritte Messung nicht deutlich genug, oder eine der beiden fällt noch einmal ab.
        return next.Count == FollowingObservations && ((low == 0 && next[2].Value > line) || (low == 1 && IsClear(2))) ? next[2].Day : null;
    }

    private static bool IsConfirmedByMucus(IReadOnlyList<BodySigns> cycle, DateOnly end)
    {
        var days = cycle.Where(d => d.Mucus is not null).ToList();
        var best = 0.0;
        for (var i = 0; i < days.Count; i++)
        {
            best = Math.Max(best, days[i].Mucus!.Value);
            if (best >= FertileMucus && days[i].Mucus >= best && StaysInfertile(days[(i + 1)..], end, d => d.Mucus < best))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsConfirmedByCervix(IReadOnlyList<BodySigns> cycle, DateOnly end)
    {
        static bool IsClosedAndHard(BodySigns day) => day is { CervixOpening: 0, CervixFirmness: 0 };

        var days = cycle.Where(d => d is { CervixOpening: not null, CervixFirmness: not null }).ToList();
        return days.Index().Any(d => !IsClosedAndHard(d.Item) && StaysInfertile(days[(d.Index + 1)..], end, IsClosedAndHard));
    }

    /// <summary>Nach dem Höhepunkt folgen drei unfruchtbare Beobachtungen, und bis der Anstieg feststeht, kommt keine andere.</summary>
    private static bool StaysInfertile(List<BodySigns> after, DateOnly end, Func<BodySigns, bool> isInfertile) =>
        after.Count >= FollowingObservations && after.Where((d, index) => index < FollowingObservations || d.Day <= end).All(isInfertile);
}
