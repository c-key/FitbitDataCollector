namespace HealthDataCollector.Core.Domain;

/// <summary>Einordnung durch die Uhr, kein ärztlicher Befund.</summary>
public enum EcgResult
{
    Unknown,
    SinusRhythm,
    AtrialFibrillation,
    Inconclusive,
    HighHeartRate,
    LowHeartRate,
    Unreadable,
    NotAnalyzed,
}

/// <param name="Hertz">Messwerte je Sekunde, 0 ohne Kurve.</param>
/// <param name="Millivolts">Die Kurve der Ableitung I. Leer, wenn die Quelle keine geliefert hat.</param>
public sealed record Electrocardiogram(
    DateTime Start,
    EcgResult Result,
    double? AverageHeartRate,
    string? Device,
    int Hertz,
    IReadOnlyList<double> Millivolts)
{
    public double Seconds => Hertz > 0 ? (double)Millivolts.Count / Hertz : 0;
}
