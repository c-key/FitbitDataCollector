# Messreihen

Google liefert 127 Messreihen, Garmin 97. Die Spalten „Google“ und „Garmin“ nennen den Datentyp, aus dem eine Messreihe kommt. Was ein Konto davon hat, hängt vom Gerät ab.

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
| `respiratory_rate` | Atemfrequenz | 1/min | `daily-respiratory-rate` |  |
| `skin_temperature` | Hauttemperatur im Schlaf | °C | `daily-sleep-temperature-derivations` |  |
| `skin_temperature_delta` | Abweichung der Hauttemperatur | °C | `daily-sleep-temperature-derivations` |  |
| `zone_start_light` | Pulszone leicht ab | bpm | `daily-heart-rate-zones` |  |
| `zone_start_moderate` | Pulszone moderat ab | bpm | `daily-heart-rate-zones` |  |
| `zone_start_vigorous` | Pulszone intensiv ab | bpm | `daily-heart-rate-zones` |  |
| `zone_start_peak` | Pulszone Spitze ab | bpm | `daily-heart-rate-zones` |  |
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
| `respiratory_rate_sleep` | Atemfrequenz im Schlaf | 1/min | `respiratory-rate-sleep-summary` | `sleep` |
| `respiratory_rate_deep` | Atemfrequenz im Tiefschlaf | 1/min | `respiratory-rate-sleep-summary` |  |
| `respiratory_rate_light` | Atemfrequenz im Leichtschlaf | 1/min | `respiratory-rate-sleep-summary` |  |
| `respiratory_rate_rem` | Atemfrequenz im REM-Schlaf | 1/min | `respiratory-rate-sleep-summary` |  |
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
| `nutrition_fiber` | Ballaststoffe | g | `nutrition-log` |  |
| `nutrition_sugar` | Zucker | g | `nutrition-log` |  |
| `nutrition_saturated_fat` | Gesättigte Fettsäuren | g | `nutrition-log` |  |
| `nutrition_unsaturated_fat` | Ungesättigte Fettsäuren | g | `nutrition-log` |  |
| `nutrition_monounsaturated_fat` | Einfach ungesättigte Fettsäuren | g | `nutrition-log` |  |
| `nutrition_polyunsaturated_fat` | Mehrfach ungesättigte Fettsäuren | g | `nutrition-log` |  |
| `nutrition_trans_fat` | Transfette | g | `nutrition-log` |  |
| `nutrition_cholesterol` | Cholesterin | mg | `nutrition-log` |  |
| `nutrition_caffeine` | Koffein | mg | `nutrition-log` |  |
| `nutrition_sodium` | Natrium | mg | `nutrition-log` |  |
| `nutrition_potassium` | Kalium | mg | `nutrition-log` |  |
| `nutrition_chloride` | Chlorid | mg | `nutrition-log` |  |
| `nutrition_calcium` | Calcium | mg | `nutrition-log` |  |
| `nutrition_magnesium` | Magnesium | mg | `nutrition-log` |  |
| `nutrition_phosphorus` | Phosphor | mg | `nutrition-log` |  |
| `nutrition_iron` | Eisen | mg | `nutrition-log` |  |
| `nutrition_zinc` | Zink | mg | `nutrition-log` |  |
| `nutrition_copper` | Kupfer | mg | `nutrition-log` |  |
| `nutrition_manganese` | Mangan | mg | `nutrition-log` |  |
| `nutrition_chromium` | Chrom | µg | `nutrition-log` |  |
| `nutrition_iodine` | Jod | µg | `nutrition-log` |  |
| `nutrition_molybdenum` | Molybdän | µg | `nutrition-log` |  |
| `nutrition_selenium` | Selen | µg | `nutrition-log` |  |
| `nutrition_vitamin_a` | Vitamin A | µg | `nutrition-log` |  |
| `nutrition_thiamin` | Thiamin (B1) | mg | `nutrition-log` |  |
| `nutrition_riboflavin` | Riboflavin (B2) | mg | `nutrition-log` |  |
| `nutrition_niacin` | Niacin (B3) | mg | `nutrition-log` |  |
| `nutrition_pantothenic_acid` | Pantothensäure (B5) | mg | `nutrition-log` |  |
| `nutrition_vitamin_b6` | Vitamin B6 | mg | `nutrition-log` |  |
| `nutrition_biotin` | Biotin (B7) | µg | `nutrition-log` |  |
| `nutrition_folate` | Folat (B9) | µg | `nutrition-log` |  |
| `nutrition_folic_acid` | Folsäure | µg | `nutrition-log` |  |
| `nutrition_vitamin_b12` | Vitamin B12 | µg | `nutrition-log` |  |
| `nutrition_vitamin_c` | Vitamin C | mg | `nutrition-log` |  |
| `nutrition_vitamin_d` | Vitamin D | µg | `nutrition-log` |  |
| `nutrition_vitamin_e` | Vitamin E | mg | `nutrition-log` |  |
| `nutrition_vitamin_k` | Vitamin K | µg | `nutrition-log` |  |
| `hydration` | Trinkmenge | ml | `hydration-log` | `daily-nutrition` |
| `ecg_heart_rate` | Puls im EKG | bpm | `electrocardiogram` |  |
| `heart_rate_alert` | Pulswarnung | bpm | `heart-rate-notification` |  |
| `mindfulness_minutes` | Achtsamkeit | min | `mindfulness-session` |  |
| `steps` | Schritte | Schritte | `steps` | `daily-activity` |
| `distance` | Distanz | km | `distance` | `daily-activity` |
| `floors` | Etagen | Etagen | `floors` | `daily-activity` |
| `elevation_gain` | Höhenmeter | m | `altitude` | `daily-activity` |
| `calories_active` | Aktive Kalorien | kcal | `active-energy-burned` | `daily-activity` |
| `active_zone_minutes` | Aktivzonenminuten | min | `active-zone-minutes` |  |
| `active_minutes_light` | Aktive Minuten leicht | min | `active-minutes` |  |
| `active_minutes_moderate` | Aktive Minuten moderat | min | `active-minutes` | `daily-activity` |
| `active_minutes_vigorous` | Aktive Minuten intensiv | min | `active-minutes` | `daily-activity` |
| `sedentary_minutes` | Sitzzeit | min | `sedentary-period` |  |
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
| `heart_rate` | Puls | bpm | `heart-rate` | `heart-rate` |
| `floors_descended` | Etagen abwärts | Etagen |  | `daily-activity` |
| `wheelchair_pushes` | Schübe im Rollstuhl | Schübe |  | `daily-activity` |
| `calories_resting` | Kalorien in Ruhe | kcal |  | `daily-activity` |
| `heart_rate_min` | Niedrigster Puls des Tages | bpm |  | `daily-vitals` |
| `heart_rate_max` | Höchster Puls des Tages | bpm |  | `daily-vitals` |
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
| `hrv_week` | HRV im Wochenmittel | ms |  | `daily-heart-rate-variability` |
| `hrv_daily_high` | HRV, höchste fünf Minuten der Nacht | ms |  | `daily-heart-rate-variability` |
| `sleep_unmeasurable` | Schlaf ohne Messung | min |  | `sleep` |
| `sleep_score` | Schlafwert | von 100 |  | `sleep` |
| `respiratory_rate_sleep_min` | Niedrigste Atemfrequenz im Schlaf | 1/min |  | `sleep` |
| `respiratory_rate_sleep_max` | Höchste Atemfrequenz im Schlaf | 1/min |  | `sleep` |
| `heart_rate_sleep` | Puls im Schlaf | bpm |  | `sleep` |
| `stress_sleep` | Stress im Schlaf | von 100 |  | `sleep` |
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
| `body_water` | Körperwasser | % |  | `weight` |
| `muscle_mass` | Muskelmasse | kg |  | `weight` |
| `bone_mass` | Knochenmasse | kg |  | `weight` |
| `bmi` | BMI | kg/m² |  | `weight` |
| `visceral_fat` | Viszeralfett | Stufe |  | `weight` |
| `metabolic_age` | Stoffwechselalter | Jahre |  | `weight` |
| `vo2_max_cycling` | VO2max beim Radfahren | ml/kg/min |  | `max-metrics` |
| `vo2_max_rowing` | VO2max beim Rudern | ml/kg/min |  | `max-metrics` |
| `fitness_age` | Fitnessalter | Jahre |  | `fitness-age` |
| `body_battery` | Body Battery | von 100 |  | `body-battery` |

