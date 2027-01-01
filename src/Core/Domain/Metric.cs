namespace HealthDataCollector.Core.Domain;

public enum Aggregation
{
    Average,
    Sum,
}

/// <summary>Eine Messreihe, z. B. Puls in bpm.</summary>
public sealed record Metric(string Key, string Label, string Unit, Aggregation Aggregation);

/// <summary>Was die Quelle in einem Stück liefert. Ein Datentyp kann mehrere Messreihen enthalten.</summary>
/// <param name="ChunkDays">Tage je Abruf. Klein bei Typen mit vielen Punkten pro Tag.</param>
/// <param name="IsBeta">Die Quelle kann Aufbau und Werte noch ändern.</param>
public sealed record DataType(string Id, string Group, int ChunkDays, IReadOnlyList<Metric> Metrics, bool IsBeta = false);
