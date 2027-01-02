using System.Text.Json;
using HealthDataCollector.Core.Domain;
using static HealthDataCollector.Http.JsonValues;

namespace HealthDataCollector.Google;

/// <summary>
/// Alle Datentypen, die die Google Health API laut Doku zum Lesen anbietet.
/// Ein neuer Datentyp braucht nur einen Eintrag hier.
/// </summary>
/// <remarks>https://developers.google.com/health/data-types</remarks>
internal static class GoogleDataTypeCatalog
{
    private const string ScopePrefix = "https://www.googleapis.com/auth/googlehealth.";
    private const string ActivityScope = ScopePrefix + "activity_and_fitness.readonly";
    private const string MeasurementScope = ScopePrefix + "health_metrics_and_measurements.readonly";
    private const string SleepScope = ScopePrefix + "sleep.readonly";
    private const string NutritionScope = ScopePrefix + "nutrition.readonly";
    private const string EcgScope = ScopePrefix + "ecg.readonly";
    private const string RhythmScope = ScopePrefix + "irn.readonly";
    private const string MindfulnessScope = ScopePrefix + "mindfulness.readonly";

    /// <summary>Nur für GPS-Strecken von Trainings nötig.</summary>
    public const string LocationScope = ScopePrefix + "location.readonly";

    private const string Activity = "Aktivität";
    private const string Exercise = "Training";
    private const string Sleep = "Schlaf";
    private const string Vitals = "Vitalwerte";
    private const string Body = "Körper";
    private const string Nutrition = "Ernährung";

    private const string Beta = "v4beta";

