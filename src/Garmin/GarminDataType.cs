using System.Text.Json;
using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Garmin;

/// <param name="Value">Liest den Messwert aus dem Eintrag der Antwort.</param>
internal sealed record GarminMetric(Metric Metric, Func<JsonElement, double?> Value);

/// <summary>Übersetzt einen Datentyp des Kerns in die Garmin Personal API.</summary>
/// <param name="Path">Adresse für einen Zeitraum, beide Tage eingeschlossen.</param>
/// <param name="Read">Zerlegt die Antwort in Datenpunkte.</param>
internal sealed record GarminDataType(
    string Id,
    string Group,
    int ChunkDays,
    IReadOnlyList<GarminMetric> Metrics,
    Func<string, string, string> Path,
    Func<GarminDataType, JsonElement, TimeZoneInfo, IEnumerable<DataPoint>> Read)
{
    /// <summary>Die Antwort enthält nur einen Tag, ein Zeitraum braucht also eine Anfrage je Tag.</summary>
    public bool OneDayPerRequest { get; init; }

    /// <summary>Größer als 0, wenn die Liste in Seiten kommt.</summary>
    public int PageSize { get; init; }

    /// <summary>
    /// Adresse der Einzelheiten zu einer Kennung aus der Liste. Gesetzt liest <see cref="Read"/> diese Antworten statt der Liste.
    /// </summary>
    public Func<string, string>? DetailPath { get; init; }

    /// <summary>
    /// Nur wenige Konten haben diese Daten. Sind der erste und der letzte Tag eines Zeitraums leer, entfallen die Anfragen dazwischen.
    /// </summary>
    public bool IsOptional { get; init; }

    /// <summary>Davor hat Garmin für diesen Datentyp keine Werte.</summary>
    public DateOnly Since { get; init; }

    public DataType ToDomain() => new(Id, Group, ChunkDays, [.. Metrics.Select(m => m.Metric)]);

    public IReadOnlyList<MetricValue> ReadValues(JsonElement entry) =>
    [
        .. from metric in Metrics
           let value = metric.Value(entry)
           where value is not null
           select new MetricValue(metric.Metric.Key, value.Value),
    ];
}
