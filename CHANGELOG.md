<div align="center">

<b>Deutsch</b> &nbsp;·&nbsp; <a href="CHANGELOG.en.md">English</a>

# Änderungen

[README](README.md)

</div>

## 1.4.1

- 3 Fehlerbehebungen, keine neuen Funktionen
- Klipper: Ein nach einem Stromausfall fortgesetzter Druck steht nur noch einmal im Verlauf
- Warteschlange: Wurde ein Druck doch abgebrochen, kommt seine Datei aus dem Archiv zurück

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-3.svg" alt="3 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | Klipper: Ein nach einem Stromausfall fortgesetzter Druck steht nur noch einmal im Verlauf, auch wenn das Programm ihn nur beim Aufheizen gesehen hat |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Stellt sich ein Druck nachträglich als abgebrochen heraus, kommt seine Datei aus dem Archiv zurück in die Warteschlange |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Spulenfenster: Die Spulenbilder der Marken-Kacheln liegen nicht mehr über dem Fenster, und zwischen Kaufdatum und Shop steht wieder ein Leerzeichen |

</details>

## 1.4.0

- Bambu Lab „Nur mitlesen“: Status, Fächer und Verbrauch im Programm, während Bambu Handy und die Cloud weiterlaufen, ohne LAN-Modus und Entwicklermodus
- „Im Netz suchen“ findet Bambu-Lab-Drucker im Heimnetz und trägt IP-Adresse und Seriennummer ein
- Klipper: Drucke, die liefen, während der PC aus war, kommen aus dem Verlauf des Druckers nach; abgebucht wird erst nach deiner Bestätigung
- Testdrucke markieren: Sie zählen nicht in der Erfolgsquote, ihr Filament und ihre Kosten schon
- Verlauf und Statistik nach Drucker filtern
- Wartungsverlauf: Jede erledigte Aufgabe bleibt mit Datum, Druckstunden und Notiz stehen

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-3.svg" alt="3 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Klipper: War das Druckende nach einer Lücke nur geraten, berichtigt es der Verlauf des Druckers, und falsch Gebuchtes kommt auf die Spule zurück |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Das Ergebnis eines Verbindungstests erscheint nur noch bei der Adresse, die getestet wurde |
| <picture><img src="https://img.shields.io/badge/Wartung-F97316?style=flat-square" alt="Wartung"></picture> | Ein Druck, dessen Ende erst nach „Erledigt“ bemerkt wird, zählt nicht mehr gegen die frische Wartung |

</details>

## 1.3.1

- 18 Fehlerbehebungen, keine neuen Funktionen
- Klipper: Ein pausierter Druck zählt nicht mehr als zwei Drucke, der Verbrauch stimmt wieder
- Drucker ohne AMS: Passt das Material der eingelegten Spule nicht zum Druck, wird nachgefragt statt falsch gebucht
- Sicherung einspielen: Gelöschte Druckpläne kommen nicht zurück, Fotos und Druckbilder bleiben noch 14 Tage liegen
- Abbrechen und Objekte überspringen treffen nur den Druck, für den gefragt wurde; bei Klipper steht da, wenn Pause oder Abbrechen den Drucker nicht erreicht

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-18.svg" alt="18 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Klipper: Ein pausierter Druck bleibt ein Druck, statt danach als zweiter zu zählen und zu viel Filament abzuziehen |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Drucker ohne AMS: Passt das Material der eingelegten Spule nicht zum Druck, fragt das Programm nach, statt still abzubuchen |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | G-Code mehrfarbiger Drucke zeigt den Verbrauch auch dann, wenn die letzten Filamente nicht benutzt werden |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Klipper und PrusaLink: Ein Druck gilt als fertig, auch wenn das Ende am Display schon bestätigt wurde |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Dateien ohne Verbrauchsangabe werden während des Drucks nur noch einmal vom Drucker geladen |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Klipper: Ist der Drucker nicht erreichbar, melden Pause und Abbrechen das, statt Erfolg zu zeigen |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Abbrechen und Objekte überspringen treffen nur den Druck, für den gefragt wurde, auch auf dem Handy |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Weniger Plätze oder ein anderes Drucksystem eingestellt: Spulen auf weggefallenen Plätzen gelten nicht länger als eingelegt |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Wartungsvorschlag für das Trockenmittel im AMS nur noch bei Bambu Lab |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Zugangsdaten gehen nur an den eingerichteten Drucker, auch wenn er auf eine andere Adresse verweist |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | War der PC am Ende eines Drucks aus, fragt das Programm nach, ob er fertig wurde, auch wenn zuletzt keine Restzeit mehr angezeigt wurde |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Im Editor gewogen und derselbe Wert: ein noch offener Druck wird danach nicht mehr doppelt abgezogen |
| <picture><img src="https://img.shields.io/badge/Sicherung-64748B?style=flat-square" alt="Sicherung"></picture> | Eine eingespielte Sicherung bringt keine gelöschten Druckpläne zurück und startet nichts auf eine belegte Platte |
| <picture><img src="https://img.shields.io/badge/Sicherung-64748B?style=flat-square" alt="Sicherung"></picture> | Nach dem Einspielen einer Sicherung oder bei unlesbaren Daten bleiben Fotos und Druckbilder 14 Tage liegen |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ist ein Pfad zu lang für den Papierkorb, sagt das Programm genau das |
| <picture><img src="https://img.shields.io/badge/Handy--Seite-14B8A6?style=flat-square" alt="Handy-Seite"></picture> | Kamerabilder auf dem Handy werden nicht mehr unnötig doppelt abgerufen |
| <picture><img src="https://img.shields.io/badge/Kamera-EC4899?style=flat-square" alt="Kamera"></picture> | PrusaLink: Ein kurzer Aussetzer beendet das Livebild nicht mehr |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Symbol im Infobereich: „nicht bereit“, „beschäftigt“ und „abgebrochen“ statt immer „bereit“ |

</details>

## 1.3.0

- Weitere Drucker: neben allen Bambu-Lab-Modellen jetzt auch Klipper (Voron, Creality K1 und K2, Qidi, Sovol, Elegoo Neptune 4 und andere), Prusa über PrusaLink und Drucker mit OctoPrint, mit Status, Dateien, Druckstart, Kamera und Verbrauch
- Drucker verbinden: Hersteller und Modell wählen, das Programm zeigt dazu die passenden Felder und Schritte
- Spulenplätze für Drucker ohne AMS: Spule einmal zuordnen, dann bucht jeder Druck von ihr ab
- G-Code von PrusaSlicer, Cura und anderen, auch `.bgcode`: Druckzeit und Filament werden gelesen, dazu das Vorschaubild, wenn die Datei eines enthält
- Farbschema „Warm“: ein zweites helles Design in Leinen und Braun, auch für Menü und Hinweise
- AMS-Einheiten heißen wie das Gerät, zum Beispiel AMS Lite, AMS 2 Pro oder AMS HT
- 1 Fehlerbehebung

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-1.svg" alt="1 Fehlerbehebung – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Darstellung-8B5CF6?style=flat-square" alt="Darstellung"></picture> | Im hellen Farbschema sind Warnungen, Erfolgs- und Fehlertexte, Nebentexte und Schrift in der Akzentfarbe gut lesbar, Regler haben keine schwarze Spur mehr |

</details>

## 1.2.0

