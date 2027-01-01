namespace HealthDataCollector.Core.Domain;

/// <summary>Alle Datentypen einer Quelle, z. B. Garmin oder einer App, deren Export sich einlesen lässt.</summary>
public sealed record SourceCatalog(string Source, IReadOnlyList<DataType> DataTypes);
