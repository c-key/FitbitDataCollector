using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Core.Ports;

/// <summary>
/// Leseseite des Speichers, zugeschnitten auf Diagramme und Export.
/// Ohne Angabe einer Quelle gilt je Tag die ranghöchste, die an diesem Tag Werte hat. Die übrigen füllen so die Lücken,
/// und kein Wert zählt doppelt.
/// </summary>
public interface IHealthQueries
{
    /// <summary>Alle Messreihen mit Daten. Source ist die ranghöchste Quelle, der Zeitraum gilt für alle zusammen.</summary>
    IReadOnlyList<MetricOverview> GetMetrics();

    /// <summary>Jede Quelle jeder Messreihe mit Daten, die ranghöchste zuerst.</summary>
    IReadOnlyList<MetricSource> GetSources();

    /// <param name="source">Nur diese Quelle.</param>
    /// <returns>null bei unbekannter Messreihe.</returns>
    Series? GetSeries(string metricKey, DateTime localFrom, DateTime localTo, int maxPoints, string? source = null);

    /// <param name="source">Nur diese Quelle.</param>
    IReadOnlyList<DailyValue> GetDays(string metricKey, DayRange range, string? source = null);

    /// <summary>Notizen, Symptome und Ereignisse aus importierten Dateien, die neuesten zuerst.</summary>
    IReadOnlyList<StoredNote> GetNotes(DayRange range, int limit);

    IReadOnlyList<StoredRecord> GetRecords(string dataTypeId, DayRange range, int limit);

    StoredRecord? GetRecord(string dataTypeId, string name);

    string? GetTrack(string exerciseName);

    /// <summary>Liest zeilenweise, damit auch Jahre an Pulsdaten nicht in den Speicher müssen.</summary>
    /// <param name="source">Nur diese Quelle.</param>
    IEnumerable<ExportRow> Export(string metricKey, DayRange range, string? source = null);

    IReadOnlyList<TypeOutcome> GetOutcomes();

    /// <summary>In welchem Takt die Werte am jeweils letzten Tag mit Daten kamen.</summary>
    IReadOnlyList<Cadence> GetCadences();
}

public sealed record MetricOverview(Metric Metric, string Group, string Source, DateOnly FirstDay, DateOnly LastDay, double LastDayValue);

/// <param name="IsImported">Kommt aus einer Exportdatei, nicht aus dem Abruf.</param>
public sealed record MetricSource(string MetricKey, string Source, bool IsImported, DateOnly FirstDay, DateOnly LastDay);

/// <summary>Verdichtete Messreihe. Bei <see cref="Aggregation.Sum"/> steht in Value die Summe, sonst der Mittelwert.</summary>
/// <param name="BucketSeconds">Breite eines Punkts, 86400 heißt Tageswerte.</param>
public sealed record Series(Metric Metric, int BucketSeconds, IReadOnlyList<SeriesPoint> Points);

public readonly record struct SeriesPoint(DateTime LocalTime, double Value, double Min, double Max, string Source);

/// <summary>Ein Tageswert, je nach Messreihe Mittelwert oder Summe.</summary>
public readonly record struct DailyValue(DateOnly Day, double Value, double Min, double Max, string Source);

public sealed record StoredNote(DateTime LocalTime, string Topic, string Text, string Source);

public sealed record StoredRecord(string? Name, DateTime LocalStart, DateTime LocalEnd, int OffsetMinutes, string Json, bool HasTrack);

public readonly record struct ExportRow(DateTimeOffset Time, double Value, string Source);

/// <param name="ValuesPerDay">Anzahl Werte am letzten Tag mit Daten.</param>
/// <param name="Seconds">Häufigster Abstand zweier Werte, null bei nur einem Wert.</param>
/// <param name="TotalValues">Anzahl aller gespeicherten Werte.</param>
public sealed record Cadence(string DataTypeId, long ValuesPerDay, long? Seconds, long TotalValues);

public sealed record TypeOutcome(string DataTypeId, DateOnly? From, DateOnly? Until, DateTimeOffset? LastSuccess, string? LastError);
