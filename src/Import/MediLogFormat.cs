using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>Sicherung (ZIP) oder CSV-Export der App MediLog. Von Tagebuch und Dokumenten kommt der Text mit, Anhänge nicht.</summary>
internal sealed class MediLogFormat : IHealthFileFormat
{
    private const string Source = "MediLog";

    private const string Profiles = "MediLog-Profiles.csv";
    private const string Tags = "MediLog-Tags.csv";
    private const string Metadata = "metadata.json";

    private const string Weight = "1";
    private const string BloodPressure = "2";
    private const string Diary = "3";
    private const string Fluid = "4";
    private const string Glucose = "5";
    private const string Temperature = "6";
    private const string Oximetry = "7";

    private static readonly Dictionary<string, string> Topics = new()
    {
        [Weight] = "Gewicht",
        [BloodPressure] = "Blutdruck",
        [Diary] = "Tagebuch",
        [Fluid] = "Trinken",
        [Glucose] = "Blutzucker",
        [Temperature] = "Temperatur",
        [Oximetry] = "Sauerstoffsättigung",
        ["8"] = "Dokument",
    };

    private const double KilogramsPerPound = 0.45359237;
    private const double MillilitersPerOunce = 29.5735;

    /// <summary>Umrechnung von mmol/l in mg/dl, derselbe Wert wie in MediLog.</summary>
    private const double GlucosePerMillimole = 18.016;

    public string? ArchiveEntry => "MediLog-Data.csv";

    public IReadOnlyList<string> ArchiveExtras => [Profiles, Tags, Metadata];

    public SourceCatalog Catalog { get; } = new(Source,
    [
        new DataType("medilog-vitals", "Vitalwerte", 1,
        [
            new Metric("blood_pressure_systolic", "Blutdruck systolisch", "mmHg", Aggregation.Average),
            new Metric("blood_pressure_diastolic", "Blutdruck diastolisch", "mmHg", Aggregation.Average),
            new Metric("blood_pressure_pulse", "Puls beim Blutdruckmessen", "bpm", Aggregation.Average),
            new Metric("blood_pressure_arrhythmia", "Blutdruckmessungen mit unregelmäßigem Herzschlag", "Anzahl", Aggregation.Sum),
            new Metric("blood_glucose", "Blutzucker", "mg/dl", Aggregation.Average),
            new Metric("blood_ketones", "Ketone im Blut", "mmol/l", Aggregation.Average),
            new Metric("body_temperature", "Körpertemperatur", "°C", Aggregation.Average),
            new Metric("spo2", "SpO2 im Verlauf", "%", Aggregation.Average),
            new Metric("heart_rate", "Puls", "bpm", Aggregation.Average),
        ]),
        new DataType("medilog-body", "Körper", 1,
        [
            new Metric("weight", "Gewicht", "kg", Aggregation.Average),
            new Metric("body_fat", "Körperfett", "%", Aggregation.Average),
        ]),
        new DataType("medilog-nutrition", "Ernährung", 1, [new Metric("hydration", "Trinkmenge", "ml", Aggregation.Sum)]),
    ]);

    public bool Matches(HealthFileContent content) => CsvTable.ParseHeader(content.Main).Has("timestamp", "type", "value1", "value2");

    public ImportedFile Read(HealthFileContent content, string? profile, TimeZoneInfo zone)
    {
        var rows = CsvTable.Parse(content.Main).Rows.Where(r => r["is_deleted"] is not ("true" or "1")).ToList();
        rows = ChooseProfile(rows, content, profile);
        var units = ReadUnits(content);
        var tags = ReadNames(content, Tags);
        var hints = new List<string>();
        if (units.Count == 0)
        {
            hints.Add("Die Datei nennt keine Einheiten. Blutzucker in mmol/l und Temperaturen in °F erkennt der Import an der Höhe der Werte, Gewicht gilt als kg, Trinkmenge als ml.");
        }

        bool UsesUnit(string type, string unit, bool guess) =>
            units.TryGetValue(type, out var used) ? used.Contains(unit, StringComparison.OrdinalIgnoreCase) : guess;

        var first = rows.ToLookup(r => r["type"], r => Values.Positive(r["value1"]) ?? 0);
        var factors = new Factors(
            UsesUnit(Weight, "lb", false) ? KilogramsPerPound : 1,
            UsesUnit(Fluid, "oz", false) ? MillilitersPerOunce : 1,
            // 35 mmol/l wären 630 mg/dl, und in mg/dl liegt auch eine Unterzuckerung über 35.
            UsesUnit(Glucose, "mmol", first[Glucose].DefaultIfEmpty().Max() < 35) ? GlucosePerMillimole : 1,
            UsesUnit(Temperature, "F", first[Temperature].DefaultIfEmpty().Max() > 60));

        var points = new List<DataPoint>();
        var notes = new List<Note>();
        var skipped = 0;
        foreach (var row in rows)
        {
            if (Values.Time(row["timestamp"]) is not { } time)
            {
                skipped++;
                continue;
            }

            var values = ReadValues(row, factors).Where(v => v.Value is not null).Select(v => new MetricValue(v.Key, v.Value!.Value)).ToList();
            if (values.Count > 0)
            {
                points.Add(Values.Point(time, zone, values));
            }

            if (ReadText(row, tags) is { Length: > 0 } text)
            {
                notes.Add(Values.Note(time, zone, Topics.GetValueOrDefault(row["type"], NoteTopics.General), text));
            }
        }

        return new ImportedFile(Source, points, skipped, notes, hints);
    }

