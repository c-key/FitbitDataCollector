# Health Data Collector

Holt deine Gesundheitsdaten von Fitbit (Google Health API) und Garmin Connect, speichert sie lokal in SQLite und zeigt sie im Browser als Diagramme mit Zoom.

- Mehrere Konten, jedes mit eigener Datenbank und eigenem Zugang
- Ein Abruf holt nur, was in der Datenbank fehlt
- Import aus [acht Apps](#dateien-importieren) für Gewicht, Blutdruck und Zyklus, mit Notizen und Symptomen
- Werte aus mehreren Quellen bleiben alle gespeichert und [ergänzen sich im Diagramm](#mehrere-quellen)
- Zu jedem Diagramm Durchschnitt, kleinster und größter Wert, bei Summen die Gesamtsumme
- Warnbereiche, Grenzwerte und Pulszonen im Diagramm, je Konto einstellbar
- Jahreskalender mit eingefärbten Tagen, jede Nacht einzeln mit Schlafphasen, Puls, HRV und SpO2
- [Wochenbericht, auffällige Tage und Zusammenhänge](#wochenbericht-und-zusammenhänge) zwischen Messreihen
- Zykluskalender, Zyklusstatistik und Temperaturkurve, dazu die Vorhersage für Periode, fruchtbare Tage und Eisprung mit wählbarer Berechnung
- Aktivität, Training mit GPS, Schlaf, Vitalwerte, Körperwerte und Ernährung
- GPS-Strecken als Form mit Höhe und Puls, ohne Karte und ohne fremde Server
- EKGs von Google mit Kurve, Bericht zum Drucken und CSV, dazu Hinweise auf unregelmäßigen Herzrhythmus
- [Automatische Sicherung](#sichern-und-wiederherstellen) in einen Ordner deiner Wahl
- CSV-Export, lesbare SQL-Sichten und das Original-JSON für eigene Auswertungen
- Seite mit dem Zustand der Datenbank und Hinweisen zur Pflege
- [Android-App](android/README.md), die eine exportierte Datenbank in Health Connect schreibt
- Läuft unter Windows und als Container

Fitbit hat seine eigene Web API abgeschaltet, deshalb nutzt das Projekt den Nachfolger von Google.
Das Projekt ist kein Produkt von Google, Fitbit oder Garmin und kein Medizinprodukt.

**Stand:** Der Abruf bei Garmin läuft mit einem echten Konto, GPS-Strecken von dort sind noch nicht geprüft. Bei Google ist er nur gegen nachgestellte Antworten getestet, das gilt auch für EKGs und Hinweise auf unregelmäßigen Herzrhythmus. Der Import ist mit nachgebauten Dateien getestet, nicht mit echten Exporten. Die Android-App ist noch auf keinem Gerät gelaufen.
Siehe [offene Punkte](docs/offene-punkte.md).

## Ausprobieren ohne Konto

Benötigt das [.NET SDK 10](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/Web -- --Collector:Demo=true
```

Dann <http://localhost:5080> öffnen. Der Demo-Modus zeigt erfundene Daten aus einem eigenen Ordner. Mit dem [fertigen Programm](#installieren-unter-windows) geht es ohne SDK, der Befehl heißt dann `.\HealthDataCollector.exe --Collector:Demo=true`.

## Google einrichten

Einmalig, Anleitung von Google: <https://developers.google.com/health/setup>

1. In der Google Cloud Console ein Projekt anlegen und die **Google Health API** aktivieren.
2. Unter „Audience“ den Typ **External** wählen und mit „Publish app“ auf **In production** stellen. Bleibt das Projekt auf „Testing“, beendet Google jede Anmeldung nach 7 Tagen.
3. Unter „Data Access“ die lesenden Scopes der Health API (`googlehealth.….readonly`) hinzufügen.
4. Einen OAuth-Client vom Typ **Web application** anlegen mit der Redirect-URI `http://localhost:5080/auth/callback`.

Beim Verbinden warnt Google vor einer ungeprüften App, weil Google dein Projekt nicht kontrolliert hat. Über „Advanced“ geht es weiter. Eine Prüfung brauchst du bis 100 Nutzer nicht. „In production“ veröffentlicht keine Daten, sie bleiben auf deinem Rechner.

Hast du schon vorher im Status „Testing“ verbunden, verbinde das Konto nach dem Umstellen einmal neu.

Lehnt Google die Anmeldung mit `invalid_scope` ab, kannst du in den [Einstellungen](#einstellungen) einzelne Scopes weglassen:

```json
"Google:ExcludedScopes:0": "nutrition.readonly"
```

## Garmin einrichten

Garmin braucht kein Cloud-Projekt. Jede Person legt unter <https://connect.garmin.com/app/settings/personalApiToken> einen eigenen Schlüssel an. Er gilt je nach Wahl 30 Tage bis ein Jahr, und Garmin zeigt ihn nur einmal.

In der Oberfläche ein Konto mit der Quelle „Garmin Connect“ anlegen, auf „Mit Garmin verbinden“ klicken und den Schlüssel einfügen. Nach Ablauf trägst du dort einen neuen ein.

Garmin erlaubt den Schlüssel nur für die eigene Nutzung in einer Anwendung, die du selbst betreibst. Du darfst ihn niemandem geben, auch nicht in der Familie. Trage im Collector deshalb nur deinen eigenen ein. Andere Personen mit Garmin brauchen einen eigenen Collector.

Garmin darf die Zahl der Anfragen jederzeit ändern, den Zugang drosseln oder sperren. Meldet Garmin ein Limit, pausiert der Collector bis zum genannten Zeitpunkt und macht danach von selbst weiter. „Jetzt abrufen“ ändert daran nichts. Gespeicherte Daten bleiben erhalten.

Scheitert die Anmeldung, nennt die Meldung den Schritt und den Grund, zum Beispiel „Kennung abfragen: HTTP 503“. Dasselbe steht im Konsolenfenster des Collectors, ohne Schlüssel und ohne Gesundheitsdaten.

Ein Konto ruft nur eine Quelle ab. Wer Fitbit und Garmin nutzt, legt zwei Konten an. Werte aus Apps kommen per [Import](#dateien-importieren) dazu.

## Installieren unter Windows

Version 1.0.0 ist noch nicht veröffentlicht. Bis dahin geht nur der [Start aus dem Quellcode](#starten-aus-dem-quellcode).

1. Unter [Releases](https://github.com/c-key/HealthDataCollector/releases) die Datei `HealthDataCollector-<Version>-win-x64.zip` laden und nach `$HOME` entpacken. Der Ordner `HealthDataCollector` enthält alles, .NET musst du nicht installieren.
2. Nur für Google: Client-ID und Client-Secret eintragen, siehe [Einstellungen](#einstellungen).
3. `HealthDataCollector.exe` starten und <http://localhost:5080> öffnen. Ein Konto anlegen und verbinden.

Das Programm ist nicht signiert, deshalb warnt Windows beim ersten Start. Über „Weitere Informationen“ geht es weiter. Ob der Download unverändert ist, zeigt `Get-FileHash`: GitHub nennt den SHA-256-Wert neben der Datei.

Solange das Fenster offen ist, ruft die Anwendung jede Stunde ab. Für den Start mit der Anmeldung an Windows eine Aufgabe anlegen (noch nicht getestet):

```powershell
Register-ScheduledTask -TaskName "Health Data Collector" -Trigger (New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME") -Action (New-ScheduledTaskAction -Execute "$HOME\HealthDataCollector\HealthDataCollector.exe" -WorkingDirectory "$HOME\HealthDataCollector") -Settings (New-ScheduledTaskSettingsSet -ExecutionTimeLimit 0)
```

**Aktualisieren:** Programm beenden, den Ordner `HealthDataCollector` löschen und die neue Version an dieselbe Stelle entpacken. Daten und Einstellungen liegen woanders und bleiben erhalten. Sichere vorher trotzdem den Datenordner `%LOCALAPPDATA%\HealthDataCollector`. Welche Version läuft, steht auf der Seite „Datenbank“. Aktualisiere auch, wenn du keine neue Funktion brauchst: Das Programm enthält .NET, und Sicherheitsupdates dafür kommen nur mit einer neuen Version.

## Einstellungen

Eigene Einstellungen gehören nicht in die `appsettings.json` neben dem Programm, die überschreibt jede Aktualisierung. Lege sie in `%APPDATA%\Microsoft\UserSecrets\health-data-collector\secrets.json` ab:

```powershell
$f = "$env:APPDATA\Microsoft\UserSecrets\health-data-collector\secrets.json"; if (!(Test-Path $f)) { New-Item $f -Force -Value "{}" }; notepad $f
```

```json
{
  "Google:ClientId": "<Client-ID>",
  "Google:ClientSecret": "<Client-Secret>",
  "Collector:Backup:Directory": "D:\\Sicherung\\Health"
}
```

Die Datei ist nicht verschlüsselt. Mögliche Namen stehen in [appsettings.json](src/Web/appsettings.json), Ebenen trennt ein Doppelpunkt. Änderungen gelten nach einem Neustart. Mit dem .NET SDK geht es auch per Befehl, `dotnet user-secrets set … --project src/Web` schreibt in dieselbe Datei.

## Starten aus dem Quellcode

Benötigt das [.NET SDK 10](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/Web
```

## Starten mit Docker

Den Ordner `secrets` neben `compose.yaml` anlegen. Er steht in `.gitignore` und enthält drei Dateien:

| Datei | Inhalt |
|---|---|
| `google-client-id` | Client-ID |
| `google-client-secret` | Client-Secret |
| `password` | Passwort des Verwalters, mindestens 12 Zeichen |

Alle drei Dateien müssen vorhanden sein. Wer nur Garmin nutzt, schreibt in die beiden Google-Dateien einen Platzhalter.

Der Container läuft als Benutzer 1654 und muss die Dateien lesen können. Unter Linux reicht `chmod 644` auf die Dateien.

```powershell
docker compose up -d
```

Das lädt das fertige Image für x64 und ARM64. Solange Version 1.0.0 nicht veröffentlicht ist, `--build` anhängen. Die `compose.yaml` liegt auch bei jedem [Release](https://github.com/c-key/HealthDataCollector/releases). Auch später baut `--build` aus dem Quellcode. Aktualisieren:

```powershell
docker compose pull; docker compose up -d
```

Der Port ist nur auf dem Docker-Rechner selbst offen. Läuft der Container auf einem NAS, gibt es zwei Wege dorthin:

- **SSH-Tunnel:** Auf dem PC `ssh -L 5080:localhost:5080 <benutzer>@<nas>` starten und <http://localhost:5080> öffnen. SSH verschlüsselt die Verbindung, bei Google bleibt alles wie eingerichtet. Der Tunnel muss bei jeder Nutzung laufen, am Handy ist das umständlich.
- **Reverse Proxy mit HTTPS und eigener Domain:** Das NAS bekommt einen Namen mit Zertifikat, zum Beispiel `health.example.net`, und jedes Gerät öffnet die Adresse direkt. In `compose.yaml` `AllowedHosts: health.example.net` und `ASPNETCORE_FORWARDEDHEADERS_ENABLED: "true"` setzen und `https://health.example.net/auth/callback` bei Google als Redirect-URI eintragen. Der Name muss nur im Heimnetz oder VPN erreichbar sein, nicht aus dem Internet.

Ein NAS ist nicht nötig. Es lohnt sich, wenn der Abruf ohne eingeschalteten PC laufen soll oder du die Diagramme auf anderen Geräten ansehen willst. Die Android-App braucht es nicht.

Den Port nicht ohne HTTPS ins Netz öffnen, sonst gehen Passwort und Gesundheitsdaten unverschlüsselt über die Leitung.

## Dateien importieren

Der Knopf „Import“ liest Exportdateien in das gewählte Konto. Die App erkennt der Collector am Inhalt.

| App | Datei | Messreihen |
|---|---|---|
| [openScale](https://github.com/oliexdev/openScale) | CSV-Export aus Version 2 oder 3 | Gewicht, BMI, Körperfett, Körperwasser, Muskeln, Umfänge |
| [MediLog](https://codeberg.org/toz/MediLog) | CSV-Export oder Sicherung als ZIP, auch mit Passwort | Blutdruck, Blutzucker, Temperatur, SpO2, Gewicht, Trinkmenge |
| [Periodical](https://codeberg.org/askaaron/periodical) | Sicherung | Zyklus, Blutung, berechneter Eisprung |
| [Drip](https://gitlab.com/bloodyhealth/drip) | CSV-Export | Zyklus, Blutung, Temperatur, Zervixschleim, Muttermund, daraus der Eisprung |
| [Mensinator](https://github.com/EmmaTellblom/Mensinator) | Export | Zyklus, Blutung, eingetragener und berechneter Eisprung |
| [Blue Moon](https://gitlab.com/ngrob/bluemoon-android) | Export | Zyklus, Blutung |
| Clue, Flo | Datenauskunft als JSON | Zyklus, Blutung, eingetragener Eisprung |

- Enthält eine MediLog-Datei mehrere Personen, fragt der Import, welche gemeint ist.
- Ein erneuter Import ersetzt die Werte und Notizen dieser App im Zeitraum der Datei. Ältere und neuere bleiben stehen.
- Notizen, Symptome, Stimmung und Ereignisse stehen unter den Diagrammen. Dokumente und Bilder aus MediLog liest der Import nicht.
- openScale nennt im CSV keine Einheiten. Version 2 exportiert immer Kilogramm, Zentimeter und Prozent. Bei Version 3 erkennt der Import Pfund und Stones am BMI. Für die übrigen Werte gelten die Einheiten ab Werk.
- Den Aufbau der Dateien aus Clue und Flo kennt der Collector nur aus dem Quellcode von Mensinator.

### Mehrere Quellen

Kommt das Gewicht von der Uhr und aus openScale, bleiben beide gespeichert. Für jeden Tag gilt eine Quelle: die am Diagramm gewählte, sonst die des Kontos, sonst ein Import. Hat sie an einem Tag keinen Wert, springt die nächste ein. Der Collector addiert und mittelt nie über Quellen, sonst zählten dieselben Schritte doppelt.

Am Diagramm kannst du auch eine Quelle allein ansehen. Die Rangfolge gilt auch für CSV-Export und Android-App, das CSV nennt die Quelle je Zeile.

## Zugänge

Mit `Collector:Password` verlangt die Oberfläche eine Anmeldung:

- **Verwalter:** Feld „Konto“ leer lassen und `Collector:Password` eingeben. Er sieht alle Konten, legt neue an und vergibt über „Zugang“ Passwörter.
- **Kontozugang:** Kontoname und das vergebene Passwort. Er sieht nur das eigene Konto und kann sein Passwort selbst ändern.

Wer den Rechner verwaltet, auf dem die Anwendung läuft, kann die Datenbanken trotzdem lesen.

## Einstellungen

Wie weit der Abruf zurückreicht, bestimmt `Collector:HistoryStart`. Er holt zuerst die letzten 90 Tage und danach ältere Tage rückwärts. Den Fortschritt zeigen die Oberfläche und die Konsole. Dauert das länger als `Collector:SyncIntervalMinutes`, holt er zwischendurch die neuesten Tage.

Hat die Quelle ältere Werte geändert, lädt „Zeitraum neu laden …“ unter „Stand der Datentypen“ die gewählten Tage noch einmal. Liefert die Quelle für einen Tag nichts mehr, bleiben die gespeicherten Werte stehen.

Welche Messreihen es gibt, steht in [docs/messreihen.md](docs/messreihen.md).

Als Umgebungsvariable mit doppeltem Unterstrich (`Collector__HistoryStart`), als Argument (`--Collector:HistoryStart=…`) oder in `appsettings.json`.

| Schlüssel | Standard | Bedeutung |
|---|---|---|
| `Collector:DataDirectory` | `%LOCALAPPDATA%\HealthDataCollector` | Ordner mit allen Konten |
| `Collector:KeysDirectory` | Unterordner `keys` | Schlüssel für Google-Tokens und Garmin-Schlüssel |
| `Collector:HistoryStart` | drei Jahre zurück | Ältester Tag, z. B. `2020-01-01`. Gilt für alle Konten. Google setzt keine Grenze, Garmin liefert Verläufe innerhalb eines Tages erst ab 1. Juli 2026 |
| `Collector:SyncIntervalMinutes` | 60 | Abstand der Abrufe |
| `Collector:LateDataDays` | 7 | So viele Tage liest der erste Abruf eines Tages erneut, weil die Quellen Daten nachliefern |
| `Collector:Backup:Directory` | leer | Ordner für [Sicherungen](#sichern-und-wiederherstellen). Leer heißt: keine automatische Sicherung |
| `Collector:Backup:IntervalDays` | 7 | Abstand der Sicherungen in Tagen |
| `Collector:Backup:Keep` | 4 | So viele Sicherungen bleiben je Konto liegen |
| `Collector:Password` | leer | Passwort des Verwalters, Pflicht für Zugriffe aus dem Netz |
| `Collector:Theme` | leer | Eigene Farben, siehe [unten](#farben-anpassen) |
| `Collector:Limits` | siehe `appsettings.json` | Warn- und Grenzwerte, siehe [unten](#warnbereiche-und-pulszonen) |
| `Collector:HeartRateZones` | leer | Beginn der Pulszonen in bpm, höchstens fünf |
| `Google:ExcludedScopes` | leer | Scopes, die nicht angefragt werden |

### Auswertung je Konto

Der Link „Einstellungen“ öffnet eine Seite für das gewählte Konto. Dort stehen Erklärungen zu jeder Auswahl:

- **Größe:** Damit berechnet der Collector den BMI für Tage mit Gewicht, an denen die Datei keinen enthält
- **BMI:** Formel (klassisch oder nach Trefethen) und Skala (WHO, WHO für asiatische Herkunft, nach Alter, DGE für Frauen oder Männer, WHO und IOTF für Kinder, eigene Grenzen). Das Gewicht bewertet er nach derselben Skala
- **Periode und fruchtbare Tage:** drei Berechnungen für die nächste Periode, fünf für die fruchtbaren Tage
- **Eisprung:** fünf Berechnungen. Voreingestellt ist die der App, aus der die Daten stammen
- **Pulszonen** mit eigenen Grenzen
- **Warnbereiche und Grenzwerte** für jede Messreihe

Formeln und Skalen wirken auf Diagramme, Übersicht und CSV-Export. Die Datenbank behält die Werte der App. Zur Verhütung taugt keine der Berechnungen.

### Diagramme lesen

- Summen wie Schritte stehen bis 100 Tage als Tagesbalken, bis 550 Tage als Wochenbalken, darüber als Monatsbalken. Wochen- und Monatsbalken zeigen den Durchschnitt je Tag, bei Trainingswerten die Summe. Der Tagesdurchschnitt zählt den heutigen Tag nicht mit, weil er noch läuft.
- Ruhepuls und HRV haben eine Verlaufslinie über 7 Tage, das Gewicht über 14 Tage. Fehlt mehr als eine Woche, sind beide Linien unterbrochen. Misst du seltener, gilt das Dreifache des üblichen Abstands.
- Unter „Zusammengefasst“ in der Auswahl der Messreihen stehen Blutdruck mit oberem und unterem Wert sowie Pulszonen und Aktivzonen als gestapelte Balken. Hast du schon eine eigene Auswahl gespeichert, kreuze sie dort an.
- Ein Klick auf eine Nacht bei den Schlafphasen zeigt sie einzeln, ein Klick auf einen Tag im Jahreskalender zeigt diesen Tag in allen Diagrammen.
- Die Temperaturkurve erscheint nur, wenn es in den Zyklen Temperaturen gibt.

### Wochenbericht und Zusammenhänge

Der Link „Auswertung“ öffnet eine Seite mit diesen Teilen:

- **Wochenbericht:** jede Messreihe im Vergleich mit der Woche davor, den acht Wochen davor und derselben Woche im Vorjahr
- **Schlafrhythmus:** mittlere Schlafzeiten und wie stark der Beginn schwankt
- **Auffällige Tage:** Werte weit außerhalb dessen, was in den 28 Tagen davor normal war
- **Hinweise auf unregelmäßigen Herzrhythmus:** nur in Wochen, in denen es welche gibt
- **Zusammenhänge:** der Collector sucht selbst, zum Beispiel zwischen Schlafdauer und Ruhepuls. Zwei Messreihen lassen sich auch frei wählen und als Punktdiagramm ansehen
- **Wochentage:** an welchen Wochentagen eine Messreihe höher oder niedriger liegt

Für Zusammenhänge braucht es mindestens 30 Tage mit beiden Werten. Ein Zusammenhang beweist keine Ursache, und nichts davon ist eine Diagnose. Die Rechenwege stehen in der [Architektur](docs/architektur.md#auswertung).

### Warnbereiche und Pulszonen

Diagramme zeigen den Bereich jenseits einer Grenze in kräftiger Farbe und den Bereich davor abgeschwächt. Vorgaben für alle Konten stehen in `appsettings.json`, die Seite „Einstellungen“ überschreibt sie je Konto:

```json
"Collector": {
  "HeartRateZones": [ 95, 114, 133, 152, 171 ],
  "Limits": {
    "blood_pressure_systolic": { "Low": 90, "HighWarning": 120, "High": 135 },
    "weight": { "High": 85 }
  }
}
```

`Low`, `LowWarning`, `HighWarning` und `High` müssen in dieser Reihenfolge ansteigen, jeder Wert darf fehlen. Die Schlüssel stehen in [docs/messreihen.md](docs/messreihen.md).

Die mitgelieferten Werte sind allgemeine Richtwerte für Erwachsene und keine Diagnose. Der Blutdruck folgt der [ESC-Leitlinie 2024](https://academic.oup.com/eurheartj/article/45/38/3912/7741010) für Messungen zu Hause. Bei Vorerkrankungen gelten die Werte deiner Ärztin oder deines Arztes.

### Farben anpassen

Hell und dunkel haben eigene Farben, der Browser wählt nach der Einstellung des Betriebssystems. Was fehlt, behält die Standardfarbe. In `appsettings.json`:

```json
"Collector": {
  "Theme": {
    "Light": { "accent": "#7c3aed", "background": "#faf7ff" },
    "Dark": { "accent": "#a78bfa", "buttonText": "#14181b" }
  }
}
```

| Name | Färbt |
|---|---|
| `background`, `panel`, `border` | Seite, Kästen, Rahmen |
| `text`, `muted`, `danger` | Text, Nebentext, Fehler |
| `accent` | Links und Hervorhebungen, dazu `button` und `line`, wenn sie fehlen |
| `button`, `buttonText` | Hervorgehobene Knöpfe |
| `line`, `grid` | Diagramme |
| `secondLine` | Verlaufslinie, unterer Blutdruckwert, Eisprung im Kalender |
| `deep`, `light`, `rem`, `awake`, `asleep` | Schlafphasen |
| `limitHigh`, `limitLow`, `warning` | Über der oberen Grenze, unter der unteren, Warnbereich davor |
| `irregularRhythm` | Zeitraum eines Hinweises auf unregelmäßigen Herzrhythmus in der Pulskurve |
| `zone1` bis `zone5` | Pulszonen |

Farben stehen als `#rrggbb`. Bei einem Schreibfehler startet der Collector nicht und nennt den falschen Eintrag. Änderungen gelten nach einem Neustart.

## Daten weiterverarbeiten

Jedes Konto hat den Ordner `accounts\<Kennung>` mit `account.json` (Name, Passwort als Hash), `health.db` und `google-token.bin` oder `garmin-key.bin`. Messreihen heißen bei allen Quellen gleich, die Spalte `source` nennt die Quelle.

| In der Datenbank | Inhalt |
|---|---|
| `v_daily_merged` | Ein Wert je Messreihe und Tag, aus der ranghöchsten Quelle |
| `v_daily` | Ein Wert je Messreihe, Tag und Quelle, mit dem [Takt](docs/takte.md) der Messwerte |
| `v_sample` | Alle Einzelwerte mit Orts- und UTC-Zeit |
| `record` | Schlaf, Training, EKG usw. als Original-JSON |
| `track` | GPS-Strecken als TCX |
| `note` | Notizen, Symptome und Ereignisse aus importierten Dateien |

```sql
SELECT day, value, source FROM v_daily_merged WHERE metric = 'resting_heart_rate' ORDER BY day;
```

Eine einzelne Quelle zeigt `v_daily` mit `AND source = 'openScale'`. BMI und Eisprung stehen hier so, wie die App sie geliefert oder berechnet hat. Was der Collector selbst berechnet, fehlt in der Datenbank.

Lesen geht auch, während die Anwendung läuft.

**Puls bei Garmin:** Die Kurve besteht aus Mittelwerten über zwei Minuten, kurze Spitzen fehlen darin. Minimum und Maximum unter dem Diagramm sind der niedrigste und höchste Wert des Tages. Bei einem Ausschnitt aus einem Tag gelten sie nur für die Kurve.

**Erkannte Aktivitäten:** Was die Garmin-Uhr ohne gestartetes Training erkennt, steht als „automatisch erkannt“ in der Liste der Trainings. Die Personal API hat dafür keinen eigenen Abruf. Der Collector liest sie aus den Ereignissen zu Body Battery, deshalb können welche fehlen.

**Strecken:** Trainings mit GPS haben in der Liste den Knopf „Strecke“. Er zeigt die Form der Strecke, Höhe und Puls. Dort lässt sie sich auch als TCX herunterladen. Ein Lauf holt höchstens 50 Strecken, bei vielen alten Trainings dauert es deshalb einige Stunden.

**EKG:** Die Tabelle „EKG“ nennt Zeit, Einordnung, Puls und Dauer. „Ansehen“ öffnet den Bericht mit der Kurve auf Millimeterpapier (25 mm/s, 10 mm/mV). Er lässt sich drucken oder als PDF speichern, die Messwerte gibt es als CSV. Google liefert keinen fertigen Bericht, der Collector zeichnet ihn aus den Messwerten. Die Einordnung stammt von Google und ist kein ärztlicher Befund. Garmin gibt EKGs über die Personal API nicht heraus.

**Unregelmäßiger Herzrhythmus:** Meldet die Uhr Anzeichen für Vorhofflimmern, steht der Hinweis mit Zeitraum und Puls unter dem EKG. Die Messreihe „Hinweise auf unregelmäßigen Herzrhythmus“ zeigt sie über längere Zeit. Die Pulskurve ist während eines Hinweises farbig hinterlegt, der Wochenbericht nennt die Hinweise der Woche und der EKG-Bericht die der 7 Tage davor. Das kommt nur von Google und ist kein ärztlicher Befund. Ist die Funktion in der Fitbit-App nicht eingeschaltet, gibt es keine Hinweise.

**Export:** Der Knopf „Export“ lädt alle Daten eines Kontos als eine Datei herunter. Mit Passwort entsteht ein mit AES-256 verschlüsseltes ZIP, ohne Passwort eine lesbare SQLite-Datei.

**Zustand:** Der Link „Datenbank“ zeigt Dateigröße, Wachstum, Zeitraum und Anzahl der Werte je Messreihe. „Prüfen“ sucht nach Schäden und misst, wie viel Platz das Aufräumen freigibt. „Aufräumen“ führt `VACUUM` aus. Nötig ist das selten, [Messwerte](docs/architektur.md#wartung) stehen in der Architektur.

## Datenschutz

- Die Anwendung spricht nur mit Google und Garmin, und mit Garmin nur, wenn ein Konto es nutzt. Es gibt keine Telemetrie, und der Browser lädt nichts von fremden Servern.
- Bei Google fragt sie nur Leserechte an. Ein Garmin-Schlüssel kennt keine Abstufung, die Anwendung liest damit nur.
- Importierte Dateien liest der Collector direkt ein und speichert sie nicht.
- GPS-Strecken zeigen zum Beispiel, wo du wohnst. Sie liegen mit Koordinaten in der Datenbank, im Export und in den Sicherungen. Die Ansicht im Browser bekommt nur Abstände zum Start und lädt keine Karte.
- EKGs liegen mit der ganzen Kurve in der Datenbank, im Export und in den Sicherungen.
- Trainings von Garmin enthalten im Original-JSON die Koordinaten des Startpunkts.
- Den Datenordner darf nur dein Benutzerkonto lesen. Die Datenbanken sind **nicht verschlüsselt**, Google-Tokens und Garmin-Schlüssel schon.
- Ein Kontozugang sieht nur das eigene Konto, der Verwalter alle.

**Konto umbenennen oder löschen:** Der Verwalter findet beides unten auf der Seite „Einstellungen“. Das Löschen entfernt Datenbank, Zugang und Verbindung, Sicherungen nur auf Wunsch.

## Sichern und wiederherstellen

Mit `Collector:Backup:Directory` in den [Einstellungen](#einstellungen) sichert der Collector jedes Konto alle 7 Tage in einen eigenen Unterordner und behält die letzten 4 Kopien:

```json
"Collector:Backup:Directory": "D:\\Sicherung\\Health"
```

„Jetzt sichern“ auf der Seite „Datenbank“ legt sofort eine Kopie an. Je Tag gibt es eine.

- Die Kopien sind **nicht verschlüsselt**. Nimm einen Ordner, den nur du lesen kannst.
- Liegt der Ordner auf demselben Laufwerk wie die Daten, schützt er nicht vor einem Ausfall des Laufwerks.
- Google-Token und Garmin-Schlüssel sind nicht enthalten.

Wiederherstellen:

1. Anwendung beenden.
2. Im Datenordner unter `accounts` den Ordner mit der Kennung des Kontos öffnen oder neu anlegen. Die Kennung ist der Name des Unterordners in der Sicherung.
3. Vorhandene Dateien `health.db`, `health.db-wal` und `health.db-shm` dort wegräumen.
4. `account.json` und die gewünschte `health-<Datum>.db` hineinkopieren, letztere als `health.db`.
5. Anwendung starten und das Konto neu verbinden, falls die Oberfläche „Nicht verbunden“ zeigt.

Ohne automatische Sicherung: Anwendung beenden und den Datenordner kopieren. Fehlt darin der Ordner `keys`, musst du das Konto nur neu verbinden.

## Entwickeln

```powershell
dotnet test
```

Aufbau und Entscheidungen stehen in [docs/architektur.md](docs/architektur.md), die Schritte für ein Release [ebenfalls dort](docs/architektur.md#release).

## Lizenz

[MIT](LICENSE). Die Diagramme zeichnet [uPlot](https://github.com/leeoniya/uPlot), ebenfalls MIT. Alle mitgelieferten Komponenten nennt [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
Die Idee stammt von [fitness-dashboard](https://github.com/jlai/fitness-dashboard).
