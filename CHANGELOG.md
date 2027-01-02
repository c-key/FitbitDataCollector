# Änderungen

Die Versionsnummern folgen [Semantic Versioning](https://semver.org/lang/de/). Der Abschnitt einer Version ist zugleich der Text des GitHub-Releases.

## 1.0.0

Erste Version. Sie holt Gesundheitsdaten ab, speichert sie lokal in SQLite und zeigt sie im Browser.

**Daten sammeln**

- Abruf von Fitbit über die Google Health API und von Garmin Connect, jede Stunde und nur, was fehlt
- Import aus openScale, MediLog, Periodical, Drip, Mensinator und weiteren Apps für Gewicht, Blutdruck und Zyklus
- Mehrere Konten mit eigener Datenbank und eigenem Zugang

**Daten ansehen**

- Diagramme mit Zoom, Sprung zu Tag, Woche, Monat oder Jahr, Warnbereichen, Grenzwerten und Pulszonen
- Kennzahlen je Diagramm, Verlaufslinie für Gewicht, Ruhepuls und HRV, Wochen- und Monatsbalken für lange Zeiträume
- Oberer und unterer Blutdruck in einem Diagramm, Pulszonen und Aktivzonen als gestapelte Balken
- Einzelne Nacht mit Schlafphasen, Puls, HRV und SpO2, Jahreskalender mit eingefärbten Tagen
- Wochenbericht, auffällige Tage und Zusammenhänge zwischen Messreihen
- Schlafphasen, GPS-Strecken mit Höhe und Puls, EKG-Bericht zum Drucken, Hinweise auf unregelmäßigen Herzrhythmus
- Zykluskalender, Zyklusstatistik, Temperaturkurve und Vorhersage für Periode, fruchtbare Tage und Eisprung

**Daten behalten**

- Automatische Sicherung, Export als CSV und als SQLite-Datei, auf Wunsch mit Passwort
- Zustandsseite für die Datenbank

**Noch nicht mit echten Daten geprüft**

- Der Abruf bei Google einschließlich EKG, GPS-Strecken von Garmin und der Import echter Exportdateien
- Die Android-App. Sie gehört nicht zu diesem Release, siehe [android/README.md](https://github.com/c-key/HealthDataCollector/blob/main/android/README.md).

Das Programm ist kein Medizinprodukt. Zur Verhütung taugt keine der Berechnungen.
