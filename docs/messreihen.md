# Messreihen

Google liefert 147 Messreihen, Garmin 244. Dazu kommen Messreihen aus importierten Dateien, sie stehen in der zweiten Tabelle. Die Spalten „Google“ und „Garmin“ nennen den Datentyp, aus dem eine Messreihe kommt. Was ein Konto davon hat, hängt vom Gerät ab.

| Schlüssel | Bezeichnung | Einheit | Google | Garmin |
|---|---|---|---|---|
| `resting_heart_rate` | Ruhepuls | bpm | `daily-resting-heart-rate` | `daily-vitals` |
| `hrv_daily` | HRV pro Tag | ms | `daily-heart-rate-variability` | `daily-heart-rate-variability` |
| `hrv_deep_sleep` | HRV im Tiefschlaf | ms | `daily-heart-rate-variability` |  |
| `hrv_nonrem_heart_rate` | Puls im Non-REM-Schlaf | bpm | `daily-heart-rate-variability` |  |
| `hrv_entropy` | HRV-Entropie | ohne Einheit | `daily-heart-rate-variability` |  |
| `spo2_daily` | SpO2 pro Nacht | % | `daily-oxygen-saturation` | `sleep` |
| `spo2_daily_low` | SpO2 untere Grenze | % | `daily-oxygen-saturation` | `sleep` |
| `spo2_daily_high` | SpO2 obere Grenze | % | `daily-oxygen-saturation` | `sleep` |
| `spo2_daily_deviation` | Streuung des SpO2 pro Nacht | % | `daily-oxygen-saturation` |  |
| `respiratory_rate` | Atemfrequenz | 1/min | `daily-respiratory-rate` |  |
| `skin_temperature` | Hauttemperatur im Schlaf | °C | `daily-sleep-temperature-derivations` |  |
| `skin_temperature_delta` | Abweichung der Hauttemperatur | °C | `daily-sleep-temperature-derivations` |  |
| `skin_temperature_baseline` | Übliche Hauttemperatur im Schlaf | °C | `daily-sleep-temperature-derivations` |  |
| `skin_temperature_deviation` | Streuung der Hauttemperatur | °C | `daily-sleep-temperature-derivations` |  |
| `zone_start_light` | Pulszone leicht ab | bpm | `daily-heart-rate-zones` |  |
| `zone_start_moderate` | Pulszone moderat ab | bpm | `daily-heart-rate-zones` |  |
| `zone_start_vigorous` | Pulszone intensiv ab | bpm | `daily-heart-rate-zones` |  |
| `zone_start_peak` | Pulszone Spitze ab | bpm | `daily-heart-rate-zones` |  |
| `zone_end_peak` | Pulszone Spitze bis | bpm | `daily-heart-rate-zones` |  |
| `vo2_max_daily` | VO2max pro Tag | ml/kg/min | `daily-vo2-max` | `max-metrics` |
| `calories_total` | Kalorien gesamt | kcal | `total-calories` | `daily-activity` |
| `calories_zone_light` | Kalorien Zone leicht | kcal | `calories-in-heart-rate-zone` |  |
| `calories_zone_moderate` | Kalorien Zone moderat | kcal | `calories-in-heart-rate-zone` |  |
| `calories_zone_vigorous` | Kalorien Zone intensiv | kcal | `calories-in-heart-rate-zone` |  |
| `calories_zone_peak` | Kalorien Zone Spitze | kcal | `calories-in-heart-rate-zone` |  |
| `sleep_asleep` | Schlafdauer | min | `sleep` | `sleep` |
| `sleep_awake` | Wach im Bett | min | `sleep` | `sleep` |
| `sleep_deep` | Tiefschlaf | min | `sleep` | `sleep` |
| `sleep_light` | Leichtschlaf | min | `sleep` | `sleep` |
| `sleep_rem` | REM-Schlaf | min | `sleep` | `sleep` |
| `sleep_restless` | Unruhiger Schlaf | min | `sleep` |  |
| `sleep_awakenings` | Wachphasen | Anzahl | `sleep` | `sleep` |
| `sleep_latency` | Einschlafdauer | min | `sleep` |  |
| `sleep_after_wake` | Im Bett nach dem Aufwachen | min | `sleep` |  |
| `sleep_period` | Zeit im Bett | min | `sleep` |  |
| `respiratory_rate_sleep` | Atemfrequenz im Schlaf | 1/min | `respiratory-rate-sleep-summary` | `sleep` |
| `respiratory_rate_deep` | Atemfrequenz im Tiefschlaf | 1/min | `respiratory-rate-sleep-summary` |  |
| `respiratory_rate_light` | Atemfrequenz im Leichtschlaf | 1/min | `respiratory-rate-sleep-summary` |  |
| `respiratory_rate_rem` | Atemfrequenz im REM-Schlaf | 1/min | `respiratory-rate-sleep-summary` |  |
| `respiratory_rate_sleep_deviation` | Streuung der Atemfrequenz im Schlaf | 1/min | `respiratory-rate-sleep-summary` |  |
| `exercise_minutes` | Trainingsdauer | min | `exercise` | `exercise` |
| `exercise_calories` | Kalorien im Training | kcal | `exercise` | `exercise` |
| `exercise_distance` | Trainingsdistanz | km | `exercise` | `exercise` |
| `exercise_heart_rate` | Puls im Training | bpm | `exercise` | `exercise` |
| `exercise_zone_minutes` | Aktivzonenminuten im Training | min | `exercise` |  |
| `exercise_steps` | Schritte im Training | Schritte | `exercise` | `exercise` |
| `exercise_elevation_gain` | Höhenmeter im Training | m | `exercise` | `exercise` |
| `exercise_speed` | Geschwindigkeit im Training | km/h | `exercise` | `exercise` |
| `exercise_step_cadence` | Schrittfrequenz im Training | 1/min | `exercise` | `exercise` |
| `exercise_stride_length` | Schrittlänge im Training | cm | `exercise` | `exercise` |
| `exercise_vertical_oscillation` | Vertikale Bewegung im Training | cm | `exercise` | `exercise` |
| `exercise_vertical_ratio` | Vertikales Verhältnis im Training | % | `exercise` | `exercise` |
| `exercise_ground_contact` | Bodenkontakt im Training | ms | `exercise` | `exercise` |
| `exercise_swim_lengths` | Bahnen im Training | Bahnen | `exercise` | `exercise` |
| `exercise_vo2_max_run` | VO2max im Lauftraining | ml/kg/min | `exercise` |  |
| `exercise_zone_light` | Training in Pulszone leicht | min | `exercise` |  |
| `exercise_zone_moderate` | Training in Pulszone moderat | min | `exercise` |  |
| `exercise_zone_vigorous` | Training in Pulszone intensiv | min | `exercise` |  |
| `exercise_zone_peak` | Training in Pulszone Spitze | min | `exercise` |  |
| `vo2_max` | VO2max | ml/kg/min | `vo2-max` | `exercise` |
| `vo2_max_run` | VO2max beim Laufen | ml/kg/min | `run-vo2-max` |  |
| `swim_strokes` | Schwimmzüge | Züge | `swim-lengths-data` |  |
| `weight` | Gewicht | kg | `weight` | `weight` |
| `body_fat` | Körperfett | % | `body-fat` | `weight` |
| `height` | Größe | cm | `height` |  |
| `body_temperature` | Körpertemperatur | °C | `core-body-temperature` |  |
| `blood_glucose` | Blutzucker | mg/dl | `blood-glucose` |  |
| `nutrition_calories` | Aufgenommene Kalorien | kcal | `nutrition-log` | `daily-nutrition` |
| `nutrition_carbs` | Kohlenhydrate | g | `nutrition-log` | `nutrition-log` |
| `nutrition_fat` | Fett | g | `nutrition-log` | `nutrition-log` |
| `nutrition_protein` | Eiweiß | g | `nutrition-log` | `nutrition-log` |
| `nutrition_fiber` | Ballaststoffe | g | `nutrition-log` | `nutrition-log` |
| `nutrition_sugar` | Zucker | g | `nutrition-log` | `nutrition-log` |
| `nutrition_saturated_fat` | Gesättigte Fettsäuren | g | `nutrition-log` | `nutrition-log` |
| `nutrition_unsaturated_fat` | Ungesättigte Fettsäuren | g | `nutrition-log` |  |
| `nutrition_monounsaturated_fat` | Einfach ungesättigte Fettsäuren | g | `nutrition-log` | `nutrition-log` |
| `nutrition_polyunsaturated_fat` | Mehrfach ungesättigte Fettsäuren | g | `nutrition-log` | `nutrition-log` |
| `nutrition_trans_fat` | Transfette | g | `nutrition-log` | `nutrition-log` |
| `nutrition_cholesterol` | Cholesterin | mg | `nutrition-log` | `nutrition-log` |
| `nutrition_caffeine` | Koffein | mg | `nutrition-log` |  |
| `nutrition_sodium` | Natrium | mg | `nutrition-log` | `nutrition-log` |
| `nutrition_potassium` | Kalium | mg | `nutrition-log` | `nutrition-log` |
| `nutrition_chloride` | Chlorid | mg | `nutrition-log` |  |
| `nutrition_calcium` | Calcium | mg | `nutrition-log` | `nutrition-log` |
| `nutrition_magnesium` | Magnesium | mg | `nutrition-log` |  |
| `nutrition_phosphorus` | Phosphor | mg | `nutrition-log` |  |
| `nutrition_iron` | Eisen | mg | `nutrition-log` | `nutrition-log` |
| `nutrition_zinc` | Zink | mg | `nutrition-log` |  |
| `nutrition_copper` | Kupfer | mg | `nutrition-log` |  |
| `nutrition_manganese` | Mangan | mg | `nutrition-log` |  |
| `nutrition_chromium` | Chrom | µg | `nutrition-log` |  |
| `nutrition_iodine` | Jod | µg | `nutrition-log` |  |
| `nutrition_molybdenum` | Molybdän | µg | `nutrition-log` |  |
| `nutrition_selenium` | Selen | µg | `nutrition-log` |  |
| `nutrition_vitamin_a` | Vitamin A | µg | `nutrition-log` | `nutrition-log` |
| `nutrition_thiamin` | Thiamin (B1) | mg | `nutrition-log` |  |
| `nutrition_riboflavin` | Riboflavin (B2) | mg | `nutrition-log` |  |
| `nutrition_niacin` | Niacin (B3) | mg | `nutrition-log` |  |
| `nutrition_pantothenic_acid` | Pantothensäure (B5) | mg | `nutrition-log` |  |
| `nutrition_vitamin_b6` | Vitamin B6 | mg | `nutrition-log` |  |
| `nutrition_biotin` | Biotin (B7) | µg | `nutrition-log` |  |
| `nutrition_folate` | Folat (B9) | µg | `nutrition-log` |  |
| `nutrition_folic_acid` | Folsäure | µg | `nutrition-log` |  |
| `nutrition_vitamin_b12` | Vitamin B12 | µg | `nutrition-log` |  |
| `nutrition_vitamin_c` | Vitamin C | mg | `nutrition-log` | `nutrition-log` |
| `nutrition_vitamin_d` | Vitamin D | µg | `nutrition-log` | `nutrition-log` |
| `nutrition_vitamin_e` | Vitamin E | mg | `nutrition-log` |  |
| `nutrition_vitamin_k` | Vitamin K | µg | `nutrition-log` |  |
| `hydration` | Trinkmenge | ml | `hydration-log` | `daily-nutrition` |
| `ecg_heart_rate` | Puls im EKG | bpm | `electrocardiogram` |  |
| `irregular_rhythm_alerts` | Hinweise auf unregelmäßigen Herzrhythmus | Anzahl | `irregular-rhythm-notification` |  |
| `heart_rate_alert` | Pulswarnung | bpm | `heart-rate-notification` |  |
| `heart_rate_alert_threshold` | Schwelle der Pulswarnung | bpm | `heart-rate-notification` |  |
| `mindfulness_minutes` | Achtsamkeit | min | `mindfulness-session` |  |
| `mindfulness_heart_rate` | Puls bei Achtsamkeit | bpm | `mindfulness-session` |  |
| `mindfulness_heart_rate_start` | Puls zu Beginn der Achtsamkeit | bpm | `mindfulness-session` |  |
| `mindfulness_heart_rate_end` | Puls am Ende der Achtsamkeit | bpm | `mindfulness-session` |  |
| `steps` | Schritte | Schritte | `steps` | `daily-activity` |
| `distance` | Distanz | km | `distance` | `daily-activity` |
| `floors` | Etagen | Etagen | `floors` | `daily-activity` |
| `elevation_gain` | Höhenmeter | m | `altitude` | `daily-activity` |
| `calories_active` | Aktive Kalorien | kcal | `active-energy-burned` | `daily-activity` |
| `active_zone_minutes` | Aktivzonenminuten | min | `active-zone-minutes` |  |
| `active_zone_minutes_fat_burn` | Aktivzonenminuten Fettverbrennung | min | `active-zone-minutes` |  |
| `active_zone_minutes_cardio` | Aktivzonenminuten Cardio | min | `active-zone-minutes` |  |
| `active_zone_minutes_peak` | Aktivzonenminuten Spitze | min | `active-zone-minutes` |  |
| `active_minutes_light` | Aktive Minuten leicht | min | `active-minutes` |  |
| `active_minutes_moderate` | Aktive Minuten moderat | min | `active-minutes` | `daily-activity` |
| `active_minutes_vigorous` | Aktive Minuten intensiv | min | `active-minutes` | `daily-activity` |
| `sedentary_minutes` | Sitzzeit | min | `sedentary-period` | `daily-movement` |
| `level_sedentary` | Minuten ohne Bewegung | min | `activity-level` |  |
| `level_light` | Minuten leicht aktiv | min | `activity-level` |  |
| `level_moderate` | Minuten mäßig aktiv | min | `activity-level` |  |
| `level_very_active` | Minuten sehr aktiv | min | `activity-level` |  |
| `zone_light` | Pulszone leicht | min | `time-in-heart-rate-zone` |  |
| `zone_moderate` | Pulszone moderat | min | `time-in-heart-rate-zone` |  |
| `zone_vigorous` | Pulszone intensiv | min | `time-in-heart-rate-zone` |  |
| `zone_peak` | Pulszone Spitze | min | `time-in-heart-rate-zone` |  |
| `speed` | Geschwindigkeit | km/h | `speed` |  |
| `step_cadence` | Schrittfrequenz | 1/min | `step-cadence` |  |
| `stride_length` | Schrittlänge | cm | `stride-length` |  |
| `vertical_oscillation` | Vertikale Bewegung beim Laufen | cm | `running-vertical-oscillation` |  |
| `hrv` | HRV im Verlauf | ms | `heart-rate-variability` | `heart-rate-variability` |
| `hrv_sdnn` | HRV im Verlauf (SDNN) | ms | `heart-rate-variability` |  |
| `spo2` | SpO2 im Verlauf | % | `oxygen-saturation` | `oxygen-saturation` |
| `skin_temperature_sensor` | Hauttemperatur im Verlauf | °C | `skin-temperature-sensors` |  |
| `device_temperature` | Gerätetemperatur im Verlauf | °C | `skin-temperature-sensors` |  |
| `heart_rate` | Puls | bpm | `heart-rate` | `heart-rate` |
| `floors_descended` | Etagen abwärts | Etagen |  | `daily-activity` |
| `wheelchair_pushes` | Schübe im Rollstuhl | Schübe |  | `daily-activity` |
| `calories_resting` | Kalorien in Ruhe | kcal |  | `daily-activity` |
| `heart_rate_min` | Niedrigstes Pulsmittel des Tages | bpm |  | `daily-vitals` |
| `heart_rate_max` | Höchstes Pulsmittel des Tages | bpm |  | `daily-vitals` |
| `heart_rate_alerts` | Pulswarnungen | Anzahl |  | `daily-vitals` |
| `respiratory_rate_day` | Atemfrequenz über den Tag | 1/min |  | `daily-vitals` |
| `respiratory_rate_min` | Niedrigste Atemfrequenz des Tages | 1/min |  | `daily-vitals` |
| `respiratory_rate_max` | Höchste Atemfrequenz des Tages | 1/min |  | `daily-vitals` |
| `spo2_day` | SpO2 über den Tag | % |  | `daily-vitals` |
| `spo2_day_low` | Niedrigstes SpO2 des Tages | % |  | `daily-vitals` |
| `stress` | Stress | von 100 |  | `daily-vitals` |
| `stress_max` | Höchster Stress des Tages | von 100 |  | `daily-vitals` |
| `stress_rest_minutes` | Ruhe ohne Stress | min |  | `daily-vitals` |
| `stress_activity_minutes` | Stress durch Aktivität | min |  | `daily-vitals` |
| `stress_low_minutes` | Wenig Stress | min |  | `daily-vitals` |
| `stress_medium_minutes` | Mittlerer Stress | min |  | `daily-vitals` |
| `stress_high_minutes` | Hoher Stress | min |  | `daily-vitals` |
| `body_battery_high` | Body Battery Höchstwert | von 100 |  | `daily-vitals` |
| `body_battery_low` | Body Battery Tiefstwert | von 100 |  | `daily-vitals` |
| `body_battery_charged` | Body Battery geladen | Punkte |  | `daily-vitals` |
| `body_battery_drained` | Body Battery verbraucht | Punkte |  | `daily-vitals` |
| `body_battery_end_of_day` | Body Battery am Ende des Tages | von 100 |  | `daily-vitals` |
| `stress_uncategorized_minutes` | Stress ohne Zuordnung | min |  | `daily-vitals` |
| `altitude_average` | Mittlere Höhe über dem Meer | m |  | `daily-vitals` |
| `hydration_sweat_loss` | Wasserverlust durch Schwitzen | ml |  | `daily-hydration` |
| `hydration_activity` | Trinkmenge im Training | ml |  | `daily-hydration` |
| `hrv_week` | HRV im Wochenmittel | ms |  | `daily-heart-rate-variability` |
| `hrv_daily_high` | HRV, höchste fünf Minuten der Nacht | ms |  | `daily-heart-rate-variability` |
| `hrv_low_limit` | HRV niedrig bis | ms |  | `daily-heart-rate-variability` |
| `hrv_balanced_from` | HRV ausgeglichen ab | ms |  | `daily-heart-rate-variability` |
| `hrv_balanced_to` | HRV ausgeglichen bis | ms |  | `daily-heart-rate-variability` |
| `sleep_unmeasurable` | Schlaf ohne Messung | min |  | `sleep` |
| `sleep_score` | Schlafwert | von 100 |  | `sleep` |
| `sleep_deep_share` | Anteil Tiefschlaf | % |  | `sleep` |
| `sleep_light_share` | Anteil Leichtschlaf | % |  | `sleep` |
| `sleep_rem_share` | Anteil REM-Schlaf | % |  | `sleep` |
| `respiratory_rate_sleep_min` | Niedrigste Atemfrequenz im Schlaf | 1/min |  | `sleep` |
| `respiratory_rate_sleep_max` | Höchste Atemfrequenz im Schlaf | 1/min |  | `sleep` |
| `heart_rate_sleep` | Puls im Schlaf | bpm |  | `sleep` |
| `stress_sleep` | Stress im Schlaf | von 100 |  | `sleep` |
| `spo2_sleep_alerts` | SpO2-Werte unter der Warnschwelle im Schlaf | Anzahl |  | `sleep` |
| `sleep_need` | Schlafbedarf | min |  | `sleep` |
| `exercise_heart_rate_max` | Höchster Puls im Training | bpm |  | `exercise` |
| `exercise_elevation_loss` | Höhenmeter abwärts im Training | m |  | `exercise` |
| `exercise_speed_max` | Höchste Geschwindigkeit im Training | km/h |  | `exercise` |
| `exercise_bike_cadence` | Trittfrequenz im Training | 1/min |  | `exercise` |
| `exercise_power` | Leistung im Training | W |  | `exercise` |
| `exercise_power_normalized` | Normalisierte Leistung im Training | W |  | `exercise` |
| `training_effect_aerobic` | Trainingseffekt aerob | von 5 |  | `exercise` |
| `training_effect_anaerobic` | Trainingseffekt anaerob | von 5 |  | `exercise` |
| `training_load` | Trainingsbelastung | Punkte |  | `exercise` |
| `exercise_stress` | Stress im Training | von 100 |  | `exercise` |
| `exercise_respiratory_rate` | Atemfrequenz im Training | 1/min |  | `exercise` |
| `exercise_body_battery` | Body Battery durch Training | Punkte |  | `exercise` |
| `exercise_moving_minutes` | Zeit in Bewegung im Training | min |  | `exercise` |
| `exercise_calories_resting` | Kalorien in Ruhe während des Trainings | kcal |  | `exercise` |
| `exercise_minutes_moderate` | Moderate Minuten im Training | min |  | `exercise` |
| `exercise_minutes_vigorous` | Intensive Minuten im Training | min |  | `exercise` |
| `exercise_zone_1` | Training in Pulszone 1 | min |  | `exercise` |
| `exercise_zone_2` | Training in Pulszone 2 | min |  | `exercise` |
| `exercise_zone_3` | Training in Pulszone 3 | min |  | `exercise` |
| `exercise_zone_4` | Training in Pulszone 4 | min |  | `exercise` |
| `exercise_zone_5` | Training in Pulszone 5 | min |  | `exercise` |
| `exercise_power_zone_1` | Training in Leistungszone 1 | min |  | `exercise` |
| `exercise_power_zone_2` | Training in Leistungszone 2 | min |  | `exercise` |
| `exercise_power_zone_3` | Training in Leistungszone 3 | min |  | `exercise` |
| `exercise_power_zone_4` | Training in Leistungszone 4 | min |  | `exercise` |
| `exercise_power_zone_5` | Training in Leistungszone 5 | min |  | `exercise` |
| `exercise_power_zone_6` | Training in Leistungszone 6 | min |  | `exercise` |
| `exercise_power_zone_7` | Training in Leistungszone 7 | min |  | `exercise` |
| `exercise_power_max` | Höchste Leistung im Training | W |  | `exercise` |
| `exercise_power_5s` | Beste Leistung über 5 Sekunden | W |  | `exercise` |
| `exercise_power_1min` | Beste Leistung über 1 Minute | W |  | `exercise` |
| `exercise_power_5min` | Beste Leistung über 5 Minuten | W |  | `exercise` |
| `exercise_power_20min` | Beste Leistung über 20 Minuten | W |  | `exercise` |
| `exercise_power_60min` | Beste Leistung über 60 Minuten | W |  | `exercise` |
| `exercise_stress_score` | Training Stress Score | Punkte |  | `exercise` |
| `exercise_intensity_factor` | Intensitätsfaktor im Training | % |  | `exercise` |
| `exercise_power_balance_left` | Anteil des linken Beins an der Leistung | % |  | `exercise` |
| `exercise_power_standing` | Leistung im Stehen | W |  | `exercise` |
| `exercise_power_seated` | Leistung im Sitzen | W |  | `exercise` |
| `exercise_standing_minutes` | Zeit im Stehen auf dem Rad | min |  | `exercise` |
| `exercise_seated_minutes` | Zeit im Sitzen auf dem Rad | min |  | `exercise` |
| `exercise_force` | Kraft im Training | N |  | `exercise` |
| `exercise_force_max` | Höchste Kraft im Training | N |  | `exercise` |
| `lactate_threshold_heart_rate` | Puls an der Laktatschwelle | bpm |  | `exercise` |
| `lactate_threshold_speed` | Geschwindigkeit an der Laktatschwelle | km/h |  | `exercise` |
| `exercise_step_cadence_max` | Höchste Schrittfrequenz im Training | 1/min |  | `exercise` |
| `exercise_bike_cadence_max` | Höchste Trittfrequenz im Training | 1/min |  | `exercise` |
| `exercise_speed_grade_adjusted` | Geschwindigkeit ohne Steigung gerechnet | km/h |  | `exercise` |
| `exercise_ground_contact_balance` | Anteil des linken Fußes am Bodenkontakt | % |  | `exercise` |
| `exercise_step_speed_loss` | Tempoverlust je Schritt | % |  | `exercise` |
| `exercise_impact_load` | Laufbelastung als Strecke | km |  | `exercise` |
| `exercise_fastest_1k` | Schnellster Kilometer | min |  | `exercise` |
| `exercise_fastest_5k` | Schnellste 5 km | min |  | `exercise` |
| `exercise_fastest_10k` | Schnellste 10 km | min |  | `exercise` |
| `exercise_fastest_half_marathon` | Schnellster Halbmarathon | min |  | `exercise` |
| `exercise_fastest_marathon` | Schnellster Marathon | min |  | `exercise` |
| `exercise_swim_cadence` | Zugfrequenz im Training | 1/min |  | `exercise` |
| `exercise_stroke_cadence` | Schlagfrequenz im Training | 1/min |  | `exercise` |
| `exercise_swolf` | SWOLF | Punkte |  | `exercise` |
| `exercise_strokes` | Züge im Training | Züge |  | `exercise` |
| `exercise_stroke_distance` | Strecke je Zug | cm |  | `exercise` |
| `exercise_temperature_min` | Niedrigste Temperatur im Training | °C |  | `exercise` |
| `exercise_temperature_max` | Höchste Temperatur im Training | °C |  | `exercise` |
| `exercise_altitude` | Mittlere Höhe im Training | m |  | `exercise` |
| `exercise_altitude_min` | Tiefster Punkt im Training | m |  | `exercise` |
| `exercise_altitude_max` | Höchster Punkt im Training | m |  | `exercise` |
| `exercise_respiratory_rate_min` | Niedrigste Atemfrequenz im Training | 1/min |  | `exercise` |
| `exercise_respiratory_rate_max` | Höchste Atemfrequenz im Training | 1/min |  | `exercise` |
| `exercise_stress_start` | Stress vor dem Training | von 100 |  | `exercise` |
| `exercise_stress_end` | Stress nach dem Training | von 100 |  | `exercise` |
| `exercise_stress_max` | Höchster Stress im Training | von 100 |  | `exercise` |
| `exercise_sweat_loss` | Geschätzter Schweißverlust im Training | ml |  | `exercise` |
| `exercise_hydration` | Im Training getrunken | ml |  | `exercise` |
| `exercise_sets` | Sätze im Krafttraining | Sätze |  | `exercise` |
| `exercise_repetitions` | Wiederholungen im Krafttraining | Anzahl |  | `exercise` |
| `exercise_floors` | Etagen im Training | Etagen |  | `exercise` |
| `exercise_jumps` | Sprünge im Training | Anzahl |  | `exercise` |
| `exercise_pack_weight` | Gewicht des Rucksacks | kg |  | `exercise` |
| `exercise_grit` | Schwierigkeit der Strecke (Grit) | Punkte |  | `exercise` |
| `exercise_flow` | Fahrfluss (Flow) | Punkte |  | `exercise` |
| `dive_depth` | Mittlere Tauchtiefe | m |  | `exercise` |
| `dive_depth_max` | Größte Tauchtiefe | m |  | `exercise` |
| `dive_minutes` | Tauchzeit am Grund | min |  | `exercise` |
| `body_water` | Körperwasser | % |  | `weight` |
| `muscle_mass` | Muskelmasse | kg |  | `weight` |
| `bone_mass` | Knochenmasse | kg |  | `weight` |
| `bmi` | BMI | kg/m² |  | `weight` |
| `visceral_fat` | Viszeralfett | Stufe |  | `weight` |
| `metabolic_age` | Stoffwechselalter | Jahre |  | `weight` |
| `physique_rating` | Körperbau | Stufe |  | `weight` |
| `vo2_max_cycling` | VO2max beim Radfahren | ml/kg/min |  | `max-metrics` |
| `vo2_max_rowing` | VO2max beim Rudern | ml/kg/min |  | `max-metrics` |
| `fitness_age` | Fitnessalter | Jahre |  | `fitness-age` |
| `fitness_age_achievable` | Erreichbares Fitnessalter | Jahre |  | `fitness-age` |
| `vigorous_days_average` | Tage mit intensiver Aktivität je Woche | Tage |  | `fitness-age` |
| `vigorous_minutes_average` | Intensive Minuten je Woche | min |  | `fitness-age` |
| `snapshot_heart_rate` | Puls im Health Snapshot | bpm |  | `wellness-activity` |
| `snapshot_hrv` | HRV im Health Snapshot | ms |  | `wellness-activity` |
| `snapshot_hrv_sdrr` | HRV im Health Snapshot (SDRR) | ms |  | `wellness-activity` |
| `snapshot_spo2` | SpO2 im Health Snapshot | % |  | `wellness-activity` |
| `snapshot_respiratory_rate` | Atemfrequenz im Health Snapshot | 1/min |  | `wellness-activity` |
| `snapshot_stress` | Stress im Health Snapshot | von 100 |  | `wellness-activity` |
| `body_battery` | Body Battery | von 100 |  | `body-battery` |
| `exercise_heart_rate_min` | Niedrigster Puls im Training | bpm |  | `exercise-details` |
| `exercise_heart_rate_recovery` | Pulserholung nach dem Training | bpm |  | `exercise-details` |
| `exercise_speed_moving` | Geschwindigkeit in Bewegung | km/h |  | `exercise-details` |
| `exercise_temperature` | Temperatur im Training | °C |  | `exercise-details` |
| `stamina_start` | Ausdauerreserve zu Beginn des Trainings | % |  | `exercise-details` |
| `stamina_end` | Ausdauerreserve am Ende des Trainings | % |  | `exercise-details` |
| `stamina_min` | Niedrigste Ausdauerreserve im Training | % |  | `exercise-details` |
| `exercise_perceived_effort` | Empfundene Anstrengung | von 100 |  | `exercise-details` |
| `exercise_feeling` | Befinden im Training | von 100 |  | `exercise-details` |
| `exercise_spo2` | SpO2 im Training | % |  | `exercise-details` |
| `exercise_spo2_min` | Niedrigstes SpO2 im Training | % |  | `exercise-details` |
| `exercise_spo2_max` | Höchstes SpO2 im Training | % |  | `exercise-details` |
| `exercise_work` | Geleistete Arbeit im Training | kcal |  | `exercise-details` |
| `functional_threshold_power` | Schwellenleistung (FTP) | W |  | `exercise-details` |
| `pedal_smoothness_left` | Gleichmäßigkeit des Tritts links | % |  | `exercise-details` |
| `pedal_smoothness_right` | Gleichmäßigkeit des Tritts rechts | % |  | `exercise-details` |
| `torque_effectiveness_left` | Wirksamkeit des Drehmoments links | % |  | `exercise-details` |
| `torque_effectiveness_right` | Wirksamkeit des Drehmoments rechts | % |  | `exercise-details` |
| `active_time` | Zeit in Bewegung | min |  | `daily-movement` |
| `highly_active_time` | Zeit in starker Bewegung | min |  | `daily-movement` |
| `resting_heart_rate_week` | Ruhepuls im Wochenmittel | bpm |  | `daily-recovery` |
| `heart_rate_min_average` | Niedrigster Puls über zwei Minuten | bpm |  | `daily-recovery` |
| `heart_rate_max_average` | Höchster Puls über zwei Minuten | bpm |  | `daily-recovery` |
| `heart_rate_low` | Niedrigster Puls des Tages | bpm |  | `daily-recovery` |
| `heart_rate_peak` | Höchster Puls des Tages | bpm |  | `daily-recovery` |
| `body_battery_wake` | Body Battery beim Aufwachen | von 100 |  | `daily-recovery` |
| `body_battery_sleep` | Body Battery im Schlaf geladen | Punkte |  | `daily-recovery` |
| `nutrition_added_sugar` | Zugesetzter Zucker | g |  | `nutrition-log` |
| `cycle_day` | Zyklustag | Tag |  | `menstrual-cycle` |
| `period_length` | Dauer der Periode | Tage |  | `menstrual-cycle` |
| `cycle_length` | Vorhergesagte Zykluslänge | Tage |  | `menstrual-cycle` |
| `cycle_length_usual` | Übliche Zykluslänge | Tage |  | `menstrual-cycle` |
| `ovulation_day` | Vorhergesagter Eisprung am Zyklustag | Tag |  | `menstrual-cycle` |
| `fertile_window_start` | Fruchtbares Fenster ab Zyklustag | Tag |  | `menstrual-cycle` |
| `fertile_window_length` | Dauer des fruchtbaren Fensters | Tage |  | `menstrual-cycle` |
| `luteal_phase_start` | Lutealphase ab Zyklustag | Tag |  | `menstrual-cycle` |
| `pregnancy_week` | Schwangerschaftswoche | Woche |  | `menstrual-cycle` |
| `baby_movements` | Kindsbewegungen | Anzahl |  | `menstrual-cycle` |

