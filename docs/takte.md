# Takt der Daten

Der Takt ist der Abstand zwischen zwei Messwerten. Er hängt von der Quelle, vom Datentyp und vom Gerät ab.

## Takt in der Datenbank

Beim Speichern eines Tages schreibt der Collector den gemessenen Takt dazu. So ist auch nach einem Wechsel der Uhr oder der Quelle klar, wie fein die Werte eines Tages sind.

| Sicht | Spalte | Inhalt |
|---|---|---|
| `v_daily` | `cadence_seconds` | Häufigster Abstand zweier Werte an diesem Tag in Sekunden, `NULL` bei nur einem Wert |
| `v_daily` | `n` | Anzahl der Werte an diesem Tag |

Takt des Pulses je Monat:

```sql
SELECT substr(day, 1, 7) AS month, cadence_seconds, count(*) AS days
FROM v_daily WHERE metric = 'heart_rate' GROUP BY month, cadence_seconds;
```

Bestehende Datenbanken rechnet die Anwendung beim ersten Start nach. Die Oberfläche zeigt den Takt unter „Stand der Datentypen“.

## Google Health API

Angaben von Google, am echten Konto noch nicht geprüft.

| Datentyp | Takt |
|---|---|
| `heart-rate` | 1 Sekunde, [Terra](https://docs.tryterra.co) nennt 5 Sekunden |
| `steps`, `distance`, `floors`, `altitude`, `active-energy-burned`, `active-minutes`, `active-zone-minutes`, `time-in-heart-rate-zone` | 1 Minute |
| `oxygen-saturation` | 1 Minute im Schlaf |
| `heart-rate-variability` | 5 Minuten im Schlaf |
| `skin-temperature-sensors` | etwa 1 Minute |
| `daily-…`, `total-calories`, `calories-in-heart-rate-zone` | ein Wert pro Tag, so ruft die Anwendung sie ab |
| übrige | keine Angabe |

## Garmin Connect Personal API

Garmin dokumentiert den Takt nicht. Die Angaben stammen aus Projekten, die dieselbe API nutzen, und sind am echten Konto noch nicht geprüft.

| Datentyp | Takt |
|---|---|
| `heart-rate` | 2 Minuten |
| `body-battery` | 3 Minuten, weil die Anwendung 288 Abschnitte je Tag anfragt. Ohne diese Angabe liefert Garmin etwa 6 Werte je Tag |
| `heart-rate-variability` | 5 Minuten im Schlaf |
| `oxygen-saturation` | 1 Stunde, Mittelwerte |
| `daily-…`, `sleep` | ein Wert pro Tag oder Schlaf |
| `exercise`, `weight` | ein Wert je Training oder Messung |
| `max-metrics`, `nutrition-log` | ein Wert pro Tag |
| `fitness-age` | ein Wert pro Woche, so fragt die Anwendung danach |

Verläufe innerhalb eines Tages gibt Garmin erst ab dem 1. Juli 2026 heraus. Ältere Tage haben nur Tageswerte. Schritte kommen bei Garmin nur als Tagessumme, bei Google minutenweise.

## Takt in Health Connect

Die [Android-App](../android/README.md) schreibt den Puls als Mittelwert je Minute. Summen wie Schritte, Distanz und Kalorien behalten 90 Tage lang ihren Takt, ältere fasst sie zu Viertelstunden zusammen. Alle anderen Werte behalten ihren Takt. Ohne diese Zusammenfassung dauerte der Import mehrerer Jahre viel länger, weil Health Connect je App nur 35 MB in 15 Minuten annimmt.
