using System.Text.Json;
using HealthDataCollector.Core.Domain;
using static HealthDataCollector.Http.JsonValues;

namespace HealthDataCollector.Garmin;

/// <summary>
/// Datentypen der Garmin Personal API. Messreihen, die es auch bei Google gibt, haben denselben Schlüssel und dieselbe Einheit.
/// </summary>
internal static class GarminDataTypeCatalog
{
    private const string Activity = "Aktivität";
    private const string Exercise = "Training";
    private const string Vitals = "Vitalwerte";
    private const string Nutrition = "Ernährung";

    /// <summary>Verläufe innerhalb eines Tages gibt die Personal API erst ab diesem Tag heraus.</summary>
    private static readonly DateOnly CurvesSince = new(2026, 7, 1);

    // Tageswerte stehen vorn und die Verläufe hinten, damit nach der ersten Anmeldung schnell etwas zu sehen ist.
    public static IReadOnlyList<GarminDataType> All { get; } =
    [
        // Drei Datentypen lesen dieselbe Antwort, weil ein Datentyp genau eine Gruppe hat. Das Original hebt nur der erste auf.
        DailySummary("daily-activity", Activity, keepJson: true,
            Sum("steps", "Schritte", "Schritte", "movement.steps.value"),
            Sum("distance", "Distanz", "km", "movement.steps.distanceInMeters", 1e-3),
            Sum("floors", "Etagen", "Etagen", "movement.floorsAscended.value"),
            Sum("elevation_gain", "Höhenmeter", "m", "movement.floorsAscended.distanceInMeters"),
            Sum("calories_total", "Kalorien gesamt", "kcal", "calories.burnedTotal"),
            Sum("calories_active", "Aktive Kalorien", "kcal", "calories.burnedActive"),
            Sum("calories_resting", "Kalorien in Ruhe", "kcal", "calories.burnedResting"),
            Sum("active_minutes_moderate", "Aktive Minuten moderat", "min", "intensityMinutes.moderate"),
            Sum("active_minutes_vigorous", "Aktive Minuten intensiv", "min", "intensityMinutes.vigorous")),
        DailySummary("daily-vitals", Vitals, keepJson: false,
            Avg("resting_heart_rate", "Ruhepuls", "bpm", "heartRate.restingValue"),
            Avg("respiratory_rate_day", "Atemfrequenz über den Tag", "1/min", "respiration.avgValue"),
            Avg("stress", "Stress", "von 100", "stress.avgLevel"),
            Avg("body_battery_high", "Body Battery Höchstwert", "von 100", "bodyBattery.maxValue"),
            Avg("body_battery_low", "Body Battery Tiefstwert", "von 100", "bodyBattery.minValue")),
        DailySummary("daily-nutrition", Nutrition, keepJson: false,
            Sum("hydration", "Trinkmenge", "ml", "hydration.consumedInFractionalMl"),
            Sum("nutrition_calories", "Aufgenommene Kalorien", "kcal", "calories.consumedValue")),
        new("daily-heart-rate-variability", Vitals, 31,
            [Avg("hrv_daily", "HRV pro Tag", "ms", "lastNightAvg")],
            (from, to) => $"/hrv-service/hrv/daily/{from}/{to}",
            (type, root, _) => GarminParser.Days(type, root, "hrvSummaries", keepJson: false)),

        new("sleep", "Schlaf", 31,
            [
                Sum("sleep_asleep", "Schlafdauer", "min", "sleepTimeSeconds", 1 / 60.0),
                Sum("sleep_awake", "Wach im Bett", "min", "awakeSleepSeconds", 1 / 60.0),
                Sum("sleep_deep", "Tiefschlaf", "min", "deepSleepSeconds", 1 / 60.0),
                Sum("sleep_light", "Leichtschlaf", "min", "lightSleepSeconds", 1 / 60.0),
                Sum("sleep_rem", "REM-Schlaf", "min", "remSleepSeconds", 1 / 60.0),
                Avg("sleep_score", "Schlafwert", "von 100", "sleepScores.overall.value"),
                Avg("spo2_daily", "SpO2 pro Nacht", "%", "averageSpO2Value"),
                Avg("spo2_daily_low", "SpO2 untere Grenze", "%", "lowestSpO2Value"),
                Avg("respiratory_rate_sleep", "Atemfrequenz im Schlaf", "1/min", "averageRespirationValue"),
            ],
            (from, to) => $"/sleep-service/sleep/dailySleepSummariesByDate?startDate={from}&endDate={to}",
            GarminParser.Sleep),

        new("exercise", Exercise, 90,
            [
                Sum("exercise_minutes", "Trainingsdauer", "min", "duration", 1 / 60.0),
                Sum("exercise_calories", "Kalorien im Training", "kcal", "calories"),
                Sum("exercise_distance", "Trainingsdistanz", "km", "distance", 1e-3),
                Avg("vo2_max", "VO2max", "ml/kg/min", "vO2MaxValue"),
            ],
            (from, to) => $"/activitylist-service/activities/search/activities?startDate={from}&endDate={to}",
            GarminParser.Activities) { PageSize = 50 },

        new("weight", "Körper", 90,
            [
                Metric("weight", "Gewicht", "kg", Aggregation.Average, v => Kilograms(Positive(v, "weight"))),
                Avg("body_fat", "Körperfett", "%", "bodyFat"),
                Avg("body_water", "Körperwasser", "%", "bodyWater"),
                Metric("muscle_mass", "Muskelmasse", "kg", Aggregation.Average, v => Kilograms(Positive(v, "muscleMass"))),
            ],
            (from, to) => $"/weight-service/weight/range/{from}/{to}?includeAll=true",
            (type, root, zone) => GarminParser.Samples(
                type,
                GarminParser.List(root, "dailyWeightSummaries").SelectMany(day => GarminParser.List(day, "allWeightMetrics")),
                zone, "timestampGMT", "date", keepJson: true)),

        // Mit 288 Abschnitten je Tag liefert Garmin alle Werte, ohne die Angabe nur etwa sechs.
        new("body-battery", Vitals, 7,
            [Avg("body_battery", "Body Battery", "von 100", "")],
            (from, to) => $"/wellness-service/wellness/bodyBattery/reports/daily?startDate={from}&endDate={to}&chunks=288",
            (type, root, zone) => GarminParser.List(root, "").SelectMany(day => GarminParser.Curve(
                type, day, zone, "bodyBatteryValuesArray", "bodyBatteryValueDescriptorDTOList", "bodyBatteryLevel", minimum: 0)))
            { Since = CurvesSince },
        new("heart-rate-variability", Vitals, 7,
            [Avg("hrv", "HRV im Verlauf", "ms", "hrvValue")],
            (from, _) => $"/hrv-service/hrv/{from}",
            (type, root, zone) => GarminParser.Samples(
                type, GarminParser.List(root, "hrvReadings"), zone, "readingTimeGMT", "readingTimeLocal", keepJson: false))
            { OneDayPerRequest = true, Since = CurvesSince },
        new("oxygen-saturation", Vitals, 7,
            [Avg("spo2", "SpO2 im Verlauf", "%", "")],
            (from, _) => $"/wellness-service/wellness/daily/spo2acclimation/{from}",
            (type, root, zone) => GarminParser.Curve(
                type, root, zone, "spO2HourlyAverages", "spO2HourlyAveragesDescriptorList", "spo2Level", minimum: 1))
            { OneDayPerRequest = true, Since = CurvesSince },
        new("heart-rate", Vitals, 7,
            [Avg("heart_rate", "Puls", "bpm", "")],
            (from, _) => $"/wellness-service/wellness/dailyHeartRate?date={from}",
            (type, root, zone) => GarminParser.Curve(
                type, root, zone, "heartRateValues", "heartRateValueDescriptors", "heartrate", minimum: 1))
            { OneDayPerRequest = true, Since = CurvesSince },
    ];

    private static GarminDataType DailySummary(string id, string group, bool keepJson, params GarminMetric[] metrics) =>
        new(id, group, 90, metrics,
            (from, to) => $"/usersummary-service/v2/dailysummaries?startDate={from}&endDate={to}",
            (type, root, _) => GarminParser.Days(type, root, "data", keepJson));

    private static GarminMetric Metric(
        string key, string label, string unit, Aggregation aggregation, Func<JsonElement, double?> value) =>
        new(new Metric(key, label, unit, aggregation), value);

    /// <summary>Null und negative Werte sind bei Messungen Platzhalter.</summary>
    private static GarminMetric Avg(string key, string label, string unit, string path) =>
        Metric(key, label, unit, Aggregation.Average, v => Positive(v, path));

    private static GarminMetric Sum(string key, string label, string unit, string path, double factor = 1) =>
        Metric(key, label, unit, Aggregation.Sum, v => Number(v, path) is >= 0 and var value ? value * factor : null);

    private static double? Positive(JsonElement element, string path) => Number(element, path) is > 0 and var value ? value : null;

    /// <summary>Laut Beschreibung kommen Kilogramm, in Antworten stehen Gramm.</summary>
    private static double? Kilograms(double? value) => value > 1000 ? value / 1000 : value;
}
