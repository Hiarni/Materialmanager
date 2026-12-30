namespace Materialmanager.Data;

public static class Now
{
    /// <summary>Immer JJJJ-MM-TTThh:mm:ss: ohne feste Kultur käme aus der Windows-Region ein anderes Trennzeichen oder Jahr.</summary>
    public static string Iso(DateTime? at = null) => (at ?? DateTime.Now).ToString("s", System.Globalization.CultureInfo.InvariantCulture);
    public static string Id() => Guid.NewGuid().ToString("N")[..12];
}

public sealed class Spool
{
    public string Id { get; set; } = Now.Id();
    public int Number { get; set; }
    public string Brand { get; set; } = "";
    public string Material { get; set; } = "PLA";
    public string Variant { get; set; } = "";
    public string ColorName { get; set; } = "";
    public List<string> Colors { get; set; } = ["#FFFFFF"];
    public double Diameter { get; set; } = 1.75;
    public double NetWeight { get; set; } = 1000;
    public double SpoolWeight { get; set; } = 250;
    /// <summary>spool (mit eigener Spule gekauft) | refill (ohne Spule, auf eine Mehrwegspule gesetzt)</summary>
    public string Mount { get; set; } = "spool";
    /// <summary>Id der leeren Mehrwegspule, auf die das Refill gesetzt wurde (beim Aufheben zählt sie dort wieder mit)</summary>
    public string? EmptyFrom { get; set; }
    /// <summary>Id des Eintrags, bei dem ihre leere Spule beim Aufheben mitgezählt wurde (zurück im Bestand zählt sie dort nicht mehr)</summary>
    public string? KeptIn { get; set; }
    public double Remaining { get; set; } = 1000;
    public double? Price { get; set; }
    public string? PurchaseDate { get; set; }
    public string Shop { get; set; } = "";
    public string ShopUrl { get; set; } = "";
    public string Location { get; set; } = "";
    public string Lot { get; set; } = "";
    public int? NozzleMin { get; set; }
    public int? NozzleMax { get; set; }
    public int? BedTemp { get; set; }
    public double? Density { get; set; }
    public string Notes { get; set; } = "";
    /// <summary>active | empty | archived</summary>
    public string Status { get; set; } = "active";
    public bool Favorite { get; set; }
    public string? RfidUuid { get; set; }
    public string? TrayInfoIdx { get; set; }
    public string? OpenedAt { get; set; }
    public string? DriedAt { get; set; }
    public List<string> Tags { get; set; } = [];
    public string CreatedAt { get; set; } = Now.Iso();
    public string UpdatedAt { get; set; } = Now.Iso();
    public string? LastUsedAt { get; set; }
    /// <summary>Zuletzt bei einer Inventur gefunden.</summary>
    public string? CheckedAt { get; set; }
    /// <summary>Eigene Warngrenze in Gramm; null = die allgemeine aus den Einstellungen.</summary>
    public double? LowStock { get; set; }
    public List<DryEntry> Dryings { get; set; } = [];
    /// <summary>Druckausgleich (K) je Drucker und Düse; die Sicherung der Kalibrierwerte.</summary>
    public List<PaEntry> Pa { get; set; } = [];
    /// <summary>Flussrate für das Studio-Profil; null = Vorgabe des Materials.</summary>
    public double? FlowRatio { get; set; }
    /// <summary>Was mit der Spule passiert ist (Ort, Zustand, angelegt). Verbrauch steht in Usage.</summary>
    public List<SpoolEvent> Log { get; set; } = [];
}

public sealed class PaEntry
{
    public string PrinterId { get; set; } = "";
    /// <summary>Düsendurchmesser wie der Drucker ihn meldet, z. B. "0.4".</summary>
    public string Nozzle { get; set; } = "0.4";
    /// <summary>Drucker mit zwei Düsen: 0 = rechts (Hauptdüse), 1 = links. null = gilt für beide oder der Drucker meldet es nicht.</summary>
    public int? Extruder { get; set; }
    public double K { get; set; }
    /// <summary>Index des Kalibrierprofils im Drucker; null, wenn nur der Wert bekannt ist.</summary>
    public int? CaliIdx { get; set; }
    public string At { get; set; } = Now.Iso();
    /// <summary>printer (vom Drucker gelernt) | manual</summary>
    public string Source { get; set; } = "printer";

    /// <summary>Der passende Wert: von Hand vor gelernt, dann genau diese Seite vor „beide“. Ohne gefragte Seite zählt die Hauptdüse.</summary>
    public static PaEntry? Find(List<PaEntry> list, string printerId, string nozzle, int? extruder)
    {
        var fit = list.Where(x => x.PrinterId == printerId && x.Nozzle == nozzle);
        return extruder == null
            ? fit.OrderBy(x => x.Extruder ?? -1).FirstOrDefault()
            : fit.Where(x => x.Extruder == null || x.Extruder == extruder).OrderByDescending(x => x.Source == "manual").ThenByDescending(x => x.Extruder == extruder).FirstOrDefault();
    }

