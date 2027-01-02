# Architektur

## Überblick

```mermaid
flowchart LR
    Browser --> Web[Web: HTTP, Konten, Zeitplan]
    Web --> Core[Core: Abruf, Begriffe, Ports]
    Google[Google: Health API, OAuth] --> Core
    Garmin[Garmin: Personal API] --> Core
    Google --> Http[Http: Anfragen, Wiederholung]
    Garmin --> Http
    Sqlite[Sqlite: Schreiben, Lesen] --> Core
    Import[Import: Exportdateien von Apps] --> Core
    Web -. verdrahtet .-> Google
    Web -. verdrahtet .-> Garmin
    Web -- exportierte Datei --> Android[Android-App]
    Android --> HC[Health Connect]
    Web -. verdrahtet .-> Sqlite
    Web -. verdrahtet .-> Import
```

| Projekt | Aufgabe | Darf kennen |
|---|---|---|
| `src/Core` | Was wird wann abgerufen, Begriffe, Ports | nur .NET |
| `src/Google` | Anmeldung, Katalog der Datentypen, Übersetzung der Antworten | Core, Http |
| `src/Garmin` | Tausch des Schlüssels, Katalog der Datentypen, Übersetzung der Antworten | Core, Http |
| `src/Import` | Erkennt und liest Exportdateien, ein Adapter je App | Core |
| `src/Http` | Anfragen mit Token, Wiederholung, Lesen von JSON | Core |
| `src/Sqlite` | Schema, Schreibseite, Leseseite | Core |
| `src/Web` | HTTP, Konten, Zeitplan, Oberfläche | alle |
| `android` | Schreibt eine exportierte Datenbank in Health Connect, eigenes Gradle-Projekt | nur die Datei |

`tests/Tests/Architecture` prüft diese Regeln bei jedem Testlauf.

## Ansätze und wie weit sie hier gehen

**Ports und Adapter (hexagonale Architektur): ja.** Die Fitbit-API wurde abgeschaltet. Mit Ports trifft so etwas nur ein Projekt. Für `IHealthSource` gibt es drei Adapter: Google, Garmin und den Demo-Modus. Für `IHealthFileFormat` gibt es acht: openScale, MediLog, Periodical, Drip, Mensinator, Blue Moon, Clue und Flo.

**CQRS: nur getrennte Schnittstellen.** `IHealthArchive` schreibt, `IHealthQueries` liest direkt das, was ein Diagramm braucht. Beide nutzen dieselbe Datenbank. Getrennte Datenbanken, Befehls-Bus und Event Sourcing würden hier nur Code kosten: Es gibt einen Schreiber und wenige Leser.

**Domain-Driven Design: nur Begriffe und Wertobjekte.** `SyncProgress`, `DayRange`, `Metric` und `DataPoint` enthalten die Regeln des Abrufs. Aggregate, Repositories und Domain Events fehlen absichtlich, weil das Projekt Messwerte übernimmt und keine eigenen Geschäftsregeln darauf hat.

**Nicht verwendet:** MediatR, ORM, Microservices, Frontend-Framework. Die Oberfläche besteht aus JavaScript-Modulen ohne Build-Schritt.

## Nur fehlende Daten abrufen

Je Datentyp merkt sich `sync_state` den lückenlos abgerufenen Zeitraum.

1. Der erste Abruf holt die letzten 90 Tage aller Datentypen, danach die Historie rückwärts bis `HistoryStart`.
2. Jeder weitere Abruf beginnt beim letzten Tag mit Daten. Lag die Uhr einige Tage ohne Verbindung, schließt das die Lücke.
3. Der erste Abruf eines Tages liest zusätzlich `LateDataDays` Tage, weil die Quellen Werte nachliefern und Schlafdaten ändern.
4. Dauert die Historie länger als `SyncIntervalMinutes`, holt der Lauf zwischendurch das Neue aller Datentypen und macht danach mit der Historie weiter.
5. Zeichnet ein Gerät einen Datentyp nicht auf (90 Tage ohne Daten), fragt der Abruf nur nach neuen Tagen.

