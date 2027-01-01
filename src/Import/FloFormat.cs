using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>Datenexport der App Flo. Der Aufbau folgt dem Import, den Mensinator dafür mitbringt.</summary>
internal sealed class FloFormat : IHealthFileFormat
{
    private const string Source = "Flo";

    public string? ArchiveEntry => null;

    public IReadOnlyList<string> ArchiveExtras => [];

    public SourceCatalog Catalog { get; } = CycleFile.Catalog(Source, "flo", CycleFile.ConfirmedOvulation);

    public bool Matches(HealthFileContent content) =>
        content.Main.StartsWith('{') && content.Main.Contains("\"operationalData\"", StringComparison.Ordinal);

    public ImportedFile Read(HealthFileContent content, string? profile, TimeZoneInfo zone) => JsonExport.Read(content, Source, root =>
    {
        var data = root.GetProperty("operationalData");
        var file = new CycleFile(Source, zone);
        var (starts, ovulations) = (new List<DateOnly>(), new List<DateOnly>());
        var skipped = 0;
        foreach (var cycle in data.List("cycles"))
        {
            if (Values.Day(cycle.Text("period_start_date")) is not { } start
                || Values.Day(cycle.Text("period_end_date")) is not { } end || end.DayNumber - start.DayNumber is < 0 or > CycleFile.MaximumCycle)
            {
                skipped++;
                continue;
            }

            starts.Add(start);
            for (var day = start; day <= end; day = day.AddDays(1))
            {
                file.AddBleeding(day, null);
            }
        }

        foreach (var row in data.List("point_events_manual_v2"))
        {
            if (Values.Day(row.Text("date")) is not { } day)
            {
                skipped++;
                continue;
            }

            switch (row.Text("category"), row.Text("subcategory"))
            {
                case ("OvulationTest", "Positive") or ("Ovulation", "OtherMethods"):
                    ovulations.Add(day);
                    break;
                case ({ Length: > 0 } category, var subcategory):
                    file.Mark(day, NoteTopics.Symptom, subcategory.Length > 0 ? $"{category}: {subcategory}" : category);
                    break;
            }
        }

        IReadOnlyList<DateOnly> ordered = [.. starts.Distinct().Order()];
        file.AddConfirmedOvulations(ovulations, ordered);
        file.AddCycles(ordered);
        return file.ToFile(
            skipped,
            CycleFile.NoOvulation(Source),
            "Ein positiver Ovulationstest zählt als eingetragener Eisprung, so wie beim Import in Mensinator. Andere Einträge stehen mit ihren englischen Namen unter „Notizen und Symptome“.");
    });
}
