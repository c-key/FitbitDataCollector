using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>Sicherung der App Mensinator. Den Eisprung sagt sie aus dem Durchschnitt der eingetragenen voraus.</summary>
internal sealed class MensinatorFormat : IHealthFileFormat
{
    private const string Source = "Mensinator";

    /// <summary>Die Stärke der Blutung ist in dieser App ein Symptom.</summary>
    private static readonly Dictionary<string, int> Flows = new()
    {
        ["Light_Flow"] = CycleFile.Light,
        ["Medium_Flow"] = CycleFile.Medium,
        ["Heavy_Flow"] = CycleFile.Heavy,
    };

    public string? ArchiveEntry => null;

    public IReadOnlyList<string> ArchiveExtras => [];

    public SourceCatalog Catalog { get; } = CycleFile.Catalog(Source, "mensinator", CycleMetrics.Ovulation, CycleFile.ConfirmedOvulation);

    public bool Matches(HealthFileContent content) =>
        content.Main.StartsWith('{') && content.Main.Contains("\"symptom_date\"", StringComparison.Ordinal);

    public ImportedFile Read(HealthFileContent content, string? profile, TimeZoneInfo zone) => JsonExport.Read(content, Source, root =>
    {
        var file = new CycleFile(Source, zone);
        var skipped = 0;
        var starts = new SortedDictionary<string, DateOnly>(StringComparer.Ordinal);
        foreach (var row in root.List("periods"))
        {
            if (Values.Day(row.Text("date")) is not { } day)
            {
                skipped++;
                continue;
            }

            file.AddBleeding(day, null);
            var period = row.Text("period_id");
            starts[period] = starts.TryGetValue(period, out var first) && first < day ? first : day;
        }

        var names = root.List("symptoms").ToLookup(s => s.Text("id"), s => s.Text("symptom_name"));
        foreach (var row in root.List("symptom_date"))
        {
            if (Values.Day(row.Text("symptom_date")) is not { } day || names[row.Text("symptom_id")].FirstOrDefault() is not { Length: > 0 } name)
            {
                skipped++;
            }
            else if (Flows.TryGetValue(name, out var intensity))
            {
                file.Add(day, CycleFile.IntensityKey, intensity);
            }
            else
            {
                file.Mark(day, NoteTopics.Symptom, name.Replace('_', ' '));
            }
        }

        IReadOnlyList<DateOnly> ordered = [.. starts.Values.Order()];
        var confirmed = file.AddConfirmedOvulations(root.List("ovulations").Select(o => Values.Day(o.Text("date"))).OfType<DateOnly>(), ordered);
        file.AddCycles(ordered, (start, length) =>
            OvulationCalculator.AverageCycleDay(confirmed.Where(o => o.Day < start).Select(o => (double)o.CycleDay), length));
        return file.ToFile(
            skipped,
            "Mensinator sagt den Eisprung aus dem Durchschnitt der letzten fünf eingetragenen voraus. Hier gilt dieselbe Formel. Sie braucht mindestens zwei Einträge vor dem Zyklus.");
    });
}
