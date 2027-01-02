using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <param name="Unit">null, wenn ein Punkt kürzer als ein Tag ist.</param>
/// <param name="IsTotal">Ein Wochen- oder Monatsbalken ist die Summe und nicht der Durchschnitt je Tag.</param>
/// <param name="Trend">Gleitender Durchschnitt je Punkt, leer bei Messreihen ohne Verlaufslinie.</param>
/// <param name="TrendDays">Zeitfenster der Verlaufslinie, 0 ohne.</param>
/// <param name="LongestGap">Liegen zwei Punkte weiter auseinander, reißt die Linie ab. null bei Balken.</param>
/// <param name="Summary">null ohne Werte.</param>
public sealed record ChartSeries(
    Series Series, CalendarUnit? Unit, bool IsTotal, IReadOnlyList<double?> Trend, int TrendDays, TimeSpan? LongestGap, SeriesSummary? Summary);

/// <param name="Average">Bei Summen je Tag mit Werten, null bei weniger als zwei ganzen Tagen. Ebenso Min und Max.</param>
/// <param name="Total">Nur bei Summen.</param>
public sealed record SeriesSummary(double? Average, double? Min, double? Max, double? Total);

/// <param name="Values">Je Messreihe ein Wert, in der Reihenfolge der Anfrage.</param>
public sealed record StackedBar(DateOnly Start, IReadOnlyList<double> Values);

/// <param name="Totals">Je Messreihe die Summe im Zeitraum.</param>
public sealed record StackedBars(CalendarUnit Unit, bool IsTotal, IReadOnlyList<StackedBar> Bars, IReadOnlyList<double> Totals);

/// <param name="Steps">Ein Viertel der Tage mit Werten liegt bis zum ersten, die Hälfte bis zum zweiten, drei Viertel bis zum dritten.</param>
public sealed record YearOfDays(IReadOnlyList<DailyValue> Days, IReadOnlyList<double> Steps);

/// <summary>
/// Bereitet Messreihen für die Oberfläche auf: Kennzahlen, Verlaufslinie und Balken je Woche oder Monat.
/// Gespeichert wird davon nichts.
/// </summary>
public sealed class ChartData(IHealthQueries queries)
{
    private const int SecondsPerDay = 86_400;
    private const int BucketsPerGap = 3;
    private static readonly TimeSpan ShortestGap = TimeSpan.FromMinutes(15);

    /// <summary>Nur wo einzelne Tage stark schwanken und die Richtung zählt. Gewogen wird seltener, deshalb das längere Zeitfenster.</summary>
    private static readonly Dictionary<string, int> TrendDays = new() { ["resting_heart_rate"] = 7, ["hrv_daily"] = 7, ["weight"] = 14 };

    /// <param name="today">Der laufende Tag ist unvollständig. Er zählt nicht zum Tagesdurchschnitt.</param>
    /// <returns>null bei unbekannter Messreihe.</returns>
    public ChartSeries? GetSeries(string metricKey, DateTime from, DateTime to, int maxPoints, DateOnly today, string? source = null)
    {
        if (queries.GetSeries(metricKey, from, to, maxPoints, source) is not { } series)
        {
            return null;
        }

        series = WithDayExtremes(series, from, to, source, out var extremes);
        var isSum = series.Metric.Aggregation == Aggregation.Sum;
        var summary = isSum ? SummarizeSum(series, from, to, today) : SummarizeAverage(series, extremes);
        if (series.BucketSeconds < SecondsPerDay)
        {
            TimeSpan? gap = isSum ? null : TimeSpan.FromSeconds(Math.Max(series.BucketSeconds * BucketsPerGap, ShortestGap.TotalSeconds));
            return new ChartSeries(series, null, false, [], 0, gap, summary);
        }

        var range = DayRange.Covering(from, to);
        return isSum ? CondenseSum(series, range, today, source, summary) : AddTrend(series, range, source, summary);
    }

    /// <summary>Mehrere Summen, die zusammen ein Ganzes ergeben, zum Beispiel die Minuten je Pulszone.</summary>
    public StackedBars GetStack(IReadOnlyList<string> metricKeys, DayRange range, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(metricKeys);
        var unit = CalendarUnits.For(range);
        var wide = unit.Widen(range);
        var days = new SortedDictionary<DateOnly, double[]>();
        for (var i = 0; i < metricKeys.Count; i++)
        {
            foreach (var day in queries.GetDays(metricKeys[i], wide))
            {
                if (!days.TryGetValue(day.Day, out var values))
                {
                    days[day.Day] = values = new double[metricKeys.Count];
                }

                values[i] = day.Value;
            }
        }

        var isTotal = unit != CalendarUnit.Day && metricKeys.All(ReportMetrics.IsPerSession);
        var bars = days.GroupBy(d => unit.StartOf(d.Key)).Select(group =>
        {
            var counted = WithoutToday([.. group], d => d.Key, today);
            return new StackedBar(
                group.Key,
                [.. metricKeys.Select((_, i) => isTotal ? group.Sum(d => d.Value[i]) : counted.Average(d => d.Value[i]))]);
        });
        var totals = metricKeys.Select((_, i) => days.Where(d => range.Contains(d.Key)).Sum(d => d.Value[i]));
        return new StackedBars(unit, isTotal, [.. bars], [.. totals]);
    }

    public YearOfDays GetYear(string metricKey, int year)
    {
        var days = queries.GetDays(metricKey, new DayRange(new DateOnly(year, 1, 1), new DateOnly(year + 1, 1, 1)));
        // Viertel statt gleicher Abstände: Ein einzelner Wandertag würde sonst alle übrigen Tage gleich blass machen.
        var sorted = days.Select(d => d.Value).Where(v => v != 0).Order().ToList();
        double[] shares = [0.25, 0.5, 0.75];
        return new YearOfDays(days, sorted.Count == 0 ? [] : [.. shares.Select(share => sorted[(int)Math.Ceiling(share * sorted.Count) - 1])]);
    }

