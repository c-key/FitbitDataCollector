namespace HealthDataCollector.Core.Domain;

/// <summary>Kennzahlen, die einzelne Ausreißer aushalten.</summary>
public static class Statistics
{
    /// <summary>Macht den mittleren Abstand vom Median bei Normalverteilung mit der Standardabweichung vergleichbar.</summary>
    private const double DeviationFactor = 1.4826;

    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    /// <returns>Streuung um den Median. 0, wenn mehr als die Hälfte der Werte gleich ist.</returns>
    public static double Spread(IReadOnlyCollection<double> values)
    {
        var median = Median(values);
        return DeviationFactor * Median(values.Select(v => Math.Abs(v - median)));
    }

    public static double StandardDeviation(IReadOnlyCollection<double> values)
    {
        var mean = values.Average();
        return Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1));
    }

    /// <summary>Rangkorrelation nach Spearman: -1 (gegenläufig) bis 1 (gleichläufig).</summary>
    /// <returns>null, wenn sich eine der beiden Reihen nie ändert.</returns>
    public static double? Correlate(IReadOnlyList<double> first, IReadOnlyList<double> second)
    {
        var (x, y) = (Rank(first), Rank(second));
        var mean = (first.Count + 1) / 2.0;
        var (product, squareX, squareY) = (0.0, 0.0, 0.0);
        for (var i = 0; i < first.Count; i++)
        {
            product += (x[i] - mean) * (y[i] - mean);
            squareX += (x[i] - mean) * (x[i] - mean);
            squareY += (y[i] - mean) * (y[i] - mean);
        }

        return squareX > 0 && squareY > 0 ? Math.Clamp(product / Math.Sqrt(squareX * squareY), -1, 1) : null;
    }

    /// <summary>
    /// Wie oft ein mindestens so starker Zusammenhang durch Zufall entstünde, 0 bis 1.
    /// Näherung über die Fisher-Transformation mit dem Faktor 1,06 für Ränge (Fieller et al. 1957).
    /// </summary>
    public static double ChanceOf(double correlation, int pairs) =>
        ErrorFunctionComplement(Math.Atanh(Math.Abs(correlation)) * Math.Sqrt((pairs - 3) / 1.06) / Math.Sqrt(2));

    /// <summary>
    /// Wählt bei vielen Prüfungen aus, was übrig bleibt, damit höchstens <paramref name="share"/> der Treffer Zufall sind
    /// (Benjamini und Hochberg 1995).
    /// </summary>
    /// <returns>Die größte noch zulässige Wahrscheinlichkeit, 0 ohne Treffer.</returns>
    public static double ThresholdFor(IEnumerable<double> chances, double share)
    {
        var sorted = chances.Order().ToList();
        return sorted.Where((chance, index) => chance <= share * (index + 1) / sorted.Count).LastOrDefault();
    }

    /// <summary>Gleiche Werte teilen sich den mittleren Rang.</summary>
    private static double[] Rank(IReadOnlyList<double> values)
    {
        var ranks = new double[values.Count];
        var next = 1;
        foreach (var group in Enumerable.Range(0, values.Count).GroupBy(i => values[i]).OrderBy(g => g.Key))
        {
            var count = group.Count();
            foreach (var index in group)
            {
                ranks[index] = next + ((count - 1) / 2.0);
            }

            next += count;
        }

        return ranks;
    }

    /// <summary>Formel 7.1.26 aus Abramowitz und Stegun, Fehler unter 1,5e-7.</summary>
    private static double ErrorFunctionComplement(double x)
    {
        var t = 1 / (1 + (0.3275911 * x));
        return t * (0.254829592 + (t * (-0.284496736 + (t * (1.421413741 + (t * (-1.453152027 + (t * 1.061405429)))))))) * Math.Exp(-x * x);
    }
}
