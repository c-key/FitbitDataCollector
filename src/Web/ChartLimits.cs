using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Web;

/// <summary>Richtwerte einer Messreihe in der Konfiguration. Leer heißt: keine Markierung.</summary>
public sealed class LimitOptions
{
    public double? Low { get; set; }

    public double? LowWarning { get; set; }

    public double? HighWarning { get; set; }

    public double? High { get; set; }

    internal Limits ToDomain() => new(Low, LowWarning, HighWarning, High);
}

/// <summary>
/// Richtwerte und Pulszonen für die Diagramme. Die Konfiguration gibt sie für alle Konten vor,
/// die Einstellungen eines Kontos gehen vor.
/// </summary>
internal sealed class ChartLimits
{
    private const string ZoneMetric = "heart_rate";
    private const string Weight = "weight";

    private readonly TimeProvider _time;

    /// <exception cref="InvalidOperationException">Ein Schlüssel ist unbekannt oder Werte stehen in falscher Reihenfolge.</exception>
    public ChartLimits(CollectorOptions options, IEnumerable<Metric> metrics, TimeProvider time)
    {
        _time = time;
        Metrics = metrics.DistinctBy(m => m.Key).ToDictionary(m => m.Key);
        foreach (var (key, limit) in options.Limits)
        {
            if (!Metrics.ContainsKey(key))
            {
                throw new InvalidOperationException($"Collector:Limits kennt die Messreihe „{key}“ nicht. Alle Schlüssel stehen in docs/messreihen.md.");
            }

            if (limit?.ToDomain().IsValid == false)
            {
                throw new InvalidOperationException($"Collector:Limits: Bei „{key}“ müssen Low, LowWarning, HighWarning und High in dieser Reihenfolge ansteigen.");
            }
        }

        Zones = [.. options.HeartRateZones];
        if (!PersonalSettings.AreZonesValid(Zones))
        {
            throw new InvalidOperationException(
                $"Collector:HeartRateZones braucht höchstens {PersonalSettings.MaxZones} aufsteigende Werte, zum Beispiel 95, 114, 133, 152, 171.");
        }

        Defaults = options.Limits.ToDictionary(l => l.Key, l => l.Value?.ToDomain() ?? Limits.None);
    }

    /// <summary>Alle Messreihen, die irgendeine Quelle liefern kann.</summary>
    public IReadOnlyDictionary<string, Metric> Metrics { get; }

    public IReadOnlyDictionary<string, Limits> Defaults { get; }

    public IReadOnlyList<double> Zones { get; }

    public int CurrentYear => _time.GetLocalNow().Year;

    public BmiScale ScaleFor(PersonalSettings settings) =>
        settings.BmiScale ?? (Defaults.ContainsKey(BodyMassIndex.Key) ? BmiScale.Custom : BmiScale.Who);

    public Limits For(string metricKey, PersonalSettings settings) =>
        metricKey == BodyMassIndex.Key && ScaleFor(settings) is var scale and not BmiScale.Custom
            ? BodyMassIndex.LimitsFor(scale, CurrentYear - settings.BirthYear)
            : settings.Limits.GetValueOrDefault(metricKey) ?? Defaults.GetValueOrDefault(metricKey) ?? ForWeight(metricKey, settings);

    private Limits ForWeight(string metricKey, PersonalSettings settings) =>
        metricKey == Weight && settings is { WeightFromBmi: true, HeightCm: { } height }
            ? BodyMassIndex.ToWeight(For(BodyMassIndex.Key, settings), settings.BmiFormula, height)
            : Limits.None;

    /// <summary>Der Puls, ab dem jede Zone beginnt.</summary>
    public IReadOnlyList<double> ZonesFor(string metricKey, PersonalSettings settings) =>
        metricKey == ZoneMetric ? settings.HeartRateZones ?? Zones : [];
}