    /// <summary>
    /// Garmin liefert die Pulskurve als Mittel über zwei Minuten und den niedrigsten und höchsten Wert des Tages getrennt davon.
    /// Ohne diese Werte läge das Maximum des Diagramms unter dem der Garmin-App.
    /// </summary>
    /// <param name="extremes">Werte, die in keinem Punkt stehen müssen, aber für die Kennzahlen zählen.</param>
    private Series WithDayExtremes(Series series, DateTime from, DateTime to, string? source, out IReadOnlyList<double> extremes)
    {
        extremes = [];
        // In einem Ausschnitt aus einem Tag ist unbekannt, ob die Spitze hineinfällt.
        if (series.Metric.Key != "heart_rate" || from.TimeOfDay != TimeSpan.Zero || to.TimeOfDay != TimeSpan.Zero)
        {
            return series;
        }

        var range = DayRange.Covering(from, to);
        var shown = series.Points.Select(p => (DateOnly.FromDateTime(p.LocalTime), p.Source)).ToHashSet();
        var found = queries.GetDays("heart_rate_low", range, source)
            .Concat(queries.GetDays("heart_rate_peak", range, source))
            .Where(d => shown.Contains((d.Day, d.Source)))
            .ToLookup(d => d.Day, d => d.Value);
        extremes = [.. found.SelectMany(d => d)];
        return series.BucketSeconds < SecondsPerDay
            ? series
            : series with
            {
                Points =
                [
                    .. from point in series.Points
                       let values = found[DateOnly.FromDateTime(point.LocalTime)]
                       select point with { Min = values.Append(point.Min).Min(), Max = values.Append(point.Max).Max() },
                ],
            };
    }

    private static SeriesSummary? SummarizeAverage(Series series, IReadOnlyList<double> extremes) => series.Points.Count == 0
        ? null
        : new SeriesSummary(
            series.Points.Average(p => p.Value),
            extremes.Concat(series.Points.Select(p => p.Min)).Min(),
            extremes.Concat(series.Points.Select(p => p.Max)).Max(),
            null);

    private static SeriesSummary? SummarizeSum(Series series, DateTime from, DateTime to, DateOnly today)
    {
        if (series.Points.Count == 0)
        {
            return null;
        }

        var total = series.Points.Sum(p => p.Value);
        // In einem Ausschnitt aus einem Tag wäre ein Tagesdurchschnitt falsch.
        var isWholeDays = from.TimeOfDay == TimeSpan.Zero && to.TimeOfDay == TimeSpan.Zero;
        var days = series.Points.GroupBy(p => DateOnly.FromDateTime(p.LocalTime)).Select(g => (Day: g.Key, Value: g.Sum(p => p.Value))).ToList();
        var counted = WithoutToday(days, d => d.Day, today);
        return isWholeDays && counted.Count > 1
            ? new SeriesSummary(counted.Average(d => d.Value), counted.Min(d => d.Value), counted.Max(d => d.Value), total)
            : new SeriesSummary(null, null, null, total);
    }

    private ChartSeries CondenseSum(Series series, DayRange range, DateOnly today, string? source, SeriesSummary? summary)
    {
        var unit = CalendarUnits.For(range);
        if (unit == CalendarUnit.Day)
        {
            return new ChartSeries(series, unit, false, [], 0, null, summary);
        }

        var isTotal = ReportMetrics.IsPerSession(series.Metric);
        var points = queries.GetDays(series.Metric.Key, unit.Widen(range), source).GroupBy(d => unit.StartOf(d.Day)).Select(group =>
        {
            var counted = WithoutToday([.. group], d => d.Day, today);
            return new SeriesPoint(
                group.Key.ToDateTime(TimeOnly.MinValue),
                isTotal ? group.Sum(d => d.Value) : counted.Average(d => d.Value),
                counted.Min(d => d.Value),
                counted.Max(d => d.Value),
                group.Last().Source);
        });
        return new ChartSeries(series with { Points = [.. points] }, unit, isTotal, [], 0, null, summary);
    }

    private ChartSeries AddTrend(Series series, DayRange range, string? source, SeriesSummary? summary)
    {
        var window = TrendDays.GetValueOrDefault(series.Metric.Key);
        // Mit den Tagen vor dem Zeitraum beginnt die Linie am Rand und nicht erst mittendrin.
        IEnumerable<(DateOnly Day, double Value)> before = window == 0
            ? []
            : queries.GetDays(series.Metric.Key, new DayRange(range.Start.AddDays(-window), range.Start), source).Select(d => (d.Day, d.Value));
        List<(DateOnly Day, double Value)> days = [.. before, .. series.Points.Select(p => (DateOnly.FromDateTime(p.LocalTime), p.Value))];
        var gap = MovingAverage.LongestGap([.. days.Select(d => d.Day)]);
        IReadOnlyList<double?> trend = window == 0 ? [] : [.. MovingAverage.Of(days, window, gap).TakeLast(series.Points.Count)];
        return new ChartSeries(series, CalendarUnit.Day, false, trend, window, TimeSpan.FromDays(gap), summary);
    }

    /// <summary>Ist heute der einzige Tag, zählt er trotzdem.</summary>
    private static List<T> WithoutToday<T>(List<T> days, Func<T, DateOnly> day, DateOnly today)
    {
        var complete = days.Where(d => day(d) != today).ToList();
        return complete.Count > 0 ? complete : days;
    }
}
