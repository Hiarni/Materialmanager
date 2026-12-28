using System.Text.RegularExpressions;

namespace Materialmanager.Util;

/// <summary>
/// Sprache für Texte, die das Programm selbst zeigt (Hinweiskarten, Infobereich, Handy-Hinweise, Fehlermeldungen).
/// Die Oberfläche übersetzt sich selbst; hier stehen Deutsch und Englisch direkt nebeneinander.
/// </summary>
public static class Tr
{
    private static volatile bool _en;

    public static bool En => _en;

    public static void Set(string? lang) => _en = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase);

    public static string T(string de, string en) => _en ? en : de;

    /// <summary>
    /// Fehlermeldung für die Oberfläche: Meldungen des Programms stehen im Code auf Deutsch und werden hier
    /// einmal zentral übersetzt, bevor sie als Hinweis erscheinen. Unbekannte Texte (z. B. von Windows) bleiben.
    /// </summary>
    public static string Message(string de)
    {
        if (!_en || string.IsNullOrEmpty(de)) return de;
        if (Messages.TryGetValue(de, out var en)) return en;
        foreach (var (re, f) in Patterns)
        {
            var m = re.Match(de);
            if (m.Success) return f(m);
        }
        return de;
    }

    private static readonly (Regex, Func<Match, string>)[] Patterns =
    [
        (new(@"^Unbekannte Funktion: (.+)$"), m => $"Unknown function: {m.Groups[1].Value}"),
        (new(@"^Zu dieser Marke gehören noch (\d+) Spulen?\. Erst diese löschen oder einer anderen Marke zuordnen\.$"),
            m => $"This brand still has {m.Groups[1].Value} spool(s). Delete them or assign them to another brand first."),
        (new(@"^Die Marke „(.+)“ gibt es schon\.$"), m => $"The brand “{m.Groups[1].Value}” already exists."),
        (new(@"^Sicherung nach (.+) fehlgeschlagen: (.*)$"), m => $"Backup to {m.Groups[1].Value} failed: {m.Groups[2].Value}"),
        (new(@"^Das Update hat nicht die erwartete Version (.+)\. Es wurde nichts geändert\.$"), m => $"The update does not have the expected version {m.Groups[1].Value}. Nothing was changed."),
        (new(@"^Die Fehlerliste von Bambu Lab ließ sich nicht laden: (.*)$"), m => $"Could not load Bambu Lab's error list: {m.Groups[1].Value}"),
        (new(@"^Der Drucker lehnt ab: (.*)$", RegexOptions.Singleline), m => $"The printer refuses: {m.Groups[1].Value}"),
        (new(@"^Der Drucker antwortet mit Fehler (\d+)\.$"), m => $"The printer replies with error {m.Groups[1].Value}."),
        (new(@"^Die Kamera antwortet mit Fehler (\d+)\. Adresse der Kamera prüfen\.$"), m => $"The camera replies with error {m.Groups[1].Value}. Check the camera address."),
        (new(@"^Handy-Hinweis nicht zugestellt: (.*)$"), m => $"Phone notification not delivered: {m.Groups[1].Value}"),
    ];

    private static readonly Dictionary<string, string> Messages = new()
    {
        ["Die Adresse des Druckers ist ungültig."] = "The printer address is invalid.",
        ["Das kann dieser Drucker über seine Verbindung nicht."] = "This printer cannot do that over its connection.",
        ["Diesen Namen gibt es im Netzwerk nicht. Bitte die IP-Adresse eintragen."] = "This name does not exist on the network. Please enter the IP address.",
        ["Der Drucker ist unter dieser Adresse nicht erreichbar. Adresse, Port und Netzwerk prüfen."] = "The printer cannot be reached at this address. Check address, port and network.",
        ["Die Antwort ist zu groß. Bitte die Adresse prüfen."] = "The reply is too large. Please check the address.",
        ["Keine Antwort vom Drucker."] = "No reply from the printer.",
        ["Keine Antwort vom Drucker. Adresse prüfen und ob er eingeschaltet ist."] = "No reply from the printer. Check the address and whether it is turned on.",
        ["Unter dieser Adresse antwortet etwas anderes. Bitte Drucksystem, Adresse und Port prüfen."] = "Something else answers at this address. Please check system, address and port.",
        ["Anmeldung abgelehnt: Benutzer und Passwort prüfen (am Drucker unter Einstellungen → Netzwerk → PrusaLink)."] = "Sign-in rejected: check user and password (on the printer under Settings → Network → PrusaLink).",
        ["Zugriff verweigert: Der API-Schlüssel fehlt, ist falsch oder darf das nicht."] = "Access denied: the API key is missing, wrong or not allowed to do this.",
        ["Der Drucker kennt das nicht (404)."] = "The printer does not know this (404).",
        ["Der Drucker ist dafür gerade nicht bereit."] = "The printer is not ready for this right now.",
        ["Das Hochladen ist stehen geblieben."] = "The upload stalled.",
        ["Am Drucker steckt kein USB-Stick, oder er ist nicht lesbar."] = "There is no USB drive in the printer, or it cannot be read.",
        ["Es läuft gerade kein Druck."] = "No print is running right now.",
        ["Der Drucker meldet kein Licht."] = "The printer reports no light.",
        ["Diese Objekte kennt der Drucker nicht mehr. Bitte neu öffnen."] = "The printer no longer knows these objects. Please reopen.",
        ["Inzwischen läuft ein anderer Druck. Bitte noch einmal ansehen."] = "Another print is running by now. Please take another look.",
        ["Der Drucker verweist auf ein anderes Gerät. Das wird nicht abgerufen."] = "The printer points to a different device. It will not be contacted.",
        ["Aus einer Sicherung eingespielt. Bitte die Druckplatte prüfen und neu planen."] = "Restored from a backup. Please check the build plate and schedule again.",
        ["Der Pfad ist zu lang für den Papierkorb. Bitte Datei oder Ordner kürzer benennen."] = "The path is too long for the recycle bin. Please give the file or folder a shorter name.",
        ["Für diesen Drucker ist keine Kamera bekannt."] = "No camera is known for this printer.",
        ["Die Kameraadresse ist ungültig."] = "The camera address is invalid.",
        ["Die Kamera ist unter ihrer Adresse nicht erreichbar."] = "The camera cannot be reached at its address.",
        ["Unter der Kameraadresse kommt kein Bild."] = "No picture arrives from the camera address.",
        ["Die Kamera hat den Stream beendet."] = "The camera ended the stream.",
        ["Keine gültige .bgcode-Datei."] = "Not a valid .bgcode file.",
        ["Zugriff verweigert. Die Datei ist schreibgeschützt oder von einem anderen Programm geöffnet."] = "Access denied. The file is read-only or open in another program.",
        ["Datei oder Ordner wurde nicht gefunden."] = "File or folder not found.",
        ["Die Datei ist gerade in einem anderen Programm geöffnet."] = "The file is currently open in another program.",
        ["Die Kamera ist für diesen Drucker ausgeschaltet."] = "The camera is turned off for this printer.",
        ["Die Aufnahme gibt es nicht mehr."] = "The recording no longer exists.",
        ["Diese Aufnahme läuft noch."] = "This recording is still running.",
        ["ffmpeg ließ sich nicht starten."] = "ffmpeg could not be started.",
        ["Die Datei ist keine gültige Sicherung."] = "The file is not a valid backup.",
        ["Es wurden keine Dateien übergeben."] = "No files were passed.",
        ["Es läuft schon eine Aufnahme."] = "A recording is already running.",
        ["ffmpeg.exe fehlt im eingebetteten Paket."] = "ffmpeg.exe is missing from the built-in package.",
        ["Der Drucker ist nicht verbunden."] = "The printer is not connected.",
        ["Der Drucker meldet keinen Düsendurchmesser."] = "The printer does not report a nozzle diameter.",
        ["Diese Düse gibt es nicht mehr."] = "This nozzle no longer exists.",
        ["Diese 3MF ist nicht geslict. Bitte in Bambu Studio slicen und als .gcode.3mf exportieren."] = "This 3MF is not sliced. Slice it in Bambu Studio and export it as .gcode.3mf.",
        ["Gedruckt werden können nur geslicte 3MF-Dateien (.gcode.3mf)."] = "Only sliced 3MF files (.gcode.3mf) can be printed.",
        ["Den Zeitraffer gibt es nicht mehr."] = "The timelapse no longer exists.",
        ["Eine der gewählten Spulen gibt es nicht mehr. Bitte neu zuordnen."] = "One of the chosen spools no longer exists. Please assign again.",
        ["Dieser Druck läuft wieder. Gebucht wird, wenn er fertig ist."] = "This print is running again. It is booked when it is finished.",
        ["Der Verbrauch dieses Drucks ist schon gebucht."] = "The usage of this print has already been booked.",
        ["Druckauftrag nicht gefunden."] = "Print job not found.",
        ["Die Kamera hat kein Bild geliefert."] = "The camera did not deliver an image.",
        ["Kein Objekt gewählt."] = "No object selected.",
        ["Die Datei des laufenden Drucks ist weder auf dem PC noch auf dem Drucker zu finden."] = "The file of the current print can be found neither on the PC nor on the printer.",
        ["Die Startzeit liegt in der Vergangenheit."] = "The start time is in the past.",
        ["Die Startzeit ist ungültig."] = "The start time is invalid.",
        ["Drucker nicht gefunden."] = "Printer not found.",
        ["Die Datei gibt es nicht mehr."] = "The file no longer exists.",
        ["Den Drucker gibt es nicht mehr."] = "The printer no longer exists.",
        ["Seit dem Planen ist auf dem Drucker ein Druck fertig geworden. Bitte die Druckplatte prüfen und neu planen."] = "A print has finished on the printer since this was planned. Please check the build plate and plan again.",
        ["Der Drucker hat den Start nicht bestätigt."] = "The printer did not confirm the start.",
        ["Der Drucker war nach dem Senden nicht mehr erreichbar. Bitte am Drucker nachsehen, ob der Druck läuft."] = "The printer could not be reached after sending. Please check on the printer whether the print is running.",
        ["Der Ordner ist gerade nicht erreichbar."] = "The folder is not reachable right now.",
        ["Der Drucker hat den Druck nicht gestartet. Bitte am Drucker nachsehen."] = "The printer did not start the print. Please check the printer.",
        ["Der Ordner der Aufnahme ist gerade nicht erreichbar."] = "The recording's folder is not reachable right now.",
        ["Der Drucker war zur Startzeit noch belegt. Bitte die Druckplatte prüfen und neu planen."] = "The printer was still busy at the start time. Please check the build plate and schedule again.",
        ["Der Ordner der Datei war nicht erreichbar."] = "The file's folder could not be reached.",
        ["Auf diesem Drucker wird gerade schon ein Druck gestartet."] = "A print is already being started on this printer.",
        ["Der Drucker meldet für dieses Fach keinen K-Wert."] = "The printer reports no K value for this slot.",
        ["Dem Fach ist keine Spule zugeordnet."] = "No spool is assigned to this slot.",
        ["Für diese Spule und Düse ist noch kein K-Wert gespeichert."] = "No K value has been saved yet for this spool and nozzle.",
        ["Dieses Fach gibt es nicht."] = "This slot does not exist.",
        ["Das Fach ist leer. Bitte die Angaben ans AMS mitsenden oder die Spule zuerst einlegen."] = "The slot is empty. Send the details to the AMS as well, or load the spool first.",
        ["Die Datei konnte nicht vom Drucker geladen werden."] = "The file could not be downloaded from the printer.",
        ["Unbekannter Befehl."] = "Unknown command.",
        ["GitHub lässt gerade keine Abfrage zu (zu viele Anfragen). Später noch einmal versuchen."] = "GitHub is not accepting requests right now (too many requests). Try again later.",
        ["Auf GitHub ist noch keine Version abrufbar (Seite nicht öffentlich oder noch kein Release)."] = "No version is available on GitHub yet (page not public or no release yet).",
        ["Der Ordnername enthält Zeichen, die Windows nicht erlaubt."] = "The folder name contains characters Windows does not allow.",
        ["Diesen Drucker gibt es nicht mehr."] = "This printer no longer exists.",
        ["Der Drucker hat die Datei nicht angenommen."] = "The printer did not accept the file.",
        ["Diese Aufgabe gibt es nicht mehr."] = "This task no longer exists.",
        ["Bitte Stunden oder Tage angeben."] = "Please enter hours or days.",
        ["Bitte einen Namen eingeben."] = "Please enter a name.",
        ["Der Name enthält Zeichen, die Windows nicht erlaubt."] = "The name contains characters Windows does not allow.",
        ["Für diesen Drucker ist „Nur mitlesen“ eingestellt. Befehle gehen erst mit „Mitlesen und steuern“."] = "This printer is set to “Read only”. Commands need “Read and control”.",
        ["Das Fach ist leer. Bitte die Spule zuerst einlegen."] = "The slot is empty. Please load the spool first.",
        ["Anmeldung abgelehnt: Bitte den Zugangscode am Drucker prüfen. Stimmt er, dort den LAN-Modus mit Entwicklermodus einschalten."] = "Sign-in rejected: please check the access code on the printer. If it is right, turn on LAN mode with developer mode there.",
        ["Der Drucker lehnt die Verbindung ab. Bitte die IP-Adresse prüfen. Stimmt sie, dort den LAN-Modus mit Entwicklermodus einschalten."] = "The printer refuses the connection. Please check the IP address. If it is right, turn on LAN mode with developer mode there.",
        ["Keine Verbindung zum Heimnetz gefunden."] = "No connection to your home network found.",
        ["Unbekannte Bewertung."] = "Unknown rating.",
        ["Für Videoaufnahmen wird ffmpeg gebraucht. In den Einstellungen unter „Programme“ eine Fassung wählen."] = "Video recording needs ffmpeg. Choose a version in Settings under “Programs”.",
        ["Den Ordner gibt es nicht mehr."] = "The folder no longer exists.",
        ["Die neue Fassung startet nicht. Es bleibt die bisherige."] = "The new version does not start. The previous one stays.",
        ["ffmpeg.exe fehlt im Paket."] = "ffmpeg.exe is missing from the package.",
        ["Die geladene Datei ist beschädigt (Prüfsumme stimmt nicht). Es wurde nichts geändert."] = "The downloaded file is damaged (checksum mismatch). Nothing was changed.",
        ["Dieser Pfad liegt außerhalb deiner Bibliotheksordner."] = "This path is outside your library folders.",
        ["Ungültiger Pfad."] = "Invalid path.",
        ["Gespeichert werden hier nur CSV- und JSON-Dateien."] = "Only CSV and JSON files can be saved here.",
        ["Dieses ffmpeg liegt in einem Ordner, in den jedes Konto schreiben kann. Bitte über „Wählen“ bestätigen."] = "This ffmpeg is in a folder every account can write to. Please confirm it with “Choose”.",
        ["Die Datei ließ sich nicht verschieben (noch geöffnet?)."] = "The file could not be moved (still open?).",
        ["Die Datei ließ sich nicht löschen (noch geöffnet?)."] = "The file could not be deleted (still open?).",
        ["Löschen abgebrochen."] = "Deleting cancelled.",
        ["Diese Spule ist schon archiviert."] = "This spool is already archived.",
        ["Auf dem Laufwerk der Aufnahmen sind weniger als 5 GB frei."] = "Less than 5 GB free on the recordings drive.",
        ["In die Warteschlange können nur 3MF-, G-Code-, STL-, OBJ- oder STEP-Dateien."] = "Only 3MF, G-code, STL, OBJ or STEP files can go into the print queue.",
        ["Kopiert, aber das Original ließ sich nicht löschen (Ordner nicht erreichbar)."] = "Copied, but the original could not be deleted (folder not reachable).",
        ["Ordner bitte über „Ändern“ wählen."] = "Please choose the folder with “Change”.",
        ["Den Slicer bitte über „Wählen“ auswählen."] = "Please choose the slicer with “Choose”.",
        ["ffmpeg bitte aus der Liste oder über „Wählen“ auswählen."] = "Please pick ffmpeg from the list or with “Choose”.",
        ["Diese Dateiart öffnet das Programm nicht."] = "The app doesn't open this file type.",
        ["Bitte die Sicherung über „Sicherung einspielen“ wählen."] = "Please choose the backup with “Restore backup”.",
        ["Kopiert, aber nicht vollständig: Der Ordner wurde währenddessen geändert. Das Original bleibt, bitte vergleichen."] = "Copied, but not completely: the folder was changed meanwhile. The original stays, please compare.",
        ["Kopiert, aber das Original ließ sich nicht ganz löschen (Datei noch geöffnet?)."] = "Copied, but the original could not be fully deleted (file still open?).",
        ["Der Download kommt nicht mehr voran. Später noch einmal versuchen."] = "The download has stalled. Please try again later.",
        ["Der Drucker hat seinen Zustand noch nicht gemeldet. Bitte gleich noch einmal versuchen."] = "The printer has not reported its state yet. Please try again in a moment.",
        ["Der Drucker ist gerade beschäftigt."] = "The printer is busy right now.",
        ["Während des Hochladens hat sich etwas geändert. Der Start wird neu geprüft."] = "Something changed during the upload. The start is being checked again.",
        ["Keine Verbindung zu GitHub."] = "No connection to GitHub.",
        ["Keine Verbindung zum Download-Server."] = "No connection to the download server.",
        ["Ein laufender Druck lässt sich nicht löschen."] = "A running print cannot be deleted.",
        ["Die Kamera antwortet nicht."] = "The camera does not respond.",
        ["Die Kamera liefert keine Bilder mehr."] = "The camera stopped sending images.",
        ["Dieser Ordner ist in den Einstellungen eingerichtet und lässt sich hier nicht umbenennen, verschieben oder löschen."] = "This folder is set up in Settings and cannot be renamed, moved or deleted here.",
        ["Ein Ordner lässt sich nicht in sich selbst kopieren oder verschieben."] = "A folder cannot be copied or moved into itself.",
        ["Die Marke braucht einen Namen."] = "The brand needs a name.",
        ["Dieses Update hat keine gültige Signatur und wird darum nicht installiert."] = "This update has no valid signature and will therefore not be installed.",
        ["Die Daten ließen sich gerade nicht speichern. Bitte gleich noch einmal versuchen."] = "The data could not be saved just now. Please try again in a moment.",
        ["Diese Marke gibt es nicht mehr."] = "This brand no longer exists.",
        ["Diese Spule gibt es nicht mehr."] = "This spool no longer exists.",
        ["Diese Spule liegt inzwischen im Archiv."] = "This spool has been archived in the meantime.",
        ["Diesen Eintrag gibt es nicht mehr."] = "This entry no longer exists.",
        ["Dieser Eintrag ist schon in den Bestand übernommen."] = "This entry has already been added to the inventory.",
        ["Unbekannter Zustand."] = "Unknown state.",
        ["Diese Ausgabe kann sich nicht selbst aktualisieren. Die neue Version gibt es auf der Release-Seite."] = "This edition cannot update itself. The new version is on the release page.",
        ["Diese Datei liegt nicht (mehr) im Download-Ordner."] = "This file is not (or no longer) in the downloads folder.",
        ["Das Update ist unvollständig."] = "The update is incomplete.",
        ["Im Update fehlt das Programm."] = "The program is missing from the update.",
        ["Das heruntergeladene Update ist beschädigt (Prüfsumme stimmt nicht). Es wurde nichts geändert."] = "The downloaded update is damaged (checksum mismatch). Nothing was changed.",
        ["GitHub liefert für dieses Update keine Prüfsumme. Es wurde nichts geändert."] = "GitHub provides no checksum for this update. Nothing was changed.",
        ["Für die Kamera dieses Druckers wird ffmpeg gebraucht. In den Einstellungen unter „Drucker“ eine Fassung wählen."] = "The camera of this printer needs ffmpeg. Choose a version in Settings.",
        ["Dieses Update hat keine gültige Signatur und wird darum nicht installiert. Es wurde nichts geändert."] = "This update has no valid signature and will therefore not be installed. Nothing was changed.",
        ["Unerwartete Antwort der Kamera."] = "Unexpected response from the camera.",
        ["Es läuft schon eine Inventur."] = "A stocktake is already running.",
        ["Es läuft keine Inventur."] = "No stocktake is running.",
        ["Dieses Gewicht kann nicht stimmen."] = "This weight can't be right.",
        ["Zuerst den Druckertest laufen lassen."] = "Run the printer test first.",
        ["Diesen Drucker gibt es nicht."] = "This printer does not exist.",
        ["Es ist noch kein Dienst eingetragen."] = "No service has been entered yet.",
    };
}