- Inventur: Spulen je Ort oder im ganzen Bestand abhaken und auf Wunsch gleich wiegen, am PC oder am Handy; am Ende siehst du, was fehlt oder abweicht
- Spulen am Handy: Etikett scannen, dann wiegen, umräumen oder als leer eintragen
- Druckertest: prüft Verbindung, Befehle, AMS, Düsen, Speicher und Kamera der Reihe nach, mit Bericht ohne Zugangsdaten und auf Wunsch einem Mitschnitt der Druckermeldungen während eines ganzen Drucks
- Druckstart: schlägt die angebrochene Spule vor, die für den Druck gerade noch reicht
- Warteschlange: zeigt, welches Filament vor welchem Druck einzulegen ist, und sortiert auf Wunsch so um, dass du seltener wechselst
- Fehldrucke: Grund festhalten; die Statistik zeigt, bei welcher Sorte, Marke oder Düse er sich häuft
- Preisverlauf: Einkaufsliste und Spule zeigen, ob ein Preis im Vergleich zu deinen bisherigen Einkäufen gut ist
- 2 Fehlerbehebungen

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-2.svg" alt="2 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Drucker mit zwei Düsen: K-Werte für links und rechts überschreiben sich nicht mehr, sobald der Drucker die Seite meldet |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Steckt im AMS eine Spule mit unbekanntem Filament, bleibt nicht mehr die vorige Spule eingetragen |

</details>

## 1.1.0

- Marken: Favoriten stehen immer oben, das Markenfeld zeigt alle Marken und legt mit „Hersteller anlegen“ gleich eine neue an
- Leere Refill-Spulen: eigener Reiter im Bestand, je Marke gezählt; leer gewordene Spulen zählen von selbst mit, ein neues Refill nimmt eine wieder weg
- Düsen haben einen eigenen Platz in der Seitenleiste, die Downloads stehen in der Ordnerliste der Druckdateien
- Stromausfall: Ein fortgesetzter Druck bleibt ein Druck; war der Drucker zwischendurch aus, fragt das Programm, ob der Druck fertig wurde
- Warteschlange: Geschickte Pläne lassen sich entfernen, bei wartenden steht der Grund dabei
- ffmpeg kommt nur noch in einer geprüften Fassung mit fester Prüfsumme
- 47 Fehlerbehebungen

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-47.svg" alt="47 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | „Lieber wiegen“ ohne Eingabe verändert die Restmenge nicht mehr |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Von Refill zurück auf „Mit Spule“ gilt wieder das Leergewicht von vorher |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Materialien mit längerem Namen (z. B. PETG-CF Pro) bekommen die richtigen Temperaturen |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Geleertes Waagenfeld setzt den Rest nicht auf 0 |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Genullte Waage und zu kleines Nettogewicht verfälschen keine Mengen mehr |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Gelöschte Trocknung holt das Datum davor zurück |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Kommt die Druckdatei genau beim Druckende an, wird nicht gebucht und zusätzlich nachgefragt |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Ein pausierter Druck, der bei ausgeschaltetem PC am Drucker abgebrochen wurde, gilt nicht mehr als fertig |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Ist der gedruckte Anteil unbekannt, fragt das Programm nach, statt still 0 g zu buchen |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Ein neuer Druck übernimmt nicht mehr Fortschritt und Restzeit des vorigen (P1 und A1) |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Kohle- und Glasfaser gelten als verschiedene Materialien, Stützmaterial bekommt zuerst sein eigenes Fach |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Von Hand gewähltes Fach bleibt stehen, Fehldruck zählt nur die gedruckte Zeit |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Nach einem Stromausfall fortgesetzter Druck bleibt ein Druck und wird nicht doppelt gebucht |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Geplanter Druck übersteht das Programmende beim Hochladen und den Programmstart |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Geratenes Fach wird nicht mehr von selbst gebucht, K-Wert von Hand bleibt |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Vom Speicher gestartete Drucke ohne Namen werden erkannt |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Ausfallzeit zählt nicht als Druckzeit, Spulentausch während des Ausfalls fällt auf |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | War der Drucker zwischendurch aus, fragt das Programm, ob der Druck fertig wurde |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Ein schlafendes NAS hält beim Druckstart die Druckermeldungen nicht mehr auf |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | War dieselbe Datei schon einmal fertig, gilt ein abgelehnter geplanter Druck nicht mehr als gestartet |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Startet gerade ein anderer Druck, wartet der geplante, statt zu scheitern |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Aufräumen der Warteschlange auf einem NAS hält die Meldungen des Druckers nicht mehr auf |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Stützmaterial wird nicht mit normalem verwechselt, schnelles Umsortieren überholt sich nicht |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Geschickte Pläne lassen sich entfernen, bei wartenden steht der Grund |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Einfügelinie stimmt auch beim Ziehen nach unten, Zeilen brechen im kleinen Fenster sauber um |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Schnelles Tippen in der Suche startet nicht mehr für jeden Buchstaben einen vollen Durchlauf |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Abgebrochenes Kopieren lässt keine halbe Datei stehen |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Derselbe Ordner über zwei Pfade gilt nicht als doppelt, Liste stimmt nach der Rückkehr des NAS |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Aufnahmen und Zeitraffer bleiben beim Verschieben verknüpft |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Beim Verschieben auf ein anderes Laufwerk geht das Original erst weg, wenn alles kopiert ist |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | Download-Ordner auf dem NAS aktualisiert sich nach der Rückkehr |
| <picture><img src="https://img.shields.io/badge/Kamera-EC4899?style=flat-square" alt="Kamera"></picture> | Eine stumme Kamera wird gemeldet statt ewig zu warten |
| <picture><img src="https://img.shields.io/badge/Aufnahme-EC4899?style=flat-square" alt="Aufnahme"></picture> | Aufnahmen eines nicht mehr vorhandenen Druckers werden aufgeräumt |
| <picture><img src="https://img.shields.io/badge/Statistik-10B981?style=flat-square" alt="Statistik"></picture> | Laufende Datei steht nicht mehr doppelt im Zeitplan, Rückbuchungen verfälschen den Verbrauch nicht |
| <picture><img src="https://img.shields.io/badge/Wartung-F97316?style=flat-square" alt="Wartung"></picture> | Gelöschte Drucke behalten ihre Betriebsstunden |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Nach dem Schließen eines Fensters über einem anderen wirkt Esc auch im Fenster darunter |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Umschalt+Klick verliert die Markierung nicht mehr, wenn die erste Zeile ausgeblendet ist |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Esc und Tab wirken in jedem Dialog, Dialoge bleiben bei einem Fehler offen |
| <picture><img src="https://img.shields.io/badge/Einstellungen-64748B?style=flat-square" alt="Einstellungen"></picture> | „Mit Windows starten“ zeigt, wenn es im Task-Manager abgeschaltet ist |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | ffmpeg: verständliche Meldung ohne Verbindung, kein falscher Zustand während des Ladens |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | ffmpeg kommt nur noch in einer freigegebenen Fassung mit fester Prüfsumme |
| <picture><img src="https://img.shields.io/badge/Sicherung-64748B?style=flat-square" alt="Sicherung"></picture> | „Jetzt sichern“ nach einem wiederhergestellten Stand sichert die guten Daten statt der kaputten Datei |
| <picture><img src="https://img.shields.io/badge/Sicherung-64748B?style=flat-square" alt="Sicherung"></picture> | „Jetzt sichern“ meldet jetzt, wenn die Daten gerade nicht gespeichert werden konnten |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Zahlen mit drei Nachkommastellen im englischen CSV-Export werden beim Einlesen nicht mehr zu Tausendern |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Hinweis, wenn das Speichern dauerhaft scheitert |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Fehlt WebView2, beendet sich das Programm wirklich, statt unsichtbar weiterzulaufen |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Abgestürzte Anzeige bietet den Neustart an |

</details>

## 1.0.1