    /// <summary>Den gemeldeten Wert ausdrücklich übernehmen, auch statt eines von Hand eingetragenen. Galt der für beide Seiten, bleibt er der anderen.</summary>
    public static void Replace(List<PaEntry> list, PaEntry e)
    {
        list.RemoveAll(x => x.PrinterId == e.PrinterId && x.Nozzle == e.Nozzle && x.Extruder == e.Extruder);
        if (e.Extruder is int side && list.FirstOrDefault(x => x.PrinterId == e.PrinterId && x.Nozzle == e.Nozzle && x.Extruder == null && x.Source == "manual") is { } both)
        {
            // Hat die andere Seite schon einen eigenen von Hand, gilt der weiter
            var other = list.FirstOrDefault(x => x.PrinterId == e.PrinterId && x.Nozzle == e.Nozzle && x.Extruder == 1 - side);
            if (other?.Source == "manual") list.Remove(both);
            else
            {
                if (other != null) list.Remove(other);
                both.Extruder = 1 - side;
            }
        }
        Learn(list, e);
    }

    /// <summary>Vom Drucker gemeldeten Wert eintragen. Ein früher ohne Seite gelernter kann von der anderen Düse sein und fällt weg.</summary>
    public static void Learn(List<PaEntry> list, PaEntry e)
    {
        list.RemoveAll(x => x.PrinterId == e.PrinterId && x.Nozzle == e.Nozzle && (x.Extruder == e.Extruder || x.Extruder == null && x.Source != "manual"));
        list.Add(e);
    }
}

public sealed class DryEntry
{
    public string At { get; set; } = Now.Iso();
    public int? Temp { get; set; }
    public double? Hours { get; set; }
    public string Note { get; set; } = "";
    /// <summary>„Zuletzt getrocknet“ von davor (auch von Hand eingetragen): kommt beim Löschen dieses Eintrags zurück.</summary>
    public string? Before { get; set; }
}

public sealed class SpoolEvent
{
    public string At { get; set; } = Now.Iso();
    public string Text { get; set; } = "";
}

/// <summary>Wiederkehrende Pflege am Drucker, fällig nach Druckstunden oder Tagen.</summary>
public sealed class MaintTask
{
    public string Id { get; set; } = Now.Id();
    public string PrinterId { get; set; } = "";
    public string Name { get; set; } = "";
    public double? EveryHours { get; set; }
    public int? EveryDays { get; set; }
    public string DoneAt { get; set; } = Now.Iso();
    /// <summary>Druckstunden des Druckers beim letzten Erledigen.</summary>
    public double DoneHours { get; set; }
    public bool Notified { get; set; }
    /// <summary>Schon aufs Handy gemeldet, während der Hinweis von Windows noch auf das Ende der Ruhezeit wartet.</summary>
    public bool Pushed { get; set; }
    /// <summary>Wann sie erledigt wurde, das Neueste zuletzt.</summary>
    public List<MaintDone> Log { get; set; } = [];
}

public sealed class MaintDone
{
    public string Id { get; set; } = Now.Id();
    public string At { get; set; } = Now.Iso();
    /// <summary>Druckstunden des Druckers in diesem Moment.</summary>
    public double Hours { get; set; }
    public string Note { get; set; } = "";
    /// <summary>Stand davor: damit lässt sich ein versehentliches „Erledigt“ zurücknehmen.</summary>
    public string PrevAt { get; set; } = "";
    public double PrevHours { get; set; }
}

public sealed class UsageEntry
{
    public string Id { get; set; } = Now.Id();
    public string SpoolId { get; set; } = "";
    public string At { get; set; } = Now.Iso();
    /// <summary>Verbrauch in Gramm (positiv = verbraucht, negativ = Korrektur nach oben).</summary>
    public double Grams { get; set; }
    /// <summary>print | manual | weigh | rfid</summary>
    public string Kind { get; set; } = "manual";
    public string? JobId { get; set; }
    public string Note { get; set; } = "";
}

public sealed class JobFilament
{
    public int Index { get; set; }
    public string Type { get; set; } = "";
    public string Color { get; set; } = "";
    public double Grams { get; set; }
    public string? SpoolId { get; set; }
    public string? Slot { get; set; }
    /// <summary>Fach nach Material und Farbe geraten, weil weder wir noch der Drucker es genannt haben.</summary>
    public bool Guessed { get; set; }
}

