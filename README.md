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

| Bereich | Was es tut |
|---|---|
| **Spulen** | Nach Marke und Sorte geordnet (Bambu Lab → PLA Basic → Spulen) oder alle auf einmal, als Regal oder Tabelle. Rest in Gramm und Metern, Wiegen mit Leergewicht je Marke, Orte, Preise, Etiketten mit QR-Code, CSV-Export und -Import |
| **Marken** | Selbst anlegen mit Shop-Link, Notizen und eigenen Sorten; eine neue Marke entsteht auch von selbst mit der ersten Spule. Favoriten stehen immer oben, auch in der Markenauswahl. Fehlende Sorten aus der Filament-Liste mit einem Klick anlegen |
| **Filament-Liste** | Gängige Filamente von Bambu Lab, Sunlu, eSun, Polymaker, Elegoo, Prusament und weiteren zum Auswählen. Je Spule ein Shop-Link, „Nachkaufen“ öffnet ihn |
| **Wird knapp** | Warngrenze für alle oder je Spule, Prognose, wann eine Sorte leer ist, knappe Spulen mit einem Klick auf die Einkaufsliste |
| **Einkaufsliste** | Was als Nächstes gekauft wird: Marke, Sorte, Farbe, Menge, Preis, Shop-Link und Wichtigkeit, gruppiert nach Shop, Marke oder Material, offen, bestellt und gekauft; Gekauftes wird zur Spule im Bestand. Zeigt, ob ein Preis im Vergleich zu den eigenen Einkäufen gut ist |
| **Refill und Spule** | Jede Spule und jeder Eintrag ist entweder mit Spule oder Refill ohne Spule; Refills fallen sofort durch Farbe und Form auf. Warnung, wenn mehr Refills kommen, als leere Mehrwegspulen da sind |
| **Leere Refill-Spulen** | Eigener Reiter im Bestand, je Marke gezählt: Wird eine Spule leer, zählt sie von selbst mit, ein neues Refill nimmt eine wieder weg. Von Hand mit Art, Leergewicht und Lagerort ergänzbar |
| **Inventur** | Je Ort oder im ganzen Bestand abhaken und gleich wiegen, am PC oder mit dem Handy am Regal; am Ende steht, was fehlt oder abweicht, Fehlendes wandert auf Wunsch ins Archiv |
| **Trocknen** | Protokoll je Spule, Erinnerung nach offenen Tagen je nach Material, Feuchte im AMS |
| **Druckdateien** | Ein Bereich mit zwei Reitern: Archiv und Warteschlange; die Downloads stehen in der Ordnerliste daneben |
| **Archiv** | Große Vorschaubilder aus 3MF und G-Code, 3D-Ansicht für 3MF und STL, Suche, Ziehen und Ablegen, Notizen, Projekte und Schlagwörter, Kosten je Datei, doppelte Dateien am Inhalt erkennen, Liste mit wählbaren Spalten |
| **Warteschlange** | Normale Ordner auf der Festplatte, Ordner direkt auf der Seite wählen, Dateien hineinziehen, Reihenfolge per Ziehen, Prüfung, ob das Filament reicht, danach ins Archiv; bei wartenden Drucken steht der Grund. Zeigt, welches Filament vor welchem Druck einzulegen ist, und sortiert auf Wunsch auf weniger Wechsel um |
| **Downloads** | Neue 3MF-, STL- und STEP-Dateien aus dem Download-Ordner, mit einem Klick in die Warteschlange oder ins Archiv, auf Wunsch mit Hinweis |
| **Drucker** | Alle Modelle von Bambu Lab, dazu Klipper, PrusaLink und OctoPrint. Live-Status, Temperaturen, AMS-Fächer mit Zuordnung zu Spulen und K-Wert (ohne AMS eigene Spulenplätze), Pause, Abbrechen, Tempo, Licht, Kamera, Objekte überspringen, Speicher des Druckers, bei Bambu Lab auf Wunsch nur mitlesen neben der Cloud, Druck starten mit Prüfung der Düse und Vorschlag für die angebrochene Spule, die noch reicht, Fehlermeldungen (HMS) als verständlicher Text. Was davon geht, hängt vom Drucker ab |
| **Druckertest** | Prüft Verbindung, Befehle, AMS, Düsen, Speicher und Kamera der Reihe nach. Bericht ohne Zugangsdaten zum Weitergeben, auf Wunsch mit Mitschnitt der Meldungen eines ganzen Drucks |
| **Zeitplan** | Eine Datei zu einer Uhrzeit starten; vorher wird geprüft, ob der Drucker frei ist und nichts mehr auf der Platte liegt |
| **Aufnahmen** | Video während des Drucks in voller Kameraqualität, Fotos nach der ersten Schicht und am Ende, Zeitraffer vom Drucker; alte Aufnahmen gehen nach Tagen oder Größe weg |
| **Handy** | Eigene Seite im Heimnetz mit Druckstatus, Kamerabild und AMS, mit PIN geschützt, auch über Tailscale; Etikett einer Spule scannen, dann wiegen, umräumen oder als leer eintragen; Hinweise aufs Handy über ntfy oder Telegram |
| **Düsen** | Eigener Bereich in der Seitenleiste: eingebaute Hotends und Ersatzdüsen mit Durchmesser, Material, Fluss und Zustand (neu, gebraucht, eingebaut, ausgemustert), Druckstunden je Düse, Ein- und Ausbauen mit einem Klick, Hinweis bei fehlendem Ersatz |
| **Verbrauch** | Nach jedem Druck aus den Gramm der 3MF oder des G-Codes gebucht, bei Abbruch anteilig; bei einem Spulenwechsel, falschem Material oder unklarer Menge wird nachgefragt, ebenso, ob ein Druck nach einem Stromausfall fertig wurde. Klipper-Drucke, die ohne den PC liefen, kommen nach und warten auf die Bestätigung; ohne Drucker über „Gedruckt“ |
| **Verlauf** | Drucke mit Bewertung, nach Drucker filterbar, Testdrucke zählen nicht in der Erfolgsquote. Statistik nach Monat, Material und Farbe, Material- und Stromkosten, Verlauf je Spule. Fehldrucke mit Grund; die Statistik zeigt, bei welcher Sorte, Marke oder Düse er sich häuft |
| **Wartung** | Aufgaben je Drucker nach Druckstunden oder Tagen, mit Vorschlägen und Hinweis, wenn etwas fällig ist, dazu ein Verlauf mit Datum, Druckstunden und Notiz |
| **Infobereich** | Eigenes Menü mit Druckstatus, Schließen und Minimieren in den Infobereich, Start mit Windows, Fortschritt in der Taskleiste |
| **Hinweise** | Karten unten rechts bei fertigem oder fehlgeschlagenem Druck, „Teil kann runter“, knappen Spulen, Wartung und Updates, mit Ruhezeit |
| **Anpassen** | Tabellen mit Spalten zum Ein- und Ausblenden, Verschieben, Breiterziehen und Sortieren; Farbschema Dunkel, Hell oder Warm mit eigener Akzentfarbe; Größe der Oberfläche, Zeilenhöhe und Kartengröße; Sprache Deutsch oder Englisch; Befehlssuche mit Strg + K; alles wird gespeichert und lässt sich zurücksetzen |
| **Updates** | Prüft auf neue Versionen, zeigt den Changelog und installiert nur signierte Pakete |

