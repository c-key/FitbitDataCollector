using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <param name="Start">Montag.</param>
/// <param name="Days">Ausgewertete Tage, in der laufenden Woche weniger als 7. Die Vergleichswochen enden am selben Wochentag.</param>
public sealed record Week(
    DateOnly Start, int Days, IReadOnlyList<WeekMetric> Metrics, IReadOnlyList<UnusualDay> UnusualDays, SleepRhythm? Sleep, SleepRhythm? UsualSleep);

/// <param name="IsTotal">Summe der Woche statt Durchschnitt je Tag.</param>
/// <param name="MeasuredDays">Tage mit Werten.</param>
/// <param name="UsualLow">Niedrigster Wochenwert der letzten acht Wochen, null bei weniger als vier Wochen mit Daten.</param>
public sealed record WeekMetric(
    Metric Metric, bool IsTotal, double Value, int MeasuredDays, double? Previous, double? UsualLow, double? UsualHigh, double? YearAgo);

/// <param name="Usual">Median der 28 Tage davor.</param>
public sealed record UnusualDay(Metric Metric, DateOnly Day, double Value, double Usual);

/// <param name="Spread">Um so viele Minuten schwankt das Einschlafen (Standardabweichung).</param>
public sealed record SleepRhythm(TimeOnly Asleep, TimeOnly Awake, double Spread, int Nights);

/// <summary>Eine Woche im Vergleich mit der Woche davor, den acht Wochen davor und derselben Woche im Vorjahr.</summary>
public sealed class WeekReport(IHealthQueries queries, IRecordReader records)
{
    private const int DaysPerWeek = 7;
    private const int UsualWeeks = 8;
    private const int FewestUsualWeeks = 4;

    /// <summary>52 Wochen, damit dieselben Wochentage verglichen werden.</summary>
    private const int YearInDays = 52 * DaysPerWeek;

    private const int UsualDays = 28;
    private const int FewestUsualDays = 14;

    /// <summary>Ab so vielen Streuungen vom Median entfernt fällt ein Tag auf.</summary>
    private const double UnusualFrom = 3;
    private const int MostUnusualDays = 10;

    private const int FewestNights = 3;
    private const int MostSleeps = 400;

    /// <param name="day">Ein beliebiger Tag der Woche.</param>
    /// <param name="today">Der laufende Tag ist unvollständig und zählt nicht mit.</param>
    public Week Get(DateOnly day, DateOnly today)
    {
        var start = StartOfWeek(day);
        var length = Math.Clamp(today.DayNumber - start.DayNumber, 0, DaysPerWeek);
        var metrics = new List<WeekMetric>();
        var unusual = new List<(UnusualDay Day, double Distance)>();
        var known = queries.GetMetrics().ToDictionary(m => m.Metric.Key);
        foreach (var metric in ReportMetrics.Weekly.Select(known.GetValueOrDefault).OfType<MetricOverview>())
        {
            var days = ReportMetrics.ReadDays(queries, metric, new DayRange(start.AddDays(-YearInDays), start.AddDays(length)));
            var isTotal = ReportMetrics.IsPerSession(metric.Metric);
            if (Compare(metric.Metric, isTotal, days, start, length) is { } compared)
            {
                metrics.Add(compared);
            }

            if (!isTotal)
            {
                unusual.AddRange(FindUnusualDays(metric.Metric, days, start, length));
            }
        }

        var nights = ReadNights(new DayRange(start.AddDays(-UsualWeeks * DaysPerWeek), start.AddDays(length)));
        return new Week(
            start,
            length,
            metrics,
            [.. unusual.OrderByDescending(u => u.Distance).Take(MostUnusualDays).Select(u => u.Day).OrderBy(u => u.Day)],
            Summarize([.. nights.Where(n => n.Day >= start)], FewestNights),
            Summarize([.. nights.Where(n => n.Day < start)], FewestUsualDays));
    }

    public static DateOnly StartOfWeek(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % DaysPerWeek));

    private static WeekMetric? Compare(Metric metric, bool isTotal, Dictionary<DateOnly, double> days, DateOnly start, int length)
    {
        List<double> Values(DateOnly from) => [.. Enumerable.Range(0, length).Select(from.AddDays).Where(days.ContainsKey).Select(d => days[d])];
        double? Value(DateOnly from) => Values(from) is { Count: > 0 } values ? isTotal ? values.Sum() : values.Average() : null;

        var usual = Enumerable.Range(1, UsualWeeks).Select(w => Value(start.AddDays(-w * DaysPerWeek))).OfType<double>().ToList();
        if (Value(start) is not { } value || (isTotal && value == 0 && usual.Sum() == 0))
        {
            return null;
        }

        var hasUsual = usual.Count >= FewestUsualWeeks;
        return new WeekMetric(
            metric,
            isTotal,
            value,
            isTotal ? Values(start).Count(v => v > 0) : Values(start).Count,
            Value(start.AddDays(-DaysPerWeek)),
            hasUsual ? usual.Min() : null,
            hasUsual ? usual.Max() : null,
            Value(start.AddDays(-YearInDays)));
    }

    private static IEnumerable<(UnusualDay Day, double Distance)> FindUnusualDays(
        Metric metric, Dictionary<DateOnly, double> days, DateOnly start, int length)
    {
        foreach (var day in Enumerable.Range(0, length).Select(start.AddDays).Where(days.ContainsKey))
        {
            var before = Enumerable.Range(1, UsualDays).Select(d => day.AddDays(-d)).Where(days.ContainsKey).Select(d => days[d]).ToList();
            if (before.Count < FewestUsualDays || Statistics.Spread(before) is not (> 0 and var spread))
            {
                continue;
            }

            var usual = Statistics.Median(before);
            var distance = Math.Abs(days[day] - usual) / spread;
            if (distance >= UnusualFrom)
            {
                yield return (new UnusualDay(metric, day, days[day], usual), distance);
            }
        }
    }

    /// <summary>Je Tag der längste Schlaf, Nickerchen zählen nicht.</summary>
    private List<(DateOnly Day, SleepSession Sleep)> ReadNights(DayRange range) =>
    [
        .. queries.GetRecords("sleep", range, MostSleeps)
            .Select(records.ReadSleep).OfType<SleepSession>()
            .Where(s => !s.IsNap)
            .GroupBy(s => DateOnly.FromDateTime(s.End))
            .Select(g => (g.Key, g.MaxBy(s => s.End - s.Start)!)),
    ];

    private static SleepRhythm? Summarize(List<(DateOnly Day, SleepSession Sleep)> nights, int fewest)
    {
        if (nights.Count < fewest)
        {
            return null;
        }

        // Gezählt ab Mittag des Vortags, damit 23 Uhr und 1 Uhr nicht im Schnitt Mittag ergeben.
        double SinceNoon((DateOnly Day, SleepSession Sleep) night, DateTime time) =>
            (time - night.Day.ToDateTime(TimeOnly.MinValue).AddHours(-12)).TotalMinutes;
        TimeOnly Average(IEnumerable<double> minutes) => new TimeOnly(12, 0).AddMinutes(Math.Round(minutes.Average()));

        var asleep = nights.Select(n => SinceNoon(n, n.Sleep.Start)).ToList();
        return new SleepRhythm(
            Average(asleep), Average(nights.Select(n => SinceNoon(n, n.Sleep.End))), Statistics.StandardDeviation(asleep), nights.Count);
    }
}