public sealed class PrintJob
{
    public string Id { get; set; } = Now.Id();
    public string Name { get; set; } = "";
    public string? FilePath { get; set; }
    /// <summary>Die Datei kam nach diesem Druck von selbst aus der Warteschlange ins Archiv: war er doch nicht fertig, kommt sie zurück.</summary>
    public bool FileArchived { get; set; }
    public string? PrinterId { get; set; }
    public string StartedAt { get; set; } = Now.Iso();
    public string? EndedAt { get; set; }
    /// <summary>Wann das Programm das Ende bemerkt hat (nach Schlaf oder Lücke später als EndedAt): ab da liegt das Teil sicher
    /// auf der Platte, die Prüfung für geplante Drucke zählt diesen Zeitpunkt.</summary>
    public string? EndSeenAt { get; set; }
    public int? DurationSec { get; set; }
    /// <summary>running | finished | failed | cancelled</summary>
    public string Result { get; set; } = "running";
    public int Plate { get; set; } = 1;
    public string? Thumb { get; set; }
    public List<JobFilament> Filaments { get; set; } = [];
    /// <summary>Verbrauch auf die Spulen gebucht.</summary>
    public bool Booked { get; set; }
    public string Note { get; set; } = "";
    /// <summary>good | bad | null (nicht bewertet)</summary>
    public string? Rating { get; set; }
    /// <summary>Warum der Druck misslang: ein Kürzel aus failures.ts (adhesion, clog …) oder eigener Text.</summary>
    public string? FailReason { get; set; }
    /// <summary>Aus dem Verlauf des Druckers nachgetragen: sein Ende steht fest.</summary>
    public bool FromPrinter { get; set; }
    /// <summary>Testdruck: zählt nicht in Erfolgsquote und Fehldrucken, der Verbrauch bleibt.</summary>
    public bool Test { get; set; }
    /// <summary>Düsen, die beim Start im Drucker steckten (Ids).</summary>
    public List<string> Nozzles { get; set; } = [];
    /// <summary>Kamerafoto am Ende des Drucks (Datei unter AppPaths.Photos).</summary>
    public bool Photo { get; set; }
    /// <summary>Kamerafoto nach der ersten Schicht.</summary>
    public bool FirstLayerPhoto { get; set; }
    /// <summary>Vom Drucker geholter Zeitraffer (lokaler Pfad).</summary>
    public string? Timelapse { get; set; }
    /// <summary>Die automatische Aufnahme wurde von Hand beendet: auch nach einem Programmneustart nicht wieder anfangen.</summary>
    public bool RecordStopped { get; set; }
    /// <summary>Fehlercode und Klartext, wenn der Druck mit Fehler endete.</summary>
    public string? ErrorCode { get; set; }
    public string? ErrorText { get; set; }
    /// <summary>Zuletzt gemeldeter Fortschritt in Prozent (für den gedruckten Anteil bei Abbruch, auch nach einem Neustart).</summary>
    public int? Percent { get; set; }
    /// <summary>Percent ist die Stelle in der Datei (seit 1.3.1).</summary>
    public bool? PercentOfFile { get; set; }
    /// <summary>Letzte Meldung des Druckers zu diesem Druck und die damals angekündigte Restzeit: damit lässt sich
    /// auch nach einem Programmneustart sagen, ob ein Druck in der Lücke fertig wurde.</summary>
    public string? SeenAt { get; set; }
    public int? SeenRemainingMin { get; set; }
    /// <summary>War er da pausiert? Dann läuft die Restzeit nicht ab.</summary>
    public bool SeenPaused { get; set; }
    /// <summary>Vom Programm gestartet: dann ist die lokale Datei sicher die gedruckte.</summary>
    public bool StartedByApp { get; set; }
    /// <summary>Beim Start aus dem Programm gewählte Fächer je Projektfilament</summary>
    public List<string?>? StartSlots { get; set; }
    /// <summary>Verbrauchsliste stammt aus der Datei vom Drucker (die gedruckte): nicht noch einmal holen.</summary>
    public bool FileFetched { get; set; }
    /// <summary>Während des Drucks lief eine andere Spule als eingeplant: Mengen beim Buchen aufteilen.</summary>
    public bool SpoolSwitched { get; set; }
    /// <summary>Zeit ohne Strom bei einem fortgesetzten Druck: zählt nicht zur Dauer.</summary>
    public int? OffSec { get; set; }
    /// <summary>Das Ende hat niemand gesehen (der Drucker war zwischendurch aus): der Nutzer wird gefragt.
    /// true = noch offen, false = beantwortet, null = nie fraglich. Bis zur Antwort ist <see cref="Result"/> nur vermutet.</summary>
    public bool? EndOpen { get; set; }
    /// <summary>Das Ende kam erst nach einer Lücke heraus, Ergebnis und Anteil sind geschlossen: der Verlauf des Druckers darf sie
    /// berichtigen, bis der Nutzer selbst bucht.</summary>
    public bool? EndLate { get; set; }
    /// <summary>Die Druckdatei war nicht zu bekommen: der Verbrauch ist von Hand einzutragen.</summary>
    public bool UsageUnknown { get; set; }
    /// <summary>„Fast fertig“ und „Erste Schicht“ schon gemeldet (überstehen einen Neustart).</summary>
    public bool AlmostSent { get; set; }
    public bool FirstLayerSent { get; set; }
}