Ohne eigene Messreihe, aber im Original-JSON in `record`: `irregular-rhythm-notification` und `skin-temperature-sensors` von Google, dazu die Schlafphasen mit Uhrzeit.

## Nicht abgerufen

### Google

- Stimmung, Symptome, Zyklus und Ovulationstests. Die Dokumentation nennt dafür nur Schreibzugriff.
- Grundumsatz (`basal-energy-burned`). Er steht nur in der maschinenlesbaren Beschreibung und ergibt sich aus gesamten minus aktiven Kalorien.
- Stammdaten von Lebensmitteln. Das sind keine Messwerte.
- LF- und HF-Anteil der HRV. Google nennt die Einheit nicht.
- Streuungen und persönliche Normalbereiche.

### Garmin

- Zyklusdaten. Sie sind besonders sensibel und brauchen eine Anfrage je Tag.
- Atemübungen und Health Snapshots.
- Ziele und eingestellte Pulszonen. Das sind Einstellungen, keine Messwerte.
- Schlafbedarf. Garmin nennt die Einheit nicht, der Wert steht im Original-JSON.
- GPS-Strecken. Garmin liefert sie nur als FIT-Datei im ZIP.
- Verläufe innerhalb eines Tages vor dem 1. Juli 2026. Die gibt Garmin nicht heraus.
