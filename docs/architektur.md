# Architektur

## Überblick

```mermaid
flowchart LR
    Browser --> Web[Web: HTTP, Konten, Zeitplan]
    Web --> Core[Core: Abruf, Begriffe, Ports]
    Google[Google: Health API, OAuth] --> Core
    Sqlite[Sqlite: Schreiben, Lesen] --> Core
    Web -. verdrahtet .-> Google
    Web -. verdrahtet .-> Sqlite
```

| Projekt | Aufgabe | Darf kennen |
|---|---|---|
| `src/Core` | Was wird wann abgerufen, Begriffe, Ports | nur .NET |
| `src/Google` | Anmeldung, Katalog der Datentypen, Übersetzung der Antworten | Core |
| `src/Sqlite` | Schema, Schreibseite, Leseseite | Core |
| `src/Web` | HTTP, Konten, Zeitplan, Oberfläche | alle |

`tests/Tests/Architecture` prüft diese Regeln bei jedem Testlauf.

## Ansätze und wie weit sie hier gehen

**Ports und Adapter (hexagonale Architektur): ja.** Die Fitbit-API wurde abgeschaltet. Mit Ports trifft so etwas nur ein Projekt. Der Demo-Modus ist ein zweiter Adapter für `IHealthSource`, weitere Quellen wären ein dritter.

**CQRS: nur getrennte Schnittstellen.** `IHealthArchive` schreibt, `IHealthQueries` liest direkt das, was ein Diagramm braucht. Beide nutzen dieselbe Datenbank. Getrennte Datenbanken, Befehls-Bus und Event Sourcing würden hier nur Code kosten: Es gibt einen Schreiber und wenige Leser.

**Domain-Driven Design: nur Begriffe und Wertobjekte.** `SyncProgress`, `DayRange`, `Metric` und `DataPoint` enthalten die Regeln des Abrufs. Aggregate, Repositories und Domain Events fehlen absichtlich, weil das Projekt Messwerte übernimmt und keine eigenen Geschäftsregeln darauf hat.

**Nicht verwendet:** MediatR, ORM, Microservices, Frontend-Framework. Die Oberfläche besteht aus JavaScript-Modulen ohne Build-Schritt.

## Nur fehlende Daten abrufen

Je Datentyp merkt sich `sync_state` den lückenlos abgerufenen Zeitraum.

1. Der erste Abruf holt die letzten 90 Tage aller Datentypen, danach die Historie rückwärts bis `HistoryStart`.
2. Jeder weitere Abruf beginnt beim letzten Tag mit Daten. Lag die Uhr einige Tage ohne Verbindung, schließt das die Lücke.
3. Der erste Abruf eines Tages liest zusätzlich `LateDataDays` Tage, weil Google Werte nachliefert und Schlafdaten ändert.
4. Zeichnet ein Gerät einen Datentyp nicht auf (90 Tage ohne Daten), fragt der Abruf nur nach neuen Tagen.

Ein Tag wird immer als Ganzes ersetzt. Ein abgebrochener Lauf macht beim letzten gespeicherten Stück weiter.

Grenze: Ändert Google Werte, die älter als `LateDataDays` sind, bleibt der alte Wert stehen.

## Mehrere Konten

Jedes Konto hat einen Ordner mit eigener Datenbank, eigenem Token und eigenem Zeitplan. So lässt sich ein Konto einzeln sichern, weitergeben oder löschen, und keine Abfrage kann Konten vermischen.

Bei der ersten Anmeldung merkt sich das Konto die Google-Kennung. Eine spätere Anmeldung mit einem anderen Google-Konto lehnt die Anwendung ab.

## SQLite oder Zeitreihendatenbank

SQLite reicht. Messung mit einem Jahr Puls im 5-Sekunden-Takt (6,3 Mio. Werte) auf einem Windows-Notebook:

| Vorgang | Ergebnis |
|---|---|
| Dateigröße | 109 MB |
| Ganzes Jahr schreiben | 17 s |
| Diagramm über 1 Tag | 4 ms |
| Diagramm über 7 Tage | 56 ms |
| Diagramm über 30 Tage | 200 ms |
| Diagramm über 1 Jahr | unter 1 ms |
| Ganzes Jahr exportieren | 3 s |

Ab 45 Tagen liest das Diagramm aus der Tabelle `daily` mit fertigen Tageswerten, deshalb ist das Jahr schneller als der Monat.

Eine Zeitreihendatenbank wie TimescaleDB oder InfluxDB wäre ein zusätzlicher Dienst mit eigenem Backup und eigenen Updates. Sie lohnt sich bei vielen gleichzeitigen Nutzern oder Abfragen über Milliarden Werte. Der Port `IHealthArchive` erlaubt einen späteren Wechsel.

## Zeiten

Gespeichert ist die Ortszeit in Sekunden plus Abstand zu UTC. „Schlaf am Dienstag“ bleibt damit auch nach einer Reise richtig. In der Nacht der Zeitumstellung im Herbst überlagern sich Werte zweier Stunden im Diagramm, die UTC-Zeit in `v_sample` bleibt eindeutig.

## Sicherheit

| Gefahr | Schutz |
|---|---|
| Fremde im Netz | Ohne Passwort antwortet die Anwendung nur über localhost. Der Container braucht immer ein Passwort |
| Passwort raten | Höchstens 10 Versuche in 5 Minuten, für alle zusammen |
| Fremde Webseite im selben Browser | `AllowedHosts` gegen DNS-Rebinding, Prüfung der Herkunft bei Änderungen, `SameSite`-Cookies, strenge Content Security Policy |
| Gestohlener Anmeldecode | PKCE und ein an den Browser gebundener `state` |
| Kopierter Datenordner | Tokens sind verschlüsselt, unter Windows gebunden an das Benutzerkonto (DPAPI). Im Container liegt der Schlüssel in einem eigenen Volume |
| Andere Benutzer am Rechner | Dateirechte nur für das eigene Konto |
| Manipulierte Pakete | Lockfiles, NuGet-Audit, feste Action-Commits, Dependabot |
| Zugangsdaten im Repo | `.gitignore` und gitleaks in der CI |

Nicht abgedeckt: Schadsoftware unter deinem eigenen Benutzerkonto und ein gestohlenes Gerät ohne Festplattenverschlüsselung. Gegen Letzteres hilft BitLocker oder LUKS.

## Tests

- `Classical`: echte Objekte, geprüft wird das Ergebnis. Für Abruf-Regeln, Übersetzung der Antworten und SQLite mit echter Datei.
- `London`: Ports als Mocks (NSubstitute), geprüft wird das Zusammenspiel. Für Reihenfolge und Fehlerbehandlung im Abruf.
- `Architecture`: erlaubte Abhängigkeiten.
- `Web`: die ganze Anwendung über HTTP, nur Google ist nachgestellt.

Mocks gibt es nur für die eigenen Ports, nicht für SQLite oder `HttpClient`.
