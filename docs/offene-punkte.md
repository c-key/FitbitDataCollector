# Offene Punkte

Stand: 2. Januar 2027

## Bis V1

Alles für das Release ist vorbereitet, die [Schritte](architektur.md#release) fehlen noch. Vorgeschlagen ist, vorher diese Punkte mit echten Daten zu prüfen:

- Google: Anmeldung, Abruf, EKG (Punkte 1 bis 3 unten)
- Garmin: Werte, Uhrzeiten und GPS-Strecken im Vergleich mit der App
- Import: je eine echte Datei aus openScale, MediLog und Periodical

Danach den Absatz „Noch nicht mit echten Daten geprüft“ in `CHANGELOG.md` und den Absatz „Stand“ in `README.md` anpassen. Nach dem Veröffentlichen die beiden Hinweise „noch nicht veröffentlicht“ aus der `README.md` nehmen. Die Android-App kommt erst mit einem festen Signaturschlüssel ins Release.

## Noch zu prüfen

1. **Abruf gegen die echte Google-API.** Garmin ist mit einem echten Konto bestätigt, Google noch nicht. Dafür braucht es ein [Cloud-Projekt](../README.md#google-einrichten) im Status „In production“. Bleibt die Anmeldung dort länger als 7 Tage bestehen? Feldnamen und Filter folgen der Google-Dokumentation, Abweichungen zeigt die Tabelle „Stand der Datentypen“ in der Oberfläche.
2. **EKG von Google.** Stimmen Uhrzeit, Einordnung, Puls und Kurve mit der Fitbit-App überein? Erscheinen Hinweise auf unregelmäßigen Herzrhythmus mit dem richtigen Zeitraum? Zu prüfen ist auch, ob ein Ausdruck in Originalgröße auf A4 quer den Maßstab trifft (ein großes Kästchen misst 5 mm).
3. **Scope `nutrition.readonly`.** Er steht in der Dokumentation, aber nicht in der maschinenlesbaren Beschreibung der API. Lehnt Google ihn ab, hilft `Google:ExcludedScopes`.
4. **Takt der Daten.** Google nennt 1 Sekunde für den Puls, andere Quellen nennen 5 Sekunden. Die Spalte „Takt“ unter „Stand der Datentypen“ zeigt es nach dem ersten Abruf.
5. **Dauer des ersten Abrufs.** Drei Jahre Puls im Sekundentakt sind etwa 10.000 Anfragen. Bei 1 Sekunde je Anfrage dauert das rund 3 Stunden. Ein Abbruch ist unschädlich, der nächste Lauf macht weiter.
6. **Datentypen in Beta.** Google kann sie ändern, Liste in [architektur.md](architektur.md#datentypen-in-beta).
7. **Zoom mit zwei Fingern auf einem echten Handy.** Getestet nur mit nachgestellten Berührungen im Browser.
8. **Windows-Aufgabenplanung und ein echtes NAS.** Nicht getestet. Das Image baut für die Architektur des Rechners, auf dem es gebaut wird.

## Bekannte Grenzen

- Ändert die Quelle Werte, die älter als 7 Tage sind, bemerkt der Abruf das nicht von selbst (`Collector:LateDataDays`, höchstens 30). Dann hilft „Zeitraum neu laden“ unter „Stand der Datentypen“.
- Ein vergessenes Passwort eines Kontos kann nur der Verwalter neu setzen.
- Ohne HTTPS gehen Passwort und Daten im Netz unverschlüsselt über die Leitung.

## Garmin

Der Abruf läuft mit einem echten Konto. „Felder prüfen“ fand am 1. Januar 2027 nur bei Schlaf, VO2max und Fitnessalter unbekannte Felder. Der Ablauf der Anmeldung folgt dem [offiziellen Python-Client](https://github.com/garmin/connect-personal-api-python). Noch zu prüfen:

- Stimmen Werte und Uhrzeiten mit der Garmin-App überein? Schritte, Schlafdauer, HRV und Ruhepuls passen. Die Pulsspitze des Tages liest der Collector seit dem 2. Januar 2027, der Vergleich steht aus.
- Stehen automatisch erkannte Aktivitäten in den Ereignissen zu Body Battery? Die Beschreibung der API legt es nahe, bestätigt ist es nicht.
- Kommen Zyklusdaten richtig an? Das geprüfte Konto hat keine.
- Wie viele Anfragen erlaubt Garmin? Öffentlich steht dazu nichts, und Garmin darf die Grenze jederzeit ändern. Ein [Entwickler hat gemessen](https://github.com/ryanbr/noop/issues/2924), dass 300 Anfragen im Abstand von 0,3 Sekunden ohne Drosselung durchgehen. Diesen Abstand hält der Collector ein. Meldet Garmin ein Limit, [pausiert er](architektur.md#limits-der-quellen). Mit einem echten Limit ist das nicht geprüft.
- Kommen die GPS-Strecken richtig an? Garmin liefert sie als FIT-Datei im ZIP. Der Leser dafür ist selbst geschrieben und nur mit nachgebauten Dateien getestet.

Was der Collector bewusst nicht abruft, steht in [messreihen.md](messreihen.md#nicht-abgerufen). Die zeitliche Abfolge der Schlafphasen gibt die API nicht heraus, nur die Summen.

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

## Nach V1

In dieser Reihenfolge:

1. **Verschlüsselte Datenbank mit SQLCipher**, je Konto wählbar. Zu klären: Wer hält den Schlüssel? Liegt er auf dem Rechner, läuft der Abruf von selbst weiter, schützt aber nicht vor jemandem mit Zugriff auf das Benutzerkonto. Gibt ihn der Nutzer ein, ruht der Abruf nach jedem Neustart bis zur Eingabe. Ein vergessenes Passwort bedeutet dann verlorene Daten.
2. **Eigener Sammeldienst mit Webhooks von Google.** Ein Programm ohne Oberfläche, das nur sammelt und wenig Speicher und Rechenzeit braucht. Für Webhooks muss es aus dem Internet erreichbar sein. Den Plan dafür machen wir noch. Darin zu klären: wo der Dienst läuft, wie er erreichbar wird, ohne die Oberfläche zu öffnen, und wie er sich die Datenbank mit ihr teilt.
3. **iOS.** Apple Health funktioniert wie Health Connect: Eine App auf dem iPhone schreibt über HealthKit. Ob die Daten in iCloud landen, entscheidet der Nutzer mit dem Schalter „Health“ in den iCloud-Einstellungen. Zum Bauen braucht es einen Mac mit Xcode. Zu klären ist, ob ein kostenloses Entwicklerkonto für HealthKit reicht.
4. **MCP-Server mit Leserechten**, damit ein KI-Assistent die Daten lokal abfragen kann.

Danach vielleicht: Konten im selben Diagramm vergleichen. Home Assistant über MQTT kommt vorerst nicht, vielleicht in V4.

## Vorschläge für Erweiterungen

1. Karte unter den GPS-Strecken, aus einer lokalen Datei und abschaltbar. Die Form der Strecke mit Höhe und Puls zeigt der Collector schon.
2. Import aus Google Takeout, für Daten aus der Zeit vor `HistoryStart` ohne Tausende Anfragen

Zur lokalen Karte: [Protomaps](https://docs.protomaps.com/basemaps/downloads) bietet die Welt als eine Datei mit etwa 120 GB an, aus der sich eine Region ausschneiden lässt. Deutschland hat laut einer [Berechnung aus einem anderen Projekt](https://github.com/ZsomborRajki/OpenHikes/issues/1482) etwa 5,3 GB, mit einer Zoomstufe weniger 2,6 GB. Ein Umkreis um den Wohnort ist viel kleiner. Den Ausschnitt lädt der Nutzer einmal herunter, der Anbieter erfährt dabei nur die Region und keine Strecke. Die Daten stammen von OpenStreetMap, die Karte muss das nennen.

Vorerst nicht: weitere Quellen wie Withings.
