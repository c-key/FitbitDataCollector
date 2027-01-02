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

    private const string CycleStart = "daySummary.startDate.localDate";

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
            Avg("heart_rate_min", "Niedrigstes Pulsmittel des Tages", "bpm", "heartRate.minValue"),
            Avg("heart_rate_max", "Höchstes Pulsmittel des Tages", "bpm", "heartRate.maxValue"),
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
            Sum("body_battery_drained", "Body Battery verbraucht", "Punkte", "bodyBattery.drainedValue"),
            Avg("body_battery_end_of_day", "Body Battery am Ende des Tages", "von 100", "bodyBattery.endOfDayValue"),
            Sum("stress_uncategorized_minutes", "Stress ohne Zuordnung", "min", "stress.uncategorizedDurationInMillis", 1 / 60_000.0),
            Any("altitude_average", "Mittlere Höhe über dem Meer", "m", "pulseOx.avgAltitudeInMeters")),
        DailySummary("daily-nutrition", Nutrition, keepJson: false,
            Sum("hydration", "Trinkmenge", "ml", "hydration.consumedInFractionalMl"),
            Sum("nutrition_calories", "Aufgenommene Kalorien", "kcal", "calories.consumedValue")),
        new("daily-hydration", Nutrition, 31,
            [
                Sum("hydration_sweat_loss", "Wasserverlust durch Schwitzen", "ml", "sweatLossInML"),
                Sum("hydration_activity", "Trinkmenge im Training", "ml", "activityIntakeInML"),
            ],
            (from, to) => $"/usersummary-service/stats/hydration/daily/{from}/{to}",
            (type, root, _) => GarminParser.Days(type, GarminParser.List(root, ""), CalendarDate, keepJson: false)),

        // Für andere Tageslisten nennt Garmin 28 oder 31 Tage als Grenze, hier keine. 28 Tage gehen in beiden Fällen.
        new("daily-heart-rate-variability", Vitals, 28,
            [
                Avg("hrv_daily", "HRV pro Tag", "ms", "lastNightAvg"),
                Avg("hrv_week", "HRV im Wochenmittel", "ms", "weeklyAvg"),
                Avg("hrv_daily_high", "HRV, höchste fünf Minuten der Nacht", "ms", "lastNight5MinHigh"),
                Avg("hrv_low_limit", "HRV niedrig bis", "ms", "baseline.lowUpper"),
                Avg("hrv_balanced_from", "HRV ausgeglichen ab", "ms", "baseline.balancedLow"),
                Avg("hrv_balanced_to", "HRV ausgeglichen bis", "ms", "baseline.balancedUpper"),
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
                Avg("sleep_deep_share", "Anteil Tiefschlaf", "%", "sleepScores.deepPercentage.value"),
                Avg("sleep_light_share", "Anteil Leichtschlaf", "%", "sleepScores.lightPercentage.value"),
                Avg("sleep_rem_share", "Anteil REM-Schlaf", "%", "sleepScores.remPercentage.value"),
                Avg("spo2_daily", "SpO2 pro Nacht", "%", "averageSpO2Value"),
                Avg("spo2_daily_low", "SpO2 untere Grenze", "%", "lowestSpO2Value"),
                Avg("spo2_daily_high", "SpO2 obere Grenze", "%", "highestSpO2Value"),
                Avg("respiratory_rate_sleep", "Atemfrequenz im Schlaf", "1/min", "averageRespirationValue"),
                Avg("respiratory_rate_sleep_min", "Niedrigste Atemfrequenz im Schlaf", "1/min", "lowestRespirationValue"),
                Avg("respiratory_rate_sleep_max", "Höchste Atemfrequenz im Schlaf", "1/min", "highestRespirationValue"),
                Avg("heart_rate_sleep", "Puls im Schlaf", "bpm", "avgHeartRate"),
                Avg("stress_sleep", "Stress im Schlaf", "von 100", "avgSleepStress"),
                Sum("spo2_sleep_alerts", "SpO2-Werte unter der Warnschwelle im Schlaf", "Anzahl", "numberOfEventsBelowThreshold"),
                Metric("sleep_need", "Schlafbedarf", "min", Aggregation.Average, v => Minutes(Positive(v, "sleepNeed.actual"))),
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
                Sum("exercise_moving_minutes", "Zeit in Bewegung im Training", "min", "movingDuration", 1 / 60.0),
                Sum("exercise_calories_resting", "Kalorien in Ruhe während des Trainings", "kcal", "bmrCalories"),
                Sum("exercise_minutes_moderate", "Moderate Minuten im Training", "min", "moderateIntensityMinutes"),
                Sum("exercise_minutes_vigorous", "Intensive Minuten im Training", "min", "vigorousIntensityMinutes"),
                Sum("exercise_zone_1", "Training in Pulszone 1", "min", "hrTimeInZone_1", 1 / 60.0),
                Sum("exercise_zone_2", "Training in Pulszone 2", "min", "hrTimeInZone_2", 1 / 60.0),
                Sum("exercise_zone_3", "Training in Pulszone 3", "min", "hrTimeInZone_3", 1 / 60.0),
                Sum("exercise_zone_4", "Training in Pulszone 4", "min", "hrTimeInZone_4", 1 / 60.0),
                Sum("exercise_zone_5", "Training in Pulszone 5", "min", "hrTimeInZone_5", 1 / 60.0),
                Sum("exercise_power_zone_1", "Training in Leistungszone 1", "min", "powerTimeInZone_1", 1 / 60.0),
                Sum("exercise_power_zone_2", "Training in Leistungszone 2", "min", "powerTimeInZone_2", 1 / 60.0),
                Sum("exercise_power_zone_3", "Training in Leistungszone 3", "min", "powerTimeInZone_3", 1 / 60.0),
                Sum("exercise_power_zone_4", "Training in Leistungszone 4", "min", "powerTimeInZone_4", 1 / 60.0),
                Sum("exercise_power_zone_5", "Training in Leistungszone 5", "min", "powerTimeInZone_5", 1 / 60.0),
                Sum("exercise_power_zone_6", "Training in Leistungszone 6", "min", "powerTimeInZone_6", 1 / 60.0),
                Sum("exercise_power_zone_7", "Training in Leistungszone 7", "min", "powerTimeInZone_7", 1 / 60.0),
                Avg("exercise_power_max", "Höchste Leistung im Training", "W", "maxPower"),
                Avg("exercise_power_5s", "Beste Leistung über 5 Sekunden", "W", "maxAvgPower_5"),
                Avg("exercise_power_1min", "Beste Leistung über 1 Minute", "W", "maxAvgPower_60"),
                Avg("exercise_power_5min", "Beste Leistung über 5 Minuten", "W", "maxAvgPower_300"),
                Avg("exercise_power_20min", "Beste Leistung über 20 Minuten", "W", "maxAvgPower_1200"),
                Avg("exercise_power_60min", "Beste Leistung über 60 Minuten", "W", "maxAvgPower_3600"),
                Avg("exercise_stress_score", "Training Stress Score", "Punkte", "trainingStressScore"),
                Avg("exercise_intensity_factor", "Intensitätsfaktor im Training", "%", "intensityFactor", 100),
                Avg("exercise_power_balance_left", "Anteil des linken Beins an der Leistung", "%", "avgLeftBalance"),
                Avg("exercise_power_standing", "Leistung im Stehen", "W", "avgStandingPower"),
                Avg("exercise_power_seated", "Leistung im Sitzen", "W", "avgSeatedPower"),
                Sum("exercise_standing_minutes", "Zeit im Stehen auf dem Rad", "min", "standingTime", 1 / 60.0),
                Sum("exercise_seated_minutes", "Zeit im Sitzen auf dem Rad", "min", "seatedTime", 1 / 60.0),
                Avg("exercise_force", "Kraft im Training", "N", "avgForce"),
                Avg("exercise_force_max", "Höchste Kraft im Training", "N", "maxForce"),
                Avg("lactate_threshold_heart_rate", "Puls an der Laktatschwelle", "bpm", "lactateThresholdBpm"),
                Avg("lactate_threshold_speed", "Geschwindigkeit an der Laktatschwelle", "km/h", "getlactateThresholdSpeed", 36),
                Avg("exercise_step_cadence_max", "Höchste Schrittfrequenz im Training", "1/min", "maxRunningCadenceInStepsPerMinute"),
                Avg("exercise_bike_cadence_max", "Höchste Trittfrequenz im Training", "1/min", "maxBikingCadenceInRevPerMinute"),
                Avg("exercise_speed_grade_adjusted", "Geschwindigkeit ohne Steigung gerechnet", "km/h", "avgGradeAdjustedSpeed", 3.6),
                Avg("exercise_ground_contact_balance", "Anteil des linken Fußes am Bodenkontakt", "%", "avgGroundContactBalance"),
                Avg("exercise_step_speed_loss", "Tempoverlust je Schritt", "%", "avgStepSpeedLossPercent"),
                Sum("exercise_impact_load", "Laufbelastung als Strecke", "km", "impactLoad", 1e-3),
                Avg("exercise_fastest_1k", "Schnellster Kilometer", "min", "fastestSplit_1000", 1 / 60.0),
                Avg("exercise_fastest_5k", "Schnellste 5 km", "min", "fastestSplit_5000", 1 / 60.0),
                Avg("exercise_fastest_10k", "Schnellste 10 km", "min", "fastestSplit_10000", 1 / 60.0),
                Avg("exercise_fastest_half_marathon", "Schnellster Halbmarathon", "min", "fastestSplit_21098", 1 / 60.0),
                Avg("exercise_fastest_marathon", "Schnellster Marathon", "min", "fastestSplit_42195", 1 / 60.0),
                Avg("exercise_swim_cadence", "Zugfrequenz im Training", "1/min", "averageSwimCadenceInStrokesPerMinute"),
                Avg("exercise_stroke_cadence", "Schlagfrequenz im Training", "1/min", "avgStrokeCadence"),
                Avg("exercise_swolf", "SWOLF", "Punkte", "averageSwolf"),
                Metric("exercise_strokes", "Züge im Training", "Züge", Aggregation.Sum, v => Positive(v, "strokes")),
                Avg("exercise_stroke_distance", "Strecke je Zug", "cm", "avgStrokeDistance"),
                Any("exercise_temperature_min", "Niedrigste Temperatur im Training", "°C", "minTemperature"),
                Any("exercise_temperature_max", "Höchste Temperatur im Training", "°C", "maxTemperature"),
                Any("exercise_altitude", "Mittlere Höhe im Training", "m", "avgElevation"),
                Any("exercise_altitude_min", "Tiefster Punkt im Training", "m", "minElevation"),
                Any("exercise_altitude_max", "Höchster Punkt im Training", "m", "maxElevation"),
                Avg("exercise_respiratory_rate_min", "Niedrigste Atemfrequenz im Training", "1/min", "minRespirationRate"),
                Avg("exercise_respiratory_rate_max", "Höchste Atemfrequenz im Training", "1/min", "maxRespirationRate"),
                Avg("exercise_stress_start", "Stress vor dem Training", "von 100", "startStress"),
                Avg("exercise_stress_end", "Stress nach dem Training", "von 100", "endStress"),
                Avg("exercise_stress_max", "Höchster Stress im Training", "von 100", "maxStress"),
                Metric("exercise_sweat_loss", "Geschätzter Schweißverlust im Training", "ml", Aggregation.Sum, v => Positive(v, "waterEstimated")),
                Metric("exercise_hydration", "Im Training getrunken", "ml", Aggregation.Sum, v => Positive(v, "waterConsumed")),
                Metric("exercise_sets", "Sätze im Krafttraining", "Sätze", Aggregation.Sum, v => Positive(v, "activeSets")),
                Metric("exercise_repetitions", "Wiederholungen im Krafttraining", "Anzahl", Aggregation.Sum, v => Positive(v, "totalReps")),
                Metric("exercise_floors", "Etagen im Training", "Etagen", Aggregation.Sum, v => Positive(v, "floorsClimbed")),
                Metric("exercise_jumps", "Sprünge im Training", "Anzahl", Aggregation.Sum, v => Positive(v, "jumpCount")),
                Avg("exercise_pack_weight", "Gewicht des Rucksacks", "kg", "beginPackWeight", 1e-3),
                Avg("exercise_grit", "Schwierigkeit der Strecke (Grit)", "Punkte", "avgGrit"),
                Avg("exercise_flow", "Fahrfluss (Flow)", "Punkte", "avgFlow"),
                Avg("dive_depth", "Mittlere Tauchtiefe", "m", "avgDepth", 0.01),
                Avg("dive_depth_max", "Größte Tauchtiefe", "m", "maxDepth", 0.01),
                Metric("dive_minutes", "Tauchzeit am Grund", "min", Aggregation.Sum, v => Positive(v, "bottomTime") / 60),
            ],
            ActivityList,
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
                Avg("physique_rating", "Körperbau", "Stufe", "physiqueRating"),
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
            [
                Avg("fitness_age", "Fitnessalter", "Jahre", "fitnessAge"),
                Avg("fitness_age_achievable", "Erreichbares Fitnessalter", "Jahre", "achievableFitnessAge"),
                Avg("vigorous_days_average", "Tage mit intensiver Aktivität je Woche", "Tage", "components.vigorousDaysAvg.value"),
                Avg("vigorous_minutes_average", "Intensive Minuten je Woche", "min", "components.vigorousMinutesAvg.value"),
            ],
            (_, to) => $"/fitnessage-service/fitnessage/v2/{to}?fullHistoryScan=false",
            (type, root, _) => GarminParser.Days(
                type, GarminParser.List(root, ""), v => GarminTime.Day(v, "lastUpdated"), keepJson: true)),

        new("wellness-activity", Vitals, 28,
            [
                Snapshot("snapshot_heart_rate", "Puls im Health Snapshot", "bpm", "HEART_RATE", "WRIST_HEART_RATE"),
                Snapshot("snapshot_hrv", "HRV im Health Snapshot", "ms", "RMSSD_HRV"),
                Snapshot("snapshot_hrv_sdrr", "HRV im Health Snapshot (SDRR)", "ms", "SDRR_HRV"),
                Snapshot("snapshot_spo2", "SpO2 im Health Snapshot", "%", "SPO2"),
                Snapshot("snapshot_respiratory_rate", "Atemfrequenz im Health Snapshot", "1/min", "RESPIRATION"),
                Snapshot("snapshot_stress", "Stress im Health Snapshot", "von 100", "STRESS"),
            ],
            (from, to) => $"/wellnessactivity-service/activity/summary/range/{from}/{to}",
            (type, root, zone) => GarminParser.Samples(
                type, GarminParser.List(root, ""), zone, "startTimestampGMT", "startTimestampLocal", keepJson: true)),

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

        // Eine Anfrage je Tag oder Training ohne Startgrenze dauert beim ersten Mal am längsten, deshalb ganz hinten.
        new("exercise-details", Exercise, 90,
            [
                Avg("exercise_heart_rate_min", "Niedrigster Puls im Training", "bpm", "summaryDTO.minHR"),
                Avg("exercise_heart_rate_recovery", "Pulserholung nach dem Training", "bpm", "summaryDTO.recoveryHeartRate"),
                Avg("exercise_speed_moving", "Geschwindigkeit in Bewegung", "km/h", "summaryDTO.averageMovingSpeed", 3.6),
                Any("exercise_temperature", "Temperatur im Training", "°C", "summaryDTO.averageTemperature"),
                Avg("stamina_start", "Ausdauerreserve zu Beginn des Trainings", "%", "summaryDTO.beginPotentialStamina"),
                Avg("stamina_end", "Ausdauerreserve am Ende des Trainings", "%", "summaryDTO.endPotentialStamina"),
                Avg("stamina_min", "Niedrigste Ausdauerreserve im Training", "%", "summaryDTO.minAvailableStamina"),
                Avg("exercise_perceived_effort", "Empfundene Anstrengung", "von 100", "summaryDTO.directWorkoutRpe"),
                Any("exercise_feeling", "Befinden im Training", "von 100", "summaryDTO.directWorkoutFeel"),
                Avg("exercise_spo2", "SpO2 im Training", "%", "summaryDTO.avgSpo2"),
                Avg("exercise_spo2_min", "Niedrigstes SpO2 im Training", "%", "summaryDTO.minSpo2"),
                Avg("exercise_spo2_max", "Höchstes SpO2 im Training", "%", "summaryDTO.maxSpo2"),
                Metric("exercise_work", "Geleistete Arbeit im Training", "kcal", Aggregation.Sum, v => Positive(v, "summaryDTO.totalWork")),
                Avg("functional_threshold_power", "Schwellenleistung (FTP)", "W", "summaryDTO.functionalThresholdPower"),
                Avg("pedal_smoothness_left", "Gleichmäßigkeit des Tritts links", "%", "summaryDTO.leftPedalSmoothness"),
                Avg("pedal_smoothness_right", "Gleichmäßigkeit des Tritts rechts", "%", "summaryDTO.rightPedalSmoothness"),
                Avg("torque_effectiveness_left", "Wirksamkeit des Drehmoments links", "%", "summaryDTO.leftTorqueEffectiveness"),
                Avg("torque_effectiveness_right", "Wirksamkeit des Drehmoments rechts", "%", "summaryDTO.rightTorqueEffectiveness"),
            ],
            ActivityList,
            (type, root, zone) => GarminParser.Samples(
                type, [root], zone, "summaryDTO.startTimeGMT", "summaryDTO.startTimeLocal", keepJson: true))
            { PageSize = 50, DetailPath = id => $"/activity-service/activity/{id}" },

        // Zwei Datentypen lesen dieselbe Antwort, weil ein Datentyp genau eine Gruppe hat.
        DayDetails("daily-movement", Activity, keepJson: true,
            Sum("sedentary_minutes", "Sitzzeit", "min", "sedentarySeconds", 1 / 60.0),
            Sum("active_time", "Zeit in Bewegung", "min", "activeSeconds", 1 / 60.0),
            Sum("highly_active_time", "Zeit in starker Bewegung", "min", "highlyActiveSeconds", 1 / 60.0)),
        DayDetails("daily-recovery", Vitals, keepJson: false,
            Avg("resting_heart_rate_week", "Ruhepuls im Wochenmittel", "bpm", "lastSevenDaysAvgRestingHeartRate"),
            Avg("heart_rate_min_average", "Niedrigster Puls über zwei Minuten", "bpm", "minAvgHeartRate"),
            Avg("heart_rate_max_average", "Höchster Puls über zwei Minuten", "bpm", "maxAvgHeartRate"),
            // Alle anderen Antworten mitteln über zwei Minuten. Nur hier steht die Spitze, die auch die Garmin-App nennt.
            Avg("heart_rate_low", "Niedrigster Puls des Tages", "bpm", "minHeartRate"),
            Avg("heart_rate_peak", "Höchster Puls des Tages", "bpm", "maxHeartRate"),
            Avg("body_battery_wake", "Body Battery beim Aufwachen", "von 100", "bodyBatteryAtWakeTime"),
            Any("body_battery_sleep", "Body Battery im Schlaf geladen", "Punkte", "bodyBatteryDuringSleep")),
        new("nutrition-log", Nutrition, 30,
            [
                Sum("nutrition_carbs", "Kohlenhydrate", "g", "dailyNutritionContent.carbs"),
                Sum("nutrition_fat", "Fett", "g", "dailyNutritionContent.fat"),
                Sum("nutrition_protein", "Eiweiß", "g", "dailyNutritionContent.protein"),
                Nutrient("nutrition_fiber", "Ballaststoffe", "g", "fiber"),
                Nutrient("nutrition_sugar", "Zucker", "g", "sugar"),
                Nutrient("nutrition_added_sugar", "Zugesetzter Zucker", "g", "addedSugars"),
                Nutrient("nutrition_saturated_fat", "Gesättigte Fettsäuren", "g", "saturatedFat"),
                Nutrient("nutrition_monounsaturated_fat", "Einfach ungesättigte Fettsäuren", "g", "monounsaturatedFat"),
                Nutrient("nutrition_polyunsaturated_fat", "Mehrfach ungesättigte Fettsäuren", "g", "polyunsaturatedFat"),
                Nutrient("nutrition_trans_fat", "Transfette", "g", "transFat"),
                Nutrient("nutrition_cholesterol", "Cholesterin", "mg", "cholesterol"),
                Nutrient("nutrition_sodium", "Natrium", "mg", "sodium"),
                Nutrient("nutrition_potassium", "Kalium", "mg", "potassium"),
                Nutrient("nutrition_calcium", "Calcium", "mg", "calcium"),
                Nutrient("nutrition_iron", "Eisen", "mg", "iron"),
                Nutrient("nutrition_vitamin_a", "Vitamin A", "µg", "vitaminA"),
                Nutrient("nutrition_vitamin_c", "Vitamin C", "mg", "vitaminC"),
                Nutrient("nutrition_vitamin_d", "Vitamin D", "µg", "vitaminD"),
            ],
            (from, _) => $"/nutrition-service/food/logs/{from}?includeGoals=false&includeMedia=false",
            (type, root, _) => GarminParser.Days(type, [root], v => GarminTime.Day(v, "mealDate"), keepJson: true))
            { OneDayPerRequest = true },
        new("menstrual-cycle", "Zyklus", 30,
            [
                Avg("cycle_day", "Zyklustag", "Tag", "daySummary.dayInCycle"),
                Avg("period_length", "Dauer der Periode", "Tage", "daySummary.periodLength"),
                Avg("cycle_length", "Vorhergesagte Zykluslänge", "Tage", "daySummary.predictedCycleLength"),
                Avg("cycle_length_usual", "Übliche Zykluslänge", "Tage", "daySummary.analysis.cycleTypeAnalysis.medianCycleLength"),
                Metric("ovulation_day", "Vorhergesagter Eisprung am Zyklustag", "Tag", Aggregation.Average, OvulationDay),
                Avg("fertile_window_start", "Fruchtbares Fenster ab Zyklustag", "Tag", "daySummary.fertileWindowStart"),
                Avg("fertile_window_length", "Dauer des fruchtbaren Fensters", "Tage", "daySummary.lengthOfFertileWindow"),
                Avg("luteal_phase_start", "Lutealphase ab Zyklustag", "Tag", "daySummary.lutealPhaseStart"),
                Avg("pregnancy_week", "Schwangerschaftswoche", "Woche", "daySummary.numberOfWeek"),
                Metric("baby_movements", "Kindsbewegungen", "Anzahl", Aggregation.Sum, BabyMovements),
            ],
            (from, _) => $"/periodichealth-service/menstrualcycle/dayview/{from}?includeAnalysis=true",
            (type, root, _) => GarminParser.Days(type, [root], CycleDate, keepJson: true))
            { OneDayPerRequest = true, IsOptional = true },
    ];

    private static GarminDataType DailySummary(string id, string group, bool keepJson, params GarminMetric[] metrics) =>
        new(id, group, 90, metrics,
            (from, to) => $"/usersummary-service/v2/dailysummaries?startDate={from}&endDate={to}",
            (type, root, _) => GarminParser.Days(type, GarminParser.List(root, "data"), CalendarDate, keepJson));

    private static GarminDataType DayDetails(string id, string group, bool keepJson, params GarminMetric[] metrics) =>
        new(id, group, 30, metrics,
            (from, _) => $"/usersummary-service/usersummary/daily?calendarDate={from}",
            (type, root, _) => GarminParser.Days(type, [root], CalendarDate, keepJson))
        {
            OneDayPerRequest = true,
        };

    private static string ActivityList(string from, string to) =>
        $"/activitylist-service/activities/search/activities?startDate={from}&endDate={to}";

    private static DateOnly? CalendarDate(JsonElement entry) => GarminTime.Day(entry, "calendarDate");

    /// <summary>Das Datum steht nur beim Eintrag des Tages. Ohne Eintrag ergibt es sich aus Beginn und Tag des Zyklus.</summary>
    private static DateOnly? CycleDate(JsonElement entry) =>
        GarminTime.Day(entry, "dayLog.calendarDate.localDate")
        ?? (Positive(entry, "daySummary.dayInCycle") is <= 1000 and var day
            ? GarminTime.Day(entry, CycleStart)?.AddDays((int)day - 1)
            : null);

    private static double? OvulationDay(JsonElement entry) =>
        GarminTime.Day(entry, "daySummary.predictedOvulationDate.localDate") is { } ovulation
        && GarminTime.Day(entry, CycleStart) is { } start
        && ovulation >= start
            ? ovulation.DayNumber - start.DayNumber + 1
            : null;

    private static double? BabyMovements(JsonElement entry)
    {
        var counts = GarminParser.List(entry, "dayLog.babyMovements").Select(movement => Number(movement, "count")).OfType<double>().ToList();
        return counts.Count > 0 ? counts.Sum() : null;
    }

    private static GarminMetric MaxMet(string key, string label, string sport) =>
        Metric(key, label, "ml/kg/min", Aggregation.Average,
            v => Positive(v, $"{sport}.vo2MaxPreciseValue") ?? Positive(v, $"{sport}.vo2MaxValue"));

    private static GarminMetric Snapshot(string key, string label, string unit, params string[] names) =>
        Metric(key, label, unit, Aggregation.Average, v => names
            .Select(name => FromList(v, "summaryTypeDataList", "summaryType", name, "avgValue"))
            .FirstOrDefault(value => value > 0));

    /// <summary>Die Tagessumme nennt Garmin nur für Kalorien, Kohlenhydrate, Fett und Eiweiß. Der Rest steht je Portion beim Lebensmittel.</summary>
    private static GarminMetric Nutrient(string key, string label, string unit, string field) =>
        Metric(key, label, unit, Aggregation.Sum, v =>
        {
            var amounts = GarminParser.List(v, "mealDetails")
                .SelectMany(meal => GarminParser.List(meal, "loggedFoods"))
                .Select(food => Number(food, $"nutritionContent.{field}") * (Number(food, "servingQty") ?? 1))
                .OfType<double>()
                .ToList();
            return amounts.Count > 0 ? amounts.Sum() : null;
        });

    private static GarminMetric Metric(
        string key, string label, string unit, Aggregation aggregation, Func<JsonElement, double?> value) =>
        new(new Metric(key, label, unit, aggregation), value);

    /// <summary>Null und negative Werte sind bei Messungen Platzhalter.</summary>
    private static GarminMetric Avg(string key, string label, string unit, string path, double factor = 1) =>
        Metric(key, label, unit, Aggregation.Average, v => Positive(v, path) * factor);

    /// <summary>Werte, bei denen auch null und negative Zahlen vorkommen, z. B. Temperaturen.</summary>
    private static GarminMetric Any(string key, string label, string unit, string path) =>
        Metric(key, label, unit, Aggregation.Average, v => Number(v, path));

    private static GarminMetric Sum(string key, string label, string unit, string path, double factor = 1) =>
        Metric(key, label, unit, Aggregation.Sum, v => Number(v, path) is >= 0 and var value ? value * factor : null);

    private static double? Positive(JsonElement element, string path) => Number(element, path) is > 0 and var value ? value : null;

    /// <summary>Garmin nennt für den Schlafbedarf keine Einheit. Mehr als 1440 können nur Sekunden sein, denn so viele Minuten hat ein Tag.</summary>
    private static double? Minutes(double? value) => value > 1440 ? value / 60 : value;

    /// <summary>Laut Beschreibung kommen Kilogramm, in Antworten stehen Gramm.</summary>
    private static double? Kilograms(double? value) => value > 1000 ? value / 1000 : value;
}
