using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <param name="NextDay">Die Wirkung steht am Tag nach der Einflussgröße.</param>
/// <param name="Pairs">Tage, an denen beide Werte vorliegen.</param>
/// <param name="Strength">-1 (gegenläufig) bis 1 (gleichläufig).</param>
/// <param name="Chance">Wie oft ein so starker Zusammenhang durch Zufall entstünde, 0 bis 1.</param>
/// <param name="AfterLow">Mittlere Abweichung der Wirkung im Drittel der Tage mit dem niedrigsten Einfluss.</param>
public sealed record Relation(
    Metric Influence, Metric Outcome, bool NextDay, int Pairs, double Strength, double Chance, double AfterLow, double AfterHigh);

/// <param name="Influence">Abweichung vom Durchschnitt der Wochen um diesen Tag.</param>
public readonly record struct RelationPoint(DateOnly Day, double Influence, double Outcome);

/// <param name="Tested">Anzahl der geprüften Paare, auch der ohne Befund.</param>
public sealed record FoundRelations(int Tested, IReadOnlyList<Relation> Relations);

public readonly record struct WeekdayValue(DayOfWeek Day, double Value, int Count);

/// <summary>
/// Sucht Zusammenhänge zwischen Tageswerten. Verglichen werden Abweichungen vom Durchschnitt der Wochen um den jeweiligen Tag.
/// Sonst hingen Werte schon deshalb zusammen, weil sich beide mit der Jahreszeit ändern.
/// </summary>
public sealed class Relations(IHealthQueries queries)
{
    private const int NeighborDays = 14;
    private const int FewestNeighbors = 7;
    private const int FewestPairs = 30;
    private const double WeakestShown = 0.2;
    private const double ShareOfChanceFinds = 0.05;

    private enum Topic
    {
        Activity,
        Nutrition,
        Sleep,

        /// <summary>Entsteht in der Nacht oder am Morgen.</summary>
        Recovery,

        /// <summary>Entsteht über den Tag.</summary>
        Strain,
    }

    private static readonly (string Key, Topic Topic)[] Influences =
    [
        ("steps", Topic.Activity), ("active_zone_minutes", Topic.Activity), ("active_minutes_vigorous", Topic.Activity),
        ("exercise_minutes", Topic.Activity), ("training_load", Topic.Activity), ("calories_active", Topic.Activity),
        ("hydration", Topic.Nutrition), ("nutrition_calories", Topic.Nutrition), ("nutrition_carbs", Topic.Nutrition), ("nutrition_caffeine", Topic.Nutrition),
        ("stress", Topic.Strain),
        ("sleep_asleep", Topic.Sleep), ("sleep_deep", Topic.Sleep), ("sleep_rem", Topic.Sleep), ("sleep_awake", Topic.Sleep),
    ];

    private static readonly (string Key, Topic Topic)[] Outcomes =
    [
        ("sleep_asleep", Topic.Sleep), ("sleep_deep", Topic.Sleep), ("sleep_rem", Topic.Sleep), ("sleep_awake", Topic.Sleep),
        ("resting_heart_rate", Topic.Recovery), ("hrv_daily", Topic.Recovery), ("respiratory_rate", Topic.Recovery),
        ("spo2_daily", Topic.Recovery), ("body_battery_high", Topic.Recovery),
        ("stress", Topic.Strain), ("blood_pressure_systolic", Topic.Strain), ("blood_pressure_diastolic", Topic.Strain), ("blood_glucose", Topic.Strain),
        ("steps", Topic.Activity),
    ];

    /// <summary>
    /// Prüft eine feste Liste sinnvoller Paare. Bei allen Messreihen gegen alle fänden sich Hunderte Paare,
    /// die nur dasselbe zweimal messen, zum Beispiel Schritte und Distanz.
    /// </summary>
    public FoundRelations Find(DayRange range)
    {
        var known = queries.GetMetrics().ToDictionary(m => m.Metric.Key);
        var deviations = Influences.Concat(Outcomes).Select(m => m.Key).Distinct().Where(known.ContainsKey)
            .ToDictionary(key => key, key => ReadDeviations(known[key], range));
        var tested = (
            from influence in Influences
            from outcome in Outcomes
            where influence.Topic != outcome.Topic && deviations.ContainsKey(influence.Key) && deviations.ContainsKey(outcome.Key)
            let nextDay = IsNextDay(influence.Topic, outcome.Topic)
            let points = Pair(deviations[influence.Key], deviations[outcome.Key], nextDay, range)
            let relation = Relate(known[influence.Key].Metric, known[outcome.Key].Metric, nextDay, points)
            where relation is not null
            select relation).ToList();
        var threshold = Statistics.ThresholdFor(tested.Select(r => r.Chance), ShareOfChanceFinds);
        return new FoundRelations(
            tested.Count,
            [.. tested.Where(r => r.Chance <= threshold && Math.Abs(r.Strength) >= WeakestShown).OrderByDescending(r => Math.Abs(r.Strength))]);
    }

