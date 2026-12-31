<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <b>Deutsch</b> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <a href="README.en.md">English</a>

<img src="docs/icon.png" width="112" alt="Materialmanager">

# Materialmanager

**Filament, Modelle und 3D-Drucker an einem Ort. Komplett lokal, ohne Konto.**

Für Bambu Lab, Klipper, Prusa und OctoPrint

Spulen nach Marke und Sorte · Einkaufsliste mit Refills · Düsen und Hotends · Druckdateien mit Archiv, Warteschlange und Downloads · Drucker im Heimnetz mit Videoaufnahme · Handy-Seite · Verbrauch, Kosten und Wartung

![Version](https://img.shields.io/github/v/release/Hiarni/Materialmanager?label=Version&color=F2A33A)
![Windows](https://img.shields.io/badge/Windows-11-0078d4?logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0naHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmcnIHZpZXdCb3g9JzAgMCAyNCAyNCcgZmlsbD0nd2hpdGUnPjxwYXRoIGQ9J00zIDNoMThhMSAxIDAgMCAxIDEgMXYxMmExIDEgMCAwIDEtMSAxaC03djJoM3YySDd2LTJoM3YtMkgzYTEgMSAwIDAgMS0xLTFWNGExIDEgMCAwIDEgMS0xem0xIDJ2MTBoMTZWNXonLz48L3N2Zz4%3D&logoColor=white)
![.NET](https://img.shields.io/badge/.NET_10-WebView2-512bd4?logo=dotnet&logoColor=white)
![Lizenz](https://img.shields.io/badge/Lizenz-GPL--3.0-f5a623)

[**Herunterladen**](../../releases/latest) · [**Alle Versionen**](../../releases) · [**Änderungen**](CHANGELOG.md)

<sub>Windows 11 (64 Bit) · Setup oder portable EXE, keine Adminrechte · keine Cloud, kein Konto · Oberfläche Deutsch und Englisch</sub>

</div>

![Übersicht mit Filament-Band, Hinweisen, Drucker und Warteschlange](docs/screenshots/home.png)

## Schnellstart

1. Aus [Releases](../../releases/latest) das **Setup** (`Materialmanager-Setup-…exe`, installiert für das eigene Konto) starten oder die **ZIP** (portabel) entpacken und `Materialmanager.exe` starten.
2. Unter **Spulen** die ersten Spulen anlegen: Marke und Filament aus der Liste wählen, Gewicht eintragen. Die Marke erscheint danach von selbst als eigene Kachel.
3. Unter **Druckdateien → Archiv** den Ordner mit den 3D-Modellen eintragen (Standard: `Dokumente\3D-Druck`).
4. Optional unter **Drucker** den Drucker im Heimnetz verbinden (siehe unten).

> Bei einer SmartScreen-Warnung: *Weitere Informationen* → *Trotzdem ausführen*.

## Funktionen

### Übersicht

Die Startseite zeigt jede Spule als Farbstreifen, so breit wie ihr Rest, dazu Gewicht und Restwert des Bestands. Darunter steht, was ansteht: offene Buchungen, fällige Wartung, Spulen zum Trocknen, was knapp wird, der laufende Druck und die nächsten Dateien der Warteschlange. Dateien lassen sich überall ins Fenster ziehen und landen in der Warteschlange.

### Filament

| | |
|---|---|
| **Spulen** | Nach Marke und Sorte geordnet oder alle auf einmal, als Regal oder Tabelle, mit Suche und Filtern. Rest in Gramm und Metern, Orte, Preise, Richtwerte für Düse, Bett und Trocknen je Material. Mehrere Spulen auf einmal umräumen, archivieren oder löschen |
| **Wiegen** | Gewicht auf der Waage eintragen, die leere Spule wird abgezogen. Das Leergewicht merkt sich das Programm je Marke |
| **Etiketten und Scanner** | Etiketten mit QR-Code für Etikettendrucker oder A4. Ein USB-Scanner am PC öffnet die Spule direkt, der gleiche Code geht auch mit dem Handy |
| **Austausch** | Bestand als CSV ausgeben und einlesen, eine Spule als Filamentprofil für Bambu Studio oder OrcaSlicer speichern. Spulen mit RFID lassen sich aus dem AMS übernehmen |
| **Marken und Filamente** | Gängige Filamente von Bambu Lab, Sunlu, eSun, Polymaker, Elegoo, Prusament und weiteren zum Auswählen, eigene Marken und Sorten dazu. Favoriten stehen oben, je Spule ein Shop-Link zum Nachkaufen |
| **Wird knapp** | Warngrenze für alle oder je Spule und Prognose, wann eine Sorte leer ist; mit einem Klick auf die Einkaufsliste |
| **Einkaufsliste** | Menge, Preis, Shop-Link und Wichtigkeit, gruppiert nach Shop, Marke oder Sorte, auch als Text zum Kopieren. Zeigt, ob ein Preis im Vergleich zu den eigenen Einkäufen gut ist; Gekauftes wird zur Spule im Bestand |
| **Refills** | Refills ohne Spule fallen durch Farbe und Form sofort auf. Leere Mehrwegspulen zählen je Marke von selbst mit; Warnung, wenn mehr Refills kommen, als leere Spulen da sind |
| **Inventur** | Je Ort oder im ganzen Bestand abhaken und gleich wiegen, am PC, mit dem Scanner oder mit dem Handy am Regal; am Ende steht, was fehlt oder abweicht |
| **Trocknen** | Protokoll je Spule, Erinnerung nach offenen Tagen je nach Material, Feuchte im AMS |

### Druckdateien

| | |
|---|---|
| **Archiv** | Große Vorschaubilder aus 3MF und G-Code, für STL und OBJ selbst gezeichnet, 3D-Ansicht für 3MF, STL und OBJ, Suche, Notizen, Projekte und Schlagwörter, Kosten je Datei, doppelte Dateien am Inhalt erkennen |
| **Warteschlange** | Normale Ordner auf der Festplatte, Dateien hineinziehen und ordnen, danach ins Archiv. Prüft, ob das Filament reicht, zeigt, was vor welchem Druck einzulegen ist, und sortiert auf Wunsch auf weniger Wechsel um |
| **Zeitplan** | Eine Datei zu einer Uhrzeit starten; vorher wird geprüft, ob der Drucker frei ist und nichts mehr auf der Platte liegt. Eine Zeitleiste zeigt, wann was fertig wird, und warnt vor Drucken in der Ruhezeit |
| **Slicer** | Öffnet Dateien direkt in Bambu Studio, OrcaSlicer, PrusaSlicer, SuperSlicer, Cura oder Creality Print, was davon installiert ist, wird gefunden |
| **Downloads** | Neue 3MF-, STL-, STEP- und G-Code-Dateien aus dem Download-Ordner, mit einem Klick in die Warteschlange oder ins Archiv, auf Wunsch mit Hinweis |

### Drucker

| | |
|---|---|
| **Drucker** | Alle Modelle von Bambu Lab, dazu Klipper, PrusaLink und OctoPrint. Status, Temperaturen, Pause, Abbrechen, Tempo, Licht, einzelne Objekte überspringen, Fehlermeldungen als verständlicher Text. Was davon geht, hängt vom Drucker ab |
| **Nur mitlesen** | Bambu-Lab-Drucker ohne LAN-Modus und Entwicklermodus: Das Programm zeigt Status, Fächer und Verbrauch, Bambu Handy und Cloud laufen weiter |
| **Im Netz suchen** | Findet Bambu-Lab-Drucker im Heimnetz und trägt IP-Adresse und Seriennummer selbst ein |
| **AMS** | Fächer mit Spulen und K-Wert verbunden, mit Feuchte und Temperatur; die Einheiten heißen wie das Gerät, zum Beispiel AMS 2 Pro. Drucker ohne AMS bekommen eigene Spulenplätze |
| **Druckstart** | Verteilt die Farben auf die Fächer, prüft Düse, Material und Restmenge und schlägt die angebrochene Spule vor, die noch reicht |
| **Kamera und Aufnahmen** | Live-Bild mit Foto-Knopf, Video während des Drucks in voller Kameraqualität, Fotos nach der ersten Schicht und am Ende, Zeitraffer vom Drucker. Alles liegt gesammelt unter „Verlauf → Aufnahmen“, Altes geht nach Tagen oder Größe weg |
| **Speicher des Druckers** | Dateien auf dem Drucker ansehen, in die Warteschlange holen oder löschen |
| **Düsen** | Eingebaute Hotends und Ersatzdüsen mit Durchmesser, Material, Fluss, Zustand und Druckstunden, Ein- und Ausbauen mit einem Klick, Hinweis bei fehlendem Ersatz |
| **Wartung** | Aufgaben je Drucker nach Druckstunden oder Tagen, mit Vorschlägen und Hinweis bei Fälligkeit. Im Wartungsverlauf bleibt jede erledigte Aufgabe mit Datum, Druckstunden und Notiz stehen |
| **Drucker testen** | Prüft Verbindung, Befehle, AMS, Düsen, Speicher und Kamera der Reihe nach; Bericht ohne Zugangsdaten zum Weitergeben, auf Wunsch mit einem Mitschnitt der Druckermeldungen während eines ganzen Drucks |

### Verbrauch und Verlauf

| | |
|---|---|
| **Verbrauch** | Nach jedem Druck aus der Datei gebucht, bei Abbruch anteilig. Wahlweise erst nach Nachfrage, sofort oder gar nicht; jede Buchung lässt sich zurücknehmen. Bei Spulenwechsel, falschem Material oder unklarer Menge wird nachgefragt |
| **Stromausfall** | Ein danach fortgesetzter Druck bleibt ein Druck. War der Drucker zwischendurch aus, fragt das Programm, ob der Druck fertig wurde |
| **Verpasste Drucke** | Klipper-Drucke, die liefen, während der PC aus war, kommen aus dem Verlauf des Druckers nach; abgebucht wird erst nach deiner Bestätigung |
| **Verlauf** | Alle Drucke mit Bild, Kosten und Bewertung, dazu ein eigener Verlauf je Spule. Drucke lassen sich als CSV ausgeben |
| **Nach Drucker filtern** | Verlauf und Statistik für alle Drucker oder nur für einen |
| **Testdrucke** | Als Test markierte Drucke zählen nicht in der Erfolgsquote, ihr Filament und ihre Kosten schon |
| **Statistik** | Verbrauch nach Monat, Material und Farbe, Material- und Stromkosten, Vergleich nach Marke, Sorte, Düse und Projekt, Jahresrückblick |
| **Fehldrucke** | Grund festhalten; die Statistik zeigt, bei welcher Sorte, Marke oder Düse er sich häuft |

### Handy und Programm

| | |
|---|---|
| **Handy-Seite** | Eigene Seite im Heimnetz, mit PIN geschützt, auch über Tailscale. Zeigt Druckstatus, Kamerabild und AMS, auf Wunsch mit Pause, Abbrechen und Licht. Etikett scannen, dann wiegen, umräumen oder als leer eintragen |
| **Hinweise aufs Handy** | Über Discord, ntfy oder Telegram, mit Kamerafoto: Druck fertig oder fast fertig, Fehler, erste Schicht, Spule knapp, Wartung. Was kommt, ist einzeln wählbar |
| **Infobereich** | Menü mit Druckstatus, Start mit Windows, Schließen und Minimieren in den Infobereich, Fortschritt in der Taskleiste |
| **Hinweiskarten** | Bei fertigem oder fehlgeschlagenem Druck, knappen Spulen, Wartung, neuen Druckdateien und Updates, mit Ruhezeit. „Teil kann runter“ kommt, sobald das Bett abgekühlt ist, auf Wunsch geht dann das Licht am Drucker aus |
| **Anpassen** | Farbschema Dunkel, Hell, Warm oder wie Windows, eigene Akzentfarbe, Größe der Oberfläche, der Karten und der Zeilen, Seitenleiste einklappbar, Deutsch oder Englisch. In Tabellen Spalten wählen, verschieben und breiter ziehen. Alles wird gespeichert und lässt sich zurücksetzen |
| **Befehlssuche** | Strg + K findet Seiten, Einstellungen, Spulen und Dateien und führt Befehle aus. Strg + 1 bis 7 wechselt die Seite, Strg + B klappt die Seitenleiste ein, Strg + Plus und Minus ändert die Größe |
| **Updates** | Automatisch, nur als Hinweis oder aus. Zeigt den Changelog im Programm und installiert nur signierte Pakete |

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/screenshots/spools.png" alt="Spulen nach Marke"><br><sub><b>Spulen nach Marke</b></sub></td>
<td width="50%"><img src="docs/screenshots/shopping.png" alt="Einkaufsliste mit Refills"><br><sub><b>Einkaufsliste mit Refills</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/files.png" alt="Archiv mit Vorschaubildern"><br><sub><b>Archiv mit Vorschaubildern</b></sub></td>
<td width="50%"><img src="docs/screenshots/queue.png" alt="Warteschlange"><br><sub><b>Warteschlange</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/print.png" alt="Druckstart mit Restspulen-Vorschlag"><br><sub><b>Druckstart mit Restspulen-Vorschlag</b></sub></td>
<td width="50%"><img src="docs/screenshots/stats.png" alt="Statistik"><br><sub><b>Statistik</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/printers.png" alt="Drucker mit AMS-Fächern"><br><sub><b>Drucker mit AMS-Fächern</b></sub></td>
<td width="50%"><img src="docs/screenshots/history.png" alt="Verlauf mit Bewertung und Kosten"><br><sub><b>Verlauf mit Bewertung und Kosten</b></sub></td>
</tr>
</table>

<details>
<summary><b>Mehr Bilder</b></summary>

<br>

<table>
<tr>
<td width="50%"><img src="docs/screenshots/brand.png" alt="Sorten einer Marke"><br><sub><b>Sorten einer Marke</b></sub></td>
<td width="50%"><img src="docs/screenshots/emptyspools.png" alt="Leere Refill-Spulen"><br><sub><b>Leere Refill-Spulen</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/spool.png" alt="Spule mit Angaben und Verlauf"><br><sub><b>Spule mit Angaben und Verlauf</b></sub></td>
<td width="50%"><img src="docs/screenshots/labels.png" alt="Etiketten mit QR-Code"><br><sub><b>Etiketten mit QR-Code</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/weigh.png" alt="Spule wiegen"><br><sub><b>Spule wiegen</b></sub></td>
<td width="50%"><img src="docs/screenshots/dry.png" alt="Trocknen eintragen"><br><sub><b>Trocknen eintragen</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/stocktake.png" alt="Inventur eines Regals"><br><sub><b>Inventur eines Regals</b></sub></td>
<td width="50%" align="center"><img src="docs/screenshots/phone.png" width="250" alt="Spule am Handy wiegen und umräumen"><br><sub><b>Spule am Handy wiegen und umräumen</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/downloads.png" alt="Downloads"><br><sub><b>Downloads</b></sub></td>
<td width="50%"><img src="docs/screenshots/nozzles.png" alt="Düsen und Hotends"><br><sub><b>Düsen und Hotends</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/file.png" alt="Datei mit Filament und Angaben"><br><sub><b>Datei mit Filament und Angaben</b></sub></td>
<td width="50%"><img src="docs/screenshots/media.png" alt="Aufnahmen"><br><sub><b>Aufnahmen</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/book.png" alt="Verbrauch buchen"><br><sub><b>Verbrauch buchen</b></sub></td>
<td width="50%"><img src="docs/screenshots/end.png" alt="Nachfrage nach einem Stromausfall"><br><sub><b>Nachfrage nach einem Stromausfall</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/klipper.png" alt="Nur ein Drucker, oben ein nachgetragener Klipper-Druck"><br><sub><b>Nur ein Drucker, oben ein nachgetragener Klipper-Druck</b></sub></td>
<td width="50%"><img src="docs/screenshots/check.png" alt="Drucker testen"><br><sub><b>Drucker testen</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/setup-bambu.png" alt="Bambu Lab: suchen und nur mitlesen"><br><sub><b>Bambu Lab: suchen und nur mitlesen</b></sub></td>
<td width="50%"><img src="docs/screenshots/setup.png" alt="Drucker verbinden, hier mit Klipper"><br><sub><b>Drucker verbinden, hier mit Klipper</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/maintenance.png" alt="Wartung mit Verlauf"><br><sub><b>Wartung mit Verlauf</b></sub></td>
<td width="50%"><img src="docs/screenshots/warm.png" alt="Farbschema Warm"><br><sub><b>Farbschema Warm</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/settings.png" alt="Einstellungen"><br><sub><b>Einstellungen</b></sub></td>
<td width="50%" align="center"><img src="docs/screenshots/tray-menu.png" width="272" alt="Menü im Infobereich"><br><br><img src="docs/screenshots/toast.png" width="368" alt="Hinweiskarte"><br><sub><b>Infobereich und Hinweiskarte</b></sub></td>
</tr>
</table>

</details>

## Drucker verbinden

Unter **Drucker → Drucker verbinden** Hersteller und Modell wählen. Das Programm zeigt dann die Felder und Schritte, die dazu passen, und testet die Verbindung.

### Bambu Lab

Zuerst wählen, was das Programm darf:

| | **Nur mitlesen** | **Mitlesen und steuern** |
|---|---|---|
| Am Drucker | LAN-Modus kann aus bleiben | **LAN-Modus** und **Entwicklermodus** an |
| Bambu Handy und Cloud | laufen weiter | Handy-App nur im selben Netz, keine Cloud |
| In der App | Status, AMS-Fächer, Verbrauch und Verlauf | dazu Drucke starten, Pause, Abbrechen, Licht, Fächer beschreiben |

**Im Netz suchen** trägt IP-Adresse und Seriennummer ein, den Zugangscode zeigt der Drucker unter *Einstellungen → Netzwerk*. Von Hand geht es auch. Die App nutzt MQTT (Port 8883), FTPS (Port 990) und für die Kamera RTSPS (Port 322) bzw. Port 6000.

- „Nur mitlesen“ ist neu seit 1.4.0 und noch an keinem echten Drucker geprüft. Ob die eigene Firmware es zulässt, zeigt **Verbindung testen**.
- Ob die **H3C** den Entwicklermodus wie H2D und H2C anbietet, ist noch nicht bestätigt.

### Klipper, Prusa und OctoPrint

| System | Drucker | Was man einträgt |
|---|---|---|
| **Klipper** (Moonraker) | Voron, RatRig, Creality K1, K2 und Ender-3 V3, Qidi, Sovol, Elegoo Neptune 4 und andere | Adresse wie für Mainsail oder Fluidd, API-Schlüssel nur, wenn der Drucker ihn verlangt |
| **PrusaLink** | CORE One, XL, MK4S, MK4, MK3.9, MK3.5, MINI+ | Adresse und Passwort aus *Einstellungen → Netzwerk → PrusaLink* |
| **OctoPrint** | jeder Drucker, der daran hängt | Adresse und API-Schlüssel |

- Diese Drucker melden nicht, welche Spule eingelegt ist. Man ordnet sie auf der Druckerseite einmal zu, dann bucht jeder Druck von ihr ab. Passt ihr Material nicht zum Druck, wird vorher nachgefragt.
- Gedruckt wird G-Code aus dem eigenen Slicer, bei PrusaLink auch `.bgcode`. Druckzeit, Filament und Vorschaubild liest das Programm aus der Datei, wenn der Slicer sie hineinschreibt.
- Drucker mit eigenen, geschlossenen Protokollen gehen nicht, zum Beispiel Elegoo Centauri Carbon, FlashForge oder Anycubic Kobra 3 und S1.
- Neu seit 1.3.0 und bisher nur mit nachgebauten Servern getestet, noch an keinem echten Drucker. Beim ersten Druck bitte dabeibleiben und Probleme als [Issue](../../issues) melden.

### Kamera und Betrieb ohne Verbindung

Ohne Verbindung geht alles außer Live-Status, Kamera, Aufnahmen und direktem Drucken. Verbrauch wird dann über „Gedruckt“ in der Warteschlange gebucht.

Für die Kamera der H2- und H3-Modelle bringt die App `ffmpeg` selbst mit (Build von gyan.dev, geprüfte Fassung mit fester Prüfsumme) und hält es über das Programm-Update aktuell. Wer schon ein ffmpeg installiert hat, kann es unter **Einstellungen → Programme** wählen.

## Was geht und was nicht

- **Geht:** alles lokal auf dem PC, Drucker im selben Netz, Filament von jeder Marke, eigene Shop-Links, Handy im Heimnetz (oder über Tailscale).
- **Geht nicht:** Verbindung über die Bambu-Cloud, automatische Preise aus Shops (die Links führen zum Shop oder Preisvergleich).
- **Daten:** Bestand und Einstellungen in `%APPDATA%\Materialmanager\daten.json`, Vorschaubilder und Protokoll in `%LOCALAPPDATA%\Materialmanager`, Aufnahmen unter `Videos\Materialmanager Aufnahmen` (änderbar).
- **Sicherung:** täglich in den Ordner `Sicherungen` neben den Daten (14 Tage, einstellbar), auf Wunsch zusätzlich in einen eigenen Ordner, z. B. auf ein NAS; einspielen unter **Einstellungen → Daten**. Sie enthält auch Zugangscodes, PIN und Tokens, also nicht weitergeben.
- **Updates** kommen nur, wenn die Release-Signatur passt. Ohne Internet läuft alles weiter, nur die Update-Prüfung nicht.

## Lizenz und Rechtliches

GNU General Public License v3.0, siehe [LICENSE](LICENSE). Mitgeliefert wird ffmpeg (GPL-3.0, Build von gyan.dev) für die Kamera; Hinweise zu allen fremden Bestandteilen in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Kein offizielles Produkt von Bambu Lab, Prusa oder einem anderen Druckerhersteller. Marken- und Produktnamen gehören ihren Inhabern und dienen nur zur Beschreibung.

## Bauen

Voraussetzungen: .NET 10 SDK, Node.js. Für das mitgelieferte ffmpeg `ffmpeg\ffmpeg-bundle.zip` mit `ffmpeg.exe` und `version.txt` anlegen (so baut es der Workflow aus dem essentials-Build von gyan.dev, Version und Prüfsumme stehen in `ffmpeg-version.json`); ohne die Datei läuft die App mit einem installierten ffmpeg. Das Setup baut Inno Setup 6 aus `installer\Materialmanager.iss`.

```powershell
cd web
npm ci
npm run build
cd ..
dotnet test tests\Materialmanager.Tests
dotnet publish src\Materialmanager\Materialmanager.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist
```

Ergebnis: `dist\Materialmanager.exe`, eine einzelne Datei. Setup: `iscc /DAppVersion=<Version> /DSourceDir=..\dist installer\Materialmanager.iss`.

- `src/Materialmanager`: Windows-App (.NET 10, WinForms mit WebView2). Daten, Dateien, Anbindung von Bambu Lab (MQTTnet, FluentFTP), Klipper, PrusaLink und OctoPrint (HTTP), Kamera, Infobereich, Updates.
- `web`: Oberfläche (Svelte 5, Vite, three.js), wird in die EXE eingebettet. `npm run dev` läuft auch ohne die App, dann mit Beispieldaten.
- `MM_DEVTOOLS=1` schaltet in der App die Entwicklerwerkzeuge ein, `MM_DEBUG=1` schreibt JavaScript-Fehler ins Protokoll.
