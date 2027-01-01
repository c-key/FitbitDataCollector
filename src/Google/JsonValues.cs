using System.Globalization;
using System.Text.Json;

namespace HealthDataCollector.Google;

/// <summary>
/// Liest Werte aus Google-JSON. Google liefert int64 als Zeichenkette und Dauern als „90s“,
/// fehlende Felder ergeben null.
/// </summary>
internal static class JsonValues
{
    public static JsonElement? Find(JsonElement element, string path)
    {
        foreach (var name in path.Split('.'))
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return null;
            }
        }

        return element;
    }

    public static string? Text(JsonElement element, string path) =>
        Find(element, path) is { ValueKind: JsonValueKind.String } found ? found.GetString() : null;

    public static double? Number(JsonElement element, string path) => Find(element, path) switch
    {
        { ValueKind: JsonValueKind.Number } number => number.GetDouble(),
        { ValueKind: JsonValueKind.String } text => ParseFinite(text.GetString()),
        _ => null,
    };

    public static double? Seconds(JsonElement element, string path) =>
        Text(element, path) is { } text && text.EndsWith('s') ? ParseFinite(text[..^1]) : null;

    public static DateTimeOffset? Timestamp(JsonElement element, string path) =>
        DateTimeOffset.TryParse(Text(element, path), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;

    /// <summary>Zeitpunkt mit dem Versatz, der beim Messen galt.</summary>
    public static DateTimeOffset? LocalTimestamp(JsonElement element, string timePath, string offsetPath) =>
        Timestamp(element, timePath)?.ToOffset(TimeSpan.FromMinutes(Math.Round((Seconds(element, offsetPath) ?? 0) / 60)));

    /// <summary>Wert aus dem Listeneintrag, dessen Feld <paramref name="key"/> gleich <paramref name="expected"/> ist.</summary>
    public static double? Single(JsonElement element, string listPath, string key, string expected, string valuePath)
    {
        if (Find(element, listPath) is not { ValueKind: JsonValueKind.Array } list)
        {
            return null;
        }

        foreach (var item in list.EnumerateArray())
        {
            if (Text(item, key) == expected)
            {
                return Number(item, valuePath);
            }
        }

        return null;
    }

    private static double? ParseFinite(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value
            : null;
}
