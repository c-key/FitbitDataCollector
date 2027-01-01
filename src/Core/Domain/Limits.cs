namespace HealthDataCollector.Core.Domain;

/// <summary>Richtwerte einer Messreihe. Zwischen Warnung und Grenze liegt der Warnbereich. Leer heißt: keine Markierung.</summary>
public sealed record Limits(double? Low = null, double? LowWarning = null, double? HighWarning = null, double? High = null)
{
    public static Limits None { get; } = new();

    /// <summary>Die Werte steigen in der Reihenfolge untere Grenze, untere Warnung, obere Warnung, obere Grenze.</summary>
    public bool IsValid
    {
        get
        {
            var set = new[] { Low, LowWarning, HighWarning, High }.OfType<double>().ToList();
            return set.TrueForAll(double.IsFinite) && set.Zip(set.Skip(1)).All(pair => pair.First < pair.Second);
        }
    }
}
