using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>CSV-Export der Waagen-App openScale, Version 2 und 3.</summary>
internal sealed class OpenScaleFormat : IHealthFileFormat
{
    private const string Source = "openScale";
    private const string MuscleMass = "muscle_mass";

    public string? ArchiveEntry => "measurements.csv";

    public IReadOnlyList<string> ArchiveExtras => [];

    public SourceCatalog Catalog { get; } = new(Source,
    [
        new DataType("openscale-body", "Körper", 1,
        [
            Average("weight", "Gewicht", "kg"),
            Average("bmi", "BMI", "kg/m²"),
            Average("body_fat", "Körperfett", "%"),
            Average("body_water", "Körperwasser", "%"),
            Average(MuscleMass, "Muskelmasse", "kg"),
            Average("bone_mass", "Knochenmasse", "kg"),
            Average("visceral_fat", "Viszeralfett", "Stufe"),
            Average("lean_mass", "Fettfreie Masse", "kg"),
            Average("body_protein", "Körpereiweiß", "%"),
            Average("basal_metabolic_rate", "Grundumsatz", "kcal"),
            Average("waist_circumference", "Taillenumfang", "cm"),
            Average("hip_circumference", "Hüftumfang", "cm"),
            Average("chest_circumference", "Brustumfang", "cm"),
            Average("thigh_circumference", "Oberschenkelumfang", "cm"),
            Average("biceps_circumference", "Bizepsumfang", "cm"),
            Average("neck_circumference", "Halsumfang", "cm"),
        ]),
        new DataType("openscale-vitals", "Vitalwerte", 1, [Average("heart_rate", "Puls", "bpm")]),
    ]);

    /// <summary>Spalten der Versionen 3 und 2 mit ihrer Messreihe. Die Muskelmasse fehlt hier, weil die App sie in Prozent angibt.</summary>
    private static readonly Dictionary<string, string> Columns = new()
    {
        ["WEIGHT"] = "weight",
        ["BMI"] = "bmi",
        ["BODY_FAT"] = "body_fat",
        ["WATER"] = "body_water",
        ["BONE"] = "bone_mass",
        ["VISCERAL_FAT"] = "visceral_fat",
        ["LBM"] = "lean_mass",
        ["PROTEIN"] = "body_protein",
        ["BMR"] = "basal_metabolic_rate",
        ["WAIST"] = "waist_circumference",
        ["HIPS"] = "hip_circumference",
        ["CHEST"] = "chest_circumference",
        ["THIGH"] = "thigh_circumference",
        ["BICEPS"] = "biceps_circumference",
        ["NECK"] = "neck_circumference",
        ["HEART_RATE"] = "heart_rate",
        ["weight"] = "weight",
        ["fat"] = "body_fat",
        ["water"] = "body_water",
        ["bone"] = "bone_mass",
        ["visceralFat"] = "visceral_fat",
        ["lbm"] = "lean_mass",
        ["waist"] = "waist_circumference",
        ["hip"] = "hip_circumference",
        ["chest"] = "chest_circumference",
        ["thigh"] = "thigh_circumference",
        ["biceps"] = "biceps_circumference",
        ["neck"] = "neck_circumference",
    };

    private static readonly string[] Described = ["DATE", "TIME", "SOURCE", "COMMENT", "MUSCLE", "dateTime", "comment", "muscle"];

    public bool Matches(HealthFileContent content)
    {
        var header = CsvTable.ParseHeader(content.Main);
        return header.Has("DATE", "TIME", "WEIGHT") || header.Has("dateTime", "weight");
    }

    public ImportedFile Read(HealthFileContent content, string? profile, TimeZoneInfo zone)
    {
        var table = CsvTable.Parse(content.Main);
        var points = new List<DataPoint>();
        var skipped = 0;
        foreach (var row in table.Rows)
        {
            if ((Values.Time(row["dateTime"]) ?? Values.Time($"{row["DATE"]} {row["TIME"]}")) is not { } time)
            {
                skipped++;
                continue;
            }

            var values = ReadValues(row);
            if (values.Count > 0)
            {
                points.Add(Values.Point(time, zone, values));
            }
        }

        var notes = new List<string> { "openScale nennt keine Einheiten. Angenommen sind kg, cm und %, so wie die App ab Werk eingestellt ist." };
        var ignored = table.Columns
            .Where(c => !Columns.ContainsKey(c) && !Described.Contains(c) && table.Rows.Any(r => Values.Positive(r[c]) is not null))
            .ToList();
        if (ignored.Count > 0)
        {
            notes.Add($"Nicht übernommen: {string.Join(", ", ignored)}.");
        }

        return new ImportedFile(Source, points, skipped, notes);
    }

    private static List<MetricValue> ReadValues(CsvRow row)
    {
        var values = new List<MetricValue>();
        foreach (var (column, metric) in Columns)
        {
            if (Values.Positive(row[column]) is { } value)
            {
                values.Add(new MetricValue(metric, value));
            }
        }

        var weight = Values.Positive(row["WEIGHT"]) ?? Values.Positive(row["weight"]);
        var percent = Values.Positive(row["MUSCLE"]) ?? Values.Positive(row["muscle"]);
        if (weight * percent is { } product)
        {
            values.Add(new MetricValue(MuscleMass, Math.Round(product / 100, 2)));
        }

        return values;
    }

    private static Metric Average(string key, string label, string unit) => new(key, label, unit, Aggregation.Average);
}
