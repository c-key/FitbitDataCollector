using FitbitDataCollector.Core.Domain;

namespace FitbitDataCollector.Core.Ports;

/// <summary>Leseseite des Speichers, zugeschnitten auf Diagramme und Export.</summary>
public interface IHealthQueries
{
    IReadOnlyList<MetricOverview> GetMetrics();

    /// <returns>null bei unbekannter Messreihe.</returns>
    Series? GetSeries(string metricKey, DateTime localFrom, DateTime localTo, int maxPoints);

    IReadOnlyList<StoredRecord> GetRecords(string dataTypeId, DayRange range, int limit);

    string? GetTrack(string exerciseName);

    /// <summary>Liest zeilenweise, damit auch Jahre an Pulsdaten nicht in den Speicher müssen.</summary>
    IEnumerable<ExportRow> Export(string metricKey, DayRange range);

    IReadOnlyList<TypeOutcome> GetOutcomes();
}

public sealed record MetricOverview(Metric Metric, string Group, DateOnly FirstDay, DateOnly LastDay, double LastDayValue);

/// <summary>Verdichtete Messreihe. Bei <see cref="Aggregation.Sum"/> steht in Value die Summe, sonst der Mittelwert.</summary>
/// <param name="BucketSeconds">Breite eines Punkts, 86400 heißt Tageswerte.</param>
public sealed record Series(Metric Metric, int BucketSeconds, IReadOnlyList<SeriesPoint> Points);

public readonly record struct SeriesPoint(DateTime LocalTime, double Value, double Min, double Max);

public sealed record StoredRecord(string? Name, DateTime LocalStart, DateTime LocalEnd, string Json, bool HasTrack);

public readonly record struct ExportRow(DateTimeOffset Time, double Value);

public sealed record TypeOutcome(string DataTypeId, DateOnly? From, DateOnly? Until, DateTimeOffset? LastSuccess, string? LastError);