- 71 Fehlerbehebungen, keine neuen Funktionen
- Verbrauch: Die Spule kommt jetzt vom Drucker statt nach Farbe geraten; bei einem Spulenwechsel oder einer nicht lesbaren Druckdatei wird nachgefragt statt falsch gebucht
- Spulen: Gewogene Reste, Leergewichte und leere Mehrwegspulen stimmen auch nach Buchen, Duplizieren und Refill
- Dateien: Löschen, Verschieben und Markieren treffen nur, was gerade zu sehen ist
- „Als neue Spule anlegen“ an einem AMS-Fach funktioniert und ordnet die Spule gleich zu

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-71.svg" alt="71 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Die Verbrauchsliste eines Drucks wird mehrmals vom Drucker geholt, auch nach einem Neustart des Programms |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Eine Buchung zurücknehmen verändert den Rest nicht mehr, wenn die Spule danach gewogen wurde |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Wird ein Druck erst gebucht, nachdem die Spule gewogen wurde, bleibt der gewogene Rest stehen |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Selbst gewählte AMS-Fächer gelten auch dann, wenn die Datei erst vom Drucker geholt werden muss |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Bei Drucken aus Bambu Studio kommt die Spule aus der Meldung des Druckers statt aus der ähnlichsten Farbe |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Ist die gedruckte Datei nicht lesbar, wird nachgefragt statt die Menge einer gleichnamigen Datei zu buchen |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | „1.000“ beim Buchen von Hand sind tausend Gramm, nicht eins |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Kommt die gedruckte Datei erst nach dem Druckende, zeigt ein offenes Buchungsfenster die richtigen Mengen |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | War der PC beim Druckbeginn im Ruhezustand, wird bei einem Spulenwechsel nachgefragt statt auf die falsche Spule zu buchen |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Startet am Drucker eine andere Datei, während die Verbindung weg war, bekommt der laufende Druck nicht mehr deren Ergebnis und Fehlermeldung |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Wird eine leere Spule im selben Fach ersetzt, fragt das Programm nach, wie viel von welcher Spule kam |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Scheitert ein Druck, während der PC schläft, wird nach der Menge gefragt statt mit altem Stand gebucht |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Die Zuordnung zu einem leer gemeldeten Fach bleibt bestehen, bis der Drucker die neuen Angaben meldet |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Eine neu zugeordnete Spule übernimmt nicht mehr den K-Wert der vorigen |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Entnommene Spulen werden auch mit neuerer Drucker-Firmware erkannt, das Fach zeigt nicht mehr die alte Spule |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Bei zwei Düsen zeigt die App das Fach der Düse, die gerade druckt |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | „Als neue Spule anlegen“ am AMS-Fach funktioniert und ordnet die Spule gleich dem Fach zu |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Fächer für 2,85-mm-Spulen am H3C werden richtig erkannt |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Mehrere gleiche Spulen auf einmal übernehmen den eingetragenen Rest, Ort und die Daten |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Nach dem Leeren von „Geöffnet am“ meldet sich die Trocken-Erinnerung wieder |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Ein von Hand angelegtes volles Refill nimmt eine leere Mehrwegspule, die Zahl der leeren Spulen stimmt danach |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Entf und die Aktionen der Auswahl treffen nur noch Spulen, die gerade zu sehen sind |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | „Mit Spule“ statt Refill gibt die abgezogene leere Mehrwegspule wieder zurück |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Wiegen im Bearbeiten-Fenster gilt als gewogen: ein später gebuchter Druck wird nicht noch einmal abgezogen |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | „Lieber wiegen“ ohne eingegebenes Gewicht zählt nicht mehr als Wägung |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Das Standard-Leergewicht wird nicht mehr als Gewicht der Marke gemerkt |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Beim Anlegen einer Spule geht die Restmenge mit, wenn du die Füllmenge änderst |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Ein Refill behält das Gewicht der Mehrwegspule, auch wenn du danach ein Filament aus der Liste wählst |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Leere Mehrwegspulen zählen beim Duplizieren, Löschen und Zurückholen richtig |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Etiketten passen auf Etikettendrucker und zeigen die Filamentfarbe |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Aus Excel gespeicherte Tabellen behalten beim Einlesen Umlaute und Kaufdatum |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Der gewogene Rest bleibt, wenn danach ein anderes Filament aus der Liste gewählt wird |
| <picture><img src="https://img.shields.io/badge/Einkaufsliste-F59E0B?style=flat-square" alt="Einkaufsliste"></picture> | „Gekauft“ nimmt das Leergewicht der Marke oder dein Standardgewicht statt immer 250 g |
| <picture><img src="https://img.shields.io/badge/Einkaufsliste-F59E0B?style=flat-square" alt="Einkaufsliste"></picture> | Eine Marke umbenennen gilt auch für die Einkaufsliste und die leeren Spulen |
| <picture><img src="https://img.shields.io/badge/Einkaufsliste-F59E0B?style=flat-square" alt="Einkaufsliste"></picture> | Mehrfarbige Filamente mit gleicher erster Farbe bleiben getrennte Einträge |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Titel und Designer von 3MF-Dateien werden zuverlässig gelesen |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Löschen, Verschieben und Ziehen treffen nach einer Suche nur noch die sichtbaren markierten Dateien, auch unter Downloads |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Löschen bei ausgeschaltetem NAS bricht ab, statt nur Projekt, Schlagwörter und Notiz zu entfernen |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Bricht das Kopieren eines Ordners ab, bleibt keine halbe Kopie liegen |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Aufnahme- und Zeitraffer-Ordner lassen sich nicht mehr versehentlich umbenennen oder löschen |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ordner mit schreibgeschützten Dateien lassen sich ganz auf ein anderes Laufwerk verschieben |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Nach „Gedruckt“ mit Archivieren schließt das Seitenfenster, Notizen gehen nicht mehr verloren |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ein Klick auf einen Ordner beendet Suche und Filter und zeigt den Ordner |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Suchtreffer bleiben sichtbar, auch wenn der zuletzt geöffnete Ordner nicht erreichbar ist |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Nach einer Suche zeigt der Ordner den aktuellen Inhalt |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Große Ordner in die Warteschlange ziehen friert das Fenster nicht mehr ein |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Die Warnung „fehlt Material“ berücksichtigt, dass sich mehrere Drucke auf mehrere Spulen verteilen |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Dateien mit mehreren Platten bleiben nach der ersten Platte in der Warteschlange |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Ein gelöschter Verlaufseintrag hebt den Schutz „Platte ist noch belegt“ nicht mehr auf |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Wird der Drucker während des Hochladens belegt, wartet der geplante Druck weiter, statt zu starten oder zu scheitern |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | „Geplanter Druck wartet“ wird auch gemeldet, wenn vorher schon ein anderer Fehler auftrat |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | Am Drucker stornierte Aufträge stehen als „abgebrochen“ im Verlauf, nicht als „fehlgeschlagen“ |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | Ließ sich die Druckdatei nicht vom Drucker laden, kann der Verbrauch trotzdem gebucht werden |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | Der CSV-Knopf erscheint nur noch bei den Drucken, die er exportiert |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | Drucke ohne lesbare Druckdatei stehen auf der Startseite, bis ihr Verbrauch gebucht ist |
| <picture><img src="https://img.shields.io/badge/Handy--Seite-14B8A6?style=flat-square" alt="Handy-Seite"></picture> | Der Update-Hinweis aufs Handy kommt auch, wenn er am PC ausgeschaltet ist |
| <picture><img src="https://img.shields.io/badge/Handy--Seite-14B8A6?style=flat-square" alt="Handy-Seite"></picture> | Die Handy-Seite zeigt „bereitet vor“, während der Drucker die Datei aufbereitet |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | Ein abgebrochenes Herunterfahren tauscht das Programm nicht mehr im laufenden Betrieb aus |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | Nach dem Wechsel auf „Nur Hinweis“ oder „Aus“ wird ein schon geladenes Update nicht mehr installiert |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | Der Hinweis auf ein Update kommt einmal je Version, nicht bei jedem Start |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Hinweise zu Wartung, knappen Spulen und Updates gehen in der Ruhezeit nicht mehr verloren, sie kommen danach |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Der Start mit Windows funktioniert wieder, nachdem die EXE verschoben und einmal geöffnet wurde |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Das Menü im Infobereich funktioniert nach Alt+F4 weiter |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Der Infobereich zeigt „bereitet vor“, während der Drucker aufheizt |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Der Infobereich zeigt gleich „Kein Drucker eingerichtet“, wenn der letzte Drucker gelöscht ist |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Esc in der Befehlssuche schließt nur noch die Suche |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Umschalt+Klick markiert in sortierten Tabellen genau die sichtbaren Zeilen dazwischen |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Tastenkürzel wechseln nicht mehr die Seite, solange ein Fenster offen ist |
| <picture><img src="https://img.shields.io/badge/Sicherung-64748B?style=flat-square" alt="Sicherung"></picture> | Die Einstellungen sagen jetzt, dass die Sicherungsdatei Zugangscodes, PIN und Tokens enthält |
| <picture><img src="https://img.shields.io/badge/Sicherung-64748B?style=flat-square" alt="Sicherung"></picture> | Eine Sicherung mit anderer Sprache stellt die Oberfläche gleich um |
| <picture><img src="https://img.shields.io/badge/Wartung-F97316?style=flat-square" alt="Wartung"></picture> | Fällige Wartung wird stündlich geprüft, nicht nur beim Start und nach einem Druck |