Ohne eigene Messreihe, aber im Original-JSON in `record`: Kurve, Einordnung und Gerät der EKGs (`electrocardiogram`, die Oberfläche zeigt sie als Bericht), Abschnitte und Herzschläge zu `irregular-rhythm-notification`, die Schlafphasen mit Uhrzeit von Google, selten genutzte Felder der Trainings und die Einträge zum Zyklus von Garmin (Phase, Blutung, Symptome, Stimmung, Sexualität, Notizen).

Zyklusdaten brauchen eine Anfrage je Tag. Sind der erste und der letzte Tag eines Abschnitts von 30 Tagen leer, lässt der Collector die Tage dazwischen aus. Beginnt und endet die Aufzeichnung innerhalb eines solchen Abschnitts, fehlt sie.

Kommt zu einem Datentyp eine Messreihe dazu, lädt der nächste Abruf die Historie dieses Datentyps einmal neu.

## Nicht abgerufen

Geprüft gegen die maschinenlesbaren Beschreibungen beider Schnittstellen (Google v4 und v4beta, Garmin Personal API, Stand Ende 2026).

### Google

- Stimmung, Symptome, Zyklus und Ovulationstests. Die Dokumentation nennt dafür nur Schreibzugriff.
- Grundumsatz (`basal-energy-burned`). Er steht nur in der maschinenlesbaren Beschreibung und ergibt sich aus gesamten minus aktiven Kalorien.
- Stammdaten von Lebensmitteln. Das sind keine Messwerte.
- LF- und HF-Anteil der HRV. Google nennt die Einheit nicht.
- Persönliche Normalbereiche. Sie sind nicht als Abfrage freigegeben.