<table>
<tr>
<td><img src="docs/screenshots/spools.png" alt="Spulen nach Marke"></td>
<td><img src="docs/screenshots/brand.png" alt="Sorten einer Marke"></td>
</tr>
<tr>
<td><img src="docs/screenshots/shopping.png" alt="Einkaufsliste mit Refills"></td>
<td><img src="docs/screenshots/emptyspools.png" alt="Leere Refill-Spulen nach Marke"></td>
</tr>
<tr>
<td><img src="docs/screenshots/nozzles.png" alt="Düsen und Hotends"></td>
<td><img src="docs/screenshots/printers.png" alt="Drucker mit AMS-Fächern"></td>
</tr>
<tr>
<td><img src="docs/screenshots/files.png" alt="Archiv mit Vorschaubildern"></td>
<td><img src="docs/screenshots/queue.png" alt="Warteschlange mit Ablagebereich"></td>
</tr>
<tr>
<td><img src="docs/screenshots/downloads.png" alt="Downloads"></td>
<td><img src="docs/screenshots/history.png" alt="Verlauf mit Bewertung, Kosten und Druckerfilter"></td>
</tr>
<tr>
<td><img src="docs/screenshots/stocktake.png" alt="Inventur eines Regals"></td>
<td align="center"><img src="docs/screenshots/phone.png" width="250" alt="Spule am Handy wiegen und umräumen"></td>
</tr>
<tr>
<td><img src="docs/screenshots/setup-bambu.png" alt="Bambu-Lab-Drucker suchen und nur mitlesen"></td>
<td><img src="docs/screenshots/maintenance.png" alt="Wartung mit Verlauf"></td>
</tr>
<tr>
<td><img src="docs/screenshots/setup.png" alt="Drucker verbinden, hier mit Klipper"></td>
<td><img src="docs/screenshots/warm.png" alt="Übersicht im Farbschema Warm"></td>
</tr>
<tr>
<td><img src="docs/screenshots/settings.png" alt="Einstellungen"></td>
<td align="center"><img src="docs/screenshots/tray-menu.png" width="272" alt="Menü im Infobereich"><br><br><img src="docs/screenshots/toast.png" width="368" alt="Hinweiskarte"></td>
</tr>
</table>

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
- Gedruckt wird G-Code aus dem eigenen Slicer, bei PrusaLink auch `.bgcode`.
- Drucker mit eigenen, geschlossenen Protokollen gehen nicht, zum Beispiel Elegoo Centauri Carbon, FlashForge oder Anycubic Kobra 3 und S1.
- Neu seit 1.3.0 und bisher nur mit nachgebauten Servern getestet, noch an keinem echten Drucker. Beim ersten Druck bitte dabeibleiben und Probleme als [Issue](../../issues) melden.