Bekommt ein Datentyp in einer neuen Version weitere Messreihen, fehlen ihnen die schon abgerufenen Tage. `SaveCatalog` setzt dann den Zeitraum dieses Datentyps zurück, und der nächste Lauf lädt ihn einmal neu. Die gespeicherten Werte bleiben stehen, bis neue sie ersetzen.

Ein Tag wird immer als Ganzes ersetzt. Ein abgebrochener Lauf macht beim letzten gespeicherten Stück weiter.

Ändert die Quelle Werte, die älter als `LateDataDays` sind, bleibt der alte Wert stehen, bis jemand den Zeitraum neu lädt. Das läuft nach dem Neuen und vor der Historie und ändert den Zeitraum in `sync_state` nicht. Was noch fehlt, steht nur im Arbeitsspeicher: Eine Unterbrechung durch Limit oder Netzausfall übersteht es, einen Neustart nicht.

### Limits der Quellen

Antwortet eine Quelle mit 429 oder einem Fehler ab 500, wiederholt `HealthApiClient` die Anfrage bis zu viermal. Nennt die Quelle eine Wartezeit (`Retry-After`), hält er sie ein. Verlangt sie mehr als 2 Minuten oder bleibt es nach fünf Versuchen bei 429, endet der Lauf für alle Datentypen mit `RetryLater`, weil das Limit für das ganze Konto gelten kann. Die Pause dauert so lange wie verlangt, mindestens 15 Minuten. Bis dahin fragt auch ein von Hand gestarteter Abruf nichts an. Danach startet der Lauf von selbst.

Das Ende der Pause steht nur im Arbeitsspeicher. Nach einem Neustart fragt der Collector einmal an und pausiert dann erneut.

Zwischen zwei Datenanfragen an Garmin liegen mindestens 0,3 Sekunden. Für Google gibt es keinen festen Abstand.

### Fortschritt

`SyncService` plant vor jeder Phase alle Abschnitte. `CurrentStep` nennt Phase, Datentyp, Zeitraum und den Anteil der erledigten Abschnitte. Der Anteil zählt Abschnitte, keine Zeit: Ein Abschnitt Puls dauert länger als einer mit Tageswerten. Die Oberfläche fragt den Stand während eines Abrufs alle 2 Sekunden ab, die Konsole meldet ihn alle 10 Sekunden. Beide nennen keine Messwerte.

## Ein Datenmodell für alle Quellen

Google und Garmin speichern in dasselbe Schema. Der Adapter übersetzt beim Abruf: Schritte heißen in jeder Datenbank `steps`, Gewicht steht immer in Kilogramm. Diagramme, Export, SQL-Abfragen und die Android-App müssen die Quelle deshalb nicht kennen. Ein Test prüft, dass gemeinsame Messreihen in beiden Katalogen Bezeichnung, Einheit und Zusammenfassung teilen.

Schlaf, Training, EKG und Hinweise auf unregelmäßigen Herzrhythmus liegen zusätzlich im Original-JSON in `record`. Dieses JSON sieht je Quelle anders aus, `IRecordReader` übersetzt es beim Lesen. So geht nichts verloren, und ein Fehler in der Übersetzung lässt sich ohne neuen Abruf beheben.

### GPS-Strecken

Google liefert TCX, Garmin ein ZIP mit einer FIT-Datei. `FitFile` liest daraus Zeit, Position, Höhe, Distanz und Puls, der Adapter macht daraus TCX. In `track` steht deshalb immer dasselbe Format. Der Leser ist nach dem veröffentlichten Dateiaufbau selbst geschrieben, weil die Lizenz des Garmin-SDK nicht zur MIT-Lizenz passt.

