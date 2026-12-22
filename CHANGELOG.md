<div align="center">

<b>Deutsch</b> &nbsp;·&nbsp; <a href="CHANGELOG.en.md">English</a>

# Änderungen

[README](README.md)

</div>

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