/// <summary>Druck aus der Warteschlange, der zu einer festen Zeit startet.</summary>
public sealed class ScheduledPrint
{
    public string Id { get; set; } = Now.Id();
    public string Path { get; set; } = "";
    public string PrinterId { get; set; } = "";
    public int Plate { get; set; } = 1;
    public List<string?> Slots { get; set; } = [];
    /// <summary>Material je Fach beim Planen; passt es beim Start nicht mehr, startet der Druck nicht.</summary>
    public List<string?> SlotTypes { get; set; } = [];
    public bool BedLeveling { get; set; } = true;
    public bool FlowCali { get; set; } = true;
    public bool VibrationCali { get; set; } = true;
    public bool Timelapse { get; set; }
    /// <summary>Startzeit, lokale Zeit im Format yyyy-MM-ddTHH:mm:ss.</summary>
    public string At { get; set; } = Now.Iso();
    /// <summary>waiting | started (an den Drucker geschickt, noch nicht angelaufen) | failed</summary>
    public string State { get; set; } = "waiting";
    /// <summary>Wann der Start an den Drucker ging; läuft der Druck binnen 10 Minuten nicht an, gilt er als gescheitert.</summary>
    public string? SentAt { get; set; }
    public string? Error { get; set; }
    public string CreatedAt { get; set; } = Now.Iso();
    /// <summary>„Liegt noch etwas auf der Platte?“ schon gemeldet</summary>
    public bool PlateTold { get; set; }
    /// <summary>Datei wird gerade hochgeladen, der Startbefehl ging noch nicht hinaus.</summary>
    public bool Uploading { get; set; }
    /// <summary>„Platte ist frei“: Druckenden davor blockieren den Plan nicht mehr.</summary>
    public string? ClearedAt { get; set; }
}