Strecken kommen nach der Historie, höchstens 50 je Lauf. Eine unlesbare Datei meldet der Lauf als Fehler und macht mit der nächsten weiter.

`TrackShape` rechnet die Koordinaten in Meter vom Startpunkt um und dünnt auf höchstens 1.500 Punkte aus. Nur das bekommt die Ansicht im Browser. Die Koordinaten enthält erst der Download als TCX.

### EKG

Google liefert Messwerte, Takt und Teiler. `IRecordReader` rechnet daraus beim Lesen Millivolt, der Browser zeichnet die Kurve. Fehlt eine der drei Angaben, zeigt der Bericht keine Kurve.

Nennt Google bei einem EKG keinen Zeitversatz oder 0, nimmt der Collector seine eigene Zeitzone. Eine Aufnahme, die tatsächlich in der Zeitzone UTC entstand, bekommt dadurch eine falsche Ortszeit.

### Quelle je Wert

Ein Konto ruft nur eine Quelle ab, dazu kommen importierte Dateien. Jede Zeile in `metric` gehört zu einer Quelle, der Schlüssel `weight` hat also eine Zeile für Garmin und eine für openScale. Abruf und Import ersetzen nur Werte ihrer eigenen Quelle.

Melden zwei Quellen für dieselbe Zeit Werte, überschreibt keine die andere. Erst beim Lesen entscheidet der Rang: die in `preference` gewählte Quelle, dann die des Kontos, dann die Importe.

- `v_daily_merged` nimmt für jeden Tag die ranghöchste Quelle mit Werten. Die übrigen füllen Lücken.
- Summen und Mittelwerte über Quellen gibt es nicht. Uhr und App melden oft denselben Spaziergang, Schritte zählten sonst doppelt.
- Der Tag wird als Ganzes übernommen. Verläufe zweier Geräte innerhalb eines Tages zu mischen ergäbe Sprünge, die keine Messung zeigen.
- Zyklen vergleicht `CalculatedCycleLength` nach Überlappung. Steht der Beginn in zwei Apps um einen Tag versetzt, zählte derselbe Zyklus sonst doppelt.
- `v_daily`, `v_sample` und `/series?source=` zeigen jede Quelle einzeln.

Notizen haben keinen Rang, die Oberfläche zeigt alle mit ihrer Quelle.

### Eine weitere App anbinden