    // Tageswerte stehen vorn und der Puls hinten, damit nach der ersten Anmeldung schnell etwas zu sehen ist.
    public static IReadOnlyList<GoogleDataType> All { get; } =
    [
        Daily("daily-resting-heart-rate", "dailyRestingHeartRate", Vitals, MeasurementScope,
            Vital("resting_heart_rate", "Ruhepuls", "bpm", "beatsPerMinute")),
        Daily("daily-heart-rate-variability", "dailyHeartRateVariability", Vitals, MeasurementScope,
            Vital("hrv_daily", "HRV pro Tag", "ms", "averageHeartRateVariabilityMilliseconds"),
            Vital("hrv_deep_sleep", "HRV im Tiefschlaf", "ms", "deepSleepRootMeanSquareOfSuccessiveDifferencesMilliseconds"),
            Vital("hrv_nonrem_heart_rate", "Puls im Non-REM-Schlaf", "bpm", "nonRemHeartRateBeatsPerMinute"),
            Avg("hrv_entropy", "HRV-Entropie", "ohne Einheit", "entropy")),
        Daily("daily-oxygen-saturation", "dailyOxygenSaturation", Vitals, MeasurementScope,
            Vital("spo2_daily", "SpO2 pro Nacht", "%", "averagePercentage"),
            Vital("spo2_daily_low", "SpO2 untere Grenze", "%", "lowerBoundPercentage"),
            Vital("spo2_daily_high", "SpO2 obere Grenze", "%", "upperBoundPercentage"),
            Avg("spo2_daily_deviation", "Streuung des SpO2 pro Nacht", "%", "standardDeviationPercentage")),
        Daily("daily-respiratory-rate", "dailyRespiratoryRate", Vitals, MeasurementScope,
            Vital("respiratory_rate", "Atemfrequenz", "1/min", "breathsPerMinute")),
        Daily("daily-sleep-temperature-derivations", "dailySleepTemperatureDerivations", Vitals, MeasurementScope,
            Avg("skin_temperature", "Hauttemperatur im Schlaf", "°C", "nightlyTemperatureCelsius"),
            Metric("skin_temperature_delta", "Abweichung der Hauttemperatur", "°C", Aggregation.Average,
                v => Number(v, "nightlyTemperatureCelsius") - Number(v, "baselineTemperatureCelsius")),
            Avg("skin_temperature_baseline", "Übliche Hauttemperatur im Schlaf", "°C", "baselineTemperatureCelsius"),
            Avg("skin_temperature_deviation", "Streuung der Hauttemperatur", "°C", "relativeNightlyStddev30dCelsius")),
        Daily("daily-heart-rate-zones", "dailyHeartRateZones", Vitals, MeasurementScope,
            ZoneStart("zone_start_light", "Pulszone leicht ab", "LIGHT"),
            ZoneStart("zone_start_moderate", "Pulszone moderat ab", "MODERATE"),
            ZoneStart("zone_start_vigorous", "Pulszone intensiv ab", "VIGOROUS"),
            ZoneStart("zone_start_peak", "Pulszone Spitze ab", "PEAK"),
            Metric("zone_end_peak", "Pulszone Spitze bis", "bpm", Aggregation.Average,
                v => FromList(v, "heartRateZones", "heartRateZoneType", "PEAK", "maxBeatsPerMinute"))),
        Daily("daily-vo2-max", "dailyVo2Max", Exercise, ActivityScope,
            Avg("vo2_max_daily", "VO2max pro Tag", "ml/kg/min", "vo2Max")),

        DailyRollUp("total-calories", "totalCalories", 14,
            Sum("calories_total", "Kalorien gesamt", "kcal", "kcalSum")),
        DailyRollUp("calories-in-heart-rate-zone", "caloriesInHeartRateZone", 14,
            Zone("calories_zone_light", "Kalorien Zone leicht", "LIGHT"),
            Zone("calories_zone_moderate", "Kalorien Zone moderat", "MODERATE"),
            Zone("calories_zone_vigorous", "Kalorien Zone intensiv", "VIGOROUS"),
            Zone("calories_zone_peak", "Kalorien Zone Spitze", "PEAK")),

        new("sleep", "sleep", Sleep, SleepScope, PointKind.Sleep,
        [
            Sum("sleep_asleep", "Schlafdauer", "min", "summary.minutesAsleep"),
            Sum("sleep_awake", "Wach im Bett", "min", "summary.minutesAwake"),
            SleepStage("sleep_deep", "Tiefschlaf", "DEEP"),
            SleepStage("sleep_light", "Leichtschlaf", "LIGHT"),
            SleepStage("sleep_rem", "REM-Schlaf", "REM"),
            SleepStage("sleep_restless", "Unruhiger Schlaf", "RESTLESS"),
            Metric("sleep_awakenings", "Wachphasen", "Anzahl", Aggregation.Sum,
                v => FromList(v, "summary.stagesSummary", "type", "AWAKE", "count")),
            Sum("sleep_latency", "Einschlafdauer", "min", "summary.minutesToFallAsleep"),
            Sum("sleep_after_wake", "Im Bett nach dem Aufwachen", "min", "summary.minutesAfterWakeUp"),
            Sum("sleep_period", "Zeit im Bett", "min", "summary.minutesInSleepPeriod"),
        ]) { PageSize = 25 },
        Sample("respiratory-rate-sleep-summary", "respiratoryRateSleepSummary", Sleep, MeasurementScope,
            Vital("respiratory_rate_sleep", "Atemfrequenz im Schlaf", "1/min", "fullSleepStats.breathsPerMinute"),
            Vital("respiratory_rate_deep", "Atemfrequenz im Tiefschlaf", "1/min", "deepSleepStats.breathsPerMinute"),
            Vital("respiratory_rate_light", "Atemfrequenz im Leichtschlaf", "1/min", "lightSleepStats.breathsPerMinute"),
            Vital("respiratory_rate_rem", "Atemfrequenz im REM-Schlaf", "1/min", "remSleepStats.breathsPerMinute"),
            Avg("respiratory_rate_sleep_deviation", "Streuung der Atemfrequenz im Schlaf", "1/min", "fullSleepStats.standardDeviation")),

        Interval("exercise", "exercise", Exercise, ActivityScope,
            Metric("exercise_minutes", "Trainingsdauer", "min", Aggregation.Sum,
                v => Seconds(v, "activeDuration") / 60),
            Sum("exercise_calories", "Kalorien im Training", "kcal", "metricsSummary.caloriesKcal"),
            Sum("exercise_distance", "Trainingsdistanz", "km", "metricsSummary.distanceMillimeters", 1e-6),
            Avg("exercise_heart_rate", "Puls im Training", "bpm", "metricsSummary.averageHeartRateBeatsPerMinute"),
            Sum("exercise_zone_minutes", "Aktivzonenminuten im Training", "min", "metricsSummary.activeZoneMinutes"),
            Sum("exercise_steps", "Schritte im Training", "Schritte", "metricsSummary.steps"),
            Sum("exercise_elevation_gain", "Höhenmeter im Training", "m", "metricsSummary.elevationGainMillimeters", 1e-3),
            Avg("exercise_speed", "Geschwindigkeit im Training", "km/h", "metricsSummary.averageSpeedMillimetersPerSecond", 0.0036),
            Avg("exercise_step_cadence", "Schrittfrequenz im Training", "1/min", "metricsSummary.mobilityMetrics.avgCadenceStepsPerMinute"),
            Avg("exercise_stride_length", "Schrittlänge im Training", "cm", "metricsSummary.mobilityMetrics.avgStrideLengthMillimeters", 0.1),
            Avg("exercise_vertical_oscillation", "Vertikale Bewegung im Training", "cm",
                "metricsSummary.mobilityMetrics.avgVerticalOscillationMillimeters", 0.1),
            Avg("exercise_vertical_ratio", "Vertikales Verhältnis im Training", "%", "metricsSummary.mobilityMetrics.avgVerticalRatio"),
            Metric("exercise_ground_contact", "Bodenkontakt im Training", "ms", Aggregation.Average,
                v => Seconds(v, "metricsSummary.mobilityMetrics.avgGroundContactTimeDuration") * 1000),
            Sum("exercise_swim_lengths", "Bahnen im Training", "Bahnen", "metricsSummary.totalSwimLengths"),
            Avg("exercise_vo2_max_run", "VO2max im Lauftraining", "ml/kg/min", "metricsSummary.runVo2Max"),
            ExerciseZone("exercise_zone_light", "Training in Pulszone leicht", "lightTime"),
            ExerciseZone("exercise_zone_moderate", "Training in Pulszone moderat", "moderateTime"),
            ExerciseZone("exercise_zone_vigorous", "Training in Pulszone intensiv", "vigorousTime"),
            ExerciseZone("exercise_zone_peak", "Training in Pulszone Spitze", "peakTime"))
            with { PageSize = 25 },
        Sample("vo2-max", "vo2Max", Exercise, ActivityScope, Avg("vo2_max", "VO2max", "ml/kg/min", "vo2Max")),
        Sample("run-vo2-max", "runVo2Max", Exercise, ActivityScope, Avg("vo2_max_run", "VO2max beim Laufen", "ml/kg/min", "runVo2Max")),
        Interval("swim-lengths-data", "swimLengthsData", Exercise, ActivityScope,
            Sum("swim_strokes", "Schwimmzüge", "Züge", "strokeCount")),

        Sample("weight", "weight", Body, MeasurementScope, Avg("weight", "Gewicht", "kg", "weightGrams", 1e-3)),
        Sample("body-fat", "bodyFat", Body, MeasurementScope, Avg("body_fat", "Körperfett", "%", "percentage")),
        Sample("height", "height", Body, MeasurementScope, Avg("height", "Größe", "cm", "heightMillimeters", 0.1)),
        Sample("core-body-temperature", "coreBodyTemperature", Body, MeasurementScope,
            Avg("body_temperature", "Körpertemperatur", "°C", "temperatureCelsius")),
        Sample("blood-glucose", "bloodGlucose", Body, MeasurementScope,
            Avg("blood_glucose", "Blutzucker", "mg/dl", "bloodGlucoseMilligramsPerDeciliter")),

        Interval("nutrition-log", "nutritionLog", Nutrition, NutritionScope,
        [
            Sum("nutrition_calories", "Aufgenommene Kalorien", "kcal", "energy.kcal"),
            Sum("nutrition_carbs", "Kohlenhydrate", "g", "totalCarbohydrate.grams"),
            Sum("nutrition_fat", "Fett", "g", "totalFat.grams"),
            .. Nutrients,
        ]),
        Interval("hydration-log", "hydrationLog", Nutrition, NutritionScope,
            Sum("hydration", "Trinkmenge", "ml", "amountConsumed.milliliters")),

        new("electrocardiogram", "electrocardiogram", Vitals, EcgScope, PointKind.Electrocardiogram,
            [Avg("ecg_heart_rate", "Puls im EKG", "bpm", "beatsPerMinuteAvg")]) { Mode = FetchMode.List, ChunkDays = 3650, PageSize = 100 },
        Interval("irregular-rhythm-notification", "irregularRhythmNotification", Vitals, RhythmScope,
            Metric("irregular_rhythm_alerts", "Hinweise auf unregelmäßigen Herzrhythmus", "Anzahl", Aggregation.Sum, _ => 1))
            with { Mode = FetchMode.List, ChunkDays = 90 },
        Interval("heart-rate-notification", "heartRateNotification", Vitals, MeasurementScope,
            Avg("heart_rate_alert", "Pulswarnung", "bpm", "triggerValueBeatsPerMinute"),
            Avg("heart_rate_alert_threshold", "Schwelle der Pulswarnung", "bpm", "thresholdBeatsPerMinute"))
            with { Mode = FetchMode.List, ApiVersion = Beta, ChunkDays = 90 },
        Interval("mindfulness-session", "mindfulnessSession", Vitals, MindfulnessScope,
            Metric("mindfulness_minutes", "Achtsamkeit", "min", Aggregation.Sum, IntervalMinutes),
            Avg("mindfulness_heart_rate", "Puls bei Achtsamkeit", "bpm", "heartRateSummary.averageBeatsPerMinute"),
            Avg("mindfulness_heart_rate_start", "Puls zu Beginn der Achtsamkeit", "bpm", "heartRateSummary.startBeatsPerMinute"),
            Avg("mindfulness_heart_rate_end", "Puls am Ende der Achtsamkeit", "bpm", "heartRateSummary.endBeatsPerMinute"))
            with { ApiVersion = Beta, ChunkDays = 90 },

        Dense(Interval("steps", "steps", Activity, ActivityScope, Sum("steps", "Schritte", "Schritte", "count"))),
        Dense(Interval("distance", "distance", Activity, ActivityScope, Sum("distance", "Distanz", "km", "millimeters", 1e-6))),
        Dense(Interval("floors", "floors", Activity, ActivityScope, Sum("floors", "Etagen", "Etagen", "count"))),
        Dense(Interval("altitude", "altitude", Activity, ActivityScope, Sum("elevation_gain", "Höhenmeter", "m", "gainMillimeters", 1e-3))),
        Dense(Interval("active-energy-burned", "activeEnergyBurned", Activity, ActivityScope,
            Sum("calories_active", "Aktive Kalorien", "kcal", "kcal"))),
        Dense(Interval("active-zone-minutes", "activeZoneMinutes", Activity, ActivityScope,
            Sum("active_zone_minutes", "Aktivzonenminuten", "min", "activeZoneMinutes"),
            ActiveZone("active_zone_minutes_fat_burn", "Aktivzonenminuten Fettverbrennung", "FAT_BURN"),
            ActiveZone("active_zone_minutes_cardio", "Aktivzonenminuten Cardio", "CARDIO"),
            ActiveZone("active_zone_minutes_peak", "Aktivzonenminuten Spitze", "PEAK"))),
        Dense(Interval("active-minutes", "activeMinutes", Activity, ActivityScope,
            ActiveLevel("active_minutes_light", "Aktive Minuten leicht", "LIGHT"),
            ActiveLevel("active_minutes_moderate", "Aktive Minuten moderat", "MODERATE"),
            ActiveLevel("active_minutes_vigorous", "Aktive Minuten intensiv", "VIGOROUS"))),
        Dense(Interval("sedentary-period", "sedentaryPeriod", Activity, ActivityScope,
            Metric("sedentary_minutes", "Sitzzeit", "min", Aggregation.Sum, IntervalMinutes))),
        Dense(Interval("activity-level", "activityLevel", Activity, ActivityScope,
            MinutesWhen("level_sedentary", "Minuten ohne Bewegung", "activityLevelType", "SEDENTARY"),
            MinutesWhen("level_light", "Minuten leicht aktiv", "activityLevelType", "LIGHTLY_ACTIVE"),
            MinutesWhen("level_moderate", "Minuten mäßig aktiv", "activityLevelType", "MODERATELY_ACTIVE"),
            MinutesWhen("level_very_active", "Minuten sehr aktiv", "activityLevelType", "VERY_ACTIVE"))),
        Dense(Interval("time-in-heart-rate-zone", "timeInHeartRateZone", Activity, ActivityScope,
            MinutesWhen("zone_light", "Pulszone leicht", "heartRateZoneType", "LIGHT"),
            MinutesWhen("zone_moderate", "Pulszone moderat", "heartRateZoneType", "MODERATE"),
            MinutesWhen("zone_vigorous", "Pulszone intensiv", "heartRateZoneType", "VIGOROUS"),
            MinutesWhen("zone_peak", "Pulszone Spitze", "heartRateZoneType", "PEAK"))),

        Dense(Sample("speed", "speed", Exercise, ActivityScope, Avg("speed", "Geschwindigkeit", "km/h", "millimetersPerSecond", 0.0036)))
            with { ApiVersion = Beta },
        Dense(Sample("step-cadence", "stepCadence", Exercise, ActivityScope, Avg("step_cadence", "Schrittfrequenz", "1/min", "stepsPerMinute")))
            with { ApiVersion = Beta },
        Dense(Sample("stride-length", "strideLength", Exercise, ActivityScope, Avg("stride_length", "Schrittlänge", "cm", "millimeters", 0.1)))
            with { ApiVersion = Beta },
        Dense(Sample("running-vertical-oscillation", "runningVerticalOscillation", Exercise, ActivityScope,
            Avg("vertical_oscillation", "Vertikale Bewegung beim Laufen", "cm", "millimeters", 0.1)))
            with { ApiVersion = Beta },

        Dense(Sample("heart-rate-variability", "heartRateVariability", Vitals, MeasurementScope,
            Vital("hrv", "HRV im Verlauf", "ms", "rootMeanSquareOfSuccessiveDifferencesMilliseconds"),
            Vital("hrv_sdnn", "HRV im Verlauf (SDNN)", "ms", "standardDeviationMilliseconds"))),
        Dense(Sample("oxygen-saturation", "oxygenSaturation", Vitals, MeasurementScope, Vital("spo2", "SpO2 im Verlauf", "%", "percentage"))),
        // Der Aufbau von sensorData ist noch Beta, deshalb bleibt hier das Original-JSON erhalten.
        Sample("skin-temperature-sensors", "skinTemperatureSensors", Vitals, MeasurementScope,
            SensorTemperature("skin_temperature_sensor", "Hauttemperatur im Verlauf", "SKIN_TEMPERATURE_SENSOR"),
            SensorTemperature("device_temperature", "Gerätetemperatur im Verlauf", "INTERNAL_DEVICE_TEMPERATURE_SENSOR"))
            with { Mode = FetchMode.List, ApiVersion = Beta, ChunkDays = 7 },
        Dense(Sample("heart-rate", "heartRate", Vitals, MeasurementScope, Vital("heart_rate", "Puls", "bpm", "beatsPerMinute")))
            with { ChunkDays = 3 },
    ];

