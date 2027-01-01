# Health Bridge

Android-App, die die Daten eines Kontos aus dem Collector in Health Connect schreibt. Andere Apps auf dem Handy können sie dort lesen, wenn du es ihnen erlaubst.

**Stand:** Die App ist noch auf keinem Gerät gelaufen. Getestet sind nur die Übersetzung der Werte und das Lesen der Antworten.

## Voraussetzungen

- Android 10 oder neuer. Bis Android 13 die App „Health Connect“ aus dem Play Store, ab Android 14 gehört sie zum System.
- Der Collector ist vom Handy aus über **HTTPS** erreichbar, im Heimnetz oder per VPN. Die [README](../README.md#starten-mit-docker) beschreibt den Weg mit Reverse Proxy. Ein eigenes Zertifikat geht, wenn die Zertifizierungsstelle auf dem Handy installiert ist.
- Das Konto hat im Collector ein eigenes Passwort (Knopf „Zugang“).

## Installieren

Jeder CI-Lauf legt eine APK als Artefakt `health-bridge-apk` ab. Zum Herunterladen musst du bei GitHub angemeldet sein. Zum Installieren per USB:

```powershell
adb install health-bridge-debug.apk
```

Die CI signiert jeden Lauf mit einem neuen Schlüssel. Vor einem Update musst du die alte Version deinstallieren. Wer das vermeiden will, öffnet den Ordner `android` in Android Studio und baut selbst.

## Was die App tut

1. Sie meldet sich mit Kontoname und Passwort am Collector an. Gespeichert wird nur die Sitzung, nicht das Passwort. Nach sieben Tagen ohne Übertragung musst du dich neu anmelden.
2. Der erste Lauf überträgt 30 Tage.
3. Danach läuft sie einmal am Tag. Sie überträgt die letzten sieben Tage noch einmal, weil die Uhr Werte nachliefert. Health Connect ersetzt dabei die alten Einträge.

| Im Collector | In Health Connect |
|---|---|
| Schritte, Distanz, Etagen, Höhenmeter, Kalorien, Trinkmenge | Zeiträume von einer Minute oder einem Tag |
| Puls | Mittelwert je Minute |
| Ruhepuls, HRV, SpO2, Atemfrequenz im Schlaf, VO2max | Einzelwerte |
| Gewicht, Körperfett, Größe, Körpertemperatur | Einzelwerte |
| Schlaf | Sitzung mit Phasen. Garmin liefert keine zeitliche Abfolge der Phasen |
| Training | Sitzung mit Titel, Typ „Anderes Training“, ohne Strecke |

Alles andere hat in Health Connect keinen passenden Datentyp oder fehlt noch.

## Bleiben die Daten auf dem Handy?

Die App spricht nur mit deinem Collector und hat in Health Connect keine Leserechte. Health Connect speichert auf dem Gerät. Drei Wege führen trotzdem in eine Cloud, und die kann die App nicht sperren:

- Eine App mit Leserecht lädt die Daten hoch. Gib Google Health dort kein Leserecht, sonst landen sie wieder bei Google.
- Der geplante Export in Health Connect legt eine Datei bei einem Cloud-Anbieter ab. Er muss aus bleiben.
- Ob die Android-Sicherung Health Connect einschließt, ist noch nicht geklärt.

Schreibt außer dieser App noch eine andere dieselben Daten, etwa Google Health oder Garmin Connect, zählen sie in manchen Apps doppelt. Lass je Datentyp nur eine App schreiben.

## Grenzen

- Löschst du Messwerte an der Quelle, bleiben sie in Health Connect stehen. Schlaf und Training der letzten sieben Tage gleicht die App ab.
- „Abmelden“ löscht die Sitzung auf dem Handy. Die übertragenen Daten löschst du in Health Connect.
- Schlägt ein Lauf im Hintergrund fehl, steht das nur in der App.

## Entwickeln

```powershell
.\gradlew.bat assembleDebug testDebugUnitTest lintDebug
```

Dafür braucht es das Android SDK, am einfachsten mit Android Studio.