### Garmin

- EKG und Hinweise auf unregelmäßigen Herzrhythmus. Die Personal API bietet sie nicht an.
- Trainingsbereitschaft, Trainingsstatus, Endurance Score und Hill Score. Die Personal API bietet sie nicht an.
- Uhrzeiten der Schlafphasen. Garmin nennt nur die Summe je Phase.
- Ziele und eingestellte Pulszonen. Das sind Einstellungen, keine Messwerte.
- Aufgenommene und geschätzte Kalorien eines Trainings. Garmin nennt an zwei Stellen verschiedene Einheiten, die Werte stehen im Original-JSON.
- Einzelmessungen von SpO2. Abgerufen werden die Stundenmittel.
- Verläufe innerhalb eines Tages vor dem 1. Juli 2026. Die gibt Garmin nicht heraus.

## Ohne Einheit in der Beschreibung

- Schlafbedarf (`sleep_need`): Der Collector liest Minuten, Werte über 1440 als Sekunden.
- Ausdauerreserve, Anstrengung, Befinden und die Anteile von links und rechts: Der Collector nimmt Prozent oder Punkte von 100 an.

## Aus importierten Dateien

Gleiche Schlüssel wie oben bedeuten dieselbe Messgröße aus einer weiteren Quelle. Welche im Diagramm Vorrang hat, wählst du dort.