</details>

## 1.0.0

- Videoaufnahme während des Drucks in voller Kameraqualität, mit Grenze nach Tagen und Größe; dazu Fotos nach der ersten Schicht und am Druckende und der Zeitraffer vom Drucker
- Fehlermeldungen des Druckers (HMS) als verständlicher Text auf Deutsch und Englisch
- Handy-Seite im Heimnetz mit Druckstatus, Kamerabild und AMS, mit PIN geschützt, auch über Tailscale erreichbar
- Hinweise aufs Handy über ntfy oder Telegram: Druck fertig oder fast fertig, Fehler, Spule knapp
- Geplante Drucke: eine Datei zu einer Uhrzeit starten, mit Prüfung, ob die Platte frei ist
- Einkaufsliste mit Shop, Preis, Menge und Wichtigkeit; Refill oder Spule auf einen Blick, leere Mehrwegspulen werden mitgezählt
- K-Wert je Spule, Prognose, wann eine Sorte leer ist, und Kosten je Datei und Druck
- Düse gegen die Datei prüfen, bevor ein Druck startet; einzelne Objekte während des Drucks überspringen
- Projekte und Schlagwörter für Druckdateien, doppelte Dateien am Inhalt erkennen, Sicherung zusätzlich in einen eigenen Ordner
- Befehlssuche mit Strg + K, Fortschritt in der Taskleiste und Hinweis „Teil kann runter“, sobald das Bett abgekühlt ist
- Oberfläche auch auf Englisch, Abschnitt „Über“ mit Link zu GitHub

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-214.svg" alt="214 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Eine leere Spule, die aus dem Archiv zurückgeholt wird, gilt wieder als leer |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Speichern im Spulen-Editor behält, was das Programm inzwischen geändert hat (Ort, Zustand, K-Wert) |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | PLA-CF gilt nicht mehr als PLA, PETG nicht als PET, PCTG nicht als PC |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Doppelklick beim Trocknen oder Wiegen trägt nur einmal ein |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | PET-GF gilt nicht mehr als PETG, die automatische Fachwahl unterscheidet Fasermaterial |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | PPA-CF und PPS-CF bekommen im AMS ihre eigenen Temperaturen statt der von PP; Richtwerte für weitere Fasermaterialien |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Duplizierte Spulen übernehmen den Ort „AMS“ nicht |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Neue Spule aus einem AMS-Fach: Netto und Rest passen zusammen |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Bambu-Studio-Profil für PA6-CF, PPA-CF, PCTG erbt das passende Grundprofil statt PLA |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Die AMS-Restmenge zieht den Verbrauch nicht mehr doppelt ab: sie gilt nur noch bei „Nicht buchen“ und ist standardmäßig aus |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Auswahl aus der Filament-Liste beim Bearbeiten setzt die Restmenge nicht mehr auf voll |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Wiegen mit Tara 0 speichert, was angezeigt wird |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Spulen-Editor meldet geleerte Zahlenfelder, statt mit einem JSON-Fehler zu scheitern |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Kommazahlen in Temperatur-, Wartungs- und Dauerfeldern führen nicht mehr zu einem Fehler |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | „Wird knapp“-Meldung und Spulenliste nutzen dieselbe Grenze |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Spulen mit Nachkommastelle in Restmenge oder Leergewicht lassen sich wieder speichern |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Leergewichte je Marke gelten unabhängig von Groß- und Kleinschreibung |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | K-Wert und Warnschwelle nehmen jeden Wert an |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Esc und Rücktaste springen nicht hinter offenem Fenster oder Menü zurück |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Doppelklick auf Duplizieren legt nur eine Kopie an |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | CSV-Export und -Import behalten, ob eine Spule ein Refill ist |
| <picture><img src="https://img.shields.io/badge/Einkaufsliste-F59E0B?style=flat-square" alt="Einkaufsliste"></picture> | Nachkauf übernimmt Temperaturen nur vom selben Filament und nie den Lagerort „AMS“ |
| <picture><img src="https://img.shields.io/badge/Einkaufsliste-F59E0B?style=flat-square" alt="Einkaufsliste"></picture> | Gleiches Filament neu eingetragen: Notiz, Wichtigkeit, Shop und Artikelnummer bleiben erhalten |
| <picture><img src="https://img.shields.io/badge/Einkaufsliste-F59E0B?style=flat-square" alt="Einkaufsliste"></picture> | Leere Spule aufheben zählt nur einmal, löst die AMS-Zuordnung und kehrt zur richtigen Mehrwegspule zurück |
| <picture><img src="https://img.shields.io/badge/Einkaufsliste-F59E0B?style=flat-square" alt="Einkaufsliste"></picture> | Ein Refill verfälscht nicht mehr das gelernte Spulengewicht seiner Marke |
| <picture><img src="https://img.shields.io/badge/Einkaufsliste-F59E0B?style=flat-square" alt="Einkaufsliste"></picture> | Leere Zahlenfelder, Doppelklicks und schnelle Mengen-Klicks führen nicht mehr zu Fehlern oder doppelten Einträgen |
| <picture><img src="https://img.shields.io/badge/Einkaufsliste-F59E0B?style=flat-square" alt="Einkaufsliste"></picture> | Namen leerer Spulen erscheinen in der eingestellten Sprache, „1 leere Mehrwegspule“ in der Einzahl |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Nach dem Ändern eines Druckers entstehen keine doppelten Drucke und Buchungen mehr |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Im Druckdialog springt die eigene Fachwahl nicht mehr zurück |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Wird ein Drucker während des Drucks entfernt, bleibt der Druck nicht ewig „läuft“ |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Die Materialprüfung rechnet ab, was andere Farben schon von derselben Spule brauchen |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Nach einer Verbindungslücke kein Geisterdruck mehr, und ein neu gestarteter gleicher Druck zählt extra |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Druckdauer zählt die Zeit ohne Verbindung nicht mehr mit (Wartung, Düsenstunden) |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Start aus der App nur bei freiem Drucker, ein gescheiterter Start bleibt nicht vorgemerkt |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Eben ins AMS geschickte Spule bleibt zugeordnet |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Nach dem PC-Ruhezustand stimmt die Druckdauer, ein in der Lücke fertig gewordener Druck gilt als fertig |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Fortschritt beim Hochladen auf den Drucker springt nicht mehr zurück |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Ein Druck, den das Programm erst mittendrin sieht, beginnt zur richtigen Zeit (Dauer und Wartungsstunden stimmen) |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Ein Druck, der bei ausgeschaltetem PC fertig wurde, gilt als fertig, mit richtigem Ende und voller Buchung |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Ein Stopp am Drucker zählt als abgebrochen, nicht als Fehldruck |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Ein ausgeschalteter Drucker macht aus einem Abbruch kein „fertig“ mehr, das Programm fragt nach |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Ein erst pausiert gesehener Druck bekommt einen geschätzten Beginn |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Die Fachzuordnung eines Starts aus dem Programm geht bei Teilmeldungen nicht mehr verloren |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | „Teil kann runter“ entfällt beim nächsten Druck, spät erkannte Druckenden zählen für „zur Startzeit belegt“ |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Seriennummer in Kleinbuchstaben verbindet jetzt auch |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | „Anzeigen“ nach einem Kamerafoto öffnet den Fotoordner |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Doppelklick auf „In die Warteschlange laden“ lädt nur einmal |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Geplanter Druck wartet bei einem Netzfehler beim Hochladen auf den nächsten Versuch |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Geplanter Druck gilt erst als gestartet, wenn der Drucker ihn meldet, und nennt den echten Grund, wenn er nicht startet |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Geplanter Druck zeigt „an den Drucker geschickt“ und wird auch nach Neustart oder Schlaf richtig als gestartet erkannt |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Abgelehnte Uploads (Drucker voll, keine Karte) melden sich sofort |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Ein geplanter Druck startet nicht, wenn seit dem Planen ein Druck fertig geworden ist und das Teil noch auf der Platte liegen kann |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Ist der Drucker beim Start nicht verbunden, versucht es der Plan später erneut; ohne Bestätigung bleibt er „geschickt“ |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Ein abgebrochener Plan wird nicht mehr gestartet, auch wenn gerade ein anderer Plan hochlädt |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | „Nicht gestartet“ wird erst entschieden, wenn der Drucker wieder meldet; ein später Start übernimmt Platte und Fächer des Plans |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Wartezeiten und Druckdauer stimmen auch über die Zeitumstellung |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Wartende Pläne bieten „Platte ist frei“, wenn seit dem Planen ein Druck fertig wurde |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Drucke, die liefen, während die App nicht zusah, stehen im Verlauf und halten geplante Drucke auf |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | „Platte ist frei“ bleibt bis 30 Minuten nach der Startzeit wählbar |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Bricht die Verbindung nach dem Senden ab, wartet der Plan auf die Bestätigung |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Nach dem Aufwachen startet kein Plan, bevor die Drucker gemeldet haben |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Bestätigung am Drucker-Bildschirm erst nach langer Zeit bestätigt den Plan trotzdem |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Ein geplanter Druck wartet direkt nach dem Programmstart, bis ein ohne die App gedrucktes Teil erkannt ist, statt darauf zu drucken |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Wartet ein geplanter Start auf die Bestätigung am Drucker, startet kein anderer Plan auf demselben Drucker |
| <picture><img src="https://img.shields.io/badge/Zeitplan-14B8A6?style=flat-square" alt="Zeitplan"></picture> | Ein geplanter Druck, der hinter einem anderen wartenden Start nicht anlief, nennt diesen Grund |
| <picture><img src="https://img.shields.io/badge/Aufnahme-EC4899?style=flat-square" alt="Aufnahme"></picture> | Die Größengrenze löscht keine früheren Teile des gerade fertigen Drucks mehr |
| <picture><img src="https://img.shields.io/badge/Aufnahme-EC4899?style=flat-square" alt="Aufnahme"></picture> | Bei nicht erreichbarem Aufnahmeordner bleibt der Eintrag stehen, die Datei wird später aufgeräumt |
| <picture><img src="https://img.shields.io/badge/Aufnahme-EC4899?style=flat-square" alt="Aufnahme"></picture> | Einträge alter oder gelöschter Aufnahmeordner verschwinden wieder |
| <picture><img src="https://img.shields.io/badge/Aufnahme-EC4899?style=flat-square" alt="Aufnahme"></picture> | Aufräumen und Löschen entfernen nur eigene Aufnahmen, nie einen fremden Pfad aus einer Sicherung |
| <picture><img src="https://img.shields.io/badge/Aufnahme-EC4899?style=flat-square" alt="Aufnahme"></picture> | Laufende Aufnahmen enden mit einer Meldung, bevor weniger als 5 GB frei sind |
| <picture><img src="https://img.shields.io/badge/Aufnahme-EC4899?style=flat-square" alt="Aufnahme"></picture> | Kurze Kamera-Aussetzer verbrauchen keine Aufnahme-Teile mehr, die Aufnahme setzt später wieder ein |
| <picture><img src="https://img.shields.io/badge/Aufnahme-EC4899?style=flat-square" alt="Aufnahme"></picture> | Eine von Hand beendete Aufnahme startet nach einem Programmneustart nicht wieder |
| <picture><img src="https://img.shields.io/badge/Aufnahme-EC4899?style=flat-square" alt="Aufnahme"></picture> | Liefert die Kamera dauerhaft kein Bild, endet die Aufnahme nach 5 Versuchen mit dem Grund |
| <picture><img src="https://img.shields.io/badge/Kamera-EC4899?style=flat-square" alt="Kamera"></picture> | Kamera schnell ein- und ausschalten lässt keinen unsichtbaren Strom mehr weiterlaufen |
| <picture><img src="https://img.shields.io/badge/Kamera-EC4899?style=flat-square" alt="Kamera"></picture> | Die Kamera von P1 und A1 friert bei einem WLAN-Aussetzer nicht mehr still ein |
| <picture><img src="https://img.shields.io/badge/Kamera-EC4899?style=flat-square" alt="Kamera"></picture> | Beenden startet die Live-Kamera nicht mehr neu |
| <picture><img src="https://img.shields.io/badge/Kamera-EC4899?style=flat-square" alt="Kamera"></picture> | Kamerabild (H2/H3C/X1) friert nach dem Ruhezustand nicht mehr ein |
| <picture><img src="https://img.shields.io/badge/Kamera-EC4899?style=flat-square" alt="Kamera"></picture> | ffmpeg wird automatisch nur aus geschützten Ordnern genommen (keine fremde Datei aus C:\ffmpeg oder dem Suchpfad) |
| <picture><img src="https://img.shields.io/badge/Kamera-EC4899?style=flat-square" alt="Kamera"></picture> | Die Liveansicht endet, wenn das Fenster in den Infobereich geht |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Dateilisten brechen nicht mehr ab, wenn eine archivierte Datei außerhalb gelöscht und neu gedruckt wurde |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Einen Ordner in sich selbst zu kopieren läuft nicht mehr endlos |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Eine 3MF mit ungültigen Zahlen („nan“) bricht die Listen und das Speichern nicht mehr |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Die eingerichteten Ordner für Warteschlange, Archiv und Downloads lassen sich nicht mehr versehentlich umbenennen, verschieben oder löschen |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Bibliothek auf einem NAS bremst den Start nicht mehr, die Ordnerüberwachung startet nach einem Aussetzer neu |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Archivieren legt keine neue Kopie des Vorschaubilds mehr an |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Eine Datei, die einmal nicht lesbar war (z. B. noch beim Kopieren), bleibt nicht mehr „nicht geslict“ |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Bei Dateien mit mehreren Platten zeigen Übersicht und Dateien Zeit und Gewicht der gedruckten Platte |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Gitternetz und Farbwechsel in der 3D-Ansicht wirken wieder |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Löschen auf einem NAS fragt nach, denn dort gibt es keinen Papierkorb |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ordner lassen sich zwischen Laufwerken verschieben |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ein kurzer Lesefehler (Datei noch offen) bleibt nicht dauerhaft „nicht geslict“ |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Notiz im Datei-Fenster geht beim Archivieren, Einreihen oder Umbenennen nicht verloren |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Verschieben-Auswahl zeigt immer den gewählten Ordner |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Weniger Last auf dem NAS: Dateiindex und Downloads prüfen nur noch, was sich geändert hat |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ein Druck aus Bambu Studio wird der Datei in der Warteschlange zugeordnet, nicht einer alten Kopie im Archiv |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ist das NAS aus, bleibt die Reihenfolge der Warteschlange erhalten |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | G-Code von Bambu zeigt die Gesamtdruckzeit |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Neuer Download-Ordner zeigt sofort die richtigen Dateien |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Die Ablegefläche verschwindet nach dem Ablegen von Dateien |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Alte Vorschaubilder werden aufgeräumt, Fotos als kleine Vorschau gespeichert |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Die Suche findet auch die neuesten Dateien, wenn es viele Treffer gibt |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Warteschlange und Archiv in der Bibliothek werden nur einmal durchsucht (schneller auf dem NAS) |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Kopieren, Verschieben und Marke speichern lassen sich nicht doppelt auslösen |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Downloads zeigen Zeit und Gewicht der ersten Platte wie überall sonst |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Nach dem Druck wird nicht archiviert, solange ein geplanter Druck dieselbe Datei braucht |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ausgeschaltetes NAS bremst Beenden, Projekte und Schlagwörter nicht mehr |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Die Suche findet nicht mehr jede Datei, wenn das Wort im Bibliotheksordner steht |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | G-Code mit JPG- oder PNG-Vorschau bekommt ein Vorschaubild |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Beim Wechsel der Datei landen Notiz und Stern nicht mehr auf der falschen Datei |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ein kurzer Lesefehler auf dem NAS meldet nicht mehr „nicht geslict“ |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Liegt das Archiv im Warteschlangenordner, erscheinen gedruckte Dateien nicht mehr in der Warteschlange |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ordner mit vielen Unterordnern öffnen sich auf dem NAS deutlich schneller |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Bei aktivem Typfilter verschwinden gelöschte und verschobene Dateien gleich aus der Liste |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ein später Ladefehler der vorigen Datei verdeckt die Details der neuen nicht mehr |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Bibliothek direkt auf einem Laufwerk (Z:\) benennt beim Verschieben nichts mehr um |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Warteschlange und Downloads zeigen „gerade nicht lesbar“ statt „nicht geslict“ |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Verschieben über Laufwerke meldet, wenn das Original stehen blieb |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ordnerauswahl friert bei ausgeschaltetem NAS nicht mehr ein |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Löschen auf USB-Stick oder SD-Karte warnt, dass es dort keinen Papierkorb gibt |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Eine präparierte 3MF hängt die 3D-Vorschau nicht mehr |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Bleibt beim Verschieben das Original liegen, bleibt alles wie vorher; automatisches Archivieren meldet Fehlschläge |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Umbenennen einer Datei im Download-Ordner meldet keinen neuen Download |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Dateidetails und Druckdialog zeigen „nicht lesbar“, wenn das NAS schläft |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Entf in einer Auswahlliste löscht keine Dateien mehr |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Präparierte 3MF-Dateien hängen die 3D-Vorschau nicht mehr |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Schreibgeschützte Dateien lassen sich über Laufwerke verschieben, ohne liegengebliebene Kopien |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Fällt ein NAS aus, wird die Überwachung alle 5 Minuten neu versucht |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Löschen fragt nach, bevor etwas endgültig gelöscht wird, weil es nicht in den Papierkorb passt |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Verschieben über Laufwerke verliert die Datei nicht mehr, wenn das NAS beim Löschen einen Fehler meldet |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ein eigener Download-Ordner auf NAS oder USB, der beim Start fehlt, wird nach 5 Minuten neu versucht |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Verschieben über Laufwerke meldet, wenn das Original auf einem nicht erreichbaren NAS liegt, statt „verschoben“ |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ablegen in der Such- oder Projektansicht verschiebt nichts mehr in den verdeckten Ordner |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Aus dem Explorer abgelegte Dateien werden immer kopiert, das Original bleibt |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Tastenkürzel greifen nicht bei offener Spulen-Schublade, Suche im Projekt zeigt die Trefferzahl |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Einstellungen speichern setzt die Reihenfolge der Warteschlange nicht mehr zurück |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Geplante Drucke sind auch bei leerer Warteschlange zu sehen |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | In die Warteschlange kommen nur Modelldateien, keine Ordner oder ZIPs |
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Ein Ordner auf der Warteschlange legt alle Modelle darin hinein |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | Liegt der Downloads-Ordner in der Bibliothek, werden neue Dateien trotzdem gemeldet |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | Seltener Absturz beim Erkennen neuer Downloads behoben |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | Doppelklick auf „Warteschlange“ legt eine Datei nur einmal ab |
| <picture><img src="https://img.shields.io/badge/D%C3%BCsen-F97316?style=flat-square" alt="Düsen"></picture> | Messing, Kupfer und englisch eingetragene Düsen werden bei CF/GF gewarnt |
| <picture><img src="https://img.shields.io/badge/D%C3%BCsen-F97316?style=flat-square" alt="Düsen"></picture> | Durchmesserfilter bleibt nach dem Löschen nicht mehr hängen |
| <picture><img src="https://img.shields.io/badge/D%C3%BCsen-F97316?style=flat-square" alt="Düsen"></picture> | Neue Düse: leeres Stundenfeld gibt keine Fehlermeldung mehr, „Neu“ speichert keine Stunden |
| <picture><img src="https://img.shields.io/badge/Wartung-F97316?style=flat-square" alt="Wartung"></picture> | Pflegeaufgaben und Düsenstunden zählen auch nach 3000 Drucken weiter |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Wird eine Spule während des Drucks gelöscht, läuft das Druckende trotzdem vollständig ab und der Verbrauch wird zum Nachbuchen angeboten |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Abgebrochene Drucke buchen den richtigen Anteil, auch nach einem Neustart des Programms |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Drucke aus Bambu Studio nehmen nicht mehr eine gleichnamige lokale Datei, der Verbrauch stimmt |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Eine ungeslicte gleichnamige Datei auf dem Drucker löscht den Verbrauch nicht mehr |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Buchungsfenster nach einem Fehldruck zeigt nur den gedruckten Anteil |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Schlägt nach „Gedruckt“ nur das Archivieren fehl, wird nicht doppelt gebucht |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Wechselt das AMS mitten im Druck auf eine Ersatzspule, fragt das Programm nach, statt alles auf die erste zu buchen |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Das Buchungsfenster zählt nur Filamente mit Spule; ohne Spule erfasste Drucke warten nicht auf eine Buchung |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Druck, der beim Aufheizen zuletzt gesehen wurde: nachfragen statt 0 g buchen |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Wird die letzte Buchung eines Drucks zurückgenommen, lässt sich der Druck neu buchen |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | Von Hand erfasste Drucke und neue Spulen bekommen die lokale Zeit, nicht UTC |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | „Fehlgeschlagen“, Erfolgsquote und Ausschuss folgen überall derselben Regel |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | Der Verlauf bleibt auch mit tausenden Drucken flüssig |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | CSV-Export öffnet in deutschem Excel mit richtigen Zahlen |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | Der Buchungsdialog bucht mindestens eine Kopie und höchstens 100 % |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | „Nicht gebucht“ zählt im gewählten Zeitraum |
| <picture><img src="https://img.shields.io/badge/Verlauf-10B981?style=flat-square" alt="Verlauf"></picture> | Buchen und Drucken zeigen einen Lesefehler statt endlos „Datei wird gelesen …“ |
| <picture><img src="https://img.shields.io/badge/Statistik-10B981?style=flat-square" alt="Statistik"></picture> | Verbrauch zählt überall gleich, Korrekturen durch Wiegen und RFID zählen nicht als Verbrauch |
| <picture><img src="https://img.shields.io/badge/Statistik-10B981?style=flat-square" alt="Statistik"></picture> | Statistik und Düsenstunden rechnen mit allen Drucken, nicht nur den neuesten |
| <picture><img src="https://img.shields.io/badge/Handy--Seite-14B8A6?style=flat-square" alt="Handy-Seite"></picture> | Eine neue PIN meldet wartende Anmeldungen mit der alten PIN sicher ab und hebt die Anmeldesperre auf |
| <picture><img src="https://img.shields.io/badge/Handy--Seite-14B8A6?style=flat-square" alt="Handy-Seite"></picture> | Kamerabilder auf dem Handy belasten den PC nicht mehr mehrfach, „Erreichbar unter“ zeigt nur Heimnetz-Adressen |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | „Leer lassen“ in Eingabedialogen möglich, z. B. Ort oder Projekt entfernen |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Notiz im Datei-Fenster, Druckerspeicher und Einstellungen: ältere Antworten überschreiben keine neueren |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Verlaufstexte der Spulen erscheinen auf Englisch übersetzt |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Escape im Kontextmenü schließt das Seitenfeld nicht mit |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | „Liste“ kopiert auch Sorten aus der Prognose |
| <picture><img src="https://img.shields.io/badge/Sicherheit-EF4444?style=flat-square" alt="Sicherheit"></picture> | Ordner, Slicer und ffmpeg werden nur aus dem eigenen Auswahldialog übernommen; Öffnen nur für Modelle, Bilder und Ordner |
| <picture><img src="https://img.shields.io/badge/Sicherheit-EF4444?style=flat-square" alt="Sicherheit"></picture> | Öffnen startet nie ein Programm, auch nicht bei Pfaden ohne Endung, fremde Pfade werden nicht angefasst |
| <picture><img src="https://img.shields.io/badge/Sicherheit-EF4444?style=flat-square" alt="Sicherheit"></picture> | „Im Explorer zeigen“ nimmt nur vorhandene Dateien an und lässt sich nicht mehr zum Starten von Programmen missbrauchen |
| <picture><img src="https://img.shields.io/badge/Sicherheit-EF4444?style=flat-square" alt="Sicherheit"></picture> | Die Öffnen-Sperre prüft auch Dateien hinter 8.3-Kurznamen |
| <picture><img src="https://img.shields.io/badge/Sicherheit-EF4444?style=flat-square" alt="Sicherheit"></picture> | Der Ordnerdialog erkennt jede Schreibweise von Netzwerkpfaden |
| <picture><img src="https://img.shields.io/badge/Sicherheit-EF4444?style=flat-square" alt="Sicherheit"></picture> | Die Oberfläche kann keine Dateien über den Browser herunterladen |
| <picture><img src="https://img.shields.io/badge/Sicherheit-EF4444?style=flat-square" alt="Sicherheit"></picture> | „Im Explorer zeigen“ meldet sich bei keinem fremden Server mehr an |
| <picture><img src="https://img.shields.io/badge/Sicherheit-EF4444?style=flat-square" alt="Sicherheit"></picture> | Speichern aus der Oberfläche schreibt nur CSV- und JSON-Dateien |
| <picture><img src="https://img.shields.io/badge/Sicherheit-EF4444?style=flat-square" alt="Sicherheit"></picture> | ffmpeg aus Ordnern, in die jedes Konto schreiben kann, nur nach eigener Auswahl |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Import nimmt nur echte Sicherungen an, eine fremde JSON-Datei löscht nichts mehr |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Ist die Datendatei beim Start kurz gesperrt, überschreibt das Programm sie nicht mehr mit leerem Bestand |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Kaputte Datendatei: der Stand vor der letzten Änderung wird geladen |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Speichern übersteht einen Stromausfall (erst ganz auf die Platte, dann umbenennen) |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Sicherungen mit fehlenden Listen lassen das Programm nicht mehr bei jedem Start abstürzen |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Sicherung einspielen liest die gewählte Datei selbst und behält Slicer und ffmpeg dieses PCs |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Scheitert beim Beenden das Speichern, wird der neuere Stand beim nächsten Start übernommen |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Wiederhergestellte Datendatei wird gleich gespeichert und gesichert |
| <picture><img src="https://img.shields.io/badge/Sicherung-64748B?style=flat-square" alt="Sicherung"></picture> | „Jetzt sichern“ überschreibt die Sicherung des Tages nicht mehr |
| <picture><img src="https://img.shields.io/badge/Sicherung-64748B?style=flat-square" alt="Sicherung"></picture> | Eine unlesbare Datendatei wird nicht mehr als Sicherung abgelegt |
| <picture><img src="https://img.shields.io/badge/Sicherung-64748B?style=flat-square" alt="Sicherung"></picture> | Eine Sicherung einspielen behält die Aufnahmeliste dieses PCs |
| <picture><img src="https://img.shields.io/badge/Einstellungen-64748B?style=flat-square" alt="Einstellungen"></picture> | Eigenes ffmpeg wählen speichert wieder den ganzen Pfad |
| <picture><img src="https://img.shields.io/badge/Einstellungen-64748B?style=flat-square" alt="Einstellungen"></picture> | Lässt sich der Autostart nicht ändern, werden die übrigen Einstellungen trotzdem übernommen |
| <picture><img src="https://img.shields.io/badge/Einstellungen-64748B?style=flat-square" alt="Einstellungen"></picture> | Schnell umgestellte Einstellungen springen nicht mehr zurück |
| <picture><img src="https://img.shields.io/badge/Einstellungen-64748B?style=flat-square" alt="Einstellungen"></picture> | Speichern der Einstellungen verwirft keine neu angelegten Lagerorte mehr |
| <picture><img src="https://img.shields.io/badge/Einstellungen-64748B?style=flat-square" alt="Einstellungen"></picture> | Ein geleertes Zahlenfeld speichert nicht mehr 0 |
| <picture><img src="https://img.shields.io/badge/Einstellungen-64748B?style=flat-square" alt="Einstellungen"></picture> | Sicherung einspielen behält den Autostart dieses PCs und wendet Sprache, Infobereich, Zoom und Farben sofort an |
| <picture><img src="https://img.shields.io/badge/Einstellungen-64748B?style=flat-square" alt="Einstellungen"></picture> | Abgelehntes Speichern holt den gespeicherten Stand zurück, statt alles Weitere zu blockieren |
| <picture><img src="https://img.shields.io/badge/Einstellungen-64748B?style=flat-square" alt="Einstellungen"></picture> | Sicherung speichern und CSV lesen/speichern halten das Fenster nicht mehr an |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Das Programm hält das Herunterfahren von Windows nicht mehr auf, ein fertiges Update wird dabei eingesetzt |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Autostart erkennt das Abschalten im Task-Manager, eine gesperrte Registry verhindert den Start nicht |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Ein maximiertes Fenster bleibt maximiert, auch beim Beenden aus dem Infobereich; ein abgesteckter Monitor wird erkannt |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Stürzt die Oberfläche ab, lädt sie sich neu statt leer zu bleiben |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Rückfragen wie „Löschen?“ reagieren auf Esc und Enter richtig |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Dauern wie „1 Std 60 Min“ erscheinen als „2 Std“ |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Startet die Oberfläche nicht, gibt es eine Meldung statt eines unsichtbaren Programms |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Wird das Herunterfahren abgebrochen, bleibt das Programm im Infobereich erreichbar |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Beim Beenden werden Aufnahmen und Drucker zuerst sauber beendet |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Die Meldung „Spule wird knapp“ kommt nur einmal |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Explorer und Systembibliotheken werden nur aus dem Windows-Ordner geladen |
| <picture><img src="https://img.shields.io/badge/Programm-64748B?style=flat-square" alt="Programm"></picture> | Englische Oberfläche zeigt Changelog und Neuigkeiten auf Englisch |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | Scheitert der Austausch beim Update, startet die bisherige Fassung wieder |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | Hängender Download bricht nach 60 Sekunden mit Hinweis ab (Update, ffmpeg) |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | ffmpeg installieren friert das Fenster nicht mehr ein |

