# Offene Punkte

Stand: 1. Januar 2027

## Zu entscheiden

1. **Name des Repos.** „Fitbit“ ist eine Marke von Google. Soll der Name bleiben?
2. **Google-Projekt auf „Testing“ oder „In production“?** Bei „Testing“ musst du jedes Konto alle 7 Tage neu verbinden. „In production“ ohne Prüfung durch Google erlaubt bis zu 100 Nutzer und zeigt eine Warnung.
3. **Wie weit zurück?** Standard ist ein Jahr (`Collector:HistoryStart`), gleich für alle Konten.
4. **Zugriff auf das NAS** per SSH-Tunnel oder per HTTPS mit eigener Domain?
5. **Sollen andere Personen eigene Zugänge bekommen?** Jetzt sieht jeder mit dem Passwort alle Konten.

## Noch zu prüfen

1. **Abruf gegen die echte Google-API.** Dafür braucht es ein Cloud-Projekt mit Client-ID. Feldnamen und Filter folgen der Google-Dokumentation, Abweichungen zeigt die Tabelle „Stand der Datentypen“ in der Oberfläche.
2. **Scope `nutrition.readonly`.** Er steht in der Dokumentation, aber nicht in der maschinenlesbaren Beschreibung der API. Lehnt Google ihn ab, hilft `Google:ExcludedScopes`.
3. **Datentypen aus `v4beta`** (Geschwindigkeit, Schrittfrequenz, Schrittlänge, vertikale Bewegung, Pulswarnungen, Achtsamkeit, Hauttemperatur-Sensoren). Google kann sie ändern.
4. **CI auf GitHub.** Alle Schritte liefen lokal, der Workflow selbst noch nicht.
5. **Windows-Aufgabenplanung und ein echtes NAS.** Nicht getestet. Das Image baut für die Architektur des Rechners, auf dem es gebaut wird.

## Bekannte Grenzen

- Ändert Google Werte, die älter als 7 Tage sind, bemerkt der Abruf das nicht (`Collector:LateDataDays`, höchstens 30).
- Zoomen durch Ziehen geht nur mit der Maus. Am Handy gibt es die Knöpfe + und −.
- Konten lassen sich in der Oberfläche anlegen und trennen, aber nicht umbenennen oder löschen.
- Ohne HTTPS gehen Passwort und Daten im Netz unverschlüsselt über die Leitung.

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
9. Zoom mit zwei Fingern
10. Weitere Quellen als Adapter, z. B. Garmin oder Withings
11. Verschlüsselte Datenbank mit SQLCipher
12. Webhooks von Google statt stündlicher Abfrage. Dafür muss der Rechner aus dem Internet erreichbar sein
