using System.Globalization;
using System.Text.Json;
using static HealthDataCollector.Http.JsonValues;

namespace HealthDataCollector.Garmin;

/// <summary>
/// Garmin nennt Zeiten je nach Antwort als Millisekunden seit 1970, als Text ohne Zone oder als Objekt mit Feld „date“.
/// Der Versatz steht nirgends, er ergibt sich aus dem Paar von GMT- und Ortszeit.
/// </summary>
internal static class GarminTime
{
    public static DateTimeOffset? Local(JsonElement element, string gmtPath, string localPath, TimeZoneInfo fallback)
    {
        if (Read(Find(element, gmtPath)) is not { } gmt)
        {
            return null;
        }

        return gmt.ToOffset(Offset(gmt, Read(Find(element, localPath)), fallback));
    }

    public static DateTimeOffset? Milliseconds(JsonElement element) =>
        element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var value) ? FromMilliseconds(value) : null;

    public static DateOnly? Day(JsonElement element, string path) =>
        Text(element, path) is { Length: >= 10 } text
        && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;

    private static TimeSpan Offset(DateTimeOffset gmt, DateTimeOffset? local, TimeZoneInfo fallback)
    {
        var difference = TimeSpan.FromMinutes(Math.Round(((local ?? gmt) - gmt).TotalMinutes));

        // Manche Antworten tragen in beiden Feldern dieselbe Zeit. Dann gilt die Zeitzone des Rechners.
        return difference == TimeSpan.Zero || difference.Duration() > TimeSpan.FromHours(14) ? fallback.GetUtcOffset(gmt) : difference;
    }

    private static DateTimeOffset? Read(JsonElement? element) => element switch
    {
        { ValueKind: JsonValueKind.Number } number => Milliseconds(number),
        { ValueKind: JsonValueKind.Object } wrapper => Read(Find(wrapper, "date")),
        { ValueKind: JsonValueKind.String } text => Parse(text.GetString()!),
        _ => null,
    };

    private static DateTimeOffset? Parse(string text)
    {
        if (long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var milliseconds))
        {
            return FromMilliseconds(milliseconds);
        }

        return DateTimeOffset.TryParse(
            text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : null;
    }

    private static DateTimeOffset? FromMilliseconds(long value) =>
        value is > 0 and < 7_258_118_400_000 ? DateTimeOffset.FromUnixTimeMilliseconds(value) : null;
}
