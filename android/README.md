# Health Bridge

Android-App in Kotlin. Sie liest eine exportierte Datenbank des Collectors und schreibt die Daten in Health Connect. Andere Apps auf dem Handy können sie dort lesen, wenn du es ihnen erlaubst.

**Stand:** Die App ist noch auf keinem Gerät gelaufen. Getestet sind das Lesen der Datei, die Übersetzung der Werte und der Ablauf des Imports.

## Voraussetzungen

- Android 10 oder neuer. Bis Android 13 die App „Health Connect“ aus dem Play Store, ab Android 14 gehört sie zum System.
- Eine Datei aus dem Collector. Das Handy braucht keine Verbindung zum Collector.

## Installieren

Die Pipeline [Android](https://github.com/c-key/HealthDataCollector/actions/workflows/android.yml) läuft bei Änderungen an der App und jeden Montag. Jeder Lauf legt eine APK als Artefakt `health-bridge-apk` ab, GitHub hebt sie 30 Tage auf. Zum Herunterladen musst du bei GitHub angemeldet sein. Zum Installieren per USB:

```powershell
adb install health-bridge-debug.apk
```

Die CI signiert jeden Lauf mit einem neuen Schlüssel. Vor einem Update musst du die alte Version deinstallieren. Wer das vermeiden will, öffnet den Ordner `android` in Android Studio und baut selbst.

## Daten übertragen

1. Im Collector auf „Export“ klicken und ein Passwort vergeben.
2. Die Datei per USB-Kabel auf das Handy kopieren. Ein Cloud-Speicher oder Messenger als Umweg legt die Gesundheitsdaten dort ab.
3. In der App das Passwort eingeben, die Datei auswählen und in Health Connect die Datentypen freigeben.
4. Die App offen lassen, bis der Import fertig ist, und die Datei danach löschen.

Der erste Import überträgt alles aus der Datei, die neueste Woche zuerst. Health Connect nimmt je App nur 35 MB in 15 Minuten an. Mehrere Jahre können deshalb länger dauern, die App wartet dann und macht allein weiter. Nach einem Abbruch geht es mit „Import fortsetzen“ weiter.

Ein späterer Import überträgt nur neue Tage und die 30 Tage davor noch einmal, weil die Uhr Werte nachliefert. Health Connect ersetzt dabei die alten Einträge. Enthält die Datei ältere Tage als beim letzten Mal, überträgt die App alles.

Eine direkt kopierte `health.db` geht auch, dann fehlen Schlaf und Training. Den Collector vorher beenden, sonst fehlen die neuesten Werte.

Importiere nur die Daten einer Person. Health Connect kennt keine Konten und würde zwei Personen vermischen.

| Im Collector | In Health Connect |
|---|---|
| Schritte, Distanz, Etagen, Höhenmeter, Kalorien, Trinkmenge | Summen im Takt der Quelle, bei Daten älter als 90 Tage je Viertelstunde |
| Puls | Mittelwert je Minute |
| Ruhepuls, HRV, SpO2, Atemfrequenz im Schlaf, VO2max | Einzelwerte |
| Gewicht, Körperfett, Größe, Körpertemperatur | Einzelwerte |
| Schlaf | Sitzung mit Phasen. Garmin liefert keine zeitliche Abfolge der Phasen |
| Training | Sitzung mit Titel, Typ „Anderes Training“, ohne Strecke |

Alles andere hat in Health Connect keinen passenden Datentyp oder fehlt noch.

## Bleiben die Daten auf dem Handy?

Die App hat kein Recht auf Internetzugriff und in Health Connect keine Leserechte. Health Connect speichert auf dem Gerät. Drei Wege führen trotzdem in eine Cloud, und die kann die App nicht sperren:

- Eine App mit Leserecht lädt die Daten hoch. Gib Google Health dort kein Leserecht, sonst landen sie wieder bei Google.
- Der geplante Export in Health Connect legt eine Datei bei einem Cloud-Anbieter ab. Er muss aus bleiben.
- Ob die Android-Sicherung Health Connect einschließt, ist noch nicht geklärt.

Schreibt außer dieser App noch eine andere dieselben Daten, etwa Google Health oder Garmin Connect, zählen sie in manchen Apps doppelt. Lass je Datentyp nur eine App schreiben.

## Grenzen

- Löschst du Messwerte an der Quelle, bleiben sie in Health Connect stehen. Schlaf und Training gleicht die App für alle Tage ab, die sie überträgt.
- Die übertragenen Daten löschst du in Health Connect, nicht in dieser App.
- Andere Apps dürfen ohne Sonderrecht nur Daten lesen, die höchstens 30 Tage vor ihrer ersten Freigabe liegen. Ältere Daten stehen in Health Connect, aber nicht jede App zeigt sie an.

## Entwickeln

```powershell
.\gradlew.bat assembleDebug testDebugUnitTest lintDebug
```

Dafür braucht es das Android SDK, am einfachsten mit Android Studio.
