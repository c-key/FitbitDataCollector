using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <summary>
/// Wendet die persönlichen Einstellungen beim Lesen an und ergänzt berechnete Messreihen: BMI, Zykluslänge, Dauer der Blutung und Eisprung.
/// Gespeichert bleibt, was die Quelle geliefert hat. Deshalb lässt sich jede Wahl jederzeit ändern.
/// </summary>
public sealed class PersonalizedQueries(IHealthQueries stored, ISettingsStore settings) : IHealthQueries
{
    private const int SecondsPerDay = 86_400;

    private readonly IReadOnlyList<ICalculatedMetric> _calculated =
    [
        new CalculatedBmi(stored), new CalculatedCycleLength(stored), new CalculatedBleeding(stored), new CalculatedOvulation(stored),
    ];

    public IReadOnlyList<MetricOverview> GetMetrics()
    {
        var personal = settings.Load();
        var metrics = stored.GetMetrics().ToList();
        foreach (var calculated in _calculated.Where(c => c.Applies(personal)))
        {
            var days = calculated.GetDays(personal, AllDays, source: null);
            if (days.Count == 0)
            {
                continue;
            }

            var index = metrics.FindIndex(m => m.Metric.Key == calculated.Key);
            var overview = new MetricOverview(
                calculated.Describe(personal),
                calculated.Group,
                index >= 0 ? metrics[index].Source : days[^1].Source,
                days[0].Day,
                days[^1].Day,
                days[^1].Value);
            if (index >= 0)
            {
                metrics[index] = overview;
            }
            else
            {
                metrics.Insert(metrics.FindIndex(m => m.Metric.Key == calculated.BasedOn) + 1, overview);
            }
        }

        return metrics;
    }

    public Series? GetSeries(string metricKey, DateTime localFrom, DateTime localTo, int maxPoints, string? source = null)
    {
        var personal = settings.Load();
        return Find(metricKey, personal) is { } calculated
            ? new Series(
                calculated.Describe(personal),
                SecondsPerDay,
                [.. calculated.GetDays(personal, DayRange.Covering(localFrom, localTo), source)
                    .Select(d => new SeriesPoint(d.Day.ToDateTime(TimeOnly.MinValue), d.Value, d.Min, d.Max, d.Source))])
            : stored.GetSeries(metricKey, localFrom, localTo, maxPoints, source);
    }

    public IReadOnlyList<DailyValue> GetDays(string metricKey, DayRange range, string? source = null)
    {
        var personal = settings.Load();
        return Find(metricKey, personal)?.GetDays(personal, range, source) ?? stored.GetDays(metricKey, range, source);
    }

    public IEnumerable<ExportRow> Export(string metricKey, DayRange range, string? source = null)
    {
        var personal = settings.Load();
        return Find(metricKey, personal)?.Export(personal, range, source) ?? stored.Export(metricKey, range, source);
    }

    public IReadOnlyList<MetricSource> GetSources() => stored.GetSources();

    public IReadOnlyList<StoredNote> GetNotes(DayRange range, int limit) => stored.GetNotes(range, limit);

    public IReadOnlyList<StoredRecord> GetRecords(string dataTypeId, DayRange range, int limit) => stored.GetRecords(dataTypeId, range, limit);

    public StoredRecord? GetRecord(string dataTypeId, string name) => stored.GetRecord(dataTypeId, name);

    public string? GetTrack(string exerciseName) => stored.GetTrack(exerciseName);

    public IReadOnlyList<TypeOutcome> GetOutcomes() => stored.GetOutcomes();

    public IReadOnlyList<Cadence> GetCadences() => stored.GetCadences();

    internal static DayRange AllDays { get; } = new(new DateOnly(1900, 1, 1), new DateOnly(2200, 1, 1));

    private ICalculatedMetric? Find(string metricKey, PersonalSettings personal) =>
        _calculated.FirstOrDefault(c => c.Key == metricKey && c.Applies(personal));
}
