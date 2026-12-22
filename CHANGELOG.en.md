<div align="center">

<a href="CHANGELOG.md">Deutsch</a> &nbsp;·&nbsp; <b>English</b>

# Changes

[README](README.md)

</div>

## 0.4.1

- Three bug fixes: renaming brands and downloads from Firefox

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-3.svg" alt="3 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | A brand can now be renamed even if it only appeared on spools so far (after restoring a backup or taking over a spool from the AMS) |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | Firefox downloads are reported only once they are finished, and only once; empty placeholders no longer show up in the list |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | With “Report new print files” turned off, the app no longer shows a message either |

</details>

## 0.4.0

- Spools by brand and type: first the brands, then types such as PLA Basic or PETG HF, then the spools
- Create brands yourself with shop link, notes and types; a new brand also appears on its own with its first spool
- Manage nozzles and hotends: diameter, material, flow and state new, used, installed or retired, with print hours
- Install and remove nozzles with one click, with a notice when an installed nozzle has no spare; nozzles also in the tray menu
- Print files as one section with the tabs Archive, Queue and Downloads
- Downloads: new 3MF, STL and STEP files from the download folder go to the queue or the archive with one click, optionally with a notification
- Queue: choose its folder right on the page, drop area for dragging files in and an "Add files" button
- Customisable tables: show, hide, move, resize and sort columns; everything is saved
- Adjustable interface size (also Ctrl + Plus and Ctrl + Minus), row height and spool card size

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-1.svg" alt="1 bug fix – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Selected spool and file cards are no longer squashed into a thin strip |

</details>

## 0.3.1

- Six fixes: setup and updates, ffmpeg for the camera, notes when deleting and flush page edges

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-6.svg" alt="6 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | Setup no longer offers an install “for all users”, where updates from the app would fail |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | After an update from the app, Windows shows the new version under “Installed apps” |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Deleting a folder also removes the notes of the files inside it |
| <picture><img src="https://img.shields.io/badge/Camera-EC4899?style=flat-square" alt="Camera"></picture> | The first camera picture no longer fails when an ffmpeg update is cleaning up at the same time |
| <picture><img src="https://img.shields.io/badge/Settings-64748B?style=flat-square" alt="Settings"></picture> | The ffmpeg section of the settings loads faster |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Page header and content now end flush on the right, also with a scrollbar |

</details>

## 0.3.0

- ffmpeg for the camera picture is built in and unpacks itself on the first live picture, no separate download needed
- ffmpeg updates together with the app update, only after a checked SHA-256 hash
- ffmpeg can be chosen: Automatic (newest version), Bundled or an ffmpeg that is already installed
- Setup as the main download: installs for your own account without admin rights; the portable ZIP stays
- On wide screens the content sits in a centred column instead of at the left edge
- Quit button in the sidebar, closes the app completely
- Larger start window as long as no own size is saved; Reset uses the new size
- License is now GPL-3.0 (because of ffmpeg), notices for all third-party parts in THIRD-PARTY-NOTICES.md

## 0.2.0

- Program update with changelog in the settings: Automatic, Notify only or Off; installs signed packages only
- Tray icon with its own menu and print status, closing and minimizing to the tray
- Start with Windows, optionally quietly in the background
- The sidebar can be collapsed (Ctrl+B) and stays that way; the window size is saved and can be reset
- Own notification cards for finished or failed prints, low spools, due maintenance and updates, with quiet hours
- Drying: log per spool and a reminder after days open, depending on the material
- History per spool: usage, drying and stock changes in one list
- Own warning limit per spool and a shopping list with shop links to copy
- Maintenance plan per printer by print hours or days, with suggestions
- Rate prints (rejects count as failed) and electricity cost per print
- Scan a label: a barcode scanner opens the spool directly

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-14.svg" alt="14 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | The queue shows filament for 3MF files again and checks stock |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | A backup can be restored right after installation |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Large folders and copy actions no longer freeze the window |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Editing a spool keeps usage booked in the meantime |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | Booking a print is all or nothing, never twice |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | RFID spools are no longer created twice |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | Unreadable data file: notice with the way to a backup instead of a silent reset |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | Failed saves are retried, also on exit |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Notes and favourites survive moving and renaming folders |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | CSV import reads numbers with units and thousands separators |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Files fetched from the printer no longer pile up |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Interrupted downloads leave no partial files |
| <picture><img src="https://img.shields.io/badge/Camera-EC4899?style=flat-square" alt="Camera"></picture> | Camera error messages no longer show the access code |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Shop links without https:// work |

</details>

## 0.1.0

- First version: spools, filament catalog with shop links, files with previews, queue and archive, printers on the LAN, history and statistics
