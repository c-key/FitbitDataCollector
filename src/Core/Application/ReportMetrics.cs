using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <summary>Welche Messreihen in den Wochenbericht gehören und wie sie zu lesen sind.</summary>
internal static class ReportMetrics
{
    /// <summary>In der Reihenfolge des Berichts. Teilwerte wie einzelne Pulszonen fehlen, sonst wird er unübersichtlich.</summary>
    public static IReadOnlyList<string> Weekly { get; } =
    [
        "steps", "distance", "active_zone_minutes", "active_minutes_moderate", "active_minutes_vigorous", "sedentary_minutes", "calories_total",
        "exercise_minutes", "exercise_distance", "training_load",
        "sleep_asleep", "sleep_deep", "sleep_rem", "sleep_awake", "sleep_score",
        "resting_heart_rate", "hrv_daily", "respiratory_rate", "respiratory_rate_sleep", "spo2_daily", "skin_temperature_delta",
        "vo2_max_daily", "vo2_max", "stress", "body_battery_high",
        "blood_pressure_systolic", "blood_pressure_diastolic", "blood_glucose", "body_temperature",
        "weight", BodyMassIndex.Key, "body_fat", "muscle_mass",
        "hydration", "nutrition_calories", "nutrition_protein",
    ];

    /// <summary>Trainings gibt es nicht jeden Tag. Ein Tag ohne zählt als 0, und über die Woche zählt die Summe.</summary>
    public static bool IsPerSession(Metric metric) =>
        metric.Aggregation == Aggregation.Sum && IsPerSession(metric.Key);

    /// <param name="sumKey">Schlüssel einer Messreihe, die Werte addiert.</param>
    public static bool IsPerSession(string sumKey) => sumKey == "training_load" || sumKey.StartsWith("exercise_", StringComparison.Ordinal);

    /// <summary>Tageswerte mit 0 an Tagen ohne Training, frühestens ab dem ersten Tag mit Daten.</summary>
    public static Dictionary<DateOnly, double> ReadDays(IHealthQueries queries, MetricOverview metric, DayRange range)
    {
        var days = queries.GetDays(metric.Metric.Key, range).ToDictionary(d => d.Day, d => d.Value);
        if (IsPerSession(metric.Metric))
        {
            for (var day = metric.FirstDay > range.Start ? metric.FirstDay : range.Start; day < range.End; day = day.AddDays(1))
            {
                days.TryAdd(day, 0);
            }
        }

        return days;
    }
}
