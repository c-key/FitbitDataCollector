using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>Sammelt, was eine Zyklus-App exportiert, und rechnet Zyklen aus den Blutungstagen aus.</summary>
internal sealed class CycleFile(string source, TimeZoneInfo zone)
{
    /// <summary>Stufen für die Stärke der Blutung, für alle Apps gleich.</summary>
    public const int Spotting = 1;
    public const int Light = 2;
    public const int Medium = 3;
    public const int Heavy = 4;

    /// <summary>Längere Abstände sind fehlende Einträge oder Pausen, kein Zyklus. Die Grenze stammt aus Drip.</summary>
    public const int MaximumCycle = 99;

    public const string IntensityKey = "period_intensity";

    private readonly SortedDictionary<DateTime, Dictionary<string, double>> _values = [];
    private readonly SortedDictionary<DateTime, Dictionary<string, List<string>>> _marks = [];
    private readonly List<Note> _notes = [];

    public static Metric Bleeding { get; } = new(CycleKeys.Bleeding, "Tage mit Blutung", "Anzahl", Aggregation.Sum);

    public static Metric Intensity { get; } = new(IntensityKey, "Stärke der Blutung", "von 4", Aggregation.Average);

    public static Metric ConfirmedOvulation { get; } = new(CycleKeys.ConfirmedOvulation, "Eisprung, eingetragen für Zyklustag", "Tag", Aggregation.Average);

    /// <summary>Was fast jede App liefert: Zyklen, Blutung und ihre Stärke.</summary>
    public static SourceCatalog Catalog(string source, string id, params ReadOnlySpan<Metric> additional) =>
        new(source, [new DataType(id, CycleMetrics.Group, 1, [CycleMetrics.Length, Bleeding, CycleMetrics.BleedingLength, Intensity, .. additional])]);

    /// <summary>Ein zweiter Wert zur selben Zeit ersetzt den ersten.</summary>
    public void Add(DateTime time, string metricKey, double value)
    {
        if (!_values.TryGetValue(time, out var values))
        {
            _values[time] = values = [];
        }

        values[metricKey] = value;
    }

    public void Add(DateOnly day, string metricKey, double value) => Add(Midnight(day), metricKey, value);

    public void AddBleeding(DateOnly day, double? intensity)
    {
        Add(day, CycleKeys.Bleeding, 1);
        if (intensity is { } value)
        {
            Add(day, IntensityKey, value);
        }
    }

    /// <summary>Ein Stichwort. Alle zum selben Thema und Tag ergeben eine Notiz.</summary>
    public void Mark(DateOnly day, string topic, string text)
    {
        if (!_marks.TryGetValue(Midnight(day), out var topics))
        {
            _marks[Midnight(day)] = topics = [];
        }

        if (!topics.TryGetValue(topic, out var texts))
        {
            topics[topic] = texts = [];
        }

        if (!texts.Contains(text))
        {
            texts.Add(text);
        }
    }

    /// <summary>Freier Text. Leerer zählt nicht.</summary>
    public void Write(DateOnly day, string topic, string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            _notes.Add(Values.Note(Midnight(day), zone, topic, text));
        }
    }

    /// <summary>Trägt Eisprünge mit ihrem Zyklustag ein. Ohne Beginn davor gibt es keinen, dann bleibt eine Notiz.</summary>
    public IReadOnlyList<(DateOnly Day, int CycleDay)> AddConfirmedOvulations(IEnumerable<DateOnly> days, IReadOnlyList<DateOnly> starts)
    {
        var confirmed = new List<(DateOnly Day, int CycleDay)>();
        foreach (var day in days.Distinct().Order())
        {
            var start = starts.LastOrDefault(s => s <= day);
            var cycleDay = day.DayNumber - start.DayNumber + 1;
            if (start == default || cycleDay > MaximumCycle)
            {
                Mark(day, NoteTopics.Event, "Eisprung eingetragen");
                continue;
            }

            confirmed.Add((day, cycleDay));
            Add(day, CycleKeys.ConfirmedOvulation, cycleDay);
        }

        return confirmed;
    }

    /// <summary>Ein Blutungstag beginnt einen Zyklus, wenn der vorige länger als <paramref name="gap"/> Tage her ist.</summary>
    public static IReadOnlyList<DateOnly> FindStarts(IEnumerable<DateOnly> bleedingDays, int gap)
    {
        var days = bleedingDays.Distinct().Order().ToList();
        return [.. days.Where((day, index) => index == 0 || day.DayNumber - days[index - 1].DayNumber > gap)];
    }

    /// <param name="ovulation">Der Zyklustag des Eisprungs nach der Formel der App, null ohne Ergebnis.</param>
    public void AddCycles(IReadOnlyList<DateOnly> starts, Func<DateOnly, int, int?>? ovulation = null)
    {
        foreach (var (start, next) in starts.Zip(starts.Skip(1)))
        {
            var length = next.DayNumber - start.DayNumber;
            if (length <= MaximumCycle)
            {
                AddCycle(start, length, ovulation?.Invoke(start, length));
            }
        }
    }

    public void AddCycle(DateOnly start, int length, int? ovulation)
    {
        Add(start, CycleKeys.Length, length);
        if (ovulation is { } cycleDay)
        {
            Add(start.AddDays(cycleDay - 1), CycleKeys.Ovulation, cycleDay);
        }
    }

    public ImportedFile ToFile(int skipped, params IReadOnlyList<string> hints) =>
        new(
            source,
            [.. _values.Select(v => Values.Point(v.Key, zone, [.. v.Value.Select(m => new MetricValue(m.Key, m.Value))]))],
            skipped,
            [
                .. _marks.SelectMany(day => day.Value.Select(topic => Values.Note(day.Key, zone, topic.Key, string.Join(", ", topic.Value)))),
                .. _notes,
            ],
            hints);

    public static string NoOvulation(string source) =>
        $"{source} exportiert keinen berechneten Eisprung. Wähle in den Einstellungen eine Formel, dann rechnet der Collector ihn aus.";

    private static DateTime Midnight(DateOnly day) => day.ToDateTime(TimeOnly.MinValue);
}
