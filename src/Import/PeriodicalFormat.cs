using System.Globalization;
using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>
/// Sicherung der App Periodical. Sie enthält nur Periodentage. Den Eisprung berechnet die App beim Anzeigen,
/// deshalb rechnet der Import ihn genauso aus: Länge des Zyklus minus eine feste Zahl Tage.
/// Andere Formeln bietet die Seite Einstellungen, sie gehen von der gespeicherten Zykluslänge aus.
/// </summary>
internal sealed class PeriodicalFormat : IHealthFileFormat
{
    private const string Source = "Periodical";

    private const string PeriodStart = "1";
    private const string PeriodDay = "2";

    /// <summary>Beginn nach einer Pause, zum Beispiel einer Schwangerschaft. Der Zyklus davor zählt nicht.</summary>
    private const string PeriodStartWithoutCalculation = "12";

    private const int DefaultLutealDays = 14;
    private const int DefaultMaximumCycle = 183;
    private const int SmallestMaximumCycle = 60;

    public string? ArchiveEntry => null;

    public IReadOnlyList<string> ArchiveExtras => [];

    public SourceCatalog Catalog { get; } = new(Source,
    [
        new DataType("periodical", "Zyklus", 1,
        [
            new Metric(CycleKeys.Ovulation, "Eisprung, berechnet für Zyklustag", "Tag", Aggregation.Average),
            new Metric(CycleKeys.Length, "Zykluslänge", "Tage", Aggregation.Average),
            new Metric("period_intensity", "Stärke der Blutung", "von 4", Aggregation.Average),
        ]),
    ]);

    public bool Matches(HealthFileContent content) => content.Main.StartsWith('[');

    public ImportedFile Read(HealthFileContent content, string? profile, TimeZoneInfo zone)
    {
        try
        {
            using var document = JsonDocument.Parse(content.Main);
            return Read(document.RootElement, zone);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new ImportException("Die Datei ist keine lesbare Sicherung aus Periodical.", exception);
        }
    }

    private static ImportedFile Read(JsonElement root, TimeZoneInfo zone)
    {
        var tables = root.EnumerateArray().SelectMany(t => t.EnumerateObject()).ToLookup(t => t.Name, t => t.Value);
        if (!tables.Contains("data"))
        {
            throw new ImportException("Die Datei ist keine lesbare Sicherung aus Periodical.");
        }

        var rows = tables["data"].SelectMany(t => t.EnumerateArray()).ToList();
        var days = new SortedDictionary<DateOnly, (string Type, double? Intensity)>();
        var skipped = 0;
        foreach (var row in rows)
        {
            if (!DateOnly.TryParseExact(Text(row, "eventdate"), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                skipped++;
            }
            else if (Text(row, "eventtype") is PeriodStart or PeriodDay or PeriodStartWithoutCalculation)
            {
                days.TryAdd(day, (Text(row, "eventtype"), Values.Positive(Text(row, "intensity"))));
            }
        }

        var options = tables["options"].SelectMany(t => t.EnumerateArray()).ToLookup(o => Text(o, "name"), o => Text(o, "value"));
        var luteal = Option(options["luteal_length"], DefaultLutealDays);
        var maximum = Math.Max(Option(options["maximum_cycle_length"], DefaultMaximumCycle), SmallestMaximumCycle);

        var values = new List<(DateOnly Day, MetricValue Value)>();
        foreach (var (day, entry) in days)
        {
            if (entry.Intensity is { } intensity)
            {
                values.Add((day, new MetricValue("period_intensity", intensity)));
            }
        }

        AddCycles(values, days, luteal, maximum);
        var points = values
            .GroupBy(v => v.Day, v => v.Value)
            .Select(g => Values.Point(g.Key.ToDateTime(TimeOnly.MinValue), zone, [.. g]))
            .ToList();
        return new ImportedFile(Source, points, skipped,
        [
            $"Periodical speichert keinen Eisprung, die App berechnet ihn. Hier gilt dieselbe Formel: Zykluslänge minus {luteal} Tage. Für den laufenden Zyklus fehlt er deshalb noch. Andere Formeln stehen in den Einstellungen.",
            "Symptome und Notizen sind nicht übernommen.",
        ]);
    }

    private static void AddCycles(
        List<(DateOnly Day, MetricValue Value)> values, SortedDictionary<DateOnly, (string Type, double? Intensity)> days, int luteal, int maximum)
    {
        var starts = days.Where(d => d.Value.Type != PeriodDay).ToList();
        foreach (var (start, next) in starts.Zip(starts.Skip(1)))
        {
            var length = next.Key.DayNumber - start.Key.DayNumber;
            if (next.Value.Type == PeriodStartWithoutCalculation || length > maximum)
            {
                continue;
            }

            values.Add((start.Key, new MetricValue(CycleKeys.Length, length)));
            var cycleDay = length - luteal;
            var ovulation = start.Key.AddDays(cycleDay - 1);
            if (ovulation > days.Keys.Last(d => d < next.Key))
            {
                values.Add((ovulation, new MetricValue(CycleKeys.Ovulation, cycleDay)));
            }
        }
    }

    private static int Option(IEnumerable<string> values, int fallback) =>
        int.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : fallback;

    private static string Text(JsonElement row, string name) => row.TryGetProperty(name, out var value) ? value.ToString() : "";
}