| Schlüssel | Bezeichnung | Einheit | App |
|---|---|---|---|
| `weight` | Gewicht | kg | openScale, MediLog |
| `bmi` | BMI | kg/m² | openScale, sonst berechnet aus Gewicht und Größe |
| `body_fat` | Körperfett | % | openScale, MediLog |
| `body_water` | Körperwasser | % | openScale |
| `muscle_mass` | Muskelmasse | kg | openScale |
| `bone_mass` | Knochenmasse | kg | openScale |
| `visceral_fat` | Viszeralfett | Stufe | openScale |
| `lean_mass` | Fettfreie Masse | kg | openScale |
| `body_protein` | Körpereiweiß | % | openScale |
| `basal_metabolic_rate` | Grundumsatz | kcal | openScale |
| `waist_circumference` | Taillenumfang | cm | openScale |
| `hip_circumference` | Hüftumfang | cm | openScale |
| `chest_circumference` | Brustumfang | cm | openScale |
| `thigh_circumference` | Oberschenkelumfang | cm | openScale |
| `biceps_circumference` | Bizepsumfang | cm | openScale |
| `neck_circumference` | Halsumfang | cm | openScale |
| `heart_rate` | Puls | bpm | openScale, MediLog |
| `blood_pressure_systolic` | Blutdruck systolisch | mmHg | MediLog |
| `blood_pressure_diastolic` | Blutdruck diastolisch | mmHg | MediLog |
| `blood_pressure_pulse` | Puls beim Blutdruckmessen | bpm | MediLog |
| `blood_pressure_arrhythmia` | Blutdruckmessungen mit unregelmäßigem Herzschlag | Anzahl | MediLog |
| `blood_glucose` | Blutzucker | mg/dl | MediLog |
| `blood_ketones` | Ketone im Blut | mmol/l | MediLog |
| `body_temperature` | Körpertemperatur | °C | MediLog |
| `spo2` | SpO2 im Verlauf | % | MediLog |
| `hydration` | Trinkmenge | ml | MediLog |
| `cycle_length_actual` | Zykluslänge | Tage | alle Zyklus-Apps |
| `bleeding_day` | Tage mit Blutung | Anzahl | alle Zyklus-Apps |
| `bleeding_length` | Dauer der Blutung | Tage | berechnet aus den Tagen mit Blutung |
| `period_intensity` | Stärke der Blutung | von 4 | Zyklus-Apps, die eine Stärke angeben |
| `ovulation_calculated` | Eisprung, berechnet für Zyklustag | Tag | Periodical, Drip, Mensinator, sonst berechnet |
| `ovulation_confirmed` | Eisprung, eingetragen für Zyklustag | Tag | Mensinator, Clue, Flo |
| `basal_body_temperature` | Temperatur nach dem Aufwachen | °C | Drip |
| `cervical_mucus` | Zervixschleim | von 4 | Drip |
| `cervix_opening` | Muttermund, geschlossen bis offen | von 2 | Drip |
| `cervix_firmness` | Muttermund, hart bis weich | von 1 | Drip |
| `cervix_position` | Muttermund, tief bis hoch | von 2 | Drip |

Zyklus-Apps sind Periodical, Drip, Mensinator, Blue Moon, Clue und Flo. Zykluslänge und Dauer der Blutung stehen am ersten Tag des Zyklus. Notizen, Symptome, Stimmung und Ereignisse sind Text und keine Messreihen, sie liegen in der Tabelle `note`.
