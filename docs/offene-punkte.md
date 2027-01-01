# Offene Punkte

Stand: 1. Januar 2027

## Zu entscheiden

1. **Google-Projekt auf „Testing“ oder „In production“?** Bei „Testing“ musst du jedes Konto alle 7 Tage neu verbinden. „In production“ ohne Prüfung durch Google erlaubt bis zu 100 Nutzer und zeigt eine Warnung.
2. **Zugriff auf das NAS** per SSH-Tunnel oder per HTTPS mit eigener Domain? Beide Wege beschreibt die README.
3. **Garmin als zweite Quelle?** Seit Oktober 2026 gibt es die Garmin Connect Personal API für Privatpersonen, siehe unten.

## Noch zu prüfen

1. **Abruf gegen die echte Google-API.** Dafür braucht es ein Cloud-Projekt mit Client-ID. Feldnamen und Filter folgen der Google-Dokumentation, Abweichungen zeigt die Tabelle „Stand der Datentypen“ in der Oberfläche.
2. **Scope `nutrition.readonly`.** Er steht in der Dokumentation, aber nicht in der maschinenlesbaren Beschreibung der API. Lehnt Google ihn ab, hilft `Google:ExcludedScopes`.
3. **Takt der Daten.** Google nennt 1 Sekunde für den Puls, andere Quellen nennen 5 Sekunden. Die Spalte „Takt“ unter „Stand der Datentypen“ zeigt es nach dem ersten Abruf.
4. **Dauer des ersten Abrufs.** Drei Jahre Puls im Sekundentakt sind etwa 10.000 Anfragen. Bei 1 Sekunde je Anfrage dauert das rund 3 Stunden. Ein Abbruch ist unschädlich, der nächste Lauf macht weiter.
5. **Datentypen in Beta.** Google kann sie ändern, Liste in [architektur.md](architektur.md#datentypen-in-beta).
6. **Zoom mit zwei Fingern auf einem echten Handy.** Getestet nur mit nachgestellten Berührungen im Browser.
7. **Windows-Aufgabenplanung und ein echtes NAS.** Nicht getestet. Das Image baut für die Architektur des Rechners, auf dem es gebaut wird.

## Bekannte Grenzen

- Ändert Google Werte, die älter als 7 Tage sind, bemerkt der Abruf das nicht (`Collector:LateDataDays`, höchstens 30).
- Während die Historie lädt, holt das Konto keine neuen Tage. Das passiert im Lauf danach.
- Ein vergessenes Passwort eines Kontos kann nur der Verwalter neu setzen.
- Konten lassen sich in der Oberfläche anlegen und trennen, aber nicht umbenennen oder löschen.
- Ohne HTTPS gehen Passwort und Daten im Netz unverschlüsselt über die Leitung.

## Garmin

Die Garmin Connect Personal API liefert Aktivitäten und Gesundheitsdaten der eigenen Person als JSON. Den Schlüssel erstellt jede Person selbst in Garmin Connect, er gilt 30 Tage bis ein Jahr und darf nicht geteilt werden.

Dafür nötig: ein Projekt `src/Garmin` mit `IHealthSource`, `IRecordReader` und einem Katalog der Datentypen, die Auswahl der Quelle beim Anlegen eines Kontos und ein verschlüsselter Speicher für den Schlüssel. Datenbank und Diagramme bleiben gleich. Offen sind die Grenzen für Anfragen und wie weit die Daten zurückreichen.

## Vorschläge für Erweiterungen

Nach Nutzen sortiert:

1. Import aus Google Takeout, für Daten aus der Zeit vor `HistoryStart` ohne Tausende Anfragen
2. Automatisches Backup je Konto mit `VACUUM INTO`
3. Wochenbericht und Zusammenhänge, z. B. Schlafdauer gegen Ruhepuls
4. Konten vergleichen, im selben Diagramm
5. Home Assistant über MQTT
6. Export als Parquet für DuckDB oder Python
7. MCP-Server mit Leserechten, damit ein KI-Assistent die Daten lokal abfragen kann
8. GPS-Strecken auf einer Karte. Kartenkacheln kämen von einem fremden Server, das müsste abschaltbar sein
9. Garmin als Quelle, danach z. B. Withings
10. Verschlüsselte Datenbank mit SQLCipher
11. Webhooks von Google statt stündlicher Abfrage. Dafür muss der Rechner aus dem Internet erreichbar sein