1. In `src/Import` eine Klasse anlegen, die `IHealthFileFormat` umsetzt: Katalog der Messreihen, Erkennung am Inhalt, Übersetzung in `DataPoint` und `Note`. Zyklus-Apps nutzen `CycleFile`, das aus Blutungstagen Zyklen bildet.
2. Sie in `HealthFileImporter.BuiltIn` eintragen. Datenbank, Oberfläche und Einstellungen richten sich nach dem Katalog.
3. Für vorhandene Messgrößen denselben Schlüssel mit derselben Bezeichnung und Einheit verwenden. Ein Test vergleicht alle Kataloge.
4. Neue Messreihen in [messreihen.md](messreihen.md#aus-importierten-dateien) eintragen und einen Test mit einer erfundenen Datei schreiben.

Eine Zyklus-App liefert `cycle_length_actual` am ersten Tag des Zyklus. Damit funktionieren Vorhersage und Eisprung-Formeln ohne weiteren Code.

Die meisten Apps stehen unter GPL oder AGPL, der Collector unter MIT. Aus ihrem Quellcode stammen deshalb nur Dateiaufbau und Rechenregeln, der Code ist selbst geschrieben.

Nachladbare Plug-in-Dateien gibt es absichtlich nicht. Fremder Code liefe mit Zugriff auf alle Gesundheitsdaten und gespeicherten Zugänge.

### Formeln wirken beim Lesen

`PersonalizedQueries` liegt vor `IHealthQueries` und ergänzt berechnete Messreihen nach den Einstellungen des Kontos. Jede ist eine Klasse zu `ICalculatedMetric`. `CycleOutlook` berechnet die Vorhersage. Die Datenbank behält die Werte der App, deshalb lässt sich jede Wahl zurücknehmen. Direkte SQL-Abfragen und der Export der Datenbank zeigen die gespeicherten Werte.

| Auswahl | Rechnung | Herkunft |
|---|---|---|
| BMI klassisch (Standard) | Gewicht / Größe² | WHO, ebenso openScale und MediLog |
| BMI nach Trefethen | 1,3 · Gewicht / Größe^2,5 | [Vorschlag eines Mathematikers](https://people.maths.ox.ac.uk/trefethen/bmi.pdf), medizinisch nicht anerkannt |
| Eisprung wie in der App (Standard) | Periodical: Zykluslänge minus 14, in der App einstellbar. Mensinator: eigener Durchschnitt. Drip: symptothermal | 14 Tage entsprechen der [Regel von Knaus](https://flexikon.doccheck.com/de/Kalendermethode) |
| Eisprung mit eigenen Tagen | Zykluslänge minus eigene Zahl | |
| Eisprung nach Zykluslänge | Abzug 8, 11, 12 oder 13 Tage, bei kurzen Zyklen weniger | [Bull et al. 2019](https://pmc.ncbi.nlm.nih.gov/articles/PMC6710244/), 612.613 Zyklen |
| Eisprung, eigener Durchschnitt | Mittlerer Zyklustag der letzten fünf eingetragenen, mindestens zwei | Mensinator |
| Eisprung, symptothermal | Drei höhere Temperaturen nach sechs niedrigeren, bestätigt durch Zervixschleim oder Muttermund | Regeln wie in Drip |
| Periode, Durchschnitt aller (Standard) | Mittlere Zykluslänge, gerundet | Drip, Blue Moon |
| Periode, letzte fünf | Mittlere Zykluslänge, abgerundet | Mensinator |
| Periode vom Eisprung aus | Eingetragener Eisprung plus eigene mittlere zweite Hälfte | Mensinator |
| Fruchtbar nach Ogino (Standard) | Kürzester Zyklus minus 18 bis längster minus 11 | [Kalendermethode](https://www.bionity.com/de/lexikon/Knaus-Ogino-Verh%C3%BCtungsmethode.html), entspricht Periodical mit 14 Tagen |
| Fruchtbar nach Knaus | Kürzester Zyklus minus 17 bis längster minus 13 | wie oben |
| Fruchtbar Tag 8 bis 19 | Nur bei Zyklen von 26 bis 32 Tagen | Standard Days Method |
| Fruchtbar Tag 11 bis 20 | Fest | Blue Moon |
| Fruchtbar nach Minus-8-Regel | Frühester Temperaturanstieg minus 8 Tage, unter zwölf Zyklen höchstens die ersten fünf Tage unfruchtbar | [Frank-Herrmann 2007](https://www.sensiplan.nl/wp-content/uploads/2020/05/The-effectiveness-of-a-fertility-awareness-based-method.pdf), ebenso Drip |

Der Spielraum der Vorhersage stammt aus Drip: ein Tag bei einer Streuung unter 1,5 Tagen, sonst zwei, ab drei Zyklen. Liegt der letzte Beginn mehr als 99 Tage zurück, gibt es keine Vorhersage, weil dann wahrscheinlich ein Eintrag fehlt.

Die Warnungen zum Zyklus folgen der [FIGO](https://obgyn.onlinelibrary.wiley.com/doi/10.1002/ijgo.12666): 24 bis 38 Tage Länge, höchstens 8 Tage Blutung.

Die Skalen der DGE folgen der [Übersicht von LADR](https://www.ladr.de/fuer-aerztinnen/fachinformationen/rechner-formeln/bmi-body-mass-index). Die Altersskala (NRC 1989) und die WHO-Werte für asiatische Bevölkerungen sind nur aus Sekundärquellen übernommen. Die Werte für Kinder folgen den [Kurven der WHO](https://www.who.int/tools/growth-reference-data-for-5to19-years/indicators/bmi-for-age) und der IOTF-Tabelle (doi:10.1111/j.2047-6310.2012.00064.x), beide gelesen aus den Tabellen in openScale.

### Auswertung

`WeekReport` und `Relations` rechnen beim Aufruf aus den Tageswerten und speichern nichts. Mit drei Jahren erfundener Daten dauert jede Abfrage höchstens 0,2 Sekunden.

| Angabe | Rechnung |
|---|---|
| Üblich | Niedrigster bis höchster Wochenwert der acht Wochen davor, ab vier Wochen mit Daten |
| Vor einem Jahr | 52 Wochen zurück, damit dieselben Wochentage verglichen werden |
| Laufende Woche | Ohne den heutigen Tag, die Vergleichswochen enden am selben Wochentag |
| Auffälliger Tag | Mindestens drei Streuungen vom Median der 28 Tage davor. Die Streuung ist der mittlere Abstand vom Median mal 1,4826, damit ein einzelner Ausreißer sie nicht vergrößert |
| Stärke eines Zusammenhangs | Rangkorrelation nach Spearman, ab 0,2 schwach, ab 0,4 mittel, ab 0,6 stark |
| Treffer | Auswahl nach Benjamini und Hochberg (1995) mit 5 % |

Verglichen werden Abweichungen vom Durchschnitt der 14 Tage davor und danach. Sonst hingen zwei Werte schon deshalb zusammen, weil sich beide mit der Jahreszeit ändern. Aufeinanderfolgende Tage ähneln sich trotzdem, deshalb sind die 5 % eine Näherung.

Die Suche prüft nur eine feste Liste sinnvoller Paare. Bei allen Messreihen gegen alle stünden oben Paare, die dasselbe zweimal messen, zum Beispiel Schritte und Distanz. Schlaf und Erholung stehen am Tag des Aufwachens, deshalb wirkt Aktivität dort erst auf den nächsten Tag. Training zählt an Tagen ohne Training als 0.

## Mehrere Konten

Jedes Konto hat einen Ordner mit eigener Datenbank, eigenem Token oder Schlüssel und eigenem Zeitplan. So lässt sich ein Konto einzeln sichern, weitergeben oder löschen, und keine Abfrage kann Konten vermischen.

Bei der ersten Anmeldung merkt sich das Konto die Kennung bei Google oder Garmin. Eine spätere Anmeldung mit einer anderen Person lehnt die Anwendung ab.

Umbenennen und Löschen darf nur der Verwalter. Vor dem Löschen hält die Anwendung den Abruf des Kontos an.

## Zugänge

`AccountAccess` entscheidet an einer Stelle, wer welches Konto sieht. Alle Endpunkte unter `/api/accounts/{accountId}` bekommen ihr Konto von dort. Ein fremdes Konto beantwortet die Anwendung wie ein unbekanntes.

Passwörter liegen als PBKDF2-Hash in `account.json`. Ändert sich ein Passwort, enden alle Sitzungen, die damit begonnen haben. Ohne `Collector:Password` gibt es keine Anmeldung und Zugriff nur über localhost.

## Takt der Daten

Wie fein die Werte je Quelle sind, steht in [takte.md](takte.md). Die Datenbank speichert den gemessenen Takt je Messreihe und Tag in `v_daily.cadence_seconds`.

## Datentypen in Beta

Diese Datentypen gibt es bei Google nur in `v4beta`. Google kann Aufbau und Werte ändern. Die Oberfläche kennzeichnet sie mit „Beta“.

| Datentyp | Inhalt |
|---|---|
| `speed` | Geschwindigkeit |
| `step-cadence` | Schrittfrequenz |
| `stride-length` | Schrittlänge |
| `running-vertical-oscillation` | Vertikale Bewegung beim Laufen |
| `heart-rate-notification` | Pulswarnungen |
| `mindfulness-session` | Achtsamkeit |
| `skin-temperature-sensors` | Hauttemperatur |

## SQLite oder Zeitreihendatenbank

SQLite reicht. Messung mit 60 Tagen Puls im Sekundentakt (5,2 Mio. Werte) auf einem Windows-Notebook:

| Vorgang | Ergebnis |
|---|---|
| Dateigröße | 93 MB, hochgerechnet 570 MB je Jahr |
| Schreiben | 15 s, also 0,25 s je Tag |
| Diagramm über 1, 7 und 30 Tage | höchstens 2 ms |
| Diagramm über 60 Tage | unter 1 ms |

Diagramme lesen je nach Zeitraum aus drei Tabellen: `sample` mit allen Werten, `five_minutes` mit Abschnitten von 5 Minuten und ab 45 Tagen `daily` mit Tageswerten. Ohne `five_minutes` brauchte das Diagramm über 30 Tage 900 ms.

Das Tagesmittel entsteht aus den Mitteln der Fünf-Minuten-Abschnitte, jeder Abschnitt zählt gleich. Aus den Einzelwerten läge der Puls an Trainingstagen zu hoch, weil die Uhr beim Training häufiger misst. Ältere Datenbanken rechnet eine Migration beim ersten Start um. Der Ruhepuls kommt fertig von der Quelle und ist nicht betroffen.

`ChartData` baut auf `IHealthQueries` auf und rechnet alles, was ein Diagramm außer den Punkten braucht. Die Oberfläche zeichnet nur.

| Endpunkt | Liefert |
|---|---|
| `/series` | Punkte, Takt der Balken (Tag, Woche, Monat), Kennzahlen, Verlaufslinie, längste Lücke, über die die Linie verbindet |
| `/stack` | Mehrere Messreihen je Tag, Woche oder Monat für gestapelte Balken. Trainings zählen als Summe, alles andere als Tagesdurchschnitt |
| `/year` | Tageswerte eines Jahres und die Grenzen der Farbstufen |
| `/cycle` | Vorhersage, Statistik und bisherige Zyklen mit Temperaturen |

### Kompression

Gemessen mit einem Jahr Puls im Sekundentakt (31,5 Mio. erfundene Werte). Verglichen sind eine Zeile je Wert wie heute und ein mit Deflate komprimierter Block je Stunde.

| | Zeilen | Blöcke |
|---|---|---|
| Dateigröße | 554 MB | 41 MB |
| Schreiben | 38 s | 24 s |
| Einzelwerte eines Tages lesen | 21 ms | 2 ms |
| Einzelwerte von 30 Tagen lesen | 563 ms | 57 ms |

Blöcke sind kleiner und schneller. Sie kosten Lesbarkeit: `v_sample` könnte die Werte nicht mehr zeigen, SQL-Werkzeuge sähen nur Binärdaten. Diagramme ab einem Tag ändern sich kaum, weil sie `five_minutes` und `daily` lesen. Die Anwendung bleibt deshalb vorerst bei Zeilen.

### Wartung

Es gibt keinen Wartungsjob, weil er nichts beschleunigt. Gemessen mit einem Jahr erfundener Daten:

| | vorher | nach `VACUUM` |
|---|---|---|
| Dateigröße | 159 MB | 139 MB |
| Abfragezeiten | | unverändert |
| Dauer | | 3,2 s |

Die Tabellen sind schon nach Messreihe und Zeit sortiert (`WITHOUT ROWID`), und `daily` entsteht beim Schreiben. Monatswerte fasst eine Abfrage aus 30 Tageswerten zusammen, eine eigene Tabelle spart nichts Messbares. `PRAGMA optimize` hatte keine Wirkung.

Die Seite „Datenbank“ empfiehlt das Aufräumen erst, wenn es mindestens 20 % und 20 MB freigibt. Den Gewinn misst sie mit `VACUUM INTO` in eine temporäre Kopie. Schneller ginge es mit `dbstat`, aber das fehlt in der mitgelieferten SQLite-Bibliothek.

### Sicherung

`AccountBackup` kopiert die Datenbank mit `VACUUM INTO`. Das geht im laufenden Betrieb und ergibt eine aufgeräumte Datei ohne WAL. Der Collector sieht bei jedem Abruf nach, ob eine Kopie fällig ist. Eine leere Datenbank sichert er nicht von selbst, sonst verdrängte sie ältere Kopien. Je Tag gibt es eine Datei, damit mehrere Sicherungen von Hand nicht alle älteren verdrängen. Zugangsdaten fehlen in der Kopie absichtlich.

### Eine Datei je Jahr

Bringt nichts. Ein Tag aus einer Datei mit 60 Tagen braucht 17,6 ms, aus einer Datei mit 365 Tagen 17,4 ms, weil der Index den Tag direkt findet. Mehrere Dateien machten Diagramme über den Jahreswechsel, Sicherung und Schemaänderungen aufwendiger.

Eine Zeitreihendatenbank wie TimescaleDB oder InfluxDB wäre ein zusätzlicher Dienst mit eigenem Backup und eigenen Updates. Sie lohnt sich bei vielen gleichzeitigen Nutzern oder Abfragen über Milliarden Werte. Der Port `IHealthArchive` erlaubt einen späteren Wechsel.

## Zeiten

Gespeichert ist die Ortszeit in Sekunden plus Abstand zu UTC. „Schlaf am Dienstag“ bleibt damit auch nach einer Reise richtig. In der Nacht der Zeitumstellung im Herbst überlagern sich Werte zweier Stunden im Diagramm, die UTC-Zeit in `v_sample` bleibt eindeutig.

## Sicherheit

| Gefahr | Schutz |
|---|---|
| Fremde im Netz | Ohne Passwort antwortet die Anwendung nur über localhost. Der Container braucht immer ein Passwort |
| Mitbenutzer sehen fremde Daten | Eigener Zugang je Konto, geprüft an einer Stelle und mit Tests für jeden Endpunkt |
| Passwort raten | Höchstens 10 Versuche in 5 Minuten, für alle zusammen |
| Fremde Webseite im selben Browser | `AllowedHosts` gegen DNS-Rebinding, Prüfung der Herkunft bei Änderungen, `SameSite`-Cookies, strenge Content Security Policy |
| Gestohlenes Handy | Die Android-App hat keine Zugangsdaten und kein Recht auf Internetzugriff. Das Passwort der Datei speichert sie nicht. Die exportierte Datei liegt im Download-Ordner, bis du sie löschst, deshalb besser mit Passwort exportieren |
| Gestohlener Anmeldecode | PKCE und ein an den Browser gebundener `state` |
| Kopierter Datenordner | Tokens sind verschlüsselt, unter Windows gebunden an das Benutzerkonto (DPAPI). Im Container liegt der Schlüssel in einem eigenen Volume |
| Andere Benutzer am Rechner | Dateirechte nur für das eigene Konto |
| Manipulierte Pakete | Lockfiles, NuGet-Audit, feste Action-Commits, Dependabot |
| Unsicherer eigener Code | CodeQL für C#, Kotlin, JavaScript und die Workflows, OWASP ZAP |
| Zugangsdaten im Repo | `.gitignore` und gitleaks in der CI |

Nicht abgedeckt: Schadsoftware unter deinem eigenen Benutzerkonto und ein gestohlenes Gerät ohne Festplattenverschlüsselung. Gegen Letzteres hilft BitLocker oder LUKS.

## Tests

- `Classical`: echte Objekte, geprüft wird das Ergebnis. Für Abruf-Regeln, Übersetzung der Antworten und SQLite mit echter Datei.
- `London`: Ports als Mocks (NSubstitute), geprüft wird das Zusammenspiel. Für Reihenfolge und Fehlerbehandlung im Abruf.
- `Architecture`: erlaubte Abhängigkeiten.
- `Web`: die ganze Anwendung über HTTP, nur Google und Garmin sind nachgestellt.
- `android/src/test`: Lesen der Datei, Übersetzung in Einträge für Health Connect und Ablauf des Imports.

Mocks gibt es nur für die eigenen Ports, nicht für SQLite oder `HttpClient`.

### CodeQL

`codeql.yml` sucht bei jedem Push auf `main`, bei Pull Requests und montags nach Sicherheitslücken im eigenen Code. Funde stehen auf GitHub unter „Security“, „Code scanning“ und sind nur mit Schreibrecht am Repo sichtbar. Für öffentliche Repos ist das kostenlos. Das „Default setup“ von GitHub muss ausgeschaltet bleiben, sonst lehnt GitHub die Ergebnisse dieses Workflows ab.

`src/Web/wwwroot/vendor` ist ausgenommen. Dort liegt uPlot 1.6.32 unverändert. CodeQL meldete darin `assign()` als mögliche „prototype pollution“. Die Funktion führt nur Einstellungen des Diagramms zusammen, und deren Schlüssel stehen fest in `charts.js`. Messwerte und Texte aus der Datenbank kommen dort nicht an. Dependabot kennt die Datei nicht, neue Versionen von uPlot und ihre Sicherheitshinweise muss deshalb jemand von Hand prüfen.

### Wöchentliche Prüfungen

Der Workflow `weekly.yml` läuft montags und lässt sich unter „Actions“ von Hand starten. Die Berichte liegen 30 Tage als Artefakt am Lauf.

- OWASP ZAP greift die Anwendung im Demo-Modus an und läuft zusätzlich bei jedem Pull Request. Ab Risiko „Medium“ schlägt der Lauf fehl. Ausnahmen stehen mit Begründung in `.github/zap.yaml`.
- Stryker.NET ändert den Code an vielen Stellen und prüft, ob dann ein Test fehlschlägt. Das ist nur ein Bericht ohne Schwelle, weil Stryker die hier benutzte Microsoft.Testing.Platform bisher nur als Vorschau unterstützt.
- `dotnet-lts` legt ein Issue an, sobald es eine neuere LTS-Version von .NET gibt. Dependabot hebt Pakete und Images nicht über die Hauptversion von .NET hinaus an.

Lokal starten:

```powershell
dotnet tool restore
cd tests/Tests
dotnet stryker --project HealthDataCollector.Core.csproj --test-case-filter "FullyQualifiedName!~.Web."
```

## Release

`release.yml` baut das Programm für Windows samt .NET, startet es aus dem gepackten ZIP und baut das Docker-Image für x64 und ARM64.

1. Version in `Directory.Build.props` setzen und in `CHANGELOG.md` einen Abschnitt `## <Version>` schreiben. Ein Push auf `main` baut dann alles zur Probe.
2. Den Tag `v<Version>` pushen. Passt er nicht zur Version oder fehlt der Abschnitt, bricht der Workflow ab. Sonst entsteht auf GitHub ein Entwurf mit ZIP und `compose.yaml`, den nur Leute mit Schreibrecht sehen.
3. Entwurf prüfen und „Publish release“ drücken. Erst danach lädt der Workflow das Image nach `ghcr.io/c-key/health-data-collector` hoch.
4. Nur beim ersten Mal: Das neue Paket ist zunächst privat. In den Einstellungen des Pakets auf „Public“ stellen.

Das Windows-Programm und das Image enthalten .NET. Nach einem Sicherheitsupdate von .NET braucht es deshalb eine neue Version des Collectors, auch ohne Änderung am Code. Gebaut wird mit der neuesten Version, die `global.json` erlaubt.