    private static IEnumerable<GoogleMetric> Nutrients =>
    [
        Nutrient("PROTEIN", "nutrition_protein", "Eiweiß", "g"),
        Nutrient("DIETARY_FIBER", "nutrition_fiber", "Ballaststoffe", "g"),
        Nutrient("SUGAR", "nutrition_sugar", "Zucker", "g"),
        Nutrient("SATURATED_FAT", "nutrition_saturated_fat", "Gesättigte Fettsäuren", "g"),
        Nutrient("UNSATURATED_FAT", "nutrition_unsaturated_fat", "Ungesättigte Fettsäuren", "g"),
        Nutrient("MONOUNSATURATED_FAT", "nutrition_monounsaturated_fat", "Einfach ungesättigte Fettsäuren", "g"),
        Nutrient("POLYUNSATURATED_FAT", "nutrition_polyunsaturated_fat", "Mehrfach ungesättigte Fettsäuren", "g"),
        Nutrient("TRANS_FAT", "nutrition_trans_fat", "Transfette", "g"),
        Nutrient("CHOLESTEROL", "nutrition_cholesterol", "Cholesterin", "mg"),
        Nutrient("CAFFEINE", "nutrition_caffeine", "Koffein", "mg"),
        Nutrient("SODIUM", "nutrition_sodium", "Natrium", "mg"),
        Nutrient("POTASSIUM", "nutrition_potassium", "Kalium", "mg"),
        Nutrient("CHLORIDE", "nutrition_chloride", "Chlorid", "mg"),
        Nutrient("CALCIUM", "nutrition_calcium", "Calcium", "mg"),
        Nutrient("MAGNESIUM", "nutrition_magnesium", "Magnesium", "mg"),
        Nutrient("PHOSPHORUS", "nutrition_phosphorus", "Phosphor", "mg"),
        Nutrient("IRON", "nutrition_iron", "Eisen", "mg"),
        Nutrient("ZINC", "nutrition_zinc", "Zink", "mg"),
        Nutrient("COPPER", "nutrition_copper", "Kupfer", "mg"),
        Nutrient("MANGANESE", "nutrition_manganese", "Mangan", "mg"),
        Nutrient("CHROMIUM", "nutrition_chromium", "Chrom", "µg"),
        Nutrient("IODINE", "nutrition_iodine", "Jod", "µg"),
        Nutrient("MOLYBDENUM", "nutrition_molybdenum", "Molybdän", "µg"),
        Nutrient("SELENIUM", "nutrition_selenium", "Selen", "µg"),
        Nutrient("VITAMIN_A", "nutrition_vitamin_a", "Vitamin A", "µg"),
        Nutrient("THIAMIN", "nutrition_thiamin", "Thiamin (B1)", "mg"),
        Nutrient("RIBOFLAVIN", "nutrition_riboflavin", "Riboflavin (B2)", "mg"),
        Nutrient("NIACIN", "nutrition_niacin", "Niacin (B3)", "mg"),
        Nutrient("PANTOTHENIC_ACID", "nutrition_pantothenic_acid", "Pantothensäure (B5)", "mg"),
        Nutrient("VITAMIN_B6", "nutrition_vitamin_b6", "Vitamin B6", "mg"),
        Nutrient("BIOTIN", "nutrition_biotin", "Biotin (B7)", "µg"),
        Nutrient("FOLATE", "nutrition_folate", "Folat (B9)", "µg"),
        Nutrient("FOLIC_ACID", "nutrition_folic_acid", "Folsäure", "µg"),
        Nutrient("VITAMIN_B12", "nutrition_vitamin_b12", "Vitamin B12", "µg"),
        Nutrient("VITAMIN_C", "nutrition_vitamin_c", "Vitamin C", "mg"),
        Nutrient("VITAMIN_D", "nutrition_vitamin_d", "Vitamin D", "µg"),
        Nutrient("VITAMIN_E", "nutrition_vitamin_e", "Vitamin E", "mg"),
        Nutrient("VITAMIN_K", "nutrition_vitamin_k", "Vitamin K", "µg"),
    ];