    private static IEnumerable<(string Key, double? Value)> ReadValues(CsvRow row, Factors factors)
    {
        var (value1, value2, value3) = (Values.Positive(row["value1"]), Values.Positive(row["value2"]), Values.Positive(row["value3"]));
        return row["type"] switch
        {
            Weight => [("weight", Round(value1 * factors.Weight)), ("body_fat", value2)],
            BloodPressure =>
            [
                ("blood_pressure_systolic", value1),
                ("blood_pressure_diastolic", value2),
                ("blood_pressure_pulse", value3),
                ("blood_pressure_arrhythmia", row["value4"] == "1" ? 1 : null),
            ],
            Fluid => [("hydration", Round(value1 * factors.Fluid))],
            Glucose => [("blood_glucose", Round(value1 * factors.Glucose)), ("blood_ketones", value2)],
            Temperature => [("body_temperature", factors.IsFahrenheit ? Round((value1 - 32) / 1.8) : value1)],
            Oximetry => [("spo2", value1), ("heart_rate", value2)],
            _ => [],
        };
    }

    private static string ReadText(CsvRow row, ILookup<string, string> tags)
    {
        // So maskiert MediLog Zeilenumbrüche und Anführungszeichen. Im Tagebuch ist value2 das gewählte Emoji.
        var comment = row["comment"].Replace("\\n", "\n", StringComparison.Ordinal).Replace("&quot;", "\"", StringComparison.Ordinal).Trim();
        var emoji = row["type"] == Diary && Values.Number(row["value2"]) is null ? row["value2"] : "";
        var names = row["tags"].Split(':', StringSplitOptions.RemoveEmptyEntries).Select(id => tags[id].FirstOrDefault()).Where(n => n is { Length: > 0 }).ToList();
        var labels = names.Count > 0 ? $"[{string.Join(", ", names)}]" : "";
        return string.Join(' ', new[] { emoji, comment, labels }.Where(t => t.Length > 0));
    }

    private static ILookup<string, string> ReadNames(HealthFileContent content, string file) =>
        (content.Others.TryGetValue(file, out var text) ? CsvTable.Parse(text).Rows : []).ToLookup(r => r["uuid"], r => r["name"]);

    private static double? Round(double? value) => value is { } number ? Math.Round(number, 2) : null;

    private static List<CsvRow> ChooseProfile(List<CsvRow> rows, HealthFileContent content, string? profile)
    {
        var used = rows.Select(r => r["profile"]).Distinct().ToList();
        if (used.Count <= 1)
        {
            return rows;
        }

        if (profile is not null && used.Contains(profile))
        {
            return [.. rows.Where(r => r["profile"] == profile)];
        }

        var names = ReadNames(content, Profiles);
        throw new ProfileRequiredException(
            [.. used.Select((id, index) => new ImportProfile(id, names[id].FirstOrDefault(name => name.Length > 0) ?? $"Person {index + 1}"))]);
    }

    /// <summary>Die Sicherung beschreibt je Art der Messung die eingestellte Einheit, ein einzelner CSV-Export nicht.</summary>
    private static Dictionary<string, string> ReadUnits(HealthFileContent content)
    {
        var units = new Dictionary<string, string>();
        if (!content.Others.TryGetValue(Metadata, out var metadata))
        {
            return units;
        }

        try
        {
            using var document = JsonDocument.Parse(metadata);
            foreach (var type in document.RootElement.GetProperty("types").EnumerateArray())
            {
                if (type.GetProperty("fields").TryGetProperty("value1", out var field) && field.TryGetProperty("unit", out var unit))
                {
                    units[type.GetProperty("id").ToString()] = unit.ToString();
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // Ohne lesbare Beschreibung gelten die Annahmen wie beim einzelnen CSV.
            units.Clear();
        }

        return units;
    }

    private sealed record Factors(double Weight, double Fluid, double Glucose, bool IsFahrenheit);
}
