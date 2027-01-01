using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>Datenexport der App Clue. Der Aufbau folgt dem Import, den Mensinator dafür mitbringt.</summary>
internal sealed class ClueFormat : IHealthFileFormat
{
    private const string Source = "Clue";
    private const int Gap = 4;

    private static readonly Dictionary<string, int> Strengths = new()
    {
        ["spotting"] = CycleFile.Spotting,
        ["light"] = CycleFile.Light,
        ["medium"] = CycleFile.Medium,
        ["heavy"] = CycleFile.Heavy,
        ["very_heavy"] = CycleFile.Heavy,
    };

    public string? ArchiveEntry => null;

    public IReadOnlyList<string> ArchiveExtras => [];

    public SourceCatalog Catalog { get; } = CycleFile.Catalog(Source, "clue", CycleFile.ConfirmedOvulation);

    public bool Matches(HealthFileContent content) =>
        content.Main.StartsWith('[')
        && content.Main.Contains("\"type\"", StringComparison.Ordinal)
        && content.Main.Contains("\"date\"", StringComparison.Ordinal);

    public ImportedFile Read(HealthFileContent content, string? profile, TimeZoneInfo zone) => JsonExport.Read(content, Source, root =>
    {
        var file = new CycleFile(Source, zone);
        var (bleeding, ovulations) = (new List<DateOnly>(), new List<DateOnly>());
        var skipped = 0;
        foreach (var row in root.EnumerateArray())
        {
            if (Values.Day(row.Text("date")) is not { } day)
            {
                skipped++;
                continue;
            }

            var type = row.Text("type");
            var options = ReadOptions(row);
            if (type == "period")
            {
                bleeding.Add(day);
                file.AddBleeding(day, Strengths.TryGetValue(options.FirstOrDefault() ?? "", out var strength) ? strength : null);
            }
            else if (type == "tests" && options.Contains("ovulation_positive"))
            {
                ovulations.Add(day);
            }
            else if (options.Count > 0)
            {
                file.Mark(day, NoteTopics.Symptom, $"{type}: {string.Join(", ", options)}".Replace('_', ' '));
            }
        }

        var starts = CycleFile.FindStarts(bleeding, Gap);
        file.AddConfirmedOvulations(ovulations, starts);
        file.AddCycles(starts);
        return file.ToFile(
            skipped,
            CycleFile.NoOvulation(Source),
            "Ein positiver Ovulationstest zählt als eingetragener Eisprung, so wie beim Import in Mensinator. Andere Einträge stehen mit ihren englischen Namen unter „Notizen und Symptome“.");
    });

    /// <summary>Je nach Art steht dort ein Objekt oder eine Liste.</summary>
    private static List<string> ReadOptions(JsonElement row)
    {
        if (!row.TryGetProperty("value", out var value))
        {
            return [];
        }

        var entries = value.ValueKind switch
        {
            JsonValueKind.Array => value.EnumerateArray(),
            JsonValueKind.Object => Enumerable.Repeat(value, 1),
            _ => [],
        };
        return [.. entries.Where(e => e.ValueKind == JsonValueKind.Object).Select(e => e.Text("option")).Where(o => o.Length > 0)];
    }
}
