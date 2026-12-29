using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Printer;
using Materialmanager.Util;
using Microsoft.Web.WebView2.Core;

namespace Materialmanager.Bridge;

/// <summary>
/// Brücke zwischen Oberfläche (WebView2) und Programmlogik.
/// Die Oberfläche schickt {id, method, params}, die Antwort ist {id, ok, result|error}.
/// Ereignisse gehen als {event, data} an die Oberfläche.
/// </summary>
public sealed class AppHost : IAsyncDisposable
{
    private readonly MainForm _form;
    private readonly Dictionary<string, Func<JsonElement, CoreWebView2WebMessageReceivedEventArgs, Task<object?>>> _h = new();
    private readonly System.Threading.Timer _storeTimer;

    public Store Store { get; }
    public Inventory Inventory { get; }
    public Library Library { get; }
    public Nozzles Nozzles { get; }
    public Shopping Shopping { get; }
    public PrinterManager Printers { get; }
    public WebRemote Web { get; }
    public Updater Updater { get; }
    private readonly NoticeOnce _lowOnce = new(), _updateOnce = new();
    private string _trayText = "";

    public AppHost(MainForm form)
    {
        _form = form;
        Store = new Store();
        Tr.Set(Store.Read(d => d.Settings.Language));
        Inventory = new Inventory(Store);
        Nozzles = new Nozzles(Store);
        Shopping = new Shopping(Store);
        // Marken aus älteren Ständen übernehmen
        if (Store.Read(d => d.Spools.Any(s => s.Brand.Trim().Length > 0 && !d.Brands.Any(b => b.Name.Equals(s.Brand.Trim(), StringComparison.OrdinalIgnoreCase)))))
            Store.Write(d => Inventory.SyncBrands(d));
        Library = new Library(Store);
        Printers = new PrinterManager(Store, Library);
        Web = new WebRemote(Store, Printers);
        Updater = new Updater(Store);
        _updateOnce.Restore(Store.Read(d => d.UpdateShown.ToList()), Store.Read(d => d.UpdatePushed.ToList()));
        Updater.Changed += OnUpdateChanged;
        // Spulen, die beim Start schon knapp sind, nicht gleich melden
        _lowOnce.Seed(LowSpools(), Store.Read(d => d.LowHeld.ToList()), Store.Read(d => d.LowHeldPush.ToList()));

        // Ausnahme in einem Zeitgeber-Thread beendet das ganze Programm: abfangen und protokollieren
        _storeTimer = new System.Threading.Timer(_ =>
        {
            try { Emit("store.changed", null); CheckLowStock(); }
            catch (Exception ex) { Log.Error("Store", ex); }
        }, null, Timeout.Infinite, Timeout.Infinite);
        // Beim Beenden schreiben Drucker noch (Ende einer Aufnahme), wenn der Zeitgeber schon weg ist
        Store.Changed += () => { try { _storeTimer.Change(120, Timeout.Infinite); } catch (ObjectDisposedException) { } };
        Store.SaveFailing += () => Emit("toast", new { kind = "error", text = Tr.T("Änderungen lassen sich gerade nicht speichern (Platte voll oder Datei gesperrt?). Das Programm versucht es weiter.",
            "Changes can't be saved right now (disk full or file locked?). The program keeps trying.") });
        Library.Changed += dirs => Emit("files.changed", dirs);
        Library.DownloadAdded += OnDownloadAdded;
        Printers.StatusChanged += st => { Emit("printer.status", st); UpdateTray(); };
        Printers.Notify += (ev, data) => { Emit(ev, data); NotifyWindows(ev, data); };
        Printers.PushRequest += PushEvent;
        Printers.CameraFrame += (id, jpeg) => Emit("camera.frame", new { id, data = Convert.ToBase64String(jpeg) });
        Printers.CameraFailed += (id, msg) => Emit("camera.error", new { id, message = Tr.Message(msg) });
        Printers.CamerasStopped += () => Emit("camera.stopped", null);

        Register();
    }

