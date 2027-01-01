using System.Text.Json;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

internal static class JsonExport
{
    /// <summary>Liest eine JSON-Datei. Fehlt etwas oder hat es den falschen Typ, gilt die Datei als beschädigt.</summary>
    public static ImportedFile Read(HealthFileContent content, string source, Func<JsonElement, ImportedFile> read)
    {
        try
        {
            using var document = JsonDocument.Parse(content.Main);
            return read(document.RootElement);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new ImportException($"Die Datei ist keine lesbare Sicherung aus {source}.", exception);
        }
    }

    /// <returns>Leer, wenn die Eigenschaft fehlt oder null ist.</returns>
    public static string Text(this JsonElement row, string name) => row.TryGetProperty(name, out var value) ? value.ToString() : "";

    /// <returns>Leer, wenn die Liste fehlt.</returns>
    public static IReadOnlyList<JsonElement> List(this JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? [.. value.EnumerateArray()] : [];
}
