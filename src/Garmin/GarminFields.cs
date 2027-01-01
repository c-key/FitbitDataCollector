using System.Text.Json;
using System.Text.RegularExpressions;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Garmin;

/// <summary>Vergleicht Antworten mit den Feldnamen aus Garmins Beschreibung der Personal API.</summary>
internal static partial class GarminFields
{
    /// <summary>
    /// Feldnamen je Datentyp. Datentypen, die dieselbe Antwort lesen wie ein anderer, fehlen.
    /// Für „max-metrics“ gibt es keine Beschreibung, dort stehen die gelesenen Felder.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> Documented { get; } = Load();

    public static IReadOnlyList<ResponseField> FindUndocumented(string typeId, JsonElement root)
    {
        var found = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        Walk(root, "", Documented[typeId], isUnknown: false, found);
        return [.. found.Select(f => new ResponseField(f.Key, string.Join(" oder ", f.Value)))];
    }

    private static void Walk(
        JsonElement element, string path, IReadOnlySet<string> documented, bool isUnknown, SortedDictionary<string, SortedSet<string>> found)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var field in element.EnumerateObject())
            {
                var isNew = isUnknown || !documented.Contains(field.Name);
                var name = documented.Contains(field.Name) || PlainName().IsMatch(field.Name) ? field.Name : "<verdeckt>";
                Visit(field.Value, path.Length == 0 ? name : $"{path}.{name}", isNew);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                Visit(item, $"{path}[]", isUnknown);
            }
        }

        void Visit(JsonElement child, string childPath, bool isNew)
        {
            if (isNew)
            {
                if (!found.TryGetValue(childPath, out var kinds))
                {
                    found.Add(childPath, kinds = new SortedSet<string>(StringComparer.Ordinal));
                }

                kinds.Add(Describe(child.ValueKind));
            }

            Walk(child, childPath, documented, isNew, found);
        }
    }

    private static string Describe(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Object => "Objekt",
        JsonValueKind.Array => "Liste",
        JsonValueKind.String => "Text",
        JsonValueKind.Number => "Zahl",
        JsonValueKind.Null => "leer",
        _ => "Ja/Nein",
    };

    private static Dictionary<string, IReadOnlySet<string>> Load()
    {
        using var stream = typeof(GarminFields).Assembly.GetManifestResourceStream("garmin-fields.txt")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(": ", 2))
            .ToDictionary(parts => parts[0], parts => (IReadOnlySet<string>)parts[1].Split(' ').ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>Ein Schlüssel mit Datum, Kennung oder freiem Text wäre selbst schon ein Wert. Erlaubt sind Namen mit höchstens drei Ziffern am Stück.</summary>
    [GeneratedRegex(@"^(?!.*[0-9]{4})[A-Za-z_][A-Za-z0-9_]{0,59}$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();
}