### Kamera und Betrieb ohne Verbindung

Ohne Verbindung geht alles außer Live-Status, Kamera, Aufnahmen und direktem Drucken. Verbrauch wird dann über „Gedruckt“ in der Warteschlange gebucht.

Für die Kamera der H2- und H3-Modelle bringt die App `ffmpeg` selbst mit (Build von gyan.dev, geprüfte Fassung mit fester Prüfsumme) und hält es über das Programm-Update aktuell. Wer schon ein ffmpeg installiert hat, kann es unter **Einstellungen → Programme** wählen.

## Was geht und was nicht

- **Geht:** alles lokal auf dem PC, Drucker im selben Netz, Filament von jeder Marke, eigene Shop-Links, Handy im Heimnetz (oder über Tailscale).
- **Geht nicht:** Verbindung über die Bambu-Cloud, automatische Preise aus Shops (die Links führen zum Shop oder Preisvergleich).
- **Daten:** Bestand und Einstellungen in `%APPDATA%\Materialmanager\daten.json`, tägliche Sicherung in `Sicherungen` (14 Tage), auf Wunsch zusätzlich in einen eigenen Ordner (z. B. NAS). Die Sicherung enthält auch Zugangscodes, PIN und Tokens, also nicht weitergeben. Aufnahmen standardmäßig unter `Videos\Materialmanager Aufnahmen`. Vorschaubilder, WebView2-Daten und Protokoll in `%LOCALAPPDATA%\Materialmanager`.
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