</details>

## 0.4.1

- Drei Fehlerbehebungen: Marken umbenennen und Downloads aus Firefox

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-3.svg" alt="3 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Eine Marke lässt sich auch umbenennen, wenn sie bisher nur an Spulen stand (nach dem Einspielen einer Sicherung oder einer Spule aus dem AMS) |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | Downloads aus Firefox werden erst gemeldet, wenn sie fertig sind, und nur einmal; leere Platzhalter stehen nicht mehr in der Liste |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | Ist „Bei neuen Druckdateien melden“ aus, erscheint auch in der App keine Meldung mehr |

</details>

## 0.4.0

- Spulen nach Marke und Sorte: erst die Marken, dann Sorten wie PLA Basic oder PETG HF, dann die Spulen
- Marken selbst anlegen, mit Shop-Link, Notizen und Sorten; eine neue Marke entsteht auch von selbst mit der ersten Spule
- Düsen und Hotends verwalten: Durchmesser, Material, Fluss und Zustand neu, gebraucht, eingebaut oder ausgemustert, mit Druckstunden
- Düsen mit einem Klick ein- und ausbauen, Hinweis wenn für eine eingebaute Düse kein Ersatz da ist; Düsen auch im Menü des Infobereichs
- Druckdateien als ein Bereich mit den Reitern Archiv, Warteschlange und Downloads
- Downloads: neue 3MF-, STL- und STEP-Dateien aus dem Download-Ordner mit einem Klick in die Warteschlange oder ins Archiv, auf Wunsch mit Hinweis
- Warteschlange: Ordner direkt auf der Seite wählen, Ablagebereich zum Hineinziehen und Knopf „Dateien hinzufügen“
- Tabellen anpassbar: Spalten ein- und ausblenden, verschieben, breiter ziehen und sortieren; alles wird gespeichert
- Größe der Oberfläche (auch Strg + Plus und Strg + Minus), Zeilenhöhe und Größe der Spulenkarten einstellbar

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-1.svg" alt="1 Fehlerbehebung – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Ausgewählte Spulen- und Dateikarten werden nicht mehr zu einem schmalen Streifen zusammengedrückt |