    public static IReadOnlyList<string> RequiredScopes { get; } =
        [.. All.Select(d => d.Scope).Append(LocationScope).Distinct()];

    private static GoogleDataType Daily(
        string id, string property, string group, string scope, params GoogleMetric[] metrics) =>
        new(id, property, group, scope, PointKind.Daily, metrics) { ChunkDays = 90 };

    private static GoogleDataType DailyRollUp(string id, string property, int maxDays, params GoogleMetric[] metrics) =>
        new(id, property, Activity, ActivityScope, PointKind.Daily, metrics)
        {
            Mode = FetchMode.DailyRollUp,
            ChunkDays = maxDays,
            PageSize = maxDays,
        };

    private static GoogleDataType Sample(
        string id, string property, string group, string scope, params GoogleMetric[] metrics) =>
        new(id, property, group, scope, PointKind.Sample, metrics);

    private static GoogleDataType Interval(
        string id, string property, string group, string scope, params GoogleMetric[] metrics) =>
        new(id, property, group, scope, PointKind.Interval, metrics);

    private static GoogleDataType Dense(GoogleDataType definition) =>
        definition with { KeepJson = false, ChunkDays = 7 };

    private static GoogleMetric Metric(
        string key, string label, string unit, Aggregation aggregation, Func<JsonElement, double?> value) =>
        new(new Metric(key, label, unit, aggregation), value);

