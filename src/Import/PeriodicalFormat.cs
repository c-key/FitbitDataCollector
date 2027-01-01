using System.Globalization;
using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>
/// Sicherung der App Periodical. Den Eisprung berechnet die App beim Anzeigen,
/// deshalb rechnet der Import ihn genauso aus: Länge des Zyklus minus eine feste Zahl Tage.
/// </summary>
internal sealed class PeriodicalFormat : IHealthFileFormat
{
    private const string Source = "Periodical";

    private const string PeriodStart = "1";
    private const string PeriodDay = "2";

    /// <summary>Beginn nach einer Pause, zum Beispiel einer Schwangerschaft. Der Zyklus davor zählt nicht.</summary>
    private const string PeriodStartWithoutCalculation = "12";

    private const int DefaultMaximumCycle = 183;
    private const int SmallestMaximumCycle = 60;

    /// <summary>Die Datei nennt nur Nummern. Die Namen stehen in der App.</summary>
    private static readonly Dictionary<string, (string Topic, string Text)> Symptoms = new()
    {
        ["1"] = (NoteTopics.Event, "Geschlechtsverkehr"),
        ["2"] = (NoteTopics.Symptom, "Krämpfe"),
        ["3"] = (NoteTopics.Symptom, "Rückenschmerzen"),
        ["4"] = (NoteTopics.Symptom, "Mittelschmerz links"),
        ["5"] = (NoteTopics.Symptom, "Mittelschmerz rechts"),
        ["6"] = (NoteTopics.Symptom, "Brustschmerzen"),
        ["7"] = (NoteTopics.Symptom, "Candida"),
        ["8"] = (NoteTopics.Symptom, "Ausfluss"),
        ["9"] = (NoteTopics.Symptom, "Starke Blutung"),
        ["10"] = (NoteTopics.Symptom, "Temperaturschwankungen"),
        ["11"] = (NoteTopics.Symptom, "Pickel"),
        ["12"] = (NoteTopics.Symptom, "Blähungen"),
        ["13"] = (NoteTopics.Symptom, "Ohnmacht"),
        ["14"] = (NoteTopics.Mood, "Mürrisch"),
        ["15"] = (NoteTopics.Symptom, "Übelkeit"),
        ["16"] = (NoteTopics.Symptom, "Heißhunger"),
        ["17"] = (NoteTopics.Symptom, "Kopfschmerzen oder Migräne"),
        ["18"] = (NoteTopics.Event, "Pille genommen"),
        ["19"] = (NoteTopics.Symptom, "Zwischenblutung"),
        ["20"] = (NoteTopics.Mood, "Müde"),
        ["21"] = (NoteTopics.Mood, "Energiegeladen"),
        ["22"] = (NoteTopics.Mood, "Traurig"),
        ["23"] = (NoteTopics.Mood, "Gereizt"),
    };

    public string? ArchiveEntry => null;

    public IReadOnlyList<string> ArchiveExtras => [];

    public SourceCatalog Catalog { get; } = CycleFile.Catalog(Source, "periodical", CycleMetrics.Ovulation);

    public bool Matches(HealthFileContent content) =>
        content.Main.StartsWith('[') && content.Main.Contains("\"data\"", StringComparison.Ordinal);

    public ImportedFile Read(HealthFileContent content, string? profile, TimeZoneInfo zone) =>
        JsonExport.Read(content, Source, root => Read(root, zone));

    private static ImportedFile Read(JsonElement root, TimeZoneInfo zone)
    {
        var tables = root.EnumerateArray().SelectMany(t => t.EnumerateObject()).ToLookup(t => t.Name, t => t.Value);
        var file = new CycleFile(Source, zone);
        var days = new SortedDictionary<DateOnly, string>();
        var skipped = 0;

        IEnumerable<(JsonElement Row, DateOnly Day)> Rows(string table)
        {
            foreach (var row in tables[table].SelectMany(t => t.EnumerateArray()))
            {
                if (DateOnly.TryParseExact(row.Text("eventdate"), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                {
                    yield return (row, day);
                }
                else
                {
                    skipped++;
                }
            }
        }

        foreach (var (row, day) in Rows("data"))
        {
            if (row.Text("eventtype") is PeriodStart or PeriodDay or PeriodStartWithoutCalculation && days.TryAdd(day, row.Text("eventtype")))
            {
                file.AddBleeding(day, Values.Positive(row.Text("intensity")));
            }
        }

        foreach (var (row, day) in Rows("symptoms"))
        {
            var (topic, text) = Symptoms.GetValueOrDefault(row.Text("symptom"), (NoteTopics.Symptom, $"Symptom {row.Text("symptom")}"));
            file.Mark(day, topic, text);
        }

        foreach (var (row, day) in Rows("notes"))
        {
            file.Write(day, NoteTopics.General, row.Text("content"));
        }

        var options = tables["options"].SelectMany(t => t.EnumerateArray()).ToLookup(o => o.Text("name"), o => o.Text("value"));
        var luteal = Option(options["luteal_length"], OvulationCalculator.DefaultLutealDays);
        AddCycles(file, days, luteal, Math.Max(Option(options["maximum_cycle_length"], DefaultMaximumCycle), SmallestMaximumCycle));
        return file.ToFile(
            skipped,
            $"Periodical speichert keinen Eisprung, die App berechnet ihn. Hier gilt dieselbe Formel: Zykluslänge minus {luteal} Tage. Für den laufenden Zyklus fehlt er deshalb noch. Andere Formeln stehen in den Einstellungen.");
    }

    private static void AddCycles(CycleFile file, SortedDictionary<DateOnly, string> days, int luteal, int maximum)
    {
        var starts = days.Where(d => d.Value != PeriodDay).ToList();
        foreach (var (start, next) in starts.Zip(starts.Skip(1)))
        {
            var length = next.Key.DayNumber - start.Key.DayNumber;
            if (next.Value == PeriodStartWithoutCalculation || length > maximum)
            {
                continue;
            }

            var cycleDay = OvulationCalculator.CycleDay(length, luteal);
            var lastBleeding = days.Keys.Last(d => d < next.Key);
            file.AddCycle(start.Key, length, cycleDay is { } day && start.Key.AddDays(day - 1) > lastBleeding ? day : null);
        }
    }

    private static int Option(IEnumerable<string> values, int fallback) =>
        int.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : fallback;
}
