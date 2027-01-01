using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <summary>
/// Wendet die persönlichen Einstellungen beim Lesen an: die Formel für den BMI und die für den Eisprung.
/// Gespeichert bleibt, was die Quelle geliefert hat. Deshalb lässt sich jede Wahl jederzeit ändern.
/// </summary>
public sealed class PersonalizedQueries(IHealthQueries stored, ISettingsStore settings) : IHealthQueries
{
    private const int SecondsPerDay = 86_400;

    /// <summary>So weit vor dem Zeitraum kann ein Zyklus begonnen haben, dessen Eisprung hineinfällt.</summary>
    private const int LongestCycleDays = 366;

    private static readonly DateTime FirstDay = new(1970, 1, 1);
    private static readonly DateTime LastDay = new(2200, 1, 1);

    public IReadOnlyList<MetricOverview> GetMetrics()
    {
        var personal = settings.Load();
        return [.. stored.GetMetrics().Select(m => Apply(m, personal))];
    }

    public Series? GetSeries(string metricKey, DateTime localFrom, DateTime localTo, int maxPoints)
    {
        var series = stored.GetSeries(metricKey, localFrom, localTo, maxPoints);
        var personal = settings.Load();
        if (series is null)
        {
            return null;
        }

        if (BmiFactor(metricKey, personal) is { } factor)
        {
            return series with
            {
                Metric = ToTrefethen(series.Metric),
                Points = [.. series.Points.Select(p => new SeriesPoint(p.LocalTime, p.Value * factor, p.Min * factor, p.Max * factor))],
            };
        }

        return Recalculates(metricKey, personal)
            ? new Series(series.Metric, SecondsPerDay, [.. Ovulations(personal, localFrom, localTo).Select(o => new SeriesPoint(o.Day, o.CycleDay, o.CycleDay, o.CycleDay))])
            : series;
    }

    public IEnumerable<ExportRow> Export(string metricKey, DayRange range)
    {
        var personal = settings.Load();
        if (Recalculates(metricKey, personal))
        {
            // Der Zeitpunkt ist ein berechneter Tag, keine Messung. Eine Zeitzone hat er nicht.
            return Ovulations(personal, range.Start.ToDateTime(TimeOnly.MinValue), range.End.ToDateTime(TimeOnly.MinValue))
                .Select(o => new ExportRow(new DateTimeOffset(o.Day, TimeSpan.Zero), o.CycleDay));
        }

        var rows = stored.Export(metricKey, range);
        return BmiFactor(metricKey, personal) is { } factor ? rows.Select(r => r with { Value = r.Value * factor }) : rows;
    }

    public IReadOnlyList<MetricSource> GetSources() => stored.GetSources();

    public IReadOnlyList<StoredRecord> GetRecords(string dataTypeId, DayRange range, int limit) => stored.GetRecords(dataTypeId, range, limit);

    public string? GetTrack(string exerciseName) => stored.GetTrack(exerciseName);

    public IReadOnlyList<TypeOutcome> GetOutcomes() => stored.GetOutcomes();

    public IReadOnlyList<Cadence> GetCadences() => stored.GetCadences();

    private static bool Recalculates(string metricKey, PersonalSettings personal) =>
        metricKey == CycleKeys.Ovulation && personal.OvulationMethod != OvulationMethod.App;

    private static double? BmiFactor(string metricKey, PersonalSettings personal) =>
        metricKey == BodyMassIndex.Key && personal is { BmiFormula: BmiFormula.Trefethen, HeightCm: { } height }
            ? BodyMassIndex.ToTrefethen(1, height)
            : null;

    private static Metric ToTrefethen(Metric metric) => metric with { Label = "BMI nach Trefethen", Unit = "kg/m^2,5" };

    private MetricOverview Apply(MetricOverview overview, PersonalSettings personal)
    {
        if (BmiFactor(overview.Metric.Key, personal) is { } factor)
        {
            return overview with { Metric = ToTrefethen(overview.Metric), LastDayValue = overview.LastDayValue * factor };
        }

        if (!Recalculates(overview.Metric.Key, personal) || Ovulations(personal, FirstDay, LastDay).ToList() is not { Count: > 0 } days)
        {
            return overview;
        }

        return overview with
        {
            FirstDay = DateOnly.FromDateTime(days[0].Day),
            LastDay = DateOnly.FromDateTime(days[^1].Day),
            LastDayValue = days[^1].CycleDay,
        };
    }

    private IEnumerable<(DateTime Day, int CycleDay)> Ovulations(PersonalSettings personal, DateTime from, DateTime to)
    {
        // Ein Zeitraum über einem Jahr liefert immer Tageswerte, hier also je Zyklus einen Punkt.
        var cycles = stored.GetSeries(CycleKeys.Length, from.AddDays(-LongestCycleDays), to, int.MaxValue)?.Points ?? [];
        foreach (var cycle in cycles)
        {
            if (OvulationCalculator.CycleDay(personal.OvulationMethod, (int)cycle.Value, personal.LutealDays) is { } cycleDay
                && cycle.LocalTime.AddDays(cycleDay - 1) is var day && day >= from.Date && day < to)
            {
                yield return (day, cycleDay);
            }
        }
    }
}