    private static GoogleMetric Avg(string key, string label, string unit, string path, double factor = 1) =>
        Metric(key, label, unit, Aggregation.Average, v => Number(v, path) * factor);

    /// <summary>Manche Uhren melden 0, wenn sie nicht messen konnten. Bei Puls, HRV, SpO2 und Atmung ist das kein möglicher Wert.</summary>
    private static GoogleMetric Vital(string key, string label, string unit, string path) =>
        Metric(key, label, unit, Aggregation.Average, v => Number(v, path) is > 0 and var value ? value : null);

    private static GoogleMetric Sum(string key, string label, string unit, string path, double factor = 1) =>
        Metric(key, label, unit, Aggregation.Sum, v => Number(v, path) * factor);

    private static GoogleMetric Zone(string key, string label, string zone) =>
        Metric(key, label, "kcal", Aggregation.Sum, v => FromList(v, "caloriesInHeartRateZones", "heartRateZone", zone, "kcal"));

    private static GoogleMetric SleepStage(string key, string label, string stage) =>
        Metric(key, label, "min", Aggregation.Sum, v => FromList(v, "summary.stagesSummary", "type", stage, "minutes"));

    private static GoogleMetric ZoneStart(string key, string label, string zone) =>
        Metric(key, label, "bpm", Aggregation.Average, v => FromList(v, "heartRateZones", "heartRateZoneType", zone, "minBeatsPerMinute"));

