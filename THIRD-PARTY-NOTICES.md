# Third-party notices / Drittanbieter-Hinweise

Materialmanager itself is licensed under the [GNU General Public License v3.0](LICENSE). The release download also contains
the third-party software listed below, each under its own license.

Der Materialmanager selbst steht unter der [GNU General Public License v3.0](LICENSE). Der Download im Release enthält zusätzlich
die folgende Software anderer Hersteller, jeweils unter deren eigener Lizenz.

---

## FFmpeg

- **Included / Enthalten:** `ffmpeg.exe` from the unmodified **essentials build by Gyan Doshi**
  ([gyan.dev](https://www.gyan.dev/ffmpeg/builds/), `ffmpeg-<version>-essentials_build`, taken from the GitHub mirror
  [GyanD/codexffmpeg](https://github.com/GyanD/codexffmpeg) with a fixed version and SHA-256 from `ffmpeg-version.json`), embedded in `Materialmanager.exe` and unpacked
  to `%LOCALAPPDATA%\Materialmanager\ffmpeg` on first use of the camera. `ffplay.exe` and `ffprobe.exe` are not included.
  The exact version is shown in the app under *Einstellungen → Programme* and *Programm-Update*.
- **License / Lizenz:** GNU General Public License, version 3 (the build is configured with `--enable-gpl --enable-version3`).
  Full text: [licenses/GPL-3.0.txt](licenses/GPL-3.0.txt).
- **Source code / Quellcode:** [github.com/FFmpeg/FFmpeg](https://github.com/FFmpeg/FFmpeg) (the commit of each build is named in its
  `README.txt` at gyan.dev). The list of libraries, versions and licenses of each build is published at
  [gyan.dev/ffmpeg/builds](https://www.gyan.dev/ffmpeg/builds/). / Der Commit jedes Builds steht in dessen `README.txt`, die Liste
  der enthaltenen Bibliotheken bei gyan.dev.
- An ffmpeg that is already installed can be used instead (*Einstellungen → Programme → ffmpeg für die Kamera*). /
  Statt des mitgelieferten kann ein schon installiertes ffmpeg verwendet werden.

## .NET libraries / .NET-Bibliotheken

| Library / Bibliothek | Used for / Wofür | License / Lizenz |
|---|---|---|
| [.NET runtime](https://github.com/dotnet/runtime) and [Windows Forms](https://github.com/dotnet/winforms) | Program runtime / Laufzeit | MIT |
| [Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2) | Interface host / Oberfläche | BSD-3-Clause (Microsoft) |
| [MQTTnet](https://github.com/dotnet/MQTTnet) | Printer status / Druckerstatus | MIT |
| [FluentFTP](https://github.com/robinrodricks/FluentFTP) | Printer storage / Speicher des Druckers | MIT |

## Interface / Oberfläche

| Library / Bibliothek | Used for / Wofür | License / Lizenz |
|---|---|---|
| [Svelte](https://github.com/sveltejs/svelte) | Interface / Oberfläche | MIT |
| [three.js](https://github.com/mrdoob/three.js) | 3D view / 3D-Ansicht | MIT |
| [node-qrcode](https://github.com/soldair/node-qrcode) | QR codes on labels / QR-Codes auf Etiketten | MIT |
| [Bricolage Grotesque](https://github.com/ateliertriay/bricolage) via Fontsource | Headings / Überschriften | SIL Open Font License 1.1 |
| [Figtree](https://github.com/erikdkennedy/figtree) via Fontsource | Text / Fließtext | SIL Open Font License 1.1 |

## Printer error texts / Fehlertexte des Druckers

- The plain-language texts for the printer's error codes (HMS) come from Bambu Lab's public error list
  (`e.bambulab.com/query.php`, German). A copy is embedded in `Materialmanager.exe` so they also work offline; if enabled
  (*Einstellungen → Druck und Verbrauch*), the app refreshes the copy from that address at most once a month.
  The texts belong to Bambu Lab. / Die Klartexte zu den Fehlercodes des Druckers (HMS) stammen aus der öffentlichen Fehlerliste von
  Bambu Lab. Eine Kopie steckt in der EXE, damit sie auch ohne Internet gehen; eingeschaltet holt die App sie höchstens einmal im Monat
  neu von dort. Die Texte gehören Bambu Lab.

Not an official Bambu Lab product. / Kein offizielles Produkt von Bambu Lab.
