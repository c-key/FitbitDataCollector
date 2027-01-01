# Health Data Collector

Holt deine Gesundheitsdaten von Fitbit (Google Health API) und Garmin Connect, speichert sie lokal in SQLite und zeigt sie im Browser als Diagramme mit Zoom.

- Mehrere Konten, jedes mit eigener Datenbank und eigenem Zugang
- Ein Abruf holt nur, was in der Datenbank fehlt
- Import aus [openScale, MediLog und Periodical](#dateien-importieren), für Gewicht, Blutdruck und Zyklus
- Warnbereiche, Grenzwerte und Pulszonen im Diagramm, je Konto einstellbar
- Aktivität, Training mit GPS, Schlaf, Vitalwerte, Körperwerte und Ernährung
- CSV-Export, lesbare SQL-Sichten und das Original-JSON für eigene Auswertungen
- Seite mit dem Zustand der Datenbank und Hinweisen zur Pflege
- [Android-App](android/README.md), die eine exportierte Datenbank in Health Connect schreibt
- Läuft unter Windows und als Container

Fitbit hat seine eigene Web API abgeschaltet, deshalb nutzt das Projekt den Nachfolger von Google.
Das Projekt ist kein Produkt von Google, Fitbit oder Garmin und kein Medizinprodukt.

**Stand:** Ein Abruf mit einem echten Konto bei Google oder Garmin ist noch nicht bestätigt, getestet ist gegen nachgestellte Antworten und im Demo-Modus. Der Import ist mit nachgebauten Dateien getestet, nicht mit echten Exporten. Die Android-App ist noch auf keinem Gerät gelaufen.
Siehe [offene Punkte](docs/offene-punkte.md).

## Ausprobieren ohne Konto

Benötigt das [.NET SDK 10](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/Web -- --Collector:Demo=true
```

Dann <http://localhost:5080> öffnen. Der Demo-Modus zeigt erfundene Daten aus einem eigenen Ordner.

## Google einrichten

Einmalig, Anleitung von Google: <https://developers.google.com/health/setup>

1. In der Google Cloud Console ein Projekt anlegen und die **Google Health API** aktivieren.
2. Unter „Audience“ den Typ **External** wählen und jedes Google-Konto, das du abrufen willst, als Testnutzer eintragen.
3. Unter „Data Access“ die lesenden Scopes der Health API (`googlehealth.….readonly`) hinzufügen.
4. Einen OAuth-Client vom Typ **Web application** anlegen mit der Redirect-URI `http://localhost:5080/auth/callback`.

Solange das Projekt auf „Testing“ steht, läuft jede Anmeldung nach 7 Tagen ab. Mit „In production“ entfällt das, Google zeigt dann bei der Anmeldung eine Warnung vor einer ungeprüften App.

Lehnt Google die Anmeldung mit `invalid_scope` ab, kannst du einzelne Scopes weglassen:

```powershell
dotnet user-secrets set "Google:ExcludedScopes:0" "nutrition.readonly" --project src/Web
```

## Garmin einrichten

Garmin braucht kein Cloud-Projekt. Jede Person legt unter <https://connect.garmin.com/app/settings/personalApiToken> einen eigenen Schlüssel an. Er gilt je nach Wahl 30 Tage bis ein Jahr, und Garmin zeigt ihn nur einmal.

In der Oberfläche ein Konto mit der Quelle „Garmin Connect“ anlegen, auf „Mit Garmin verbinden“ klicken und den Schlüssel einfügen. Nach Ablauf trägst du dort einen neuen ein.

Garmin erlaubt den Schlüssel nur für die eigene Nutzung in einer Anwendung, die du selbst betreibst. Du darfst ihn niemandem geben, auch nicht in der Familie. Trage im Collector deshalb nur deinen eigenen ein. Andere Personen mit Garmin brauchen einen eigenen Collector.

Garmin darf die Zahl der Anfragen jederzeit ändern, den Zugang drosseln oder sperren. Meldet Garmin ein Limit, pausiert der Collector bis zum genannten Zeitpunkt und macht danach von selbst weiter. „Jetzt abrufen“ ändert daran nichts. Gespeicherte Daten bleiben erhalten.

Scheitert die Anmeldung, nennt die Meldung den Schritt und den Grund, zum Beispiel „Kennung abfragen: HTTP 503“. Dasselbe steht im Konsolenfenster des Collectors, ohne Schlüssel und ohne Gesundheitsdaten.

Ein Konto ruft nur eine Quelle ab. Wer Fitbit und Garmin nutzt, legt zwei Konten an. Werte aus Apps kommen per [Import](#dateien-importieren) dazu.

## Starten unter Windows

Client-ID und Client-Secret braucht nur Google. Für Garmin reicht der letzte Befehl.

```powershell
dotnet user-secrets set "Google:ClientId" "<Client-ID>" --project src/Web
```

```powershell
dotnet user-secrets set "Google:ClientSecret" "<Client-Secret>" --project src/Web
```

```powershell
dotnet run --project src/Web
```

Auf <http://localhost:5080> ein Konto anlegen und verbinden. Danach ruft die Anwendung jede Stunde ab, solange sie läuft.

Für den Start mit der Anmeldung an Windows das Programm veröffentlichen und eine Aufgabe anlegen (die Aufgabe ist noch nicht getestet):

```powershell
dotnet publish src/Web -c Release -o "$HOME\HealthDataCollector"
```

```powershell
Register-ScheduledTask -TaskName "Health Data Collector" -Trigger (New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME") -Action (New-ScheduledTaskAction -Execute "$HOME\HealthDataCollector\HealthDataCollector.exe" -WorkingDirectory "$HOME\HealthDataCollector") -Settings (New-ScheduledTaskSettingsSet -ExecutionTimeLimit 0)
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
docker compose up -d --build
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
| [openScale](https://github.com/oliexdev/openScale) | CSV-Export | Gewicht, BMI, Körperfett, Körperwasser, Muskeln, Umfänge |
| [MediLog](https://codeberg.org/toz/MediLog) | CSV-Export oder Sicherung als ZIP, auch mit Passwort | Blutdruck, Blutzucker, Temperatur, SpO2, Gewicht, Trinkmenge |
| [Periodical](https://github.com/arnowelzel/periodical) | Sicherung | Blutung, Zykluslänge, berechneter Eisprung |

- Enthält eine MediLog-Datei mehrere Personen, fragt der Import, welche gemeint ist.
- Ein erneuter Import ersetzt die Werte dieser App im Zeitraum der Datei. Ältere und neuere bleiben stehen.
- Notizen, Symptome, Tagebuch und Dokumente liest der Import nicht.
- openScale nennt im CSV keine Einheiten. Der Import geht von Kilogramm, Zentimetern und Muskeln in Prozent aus.

**Mehrere Quellen für eine Messreihe:** Kommt das Gewicht von der Uhr und aus openScale, bleiben beide gespeichert. Das Diagramm zeigt zuerst die Quelle des Kontos, am Diagramm wählst du eine andere. Die Wahl gilt auch für CSV-Export und Android-App.

## Zugänge

Mit `Collector:Password` verlangt die Oberfläche eine Anmeldung:

- **Verwalter:** Feld „Konto“ leer lassen und `Collector:Password` eingeben. Er sieht alle Konten, legt neue an und vergibt über „Zugang“ Passwörter.
- **Kontozugang:** Kontoname und das vergebene Passwort. Er sieht nur das eigene Konto und kann sein Passwort selbst ändern.

Wer den Rechner verwaltet, auf dem die Anwendung läuft, kann die Datenbanken trotzdem lesen.

## Einstellungen

Wie weit der Abruf zurückreicht, bestimmt `Collector:HistoryStart`. Er holt zuerst die letzten 90 Tage und danach ältere Tage rückwärts. Den Fortschritt zeigen die Oberfläche und die Konsole. Welche Messreihen es gibt, steht in [docs/messreihen.md](docs/messreihen.md).

Als Umgebungsvariable mit doppeltem Unterstrich (`Collector__HistoryStart`), als Argument (`--Collector:HistoryStart=…`) oder in `appsettings.json`.

| Schlüssel | Standard | Bedeutung |
|---|---|---|
| `Collector:DataDirectory` | `%LOCALAPPDATA%\HealthDataCollector` | Ordner mit allen Konten |
| `Collector:KeysDirectory` | Unterordner `keys` | Schlüssel für Google-Tokens und Garmin-Schlüssel |
| `Collector:HistoryStart` | drei Jahre zurück | Ältester Tag, z. B. `2020-01-01`. Gilt für alle Konten. Google setzt keine Grenze, Garmin liefert Verläufe innerhalb eines Tages erst ab 1. Juli 2026 |
| `Collector:SyncIntervalMinutes` | 60 | Abstand der Abrufe |
| `Collector:LateDataDays` | 7 | So viele Tage liest der erste Abruf eines Tages erneut, weil die Quellen Daten nachliefern |
| `Collector:Password` | leer | Passwort des Verwalters, Pflicht für Zugriffe aus dem Netz |
| `Collector:Theme` | leer | Eigene Farben, siehe [unten](#farben-anpassen) |
| `Collector:Limits` | siehe `appsettings.json` | Warn- und Grenzwerte, siehe [unten](#warnbereiche-und-pulszonen) |
| `Collector:HeartRateZones` | leer | Beginn der Pulszonen in bpm, höchstens fünf |
| `Google:ExcludedScopes` | leer | Scopes, die nicht angefragt werden |

### Auswertung je Konto

Der Link „Einstellungen“ öffnet eine Seite für das gewählte Konto. Dort stehen Erklärungen zu jeder Auswahl:

- **BMI:** Formel (üblich oder nach Trefethen) und Skala (WHO, WHO für asiatische Bevölkerungen, nach Alter, DGE für Frauen oder Männer, eigene Grenzen)
- **Eisprung:** Rechenweg. Voreingestellt ist der von Periodical, Zykluslänge minus 14 Tage
- **Pulszonen** mit eigenen Grenzen
- **Warnbereiche und Grenzwerte** für jede Messreihe

Formeln und Skalen wirken auf Diagramme, Übersicht und CSV-Export. Die Datenbank behält die Werte der App.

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
| `deep`, `light`, `rem`, `awake`, `asleep` | Schlafphasen |
| `limitHigh`, `limitLow`, `warning` | Über der oberen Grenze, unter der unteren, Warnbereich davor |
| `zone1` bis `zone5` | Pulszonen |

Farben stehen als `#rrggbb`. Bei einem Schreibfehler startet der Collector nicht und nennt den falschen Eintrag. Änderungen gelten nach einem Neustart.

## Daten weiterverarbeiten

Jedes Konto hat den Ordner `accounts\<Kennung>` mit `account.json` (Name, Passwort als Hash), `health.db` und `google-token.bin` oder `garmin-key.bin`. Messreihen heißen bei allen Quellen gleich, die Spalte `source` nennt die Quelle.

| In der Datenbank | Inhalt |
|---|---|
| `v_daily` | Ein Wert je Messreihe und Tag, mit dem [Takt](docs/takte.md) der Messwerte |
| `v_sample` | Alle Einzelwerte mit Orts- und UTC-Zeit |
| `record` | Schlaf, Training, EKG usw. als Original-JSON |
| `track` | GPS-Strecken als TCX |

```sql
SELECT day, value FROM v_daily WHERE metric = 'resting_heart_rate' ORDER BY day;
```

Gibt es eine Messreihe aus mehreren Quellen, grenzt `AND source = 'openScale'` sie ein. BMI und Eisprung stehen hier so, wie die App sie geliefert oder berechnet hat.

Lesen geht auch, während die Anwendung läuft.

**Export:** Der Knopf „Export“ lädt alle Daten eines Kontos als eine Datei herunter. Mit Passwort entsteht ein mit AES-256 verschlüsseltes ZIP, ohne Passwort eine lesbare SQLite-Datei.

**Zustand:** Der Link „Datenbank“ zeigt Dateigröße, Wachstum, Zeitraum und Anzahl der Werte je Messreihe. „Prüfen“ sucht nach Schäden und misst, wie viel Platz das Aufräumen freigibt. „Aufräumen“ führt `VACUUM` aus. Nötig ist das selten, [Messwerte](docs/architektur.md#wartung) stehen in der Architektur.

## Datenschutz

- Die Anwendung spricht nur mit Google und Garmin, und mit Garmin nur, wenn ein Konto es nutzt. Es gibt keine Telemetrie, und der Browser lädt nichts von fremden Servern.
- Bei Google fragt sie nur Leserechte an. Ein Garmin-Schlüssel kennt keine Abstufung, die Anwendung liest damit nur.
- Importierte Dateien liest der Collector direkt ein und speichert sie nicht.
- Trainings von Garmin enthalten im Original-JSON die Koordinaten des Startpunkts.
- Den Datenordner darf nur dein Benutzerkonto lesen. Die Datenbanken sind **nicht verschlüsselt**, Google-Tokens und Garmin-Schlüssel schon.
- Ein Kontozugang sieht nur das eigene Konto, der Verwalter alle.

**Sichern:** Anwendung beenden und den Datenordner kopieren. Ohne den Ordner `keys` musst du dich nur neu mit Google verbinden oder den Garmin-Schlüssel neu eintragen.

**Konto entfernen:** in der Oberfläche auf „Trennen“ klicken, Anwendung beenden, Ordner des Kontos löschen.

## Entwickeln

```powershell
dotnet test
```

Aufbau und Entscheidungen stehen in [docs/architektur.md](docs/architektur.md).

## Lizenz

[MIT](LICENSE). Die Diagramme zeichnet [uPlot](https://github.com/leeoniya/uPlot), ebenfalls MIT.
Die Idee stammt von [fitness-dashboard](https://github.com/jlai/fitness-dashboard).
