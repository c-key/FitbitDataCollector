namespace FitbitDataCollector.Core.Domain;

public readonly record struct MetricValue(string MetricKey, double Value);

/// <summary>
/// Ein Datenpunkt in Ortszeit. Die Ortszeit ist die führende Zeit, weil ein Tag dort endet, wo man geschlafen hat,
/// und nicht um Mitternacht UTC. Mit <paramref name="OffsetMinutes"/> bleibt die UTC-Zeit berechenbar.
/// </summary>
/// <param name="LocalTime">Zeitpunkt, dem die Messwerte zugeordnet sind (bei Schlaf das Ende).</param>
/// <param name="Name">Kennung bei der Quelle, falls sie eine vergibt.</param>
/// <param name="Json">Original der Quelle, falls es aufgehoben werden soll.</param>
/// <param name="HasTrack">Training mit GPS-Strecke, die sich gesondert abrufen lässt.</param>
public sealed record DataPoint(
    DateTime LocalTime,
    DateTime LocalStart,
    DateTime LocalEnd,
    int OffsetMinutes,
    string? Name,
    IReadOnlyList<MetricValue> Values,
    string? Json,
    bool HasTrack = false)
{
    public DateOnly Day => DateOnly.FromDateTime(LocalTime);
}