</details>

## 0.3.1

- Sechs Fehlerbehebungen: Setup und Updates, ffmpeg für die Kamera, Notizen beim Löschen und bündige Seitenkanten

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-6.svg" alt="6 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | Das Setup bietet keine Installation „für alle Benutzer“ mehr an, bei der Updates aus der App scheitern würden |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | Nach einem Update aus der App zeigt Windows unter „Installierte Apps“ die neue Version |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Ordner löschen entfernt auch die Notizen der Dateien darin |
| <picture><img src="https://img.shields.io/badge/Kamera-EC4899?style=flat-square" alt="Kamera"></picture> | Das erste Kamerabild scheitert nicht mehr, wenn gleichzeitig ein ffmpeg-Update aufräumt |
| <picture><img src="https://img.shields.io/badge/Einstellungen-64748B?style=flat-square" alt="Einstellungen"></picture> | Der ffmpeg-Bereich der Einstellungen lädt schneller |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-8B5CF6?style=flat-square" alt="Oberfläche"></picture> | Seitenkopf und Inhalt enden rechts bündig, auch wenn die Seite eine Scrollleiste hat |

</details>

## 0.3.0

- ffmpeg für das Kamerabild ist eingebaut und wird beim ersten Live-Bild selbst entpackt, kein eigener Download mehr nötig
- ffmpeg aktualisiert sich über das Programm-Update mit, nur nach geprüfter SHA-256-Prüfsumme
- ffmpeg wählbar: Automatisch (neueste Fassung), Mitgeliefert oder ein schon installiertes ffmpeg aus der Liste
- Setup als Hauptdownload: installiert für das eigene Konto ohne Adminrechte; die portable ZIP bleibt
- Inhalt steht auf breiten Bildschirmen als mittige Spalte statt am linken Rand
- Beenden-Knopf in der Seitenleiste, schließt das Programm ganz
- Größeres Startfenster, solange keine eigene Größe gespeichert ist; Zurücksetzen nimmt die neue Größe
- Lizenz jetzt GPL-3.0 (wegen ffmpeg), Hinweise zu allen fremden Bestandteilen in THIRD-PARTY-NOTICES.md

