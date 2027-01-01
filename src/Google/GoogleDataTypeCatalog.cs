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
            Avg("resting_heart_rate", "Ruhepuls", "bpm", "beatsPerMinute")),
        Daily("daily-heart-rate-variability", "dailyHeartRateVariability", Vitals, MeasurementScope,
            Avg("hrv_daily", "HRV pro Tag", "ms", "averageHeartRateVariabilityMilliseconds"),
            Avg("hrv_deep_sleep", "HRV im Tiefschlaf", "ms", "deepSleepRootMeanSquareOfSuccessiveDifferencesMilliseconds")),
        Daily("daily-oxygen-saturation", "dailyOxygenSaturation", Vitals, MeasurementScope,
            Avg("spo2_daily", "SpO2 pro Nacht", "%", "averagePercentage"),
            Avg("spo2_daily_low", "SpO2 untere Grenze", "%", "lowerBoundPercentage")),
        Daily("daily-respiratory-rate", "dailyRespiratoryRate", Vitals, MeasurementScope,
            Avg("respiratory_rate", "Atemfrequenz", "1/min", "breathsPerMinute")),
        Daily("daily-sleep-temperature-derivations", "dailySleepTemperatureDerivations", Vitals, MeasurementScope,
            Avg("skin_temperature", "Hauttemperatur im Schlaf", "°C", "nightlyTemperatureCelsius"),
            Metric("skin_temperature_delta", "Abweichung der Hauttemperatur", "°C", Aggregation.Average,
                v => Number(v, "nightlyTemperatureCelsius") - Number(v, "baselineTemperatureCelsius"))),
        Daily("daily-heart-rate-zones", "dailyHeartRateZones", Vitals, MeasurementScope),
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
        ]) { PageSize = 25 },
        Sample("respiratory-rate-sleep-summary", "respiratoryRateSleepSummary", Sleep, MeasurementScope,
            Avg("respiratory_rate_sleep", "Atemfrequenz im Schlaf", "1/min", "fullSleepStats.breathsPerMinute"),
            Avg("respiratory_rate_deep", "Atemfrequenz im Tiefschlaf", "1/min", "deepSleepStats.breathsPerMinute")),

        Interval("exercise", "exercise", Exercise, ActivityScope,
            Metric("exercise_minutes", "Trainingsdauer", "min", Aggregation.Sum,
                v => Seconds(v, "activeDuration") / 60),
            Sum("exercise_calories", "Kalorien im Training", "kcal", "metricsSummary.caloriesKcal"),
            Sum("exercise_distance", "Trainingsdistanz", "km", "metricsSummary.distanceMillimeters", 1e-6))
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
            Sum("nutrition_calories", "Aufgenommene Kalorien", "kcal", "energy.kcal"),
            Sum("nutrition_carbs", "Kohlenhydrate", "g", "totalCarbohydrate.grams"),
            Sum("nutrition_fat", "Fett", "g", "totalFat.grams"),
            Metric("nutrition_protein", "Eiweiß", "g", Aggregation.Sum,
                v => FromList(v, "nutrients", "nutrient", "PROTEIN", "quantity.grams"))),
        Interval("hydration-log", "hydrationLog", Nutrition, NutritionScope,
            Sum("hydration", "Trinkmenge", "ml", "amountConsumed.milliliters")),

        new("electrocardiogram", "electrocardiogram", Vitals, EcgScope, PointKind.Electrocardiogram,
            [Avg("ecg_heart_rate", "Puls im EKG", "bpm", "beatsPerMinuteAvg")]) { Mode = FetchMode.List, ChunkDays = 3650, PageSize = 100 },
        Interval("irregular-rhythm-notification", "irregularRhythmNotification", Vitals, RhythmScope)
            with { Mode = FetchMode.List, ChunkDays = 90 },
        Interval("heart-rate-notification", "heartRateNotification", Vitals, MeasurementScope,
            Avg("heart_rate_alert", "Pulswarnung", "bpm", "triggerValueBeatsPerMinute"))
            with { Mode = FetchMode.List, ApiVersion = Beta, ChunkDays = 90 },
        Interval("mindfulness-session", "mindfulnessSession", Vitals, MindfulnessScope,
            Metric("mindfulness_minutes", "Achtsamkeit", "min", Aggregation.Sum, IntervalMinutes))
            with { ApiVersion = Beta, ChunkDays = 90 },

        Dense(Interval("steps", "steps", Activity, ActivityScope, Sum("steps", "Schritte", "Schritte", "count"))),
        Dense(Interval("distance", "distance", Activity, ActivityScope, Sum("distance", "Distanz", "km", "millimeters", 1e-6))),
        Dense(Interval("floors", "floors", Activity, ActivityScope, Sum("floors", "Etagen", "Etagen", "count"))),
        Dense(Interval("altitude", "altitude", Activity, ActivityScope, Sum("elevation_gain", "Höhenmeter", "m", "gainMillimeters", 1e-3))),
        Dense(Interval("active-energy-burned", "activeEnergyBurned", Activity, ActivityScope,
            Sum("calories_active", "Aktive Kalorien", "kcal", "kcal"))),
        Dense(Interval("active-zone-minutes", "activeZoneMinutes", Activity, ActivityScope,
            Sum("active_zone_minutes", "Aktivzonenminuten", "min", "activeZoneMinutes"))),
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
            Avg("hrv", "HRV im Verlauf", "ms", "rootMeanSquareOfSuccessiveDifferencesMilliseconds"))),
        Dense(Sample("oxygen-saturation", "oxygenSaturation", Vitals, MeasurementScope, Avg("spo2", "SpO2 im Verlauf", "%", "percentage"))),
        // Der Aufbau von sensorData ist noch Beta, deshalb bleibt hier das Original-JSON erhalten.
        Sample("skin-temperature-sensors", "skinTemperatureSensors", Vitals, MeasurementScope)
            with { Mode = FetchMode.List, ApiVersion = Beta, ChunkDays = 7 },
        Dense(Sample("heart-rate", "heartRate", Vitals, MeasurementScope, Avg("heart_rate", "Puls", "bpm", "beatsPerMinute")))
            with { ChunkDays = 3 },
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

    private static GoogleMetric Sum(string key, string label, string unit, string path, double factor = 1) =>
        Metric(key, label, unit, Aggregation.Sum, v => Number(v, path) * factor);

    private static GoogleMetric Zone(string key, string label, string zone) =>
        Metric(key, label, "kcal", Aggregation.Sum, v => FromList(v, "caloriesInHeartRateZones", "heartRateZone", zone, "kcal"));

    private static GoogleMetric SleepStage(string key, string label, string stage) =>
        Metric(key, label, "min", Aggregation.Sum, v => FromList(v, "summary.stagesSummary", "type", stage, "minutes"));

    private static GoogleMetric ActiveLevel(string key, string label, string level) =>
        Metric(key, label, "min", Aggregation.Sum, v => FromList(v, "activeMinutesByActivityLevel", "activityLevel", level, "activeMinutes"));

    private static GoogleMetric MinutesWhen(string key, string label, string property, string expected) =>
        Metric(key, label, "min", Aggregation.Sum, v => Text(v, property) == expected ? IntervalMinutes(v) : null);

    private static double? IntervalMinutes(JsonElement value) =>
        Timestamp(value, "interval.endTime") is { } end && Timestamp(value, "interval.startTime") is { } start
            ? (end - start).TotalMinutes
            : null;
}
