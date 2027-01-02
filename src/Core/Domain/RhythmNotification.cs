namespace HealthDataCollector.Core.Domain;

/// <summary>Die Uhr meldet Anzeichen für Vorhofflimmern. Das ist kein ärztlicher Befund.</summary>
/// <param name="Windows">Anzahl der auffälligen Abschnitte. Sie können sich überschneiden.</param>
/// <param name="LowestHeartRate">null, wenn die Quelle keine einzelnen Herzschläge nennt.</param>
public sealed record RhythmNotification(
    DateTime Start,
    DateTime End,
    int Windows,
    double? LowestHeartRate,
    double? HighestHeartRate,
    string? Device);
