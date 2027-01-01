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
            Sum("floors_descended", "Etagen abwärts", "Etagen", "movement.floorsDescended.value"),
            Metric("wheelchair_pushes", "Schübe im Rollstuhl", "Schübe", Aggregation.Sum, v => Positive(v, "movement.pushes.value")),
            Sum("calories_total", "Kalorien gesamt", "kcal", "calories.burnedTotal"),
            Sum("calories_active", "Aktive Kalorien", "kcal", "calories.burnedActive"),
            Sum("calories_resting", "Kalorien in Ruhe", "kcal", "calories.burnedResting"),
            Sum("active_minutes_moderate", "Aktive Minuten moderat", "min", "intensityMinutes.moderate"),
            Sum("active_minutes_vigorous", "Aktive Minuten intensiv", "min", "intensityMinutes.vigorous")),
        DailySummary("daily-vitals", Vitals, keepJson: false,
            Avg("resting_heart_rate", "Ruhepuls", "bpm", "heartRate.restingValue"),
            Avg("heart_rate_min", "Niedrigster Puls des Tages", "bpm", "heartRate.minValue"),
            Avg("heart_rate_max", "Höchster Puls des Tages", "bpm", "heartRate.maxValue"),
            Sum("heart_rate_alerts", "Pulswarnungen", "Anzahl", "heartRate.alertCount"),
            Avg("respiratory_rate_day", "Atemfrequenz über den Tag", "1/min", "respiration.avgValue"),
            Avg("respiratory_rate_min", "Niedrigste Atemfrequenz des Tages", "1/min", "respiration.minValue"),
            Avg("respiratory_rate_max", "Höchste Atemfrequenz des Tages", "1/min", "respiration.maxValue"),
            Avg("spo2_day", "SpO2 über den Tag", "%", "pulseOx.avgValue"),
            Avg("spo2_day_low", "Niedrigstes SpO2 des Tages", "%", "pulseOx.minValue"),
            Avg("stress", "Stress", "von 100", "stress.avgLevel"),
            Avg("stress_max", "Höchster Stress des Tages", "von 100", "stress.maxLevel"),
            Sum("stress_rest_minutes", "Ruhe ohne Stress", "min", "stress.restDurationInMillis", 1 / 60_000.0),
            Sum("stress_activity_minutes", "Stress durch Aktivität", "min", "stress.activityDurationInMillis", 1 / 60_000.0),
            Sum("stress_low_minutes", "Wenig Stress", "min", "stress.lowStressDurationInMillis", 1 / 60_000.0),
            Sum("stress_medium_minutes", "Mittlerer Stress", "min", "stress.mediumStressDurationInMillis", 1 / 60_000.0),
            Sum("stress_high_minutes", "Hoher Stress", "min", "stress.highStressDurationInMillis", 1 / 60_000.0),
            Avg("body_battery_high", "Body Battery Höchstwert", "von 100", "bodyBattery.maxValue"),
            Avg("body_battery_low", "Body Battery Tiefstwert", "von 100", "bodyBattery.minValue"),
            Sum("body_battery_charged", "Body Battery geladen", "Punkte", "bodyBattery.chargedValue"),
            Sum("body_battery_drained", "Body Battery verbraucht", "Punkte", "bodyBattery.drainedValue")),
        DailySummary("daily-nutrition", Nutrition, keepJson: false,
            Sum("hydration", "Trinkmenge", "ml", "hydration.consumedInFractionalMl"),
            Sum("nutrition_calories", "Aufgenommene Kalorien", "kcal", "calories.consumedValue")),
        new("daily-heart-rate-variability", Vitals, 31,
            [
                Avg("hrv_daily", "HRV pro Tag", "ms", "lastNightAvg"),
                Avg("hrv_week", "HRV im Wochenmittel", "ms", "weeklyAvg"),
                Avg("hrv_daily_high", "HRV, höchste fünf Minuten der Nacht", "ms", "lastNight5MinHigh"),
            ],
            (from, to) => $"/hrv-service/hrv/daily/{from}/{to}",
            (type, root, _) => GarminParser.Days(type, GarminParser.List(root, "hrvSummaries"), CalendarDate, keepJson: false)),

        new("sleep", "Schlaf", 31,
            [
                Sum("sleep_asleep", "Schlafdauer", "min", "sleepTimeSeconds", 1 / 60.0),
                Sum("sleep_awake", "Wach im Bett", "min", "awakeSleepSeconds", 1 / 60.0),
                Sum("sleep_deep", "Tiefschlaf", "min", "deepSleepSeconds", 1 / 60.0),
                Sum("sleep_light", "Leichtschlaf", "min", "lightSleepSeconds", 1 / 60.0),
                Sum("sleep_rem", "REM-Schlaf", "min", "remSleepSeconds", 1 / 60.0),
                Sum("sleep_unmeasurable", "Schlaf ohne Messung", "min", "unmeasurableSleepSeconds", 1 / 60.0),
                Sum("sleep_awakenings", "Wachphasen", "Anzahl", "awakeCount"),
                Avg("sleep_score", "Schlafwert", "von 100", "sleepScores.overall.value"),
                Avg("spo2_daily", "SpO2 pro Nacht", "%", "averageSpO2Value"),
                Avg("spo2_daily_low", "SpO2 untere Grenze", "%", "lowestSpO2Value"),
                Avg("spo2_daily_high", "SpO2 obere Grenze", "%", "highestSpO2Value"),
                Avg("respiratory_rate_sleep", "Atemfrequenz im Schlaf", "1/min", "averageRespirationValue"),
                Avg("respiratory_rate_sleep_min", "Niedrigste Atemfrequenz im Schlaf", "1/min", "lowestRespirationValue"),
                Avg("respiratory_rate_sleep_max", "Höchste Atemfrequenz im Schlaf", "1/min", "highestRespirationValue"),
                Avg("heart_rate_sleep", "Puls im Schlaf", "bpm", "avgHeartRate"),
                Avg("stress_sleep", "Stress im Schlaf", "von 100", "avgSleepStress"),
            ],
            (from, to) => $"/sleep-service/sleep/dailySleepSummariesByDate?startDate={from}&endDate={to}",
            GarminParser.Sleep),

        new("exercise", Exercise, 90,
            [
                Sum("exercise_minutes", "Trainingsdauer", "min", "duration", 1 / 60.0),
                Sum("exercise_calories", "Kalorien im Training", "kcal", "calories"),
                Sum("exercise_distance", "Trainingsdistanz", "km", "distance", 1e-3),
                Avg("vo2_max", "VO2max", "ml/kg/min", "vO2MaxValue"),
                Avg("exercise_heart_rate", "Puls im Training", "bpm", "averageHR"),
                Avg("exercise_heart_rate_max", "Höchster Puls im Training", "bpm", "maxHR"),
                Sum("exercise_steps", "Schritte im Training", "Schritte", "steps"),
                Sum("exercise_elevation_gain", "Höhenmeter im Training", "m", "elevationGain"),
                Sum("exercise_elevation_loss", "Höhenmeter abwärts im Training", "m", "elevationLoss"),
                Metric("exercise_speed", "Geschwindigkeit im Training", "km/h", Aggregation.Average, v => Positive(v, "averageSpeed") * 3.6),
                Metric("exercise_speed_max", "Höchste Geschwindigkeit im Training", "km/h", Aggregation.Average, v => Positive(v, "maxSpeed") * 3.6),
                Avg("exercise_step_cadence", "Schrittfrequenz im Training", "1/min", "averageRunningCadenceInStepsPerMinute"),
                Avg("exercise_bike_cadence", "Trittfrequenz im Training", "1/min", "averageBikingCadenceInRevPerMinute"),
                Avg("exercise_stride_length", "Schrittlänge im Training", "cm", "avgStrideLength"),
                Avg("exercise_vertical_oscillation", "Vertikale Bewegung im Training", "cm", "avgVerticalOscillation"),
                Avg("exercise_vertical_ratio", "Vertikales Verhältnis im Training", "%", "avgVerticalRatio"),
                Avg("exercise_ground_contact", "Bodenkontakt im Training", "ms", "avgGroundContactTime"),
                Avg("exercise_power", "Leistung im Training", "W", "avgPower"),
                Avg("exercise_power_normalized", "Normalisierte Leistung im Training", "W", "normPower"),
                Avg("training_effect_aerobic", "Trainingseffekt aerob", "von 5", "aerobicTrainingEffect"),
                Avg("training_effect_anaerobic", "Trainingseffekt anaerob", "von 5", "anaerobicTrainingEffect"),
                Sum("training_load", "Trainingsbelastung", "Punkte", "activityTrainingLoad"),
                Avg("exercise_stress", "Stress im Training", "von 100", "avgStress"),
                Avg("exercise_respiratory_rate", "Atemfrequenz im Training", "1/min", "avgRespirationRate"),
                Metric("exercise_swim_lengths", "Bahnen im Training", "Bahnen", Aggregation.Sum, v => Positive(v, "activeLengths")),
                Metric("exercise_body_battery", "Body Battery durch Training", "Punkte", Aggregation.Sum, v => Number(v, "differenceBodyBattery")),
            ],
            (from, to) => $"/activitylist-service/activities/search/activities?startDate={from}&endDate={to}",
            GarminParser.Activities) { PageSize = 50 },

        new("weight", "Körper", 90,
            [
                Metric("weight", "Gewicht", "kg", Aggregation.Average, v => Kilograms(Positive(v, "weight"))),
                Avg("body_fat", "Körperfett", "%", "bodyFat"),
                Avg("body_water", "Körperwasser", "%", "bodyWater"),
                Metric("muscle_mass", "Muskelmasse", "kg", Aggregation.Average, v => Kilograms(Positive(v, "muscleMass"))),
                Metric("bone_mass", "Knochenmasse", "kg", Aggregation.Average, v => Kilograms(Positive(v, "boneMass"))),
                Avg("bmi", "BMI", "kg/m²", "bmi"),
                Avg("visceral_fat", "Viszeralfett", "Stufe", "visceralFat"),
                Avg("metabolic_age", "Stoffwechselalter", "Jahre", "metabolicAge"),
            ],
            (from, to) => $"/weight-service/weight/range/{from}/{to}?includeAll=true",
            (type, root, zone) => GarminParser.Samples(
                type,
                GarminParser.List(root, "dailyWeightSummaries").SelectMany(day => GarminParser.List(day, "allWeightMetrics")),
                zone, "timestampGMT", "date", keepJson: true)),

        new("max-metrics", Exercise, 31,
            [
                MaxMet("vo2_max_daily", "VO2max pro Tag", "generic"),
                MaxMet("vo2_max_cycling", "VO2max beim Radfahren", "cycling"),
                MaxMet("vo2_max_rowing", "VO2max beim Rudern", "rowing"),
            ],
            (from, to) => $"/metrics-service/metrics/maxmet/daily/{from}/{to}",
            (type, root, _) => GarminParser.Days(
                type,
                GarminParser.List(root, ""),
                v => GarminTime.Day(v, "generic.calendarDate") ?? GarminTime.Day(v, "cycling.calendarDate") ?? GarminTime.Day(v, "rowing.calendarDate"),
                keepJson: true)),

        // Die Antwort nennt nur den letzten Stand zum gefragten Tag. Ein Wert je Woche reicht, denn er ändert sich langsam.
        new("fitness-age", "Körper", 7,
            [Avg("fitness_age", "Fitnessalter", "Jahre", "fitnessAge")],
            (_, to) => $"/fitnessage-service/fitnessage/v2/{to}?fullHistoryScan=false",
            (type, root, _) => GarminParser.Days(
                type, GarminParser.List(root, ""), v => GarminTime.Day(v, "lastUpdated"), keepJson: true)),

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

        // Eine Anfrage je Tag ohne Startgrenze dauert beim ersten Mal am längsten, deshalb ganz hinten.
        new("nutrition-log", Nutrition, 30,
            [
                Sum("nutrition_carbs", "Kohlenhydrate", "g", "dailyNutritionContent.carbs"),
                Sum("nutrition_fat", "Fett", "g", "dailyNutritionContent.fat"),
                Sum("nutrition_protein", "Eiweiß", "g", "dailyNutritionContent.protein"),
            ],
            (from, _) => $"/nutrition-service/food/logs/{from}?includeGoals=false&includeMedia=false",
            (type, root, _) => GarminParser.Days(type, [root], v => GarminTime.Day(v, "mealDate"), keepJson: true))
            { OneDayPerRequest = true },
    ];

    private static GarminDataType DailySummary(string id, string group, bool keepJson, params GarminMetric[] metrics) =>
        new(id, group, 90, metrics,
            (from, to) => $"/usersummary-service/v2/dailysummaries?startDate={from}&endDate={to}",
            (type, root, _) => GarminParser.Days(type, GarminParser.List(root, "data"), CalendarDate, keepJson));

    private static DateOnly? CalendarDate(JsonElement entry) => GarminTime.Day(entry, "calendarDate");

    private static GarminMetric MaxMet(string key, string label, string sport) =>
        Metric(key, label, "ml/kg/min", Aggregation.Average,
            v => Positive(v, $"{sport}.vo2MaxPreciseValue") ?? Positive(v, $"{sport}.vo2MaxValue"));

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
