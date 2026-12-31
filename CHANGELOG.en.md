<div align="center">

<a href="CHANGELOG.md">Deutsch</a> &nbsp;·&nbsp; <b>English</b>

# Changes

[README](README.md)

</div>

## 1.4.1

- 3 bug fixes, no new features
- Klipper: a print resumed after a power cut appears only once in the history
- Print queue: if a print was cancelled after all, its file returns from the archive

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-3.svg" alt="3 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | Klipper: a print resumed after a power cut appears only once in the history, even if the app only saw it heating up |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | If a print turns out to have been cancelled after all, its file returns from the archive to the print queue |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Spool panel: the spool pictures of the brand tiles no longer cover the panel, and the space between purchase date and shop is back |

</details>

## 1.4.0

- Bambu Lab “Read only”: status, slots and usage in the app while Bambu Handy and the cloud keep working, without LAN mode or developer mode
- “Search network” finds Bambu Lab printers on your home network and fills in IP address and serial number
- Klipper: prints that ran while the PC was off are added from the printer's history; filament is only deducted once you confirm
- Mark test prints: they do not count in the success rate, their filament and cost still do
- Filter history and statistics by printer
- Maintenance history: every completed task stays listed with date, print hours and note

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-3.svg" alt="3 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | Klipper: if the end of a print was only guessed after a gap, the printer's history corrects it, and wrongly booked filament returns to the spool |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | The result of a connection test only shows for the address that was tested |
| <picture><img src="https://img.shields.io/badge/Maintenance-F97316?style=flat-square" alt="Maintenance"></picture> | A print whose end is only noticed after “Done” no longer counts against the fresh maintenance |

</details>

## 1.3.1

- 18 bug fixes, no new features
- Klipper: a paused print no longer counts as two prints, so the usage is right again
- Printers without an AMS: if the loaded spool does not match the print's material, the app asks instead of booking wrongly
- Restoring a backup: deleted print plans do not come back, photos and print pictures are kept for another 14 days
- Cancelling and skipping objects only affect the print you were asked about; with Klipper, the app says when pause or cancel does not reach the printer

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-18.svg" alt="18 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | Klipper: a paused print stays one print instead of counting as a second one afterwards and deducting too much filament |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | Printers without an AMS: if the loaded spool does not match the print's material, the app asks instead of deducting silently |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | G-code of multi-colour prints shows the usage even if the last filaments are not used |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Klipper and PrusaLink: a print counts as finished even if its end was already confirmed on the display |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Files without usage details are downloaded from the printer only once during a print |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Klipper: if the printer cannot be reached, pause and cancel say so instead of reporting success |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Cancelling and skipping objects only affect the print you were asked about, also on the phone |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Fewer places or a different print system set: spools in places that are gone no longer count as loaded |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | The suggested AMS desiccant task now only appears for Bambu Lab |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Sign-in details only go to the printer you set up, even if it points to another address |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | If the PC was off when a print ended, the app asks whether it finished, even if no remaining time was shown last |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Weighed in the editor with the same result: a print still open is no longer deducted twice |
| <picture><img src="https://img.shields.io/badge/Backup-64748B?style=flat-square" alt="Backup"></picture> | Restoring a backup no longer brings back deleted print plans or starts anything on an occupied plate |
| <picture><img src="https://img.shields.io/badge/Backup-64748B?style=flat-square" alt="Backup"></picture> | After restoring a backup or with unreadable data, photos and print pictures are kept for 14 days |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | If a path is too long for the recycle bin, the app says exactly that |
| <picture><img src="https://img.shields.io/badge/Phone_page-14B8A6?style=flat-square" alt="Phone page"></picture> | Camera pictures on the phone are no longer fetched twice needlessly |
| <picture><img src="https://img.shields.io/badge/Camera-EC4899?style=flat-square" alt="Camera"></picture> | PrusaLink: a brief dropout no longer ends the live view |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | Tray icon: “not ready”, “busy” and “cancelled” instead of always “ready” |

</details>

## 1.3.0

- More printers: besides all Bambu Lab models now also Klipper (Voron, Creality K1 and K2, Qidi, Sovol, Elegoo Neptune 4 and others), Prusa via PrusaLink and printers with OctoPrint, with status, files, starting prints, camera and usage
- Connecting a printer: choose brand and model, and the app shows the fields and steps that fit
- Spool places for printers without AMS: assign the spool once, then every print is booked on it
- G-code from PrusaSlicer, Cura and others, including `.bgcode`: print time and filament are read, plus the preview if the file contains one
- “Warm” color scheme: a second light design in linen and brown, also for menu and notifications
- AMS units are named like the device, for example AMS Lite, AMS 2 Pro or AMS HT
- 1 bug fix

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-1.svg" alt="1 bug fix – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Appearance-8B5CF6?style=flat-square" alt="Appearance"></picture> | In the light color scheme, warnings, success and error texts, secondary texts and accent-colored text are easy to read, and sliders no longer have a black track |

