using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>Sicherung der App Blue Moon. Sie berechnet keinen Eisprung.</summary>
internal sealed class BlueMoonFormat : IHealthFileFormat
{
    private const string Source = "Blue Moon";

    /// <summary>Eine Periode beginnt, wenn die letzte Blutung mehr als vier Tage her ist.</summary>
    private const int Gap = 4;

    private static readonly Dictionary<string, int> Strengths = new()
    {
        ["SPOTTING"] = CycleFile.Spotting,
        ["LIGHT"] = CycleFile.Light,
        ["MEDIUM"] = CycleFile.Medium,
        ["HEAVY"] = CycleFile.Heavy,
    };

    private static readonly Dictionary<string, string> Names = new()
    {
        ["SOLO"] = "Sex allein",
        ["PARTNER"] = "Sex mit Partner",
        ["GROUP"] = "Sex in der Gruppe",
        ["NONE"] = "Ohne Verhütung",
        ["PILL"] = "Pille",
        ["CONDOM"] = "Kondom",
        ["IUD"] = "Spirale",
        ["PATCH"] = "Verhütungspflaster",
        ["RING"] = "Verhütungsring",
        ["IMPLANT"] = "Hormonimplantat",
        ["DIAPHRAGM"] = "Diaphragma",
        ["OTHER"] = "Andere Verhütung",
    };

    public string? ArchiveEntry => null;

    public IReadOnlyList<string> ArchiveExtras => [];

    public SourceCatalog Catalog { get; } = CycleFile.Catalog(Source, "blue-moon");

    public bool Matches(HealthFileContent content) =>
        content.Main.StartsWith('{') && content.Main.Contains("\"bleedings\"", StringComparison.Ordinal);

    public ImportedFile Read(HealthFileContent content, string? profile, TimeZoneInfo zone) => JsonExport.Read(content, Source, root =>
    {
        var file = new CycleFile(Source, zone);
        var bleeding = new List<DateOnly>();
        var skipped = 0;
        foreach (var row in root.List("bleedings"))
        {
            if (Values.Day(row.Text("date")) is not { } day)
            {
                skipped++;
                continue;
            }

            bleeding.Add(day);
            file.AddBleeding(day, Strengths.TryGetValue(row.Text("strength"), out var strength) ? strength : null);
        }

        foreach (var row in root.List("sexualActivity"))
        {
            if (Values.Day(row.Text("date")) is not { } day)
            {
                skipped++;
                continue;
            }

            foreach (var name in row.List("contraceptives").Select(c => c.ToString()).Prepend(row.Text("type")))
            {
                file.Mark(day, NoteTopics.Event, Names.GetValueOrDefault(name, name));
            }
        }

        foreach (var row in root.List("pills"))
        {
            if (Values.Day(row.Text("date")) is not { } day)
            {
                skipped++;
                continue;
            }

            file.Mark(day, NoteTopics.Event, (row.Text("taken"), row.Text("isSubstitute")) switch
            {
                ("False", _) => "Pille nicht genommen",
                (_, "True") => "Ersatzpille genommen",
                _ => "Pille genommen",
            });
        }

        file.AddCycles(CycleFile.FindStarts(bleeding, Gap));
        return file.ToFile(skipped, CycleFile.NoOvulation(Source));
    });
}
