<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="README.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="112" alt="Materialmanager">

# Materialmanager

**Filament, models and 3D printers in one place. Fully local, no account.**

For Bambu Lab, Klipper, Prusa and OctoPrint

Spools by brand and type · shopping list with refills · nozzles and hotends · print files with archive, print queue and downloads · printers on the home network with video recording · phone page · usage, costs and maintenance

![Version](https://img.shields.io/github/v/release/Hiarni/Materialmanager?label=Version&color=F2A33A)
![Windows](https://img.shields.io/badge/Windows-11-0078d4?logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0naHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmcnIHZpZXdCb3g9JzAgMCAyNCAyNCcgZmlsbD0nd2hpdGUnPjxwYXRoIGQ9J00zIDNoMThhMSAxIDAgMCAxIDEgMXYxMmExIDEgMCAwIDEtMSAxaC03djJoM3YySDd2LTJoM3YtMkgzYTEgMSAwIDAgMS0xLTFWNGExIDEgMCAwIDEgMS0xem0xIDJ2MTBoMTZWNXonLz48L3N2Zz4%3D&logoColor=white)
![.NET](https://img.shields.io/badge/.NET_10-WebView2-512bd4?logo=dotnet&logoColor=white)
![License](https://img.shields.io/badge/License-GPL--3.0-f5a623)

[**Download**](../../releases/latest) · [**All versions**](../../releases) · [**Changes**](CHANGELOG.en.md)

<sub>Windows 11 (64-bit) · setup or portable EXE, no admin rights · no cloud, no account · interface in English and German</sub>

</div>

![Overview with filament band, notices, printer and print queue](docs/screenshots/home.png)

## Quick start

1. From [Releases](../../releases/latest) run the **setup** (`Materialmanager-Setup-…exe`, installs for your own account) or unzip the **ZIP** (portable) and start `Materialmanager.exe`.
2. Under **Spools** add your first spools: pick brand and filament from the list, enter the weight. The brand then shows up as its own tile.
3. Under **Print files → Archive** add the folder with your 3D models (default: `Documents\3D-Druck`).
4. Optionally connect your printer on the home network under **Printers** (see below).

> On a SmartScreen warning: *More info* → *Run anyway*.

## Features

### Filament

| | |
|---|---|
| **Spools** | Sorted by brand and type or all at once, as shelf or table. Remaining grams and meters, weighing with empty-spool weight per brand, locations, prices, QR labels, CSV export and import |
| **Brands and filaments** | Common filaments from Bambu Lab, Sunlu, eSun, Polymaker, Elegoo, Prusament and more to pick from, plus your own brands and types. Favorites come first, one shop link per spool for reordering |
| **Running low** | Warning limit for all or per spool and a forecast of when a type runs out; onto the shopping list with one click |
| **Shopping list** | Quantity, price, shop link and priority, grouped by shop, brand or material. Shows whether a price is good compared with your own purchases; bought items become spools in stock |
| **Refills** | Refills without a spool stand out at once by color and shape. Empty reusable spools are counted per brand on their own; warning when more refills are coming than empty spools are at hand |
| **Stocktake** | Tick off and weigh spools per location or across the whole stock, on the PC or with your phone at the shelf; at the end you see what is missing or off |
| **Drying** | Log per spool, reminder after days open depending on the material, AMS humidity |

### Print files

| | |
|---|---|
| **Archive** | Large previews from 3MF and G-code, 3D view for 3MF and STL, search, notes, projects and tags, cost per file, duplicate files detected by content |
| **Print queue** | Plain folders on disk, drag files in and order them, then into the archive. Checks whether the filament suffices, shows what to load before which print and reorders for fewer swaps if you like |
| **Schedule** | Start a file at a set time; before that the app checks that the printer is free and nothing is left on the plate |
| **Downloads** | New 3MF, STL and STEP files from the download folder, one click to the print queue or the archive |

### Printers

| | |
|---|---|
| **Printers** | All Bambu Lab models, plus Klipper, PrusaLink and OctoPrint. Status, temperatures, camera, pause, cancel, speed, light, skip objects, printer storage, printer errors as plain text. What is available depends on the printer |
| **AMS and starting prints** | Slots linked to spools and K value, own spool places without AMS. Before the start the app checks the nozzle and suggests the opened spool that is still enough |
| **Recordings** | Video during the print at full camera quality, photos after the first layer and at the end, timelapse from the printer; old ones go after days or by size |
| **Nozzles** | Installed hotends and spare nozzles with diameter, material, flow, state and print hours, install and remove with one click, notice when a spare is missing |
| **Maintenance** | Tasks per printer by print hours or days, with suggestions, a notice when due and a history |
| **Test printer** | Checks connection, commands, AMS, nozzles, storage and camera one after another; report without access data to pass on |

### Usage and history

| | |
|---|---|
| **Usage** | Booked from the file after each print, partially on cancel. After a spool change, wrong material, an unclear amount or a power cut the app asks. Klipper prints that ran without the PC are added later |
| **History** | Prints with rating, filter by printer, history per spool. Statistics by month, material and color with material and electricity costs; failed prints with a reason, broken down by type, brand and nozzle |

### Phone and app

| | |
|---|---|
| **Phone** | Own page in the home network, protected by a PIN, also via Tailscale: print status, camera picture and AMS; scan a label, then weigh, move or mark as empty. Notifications to your phone via Discord, ntfy or Telegram |
| **Notification area and cards** | Menu with print status, start with Windows, progress in the taskbar. Cards for finished or failed prints, “Part can be removed”, low spools, maintenance and updates, with quiet hours |
| **Customize** | Table columns, color scheme dark, light or warm with your own accent color, interface size, English or German, command search with Ctrl + K; everything is saved and can be reset |
| **Updates** | Checks for new versions, shows the changelog and installs signed packages only |

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/screenshots/spools.png" alt="Spools by brand"><br><sub><b>Spools by brand</b></sub></td>
<td width="50%"><img src="docs/screenshots/shopping.png" alt="Shopping list with refills"><br><sub><b>Shopping list with refills</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/files.png" alt="Archive with previews"><br><sub><b>Archive with previews</b></sub></td>
<td width="50%"><img src="docs/screenshots/queue.png" alt="Print queue"><br><sub><b>Print queue</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/printers.png" alt="Printer with AMS slots"><br><sub><b>Printer with AMS slots</b></sub></td>
<td width="50%"><img src="docs/screenshots/history.png" alt="History with rating and costs"><br><sub><b>History with rating and costs</b></sub></td>
</tr>
</table>

<details>
<summary><b>More pictures</b></summary>

<br>

<table>
<tr>
<td width="50%"><img src="docs/screenshots/brand.png" alt="Types of one brand"><br><sub><b>Types of one brand</b></sub></td>
<td width="50%"><img src="docs/screenshots/emptyspools.png" alt="Empty refill spools"><br><sub><b>Empty refill spools</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/stocktake.png" alt="Stocktake of a shelf"><br><sub><b>Stocktake of a shelf</b></sub></td>
<td width="50%" align="center"><img src="docs/screenshots/phone.png" width="250" alt="Weighing and moving a spool on the phone"><br><sub><b>Weighing and moving a spool on the phone</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/downloads.png" alt="Downloads"><br><sub><b>Downloads</b></sub></td>
<td width="50%"><img src="docs/screenshots/nozzles.png" alt="Nozzles and hotends"><br><sub><b>Nozzles and hotends</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/setup-bambu.png" alt="Bambu Lab: search and read only"><br><sub><b>Bambu Lab: search and read only</b></sub></td>
<td width="50%"><img src="docs/screenshots/setup.png" alt="Connecting a printer, here with Klipper"><br><sub><b>Connecting a printer, here with Klipper</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/maintenance.png" alt="Maintenance with history"><br><sub><b>Maintenance with history</b></sub></td>
<td width="50%"><img src="docs/screenshots/warm.png" alt="Warm color scheme"><br><sub><b>Warm color scheme</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/settings.png" alt="Settings"><br><sub><b>Settings</b></sub></td>
<td width="50%" align="center"><img src="docs/screenshots/tray-menu.png" width="272" alt="Notification area menu"><br><br><img src="docs/screenshots/toast.png" width="368" alt="Notification card"><br><sub><b>Notification area and card</b></sub></td>
</tr>
</table>

</details>

## Connecting a printer

Choose brand and model under **Printers → Connect printer**. The app then shows the fields and steps that fit and tests the connection.

### Bambu Lab

First choose what the app may do:

| | **Read only** | **Read and control** |
|---|---|---|
| On the printer | LAN mode can stay off | **LAN mode** and **developer mode** on |
| Bambu Handy and cloud | keep working | phone app only on the same network, no cloud |
| In the app | status, AMS slots, usage and history | plus start prints, pause, cancel, light, write to slots |

**Search network** fills in IP address and serial number, the printer shows the access code under *Settings → Network*. You can also enter everything by hand. The app uses MQTT (port 8883), FTPS (port 990) and for the camera RTSPS (port 322) or port 6000.

- “Read only” is new since 1.4.0 and not yet checked on a real printer. **Test connection** shows whether your firmware allows it.
- Whether the **H3C** offers developer mode like the H2D and H2C is not confirmed yet.

### Klipper, Prusa and OctoPrint

| System | Printers | What to enter |
|---|---|---|
| **Klipper** (Moonraker) | Voron, RatRig, Creality K1, K2 and Ender-3 V3, Qidi, Sovol, Elegoo Neptune 4 and others | Address as for Mainsail or Fluidd, API key only if the printer asks for it |
| **PrusaLink** | CORE One, XL, MK4S, MK4, MK3.9, MK3.5, MINI+ | Address and password from *Settings → Network → PrusaLink* |
| **OctoPrint** | any printer connected to it | Address and API key |

- These printers do not report which spool is loaded. Assign it once on the printer page, then every print is booked on it. If its material does not match the print, the app asks first.
- They print G-code from your own slicer, PrusaLink also `.bgcode`.
- Printers with their own closed protocols do not work, for example Elegoo Centauri Carbon, FlashForge or Anycubic Kobra 3 and S1.
- New since 1.3.0 and so far only tested against simulated servers, not yet on a real printer. Please stay with the first print and report problems as an [issue](../../issues).

### Camera, and working without a connection

Without a connection everything works except live status, camera, recordings and printing directly. Usage is then booked via “Printed” in the print queue.

For the camera of the H2 and H3 models the app brings its own `ffmpeg` (build by gyan.dev, a checked version with a fixed checksum) and keeps it current through the app update. If you already have an ffmpeg installed, you can pick it under **Settings → Programs**.

## What works and what doesn't

- **Works:** everything locally on the PC, printers on the same network, filament from any brand, your own shop links, phone in the home network (or via Tailscale).
- **Doesn't:** connecting through the Bambu cloud, automatic prices from shops (the links lead to the shop or a price comparison).
- **Data:** stock and settings in `%APPDATA%\Materialmanager\daten.json`, previews and log in `%LOCALAPPDATA%\Materialmanager`, recordings under `Videos\Materialmanager Aufnahmen` (can be changed).
- **Backup:** daily into the folder `Sicherungen` next to the data (14 days, adjustable), optionally also to a folder of your choice, e.g. on a NAS. It also contains access codes, PIN and tokens, so do not share it.
- **Updates** are only installed when the release signature matches. Without internet everything keeps working except the update check.

## License and legal

GNU General Public License v3.0, see [LICENSE](LICENSE). ffmpeg (GPL-3.0, build by gyan.dev) is included for the camera; notices for all third-party parts in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Not an official product of Bambu Lab, Prusa or any other printer maker. Brand and product names belong to their owners and are used for description only.

## Building

Requirements: .NET 10 SDK, Node.js. For the bundled ffmpeg create `ffmpeg\ffmpeg-bundle.zip` with `ffmpeg.exe` and `version.txt` (the workflow builds it from the gyan.dev essentials build, version and checksum are in `ffmpeg-version.json`); without it the app uses an installed ffmpeg. The setup is built by Inno Setup 6 from `installer\Materialmanager.iss`.

```powershell
cd web
npm ci
npm run build
cd ..
dotnet test tests\Materialmanager.Tests
dotnet publish src\Materialmanager\Materialmanager.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist
```

Result: `dist\Materialmanager.exe`, a single file. Setup: `iscc /DAppVersion=<version> /DSourceDir=..\dist installer\Materialmanager.iss`.

- `src/Materialmanager`: Windows app (.NET 10, WinForms with WebView2). Data, files, connection to Bambu Lab (MQTTnet, FluentFTP), Klipper, PrusaLink and OctoPrint (HTTP), camera, notification area, updates.
- `web`: interface (Svelte 5, Vite, three.js), embedded into the EXE. `npm run dev` also runs without the app, then with sample data.
- `MM_DEVTOOLS=1` enables the developer tools in the app, `MM_DEBUG=1` writes JavaScript errors to the log.