</details>

## 1.2.0

- Stocktake: tick off spools per location or across the whole stock and weigh them right away if you like, on the PC or on your phone; at the end you see what is missing or off
- Spools on your phone: scan the label, then weigh, move or mark as empty
- Printer test: checks connection, commands, AMS, nozzles, storage and camera one after another, with a report without access data and, if you like, a recording of the messages of a whole print
- Starting a print: suggests the opened spool that is just enough for it
- Queue: shows which filament to load before which print and, if you like, reorders it so you swap less often
- Failed prints: note the reason; the statistics show with which type, brand or nozzle it piles up
- Price history: shopping list and spool show whether a price is good compared with what you paid before
- 2 bug fixes

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-2.svg" alt="2 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Printers with two nozzles: K-values for left and right no longer overwrite each other once the printer reports the side |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | If the AMS holds a spool with unknown filament, the previous spool no longer stays assigned |

</details>

## 1.1.0

- Brands: favourites always come first, the brand field lists all brands and adds a new one right there with “Add manufacturer”
- Empty refill spools: their own tab in stock, counted per brand; spools that run empty count on their own, a new refill takes one away again
- Nozzles have their own place in the sidebar, downloads are in the folder list of the print files
- Power cut: a resumed print stays one print; if the printer was off in between, the app asks whether the print finished
- Queue: sent plans can be removed, waiting ones show the reason
- ffmpeg only comes in a checked version with a fixed checksum
- 47 bug fixes

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-47.svg" alt="47 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | “Weigh instead” without entering a value no longer changes the remaining amount |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Switching from refill back to “With spool” restores the previous empty weight |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Materials with longer names (such as PETG-CF Pro) get the right temperatures |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | An emptied scale field no longer sets the rest to 0 |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | A zeroed scale and a too small net weight no longer distort amounts |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Deleting a drying entry restores the previous date |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | If the print file arrives exactly when the print ends, usage is no longer booked and asked for as well |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A paused print that was cancelled at the printer while the PC was off no longer counts as finished |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | If the printed share is unknown, the app asks instead of silently booking 0 g |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A new print no longer takes over progress and remaining time of the previous one (P1 and A1) |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Carbon and glass fibre count as different materials, support material gets its own slot first |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A manually chosen slot stays, a failed print only counts the printed time |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A print resumed after a power cut stays one print and is not booked twice |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A scheduled print survives closing the program while uploading and its start |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A guessed slot is no longer booked automatically, a manual K value stays |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Prints started from storage without a name are detected |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Time without power does not count as printing time, a spool swap meanwhile is noticed |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | If the printer was off in between, the app asks whether the print finished |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A sleeping NAS no longer holds up printer messages when a print starts |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | If the same file had finished before, a rejected scheduled print no longer counts as started |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | If another print is just being started, the scheduled one waits instead of failing |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Tidying the queue on a NAS no longer holds up printer messages |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Support material is not confused with regular filament, fast reordering stays in order |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Sent plans can be removed, waiting ones show the reason |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | The insert line is right when dragging down, rows wrap cleanly in a small window |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Typing quickly in search no longer starts a full scan for every letter |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | An interrupted copy no longer leaves half a file |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | The same folder under two paths is no duplicate, the list is right after the NAS returns |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Recordings and timelapses stay linked when moved |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | When moving to another drive the original is only removed once everything is copied |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | A download folder on the NAS refreshes once it is back |
| <picture><img src="https://img.shields.io/badge/Camera-EC4899?style=flat-square" alt="Camera"></picture> | A silent camera is reported instead of waiting forever |
| <picture><img src="https://img.shields.io/badge/Recording-EC4899?style=flat-square" alt="Recording"></picture> | Recordings of a printer that no longer exists are cleaned up |
| <picture><img src="https://img.shields.io/badge/Statistics-10B981?style=flat-square" alt="Statistics"></picture> | A running file no longer appears twice in the timeline, reversals no longer distort usage |
| <picture><img src="https://img.shields.io/badge/Maintenance-F97316?style=flat-square" alt="Maintenance"></picture> | Deleted prints keep their operating hours |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | After closing a window on top of another, Esc also works in the window below |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Shift+click no longer loses the selection when the first row is hidden |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Esc and Tab work in every dialog, dialogs stay open on errors |
| <picture><img src="https://img.shields.io/badge/Settings-64748B?style=flat-square" alt="Settings"></picture> | “Start with Windows” shows when it is disabled in Task Manager |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | ffmpeg: clear message without a connection, no wrong state while downloading |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | ffmpeg only comes in an approved version with a fixed checksum |
| <picture><img src="https://img.shields.io/badge/Backup-64748B?style=flat-square" alt="Backup"></picture> | “Back up now” after a restored state saves the good data instead of the damaged file |
| <picture><img src="https://img.shields.io/badge/Backup-64748B?style=flat-square" alt="Backup"></picture> | “Back up now” now reports when the data could not be saved just then |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | Numbers with three decimals in the English CSV export are no longer read back as thousands |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | Notice when saving keeps failing |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | If WebView2 is missing, the app really exits instead of running on invisibly |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | A crashed display offers to restart |

