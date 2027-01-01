using System.Globalization;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>CSV-Export der App Drip. Den Eisprung grenzt sie symptothermal ein, siehe <see cref="Symptothermal"/>.</summary>
internal sealed class DripFormat : IHealthFileFormat
{
    private const string Source = "Drip";

    /// <summary>Ein Zyklus beginnt nach zwei Tagen ohne Blutung.</summary>
    private const int Gap = 2;

    private const string Position = "cervix_position";

    private static readonly (string Column, string Topic, string Text)[] Marks =
    [
        ("pain.cramps", NoteTopics.Symptom, "Krämpfe"),
        ("pain.ovulationPain", NoteTopics.Symptom, "Mittelschmerz"),
        ("pain.headache", NoteTopics.Symptom, "Kopfschmerzen"),
        ("pain.backache", NoteTopics.Symptom, "Rückenschmerzen"),
        ("pain.nausea", NoteTopics.Symptom, "Übelkeit"),
        ("pain.tenderBreasts", NoteTopics.Symptom, "Empfindliche Brüste"),
        ("pain.migraine", NoteTopics.Symptom, "Migräne"),
        ("pain.other", NoteTopics.Symptom, "Andere Schmerzen"),
        ("mood.happy", NoteTopics.Mood, "Glücklich"),
        ("mood.sad", NoteTopics.Mood, "Traurig"),
        ("mood.stressed", NoteTopics.Mood, "Gestresst"),
        ("mood.balanced", NoteTopics.Mood, "Ausgeglichen"),
        ("mood.fine", NoteTopics.Mood, "Gut"),
        ("mood.anxious", NoteTopics.Mood, "Ängstlich"),
        ("mood.energetic", NoteTopics.Mood, "Energiegeladen"),
        ("mood.fatigue", NoteTopics.Mood, "Müde"),
        ("mood.angry", NoteTopics.Mood, "Wütend"),
        ("mood.other", NoteTopics.Mood, "Andere Stimmung"),
        ("sex.solo", NoteTopics.Event, "Sex allein"),
        ("sex.partner", NoteTopics.Event, "Sex mit Partner"),
        ("sex.condom", NoteTopics.Event, "Kondom"),
        ("sex.pill", NoteTopics.Event, "Pille"),
        ("sex.iud", NoteTopics.Event, "Spirale"),
        ("sex.patch", NoteTopics.Event, "Verhütungspflaster"),
        ("sex.ring", NoteTopics.Event, "Verhütungsring"),
        ("sex.implant", NoteTopics.Event, "Hormonimplantat"),
        ("sex.diaphragm", NoteTopics.Event, "Diaphragma"),
        ("sex.none", NoteTopics.Event, "Ohne Verhütung"),
        ("sex.other", NoteTopics.Event, "Andere Verhütung"),
    ];

    private static readonly (string Column, string Topic)[] Texts =
    [
        ("note.value", NoteTopics.General),
        ("temperature.note", "Temperatur"),
        ("sex.note", NoteTopics.Event),
        ("pain.note", NoteTopics.Symptom),
        ("mood.note", NoteTopics.Mood),
    ];

    public string? ArchiveEntry => null;

    public IReadOnlyList<string> ArchiveExtras => [];

    public SourceCatalog Catalog { get; } = CycleFile.Catalog(
        Source,
        "drip",
        CycleMetrics.Ovulation,
        new Metric(CycleKeys.Temperature, "Temperatur nach dem Aufwachen", "°C", Aggregation.Average),
        new Metric(CycleKeys.Mucus, "Zervixschleim", "von 4", Aggregation.Average),
        new Metric(CycleKeys.CervixOpening, "Muttermund, geschlossen bis offen", "von 2", Aggregation.Average),
        new Metric(CycleKeys.CervixFirmness, "Muttermund, hart bis weich", "von 1", Aggregation.Average),
        new Metric(Position, "Muttermund, tief bis hoch", "von 2", Aggregation.Average));

