# Offene Punkte

Stand: 2. Januar 2027

## Zu entscheiden

1. **Google-Projekt auf „Testing“ oder „In production“?** Bei „Testing“ musst du jedes Konto alle 7 Tage neu verbinden. „In production“ ohne Prüfung durch Google erlaubt bis zu 100 Nutzer und zeigt eine Warnung.
2. **Zugriff auf das NAS** per SSH-Tunnel oder per HTTPS mit eigener Domain? Beide Wege beschreibt die README.
3. **Messwerte komprimieren?** Ein Jahr Puls im Sekundentakt schrumpft von 554 auf 41 MB, dafür zeigen SQL-Werkzeuge die Einzelwerte nicht mehr an. Messwerte und Abwägung stehen in [architektur.md](architektur.md#kompression). Empfehlung: erst den echten Takt prüfen. Liefert Google nur alle 5 Sekunden einen Wert, sind es rund 110 MB im Jahr.

## Noch zu prüfen

1. **Abruf gegen die echte Google-API.** Dafür braucht es ein Cloud-Projekt mit Client-ID. Feldnamen und Filter folgen der Google-Dokumentation, Abweichungen zeigt die Tabelle „Stand der Datentypen“ in der Oberfläche.
2. **Scope `nutrition.readonly`.** Er steht in der Dokumentation, aber nicht in der maschinenlesbaren Beschreibung der API. Lehnt Google ihn ab, hilft `Google:ExcludedScopes`.
3. **Takt der Daten.** Google nennt 1 Sekunde für den Puls, andere Quellen nennen 5 Sekunden. Die Spalte „Takt“ unter „Stand der Datentypen“ zeigt es nach dem ersten Abruf.
4. **Dauer des ersten Abrufs.** Drei Jahre Puls im Sekundentakt sind etwa 10.000 Anfragen. Bei 1 Sekunde je Anfrage dauert das rund 3 Stunden. Ein Abbruch ist unschädlich, der nächste Lauf macht weiter.
5. **Datentypen in Beta.** Google kann sie ändern, Liste in [architektur.md](architektur.md#datentypen-in-beta).
6. **Zoom mit zwei Fingern auf einem echten Handy.** Getestet nur mit nachgestellten Berührungen im Browser.
7. **Windows-Aufgabenplanung und ein echtes NAS.** Nicht getestet. Das Image baut für die Architektur des Rechners, auf dem es gebaut wird.

## Bekannte Grenzen

- Ändert die Quelle Werte, die älter als 7 Tage sind, bemerkt der Abruf das nicht (`Collector:LateDataDays`, höchstens 30).
- Während die Historie lädt, holt das Konto keine neuen Tage. Das passiert im Lauf danach.
- Ein vergessenes Passwort eines Kontos kann nur der Verwalter neu setzen.
- Konten lassen sich in der Oberfläche anlegen und trennen, aber nicht umbenennen oder löschen.
- Ohne HTTPS gehen Passwort und Daten im Netz unverschlüsselt über die Leitung.

## Garmin

Der Abruf ist eingebaut. Garmin ist erreichbar und lehnt einen erfundenen Schlüssel mit einer verständlichen Meldung ab, der Ablauf der Anmeldung folgt dem [offiziellen Python-Client](https://github.com/garmin/connect-personal-api-python). Zu prüfen mit einem echten Schlüssel:

- Stimmen Feldnamen und Zeiten? Abweichungen zeigt „Stand der Datentypen“.
- Schickt Garmin Felder, die in der Beschreibung fehlen? Auf der Seite „Datenbank“ listet „Felder prüfen“ sie auf, ohne Werte. Die bekannten Namen stehen in `src/Garmin/garmin-fields.txt`.
- Was antwortet Garmin auf die Frage nach Zyklusdaten, wenn ein Konto keine hat? Eine leere Antwort und 404 gelten als „keine Daten“, alles andere steht als Fehler in „Stand der Datentypen“.
- Wie viele Anfragen erlaubt Garmin? Öffentlich steht dazu nichts, und Garmin darf die Grenze jederzeit ändern. Ein [Entwickler hat gemessen](https://github.com/ryanbr/noop/issues/2924), dass 300 Anfragen im Abstand von 0,3 Sekunden ohne Drosselung durchgehen. Diesen Abstand hält der Collector ein. Meldet Garmin ein Limit, [pausiert er](architektur.md#limits-der-quellen). Mit einem echten Limit ist das nicht geprüft.

Was der Collector bewusst nicht abruft, steht in [messreihen.md](messreihen.md#nicht-abgerufen). Strecken liefert Garmin als FIT-Datei im ZIP. Die zeitliche Abfolge der Schlafphasen gibt die API nicht heraus, nur die Summen.

## Import

Die Leser folgen dem Quellcode der Apps und sind mit nachgebauten Dateien getestet. Zu prüfen mit echten Exporten:

- Erkennt der Import jede Datei, und stimmen Anzahl und Zeitraum in der Meldung?
- Öffnet er eine mit Passwort gesicherte ZIP-Datei aus MediLog?
- openScale 3: Erkennt der Import Pfund und Stones, und stimmen die übrigen Einheiten? Das CSV nennt keine.
- Clue und Flo: Der Aufbau der Dateien ist nur aus dem Quellcode von Mensinator bekannt.
- Passt die Vorhersage zu dem, was die App selbst anzeigt?
- BMI-Werte der IOTF für Kinder: Aus der Originalarbeit bestätigt ist nur die Zeile für Jungen von 2 Jahren, der Rest stammt aus openScale.

Bekannte Grenzen:

- Die Vorhersage braucht einen abgeschlossenen Zyklus und einen Beginn in den letzten 99 Tagen. Nach einer langen Pause setzt sie erst mit dem nächsten vollständigen Zyklus wieder ein.
- Ogino rechnet mit 14 Tagen nach dem Eisprung, auch wenn du für den Eisprung eine andere Zahl einstellst.
- Größe und Alter gelten für das ganze Diagramm. Bei Kindern sind ältere Werte deshalb falsch eingeordnet.
- Ein Konto gehört zu einer Person. Importe verschiedener Personen brauchen verschiedene Konten.

## Android-App

Die App steht in [android](../android/README.md). Zu prüfen auf einem echten Handy:

- Auswahl der Datei, Freigabe in Health Connect und ein Import über mehrere Jahre.
- Ob Health Connect alte Daten annimmt. Eine Altersgrenze für das Schreiben steht nicht in der Dokumentation.
- Wie lange der Import dauert.
- Ob die Android-Sicherung Health Connect einschließt.
- Fester Signaturschlüssel, damit Updates ohne Deinstallation gehen. Den Schlüssel müsstest du selbst anlegen und als GitHub-Secret hinterlegen.

## Später ersetzen

- SharpZipLib schreibt das verschlüsselte ZIP, weil .NET 10 das nicht kann. Sobald eine LTS-Version von .NET es kann, entfällt das Paket.

## Nach V1: iOS

Apple Health funktioniert gleich: Eine App auf dem iPhone schreibt über HealthKit. Ob die Daten in iCloud landen, entscheidet der Nutzer mit dem Schalter „Health“ in den iCloud-Einstellungen. Zum Bauen braucht es einen Mac mit Xcode. Zu klären ist, ob ein kostenloses Entwicklerkonto für HealthKit reicht.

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
9. Weitere Quellen, z. B. Withings
10. Verschlüsselte Datenbank mit SQLCipher
11. Webhooks von Google statt stündlicher Abfrage. Dafür muss der Rechner aus dem Internet erreichbar sein