</details>

## 1.0.1

- 71 bug fixes, no new features
- Usage: the spool now comes from the printer instead of being guessed by colour; after a spool change or with an unreadable print file, the app asks instead of booking wrongly
- Spools: weighed amounts, empty weights and empty reusable spools stay correct after booking, duplicating and refills
- Files: deleting, moving and selecting only affect what is currently visible
- “Create as new spool” on an AMS slot works and assigns the spool right away

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-71.svg" alt="71 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | The usage list of a print is fetched from the printer several times, even after restarting the program |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | Undoing a booking no longer changes the remaining amount if the spool was weighed afterwards |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | If a print is booked after the spool was weighed, the weighed amount stays |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | AMS slots you chose also apply when the file has to be fetched from the printer |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | For prints from Bambu Studio, the spool comes from the printer’s report instead of the closest colour |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | If the printed file cannot be read, the app asks instead of booking the amount of a file with the same name |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | “1,000” entered by hand counts as a thousand grams, not one |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | If the printed file arrives after the print ends, an open booking window shows the correct amounts |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | If the PC was asleep when the print started, a spool change prompts a question instead of booking the wrong spool |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | If another file was printed while the connection was down, the running print no longer takes over its result and error message |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | If an empty spool is replaced in the same slot, the app asks how much came from which spool |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | If a print fails while the PC sleeps, the app asks for the amount instead of booking an old progress value |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | An assignment to a slot reported as empty stays until the printer reports the new details |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A newly assigned spool no longer takes over the K value of the previous one |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Removed spools are also detected with newer printer firmware, the slot no longer shows the old spool |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | With two nozzles, the app shows the slot of the nozzle that is printing |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | “Create as new spool” on an AMS slot works and assigns the spool to the slot right away |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Slots for 2.85 mm spools on the H3C are recognised correctly |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Adding several identical spools at once keeps the entered amount, location and dates |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | After clearing “Opened on”, the drying reminder works again |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | A full refill added by hand takes an empty reusable spool, so the number of empty spools stays correct |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Delete and the selection actions only affect spools that are currently visible |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Switching from refill to “With spool” gives the deducted empty reusable spool back |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Weighing in the edit window counts as weighed: a print booked later is not deducted again |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | “Weigh instead” without entering a weight no longer counts as weighing |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | The default empty weight is no longer remembered as the brand’s weight |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | When adding a spool, the remaining amount follows when you change the net weight |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | A refill keeps the reusable spool’s weight even if you then pick a filament from the list |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Empty reusable spools are counted correctly when duplicating, deleting and restoring |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Labels fit label printers and show the filament colour |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Tables saved from Excel keep special characters and purchase dates when imported |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | The weighed remainder is kept when another filament is picked from the list afterwards |
| <picture><img src="https://img.shields.io/badge/Shopping_list-F59E0B?style=flat-square" alt="Shopping list"></picture> | “Bought” uses the brand’s empty weight or your default weight instead of always 250 g |
| <picture><img src="https://img.shields.io/badge/Shopping_list-F59E0B?style=flat-square" alt="Shopping list"></picture> | Renaming a brand also applies to the shopping list and the empty spools |
| <picture><img src="https://img.shields.io/badge/Shopping_list-F59E0B?style=flat-square" alt="Shopping list"></picture> | Multi-colour filaments with the same first colour stay separate entries |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Title and designer of 3MF files are read reliably |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | After a search, deleting, moving and dragging only affect the visible selected files, also in Downloads |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Deleting while the NAS is off stops instead of removing only project, tags and note |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | If copying a folder fails, no partial copy is left behind |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Recording and time-lapse folders can no longer be renamed or deleted by accident |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Folders with write-protected files move completely to another drive |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | After “Printed” with archiving, the side panel closes and notes are no longer lost |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Clicking a folder ends search and filter and shows the folder |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Search results stay visible even if the last opened folder is unavailable |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | After a search, the folder shows its current contents |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Dragging large folders into the queue no longer freezes the window |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | The “material missing” warning takes into account that several prints can use several spools |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Files with several plates stay in the queue after the first plate |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | Deleting a history entry no longer removes the “plate still occupied” protection |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | If the printer becomes busy during the upload, the scheduled print keeps waiting instead of starting or failing |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | “Scheduled print waiting” is also announced if another error occurred before |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | Jobs cancelled on the printer appear as “cancelled” in the history, not as “failed” |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | If the print file could not be loaded from the printer, usage can still be booked |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | The CSV button only appears for prints, which is what it exports |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | Prints without a readable print file stay on the home page until their usage is booked |
| <picture><img src="https://img.shields.io/badge/Phone_page-14B8A6?style=flat-square" alt="Phone page"></picture> | The update notification on the phone arrives even if it is turned off on the PC |
| <picture><img src="https://img.shields.io/badge/Phone_page-14B8A6?style=flat-square" alt="Phone page"></picture> | The phone page shows “preparing” while the printer processes the file |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | A cancelled shutdown no longer replaces the program while it is running |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | After switching to “Notify only” or “Off”, an already downloaded update is no longer installed |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | The update notice appears once per version, not at every start |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | Notifications about maintenance, low spools and updates are no longer lost during quiet hours, they arrive afterwards |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | Starting with Windows works again after the EXE was moved and opened once |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | The tray menu keeps working after Alt+F4 |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | The tray shows “preparing” while the printer heats up |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | The tray immediately shows “No printer set up” once the last printer is deleted |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Esc in the command search only closes the search |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Shift+click in sorted tables selects exactly the visible rows in between |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Keyboard shortcuts no longer switch pages while a dialog is open |
| <picture><img src="https://img.shields.io/badge/Backup-64748B?style=flat-square" alt="Backup"></picture> | Settings now state that the backup file contains access codes, PIN and tokens |
| <picture><img src="https://img.shields.io/badge/Backup-64748B?style=flat-square" alt="Backup"></picture> | Restoring a backup in another language switches the interface right away |
| <picture><img src="https://img.shields.io/badge/Maintenance-F97316?style=flat-square" alt="Maintenance"></picture> | Due maintenance is checked hourly, not only at startup and after a print |

