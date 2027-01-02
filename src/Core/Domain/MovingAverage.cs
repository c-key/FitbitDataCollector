namespace HealthDataCollector.Core.Domain;

/// <summary>Glättet Tageswerte. Eine lange Lücke trennt die Linie, sonst zeigte sie Wochen an, in denen niemand gemessen hat.</summary>
public static class MovingAverage
{
    private const int FewestValues = 3;
    private const int ShortestGap = 7;
    private const int UsualGaps = 3;

    /// <summary>
    /// So viele Tage dürfen zwischen zwei Werten liegen, bevor die Linie abreißt: eine Woche,
    /// bei seltenen Messungen das Dreifache des üblichen Abstands.
    /// </summary>
    /// <param name="days">Aufsteigend.</param>
    public static int LongestGap(IReadOnlyList<DateOnly> days)
    {
        ArgumentNullException.ThrowIfNull(days);
        return days.Count < 2
            ? ShortestGap
            : Math.Max(ShortestGap, (int)(UsualGaps * Statistics.Median(days.Zip(days.Skip(1), (a, b) => (double)(b.DayNumber - a.DayNumber)))));
    }

    /// <summary>Der Durchschnitt aus dem Tag und den Tagen davor.</summary>
    /// <param name="days">Aufsteigend.</param>
    /// <param name="window">Anzahl Tage einschließlich des Tags selbst.</param>
    /// <returns>Je Tag ein Wert, null bei weniger als drei Werten seit der letzten Lücke oder im Zeitfenster.</returns>
    public static IReadOnlyList<double?> Of(IReadOnlyList<(DateOnly Day, double Value)> days, int window, int longestGap)
    {
        ArgumentNullException.ThrowIfNull(days);
        var result = new List<double?>(days.Count);
        var first = 0;
        for (var i = 0; i < days.Count; i++)
        {
            if (i > 0 && days[i].Day.DayNumber - days[i - 1].Day.DayNumber > longestGap)
            {
                first = i;
            }

            while (days[i].Day.DayNumber - days[first].Day.DayNumber >= window)
            {
                first++;
            }

            var count = i - first + 1;
            result.Add(count < FewestValues ? null : days.Skip(first).Take(count).Average(d => d.Value));
        }

        return result;
    }
}
