namespace HealthDataCollector.Core.Domain;

/// <summary>Woraus sich der Beginn der nächsten Periode ergibt.</summary>
public enum PeriodMethod
{
    /// <summary>Durchschnitt aller Zyklen, gerundet, wie in Drip und Blue Moon.</summary>
    Average,

    /// <summary>Durchschnitt der letzten fünf Zyklen, abgeschnitten, wie in Mensinator.</summary>
    LatestAverage,

    /// <summary>Eingetragener Eisprung plus die eigene mittlere zweite Hälfte, die zweite Rechenart in Mensinator.</summary>
    Ovulation,
}

/// <summary>Welche Tage als fruchtbar gelten.</summary>
public enum FertileMethod
{
    /// <summary>Kürzester Zyklus minus 18 bis längster minus 11, so rechnet Periodical.</summary>
    Ogino,

    /// <summary>Kürzester Zyklus minus 17 bis längster minus 13.</summary>
    Knaus,

    /// <summary>Tag 8 bis 19, nur bei Zyklen von 26 bis 32 Tagen.</summary>
    StandardDays,

    /// <summary>Tag 11 bis 20, so zeigt es Blue Moon bei jeder Zykluslänge.</summary>
    Days11To20,

    /// <summary>Beginn nach der Minus-8-Regel der symptothermalen Methode, wie in Drip.</summary>
    Symptothermal,
}

/// <param name="Deviation">Standardabweichung der Länge in Tagen, null bei nur einem Zyklus.</param>
public sealed record CycleStatistics(int Cycles, double AverageLength, int Shortest, int Longest, double? Deviation)
{
    /// <returns>null ohne Zyklen.</returns>
    public static CycleStatistics? From(IReadOnlyCollection<int> lengths)
    {
        ArgumentNullException.ThrowIfNull(lengths);
        if (lengths.Count == 0)
        {
            return null;
        }

        var average = lengths.Average();
        double? deviation = lengths.Count > 1 ? Math.Sqrt(lengths.Sum(l => Math.Pow(l - average, 2)) / (lengths.Count - 1)) : null;
        return new CycleStatistics(lengths.Count, average, lengths.Min(), lengths.Max(), deviation);
    }
}

/// <summary>Zyklustage von bis. Until ist null, wenn sich das Ende erst im Zyklus selbst zeigt.</summary>
public readonly record struct FertileDays(int From, int? Until);

public static class CycleForecast
{
    /// <summary>So viele der letzten Zyklen zählen für kürzesten und längsten.</summary>
    private const int CyclesForFertileDays = 12;

    private const int CyclesForLatestAverage = 5;
    private const int FewestCyclesForMargin = 3;

    /// <summary>Ab dieser Streuung nimmt Drip zwei statt einen Tag Spielraum.</summary>
    private const double RegularDeviation = 1.5;

    /// <summary>Ohne zwölf ausgewertete Zyklen gelten die ersten fünf Tage als unfruchtbar.</summary>
    private const int FirstFertileDay = 6;

    /// <param name="lengths">Die ältesten zuerst.</param>
    public static int ExpectedLength(PeriodMethod method, IReadOnlyList<int> lengths) => method == PeriodMethod.LatestAverage
        ? (int)lengths.TakeLast(CyclesForLatestAverage).Average()
        : (int)Math.Round(lengths.Average(), MidpointRounding.AwayFromZero);

    /// <summary>Um so viele Tage früher oder später kann die Periode nach der Regel von Drip beginnen.</summary>
    /// <returns>null bei weniger als drei Zyklen.</returns>
    public static int? Margin(CycleStatistics statistics)
    {
        ArgumentNullException.ThrowIfNull(statistics);
        return statistics.Cycles < FewestCyclesForMargin ? null : statistics.Deviation < RegularDeviation ? 1 : 2;
    }

    /// <param name="lengths">Die ältesten zuerst.</param>
    /// <param name="temperatureRises">Zyklustage der ersten höheren Messung, die ältesten zuerst.</param>
    /// <returns>null, wenn die Regel auf diese Zyklen nicht passt.</returns>
    public static FertileDays? FindFertileDays(FertileMethod method, IReadOnlyList<int> lengths, IReadOnlyList<int> temperatureRises)
    {
        var latest = lengths.TakeLast(CyclesForFertileDays).ToList();
        var (shortest, longest) = (latest.Min(), latest.Max());
        return method switch
        {
            FertileMethod.Ogino => Between(shortest - 18, longest - 11),
            FertileMethod.Knaus => Between(shortest - 17, longest - 13),
            FertileMethod.StandardDays => shortest >= 26 && longest <= 32 ? new FertileDays(8, 19) : null,
            FertileMethod.Days11To20 => new FertileDays(11, 20),
            _ => FromTemperature([.. temperatureRises.TakeLast(CyclesForFertileDays)]),
        };
    }

    private static FertileDays? Between(int from, int until) => until < 1 ? null : new FertileDays(Math.Max(from, 1), until);

    /// <summary>Der letzte unfruchtbare Tag liegt acht Tage vor dem frühesten Anstieg. Vor dem zwölften Zyklus darf das die fünf Tage nur verkürzen.</summary>
    private static FertileDays? FromTemperature(List<int> rises)
    {
        if (rises.Count == 0)
        {
            return null;
        }

        var first = Math.Max(rises.Min() - 7, 1);
        return new FertileDays(rises.Count < CyclesForFertileDays ? Math.Min(first, FirstFertileDay) : first, null);
    }
}