    /// <summary>Google nennt alle Nährstoffe in Gramm.</summary>
    private static GoogleMetric Nutrient(string nutrient, string key, string label, string unit)
    {
        var factor = unit switch { "mg" => 1e3, "µg" => 1e6, _ => 1 };
        return Metric(key, label, unit, Aggregation.Sum, v => FromList(v, "nutrients", "nutrient", nutrient, "quantity.grams") * factor);
    }

    private static GoogleMetric ActiveLevel(string key, string label, string level) =>
        Metric(key, label, "min", Aggregation.Sum, v => FromList(v, "activeMinutesByActivityLevel", "activityLevel", level, "activeMinutes"));

    private static GoogleMetric ActiveZone(string key, string label, string zone) =>
        Metric(key, label, "min", Aggregation.Sum, v => Text(v, "heartRateZone") == zone ? Number(v, "activeZoneMinutes") : null);

    private static GoogleMetric ExerciseZone(string key, string label, string field) =>
        Metric(key, label, "min", Aggregation.Sum, v => Seconds(v, $"metricsSummary.heartRateZoneDurations.{field}") / 60);

    private static GoogleMetric SensorTemperature(string key, string label, string sensor) =>
        Metric(key, label, "°C", Aggregation.Average, v => FromList(v, "sensorData", "metadata.sensorType", sensor, "temperatureCelsius"));

    private static GoogleMetric MinutesWhen(string key, string label, string property, string expected) =>
        Metric(key, label, "min", Aggregation.Sum, v => Text(v, property) == expected ? IntervalMinutes(v) : null);

    private static double? IntervalMinutes(JsonElement value) =>
        Timestamp(value, "interval.endTime") is { } end && Timestamp(value, "interval.startTime") is { } start
            ? (end - start).TotalMinutes
            : null;
}