    public void Start()
    {
        Printers.ApplyConfigs();
        Web.Apply();
        UpdateTray();
        _ = Task.Delay(15000).ContinueWith(_ => Housekeeping());
        _housekeeping = new System.Threading.Timer(_ => Housekeeping(), null, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
    }

    private System.Threading.Timer? _housekeeping;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    /// <summary>Stündlich: Sicherung des Tages, alte Fotos und Aufnahmen weg, Fehlertexte gelegentlich auffrischen.</summary>
    private void Housekeeping()
    {
        try
        {
            var before = Store.Read(d => d.Settings.BackupFolderError);
            Store.Backup(false);
            var now = Store.Read(d => d.Settings.BackupFolderError);
            if (now.Length > 0 && now != before)
                Emit("toast", new { kind = "error", text = Tr.Message(now) });
        }
        catch (Exception ex) { Log.Error("Backup", ex); }
        // Pflege wird auch ohne Druck fällig (nach Tagen); dazu nachholen, was in der Ruhezeit zurückgehalten wurde
        try { CheckMaintenance(); CheckLowStock(); CheckUpdateNotice(); } catch (Exception ex) { Log.Error("Hinweise", ex); }
        // Bestand nur ersatzweise leer oder eben durch eine Sicherung ersetzt: Bilder, die gerade zu keinem Druck gehören,
        // braucht der richtige Stand vielleicht noch
        var keep = Store.JustReplaced(AppPaths.Data, AppPaths.Backups, DateTime.Now);
        try { if (!keep) CleanupPhotos(); } catch (Exception ex) { Log.Error("Foto", ex); }
        try { Library.RestartWatchers(); } catch (Exception ex) { Log.Error("Watcher", ex); }   // z. B. NAS war beim Start aus
        try { Printers.CleanupRecordings(); } catch (Exception ex) { Log.Error("Aufnahme", ex); }
        try { if (!keep) Library.CleanupThumbs(); } catch (Exception ex) { Log.Error("Vorschau", ex); }
        var (online, checkedAt) = Store.Read(d => (d.Settings.HmsOnline, d.Settings.HmsCheckedAt));
        if (online && (checkedAt == null || DateTime.Now - checkedAt > TimeSpan.FromDays(30)))
            _ = RefreshHms(false);
    }

    private async Task<object> RefreshHms(bool loud)
    {
        try
        {
            var n = await HmsText.RefreshAsync(Http);
            Store.Write(d => d.Settings.HmsCheckedAt = DateTime.Now);
            return new { count = n, version = HmsText.Version, checkedAt = DateTime.Now };
        }
        catch (Exception ex)
        {
            Log.Info("HMS", ex.Message);
            if (loud) throw new InvalidOperationException("Die Fehlerliste von Bambu Lab ließ sich nicht laden: " + ex.Message);
            return new { count = HmsText.Count, version = HmsText.Version };
        }
    }

    /// <summary>Kamerafotos älter als die eingestellten Tage löschen und am Druck austragen.</summary>
    private void CleanupPhotos()
    {
        var days = Store.Read(d => d.Settings.PhotoKeepDays);
        if (days <= 0) return;
        var limit = DateTime.Now.AddDays(-days);
        var gone = new HashSet<string>();
        foreach (var f in new DirectoryInfo(AppPaths.Photos).GetFiles("*.jpg"))
        {
            if (f.LastWriteTime >= limit) continue;
            try { f.Delete(); gone.Add(f.Name); } catch { }
        }
        if (gone.Count == 0) return;
        Store.Write(d =>
        {
            foreach (var j in d.Jobs)
            {
                if (j.Photo && gone.Contains($"{j.Id}.jpg")) j.Photo = false;
                if (j.FirstLayerPhoto && gone.Contains($"{j.Id}-first.jpg")) j.FirstLayerPhoto = false;
            }
        });
    }

    private DateTime _pushErrorShown = DateTime.MinValue;

    /// <summary>Hinweis aufs Handy, wenn der Nutzer das Ereignis gewählt hat (eigene Auswahl, unabhängig von den Windows-Hinweisen).</summary>
    private void PushEvent(string ev, string title, string text, string kind, byte[]? jpeg)
    {
        var s = Store.Read(d => d.Settings);
        if (!Push.Wants(s, ev, DateTime.Now)) return;
        _ = Task.Run(async () =>
        {
            var errors = await Push.SendAsync(s, title, text, kind, jpeg);
            if (errors.Count > 0 && DateTime.Now - _pushErrorShown > TimeSpan.FromHours(1))
            {
                _pushErrorShown = DateTime.Now;
                Emit("toast", new { kind = "error", text = Tr.T("Handy-Hinweis nicht zugestellt: ", "Phone notification not delivered: ") + string.Join("; ", errors) });
            }
        });
    }

    // ---------------------------------------------------------------- Infobereich und Hinweise

    private void UpdateTray()
    {
        string text;
        var all = Printers.All();
        var bar = Taskbar.State.None;
        var pct = 0;
        if (all.Count == 0) text = Tr.T("Kein Drucker eingerichtet", "No printer set up");
        else
        {
            var p = all.FirstOrDefault(x => x.Link == "online" && x.Stage is "RUNNING" or "PAUSE")
                    ?? all.FirstOrDefault(x => x.Link == "online" && x.Stage is "PREPARE" or "SLICING")
                    ?? all.FirstOrDefault(x => x.Link == "online") ?? all[0];
            var rest = $"{p.RemainingMin / 60}:{p.RemainingMin % 60:00} h";
            var end = $"{DateTime.Now.AddMinutes(p.RemainingMin):HH:mm}";
            text = p.Link != "online" ? p.Name + Tr.T(": nicht verbunden", ": not connected")
                : p.Stage == "RUNNING" ? p.Name + Tr.T($": druckt, {p.Percent} %, noch {rest}, fertig {end}", $": printing, {p.Percent} %, {rest} left, done at {end}")
                : p.Stage == "PAUSE" ? p.Name + Tr.T($": pausiert bei {p.Percent} %", $": paused at {p.Percent} %")
                : p.Stage is "PREPARE" or "SLICING" ? p.Name + Tr.T(": bereitet vor", ": preparing")
                : p.Stage == "FAILED" ? p.Name + (PrinterManager.EndResult(p) == "cancelled" ? Tr.T(": Druck abgebrochen", ": print cancelled") : Tr.T(": Druck fehlgeschlagen", ": print failed"))
                : p.Stage == "BUSY" ? p.Name + Tr.T(": beschäftigt", ": busy")
                : p.Stage is "OFFLINE" or "UNKNOWN" or "INIT" ? p.Name + Tr.T(": nicht bereit", ": not ready")
                : p.Name + Tr.T(": bereit", ": ready");
            if (p.Link == "online")
            {
                pct = p.Percent;
                bar = p.Stage switch { "RUNNING" => Taskbar.State.Normal, "PREPARE" or "SLICING" => Taskbar.State.Indeterminate, "PAUSE" => Taskbar.State.Paused, _ => Taskbar.State.None };
            }
        }
        if (!Store.Read(d => d.Settings.TaskbarProgress)) bar = Taskbar.State.None;
        var ver = Updater.State is "available" or "ready" ? Updater.Latest : null;
        var key = text + "|" + ver + "|" + bar + "|" + pct;
        if (key == _trayText) return;
        _trayText = key;
        _form.TrayStatus(text, ver, bar, pct);
    }

    private void OnUpdateChanged()
    {
        Emit("update.changed", Updater.Snapshot());
        UpdateTray();
        CheckUpdateNotice();
    }

    private void CheckUpdateNotice()
    {
        var state = Updater.State;
        if (state is "available" or "ready")
        {
            var ver = Updater.Latest;
            if (ver == null) return;
            var (quiet, pushQuiet) = QuietNow();
            var (show, push) = _updateOnce.Take(UpdateKeys(ver, state, _updateOnce.Done().Shown), quiet, pushQuiet);
            var done = _updateOnce.Done();
            if (Store.Read(d => !d.UpdateShown.SequenceEqual(done.Shown) || !d.UpdatePushed.SequenceEqual(done.Pushed)))
                Store.WriteQuiet(d => (d.UpdateShown, d.UpdatePushed) = done);
            if (show.Count > 0 && Store.Read(d => d.Settings.NotifyUpdate))
                NotifyUser(state == "ready" ? Tr.T($"Update {ver} ist bereit", $"Update {ver} is ready") : Tr.T($"Materialmanager {ver} ist da", $"Materialmanager {ver} is available"),
                    state == "ready" ? Tr.T("Wird beim Beenden installiert.", "Installs when you quit.") : Tr.T("In den Einstellungen unter „Programm-Update“ installieren.", "Install it in Settings under “Program update”."), "update", "settings");
            // Aufs Handy nur einmal je Version, nicht noch einmal, wenn sie geladen ist
            if (push.Contains(UpdateKeys(ver, "available")[0]))
                PushEvent("update", Tr.T($"Materialmanager {ver} ist da", $"Materialmanager {ver} is available"), Tr.T("Update in den Einstellungen installieren.", "Install the update in Settings."), "info", null);
        }
    }

    /// <summary>„Bereit“ schließt „da“ mit ein: wird ein geladenes Update wieder verworfen, ist die Version nicht noch einmal neu.
    /// War es schon einmal bereit (<paramref name="shown"/>), bleibt auch das gemeldet: es wird nach einem Neustart erneut geladen.</summary>
    public static List<string> UpdateKeys(string ver, string state, List<string>? shown = null) => state == "ready" || shown?.Contains(ver + "ready") == true ? [ver + "available", ver + "ready"] : [ver + "available"];

    /// <summary>Textdatei lesen: UTF-8 (oder was die Datei am Anfang angibt), sonst Windows-1252. So speichert Excel „CSV (Trennzeichen-getrennt)“.</summary>
    public static string ReadText(string file)
    {
        var bytes = File.ReadAllBytes(file);
        try
        {
            using var r = new StreamReader(new MemoryStream(bytes), new System.Text.UTF8Encoding(false, true), true);
            return r.ReadToEnd();
        }
        catch (System.Text.DecoderFallbackException)
        {
            return System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(bytes);
        }
    }

    private void OnDownloadAdded(string path)
    {
        var name = Path.GetFileName(path);
        Emit("downloads.added", new { path, name });
        if (Store.Read(d => d.Settings.NotifyDownloads))
            NotifyUser(Tr.T("Neue Druckdatei geladen", "New print file downloaded"), name, "info", "downloads");
        PushEvent("download", Tr.T("Neue Druckdatei geladen", "New print file downloaded"), name, "info", null);
    }

    /// <summary>Hinweis von Windows, außer in der Ruhezeit.</summary>
    private void NotifyUser(string title, string text, string kind = "info", string? page = null)
    {
        if (QuietNow().Windows) return;
        _form.Notify(title, text, kind, page);
    }

    /// <summary>Ist gerade Ruhezeit, für Hinweise von Windows und (falls dort gewählt) fürs Handy?</summary>
    private (bool Windows, bool Push) QuietNow() => Store.Read(d =>
    {
        var quiet = d.Settings.QuietHours && InQuietTime(DateTime.Now.TimeOfDay, d.Settings.QuietFrom, d.Settings.QuietTo);
        return (quiet, quiet && d.Settings.PushQuiet);
    });

    public static bool InQuietTime(TimeSpan now, string from, string to)
    {
        if (!TimeSpan.TryParse(from, out var a) || !TimeSpan.TryParse(to, out var b) || a == b) return false;
        return a < b ? now >= a && now < b : now >= a || now < b;   // über Mitternacht
    }

    /// <summary>Meldet fällige Pflege einmal (bis sie erledigt ist). In der Ruhezeit bleibt sie offen und kommt danach.</summary>
    private void CheckMaintenance()
    {
        var (quiet, pushQuiet) = QuietNow();
        if (quiet && pushQuiet || !Store.Read(d => d.Maintenance.Any(m => !m.Notified && !(quiet && m.Pushed) && Data.Maintenance.Evaluate(d, m).Due))) return;
        var (show, push) = Store.Write(d => TakeMaintenance(d, quiet, pushQuiet));
        string Title(int n) => n == 1 ? Tr.T("Wartung fällig", "Maintenance due") : Tr.T($"{n} Wartungen fällig", $"{n} maintenance tasks due");
        if (show.Count > 0 && Store.Read(d => d.Settings.NotifyMaintenance))
            NotifyUser(Title(show.Count), string.Join("\n", show.Take(3)), "maint", "printers");
        if (push.Count > 0)
            PushEvent("maint", Title(push.Count), string.Join("\n", push.Take(5)), "maint", null);
    }

    /// <summary>Fällige, noch nicht gemeldete Pflege je Weg (Windows, Handy) und als gemeldet merken.</summary>
    public static (List<string> Show, List<string> Push) TakeMaintenance(AppData d, bool quiet, bool pushQuiet)
    {
        List<string> show = [], push = [];
        foreach (var m in d.Maintenance.Where(m => !m.Notified && Data.Maintenance.Evaluate(d, m).Due))
        {
            var text = d.Printers.FirstOrDefault(p => p.Id == m.PrinterId)?.Name is { } printer ? $"{m.Name} ({printer})" : m.Name;
            if (!pushQuiet && !m.Pushed) { push.Add(text); m.Pushed = true; }
            if (!quiet) { show.Add(text); m.Notified = true; m.Pushed = false; }
        }
        return (show, push);
    }

    /// <summary>
    /// K-Wert der Spule ins Fach bringen: gespeichertes Kalibrierprofil des Druckers wählen, sonst (Modus „set“) den Wert direkt setzen.
    /// </summary>
    private async Task<bool> ApplyK(string printerId, PrinterStatus st, TrayState tray, Spool spool, string filamentId, bool force = false)
    {
        var mode = Store.Read(d => d.Settings.KMode);
        if (mode == "off" && !force) return false;
        if (PrinterManager.NozzleOf(st, tray.Extruder) is not { } nozzle) return false;   // Düse unbekannt: nichts raten
        var e = PaEntry.Find(spool.Pa, printerId, nozzle, tray.Extruder);
        if (e == null) return false;
        if (Printers.Get(printerId) is not BambuPrinter pr) return false;   // K-Werte setzt sonst der Slicer
        if (e.CaliIdx is >= 0 && mode != "set") await pr.SelectCalibration(tray.AmsId, tray.TrayId, e.CaliIdx.Value, filamentId, nozzle);
        else await pr.SetK(tray.AmsId, tray.TrayId, e.K);
        return true;
    }

    private void NotifyWindows(string ev, object data)
    {
        if (ev == "printer.cooled")
        {
            var c = JsonSerializer.SerializeToElement(data, Store.Json);
            NotifyUser(Tr.T("Teil kann runter", "Part can come off"), Tr.T($"{S(c, "name")} auf {S(c, "printer")}: Druckbett hat {c.GetProperty("temp").GetDouble():0} °C", $"{S(c, "name")} on {S(c, "printer")}: bed is at {c.GetProperty("temp").GetDouble():0} °C"), "ok", "printers");
            return;
        }
        if (ev == "job.almost")
        {
            var a = JsonSerializer.SerializeToElement(data, Store.Json);
            if (Store.Read(d => d.Settings.NotifyAlmostDone))
                NotifyUser(Tr.T("Druck fast fertig", "Print almost done"), Tr.T($"{S(a, "name")} auf {S(a, "printer")}: noch {S(a, "minutes")} min", $"{S(a, "name")} on {S(a, "printer")}: {S(a, "minutes")} min left"), "info", "printers");
            return;
        }
        if (ev != "job.ended") return;
        CheckMaintenance();
        var el = JsonSerializer.SerializeToElement(data, Store.Json);
        var name = S(el, "name");
        var printer = S(el, "printer");
        var result = S(el, "result");
        var (done, err) = Store.Read(d => (d.Settings.NotifyPrintDone, d.Settings.NotifyPrintError));
        var where = Tr.T($"{name} auf {printer}", $"{name} on {printer}");
        if (B(el, "open")) { if (done || err) NotifyUser(Tr.T("Wurde der Druck fertig?", "Did the print finish?"), where, "info", "history"); }
        else if (result == "finished" && done) NotifyUser(Tr.T("Druck fertig", "Print finished"), where, "ok", "printers");
        else if (result != "finished" && err) NotifyUser(result == "failed" ? Tr.T("Druck fehlgeschlagen", "Print failed") : Tr.T("Druck abgebrochen", "Print cancelled"), where, "error", "printers");
    }

    private List<string> LowSpools() => Store.Read(LowSpools);
    // Wie die Oberfläche (lowLimit in util.ts): „unter“ der Grenze, eine negative eigene Grenze gilt nicht
    public static List<string> LowSpools(AppData d) =>
        d.Spools.Where(s => s.Status == "active" && s.Remaining > 0 && s.Remaining < (s.LowStock is >= 0 and var own ? own : d.Settings.LowStockGrams)).Select(s => s.Id).ToList();

    /// <summary>Meldet eine Spule einmal, sobald sie unter die Warngrenze fällt.</summary>
    private void CheckLowStock()
    {
        var (quiet, pushQuiet) = QuietNow();
        var low = LowSpools();
        var (show, push) = _lowOnce.Take(low, quiet, pushQuiet);
        var held = _lowOnce.Held(low);
        if (Store.Read(d => !d.LowHeld.SequenceEqual(held.Show) || !d.LowHeldPush.SequenceEqual(held.Push)))
            Store.WriteQuiet(d => (d.LowHeld, d.LowHeldPush) = held);
        List<string> Names(List<string> ids) => Store.Read(d => d.Spools.Where(s => ids.Contains(s.Id)).Select(s => $"{s.Brand} {s.Material} {s.ColorName} ({s.Remaining:0} g)".Trim()).ToList());
        string Title(int n) => n == 1 ? Tr.T("Spule wird knapp", "Spool running low") : Tr.T($"{n} Spulen werden knapp", $"{n} spools running low");
        if (push.Count > 0)
            PushEvent("low", Title(push.Count), string.Join("\n", Names(push).Take(5)), "low", null);
        if (show.Count > 0 && Store.Read(d => d.Settings.NotifyLowStock))
            NotifyUser(Title(show.Count), string.Join("\n", Names(show).Take(3)), "low", "spools");
    }

    public async Task InstallUpdateAndRestartAsync()
    {
        try
        {
            if (await Updater.InstallNowAsync()) _form.RestartAfterUpdate();
        }
        catch (Exception ex)
        {
            Emit("toast", new { kind = "error", text = Tr.Message(ex.Message) });
        }
    }

    // ---------------------------------------------------------------- Nachrichten

    public async void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string? id = null, method = null;
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            id = root.TryGetProperty("id", out var idEl) ? idEl.ToString() : null;
            method = root.GetProperty("method").GetString() ?? "";
            var prms = root.TryGetProperty("params", out var pe) ? pe.Clone() : default;
            if (!_h.TryGetValue(method, out var handler)) throw new InvalidOperationException($"Unbekannte Funktion: {method}");
            var result = await handler(prms, e);
            if (id != null) Post(new { id, ok = true, result });
        }
        catch (Exception ex)
        {
            if (ex is not InvalidOperationException and not IOException and not UnauthorizedAccessException) Log.Error("RPC " + method, ex);
            if (id != null) Post(new { id, ok = false, error = Tr.Message(Friendly(ex)) });
        }
    }

    private static string Friendly(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "Zugriff verweigert. Die Datei ist schreibgeschützt oder von einem anderen Programm geöffnet.",
        FileNotFoundException or DirectoryNotFoundException => ex.Message.Contains("nicht") ? ex.Message : "Datei oder Ordner wurde nicht gefunden.",
        IOException io when io.HResult == unchecked((int)0x80070020) => "Die Datei ist gerade in einem anderen Programm geöffnet.",
        AggregateException ag when ag.InnerException != null => Friendly(ag.InnerException),
        _ => ex.Message,
    };

    public void Emit(string ev, object? data) => Post(new { @event = ev, data });

    private void Post(object msg)
    {
        var json = JsonSerializer.Serialize(msg, Store.Json);
        _form.PostToWeb(json);
    }

    // ---------------------------------------------------------------- Funktionen

    // Eine Lambda mit „return null“ passt auf beide Überladungen; ein null-Task wird hier abgefangen.
    // Auch asynchrone im Hintergrund: was vor dem ersten Warten läuft (ffmpeg entpacken, 3MF lesen), hielte sonst das Fenster an.
    // Im eigenen Dateidialog gewählte Dateien: dürfen einmal von außerhalb der Bibliothek übernommen werden
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> _picked = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Laufende Dateisuche je Suchfeld (Dateien-Seite, Strg+K).</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, CancellationTokenSource> _searches = new();
    private bool TakePicked(string path)
    {
        string full;
        try { full = Path.GetFullPath(path); } catch { return false; }
        return _picked.TryRemove(full, out var at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(30);
    }

    /// <summary>
    /// Pfade, die ein Programm starten oder den erlaubten Bereich erweitern, nimmt das Programm nur aus dem eigenen
    /// Auswahldialog an (oder unverändert, leer, innerhalb der Bibliothek). Sonst könnte ein einziger Aufruf alle Sperren lösen.
    /// </summary>
    private void CheckPaths(Settings s, Settings before)
    {
        bool Same(string a, string b) => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        void Folder(string now, string was)
        {
            if (now == "" || Same(now, was) || TakePicked(now) || Library.IsAllowed(now)) return;
            throw new InvalidOperationException("Ordner bitte über „Ändern“ wählen.");
        }
        Folder(s.QueueFolder, before.QueueFolder);
        Folder(s.ArchiveFolder, before.ArchiveFolder);
        Folder(s.DownloadsFolder, before.DownloadsFolder);
        Folder(s.TimelapseFolder, before.TimelapseFolder);
        Folder(s.RecordFolder, before.RecordFolder);
        Folder(s.BackupFolder, before.BackupFolder);
        foreach (var l in s.Libraries.Where(l => !before.Libraries.Any(b => Same(b.Path, l.Path))))
            Folder(l.Path, "");
        if (s.SlicerPath != "" && !Same(s.SlicerPath, before.SlicerPath) && !TakePicked(s.SlicerPath))
            throw new InvalidOperationException("Den Slicer bitte über „Wählen“ auswählen.");
        if (s.FfmpegPath != "" && !Same(s.FfmpegPath, before.FfmpegPath) && !TakePicked(s.FfmpegPath)
            && FfmpegPathProblem(s.FfmpegPath, Ffmpeg.Installed()) is { } problem)
            throw new InvalidOperationException(problem);
    }

    /// <summary>Nach dem Speichern der Einstellungen oder dem Einspielen einer Sicherung: Sprache, Handy-Seite, Infobereich,
    /// Zoom und Farben gleich anwenden.</summary>
    private void ApplySettings(Settings s, double zoomBefore)
    {
        if (Tr.En != (s.Language == "en"))
        {
            Tr.Set(s.Language);
            _trayText = "";   // Text im Infobereich in der neuen Sprache neu setzen
            UpdateTray();
        }
        Web.Apply();
        _ = Updater.ModeChangedAsync();
        _form.ApplyShellSettings();
        if (Math.Abs(s.UiZoom - zoomBefore) > 0.001) _form.ApplyZoom(s.UiZoom);
        _form.ApplyTheme(s.Theme);
    }

    /// <summary>Öffnen und „im Slicer öffnen“: alles außer Programmen, Verknüpfungen und Skripten (die würde Windows ausführen).</summary>
    /// <returns>Der volle Pfad, der geöffnet werden darf (so, wie Windows ihn auflöst).</returns>
    public static string GuardOpenable(string path, bool mustExist = true)
    {
        var full = Path.GetFullPath(path);
        if (Directory.Exists(full)) return full;
        // Ohne Endung hängt Windows beim Öffnen selbst .exe/.cmd an, wenn es die Datei so nicht gibt
        if (mustExist && !File.Exists(full)) throw new FileNotFoundException("Die Datei gibt es nicht mehr.");
        // Kurzname („X~1.APP“ für eine .appref-ms): Windows öffnet nach dem langen Namen, also den prüfen
        if (mustExist) full = LongName(full);
        // Punkt oder Leerzeichen am Ende und Datenströme („a.txt:x.exe“): .NET sieht keine Endung, Windows startet trotzdem
        var name = Path.GetFileName(path);
        if (name.EndsWith('.') || name.EndsWith(' ') || full.IndexOf(':', 2) >= 0)
            throw new InvalidOperationException("Diese Dateiart öffnet das Programm nicht.");
        var ext = Path.GetExtension(full).ToLowerInvariant();
        if (ext is ".exe" or ".com" or ".bat" or ".cmd" or ".ps1" or ".psm1" or ".psd1" or ".ps1xml" or ".psc1" or ".vbs" or ".vbe" or ".vb"
            or ".js" or ".jse" or ".wsf" or ".wsh" or ".wsc" or ".ws" or ".msi" or ".msp" or ".mst" or ".scr" or ".pif" or ".cpl" or ".hta"
            or ".lnk" or ".url" or ".website" or ".scf" or ".reg" or ".jar" or ".msc" or ".chm" or ".py" or ".pyw" or ".pyc" or ".pyz"
            or ".appx" or ".appxbundle" or ".msix" or ".msixbundle" or ".appinstaller" or ".xll" or ".xbap" or ".diagcab" or ".gadget"
            or ".shb" or ".shs" or ".appref-ms" or ".application" or ".settingcontent-ms" or ".library-ms" or ".searchconnector-ms"
            or ".dll" or ".sys" or ".inf" || (ext.Length > 1 && AssocIsDangerous(ext)))
            throw new InvalidOperationException("Diese Dateiart öffnet das Programm nicht.");
        return full;
    }

    /// <summary>ffmpeg aus der Liste ohne „Wählen“: nur aus geschützten Ordnern (Programme, WinGet). „C:\ffmpeg\bin“ oder
    /// Ordner aus PATH kann jedes Konto anlegen; dort muss der Nutzer die Datei selbst wählen.</summary>
    public static string? FfmpegPathProblem(string path, IEnumerable<FfmpegFound> installed)
    {
        if (!installed.Any(f => string.Equals(Files.Library.Full(f.Path), Files.Library.Full(path), StringComparison.OrdinalIgnoreCase)))
            return "ffmpeg bitte aus der Liste oder über „Wählen“ auswählen.";
        return Ffmpeg.Trusted(path) ? null : "Dieses ffmpeg liegt in einem Ordner, in den jedes Konto schreiben kann. Bitte über „Wählen“ bestätigen.";
    }

    /// <summary>Gespeichert wird aus der Oberfläche nur CSV und JSON: Filter und Name kommen von dort, eine „.cmd“ wäre ein Programm.</summary>
    public static bool SaveTextAllowed(string path) => Path.GetExtension(path).ToLowerInvariant() is ".csv" or ".json";

    /// <summary>Kamerafotos: eigener Ordner unter „Bilder“.</summary>
    public static string PhotoDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Materialmanager");

    /// <summary>„Im Explorer zeigen“: nur vorhandene Dateien und Ordner aus den eigenen Ordnern oder dem Fotoordner.
    /// Ein Pfad mit Anführungszeichen gibt es nie; er schöbe sonst eigene Schalter in die Befehlszeile des Explorers.</summary>
    public static string RevealTarget(string path, Func<string, bool> allowed)
    {
        var full = Files.Library.Full(path);
        if (full.Contains('"')) throw new InvalidOperationException("Ungültiger Pfad.");
        // Erst die Erlaubnis, dann die Platte: schon das Nachsehen auf „\\fremder-server\…“ schickt die Windows-Anmeldung dorthin
        var inPhotos = string.Equals(Path.GetDirectoryName(full), Files.Library.Full(PhotoDir), StringComparison.OrdinalIgnoreCase);
        if (!inPhotos && !allowed(full)) throw new UnauthorizedAccessException("Dieser Pfad liegt außerhalb deiner Bibliotheksordner.");
        if (!File.Exists(full) && !Directory.Exists(full))
            // NAS schläft: der Ordner darüber fehlt auch, die Datei ist nicht unbedingt weg
            throw Directory.Exists(Path.GetDirectoryName(full)) ? new FileNotFoundException("Die Datei gibt es nicht mehr.")
                : new IOException("Der Ordner ist gerade nicht erreichbar.");
        return full;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathNameW(string shortPath, System.Text.StringBuilder longPath, uint size);

    /// <summary>Der lange Name einer vorhandenen Datei (8.3-Kurznamen aufgelöst); im Zweifel der Pfad wie übergeben.</summary>
    public static string LongName(string path)
    {
        var sb = new System.Text.StringBuilder(1024);
        var n = GetLongPathNameW(path, sb, (uint)sb.Capacity);
        if (n > sb.Capacity) { sb.Capacity = (int)n; n = GetLongPathNameW(path, sb, n); }
        return n > 0 && n <= sb.Capacity ? sb.ToString() : path;
    }

    // Nur „X:\…“ gilt als lokal: „\\host“, „//host“, „\\?\UNC\…“ oder „\??\UNC\…“ führen alle ins Netz
    private static bool Unc(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            return !(full.Length >= 3 && char.IsAsciiLetter(full[0]) && full[1] == ':' && full[2] == '\\');
        }
        catch { return true; }
    }

    private string? FolderDialog(string title, string? start)
    {
        using var dlg = new FolderBrowserDialog { Description = title, UseDescriptionForTitle = true, ShowNewFolderButton = true };
        if (start != null) dlg.InitialDirectory = start;
        if (dlg.ShowDialog(_form) != DialogResult.OK) return null;
        _picked[Path.GetFullPath(dlg.SelectedPath)] = DateTime.UtcNow;
        return dlg.SelectedPath;
    }

    // Windows' eigene Liste gefährlicher Dateiarten (auch die von installierten Programmen)
    [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool AssocIsDangerous(string assoc);

    private void On(string name, Func<JsonElement, Task<object?>> f) => _h[name] = (p, _) => Task.Run(() => f(p) ?? Task.FromResult<object?>(null));
    // Synchrone Funktionen laufen im Hintergrund, damit lange Dateiaktionen das Fenster nicht blockieren.
    // Dialoge gehen über _form.Ui() zurück auf den Fenster-Thread.
    private void On(string name, Func<JsonElement, object?> f) => _h[name] = (p, _) => Task.Run(() => f(p));

    /// <summary>Pfad zu einer Aufnahme (v = Aufnahme-ID) oder dem Zeitraffer eines Drucks (t = Druck-ID); nur eigene Einträge.</summary>
    public string? MediaPath(string? video, string? job)
    {
        var path = video != null ? Store.Read(d => d.Videos.FirstOrDefault(v => v.Id == video)?.Path)
            : job != null ? Store.Read(d => d.Jobs.FirstOrDefault(j => j.Id == job)?.Timelapse)
            : null;
        return IsMedia(path) ? path : null;
    }

    /// <summary>Aufnahmen und Zeitraffer sind Videos. Ein anderer Pfad im Eintrag (eingespielte Sicherung) wird weder gezeigt noch gestartet.</summary>
    public static bool IsMedia(string? path) =>
        path != null && Path.GetExtension(path).ToLowerInvariant() is ".mp4" or ".avi" or ".mkv" or ".mov" or ".webm";

    private string VideoPath(string id)
    {
        var path = Store.Read(d => d.Videos.FirstOrDefault(v => v.Id == id)?.Path);
        if (!IsMedia(path) || !File.Exists(path)) throw new InvalidOperationException("Die Aufnahme gibt es nicht mehr.");
        return path;
    }

    private static string S(JsonElement p, string k) => p.ValueKind == JsonValueKind.Object && p.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : "";
    private static string? SN(JsonElement p, string k) => p.ValueKind == JsonValueKind.Object && p.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
    private static double D(JsonElement p, string k) => p.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.TryParse(S(p, k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : 0;
    private static bool B(JsonElement p, string k) => p.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    private static T O<T>(JsonElement p, string k) => R(p.GetProperty(k).Deserialize<T>(Store.Json)!);
    /// <summary>Was die Oberfläche schickt, wie eine geladene Sicherung ausbessern: „null“ in Text oder Listen brächte sonst später Abstürze.</summary>
    private static T R<T>(T o) { if (o != null && !typeof(T).IsValueType && typeof(T) != typeof(string)) Store.Repair(o); return o; }
    private static List<string> L(JsonElement p, string k) => p.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.ToString()).ToList() : [];

    private void Register()
    {
        // ---- Gesamtzustand
        // Einmal unter der Sperre in JSON wandeln (statt tief kopieren und danach noch einmal): bei Tausenden Drucken spürbar
        On("state.get", _ => Store.Read(d => JsonSerializer.SerializeToElement(new
        {
            settings = d.Settings,
            spools = d.Spools,
            // Vollständig: Statistik, Jahresrückblick und Düsenstunden rechnen über alles (die Listen zeigen nur die neuesten)
            usage = d.Usage,
            jobs = d.Jobs,
            lastEndAt = d.LastEndAt,
            printers = d.Printers,
            slotLinks = d.SlotLinks,
            brands = d.Brands,
            nozzles = d.Nozzles,
            shopping = d.Shopping,
            emptySpools = d.EmptySpools,
            stocktake = d.Stocktake,
            maintenance = Data.Maintenance.View(d),
            scheduled = d.Scheduled,
            videos = d.Videos,
            fileProjects = d.FileNotes.Where(n => n.Project.Length > 0).Select(n => new { n.Path, n.Project }).ToList(),
        }, Store.Json)));
        On("app.info", _ => new
        {
            version = typeof(AppHost).Assembly.GetName().Version?.ToString(3),
            dataFile = Store.FilePath,
            dataFolder = AppPaths.Data,
            backups = AppPaths.Backups,
            slicer = Library.FindSlicer(),
            ffmpeg = Ffmpeg.BundledVersion,
            photos = AppPaths.Photos,
            timelapseDir = PrinterManager.TimelapseDir(Store.Read(d => d.Settings)),
            recordDir = PrinterManager.RecordDir(Store.Read(d => d.Settings)),
            hms = new { count = HmsText.Count, version = HmsText.Version },
            catalog = new { materials = Catalog.Materials },
        });
        On("settings.save", p =>
        {
            var s = R(p.Deserialize<Settings>(Store.Json)!);
            // Was die Oberfläche geändert hat (ältere Fassungen schicken das nicht: dann alles wie geschickt)
            var changed = p.TryGetProperty("changed", out var ch) && ch.ValueKind == JsonValueKind.Array
                ? ch.EnumerateArray().Select(x => x.GetString() ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
            s.BrandSpoolWeights = Store.CaseFree(s.BrandSpoolWeights);
            var old = Store.Read(d => (d.Settings.QueueFolder, d.Settings.ArchiveFolder, string.Join("|", d.Settings.Libraries.Select(l => l.Path)), d.Settings.DownloadsFolder));
            CheckPaths(s, Store.Snapshot(d => d.Settings));
            var zoomBefore = Store.Read(d => d.Settings.UiZoom);
            var autostartBefore = Store.Read(d => d.Settings.Autostart);
            Store.Write(d =>
            {
                // Was nur das Programm selbst schreibt, bleibt erhalten (die Oberfläche kann einen älteren Stand haben)
                s.WindowBounds = d.Settings.WindowBounds;
                s.WindowMaximized = d.Settings.WindowMaximized;
                s.UpdateCheckedAt = d.Settings.UpdateCheckedAt;
                s.HmsCheckedAt = d.Settings.HmsCheckedAt;
                s.BackupFolderError = s.BackupFolder == d.Settings.BackupFolder ? d.Settings.BackupFolderError : "";
                // Reihenfolge der Warteschlange gehört dem Programm (Archivieren, nach oben bei Abbruch …)
                s.QueueOrder = d.Settings.QueueOrder;
                // Lagerorte und Leergewichte ergänzt auch das Programm (neuer Ort an einer Spule, Marke umbenannt):
                // nur übernehmen, wenn die Oberfläche sie selbst geändert hat, sonst bleibt der gespeicherte Stand
                if (changed != null && !changed.Contains("locations")) s.Locations = d.Settings.Locations;
                if (changed != null && !changed.Contains("brandSpoolWeights"))
                    s.BrandSpoolWeights = new Dictionary<string, double>(d.Settings.BrandSpoolWeights, StringComparer.OrdinalIgnoreCase);
                s.PushEvents = s.PushEvents.Where(e => Push.Events.Contains(e)).Distinct().ToList();
                d.Settings = s;
            });
            // Registry gesperrt: melden, aber Handy-Seite, Sprache und Oberfläche trotzdem anwenden (neue PIN meldet Handys ab)
            string? autostartError = null;
            // Auch beim Wiedereinschalten: gespeichert ist noch „an“, im Task-Manager aber abgeschaltet
            if (s.Autostart != autostartBefore || changed?.Contains("autostart") == true)
                try { Util.Autostart.Set(s.Autostart); }
                catch (Exception ex)
                {
                    Log.Error("Autostart", ex);
                    autostartError = ex.Message;
                    // Gespeichert wird, was wirklich gilt: sonst versucht es das nächste Speichern nie wieder
                    Store.Write(d => d.Settings.Autostart = autostartBefore);
                }
            ApplySettings(s, zoomBefore);
            var now = (s.QueueFolder, s.ArchiveFolder, string.Join("|", s.Libraries.Select(l => l.Path)), s.DownloadsFolder);
            if (old != now)
            {
                Library.EnsureFolders();
                Library.RestartWatchers();
            }
            if (autostartError != null)
                throw new InvalidOperationException(Tr.T("Gespeichert, aber der Autostart ließ sich nicht ändern: ", "Saved, but autostart could not be changed: ") + autostartError);
            return null;
        });
        On("window.theme", p => { _form.ApplyChrome(S(p, "look"), S(p, "bg"), S(p, "fg")); return null; });
        On("window.reset", _ => { _form.ResetWindow(); return null; });
        On("app.quit", _ => { _form.ExitApp(); return null; });
        On("web.status", _ => new { running = Web.Running, port = Web.Port, urls = Web.Urls(), error = Web.Error });
        On("web.newPin", _ => System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000, 1000000).ToString());

        // ---- Programm-Update und Changelog
        On("update.status", _ => Updater.Snapshot());
        On("ffmpeg.status", _ =>
        {
            var (mode, custom) = Store.Read(d => (d.Settings.FfmpegMode, d.Settings.FfmpegPath));
            var installed = Ffmpeg.Installed();
            var active = Ffmpeg.Resolve(mode, custom, extract: false, installed);
            var own = Ffmpeg.Own(false);
            return new
            {
                mode,
                customPath = custom,
                active = active is null ? null : new { path = active.Path, version = active.Version, source = active.Source },
                own = own is null ? null : new { path = own.Path, version = own.Version, source = own.Source },
                installed = installed.Select(f => new { path = f.Path, version = f.Version, source = f.Source }),
            };
        });
        On("ffmpeg.check", async _ => { await Updater.CheckFfmpegAsync(manual: true); return Updater.Snapshot(); });
        On("ffmpeg.install", async _ => { await Updater.InstallFfmpegAsync(); return Updater.Snapshot(); });
        On("update.check", async _ => { await Updater.CheckAsync(manual: true); return Updater.Snapshot(); });
        On("update.install", async _ =>
        {
            if (!AppUpdate.CanSelfUpdate)
            {
                Process.Start(new ProcessStartInfo(AppUpdate.ReleasesPage.ToString()) { UseShellExecute = true });
                return new { restarting = false, openedPage = true };
            }
            var ok = await Updater.InstallNowAsync();
            if (ok) _form.RestartAfterUpdate();
            return new { restarting = ok, openedPage = false };
        });
        On("app.changelog", _ => Changelog.Load());
        On("autostart.state", _ => new { on = Util.Autostart.IsOn() });

        // ---- Spulen
        On("spools.save", p => Inventory.Save(R(p.Deserialize<Spool>(Store.Json)!),
            p.TryGetProperty("baseRemaining", out var br) && br.ValueKind == JsonValueKind.Number ? br.GetDouble() : null,
            p.TryGetProperty("opened", out var op) && op.ValueKind == JsonValueKind.Object ? R(op.Deserialize<Spool>(Store.Json)) : null, B(p, "useEmpty"), B(p, "weighed"), B(p, "weightTyped")));
        On("spools.duplicate", p => Inventory.Duplicate(S(p, "id"), (int)D(p, "count"), B(p, "asEntered")));
        On("spools.delete", p => { Inventory.Delete(L(p, "ids")); return null; });
        On("brands.save", p => Inventory.SaveBrand(SN(p, "oldName"), R(p.GetProperty("brand").Deserialize<BrandInfo>(Store.Json)!)));
        On("brands.favorite", p => Inventory.SetFavorite(S(p, "name"), p.GetProperty("favorite").GetBoolean()));
        On("brands.delete", p => { Inventory.DeleteBrand(S(p, "name")); return null; });
        On("nozzles.save", p => Nozzles.Save(R(p.GetProperty("nozzle").Deserialize<Nozzle>(Store.Json)!), Math.Max(1, (int)D(p, "count"))));
        On("nozzles.install", p => Nozzles.Install(S(p, "id"), S(p, "printerId"), S(p, "position")));
        On("nozzles.remove", p => Nozzles.Remove(S(p, "id"), S(p, "state")));
        On("nozzles.delete", p => { Nozzles.Delete(L(p, "ids")); return null; });
        On("shopping.save", p => Shopping.Save(R(p.GetProperty("item").Deserialize<ShoppingItem>(Store.Json)!)));
        On("shopping.delete", p => { Shopping.Delete(L(p, "ids")); return null; });
        On("shopping.status", p => { Shopping.SetStatus(L(p, "ids"), S(p, "status")); return null; });
        On("shopping.fromSpool", p => Shopping.AddFromSpool(S(p, "id"), p.TryGetProperty("quantity", out var q) && q.ValueKind == JsonValueKind.Number ? (int)q.GetDouble() : 1));
        On("shopping.buy", p => Shopping.Buy(S(p, "id"), S(p, "location"), !p.TryGetProperty("useEmpty", out var u) || u.ValueKind != JsonValueKind.False,
            p.TryGetProperty("spoolWeight", out var sw) && sw.ValueKind == JsonValueKind.Number ? sw.GetDouble() : null));
        On("emptySpools.save", p => Shopping.SaveEmpty(R(p.GetProperty("item").Deserialize<EmptySpool>(Store.Json)!), SN(p, "openedCount") == null ? null : (int)D(p, "openedCount")));
        On("emptySpools.delete", p => { Shopping.DeleteEmpty(L(p, "ids")); return null; });
        On("emptySpools.adjust", p => Shopping.AdjustEmpty(S(p, "id"), (int)D(p, "delta")));
        On("emptySpools.addBrand", p => Shopping.AddEmptyBrand(S(p, "brand"), D(p, "weight")));
        On("emptySpools.keepFrom", p => Shopping.KeepEmptyFrom(S(p, "id")));
        On("spools.status", p => { Inventory.SetStatus(L(p, "ids"), S(p, "status")); return null; });
        On("spools.location", p => { Inventory.SetLocation(L(p, "ids"), S(p, "location")); return null; });
        On("spools.consume", p => Inventory.Consume(S(p, "id"), D(p, "grams"), "manual", S(p, "note")));
        On("spools.weigh", p => Store.Write(d => Stocktakes.WeighIn(d, S(p, "id"), D(p, "gross"), p.TryGetProperty("tare", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetDouble() : null)));
        // ---- Inventur
        On("stocktake.start", p => Store.Write(d => Stocktakes.StartIn(d, S(p, "location"))));
        On("stocktake.check", p => Store.Write(d => Stocktakes.CheckIn(d, S(p, "id"),
            p.TryGetProperty("gross", out var g) && g.ValueKind == JsonValueKind.Number ? g.GetDouble() : null,
            p.TryGetProperty("tare", out var ta) && ta.ValueKind == JsonValueKind.Number ? ta.GetDouble() : null)));
        On("stocktake.uncheck", p => { Store.Write(d => Stocktakes.UncheckIn(d, S(p, "id"))); return null; });
        On("stocktake.finish", p => { Store.Write(d => Stocktakes.FinishIn(d, L(p, "archive"))); return null; });
        On("spools.dry", p => Inventory.Dry(S(p, "id"), p.TryGetProperty("temp", out var te) && te.ValueKind == JsonValueKind.Number ? (int)te.GetDouble() : null,
            p.TryGetProperty("hours", out var ho) && ho.ValueKind == JsonValueKind.Number ? ho.GetDouble() : null, S(p, "note")));
        On("spools.dryDelete", p => { Inventory.DeleteDrying(S(p, "id"), S(p, "at")); return null; });
        On("usage.delete", p => { Inventory.DeleteUsage(S(p, "id"), B(p, "revert")); return null; });

        // ---- Druckaufträge
        On("jobs.book", p => { Printers.Book(S(p, "id"), O<List<JobFilament>>(p, "filaments")); return null; });
        On("jobs.ended", p => { Printers.AnswerEnd(S(p, "id"), B(p, "finished")); return null; });
        On("jobs.skip", p => { Store.Write(d => { var j = d.Jobs.FirstOrDefault(x => x.Id == S(p, "id")); if (j != null) { PrinterManager.NotRunning(j); (j.Booked, j.EndLate) = (true, null); } }); return null; });
        On("jobs.rate", p => { Store.Write(d => Failures.RateIn(d, S(p, "id"), SN(p, "rating"))); return null; });
        On("jobs.test", p => { Store.Write(d => { if (d.Jobs.FirstOrDefault(x => x.Id == S(p, "id")) is { } j) j.Test = B(p, "test"); }); return null; });
        On("jobs.reason", p => { Store.Write(d => Failures.ReasonIn(d, S(p, "id"), SN(p, "reason"))); return null; });

        // ---- Wartung
        On("maint.save", p =>
        {
            var m = R(p.Deserialize<MaintTask>(Store.Json)!);
            if (string.IsNullOrWhiteSpace(m.Name)) throw new InvalidOperationException("Bitte einen Namen eingeben.");
            if (m.EveryHours is not > 0 && m.EveryDays is not > 0) throw new InvalidOperationException("Bitte Stunden oder Tage angeben.");
            Store.Write(d =>
            {
                var old = d.Maintenance.FirstOrDefault(x => x.Id == m.Id);
                if (old == null)
                {
                    m.Id = Now.Id();
                    m.DoneAt = Now.Iso();
                    m.DoneHours = Data.Maintenance.PrinterHours(d, m.PrinterId);
                    d.Maintenance.Add(m);
                }
                else
                {
                    old.Name = m.Name.Trim();
                    old.EveryHours = m.EveryHours is > 0 ? m.EveryHours : null;
                    old.EveryDays = m.EveryDays is > 0 ? m.EveryDays : null;
                    var due = Data.Maintenance.Evaluate(d, old).Due;
                    (old.Notified, old.Pushed) = (due && old.Notified, due && old.Pushed);
                }
            });
            return null;
        });
        On("maint.delete", p => { Store.Write(d => d.Maintenance.RemoveAll(x => x.Id == S(p, "id"))); return null; });
        On("maint.done", p =>
        {
            Store.Write(d => Data.Maintenance.Done(d, S(p, "id"), SN(p, "note")));
            return null;
        });
        On("maint.note", p => { Store.Write(d => Data.Maintenance.Note(d, S(p, "id"), S(p, "entry"), SN(p, "note"))); return null; });
        On("maint.undo", p => { Store.Write(d => Data.Maintenance.Undo(d, S(p, "id"), S(p, "entry"))); return null; });
        On("maint.suggest", p =>
        {
            var printerId = S(p, "printerId");
            Store.Write(d =>
            {
                var hours = Data.Maintenance.PrinterHours(d, printerId);
                var ams = PrinterManager.IsBambu(d.Printers.FirstOrDefault(x => x.Id == printerId) ?? new());
                (string name, double? h, int? days)[] defaults =
                [
                    // Neue Aufgaben in der Sprache der Oberfläche anlegen
                    (Tr.T("Druckplatte reinigen", "Clean the build plate"), 50, null),
                    (Tr.T("Düse prüfen und reinigen", "Check and clean the nozzle"), 200, null),
                    (Tr.T("Führungen reinigen und schmieren", "Clean and lubricate the rails"), 300, null),
                    .. ams ? new (string, double?, int?)[] { (Tr.T("Trockenmittel im AMS prüfen", "Check the desiccant in the AMS"), null, 30) } : [],
                ];
                foreach (var (name, h, days) in defaults)
                    if (!d.Maintenance.Any(x => x.PrinterId == printerId && x.Name == name))
                        d.Maintenance.Add(new MaintTask { PrinterId = printerId, Name = name, EveryHours = h, EveryDays = days, DoneHours = hours });
            });
            return null;
        });
        On("jobs.delete", p =>
        {
            // Ein Druck, der am Drucker wirklich läuft, würde sofort neu angelegt (doppelte Hinweise, Aufnahme ohne Ende).
            // Hängt er nur noch als „läuft“ (Drucker aus, abgeschaltet), darf er weg.
            var running = Store.Read(d => d.Jobs.FirstOrDefault(j => j.Id == S(p, "id") && j.Result == "running"));
            if (running != null && Printers.PrintingNow(running.PrinterId))
                throw new InvalidOperationException("Ein laufender Druck lässt sich nicht löschen.");
            Store.Write(d => Maintenance.DeleteJob(d, S(p, "id")));
            return null;
        });
        On("jobs.note", p => { Store.Write(d => { var j = d.Jobs.FirstOrDefault(x => x.Id == S(p, "id")); if (j != null) j.Note = S(p, "note"); }); return null; });
        On("jobs.add", p =>
        {
            // Manuell erfasster Druck (z. B. Drucker ohne Verbindung)
            var job = R(p.Deserialize<PrintJob>(Store.Json)!);
            job.Id = Now.Id();
            job.Timelapse = null;   // setzt nur das Programm selbst (Abholung vom Drucker)
            // Ein erfasster Druck ist vorbei: „läuft“ hielte das Programm sonst für den Druck am Drucker
            if (job.Result is not ("finished" or "failed" or "cancelled")) job.Result = "finished";
            (job.StartedByApp, job.SeenAt, job.SeenRemainingMin, job.SeenPaused, job.AlmostSent) = (false, null, null, false, false);
            var book = job.Filaments.Where(f => f.SpoolId != null && f.Grams > 0).ToList();
            // Bewusst ohne Spule erfasst: nichts offen, sonst wartete der Druck gleich danach auf eine Buchung
            job.Booked = book.Count == 0;
            // Vorschau nur aus den eigenen Ordnern: sonst ließe sich jedes Bild der Platte (oder ein Netzwerkpfad) abrufen
            if (job.FilePath != null && Library.IsAllowed(job.FilePath) && File.Exists(job.FilePath)) job.Thumb ??= Library.ThumbUrlFor(job.FilePath);
            Store.Write(d => d.Jobs.Add(job));
            if (book.Count > 0) Printers.Book(job.Id, job.Filaments);
            return job;
        });

        // ---- Drucker
        On("printers.status", _ => Printers.All());
        On("printers.save", p =>
        {
            var cfg = R(p.Deserialize<PrinterConfig>(Store.Json)!);
            var places = Printers.PlacesWith(cfg);
            Store.Write(d =>
            {
                var i = d.Printers.FindIndex(x => x.Id == cfg.Id);
                if (i >= 0) cfg.TrimmedHours = d.Printers[i].TrimmedHours;   // zählt nur das Programm
                // Andere Adresse oder anderes System: vielleicht ein anderer Drucker, dessen alte Drucke gehören nicht hierher
                cfg.HistoryMark = i >= 0 && d.Printers[i].Host == cfg.Host && d.Printers[i].Kind == cfg.Kind ? d.Printers[i].HistoryMark : 0;
                if (i >= 0) PrinterManager.DropGonePlaces(d, d.Printers[i], cfg, places);
                if (i >= 0) d.Printers[i] = cfg; else d.Printers.Add(cfg);
                PrinterManager.StopPlans(d, cfg);
            });
            Printers.ApplyConfigs();
            return cfg;
        });
        On("printers.delete", p =>
        {
            var id = S(p, "id");
            Store.Write(d => { d.Printers.RemoveAll(x => x.Id == id); d.SlotLinks.RemoveAll(l => l.PrinterId == id); d.Maintenance.RemoveAll(m => m.PrinterId == id); });
            Printers.ApplyConfigs();
            UpdateTray();   // ohne Drucker kommt keine Meldung mehr, die es auffrischt
            return null;
        });
        On("printers.find", async _ => await BambuDiscovery.Search(TimeSpan.FromSeconds(7)));
        On("printers.test", async p =>
        {
            var cfg = R(p.Deserialize<PrinterConfig>(Store.Json)!);
            return await TestPrinter(cfg);
        });
        On("printer.cmd", async p =>
        {
            var pr = Printers.Get(S(p, "id"));
            switch (S(p, "cmd"))
            {
                case "pause": await pr.Pause(); break;
                case "resume": await pr.Resume(); break;
                case "stop": PrinterManager.SameJob(S(p, "file"), pr.Status()); await pr.Stop(); break;
                case "light": await pr.SetLight(B(p, "on")); break;
                case "speed": await pr.Speed((int)D(p, "level")); break;
                case "refresh": await pr.PushAll(); break;
                default: throw new InvalidOperationException("Unbekannter Befehl.");
            }
            return null;
        });
        // Druckertest: Schritte kommen einzeln, der Bericht ist zum Weitergeben gedacht und nennt weder Zugangscode noch Nummern
        On("printer.check", async p =>
        {
            var id = S(p, "id");
            return await Printers.Check(id, step => Emit("check.step", new { id, step }));
        });
        On("printer.checkSave", p =>
        {
            var file = _form.Ui(() =>
            {
                using var dlg = new SaveFileDialog { Title = Tr.T("Prüfbericht speichern", "Save test report"), Filter = "ZIP|*.zip", DefaultExt = "zip", FileName = $"Druckertest {DateTime.Now:yyyy-MM-dd HH-mm}.zip" };
                return dlg.ShowDialog(_form) == DialogResult.OK ? dlg.FileName : null;
            });
            if (file == null) return null;
            if (!Path.GetExtension(file).Equals(".zip", StringComparison.OrdinalIgnoreCase)) file += ".zip";
            Printers.SaveCheck(S(p, "id"), file, typeof(AppHost).Assembly.GetName().Version?.ToString(3) ?? "");
            _savedReport = file;
            return file;
        });
        On("printer.checkReveal", _ =>
        {
            if (_savedReport is { } f && File.Exists(f)) System.Diagnostics.Process.Start(Library.Explorer, $"/select,\"{f}\"");
            return null;
        });
        On("printer.log", p =>
        {
            var id = S(p, "id");
            if (B(p, "on")) Printers.StartLog(id); else Printers.StopLog(id);
            return Printers.LogInfo(id);
        });
        On("printer.logInfo", p => Printers.LogInfo(S(p, "id")));
        On("printer.linkTray", async p =>
        {
            var printerId = S(p, "id");
            var slot = S(p, "slot");
            var spoolId = SN(p, "spoolId");
            var st = Printers.All().FirstOrDefault(x => x.Id == printerId) ?? throw new InvalidOperationException("Drucker nicht gefunden.");
            var tray = st.Ams.SelectMany(a => a.Trays).Concat(st.External).FirstOrDefault(t => t.Slot == slot);
            // Ohne gemeldete Fächer gibt es nichts zu senden: die Zuordnung gilt, bis man sie ändert
            var manual = tray?.Manual == true || PrinterManager.IsManual(slot);
            var pushToAms = !manual && B(p, "push") && st.Caps.Control;
            Spool? spool = spoolId == null ? null : Store.Snapshot(d => d.Spools.FirstOrDefault(s => s.Id == spoolId));
            // Ohne Senden meldet der Drucker das Fach weiter leer, und die Zuordnung wäre gleich wieder weg
            if (spool != null && tray is { Empty: true } && !pushToAms && !manual)
                throw new InvalidOperationException(!st.Caps.Control ? "Das Fach ist leer. Bitte die Spule zuerst einlegen." : "Das Fach ist leer. Bitte die Angaben ans AMS mitsenden oder die Spule zuerst einlegen.");
            if (spool != null && pushToAms && tray != null && !tray.Rfid)
            {
                var mat = Catalog.Find(spool.Material);
                var idx = !string.IsNullOrWhiteSpace(spool.TrayInfoIdx) ? spool.TrayInfoIdx! : Catalog.GenericIdx(spool.Material);
                await ((BambuPrinter)Printers.Get(printerId)).SetTray(tray.AmsId, tray.TrayId, idx, spool.Colors[0],
                    spool.NozzleMin ?? mat?.NozzleMin ?? 190, spool.NozzleMax ?? mat?.NozzleMax ?? 230, AmsType(spool));
                await ApplyK(printerId, st, tray, spool, idx);
            }
            // Fingerabdruck: Typ/Farbe, die der Drucker für dieses Fach meldet (nach dem Senden die neuen Werte)
            var fp = spool != null && pushToAms && tray is { Rfid: false }
                ? $"{AmsType(spool)}|{spool.Colors[0]}".ToUpperInvariant()
                : manual ? "" : tray?.Fingerprint ?? "";
            Store.Write(d =>
            {
                // Eine von Hand zugeordnete Spule steckt nur an einem Drucker: der andere meldet den Umzug nicht
                d.SlotLinks.RemoveAll(l => l.PrinterId == printerId && l.Slot == slot || spoolId != null && l.SpoolId == spoolId && (l.PrinterId == printerId || PrinterManager.IsManual(l.Slot)));
                if (spoolId != null)
                {
                    var sent = spool != null && pushToAms && tray is { Rfid: false };
                    var changes = sent && (tray!.Empty || tray.Fingerprint != fp);
                    d.SlotLinks.Add(new SlotLink
                    {
                        PrinterId = printerId, Slot = slot, SpoolId = spoolId, Fingerprint = fp,
                        OldFingerprint = changes ? tray!.Fingerprint : null, PushedAt = sent ? Now.Iso() : null,
                    });
                    var s = d.Spools.FirstOrDefault(x => x.Id == spoolId);
                    if (s != null) { if (!manual) s.Location = "AMS"; s.OpenedAt ??= DateTime.Now.ToString("yyyy-MM-dd"); }
                }
            });
            return null;
        });
        On("printer.applyK", async p =>
        {
            var printerId = S(p, "id");
            var st = Printers.All().FirstOrDefault(x => x.Id == printerId) ?? throw new InvalidOperationException("Drucker nicht gefunden.");
            var tray = st.Ams.SelectMany(a => a.Trays).Concat(st.External).FirstOrDefault(t => t.Slot == S(p, "slot"))
                ?? throw new InvalidOperationException("Dieses Fach gibt es nicht.");
            var spool = tray.SpoolId == null ? null : Store.Snapshot(d => d.Spools.FirstOrDefault(s => s.Id == tray.SpoolId));
            if (spool == null) throw new InvalidOperationException("Dem Fach ist keine Spule zugeordnet.");
            var idx = !string.IsNullOrWhiteSpace(spool.TrayInfoIdx) ? spool.TrayInfoIdx! : tray.InfoIdx ?? Catalog.GenericIdx(spool.Material);
            if (!await ApplyK(printerId, st, tray, spool, idx, force: true)) throw new InvalidOperationException("Für diese Spule und Düse ist noch kein K-Wert gespeichert.");
            return null;
        });
        On("printer.learnK", p =>
        {
            // Den K-Wert, den das Fach gerade meldet, an der zugeordneten Spule speichern (auch den Standardwert)
            var printerId = S(p, "id");
            var st = Printers.All().FirstOrDefault(x => x.Id == printerId) ?? throw new InvalidOperationException("Drucker nicht gefunden.");
            var tray = st.Ams.SelectMany(a => a.Trays).Concat(st.External).FirstOrDefault(t => t.Slot == S(p, "slot"));
            if (tray?.SpoolId == null) throw new InvalidOperationException("Dem Fach ist keine Spule zugeordnet.");
            if (tray.K is not > 0) throw new InvalidOperationException("Der Drucker meldet für dieses Fach keinen K-Wert.");
            var nozzle = PrinterManager.NozzleOf(st, tray.Extruder) ?? throw new InvalidOperationException("Der Drucker meldet keinen Düsendurchmesser.");
            Store.Write(d =>
            {
                var sp = d.Spools.FirstOrDefault(x => x.Id == tray.SpoolId);
                if (sp == null) return;
                PaEntry.Replace(sp.Pa, new PaEntry { PrinterId = printerId, Nozzle = nozzle, Extruder = tray.Extruder, K = Math.Round(tray.K.Value, 4), CaliIdx = tray.CaliIdx is >= 0 ? tray.CaliIdx : null, Source = "printer" });
            });
            return Math.Round(tray.K.Value, 4);
        });
        On("printer.objects", async p =>
        {
            var printerId = S(p, "id");
            var st = Printers.All().FirstOrDefault(x => x.Id == printerId) ?? throw new InvalidOperationException("Drucker nicht gefunden.");
            if (Printers.Get(printerId).Objects() is { } own)
                return new ObjectList(1, own.Select(o => new ObjectItem(o.Id, o.Name, st.SkippedObjects.Contains(o.Id))).ToList());
            var job = Store.Read(d => d.Jobs.LastOrDefault(j => j.PrinterId == printerId && j.Result == "running"));
            var plate = job?.Plate ?? 1;
            var local = job?.FilePath is { } fp && File.Exists(fp) ? fp : null;
            var temp = Path.Combine(Path.GetTempPath(), "mm-obj-" + Guid.NewGuid().ToString("N")[..8] + ".3mf");
            try
            {
                // Vom Programm gestartet: die lokale Datei ist die gedruckte. Sonst (z. B. aus Bambu Studio) zuerst die Kopie
                // auf dem Drucker, denn eine gleichnamige lokale Datei kann ein älterer Stand sein.
                if (job?.StartedByApp == true && local != null) return Objects(local);
                if (!string.IsNullOrWhiteSpace(st.File))
                    foreach (var remote in await PrinterManager.PrinterFileCandidates(Printers.Get(printerId).Config, st.File))
                    {
                        try { await PrinterStorage.Download(Printers.Get(printerId).Config, remote, temp); }
                        catch { continue; }
                        if (File.Exists(temp) && Objects(temp) is { } fromPrinter && fromPrinter.objects.Count > 0) return fromPrinter;
                    }
                if (local != null) return Objects(local);
                throw new InvalidOperationException("Die Datei des laufenden Drucks ist weder auf dem PC noch auf dem Drucker zu finden.");
            }
            finally { try { File.Delete(temp); } catch { } }

            ObjectList Objects(string path) => new(plate, ModelReader.PlateObjects(path, plate)
                .Select(o => new ObjectItem(o.Id, o.Name, st.SkippedObjects.Contains(o.Id))).ToList());
        });
        On("printer.skip", async p =>
        {
            var ids = p.GetProperty("objects").EnumerateArray().Select(x => x.GetInt32()).ToList();
            if (ids.Count == 0) throw new InvalidOperationException("Kein Objekt gewählt.");
            var pr = Printers.Get(S(p, "id"));
            PrinterManager.SameJob(S(p, "file"), pr.Status());
            await pr.SkipObjects(ids, p.TryGetProperty("names", out var names) ? names.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : null);
            return null;
        });
        On("printer.files", async p => await PrinterStorage.List(Printers.Get(S(p, "id")).Config, S(p, "path") is { Length: > 0 } path ? path : "/"));
        On("printer.fileDelete", async p =>
        {
            var cfg = Printers.Get(S(p, "id")).Config;
            PrinterManager.NeedControl(cfg);
            await PrinterStorage.Delete(cfg, S(p, "path"));
            return null;
        });
        On("printer.fileDownload", async p =>
        {
            var cfg = Printers.Get(S(p, "id")).Config;
            var remote = S(p, "path");
            var targetDir = S(p, "target") is { Length: > 0 } t ? t : Store.Read(d => d.Settings.QueueFolder);
            Library.Guard(targetDir);
            var local = Library.Unique(Path.Combine(targetDir, PrinterStorage.LocalName(remote, S(p, "name"))));
            // Erst unter .part laden, damit ein abgebrochener Download keine halbe Datei in der Warteschlange hinterlässt.
            var part = local + ".part";
            try
            {
                await PrinterStorage.Download(cfg, remote, part);
                File.Move(part, local);
            }
            catch
            {
                try { File.Delete(part); } catch { }
                throw;
            }
            if (Library.LocationOf(local) == "queue") Store.Write(d => Library.AddToQueue(d.Settings, [local]));
            return local;
        });
        On("printer.print", async p =>
        {
            var id = S(p, "id");
            var path = S(p, "path");
            Library.Guard(path);
            var slots = p.TryGetProperty("slots", out var sl) ? sl.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Null ? null : x.ToString()).ToList() : [];
            await Printers.StartPrint(id, path, Math.Max(1, (int)D(p, "plate")), slots, B(p, "bedLeveling"), B(p, "flowCali"), B(p, "vibrationCali"), B(p, "timelapse"),
                pct => Emit("print.progress", new { id, percent = Math.Round(pct, 1) }));
            return null;
        });
        On("camera.start", p => { Printers.StartCamera(S(p, "id")); return null; });
        On("camera.stop", p => { Printers.StopCamera(S(p, "id")); return null; });
        On("camera.photo", async p =>
        {
            var id = S(p, "id");
            var img = await Printers.Snapshot(id) ?? throw new InvalidOperationException("Die Kamera hat kein Bild geliefert.");
            var name = $"{Store.Read(d => d.Printers.FirstOrDefault(x => x.Id == id)?.Name) ?? "Drucker"} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.jpg";
            var dir = Directory.CreateDirectory(PhotoDir).FullName;
            var file = Library.Unique(Path.Combine(dir, string.Join("_", name.Split(Path.GetInvalidFileNameChars()))));
            await File.WriteAllBytesAsync(file, img);
            return file;
        });

        // ---- Videoaufnahmen
        On("record.start", p => Printers.StartRecording(S(p, "id"), null, true));
        On("record.stop", p => { Printers.StopRecordingByUser(S(p, "id")); return null; });
        On("record.delete", p => { Printers.DeleteRecording(S(p, "id")); return null; });
        On("record.cleanup", _ => Printers.CleanupRecordings());
        On("record.open", p => { Library.Open(VideoPath(S(p, "id"))); return null; });
        On("record.reveal", p => { Library.Reveal(VideoPath(S(p, "id"))); return null; });

        // ---- Medien eines Drucks (Zeitraffer)
        On("job.openMedia", p =>
        {
            var path = Store.Read(d => d.Jobs.FirstOrDefault(j => j.Id == S(p, "id"))?.Timelapse);
            if (!IsMedia(path) || !File.Exists(path)) throw new InvalidOperationException("Den Zeitraffer gibt es nicht mehr.");
            if (B(p, "reveal")) Library.Reveal(path); else Library.Open(path);
            return null;
        });

        // ---- Geplante Drucke
        On("schedule.add", p =>
        {
            var sp = R(p.Deserialize<ScheduledPrint>(Store.Json)!);
            Library.Guard(sp.Path);
            return Printers.Schedule(sp);
        });
        On("schedule.remove", p => { Printers.Unschedule(S(p, "id")); return null; });
        On("schedule.plateClear", p => { Printers.PlateCleared(S(p, "id")); return null; });

        // ---- Handy-Hinweise und Fehlertexte
        On("push.test", async _ =>
        {
            var s = Store.Read(d => d.Settings);
            if (!Push.AnyTarget(s)) throw new InvalidOperationException(Tr.T("Es ist noch kein Dienst eingetragen.", "No service has been entered yet."));
            var errors = await Push.SendAsync(s, "Materialmanager", Tr.T("Test: Hinweise kommen an.", "Test: notifications arrive."), "ok", null);
            return new { errors };
        });
        On("hms.refresh", async _ => await RefreshHms(true));
        On("backup.now", _ => Store.Backup(true));

        // ---- Dateien
        On("files.roots", _ => Library.Roots());
        On("files.list", p => Library.List(S(p, "path")));
        // Weitertippen bricht die vorige Suche desselben Feldes ab: auf dem NAS liefe sonst je Buchstabe ein voller Durchlauf
        On("files.search", p =>
        {
            var own = new CancellationTokenSource();
            _searches.AddOrUpdate(SN(p, "from") ?? "files", own, (_, old) => { old.Cancel(); return own; });
            return Library.Search(S(p, "query"), SN(p, "kind"), stop: own.Token);
        });
        On("files.details", p => Library.Details(S(p, "path")));
        On("files.rename", p => Library.Rename(S(p, "path"), S(p, "name")));
        On("files.move", p => Library.Move(L(p, "paths"), S(p, "target")));
        On("files.copy", p =>
        {
            // Kopieren nur aus den eigenen Ordnern: sonst könnte die Oberfläche beliebige Dateien (z. B. die Datendatei
            // mit den Zugangscodes) in die Bibliothek holen und dort lesen
            var paths = L(p, "paths");
            foreach (var x in paths) Library.Guard(x);
            return Library.Move(paths, S(p, "target"), copy: true);
        });
        On("files.delete", p => { Library.Delete(L(p, "paths")); return null; });
        On("files.onNetwork", p => L(p, "paths").Any(Files.Library.IsNetworkPath));
        On("files.mkdir", p => Library.NewFolder(S(p, "parent"), S(p, "name")));
        On("files.open", p => { var x = S(p, "path"); Library.Guard(x); Library.Open(GuardOpenable(x)); return null; });
        On("files.reveal", p => { Library.Reveal(RevealTarget(S(p, "path"), Library.IsAllowed)); return null; });
        On("files.slicer", p => { var x = S(p, "path"); Library.Guard(x); Library.OpenInSlicer(GuardOpenable(x)); return null; });
        On("files.saveThumb", p => Library.SaveRenderedThumb(S(p, "path"), S(p, "data")));
        On("files.note", p => Library.SetNote(S(p, "path"), n =>
        {
            if (p.TryGetProperty("tags", out _)) n.Tags = L(p, "tags");
            if (p.TryGetProperty("note", out _)) n.Note = S(p, "note");
            if (p.TryGetProperty("favorite", out _)) n.Favorite = B(p, "favorite");
            if (p.TryGetProperty("project", out _)) n.Project = S(p, "project").Trim();
        }));
        On("files.notes", p =>
        {
            // Mehrere Dateien auf einmal: Projekt setzen, Schlagwort hinzufügen oder entfernen
            IOException? failed = null;
            foreach (var path in L(p, "paths"))
                try
                {
                    Library.SetNote(path, n =>
                    {
                        if (p.TryGetProperty("project", out _)) n.Project = S(p, "project").Trim();
                        if (SN(p, "addTag") is { Length: > 0 } add && !n.Tags.Contains(add.Trim(), StringComparer.CurrentCultureIgnoreCase)) n.Tags.Add(add.Trim());
                        if (SN(p, "removeTag") is { Length: > 0 } rem) n.Tags.RemoveAll(t => t.Equals(rem, StringComparison.CurrentCultureIgnoreCase));
                    });
                }
                catch (IOException ex) { failed ??= ex; }   // eine inzwischen gelöschte hält die übrigen nicht auf
            if (failed != null) throw failed;
            return null;
        });
        On("files.collections", _ => Library.Collections());
        On("files.inCollection", p => Library.InCollection(SN(p, "project"), SN(p, "tag")));
        On("files.renameCollection", p => { Library.RenameCollection(S(p, "kind"), S(p, "from"), S(p, "to")); return null; });
        _h["files.import"] = (p, e) =>
        {
            var target = S(p, "target");
            var paths = new List<string>();
            if (e.AdditionalObjects != null)
                foreach (var o in e.AdditionalObjects)
                    if (o is CoreWebView2File f && !string.IsNullOrEmpty(f.Path)) paths.Add(f.Path);
            // Pfade als Text nur aus den eigenen Ordnern oder frisch im eigenen Dateidialog gewählt
            foreach (var x in L(p, "paths"))
            {
                if (!Library.IsAllowed(x) && !TakePicked(x)) throw new UnauthorizedAccessException("Dieser Pfad liegt außerhalb deiner Bibliotheksordner.");
                paths.Add(x);
            }
            if (paths.Count == 0) throw new InvalidOperationException("Es wurden keine Dateien übergeben.");
            // Die Pfade müssen auf dem Fenster-Thread gelesen werden, das Kopieren läuft im Hintergrund.
            var queue = B(p, "queue");
            return Task.Run<object?>(() =>
            {
                if (!queue) return Library.Import(paths, target);
                // Für die Warteschlange erst aussortieren, sonst läge eine ZIP oder ein Ordner unsichtbar im Warteschlangen-Ordner
                var files = Library.QueueFilesOf(paths);
                if (files.Count == 0) throw new InvalidOperationException("In die Warteschlange können nur 3MF-, G-Code-, STL-, OBJ- oder STEP-Dateien.");
                return Library.Enqueue(files.Select(x => Library.IsAllowed(x) ? x : Library.Import([x], Library.S.QueueFolder)[0]).ToList());
            });
        };
        On("queue.list", _ => Library.Queue());
        On("downloads.list", _ => new { folder = Library.DownloadsDir, system = Library.SystemDownloads(), files = Library.Downloads() });
        On("downloads.take", p => Library.TakeDownloads(L(p, "paths"), S(p, "target")));
        On("queue.add", p =>
        {
            var paths = L(p, "paths");
            foreach (var x in paths)
                if (!Library.IsAllowed(x) && !TakePicked(x)) throw new UnauthorizedAccessException("Dieser Pfad liegt außerhalb deiner Bibliotheksordner.");
            return Library.Enqueue(paths);
        });
        // Nur Pfade aus den eigenen Ordnern anfassen (ein fremder Netzwerkpfad schickte sonst die Windows-Anmeldung mit)
        On("files.duplicates", p => Library.FindDuplicates(L(p, "paths").Where(Library.IsAllowed)).Select(kv => new { path = kv.Key, existing = kv.Value }).ToList());
        On("queue.reorder", p => { Library.Reorder(L(p, "paths").Where(Library.IsAllowed).ToList()); return null; });
        On("queue.remove", p => Library.Dequeue(S(p, "path"), SN(p, "target")));
        On("queue.archive", p => Library.Archive(S(p, "path")));
        On("cache.clear", _ => { Library.ClearThumbCache(); return null; });

        // ---- Dialoge und System
        On("dialog.folder", p =>
        {
            // Startordner vorher im Hintergrund prüfen: ein ausgeschaltetes NAS hielte sonst das Fenster bis zu einer Minute fest.
            // Fremde Netzwerkpfade gar nicht anfassen.
            var start = S(p, "start") is { Length: > 0 } s0 && (!Unc(s0) || Library.IsAllowed(s0)) ? s0 : null;
            if (start != null)
            {
                var dir = start;
                var probe = Task.Run(() => Directory.Exists(dir));
                if (!probe.Wait(TimeSpan.FromSeconds(3)) || !probe.Result) start = null;
            }
            return _form.Ui(() => FolderDialog(S(p, "title"), start));
        });
        On("dialog.file", p => _form.Ui(() =>
        {
            using var dlg = new OpenFileDialog { Title = S(p, "title"), Filter = S(p, "filter") is { Length: > 0 } f ? f : "Alle Dateien|*.*", Multiselect = B(p, "multi") };
            if (dlg.ShowDialog(_form) != DialogResult.OK) return (object?)null;
            foreach (var name in dlg.FileNames) _picked[Path.GetFullPath(name)] = DateTime.UtcNow;
            return B(p, "multi") ? dlg.FileNames : dlg.FileName;
        }));
        // Die Dialoge im Fenster-Thread, Lesen und Schreiben danach im Hintergrund (großes CSV, langsames NAS friert sonst ein)
        On("data.exportJson", _ =>
        {
            var file = _form.Ui(() =>
            {
                using var dlg = new SaveFileDialog { Title = "Sicherung speichern", Filter = "JSON|*.json", FileName = $"Materialmanager-Sicherung-{DateTime.Now:yyyy-MM-dd}.json" };
                return dlg.ShowDialog(_form) == DialogResult.OK ? dlg.FileName : null;
            });
            if (file == null) return null;
            File.WriteAllText(file, Store.ExportJson());
            return file;
        });
        On("data.saveText", p =>
        {
            var file = _form.Ui(() =>
            {
                using var dlg = new SaveFileDialog { Title = S(p, "title"), Filter = S(p, "filter"), FileName = Path.GetFileName(S(p, "name")) };
                return dlg.ShowDialog(_form) == DialogResult.OK ? dlg.FileName : null;
            });
            if (file == null) return null;
            if (!SaveTextAllowed(file)) throw new InvalidOperationException("Gespeichert werden hier nur CSV- und JSON-Dateien.");
            // CSV mit BOM (Excel erkennt sonst die Umlaute nicht), JSON-Profile ohne (Slicer lesen es sonst nicht immer)
            var bom = !(p.TryGetProperty("bom", out var b) && b.ValueKind == JsonValueKind.False);
            File.WriteAllText(file, S(p, "content"), new System.Text.UTF8Encoding(bom));
            return file;
        });
        On("data.readText", p =>
        {
            var file = _form.Ui(() =>
            {
                using var dlg = new OpenFileDialog { Title = S(p, "title"), Filter = S(p, "filter") };
                return dlg.ShowDialog(_form) == DialogResult.OK ? dlg.FileName : null;
            });
            if (file == null) return null;
            _picked[Path.GetFullPath(file)] = DateTime.UtcNow;
            return (object?)new { path = file, content = ReadText(file) };
        });
        On("data.importJson", p =>
        {
            // Nur eine im Dialog gewählte Datei, gelesen hier: der Inhalt kommt nicht aus der Oberfläche
            var file = S(p, "path");
            if (!TakePicked(file) || !File.Exists(file)) throw new InvalidOperationException("Bitte die Sicherung über „Sicherung einspielen“ wählen.");
            var content = File.ReadAllText(file);
            if (!Store.LooksLikeBackup(content)) throw new InvalidOperationException("Die Datei ist keine gültige Sicherung.");
            var data = JsonSerializer.Deserialize<AppData>(content, Store.Json) ?? throw new InvalidOperationException("Die Datei ist keine gültige Sicherung.");
            // Programme gehören zu diesem PC, nicht zur Sicherung (ein fremder Pfad würde sonst gestartet)
            // Autostart ebenso: er steht in der Registry dieses PCs
            var here = Store.Read(d => (d.Settings.SlicerPath, d.Settings.FfmpegPath, d.Settings.FfmpegMode, d.Settings.Autostart));
            (data.Settings.SlicerPath, data.Settings.FfmpegPath, data.Settings.FfmpegMode, data.Settings.Autostart) = here;
            // Aufnahmen gehören zu den Dateien auf diesem PC: die Liste der Sicherung kennt neuere nicht (sie blieben
            // für immer liegen) und könnte Pfade nennen, die das Aufräumen dann löschen würde
            data.Videos = Store.Read(d => d.Videos.ToList());
            PrinterManager.KeepPlans(data, Store.Snapshot(d => new AppData { Printers = d.Printers, Scheduled = d.Scheduled, LastEndAt = d.LastEndAt, EndsSeen = d.EndsSeen }));
            var zoomBefore = Store.Read(d => d.Settings.UiZoom);
            // Bei frischer Installation gibt es die Datei noch nicht (sie entsteht erst bei der ersten Änderung).
            if (File.Exists(Store.FilePath))
                // Der geladene Stand, nicht die Datei: sie kann noch älter sein oder beschädigt (dann lief das Programm mit der .bak)
                File.WriteAllText(Path.Combine(AppPaths.Backups, $"vor-import-{DateTime.Now:yyyyMMdd-HHmmss}.json"), Store.ExportJson());
            // Schon knappe Spulen der Sicherung nicht alle auf einmal melden: vor dem Tausch, sonst prüft der Zeitgeber zuerst
            _lowOnce.Seed(LowSpools(data), data.LowHeld, data.LowHeldPush);
            Store.Replace(data);
            Library.EnsureFolders();
            Library.RestartWatchers();
            Printers.ApplyConfigs();
            UpdateTray();
            // Andere PIN in der Sicherung meldet Handys ab; Sprache, Infobereich und Farben der Sicherung gleich anwenden
            ApplySettings(data.Settings, zoomBefore);
            return null;
        });
        On("app.openUrl", p =>
        {
            var url = S(p, "url");
            if (url.StartsWith("https://") || url.StartsWith("http://")) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return null;
        });
        On("app.openFolder", p =>
        {
            var which = S(p, "which");
            var path = which switch { "data" => AppPaths.Data, "backups" => AppPaths.Backups, "log" => AppPaths.Local, _ => null };
            if (path != null) Process.Start(Library.Explorer, $"\"{path}\"");
            return null;
        });
    }

    /// <summary>Materialname, wie ihn das AMS erwartet: „PLA Matte“ → „PLA“, „PETG-CF“ bleibt.</summary>
    private static string AmsType(Spool s) => s.Material.Trim().ToUpperInvariant().Split(' ')[0].TrimEnd('+');

    private string? _savedReport;

    private async Task<object> TestPrinter(PrinterConfig cfg)
    {
        cfg.Id = "test-" + Guid.NewGuid().ToString("N")[..6];
        cfg.Enabled = true;
        await using var p = PrinterLink.Create(cfg);
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        p.Updated += x =>
        {
            if (x.LastSeen != null) done.TrySetResult("ok");
            else if (x.Link == "error") done.TrySetResult(x.LinkError ?? "Fehler");
        };
        p.Start();
        var finished = await Task.WhenAny(done.Task, Task.Delay(15000));
        var mqtt = finished == done.Task ? done.Task.Result : "Keine Antwort innerhalb von 15 Sekunden.";
        string ftp;
        try { ftp = "ok: " + await PrinterStorage.Test(cfg); }
        catch (Exception ex) { ftp = ex.Message; }
        string? model = null, serial = null;
        if (mqtt == "ok")
        {
            await Task.Delay(800);
            var st = p.Status();
            model = st.Firmware;
            serial = cfg.Serial;
        }
        return new { mqtt, ftp, firmware = model, serial };
    }

    public async ValueTask DisposeAsync()
    {
        // Jeder Schritt für sich: scheitert einer, laufen Aufnahmen (ffmpeg) sonst nach dem Programm weiter
        try { Web.Dispose(); } catch (Exception ex) { Log.Error("Beenden", ex); }
        // Nicht auf eine laufende Pflege warten (Sicherung aufs NAS): sonst kämen die Drucker nie dran, bevor das Fenster aufgibt
        try { _housekeeping?.Dispose(); } catch (Exception ex) { Log.Error("Beenden", ex); }
        try { await Printers.DisposeAsync(); } catch (Exception ex) { Log.Error("Beenden", ex); }
        try { Library.Dispose(); } catch (Exception ex) { Log.Error("Beenden", ex); }
        // Zuletzt, was auf keinen Fall ausfallen darf: das endgültige Speichern
        _storeTimer.Dispose();
        Store.Dispose();
    }

/// <summary>Antwort von „printer.objects“ (Namen wie bisher für die Oberfläche).</summary>
internal sealed record ObjectList(int plate, List<ObjectItem> objects);
internal sealed record ObjectItem(int id, string name, bool skipped);
}