</details>

## 1.0.0

- Video recording during the print at full camera quality, with limits by days and size; plus photos after the first layer and at the end of the print, and the timelapse from the printer
- Printer error messages (HMS) as plain text in English and German
- Phone page in the home network with print status, camera picture and AMS, protected by a PIN, also reachable via Tailscale
- Notifications to your phone via ntfy or Telegram: print done or almost done, errors, spool running low
- Scheduled prints: start a file at a set time, with a check that the plate is clear
- Shopping list with shop, price, quantity and priority; refill or spool at a glance, empty reusable spools are counted
- K-value per spool, forecast of when a sort runs out, and cost per file and print
- Check the nozzle against the file before a print starts; skip single objects during a print
- Projects and tags for print files, duplicate files detected by content, backups also to a folder of your choice
- Command search with Ctrl + K, progress in the taskbar and a “part can come off” notice once the bed has cooled down
- Interface also in English, “About” section with a link to GitHub

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Materialmanager@main/docs/badges/fix-en-214.svg" alt="214 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | An empty spool brought back from the archive counts as empty again |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Saving in the spool editor keeps what the app changed meanwhile (location, status, K value) |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | PLA-CF no longer counts as PLA, PETG not as PET, PCTG not as PC |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Double-clicking when drying or weighing records only once |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | PET-GF no longer counts as PETG, automatic slot choice tells fibre materials apart |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | PPA-CF and PPS-CF get their own temperatures in the AMS instead of PP's; reference values for more fibre materials |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Duplicated spools don't take over the "AMS" location |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | New spool from an AMS slot: net and remaining weight match |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Bambu Studio profile for PA6-CF, PPA-CF, PCTG inherits the matching base profile instead of PLA |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | The AMS remaining amount no longer deducts usage twice: it only applies with “Don’t deduct” and is off by default |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Picking from the filament list while editing no longer resets the remaining amount to full |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Weighing with tare 0 saves what is shown |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | The spool editor flags cleared number fields instead of failing with a JSON error |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Decimals in temperature, maintenance and duration fields no longer cause an error |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | The low-stock notification and the spool list use the same limit |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Spools with a decimal remaining amount or empty weight can be saved again |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Empty spool weights per brand apply regardless of upper and lower case |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | K value and low-stock threshold accept any value |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Esc and Backspace no longer go back behind an open drawer or menu |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | Double-clicking Duplicate creates only one copy |
| <picture><img src="https://img.shields.io/badge/Spools-F59E0B?style=flat-square" alt="Spools"></picture> | CSV export and import keep whether a spool is a refill |
| <picture><img src="https://img.shields.io/badge/Shopping_list-F59E0B?style=flat-square" alt="Shopping list"></picture> | Restocking copies temperatures only from the same filament and never the location “AMS” |
| <picture><img src="https://img.shields.io/badge/Shopping_list-F59E0B?style=flat-square" alt="Shopping list"></picture> | Adding the same filament again keeps notes, priority, shop and article number |
| <picture><img src="https://img.shields.io/badge/Shopping_list-F59E0B?style=flat-square" alt="Shopping list"></picture> | Keeping an empty spool counts only once, clears the AMS slot and returns to the right reusable spool |
| <picture><img src="https://img.shields.io/badge/Shopping_list-F59E0B?style=flat-square" alt="Shopping list"></picture> | A refill no longer skews the learned spool weight of its brand |
| <picture><img src="https://img.shields.io/badge/Shopping_list-F59E0B?style=flat-square" alt="Shopping list"></picture> | Empty number fields, double-clicks and quick quantity clicks no longer cause errors or duplicates |
| <picture><img src="https://img.shields.io/badge/Shopping_list-F59E0B?style=flat-square" alt="Shopping list"></picture> | Empty spool names appear in the selected language, “1 empty reusable spool” in the singular |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Changing a printer no longer creates duplicate prints and bookings |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | In the print dialog, your own slot choice no longer jumps back |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Removing a printer during a print no longer leaves the print "running" forever |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | The material check subtracts what other colours already need from the same spool |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | After a connection gap no ghost print, and a restarted print of the same file counts separately |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Print duration no longer counts time without connection (maintenance, nozzle hours) |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Starting from the app only when the printer is free; a failed start no longer stays pending |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A spool just sent to the AMS stays assigned |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | After PC sleep the print duration is right, and a print that finished during the gap counts as finished |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Upload progress to the printer no longer jumps back |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A print first seen halfway through starts at the right time (duration and maintenance hours are correct) |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A print that finished while the PC was off counts as finished, with the right end time and full booking |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Stopping a print counts as cancelled, not as a failure |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A printer switched off no longer turns a cancel into "finished"; the app asks instead |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A print first seen while paused gets an estimated start time |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | The slot mapping of a start from the app is no longer lost with partial printer updates |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | “Part can come off” is dropped when the next print starts, late-detected print ends count for “busy at start time” |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | A serial number typed in lowercase now connects |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | “Show” after a camera photo opens the photo folder |
| <picture><img src="https://img.shields.io/badge/Printer-3B82F6?style=flat-square" alt="Printer"></picture> | Double-clicking “Load into queue” downloads only once |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | A scheduled print waits for the next try after a network error while uploading |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | A scheduled print only counts as started once the printer reports it, and names the real reason when it does not start |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | A scheduled print shows “sent to the printer” and is recognised as started even after a restart or sleep |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | Rejected uploads (printer full, no card) are reported right away |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | A scheduled print does not start if a print has finished since it was planned and the part may still be on the plate |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | If the printer is not connected at start time the plan retries later; without a confirmation it stays “sent” |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | A cancelled plan is no longer started, even while another plan is uploading |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | “Not started” is only decided once the printer reports again; a late start takes over the plan's plate and slots |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | Waiting times and print duration are right across the clock change |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | Waiting plans offer “Plate is clear” when a print has finished since planning |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | Prints that ran while the app was not watching appear in the history and hold scheduled prints |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | “Plate is clear” stays available until 30 minutes after the start time |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | If the connection drops after sending, the plan waits for confirmation |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | After waking up no plan starts before the printers have reported |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | A plan is still confirmed when the start is confirmed on the printer screen much later |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | A scheduled print now waits right after start-up until a part printed without the app is detected, instead of printing on top of it |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | While a scheduled start waits for confirmation on the printer, no other plan starts on the same printer |
| <picture><img src="https://img.shields.io/badge/Schedule-14B8A6?style=flat-square" alt="Schedule"></picture> | A scheduled print that did not start because another start was waiting names that reason |
| <picture><img src="https://img.shields.io/badge/Recording-EC4899?style=flat-square" alt="Recording"></picture> | The size limit no longer deletes earlier parts of the print that just finished |
| <picture><img src="https://img.shields.io/badge/Recording-EC4899?style=flat-square" alt="Recording"></picture> | If the recordings folder is unreachable the entry stays and the file is cleaned up later |
| <picture><img src="https://img.shields.io/badge/Recording-EC4899?style=flat-square" alt="Recording"></picture> | Entries of old or deleted recording folders go away again |
| <picture><img src="https://img.shields.io/badge/Recording-EC4899?style=flat-square" alt="Recording"></picture> | Cleanup and delete only remove the app's own recordings, never a foreign path from a backup |
| <picture><img src="https://img.shields.io/badge/Recording-EC4899?style=flat-square" alt="Recording"></picture> | Running recordings stop with a message before less than 5 GB are free |
| <picture><img src="https://img.shields.io/badge/Recording-EC4899?style=flat-square" alt="Recording"></picture> | Brief camera drop-outs no longer use up recording parts, recording resumes later |
| <picture><img src="https://img.shields.io/badge/Recording-EC4899?style=flat-square" alt="Recording"></picture> | A recording stopped by hand does not restart after the app restarts |
| <picture><img src="https://img.shields.io/badge/Recording-EC4899?style=flat-square" alt="Recording"></picture> | If the camera never delivers a picture, recording ends after 5 tries with the reason |
| <picture><img src="https://img.shields.io/badge/Camera-EC4899?style=flat-square" alt="Camera"></picture> | Switching the camera on and off quickly no longer leaves a hidden stream running |
| <picture><img src="https://img.shields.io/badge/Camera-EC4899?style=flat-square" alt="Camera"></picture> | The P1 and A1 camera no longer freezes silently after a Wi-Fi dropout |
| <picture><img src="https://img.shields.io/badge/Camera-EC4899?style=flat-square" alt="Camera"></picture> | Quitting no longer restarts the live camera |
| <picture><img src="https://img.shields.io/badge/Camera-EC4899?style=flat-square" alt="Camera"></picture> | Camera view (H2/H3C/X1) no longer freezes after sleep |
| <picture><img src="https://img.shields.io/badge/Camera-EC4899?style=flat-square" alt="Camera"></picture> | ffmpeg is only picked automatically from protected folders (no foreign file from C:\ffmpeg or PATH) |
| <picture><img src="https://img.shields.io/badge/Camera-EC4899?style=flat-square" alt="Camera"></picture> | The live view stops when the window goes to the notification area |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | File lists no longer fail after an archived file was deleted outside the app and printed again |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Copying a folder into itself no longer runs forever |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A 3MF with invalid numbers ("nan") no longer breaks lists and saving |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | The configured queue, archive and downloads folders can no longer be renamed, moved or deleted by accident |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A library on a NAS no longer slows down the start, folder watching restarts after a dropout |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Archiving no longer creates a new copy of the preview image |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A file that was unreadable once (e.g. still being copied) no longer stays "not sliced" |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | For files with several plates, overview and files show time and weight of the printed plate |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Wireframe and colour change in the 3D view work again |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Deleting on a NAS asks first, as there is no recycle bin there |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Folders can be moved between drives |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A brief read error (file still open) no longer sticks as “not sliced” |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A note in the file panel is no longer lost when archiving, queueing or renaming |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | The move picker always shows the chosen folder |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Less load on the NAS: file index and downloads only check what changed |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A print sent from Bambu Studio is linked to the queued file, not to an old copy in the archive |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | The queue order is kept when the NAS is off |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Bambu G-code shows the total print time |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A new downloads folder shows the right files right away |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | The drop area disappears after dropping files |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Old previews are cleaned up, photos are stored as small previews |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Search also finds the newest files when there are many matches |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Queue and archive inside the library are scanned only once (faster on a NAS) |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Copy, move and saving a brand can't be triggered twice |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Downloads show the time and weight of the first plate like everywhere else |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | After printing, a file isn't archived while a scheduled print still needs it |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A switched-off NAS no longer slows down closing, projects and tags |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Search no longer matches every file when the word is part of the library folder |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | G-code with a JPG or PNG preview gets a thumbnail |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Switching files no longer puts the note or star on the wrong file |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A brief read error on the NAS no longer reports “not sliced” |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | With the archive inside the queue folder, printed files no longer show up in the queue |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Folders with many subfolders open much faster on a NAS |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | With a type filter active, deleted and moved files leave the list right away |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A late load error of the previous file no longer hides the details of the new one |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A library at a drive root (Z:\) no longer renames files when moving |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Queue and downloads show “not readable right now” instead of “not sliced” |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Moving across drives reports when the original was left behind |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Choosing a folder no longer freezes while the NAS is off |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Deleting on a USB stick or SD card warns that there is no Recycle Bin |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A crafted 3MF no longer hangs the 3D preview |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | If the original stays behind when moving, everything stays as it was; auto-archive reports failures |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Renaming a file in the downloads folder no longer announces a new download |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | File details and the print dialog show “not readable” while the NAS sleeps |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Delete in a drop-down no longer deletes files |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Crafted 3MF files no longer hang the 3D preview |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Read-only files can be moved across drives without leftover copies |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | When a NAS drops out, watching is retried every 5 minutes |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Deleting asks before something is removed permanently because it does not fit into the Recycle Bin |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Moving across drives no longer loses the file when the NAS reports an error while deleting |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | A custom downloads folder on a NAS or USB drive that is missing at start-up is retried after 5 minutes |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Moving across drives reports when the original sits on an unreachable NAS instead of saying “moved” |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Dropping in search or project view no longer moves files into the hidden folder |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Files dropped from Explorer are always copied, the original stays |
| <picture><img src="https://img.shields.io/badge/Files-0EA5E9?style=flat-square" alt="Files"></picture> | Shortcuts don't fire with the spool drawer open, searching in a project shows the result count |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Saving settings no longer resets the queue order |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Scheduled prints are visible even when the queue is empty |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Only model files go into the print queue, no folders or ZIPs |
| <picture><img src="https://img.shields.io/badge/Queue-8B5CF6?style=flat-square" alt="Queue"></picture> | Dropping a folder on the print queue adds all models inside |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | If the downloads folder is inside the library, new files are still reported |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | Fixed a rare crash while detecting new downloads |
| <picture><img src="https://img.shields.io/badge/Downloads-0EA5E9?style=flat-square" alt="Downloads"></picture> | Double-clicking “Print queue” moves a file only once |
| <picture><img src="https://img.shields.io/badge/Nozzles-F97316?style=flat-square" alt="Nozzles"></picture> | Brass, copper and nozzles entered in English are flagged for CF/GF |
| <picture><img src="https://img.shields.io/badge/Nozzles-F97316?style=flat-square" alt="Nozzles"></picture> | The diameter filter no longer sticks after deleting |
| <picture><img src="https://img.shields.io/badge/Nozzles-F97316?style=flat-square" alt="Nozzles"></picture> | New nozzle: an empty hours field no longer shows an error, “New” stores no hours |
| <picture><img src="https://img.shields.io/badge/Maintenance-F97316?style=flat-square" alt="Maintenance"></picture> | Maintenance tasks and nozzle hours keep counting after 3000 prints |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | If a spool is deleted during a print, the end of the print still runs fully and the usage is offered for booking |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | Cancelled prints book the right share, also after restarting the app |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | Prints from Bambu Studio no longer use a local file with the same name, usage is right |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | An unsliced file with the same name on the printer no longer wipes the consumption |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | The booking window after a failed print shows only the printed share |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | If only archiving fails after "Printed", nothing is booked twice |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | If the AMS switches to a backup spool mid-print, the app asks instead of booking everything on the first spool |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | The booking dialog counts only filaments with a spool; prints recorded without a spool don't wait for a booking |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | A print last seen while heating up: ask instead of booking 0 g |
| <picture><img src="https://img.shields.io/badge/Usage-10B981?style=flat-square" alt="Usage"></picture> | Taking back the last booking of a print lets you book it again |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | Manually logged prints and new spools get local time, not UTC |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | "Failed", success rate and waste follow the same rule everywhere |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | The history stays smooth even with thousands of prints |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | CSV export opens with correct numbers in German Excel |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | The booking dialog books at least one copy and at most 100 % |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | “Not booked” counts within the selected period |
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | Booking and printing show a read error instead of endless “Reading file …” |
| <picture><img src="https://img.shields.io/badge/Statistics-10B981?style=flat-square" alt="Statistics"></picture> | Usage is counted the same everywhere, corrections from weighing and RFID no longer count as usage |
| <picture><img src="https://img.shields.io/badge/Statistics-10B981?style=flat-square" alt="Statistics"></picture> | Statistics and nozzle hours use all prints, not just the newest |
| <picture><img src="https://img.shields.io/badge/Phone_page-14B8A6?style=flat-square" alt="Phone page"></picture> | A new PIN reliably rejects pending logins with the old PIN and lifts the login lock |
| <picture><img src="https://img.shields.io/badge/Phone_page-14B8A6?style=flat-square" alt="Phone page"></picture> | Camera pictures on the phone no longer load the PC several times, “Reachable at” shows only home network addresses |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Inputs can be left empty, e.g. to remove a location or project |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | File note, printer storage and settings: older responses no longer overwrite newer ones |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Spool history texts appear translated in English |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | Escape in a context menu no longer also closes the side panel |
| <picture><img src="https://img.shields.io/badge/Interface-8B5CF6?style=flat-square" alt="Interface"></picture> | “List” also copies sorts from the forecast |
| <picture><img src="https://img.shields.io/badge/Security-EF4444?style=flat-square" alt="Security"></picture> | Folders, slicer and ffmpeg are only taken from the app's own picker; Open only works for models, images and folders |
| <picture><img src="https://img.shields.io/badge/Security-EF4444?style=flat-square" alt="Security"></picture> | Opening never starts a program, even for paths without an extension; foreign paths are not touched |
| <picture><img src="https://img.shields.io/badge/Security-EF4444?style=flat-square" alt="Security"></picture> | “Show in Explorer” only takes existing files and can no longer be abused to launch programs |
| <picture><img src="https://img.shields.io/badge/Security-EF4444?style=flat-square" alt="Security"></picture> | The open block also checks files behind 8.3 short names |
| <picture><img src="https://img.shields.io/badge/Security-EF4444?style=flat-square" alt="Security"></picture> | The folder dialog recognises every spelling of network paths |
| <picture><img src="https://img.shields.io/badge/Security-EF4444?style=flat-square" alt="Security"></picture> | The interface can no longer download files through the browser |
| <picture><img src="https://img.shields.io/badge/Security-EF4444?style=flat-square" alt="Security"></picture> | “Show in Explorer” no longer signs in to foreign servers |
| <picture><img src="https://img.shields.io/badge/Security-EF4444?style=flat-square" alt="Security"></picture> | Saving from the interface only writes CSV and JSON files |
| <picture><img src="https://img.shields.io/badge/Security-EF4444?style=flat-square" alt="Security"></picture> | ffmpeg from folders any account can write to only when chosen yourself |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | Import only accepts real backups, another JSON file no longer wipes data |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | If the data file is briefly locked at start, the app no longer overwrites it with empty data |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | Broken data file: the state before the last change is loaded |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | Saving survives a power cut (written fully to disk before renaming) |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | Backups with missing lists no longer crash the app on every start |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | Restoring a backup reads the chosen file itself and keeps this PC's slicer and ffmpeg |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | If saving fails on exit, the newer state is loaded on the next start |
| <picture><img src="https://img.shields.io/badge/Data-64748B?style=flat-square" alt="Data"></picture> | A restored data file is saved and backed up right away |
| <picture><img src="https://img.shields.io/badge/Backup-64748B?style=flat-square" alt="Backup"></picture> | “Back up now” no longer overwrites the day's backup |
| <picture><img src="https://img.shields.io/badge/Backup-64748B?style=flat-square" alt="Backup"></picture> | An unreadable data file is no longer stored as a backup |
| <picture><img src="https://img.shields.io/badge/Backup-64748B?style=flat-square" alt="Backup"></picture> | Restoring a backup keeps this PC's list of recordings |
| <picture><img src="https://img.shields.io/badge/Settings-64748B?style=flat-square" alt="Settings"></picture> | Choosing your own ffmpeg saves the full path again |
| <picture><img src="https://img.shields.io/badge/Settings-64748B?style=flat-square" alt="Settings"></picture> | If autostart cannot be changed, the other settings are still applied |
| <picture><img src="https://img.shields.io/badge/Settings-64748B?style=flat-square" alt="Settings"></picture> | Settings changed quickly no longer jump back |
| <picture><img src="https://img.shields.io/badge/Settings-64748B?style=flat-square" alt="Settings"></picture> | Saving settings no longer discards newly added locations |
| <picture><img src="https://img.shields.io/badge/Settings-64748B?style=flat-square" alt="Settings"></picture> | Clearing a number field no longer saves 0 |
| <picture><img src="https://img.shields.io/badge/Settings-64748B?style=flat-square" alt="Settings"></picture> | Restoring a backup keeps this PC’s autostart and applies language, tray, zoom and colours right away |
| <picture><img src="https://img.shields.io/badge/Settings-64748B?style=flat-square" alt="Settings"></picture> | A rejected save restores the saved state instead of blocking everything after it |
| <picture><img src="https://img.shields.io/badge/Settings-64748B?style=flat-square" alt="Settings"></picture> | Saving a backup and reading/saving CSV no longer freeze the window |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | The app no longer holds up Windows shutdown, a downloaded update is installed on the way |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | Autostart notices when it was disabled in Task Manager, a locked registry no longer stops the app from starting |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | A maximised window stays maximised, also when quitting from the tray; an unplugged monitor is detected |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | If the interface crashes, it reloads instead of staying blank |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | Confirmations like "Delete?" respond correctly to Esc and Enter |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | Durations like "1 h 60 min" show as "2 h" |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | If the interface fails to start, a message appears instead of an invisible app |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | If shutdown is cancelled, the app stays reachable in the notification area |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | On exit, recordings and printers are closed cleanly first |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | The "spool running low" notice appears only once |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | Explorer and system libraries are loaded only from the Windows folder |
| <picture><img src="https://img.shields.io/badge/App-64748B?style=flat-square" alt="App"></picture> | The English interface shows the changelog and news in English |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | If replacing the app fails during an update, the previous version starts again |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | A stalled download stops after 60 seconds with a message (update, ffmpeg) |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | Installing ffmpeg no longer freezes the window |

</details>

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