## 0.2.0

- Programm-Update mit Changelog in den Einstellungen: Automatisch, Nur Hinweis oder Aus; installiert nur signierte Pakete
- Symbol im Infobereich mit eigenem Menü und Druckstatus, Schließen und Minimieren in den Infobereich
- Start mit Windows, auf Wunsch still im Hintergrund
- Seitenleiste lässt sich einklappen (Strg+B) und bleibt so; Fenstergröße wird gespeichert und lässt sich zurücksetzen
- Eigene Hinweiskarten bei fertigem oder fehlgeschlagenem Druck, knappen Spulen, fälliger Wartung und Updates, mit Ruhezeit
- Trocknen: Protokoll je Spule und Erinnerung nach offenen Tagen, je nach Material
- Verlauf je Spule: Verbrauch, Trocknen und Bestandsänderungen in einer Liste
- Eigene Warngrenze je Spule und Einkaufsliste mit Shop-Links zum Kopieren
- Wartungsplan je Drucker nach Druckstunden oder Tagen, mit Vorschlägen
- Drucke bewerten (Ausschuss zählt als Fehldruck) und Stromkosten je Druck
- Etikett scannen: ein Barcode-Scanner öffnet die Spule direkt

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-de-14.svg" alt="14 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Warteschlange-8B5CF6?style=flat-square" alt="Warteschlange"></picture> | Die Warteschlange zeigt bei 3MF-Dateien wieder Filament und prüft den Bestand |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Eine Sicherung lässt sich auch direkt nach der Installation einspielen |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Große Ordner und Kopieraktionen blockieren das Fenster nicht mehr |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Beim Bearbeiten einer Spule bleibt zwischenzeitlich gebuchter Verbrauch erhalten |
| <picture><img src="https://img.shields.io/badge/Verbrauch-10B981?style=flat-square" alt="Verbrauch"></picture> | Buchen eines Drucks geschieht ganz oder gar nicht, nie doppelt |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Bambu-Spulen mit RFID werden nicht mehr doppelt angelegt |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Unlesbare Datendatei: Hinweis mit Weg zur Sicherung statt stiller Neustart |
| <picture><img src="https://img.shields.io/badge/Daten-64748B?style=flat-square" alt="Daten"></picture> | Scheitert das Speichern, versucht die App es erneut, auch beim Beenden |
| <picture><img src="https://img.shields.io/badge/Dateien-0EA5E9?style=flat-square" alt="Dateien"></picture> | Notizen und Favoriten bleiben beim Verschieben und Umbenennen von Ordnern erhalten |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | CSV-Import liest Zahlen mit Einheit und Tausenderpunkt |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Vom Drucker geholte Dateien bleiben nicht mehr liegen |
| <picture><img src="https://img.shields.io/badge/Drucker-3B82F6?style=flat-square" alt="Drucker"></picture> | Abgebrochene Downloads hinterlassen keine halben Dateien |
| <picture><img src="https://img.shields.io/badge/Kamera-EC4899?style=flat-square" alt="Kamera"></picture> | Kamera-Fehlermeldungen zeigen den Zugangscode nicht mehr |
| <picture><img src="https://img.shields.io/badge/Spulen-F59E0B?style=flat-square" alt="Spulen"></picture> | Shop-Links ohne https:// funktionieren |

</details>

## 0.1.0

- Erste Version: Spulen, Filament-Katalog mit Shop-Links, Dateien mit Vorschau, Warteschlange und Archiv, Drucker im LAN, Verlauf und Statistik