    public bool Matches(HealthFileContent content) => CsvTable.ParseHeader(content.Main).Has("date", "temperature.value", "bleeding.value");

    public ImportedFile Read(HealthFileContent content, string? profile, TimeZoneInfo zone)
    {
        var file = new CycleFile(Source, zone);
        var bleeding = new List<DateOnly>();
        var signs = new SortedDictionary<DateOnly, BodySigns>();
        var skipped = 0;
        foreach (var row in CsvTable.Parse(content.Main).Rows)
        {
            if (Values.Day(row["date"]) is not { } day)
            {
                skipped++;
                continue;
            }

            if (ReadUnlessExcluded(file, row, day, "bleeding", "value", "Blutung") is { } strength)
            {
                // Drip zählt von 0 (Schmierblutung) bis 3 (stark).
                bleeding.Add(day);
                file.AddBleeding(day, strength + CycleFile.Spotting);
            }

            signs[day] = ReadSigns(file, row, day);
            AddNotes(file, row, day);
        }

        var starts = CycleFile.FindStarts(bleeding, Gap);
        file.AddCycles(starts, (start, length) =>
            Symptothermal.FindOvulation([.. signs.Values.Where(s => s.Day >= start && s.Day < start.AddDays(length))]) is { } day
                ? day.DayNumber - start.DayNumber + 1
                : null);
        return file.ToFile(
            skipped,
            "Drip speichert keinen Eisprung, die App berechnet ihn aus Temperatur und Zervixschleim oder Muttermund. Hier gelten dieselben Regeln. Gezeigt wird der Tag vor der ersten höheren Messung, und nur bei abgeschlossenen Zyklen.");
    }

    private static BodySigns ReadSigns(CycleFile file, CsvRow row, DateOnly day)
    {
        var temperature = ReadUnlessExcluded(file, row, day, "temperature", "value", "Temperatur");
        var mucus = ReadUnlessExcluded(file, row, day, "mucus", "value", "Zervixschleim");
        var opening = ReadUnlessExcluded(file, row, day, "cervix", "opening", "Muttermund");
        var firmness = opening is null ? null : Values.Number(row["cervix.firmness"]);
        var position = opening is null ? null : Values.Number(row["cervix.position"]);

        var time = TimeOnly.TryParseExact(row["temperature.time"], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var measured)
            ? measured
            : TimeOnly.MinValue;
        if (temperature is { } degrees)
        {
            file.Add(day.ToDateTime(time), CycleKeys.Temperature, degrees);
        }

        foreach (var (key, value) in new[] { (CycleKeys.Mucus, mucus), (CycleKeys.CervixOpening, opening), (CycleKeys.CervixFirmness, firmness), (Position, position) })
        {
            if (value is { } number)
            {
                file.Add(day, key, number);
            }
        }

        return new BodySigns(day, temperature, mucus, opening, firmness);
    }

    /// <summary>Was die Person in der App von der Auswertung ausgeschlossen hat, soll auch hier keine Kurve verfälschen.</summary>
    private static double? ReadUnlessExcluded(CycleFile file, CsvRow row, DateOnly day, string group, string field, string label)
    {
        var text = row[$"{group}.{field}"];
        if (Values.Number(text) is not { } value)
        {
            return null;
        }

        if (row[$"{group}.exclude"] != "true")
        {
            return value;
        }

        file.Mark(day, "Nicht gewertet", $"{label} {text}");
        return null;
    }

    private static void AddNotes(CycleFile file, CsvRow row, DateOnly day)
    {
        foreach (var (column, topic, text) in Marks)
        {
            if (row[column] == "true")
            {
                file.Mark(day, topic, text);
            }
        }

        if (row["desire.value"] is { Length: > 0 } desire)
        {
            file.Mark(day, NoteTopics.Mood, desire switch { "0" => "Wenig Lust", "1" => "Mittlere Lust", _ => "Viel Lust" });
        }

        foreach (var (column, topic) in Texts)
        {
            file.Write(day, topic, row[column]);
        }
    }
}