    /// <summary>Vergleicht zwei beliebige Messreihen.</summary>
    /// <returns>null bei einer unbekannten Messreihe. Relation ist null bei zu wenigen gemeinsamen Tagen.</returns>
    public (Relation? Relation, IReadOnlyList<RelationPoint> Points)? Compare(string influence, string outcome, bool nextDay, DayRange range)
    {
        var known = queries.GetMetrics().ToDictionary(m => m.Metric.Key);
        if (!known.TryGetValue(influence, out var first) || !known.TryGetValue(outcome, out var second))
        {
            return null;
        }

        var points = Pair(ReadDeviations(first, range), ReadDeviations(second, range), nextDay, range);
        return (Relate(first.Metric, second.Metric, nextDay, points), points);
    }

    /// <summary>Durchschnitt je Wochentag, Montag zuerst.</summary>
    /// <returns>null bei unbekannter Messreihe.</returns>
    public (Metric Metric, IReadOnlyList<WeekdayValue> Days)? GetWeekdays(string metricKey, DayRange range) =>
        queries.GetMetrics().FirstOrDefault(m => m.Metric.Key == metricKey) is { } metric
            ? (metric.Metric,
                [
                    .. ReportMetrics.ReadDays(queries, metric, range)
                        .GroupBy(d => d.Key.DayOfWeek)
                        .OrderBy(g => ((int)g.Key + 6) % 7)
                        .Select(g => new WeekdayValue(g.Key, g.Average(d => d.Value), g.Count())),
                ])
            : null;

    /// <summary>Schlaf und Erholung stehen am Tag des Aufwachens. Was tagsüber war, wirkt also erst auf den nächsten Tag.</summary>
    private static bool IsNextDay(Topic influence, Topic outcome) =>
        influence != Topic.Sleep && outcome is Topic.Sleep or Topic.Recovery;

    private Dictionary<DateOnly, double> ReadDeviations(MetricOverview metric, DayRange range)
    {
        var days = ReportMetrics.ReadDays(queries, metric, range with { Start = range.Start.AddDays(-NeighborDays) });
        var deviations = new Dictionary<DateOnly, double>();
        foreach (var (day, value) in days)
        {
            var neighbors = Enumerable.Range(-NeighborDays, (2 * NeighborDays) + 1)
                .Select(day.AddDays).Where(days.ContainsKey).Select(d => days[d]).ToList();
            if (neighbors.Count >= FewestNeighbors)
            {
                deviations[day] = value - neighbors.Average();
            }
        }

        return deviations;
    }

    private static List<RelationPoint> Pair(
        Dictionary<DateOnly, double> influence, Dictionary<DateOnly, double> outcome, bool nextDay, DayRange range) =>
    [
        .. from day in influence
           let other = day.Key.AddDays(nextDay ? 1 : 0)
           where range.Contains(day.Key) && outcome.ContainsKey(other)
           orderby day.Key
           select new RelationPoint(day.Key, day.Value, outcome[other]),
    ];

    private static Relation? Relate(Metric influence, Metric outcome, bool nextDay, List<RelationPoint> points)
    {
        if (points.Count < FewestPairs
            || Statistics.Correlate([.. points.Select(p => p.Influence)], [.. points.Select(p => p.Outcome)]) is not { } strength)
        {
            return null;
        }

        var sorted = points.OrderBy(p => p.Influence).Select(p => p.Outcome).ToList();
        var third = sorted.Count / 3;
        return new Relation(
            influence,
            outcome,
            nextDay,
            points.Count,
            strength,
            Statistics.ChanceOf(strength, points.Count),
            sorted.Take(third).Average(),
            sorted.TakeLast(third).Average());
    }
}
