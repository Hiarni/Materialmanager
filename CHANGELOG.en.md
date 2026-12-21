<div align="center">

<a href="CHANGELOG.md">Deutsch</a> &nbsp;·&nbsp; <b>English</b>

# Changes

[README](README.md)

</div>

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
