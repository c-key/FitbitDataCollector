using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <summary>Nimmt den gespeicherten BMI und rechnet ihn an den übrigen Tagen aus Gewicht und Größe aus.</summary>
internal sealed class CalculatedBmi(IHealthQueries stored) : ICalculatedMetric
{
    public const string Source = "berechnet";

    private const string Weight = "weight";

    public string Key => BodyMassIndex.Key;

    public string Group => "Körper";

    public string BasedOn => Weight;

    public bool Applies(PersonalSettings personal) => personal.HeightCm is not null;

    public Metric Describe(PersonalSettings personal) => personal.BmiFormula == BmiFormula.Trefethen
        ? BodyMassIndex.Metric with { Label = "BMI nach Trefethen", Unit = "kg/m^2,5" }
        : BodyMassIndex.Metric;

    public IReadOnlyList<DailyValue> GetDays(PersonalSettings personal, DayRange range, string? source)
    {
        var factor = Factor(personal);
        var known = stored.GetDays(Key, range, source).Select(d => Scale(d, factor, d.Source)).ToList();
        if (source is not null)
        {
            return known;
        }

        var days = known.Select(d => d.Day).ToHashSet();
        var perKilogram = BodyMassIndex.FromWeight(1, personal.HeightCm!.Value) * factor;
        return
        [
            .. known
                .Concat(stored.GetDays(Weight, range).Where(d => !days.Contains(d.Day)).Select(d => Scale(d, perKilogram, Source)))
                .OrderBy(d => d.Day),
        ];
    }

    public IEnumerable<ExportRow> Export(PersonalSettings personal, DayRange range, string? source)
    {
        var factor = Factor(personal);
        var known = stored.Export(Key, range, source).Select(r => r with { Value = r.Value * factor }).ToList();
        if (source is not null)
        {
            return known;
        }

        var days = known.Select(r => r.Time.Date).ToHashSet();
        var perKilogram = BodyMassIndex.FromWeight(1, personal.HeightCm!.Value) * factor;
        return known
            .Concat(stored.Export(Weight, range).Where(r => !days.Contains(r.Time.Date)).Select(r => new ExportRow(r.Time, r.Value * perKilogram, Source)))
            .OrderBy(r => r.Time.DateTime);
    }

    private static double Factor(PersonalSettings personal) =>
        personal.BmiFormula == BmiFormula.Trefethen ? BodyMassIndex.ToTrefethen(1, personal.HeightCm!.Value) : 1;

    private static DailyValue Scale(DailyValue day, double factor, string source) =>
        new(day.Day, day.Value * factor, day.Min * factor, day.Max * factor, source);
}