public sealed class PrinterConfig
{
    public string Id { get; set; } = Now.Id();
    public string Name { get; set; } = "Mein Drucker";
    public string Model { get; set; } = "H3C";
    /// <summary>Wie das Programm mit ihm spricht: bambu | moonraker (Klipper) | prusalink | octoprint</summary>
    public string Kind { get; set; } = "bambu";
    public string Host { get; set; } = "";
    public string Serial { get; set; } = "";
    /// <summary>Zugangscode (Bambu Lab), Passwort (PrusaLink) oder API-Schlüssel (OctoPrint, Klipper).</summary>
    public string AccessCode { get; set; } = "";
    /// <summary>Benutzer für PrusaLink; leer = „maker“.</summary>
    public string User { get; set; } = "";
    /// <summary>auto | rtsp | jpeg | url | off</summary>
    public string Camera { get; set; } = "auto";
    /// <summary>Eigene Kameraadresse (http, https, rtsp), gilt bei Camera = url.</summary>
    public string CameraUrl { get; set; } = "";
    /// <summary>Spulenplätze, wenn der Drucker keine meldet (z. B. 5 bei einer MMU); 0 = einer je Düse.</summary>
    public int Slots { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>Nur mitlesen (Bambu Lab ohne Entwicklermodus): das Programm schickt dem Drucker keine Befehle.</summary>
    public bool ReadOnly { get; set; }
    /// <summary>Bis zu diesem Druckende (Uhr des Druckers, Unix-Sekunden) ist sein eigener Verlauf abgeglichen; 0 = noch nie.</summary>
    public double HistoryMark { get; set; }
    /// <summary>Druckstunden der aus dem Verlauf gekürzten Drucke: Wartung zählt sonst ab 3000 Drucken nicht mehr weiter.</summary>
    public double TrimmedHours { get; set; }
}

public sealed class SlotLink
{
    public string PrinterId { get; set; } = "";
    public string Slot { get; set; } = "";   // "ams:0:1" oder "ext:254"
    public string SpoolId { get; set; } = "";
    /// <summary>Typ und Farbe des Fachs beim Verknüpfen; ändert sich das, wurde die Spule getauscht.</summary>
    public string Fingerprint { get; set; } = "";
    /// <summary>Nach dem Senden ins AMS: bis der Drucker die neuen Werte meldet, gilt auch der alte Stand noch kurz.</summary>
    public string? OldFingerprint { get; set; }
    public string? PushedAt { get; set; }
}

public sealed class LibraryFolder
{
    public string Id { get; set; } = Now.Id();
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}

public sealed class FileNote
{
    public string Path { get; set; } = "";
    public List<string> Tags { get; set; } = [];
    public string Note { get; set; } = "";
    /// <summary>Projekt, zu dem die Datei gehört (frei benannt, eine je Datei).</summary>
    public string Project { get; set; } = "";
    public bool Favorite { get; set; }
    public int Printed { get; set; }
    public string? LastPrinted { get; set; }
}

public sealed class Settings
{
    /// <summary>dark | light | system</summary>
    public string Theme { get; set; } = "dark";
    public string Accent { get; set; } = "#F2A33A";
    public string Density { get; set; } = "comfortable";
    public string Currency { get; set; } = "EUR";
    public double LowStockGrams { get; set; } = 200;
    public double DefaultNetWeight { get; set; } = 1000;
    public double DefaultSpoolWeight { get; set; } = 250;
    public Dictionary<string, double> BrandSpoolWeights { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Locations { get; set; } = ["Regal", "Trockenbox", "AMS"];
    public List<LibraryFolder> Libraries { get; set; } = [];
    public string QueueFolder { get; set; } = "";
    /// <summary>Ordner, in dem der Browser Downloads ablegt; leer = Windows-Downloads.</summary>
    public string DownloadsFolder { get; set; } = "";
    public bool NotifyDownloads { get; set; } = true;
    public string ArchiveFolder { get; set; } = "";
    public bool ArchiveByMonth { get; set; } = true;
    /// <summary>move | copy</summary>
    public string QueueMode { get; set; } = "move";
    public List<string> QueueOrder { get; set; } = [];
    /// <summary>ask | auto | off</summary>
    public string UsageBooking { get; set; } = "ask";
    public bool UseRfidRemain { get; set; }
    public bool AutoCreateRfidSpools { get; set; } = false;
    public bool ArchiveAfterPrint { get; set; } = false;
    public bool ConfirmDelete { get; set; } = true;
    public string SlicerPath { get; set; } = "";
    /// <summary>Selbst gewählte ffmpeg.exe (nur bei FfmpegMode „custom“).</summary>
    public string FfmpegPath { get; set; } = "";
    /// <summary>auto (neueste aus eigener und installierter) | bundled (nur die mitgelieferte) | custom (FfmpegPath)</summary>
    public string FfmpegMode { get; set; } = "auto";
    public string FileView { get; set; } = "grid";
    public string SpoolView { get; set; } = "shelf";
    public int ThumbSize { get; set; } = 180;
    /// <summary>brands (Marke → Sorte → Spulen) | all (alle Spulen mit Filtern)</summary>
    public string SpoolBrowse { get; set; } = "brands";
    public int SpoolCardSize { get; set; } = 184;
    public string NozzleView { get; set; } = "cards";
    /// <summary>list | table</summary>
    public string ShoppingView { get; set; } = "list";
    /// <summary>none | shop | brand | priority | material</summary>
    public string ShoppingGroup { get; set; } = "shop";
    /// <summary>priority | added | name | price</summary>
    public string ShoppingSort { get; set; } = "priority";
    /// <summary>Spulen, die bald leer sind, als Vorschlag zeigen.</summary>
    public bool ShoppingSuggest { get; set; } = true;
    /// <summary>Gekaufte Einträge behalten (unter „Gekauft“) statt sie zu entfernen.</summary>
    public bool ShoppingKeepBought { get; set; } = true;
    /// <summary>Mehr Refills auf der Liste als leere Mehrwegspulen: Hinweis zeigen.</summary>
    public bool RefillSpoolCheck { get; set; } = true;
    /// <summary>Refills auffällig zeigen (Grafik ohne Flansch, farbiges Abzeichen).</summary>
    public bool RefillHighlight { get; set; } = true;
    /// <summary>Auch Spulen mit eigener Spule als „Spule“ kennzeichnen.</summary>
    public bool MountBadgeSpool { get; set; }
    /// <summary>Beim Kauf eines Refills eine passende leere Mehrwegspule abziehen.</summary>
    public bool RefillUsesEmpty { get; set; } = true;
    /// <summary>Wird eine Spule leer, zählt sie von selbst bei den leeren Spulen ihrer Marke mit.</summary>
    public bool CountEmptySpools { get; set; } = true;
    public string EmptySpoolView { get; set; } = "cards";
    /// <summary>Größe der ganzen Oberfläche, 0.8 bis 1.5.</summary>
    public double UiZoom { get; set; } = 1.0;
    /// <summary>compact | normal | roomy</summary>
    public string RowHeight { get; set; } = "normal";
    public Dictionary<string, TableLayout> Tables { get; set; } = [];
    public bool PrintBedLeveling { get; set; } = true;
    public bool PrintFlowCali { get; set; } = true;
    public bool PrintVibrationCali { get; set; } = true;
    public bool PrintTimelapse { get; set; } = false;
    public int[]? WindowBounds { get; set; }
    public bool WindowMaximized { get; set; }
    public bool Onboarded { get; set; }

    // Fenster, Start und Infobereich
    public bool SidebarCollapsed { get; set; }
    public bool TrayIcon { get; set; } = true;
    public bool MinimizeToTray { get; set; }
    public bool CloseToTray { get; set; }
    public bool Autostart { get; set; }
    public bool StartMinimized { get; set; } = true;

    // Hinweise von Windows (über das Symbol im Infobereich)
    public bool NotifyPrintDone { get; set; } = true;
    public bool NotifyPrintError { get; set; } = true;
    public bool NotifyLowStock { get; set; } = true;
    public bool NotifyUpdate { get; set; } = true;

    public bool NotifyMaintenance { get; set; } = true;
    public bool QuietHours { get; set; }
    public string QuietFrom { get; set; } = "22:00";
    public string QuietTo { get; set; } = "07:00";

    // Trocknen: nach so vielen Tagen offen oder seit dem letzten Trocknen wird Trocknen empfohlen
    public bool DryReminder { get; set; } = true;
    public int DryDaysLow { get; set; } = 90;
    public int DryDaysMid { get; set; } = 30;
    public int DryDaysHigh { get; set; } = 7;

    // Strom: 0 = nicht rechnen
    public double EnergyPrice { get; set; }
    public double PrintWatts { get; set; } = 150;

    public bool ScannerInput { get; set; } = true;

    /// <summary>auto | notify | off</summary>
    public string UpdateMode { get; set; } = "notify";
    public DateTime? UpdateCheckedAt { get; set; }

    // Düse gegen Datei prüfen: warn | block | off
    public string NozzleCheck { get; set; } = "warn";

    // Hinweise aufs Handy (leer = aus)
    public string PushDiscord { get; set; } = "";
    /// <summary>Volle Adresse des ntfy-Themas, z. B. https://ntfy.sh/mein-drucker.</summary>
    public string PushNtfy { get; set; } = "";
    public string PushTelegramToken { get; set; } = "";
    public string PushTelegramChat { get; set; } = "";
    /// <summary>done | failed | almost | firstlayer | started | low | maint | download | update | scheduled</summary>
    public List<string> PushEvents { get; set; } = ["done", "failed", "almost", "firstlayer", "low", "maint"];
    public bool PushPhoto { get; set; } = true;
    public bool PushQuiet { get; set; } = true;

    /// <summary>Minuten vor dem Ende für „Druck fast fertig“; 0 = aus.</summary>
    public int AlmostDoneMinutes { get; set; } = 10;
    public bool NotifyAlmostDone { get; set; }

    // Kamerafotos und Zeitraffer
    public bool JobPhoto { get; set; } = true;
    public bool FirstLayerPhoto { get; set; }
    /// <summary>Fotos so viele Tage behalten; 0 = immer.</summary>
    public int PhotoKeepDays { get; set; } = 365;
    public bool FetchTimelapse { get; set; } = true;
    /// <summary>Ordner für geholte Zeitraffer; leer = Videos\Materialmanager Zeitraffer.</summary>
    public string TimelapseFolder { get; set; } = "";
    public bool DeleteTimelapseOnPrinter { get; set; }

    // Videoaufnahme während des Drucks
    public bool RecordVideo { get; set; }
    /// <summary>Ordner für Aufnahmen; leer = Videos\\Materialmanager Aufnahmen.</summary>
    public string RecordFolder { get; set; } = "";
    /// <summary>Aufnahmen so viele Tage behalten; 0 = immer.</summary>
    public int RecordKeepDays { get; set; } = 30;
    /// <summary>Höchstens so viele GB; die ältesten gehen zuerst. 0 = keine Grenze.</summary>
    public double RecordMaxGb { get; set; } = 20;
    /// <summary>Nach dem Druckende noch so viele Sekunden weiter aufnehmen.</summary>
    public int RecordTailSec { get; set; } = 15;

    // Fehlermeldungen des Druckers in Klartext, Liste von Bambu Lab
    public bool HmsOnline { get; set; } = true;
    public DateTime? HmsCheckedAt { get; set; }

    // Warteschlange
    /// <summary>bottom | top</summary>
    public string QueueInsert { get; set; } = "bottom";
    /// <summary>Abgebrochene und fehlgeschlagene Drucke wieder nach oben in die Warteschlange.</summary>
    public bool RequeueTop { get; set; } = true;
    public bool DuplicateCheck { get; set; } = true;

    // Sicherung
    /// <summary>Zusätzlicher Ordner für die tägliche Sicherung (OneDrive, USB-Stick …); leer = nur im Programmordner.</summary>
    public string BackupFolder { get; set; } = "";
    /// <summary>Letzter Fehler beim zweiten Sicherungsordner (vom Programm gesetzt), leer = zuletzt geklappt.</summary>
    public string BackupFolderError { get; set; } = "";
    public int BackupKeepDays { get; set; } = 14;

    // ---- K-Wert (Druckausgleich)
    /// <summary>select (Kalibrierprofil des Druckers wählen) | set (Wert direkt setzen) | off</summary>
    public string KMode { get; set; } = "select";
    /// <summary>K-Werte, die der Drucker für ein zugeordnetes Fach meldet, an der Spule merken.</summary>
    public bool KLearn { get; set; } = true;

    // ---- Nach dem Druck
    /// <summary>Hinweis „Teil kann runter“, sobald das Druckbett abgekühlt ist.</summary>
    public bool CoolNotify { get; set; } = true;
    public int CoolTemp { get; set; } = 30;
    public bool CoolLightOff { get; set; }

    // ---- Taskleiste
    public bool TaskbarProgress { get; set; } = true;

    // ---- Zeitplan und Kosten
    /// <summary>Minuten zwischen zwei Drucken (Platte abnehmen, Bett reinigen, Aufheizen).</summary>
    public int PlanGapMin { get; set; } = 10;
    public bool PlanWarnQuiet { get; set; } = true;
    /// <summary>Kosten je Datei: Material immer, Strom nur mit Strompreis.</summary>
    public bool ShowFileCost { get; set; } = true;

    // ---- Nachkauf-Prognose
    public int ForecastDays { get; set; } = 90;
    public int ForecastWarnDays { get; set; } = 21;
    public bool ForecastToCart { get; set; } = true;

    // ---- Handy-Seite im Heimnetz
    public bool WebEnabled { get; set; }
    public int WebPort { get; set; } = 8787;
    public string WebPin { get; set; } = "";
    public bool WebControl { get; set; } = true;
    public bool WebCamera { get; set; } = true;
    /// <summary>QR-Code auf Etiketten öffnet die Spule auf der Handy-Seite.</summary>
    public bool LabelPhone { get; set; } = true;
    /// <summary>Nur Geräte aus dem eigenen Netz (private Adressen) zulassen.</summary>
    public bool WebLanOnly { get; set; } = true;

    // ---- Sprache
    /// <summary>de | en</summary>
    public string Language { get; set; } = "de";
}

/// <summary>Eine Filamentmarke. Wird beim Anlegen einer Spule mit neuer Marke selbst ergänzt.</summary>
public sealed class BrandInfo
{
    public string Name { get; set; } = "";
    /// <summary>Eigener Shop-Link der Marke; leer = Hersteller-Shop aus der eingebauten Liste.</summary>
    public string Url { get; set; } = "";
    public string Notes { get; set; } = "";
    /// <summary>Mit Stern markiert: steht in jeder Markenliste oben.</summary>
    public bool Favorite { get; set; }
    /// <summary>Selbst angelegte Sorten (Material + Variante), auch ohne Spule im Bestand.</summary>
    public List<BrandSort> Sorts { get; set; } = [];
}

public sealed class BrandSort
{
    public string Material { get; set; } = "PLA";
    public string Variant { get; set; } = "";
}

/// <summary>Düse oder komplettes Hotend, eingebaut oder als Ersatz im Regal.</summary>
public sealed class Nozzle
{
    public string Id { get; set; } = Now.Id();
    public int Number { get; set; }
    /// <summary>hotend | nozzle</summary>
    public string Kind { get; set; } = "hotend";
    public string Brand { get; set; } = "Bambu Lab";
    public double Diameter { get; set; } = 0.4;
    public string Material { get; set; } = "Gehärteter Stahl";
    public string Flow { get; set; } = "Standard";
    /// <summary>Passend für (Druckermodell), frei wählbar.</summary>
    public string Fits { get; set; } = "";
    /// <summary>new | used | installed | retired</summary>
    public string State { get; set; } = "new";
    public string? PrinterId { get; set; }
    public string Position { get; set; } = "";
    public string? InstalledAt { get; set; }
    /// <summary>Druckstunden aus früheren Einbauten; die laufenden kommen aus dem Druckverlauf dazu.</summary>
    public double Hours { get; set; }
    public double? Price { get; set; }
    public string? PurchaseDate { get; set; }
    public string ShopUrl { get; set; } = "";
    public string Location { get; set; } = "";
    public string Notes { get; set; } = "";
    public string CreatedAt { get; set; } = Now.Iso();
    public string UpdatedAt { get; set; } = Now.Iso();
    public List<SpoolEvent> Log { get; set; } = [];
}

/// <summary>Gewählte Spalten, Breiten und Sortierung einer Tabelle.</summary>
public sealed class TableLayout
{
    public List<string> Columns { get; set; } = [];
    public Dictionary<string, int> Widths { get; set; } = [];
    public string? Sort { get; set; }
    public bool Desc { get; set; }
}

public sealed class AppData
{
    public int Version { get; set; } = 1;
    public Settings Settings { get; set; } = new();
    public List<Spool> Spools { get; set; } = [];
    public List<UsageEntry> Usage { get; set; } = [];
    public List<PrintJob> Jobs { get; set; } = [];
    public List<PrinterConfig> Printers { get; set; } = [];
    public List<SlotLink> SlotLinks { get; set; } = [];
    public List<FileNote> FileNotes { get; set; } = [];
    public List<MaintTask> Maintenance { get; set; } = [];
    public int NextSpoolNumber { get; set; } = 1;
    public List<BrandInfo> Brands { get; set; } = [];
    public List<Nozzle> Nozzles { get; set; } = [];
    public int NextNozzleNumber { get; set; } = 1;
    public List<ScheduledPrint> Scheduled { get; set; } = [];
    public List<VideoFile> Videos { get; set; } = [];
    /// <summary>Je Drucker das zuletzt verarbeitete Druckende („FINISH|Datei“): gelöschte Einträge kommen nicht wieder.</summary>
    public Dictionary<string, string> EndsSeen { get; set; } = [];
    /// <summary>Je Drucker, wann zuletzt ein Druckende bemerkt wurde: schützt geplante Drucke auch dann, wenn der Eintrag im
    /// Verlauf gelöscht wurde (das Teil liegt trotzdem auf der Platte).</summary>
    public Dictionary<string, string> LastEndAt { get; set; } = [];
    /// <summary>Knappe Spulen, deren Hinweis (Windows, Handy) noch auf das Ende der Ruhezeit wartet: gilt auch nach einem Neustart.</summary>
    public List<string> LowHeld { get; set; } = [];
    public List<string> LowHeldPush { get; set; } = [];
    /// <summary>Schon gemeldetes Programm-Update (Windows, Handy): kommt nicht bei jedem Start erneut.</summary>
    public List<string> UpdateShown { get; set; } = [];
    public List<string> UpdatePushed { get; set; } = [];
    public List<ShoppingItem> Shopping { get; set; } = [];
    public List<EmptySpool> EmptySpools { get; set; } = [];
    /// <summary>Gerade laufende Inventur; null = keine.</summary>
    public Stocktake? Stocktake { get; set; }
}

/// <summary>Ein Eintrag der Einkaufsliste: ein Filament, das gekauft werden soll.</summary>
public sealed class ShoppingItem
{
    public string Id { get; set; } = Now.Id();
    public string Brand { get; set; } = "";
    public string Material { get; set; } = "PLA";
    public string Variant { get; set; } = "";
    public string ColorName { get; set; } = "";
    public List<string> Colors { get; set; } = ["#FFFFFF"];
    /// <summary>spool | refill</summary>
    public string Mount { get; set; } = "spool";
    public double NetWeight { get; set; } = 1000;
    public double Diameter { get; set; } = 1.75;
    public int Quantity { get; set; } = 1;
    /// <summary>Preis je Stück.</summary>
    public double? Price { get; set; }
    public string Shop { get; set; } = "";
    public string ShopUrl { get; set; } = "";
    public string Article { get; set; } = "";
    /// <summary>high | normal | low</summary>
    public string Priority { get; set; } = "normal";
    /// <summary>open | ordered | bought</summary>
    public string Status { get; set; } = "open";
    public string Notes { get; set; } = "";
    /// <summary>Nachkauf einer Spule aus dem Bestand: deren Id (für Ort, Temperaturen, Profil).</summary>
    public string? FromSpoolId { get; set; }
    public string CreatedAt { get; set; } = Now.Iso();
    public string? OrderedAt { get; set; }
    public string? BoughtAt { get; set; }
}

/// <summary>Leere Spulen einer Art (z. B. Bambu-Mehrwegspulen), gezählt.</summary>
public sealed class EmptySpool
{
    public string Id { get; set; } = Now.Id();
    public string Name { get; set; } = "";
    public string Brand { get; set; } = "";
    /// <summary>plastic | cardboard | other</summary>
    public string Kind { get; set; } = "plastic";
    /// <summary>Leergewicht in Gramm (Tara beim Wiegen).</summary>
    public double Weight { get; set; } = 250;
    /// <summary>Passt für Refills (Mehrwegspule).</summary>
    public bool Reusable { get; set; } = true;
    public int Count { get; set; } = 1;
    public string Location { get; set; } = "";
    public string Notes { get; set; } = "";
    public string UpdatedAt { get; set; } = Now.Iso();
}

/// <summary>Eine Videoaufnahme des Programms. Nur diese Dateien räumt das Aufräumen weg.</summary>
public sealed class VideoFile
{
    public string Id { get; set; } = Now.Id();
    public string Path { get; set; } = "";
    public string PrinterId { get; set; } = "";
    public string? JobId { get; set; }
    public bool Manual { get; set; }
    public int Part { get; set; } = 1;
    public string StartedAt { get; set; } = Now.Iso();
    public string? EndedAt { get; set; }
    public long Size { get; set; }
}
