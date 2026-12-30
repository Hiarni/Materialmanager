using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Util;

namespace Materialmanager.Printer;

/// <summary>Verwaltet alle Drucker, verfolgt Druckaufträge und bucht den Verbrauch auf die Spulen.</summary>
public sealed class PrinterManager : IAsyncDisposable
{
    private sealed class PendingStart
    {
        public string Name = "";
        public string LocalPath = "";
        public int Plate = 1;
        public List<string?> Slots = [];
        public DateTime At = DateTime.Now;
        /// <summary>Normal 15 Minuten; für geplante Drucke so lange, wie ein Start den Plan bestätigen darf (Bestätigung am Bildschirm).</summary>
        public TimeSpan Keep = TimeSpan.FromMinutes(15);
    }

    private readonly Store _store;
    private readonly Library _lib;
    private readonly ConcurrentDictionary<string, PrinterLink> _printers = new();
    private readonly ConcurrentDictionary<string, DateTime> _lastEmit = new();
    private readonly ConcurrentDictionary<string, int> _lastPercent = new();
    private readonly ConcurrentDictionary<string, PendingStart> _pending = new();
    private readonly ConcurrentDictionary<string, CameraStream> _cams = new();
    private readonly ConcurrentDictionary<string, System.Threading.Timer> _emitTimers = new();
    private readonly object _jobGate = new();
    private readonly object _enrichGate = new();
    // Je Druck nur einmal: „fast fertig“ und Foto nach der ersten Schicht
    private readonly ConcurrentDictionary<string, byte> _almostSent = new();
    /// <summary>Drucker, deren Bett nach dem Druck beobachtet wird: (seit, Name des Drucks).</summary>
    private readonly ConcurrentDictionary<string, (DateTime Since, string Name)> _coolWatch = new();
    private readonly ConcurrentDictionary<string, byte> _firstLayerSent = new();
    // Zeitraffer, die beim Druckstart schon auf dem Drucker lagen
    private readonly ConcurrentDictionary<string, HashSet<string>> _timelapseBefore = new();
    // Schon geholte Zeitraffer (Drucker|Pfad): ein später gerenderter des vorigen Drucks gehört nicht dem nächsten
    private readonly ConcurrentDictionary<string, byte> _timelapseTaken = new();
    private readonly ConcurrentDictionary<string, byte> _resumed = new();
    // Letzte Statusmeldung je Druck während des Drucks (für das Ende nach einer Verbindungslücke)
    private readonly ConcurrentDictionary<string, Sighting> _seen = new();
    /// <summary>Letzte Meldung eines laufenden Drucks: wann, und wie viele Minuten der Drucker noch angab.</summary>
    public readonly record struct Sighting(DateTime At, int RemainingMin, bool Paused = false);
    // Automatische Aufnahme, die ungewollt geendet hat (Drucker weg, Daten geändert): Druck-ID → nächster Teil.
    // Sie startet still wieder, sobald es geht, höchstens alle 2 Minuten.
    private readonly ConcurrentDictionary<string, (int Part, DateTime Tried)> _recLost = new();
    /// <summary>Leere Aufnahme-Teile je Druck (Kamera lieferte nichts), bis wieder einer etwas aufnimmt.</summary>
    private readonly ConcurrentDictionary<string, int> _recEmpty = new();
    private readonly ConcurrentDictionary<string, DateTime> _lastScheduledStart = new();
    // Wann das Ende eines Drucks erkannt wurde (nicht, wann er endete): nach einer Lücke liegt das Ende vor der Startzeit,
    // das Teil aber trotzdem noch auf der Platte
    private readonly ConcurrentDictionary<string, byte> _starting = new();
    /// <summary>Fremdes Druckende, zuerst gesehen um: erst nach 30 Sekunden gleichem Stand gilt es.</summary>
    private readonly ConcurrentDictionary<string, (string Key, DateTime At)> _endCandidate = new();
    private readonly ConcurrentDictionary<string, (DateTime At, bool Paused)> _seenStored = new();
    /// <summary>Je Druck: Versuche, seine Datei vom Drucker zu holen, und wann der letzte war.</summary>
    private readonly ConcurrentDictionary<string, (int Count, DateTime At)> _fetchTries = new();
    /// <summary>Drucke, deren Datei gelesen ist und keinen Verbrauch nennt: nicht noch einmal laden (der Drucker druckt gerade).</summary>
    private readonly ConcurrentDictionary<string, byte> _noUsage = new();
    private readonly ConcurrentDictionary<string, byte> _fetching = new();
    // Während eines Drucks benutzte Fächer: wechselt das AMS auf eine Ersatzspule, stimmt die Zuordnung vom Start nicht mehr
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<(string Slot, string? SpoolId), byte>> _usedSlots = new();
    /// <summary>Druck → seine Datei auf dem Drucker (nicht Bambu). Beim Druckende kann der Drucker schon die nächste nennen.</summary>
    private readonly ConcurrentDictionary<string, string> _printerPath = new();
    /// <summary>Je Druck: zuletzt gemeldete Zuordnung Filament → Fach. Die erste Meldung kennt sie oft noch nicht.</summary>
    private readonly ConcurrentDictionary<string, List<string?>> _mapping = new();
    /// <summary>Drucke, die dieses Programm ab der Vorbereitung gesehen hat: nur dort sind die benutzten Fächer vollständig.</summary>
    private readonly ConcurrentDictionary<string, byte> _fromStart = new();
    private readonly System.Threading.Timer _scheduleTimer;
    private int _scheduleBusy;

    private sealed class RecSession
    {
        public required CameraStream Stream;
        public required string VideoId;
        public string? JobId;
        public bool Manual;
        public int Part = 1;
    }
    private readonly ConcurrentDictionary<string, RecSession> _recs = new();
    // Liveansicht, die ihre Bilder aus der laufenden Aufnahme bekommt (nur eine Verbindung zur Kamera)
    private readonly ConcurrentDictionary<string, byte> _liveViaRec = new();
    private readonly object _recGate = new();

    public event Action<PrinterStatus>? StatusChanged;
    public event Action<string, object>? Notify;           // (Ereignis, Daten)
    public event Action<string, byte[]>? CameraFrame;
    public event Action<string, string>? CameraFailed;
    public event Action? CamerasStopped;
    /// <summary>Hinweis fürs Handy: (Ereignis, Titel, Text, Art, Foto oder null).</summary>
    public event Action<string, string, string, string, byte[]?>? PushRequest;

    public PrinterManager(Store store, Library lib)
    {
        _store = store;
        _lib = lib;
        _scheduleTimer = new System.Threading.Timer(_ => { CloseFinishedLogs(); _ = RunScheduled(); }, null, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPower;
    }

    // Wann der PC zuletzt aufgewacht ist: eine Lücke davor lag bei uns, nicht am Drucker
    private DateTime _wokeAt = DateTime.MinValue;
    private DateTime _lastTick;
    private void OnPower(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Resume) _wokeAt = DateTime.Now;
    }

    private bool WantsPhotoFor(string ev)
    {
        var s = _store.Read(d => d.Settings);
        return s.PushPhoto && Util.Push.Wants(s, ev, DateTime.Now);
    }

    public void ApplyConfigs()
    {
        var cfgs = _store.Snapshot(d => d.Printers);
        foreach (var id in _printers.Keys.Except(cfgs.Select(c => c.Id)).ToList())
            if (_printers.TryRemove(id, out var gone))
            {
                // Lief gerade ein Druck: als abgebrochen beenden (mit Nachfrage zum Verbrauch), sonst bliebe er ewig „läuft“
                lock (_jobGate)
                {
                    var running = _store.Read(d => d.Jobs.FirstOrDefault(j => j.PrinterId == id && j.Result == "running")?.Id);
                    if (running != null) Finish(running, "cancelled", gone.Status(), out _);
                }
                _ = gone.DisposeAsync();
                StopRecording(id);
                StopCamera(id);
                StopLog(id);
                DropEmitTimer(id);
            }
        foreach (var cfg in cfgs)
        {
            if (_printers.TryGetValue(cfg.Id, out var p))
            {
                var o = p.Config;
                if (o.Host == cfg.Host && o.Serial == cfg.Serial && o.AccessCode == cfg.AccessCode && o.Enabled == cfg.Enabled && o.Kind == cfg.Kind && o.User == cfg.User)
                {
                    o.Name = cfg.Name; o.Model = cfg.Model; o.Camera = cfg.Camera; o.CameraUrl = cfg.CameraUrl; o.Slots = cfg.Slots; o.ReadOnly = cfg.ReadOnly;
                    Emit(p, true);
                    continue;
                }
                _printers.TryRemove(cfg.Id, out _);
                _ = p.DisposeAsync();
                if (_recs.TryGetValue(cfg.Id, out var lost) && !lost.Manual && lost.JobId != null)
                    _recLost[lost.JobId] = (lost.Part + 1, DateTime.MinValue);
                StopRecording(cfg.Id);
                StopCamera(cfg.Id);
                DropEmitTimer(cfg.Id);
            }
            var np = PrinterLink.Create(cfg);
            np.Updated += x => Emit(x, false);
            np.Received += Record;
            _printers[cfg.Id] = np;
            np.Start();
            Emit(np, true);
        }
    }

    /// <summary>Spulenplätze des Druckers mit neuen Angaben. Nie in <see cref="Store.Write"/> aufrufen, was den Druckerstand liest:
    /// die Meldungen nehmen erst ihre Sperre, dann die des Speichers.</summary>
    public int PlacesWith(PrinterConfig cfg) => _printers.TryGetValue(cfg.Id, out var p) && p is HttpPrinter h ? h.PlacesWith(cfg) : 0;

    public List<PrinterStatus> All() => _printers.Values.Select(p => Enrich(StatusOf(p))).ToList();

    /// <summary>Stand eines Druckers; wo er keine Fächer meldet, mit den Spulen, die der Nutzer dort zugeordnet hat.</summary>
    private PrinterStatus StatusOf(PrinterLink p)
    {
        var st = p.Status();
        if (st.External.Any(t => t.Manual)) _store.Read(d => { FillManual(d, st); return 0; });
        return st;
    }

    public static void FillManual(AppData d, PrinterStatus st)
    {
        foreach (var t in st.External.Where(t => t.Manual))
        {
            var id = d.SlotLinks.FirstOrDefault(l => l.PrinterId == st.Id && l.Slot == t.Slot)?.SpoolId;
            if (d.Spools.FirstOrDefault(x => x.Id == id) is not { } sp) continue;
            (t.SpoolId, t.Empty, t.Type, t.SubBrand) = (sp.Id, false, sp.Material, sp.Variant);
            t.Colors = sp.Colors.ToList();
            t.Color = t.Colors.FirstOrDefault() ?? "";
            t.Diameter = sp.Diameter;
        }
    }

    /// <summary>Fach eines Druckers, der seine Fächer nicht selbst meldet („ext:0“ …; bei Bambu Lab ab 247).</summary>
    public static bool IsManual(string slot) => slot.StartsWith("ext:", StringComparison.Ordinal) && int.TryParse(slot[4..], out var n) && n < 100;

    /// <summary>Druckt dieser Drucker gerade wirklich (verbunden und im Druck)? Ausgeschaltete oder getrennte nie.</summary>
    public bool PrintingNow(string? printerId)
    {
        if (printerId == null || !_printers.TryGetValue(printerId, out var p) || p.Link != "online") return false;
        return Busy(p.Status());
    }

    public PrinterLink Get(string id) =>
        _printers.TryGetValue(id, out var p) ? p : throw new InvalidOperationException("Diesen Drucker gibt es nicht.");

    // ---------------------------------------------------------------- Druckertest und Mitschnitt

    private readonly ConcurrentDictionary<string, MessageRecorder> _logs = new();
    private readonly ConcurrentDictionary<string, List<CheckStep>> _checks = new();
    private readonly NewestRun _checkRun = new();

    public static string LogPath(string printerId) =>
        Path.Combine(AppPaths.Local, "mitschnitt", string.Concat(printerId.Where(char.IsAsciiLetterOrDigit)) + ".jsonl.gz");

    /// <summary>Druckertest: jeder Schritt kommt gleich über <paramref name="report"/>, der Bericht nimmt den letzten Lauf.</summary>
    public async Task<List<CheckStep>> Check(string id, Action<CheckStep> report)
    {
        var p = Get(id);
        // Dialog geschlossen und neu gestartet: der alte Lauf wartet vielleicht noch auf eine Zeitgrenze, zählt aber nicht mehr
        var newest = _checkRun.Start(id);
        var steps = await PrinterCheck.Run(p, () => Snapshot(id), ResolveFfmpeg() != null, s => { if (newest()) report(s); });
        if (newest()) _checks[id] = steps;
        return steps;
    }

    public void SaveCheck(string id, string file, string version)
    {
        var p = Get(id);
        if (!_checks.TryGetValue(id, out var steps)) throw new InvalidOperationException("Zuerst den Druckertest laufen lassen.");
        if (_logs.TryGetValue(id, out var log)) log.Flush();
        using var f = File.Create(file);
        PrinterCheck.WriteReport(f, p.Config, steps, p.RawSnapshot(), p.Status(), version, DateTime.Now, LogPath(id));
    }

    /// <summary>Meldungen ab jetzt mitschreiben, bis kurz nach dem nächsten Druck. Ersetzt den vorigen Mitschnitt.</summary>
    public void StartLog(string id)
    {
        var p = Get(id);
        if (_logs.ContainsKey(id)) return;
        var log = new MessageRecorder(LogPath(id), p.Config, p.RawSnapshot(), DateTime.Now);
        if (!_logs.TryAdd(id, log)) { log.Dispose(); return; }
        Emit(p, true);
        // Einmal den vollen Stand dazu: P1/A1 schicken sonst nur Änderungen
        if (p.Link == "online") _ = p.PushAll().ContinueWith(t => Log.Error("Mitschnitt", t.Exception!), TaskContinuationOptions.OnlyOnFaulted);
    }

    public void StopLog(string id)
    {
        if (!_logs.TryRemove(id, out var log)) return;
        log.Dispose();
        if (_printers.TryGetValue(id, out var p)) Emit(p, true);
    }

    public object LogInfo(string id)
    {
        var f = new FileInfo(LogPath(id));
        return new { active = _logs.ContainsKey(id), exists = f.Exists, size = f.Exists ? f.Length : 0, at = f.Exists ? f.LastWriteTime.ToString("s") : null };
    }

    private void Record(PrinterLink p, string text)
    {
        if (_logs.TryGetValue(p.Config.Id, out var log) && !log.Add(text, p.Status().Stage, DateTime.Now)) StopLog(p.Config.Id);
    }

    private void CloseFinishedLogs()
    {
        try
        {
            foreach (var (id, log) in _logs) if (log.Done(DateTime.Now)) StopLog(id);
        }
        catch (Exception ex) { Log.Error("Mitschnitt", ex); }
    }

    // ---------------------------------------------------------------- Statusmeldungen

    private void DropEmitTimer(string id)
    {
        if (_emitTimers.TryRemove(id, out var t)) t.Dispose();
    }

    private void Emit(PrinterLink p, bool force)
    {
        var id = p.Config.Id;
        // Ersetzter oder entfernter Drucker: sein eingefrorener Status darf keine Drucke mehr anlegen oder buchen
        if (!ReferenceEquals(_printers.GetValueOrDefault(id), p)) return;
        var now = DateTime.UtcNow;
        var last = _lastEmit.GetValueOrDefault(id);
        if (!force && (now - last).TotalMilliseconds < 300)
        {
            // gebündelt nachliefern, immer mit dem aktuellen Druckerobjekt
            _emitTimers.GetOrAdd(id, _ => new System.Threading.Timer(_ =>
                {
                    if (_printers.TryGetValue(id, out var cur)) Emit(cur, true);
                }, null, Timeout.Infinite, Timeout.Infinite))
                .Change(320, Timeout.Infinite);
            return;
        }
        _lastEmit[id] = now;
        PrinterStatus st;
        try
        {
            // Status erst unter der Sperre lesen: sonst kann ein älterer Stand nach einem neueren verarbeitet werden
            lock (_jobGate)
            {
                st = StatusOf(p);
                Track(p, st);
            }
            st = Enrich(st);
        }
        catch (Exception ex)
        {
            Log.Error("Status", ex);
            return;
        }
        StatusChanged?.Invoke(st);
        if (p is MoonrakerPrinter { HistoryDue: true } mr && st.Link == "online" && st.Stage is not ("UNKNOWN" or "INIT" or "OFFLINE" or "BUSY" or ""))
        {
            mr.HistoryDue = false;
            _ = Task.Run(() => CatchUp(mr, st));
        }
    }

    // ---------------------------------------------------------------- Verpasste Drucke (Klipper)

    private readonly SemaphoreSlim _catchUp = new(1, 1);

    /// <summary>Drucke nachtragen, die liefen, während das Programm nicht zusah. Der Drucker führt selbst Buch darüber.</summary>
    /// <param name="last">Zweiter Versuch, kein weiterer.</param>
    private async Task CatchUp(MoonrakerPrinter p, PrinterStatus st, bool last = false)
    {
        var (again, unwritten) = (false, false);
        await _catchUp.WaitAsync();
        try
        {
            var id = p.Config.Id;
            double Mark() => _store.Read(d => d.Printers.FirstOrDefault(x => x.Id == id)?.HistoryMark ?? -1);
            var mark = Mark();
            if (mark < 0 || await p.History(mark) is not { } h) return;
            var names = new List<string>();
            var ended = new List<(PrintJob Job, bool Unbooked)>();
            lock (_jobGate)
            {
                // Inzwischen entfernt oder mit neuen Zugangsdaten angelegt
                if (!ReferenceEquals(_printers.GetValueOrDefault(id), p) || Mark() != mark) return;
                // Beim ersten Mal nur merken, ab wann: ältere Drucke kennt der Nutzer hier nicht und hat sie vielleicht von Hand gebucht
                // Hat der Drucker seine Uhr noch nicht gestellt, gilt sein neuester Eintrag
                if (mark == 0) { SetMark(Math.Max(h.Clock, Newest(h.Prints))); return; }
                // Seine Uhr ging früher vor: ab jetzt zählen, sonst käme nichts mehr, bis sie die Marke einholt. Geht sie jetzt nach, abwarten
                if (mark > h.Clock + 300)
                {
                    if (Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - h.Clock) < 3600) SetMark(h.Clock);
                    return;
                }
                // Aus der Zeit mit falscher Uhr: liegt in der Zukunft
                var past = h.Prints.Where(x => x.Result.Length == 0 || x.EndMark <= h.Clock + 300).ToList();
                names = Import(_store, id, past, mark, DateTime.Now, (job, uses) => AddFilaments(job, uses, st, []), ended);
                if (Newest(past) is var end && end > mark) SetMark(end);
                // Eben zu Ende, der Drucker hat es nur noch nicht aufgeschrieben
                unwritten = !last && st.Stage is "FINISH" or "FAILED" or "IDLE" && past.Any(x => x.Result.Length == 0);
                static double Newest(List<PastPrint> l) => l.Where(x => x.Result.Length > 0).Select(x => x.EndMark).DefaultIfEmpty(0).Max();
                void SetMark(double to) => _store.WriteQuiet(d => { if (d.Printers.FirstOrDefault(x => x.Id == id) is { } c) c.HistoryMark = to; });
            }
            foreach (var (j, unbooked) in ended)
            {
                if (j.FilePath != null) TidyQueue(j.Id, j.FilePath, j.Result);
                // Ein offenes Fenster hat noch die geratenen Mengen; war schon gebucht, wird neu gefragt
                Notify?.Invoke("job.review", new { id = j.Id, settled = true, ask = unbooked });
            }
            if (names.Count > 0) Tell(names);
        }
        catch (Exception ex)
        {
            Log.Info("Verlauf", ex.Message);
            again = true;
        }
        finally { _catchUp.Release(); }
        if (unwritten)
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            await CatchUp(p, st, true);
        }
        if (!again) return;
        // Netz weg: nach einer Minute noch einmal, sonst käme der Abgleich erst nach der nächsten Lücke
        await Task.Delay(TimeSpan.FromMinutes(1));
        p.HistoryDue = true;

        void Tell(List<string> names)
        {
            Log.Info("Verlauf", $"{names.Count} Drucke nachgetragen");
            var list = string.Join(", ", names.Take(3)) + (names.Count > 3 ? " …" : "");
            Notify?.Invoke("toast", new { kind = "info", text = names.Count == 1
                ? Tr.T($"Verpasster Druck nachgetragen: {list}. Bitte den Verbrauch im Verlauf prüfen.", $"Missed print added: {list}. Please check its usage in the history.")
                : Tr.T($"{names.Count} verpasste Drucke nachgetragen: {list}. Bitte den Verbrauch im Verlauf prüfen.", $"{names.Count} missed prints added: {list}. Please check their usage in the history.") });
        }
    }

    /// <summary>Verlauf eines Druckers in unseren übernehmen. Ergebnis: Namen der nachgetragenen Drucke.</summary>
    /// <param name="fill">Trägt die Mengen je Spulenplatz ein.</param>
    /// <param name="ended">Nimmt eigene Drucke auf, deren offenes Ende damit geklärt ist.</param>
    public static List<string> Import(Store store, string printerId, List<PastPrint> past, double mark, DateTime now, Action<PrintJob, List<FilamentUse>> fill, List<(PrintJob Job, bool Unbooked)>? ended = null)
    {
        var names = new List<string>();
        var known = store.Snapshot(d => d.Jobs.Where(j => j.PrinterId == printerId).ToList());
        // Auch laufende und schon abgeglichene Einträge zuordnen: sonst bekäme ein anderer Druck derselben Datei ihren Platz
        var match = PrinterHistory.Match(known, past, now);
        // Unser laufender Druck begann als voriger Lauf derselben Datei (PC war aus): jetzt gilt der Beginn des laufenden.
        // Nicht nach einem Stromausfall: da gehört der abgebrochene Eintrag zu ihm
        foreach (var (p, j) in match.Where(m => m.Key.Result.Length == 0 && m.Value.Result == "running" && match.Count(x => x.Value == m.Value) == 1))
            if (DateTime.TryParse(j.StartedAt, out var from) && p.Start > from.AddMinutes(10))
                store.Write(d => { if (d.Jobs.FirstOrDefault(x => x.Id == j.Id) is { Result: "running" } r) (r.StartedAt, r.OffSec) = (Now.Iso(p.Start), null); });
        foreach (var p in past.Where(p => PrinterHistory.Fresh(p, mark)).OrderBy(p => p.Start))
        {
            var mine = match.GetValueOrDefault(p);
            if (mine != null && !PrinterHistory.OnlyEnd(mine))
            {
                // Später fortgesetzt und fertig: das Ende steht im letzten Eintrag
                if (p.Result != "finished" && match.Any(m => m.Value == mine && m.Key.Result == "finished" && m.Key.Start > p.Start)) continue;
                // „Wurde der Druck fertig?“ beantwortet der Drucker selbst
                if (!PrinterHistory.Settles(mine, p)) continue;
                // Als „nichts gedruckt“ auf 0 g gekürzt und doch fertig: die Mengen kommen vom Drucker
                var again = new PrintJob { PrinterId = printerId, StartSlots = mine.StartSlots };
                if (p.Result == "finished" && mine.Filaments.All(f => f.Grams <= 0)) fill(again, p.Uses);
                store.Write(d =>
                {
                    if (d.Jobs.FirstOrDefault(j => j.Id == mine.Id) is not { } j || !PrinterHistory.Settles(j, p)) return;
                    var (unbooked, before, failed) = (j.Booked, j.DurationSec ?? 0, j.Result == "failed" && p.Result != "finished");
                    Unbook(d, j);
                    if (again.Filaments.Count > 0) j.Filaments = again.Filaments;
                    j.EndOpen = true;
                    // Nach einem Stromausfall kennt der Drucker weder Dauer noch Menge: dann gilt, was zuletzt zu sehen war
                    var known = p.DurationSec > 0;
                    if (known && p.Share is { } s && p.Result != "finished") j.Percent = Math.Max(1, (int)Math.Round(s * 100));
                    // Nicht fertig bleibt „abgebrochen“: nur so wird ein Fortsetzen nach dem Stromausfall erkannt
                    AnswerEndIn(d, j, p.Result == "finished");
                    if (failed) j.Result = "failed";
                    if (known) (j.EndedAt, j.DurationSec) = (Now.Iso(p.End), p.DurationSec);
                    Data.Maintenance.AddEarlierHours(d, printerId, p.End, ((j.DurationSec ?? 0) - before) / 3600.0);
                    ended?.Add((j, unbooked));
                });
                continue;
            }
            // Nichts gedruckt (beim Aufheizen abgebrochen): kein Druck zum Nachtragen
            if (!PrinterHistory.Counts(p, mark)) continue;
            var job = mine ?? new PrintJob { Name = PrinterHistory.Name(p.File), PrinterId = printerId };
            PrinterHistory.Fill(job, p);
            fill(job, p.Uses);
            foreach (var f in job.Filaments)
            {
                if (!p.Measured && p.Share is { } s) f.Grams = Math.Round(f.Grams * s, 2);
                // Was damals eingelegt war, weiß niemand
                f.Guessed = f.Slot != null;
            }
            store.Write(d =>
            {
                job.Nozzles = Failures.NozzlesIn(d, printerId, p.Start);
                if (d.Jobs.FindIndex(j => j.Id == job.Id) is >= 0 and var at) d.Jobs[at] = job;
                else if (mine != null) return;   // eben gelöscht
                else d.Jobs.Insert(PrinterHistory.PlaceFor(d.Jobs, printerId, p.Start), job);
                // Liegt sein Teil vielleicht noch auf der Platte?
                if (!DateTime.TryParse(d.LastEndAt.GetValueOrDefault(printerId), out var last) || last < p.End) d.LastEndAt[printerId] = Now.Iso(p.End);
                Data.Maintenance.AddEarlierHours(d, printerId, p.End, p.DurationSec / 3600.0);
                Data.Maintenance.TrimJobs(d, 3000);
            });
            names.Add(Library.StripExt(job.Name));
        }
        return names;
    }

    /// <summary>Spulen den AMS-Fächern zuordnen (RFID automatisch, sonst gespeicherte Verknüpfung).</summary>
    private PrinterStatus Enrich(PrinterStatus st)
    {
        if (_recs.TryGetValue(st.Id, out var rec))
        {
            st.Recording = true;
            st.RecordingSince = rec.Stream.StartedAt.ToString("s");
            st.RecordingManual = rec.Manual;
        }
        if (_logs.TryGetValue(st.Id, out var log)) (st.Logging, st.LoggingSince) = (true, log.Since.ToString("s"));
        // Läuft aus dem Druckerempfang und aus der Statusabfrage; nie gleichzeitig, sonst entstehen RFID-Spulen doppelt.
        lock (_enrichGate) return EnrichLocked(st);
    }

    private readonly ConcurrentDictionary<(string Printer, string Slot), DateTime> _unidentified = new();

    /// <summary>Filament im Fach unbekannt: vielleicht liest der Drucker nur neu ein. Die Zuordnung von Hand bleibt darum noch eine Minute gemerkt.</summary>
    public static bool Settling(DateTime since, DateTime now) => now - since < TimeSpan.FromMinutes(1);

    private PrinterStatus EnrichLocked(PrinterStatus st)
    {
        var trays = st.Ams.SelectMany(a => a.Trays).Concat(st.External).ToList();
        if (st.Link != "online" || trays.Count == 0) return st;
        var s = _store.Read(d => d.Settings);
        var rfid = RfidApplies(s, st.Stage);
        var changes = new List<Action<AppData>>();
        var created = new List<string>();

        var snapshot = _store.Read(d => (
            Links: d.SlotLinks.Where(l => l.PrinterId == st.Id).Select(l => (l.Slot, l.SpoolId, l.Fingerprint, l.OldFingerprint, l.PushedAt)).ToList(),
            Spools: d.Spools.Select(x => (x.Id, x.RfidUuid, x.Remaining, x.NetWeight, x.Status)).ToList()));

        foreach (var t in trays.Where(t => !t.Manual))
        {
            var link = snapshot.Links.FirstOrDefault(l => l.Slot == t.Slot);
            if (t.Empty)
            {
                // Eben zugeordnet und gesendet: der Drucker meldet noch kurz das leere Fach
                if (link.SpoolId != null && StillSending(link.OldFingerprint, link.PushedAt, t.Fingerprint, DateTime.Now)) t.SpoolId = link.SpoolId;
                else if (link.SpoolId != null && !(t.Unidentified && Settling(_unidentified.GetOrAdd((st.Id, t.Slot), DateTime.Now), DateTime.Now)))
                    changes.Add(d => d.SlotLinks.RemoveAll(l => l.PrinterId == st.Id && l.Slot == t.Slot));
                if (!t.Unidentified) _unidentified.TryRemove((st.Id, t.Slot), out _);
                continue;
            }
            _unidentified.TryRemove((st.Id, t.Slot), out _);
            if (t.Uuid != null)
            {
                var spool = snapshot.Spools.FirstOrDefault(x => string.Equals(x.RfidUuid, t.Uuid, StringComparison.OrdinalIgnoreCase));
                if (spool.Id == null && s.AutoCreateRfidSpools)
                {
                    var ns = SpoolFromTray(t, s);
                    changes.Add(d => { ns.Number = d.NextSpoolNumber++; d.Spools.Add(ns); });
                    created.Add($"{ns.Material} {ns.ColorName}".Trim());
                    spool = (ns.Id, ns.RfidUuid, ns.Remaining, ns.NetWeight, ns.Status);
                }
                if (spool.Id != null)
                {
                    t.SpoolId = spool.Id;
                    if (link.SpoolId != spool.Id)
                    {
                        var sid = spool.Id;
                        changes.Add(d =>
                        {
                            d.SlotLinks.RemoveAll(l => l.PrinterId == st.Id && (l.Slot == t.Slot || l.SpoolId == sid) || l.SpoolId == sid && IsManual(l.Slot));
                            d.SlotLinks.Add(new SlotLink { PrinterId = st.Id, Slot = t.Slot, SpoolId = sid, Fingerprint = t.Fingerprint });
                        });
                    }
                    // Restmenge aus dem RFID-Chip übernehmen (nur wenn gewünscht und kein Druck läuft)
                    if (rfid && t.Remain >= 0)
                    {
                        var grams = Math.Round(spool.NetWeight * t.Remain / 100.0, 1);
                        if (Math.Abs(grams - spool.Remaining) >= 10)
                        {
                            var sid = spool.Id;
                            changes.Add(d =>
                            {
                                var sp = d.Spools.First(x => x.Id == sid);
                                d.Usage.Add(new UsageEntry { SpoolId = sid, Grams = Math.Round(sp.Remaining - grams, 1), Kind = "rfid", Note = $"AMS meldet {t.Remain} %" });
                                sp.Remaining = grams;
                                sp.UpdatedAt = Now.Iso();
                                Inventory.AutoStatus(d, sp);
                            });
                        }
                    }
                    continue;
                }
                if (link.SpoolId != null && link.Fingerprint != t.Fingerprint)
                    changes.Add(d => d.SlotLinks.RemoveAll(l => l.PrinterId == st.Id && l.Slot == t.Slot));
                else t.SpoolId = link.SpoolId;
                continue;
            }
            if (link.SpoolId != null)
            {
                if (!string.IsNullOrEmpty(link.Fingerprint) && link.Fingerprint != t.Fingerprint && !StillSending(link.OldFingerprint, link.PushedAt, t.Fingerprint, DateTime.Now))
                    changes.Add(d => d.SlotLinks.RemoveAll(l => l.PrinterId == st.Id && l.Slot == t.Slot));
                else if (snapshot.Spools.Any(x => x.Id == link.SpoolId))
                    t.SpoolId = link.SpoolId;
            }
        }
        // K-Werte merken, die der Drucker für zugeordnete Fächer meldet (nur echte Kalibrierungen, nicht den Standard)
        if (s.KLearn)
        {
            // Eben ins Fach gesendet: dort steht noch der K-Wert der vorigen Spule
            var learn = trays.Where(t => t.SpoolId != null && NozzleOf(st, t.Extruder) != null && t.K is > 0 and < 2 && t.CaliIdx is >= 0
                && !JustSent(snapshot.Links.FirstOrDefault(l => l.Slot == t.Slot).PushedAt, DateTime.Now)).ToList();
            if (learn.Count > 0)
            {
                var known = _store.Read(d => learn.ToDictionary(t => t.Slot, t =>
                    d.Spools.FirstOrDefault(x => x.Id == t.SpoolId) is { } sp ? PaEntry.Find(sp.Pa, st.Id, NozzleOf(st, t.Extruder)!, t.Extruder) : null));
                foreach (var t in learn)
                {
                    var e = known[t.Slot];
                    if (e != null && e.Extruder == t.Extruder && Math.Abs(e.K - t.K!.Value) < 0.0005 && e.CaliIdx == t.CaliIdx) continue;
                    if (e?.Source == "manual") continue;   // von Hand eingetragen: der Nutzer weiß es besser
                    var (sid, k, idx, nozzle, side) = (t.SpoolId!, t.K!.Value, t.CaliIdx, NozzleOf(st, t.Extruder)!, t.Extruder);
                    changes.Add(d =>
                    {
                        var sp = d.Spools.FirstOrDefault(x => x.Id == sid);
                        if (sp == null) return;
                        PaEntry.Learn(sp.Pa, new PaEntry { PrinterId = st.Id, Nozzle = nozzle, Extruder = side, K = Math.Round(k, 4), CaliIdx = idx, Source = "printer" });
                    });
                }
            }
        }
        if (changes.Count > 0)
            _store.Write(d => { foreach (var c in changes) c(d); });
        if (created.Count > 0)
            Notify?.Invoke("toast", new { kind = "info", text = Tr.T("Neue Bambu-Spule erkannt und angelegt: ", "New Bambu spool detected and added: ") + string.Join(", ", created) });
        return st;
    }

    /// <summary>Düsendurchmesser als Text wie der Drucker ihn meldet ("0.4"); bei zwei Düsen die gefragte, sonst die erste.
    /// null, wenn der Drucker keinen meldet: dann wird kein K-Wert gelernt oder gesetzt, statt „0.4“ zu raten.</summary>
    public static string? NozzleOf(PrinterStatus st, int? extruder = null)
    {
        var own = extruder == null ? null : st.Nozzles.FirstOrDefault(n => n.Id == extruder)?.Diameter;
        var raw = !string.IsNullOrEmpty(own) ? own : st.NozzleDiameter ?? st.Nozzles.FirstOrDefault(n => !string.IsNullOrEmpty(n.Diameter))?.Diameter;
        return raw != null && double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && d > 0
            ? d.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    private static Spool SpoolFromTray(TrayState t, Settings s)
    {
        var net = t.Weight is > 0 ? t.Weight.Value : s.DefaultNetWeight;
        var variant = t.SubBrand;
        if (variant.StartsWith(t.Type + " ", StringComparison.OrdinalIgnoreCase)) variant = variant[(t.Type.Length + 1)..];
        return new Spool
        {
            Brand = "Bambu Lab",
            Material = t.Type,
            Variant = variant == t.Type ? "" : variant,
            ColorName = Catalog.ColorName(t.Color),
            Colors = t.Colors.Count > 0 ? t.Colors : [t.Color],
            NetWeight = net,
            SpoolWeight = s.BrandSpoolWeights.TryGetValue("Bambu Lab", out var w) ? w : s.DefaultSpoolWeight,
            Remaining = t.Remain >= 0 ? Math.Round(net * t.Remain / 100.0) : net,
            NozzleMin = t.NozzleMin,
            NozzleMax = t.NozzleMax,
            Diameter = t.Diameter is > 0 ? t.Diameter.Value : 1.75,
            RfidUuid = t.Uuid,
            TrayInfoIdx = t.InfoIdx,
            Location = "AMS",
            OpenedAt = DateTime.Now.ToString("yyyy-MM-dd"),
        };
    }

    // ---------------------------------------------------------------- Druckaufträge verfolgen

    private void Track(PrinterLink p, PrinterStatus st)
    {
        // „INIT“ und „OFFLINE“ (Drucker startet gerade) sind kein Druckende
        if (st.Link != "online" || st.Stage is "UNKNOWN" or "INIT" or "OFFLINE" or "BUSY" or "") return;
        var printing = st.Stage is "RUNNING" or "PREPARE" or "PAUSE" or "SLICING";
        lock (_jobGate)
        {
            var (running, runningName, runningPct, storedSeen, byTime) = _store.Read(d => d.Jobs.FirstOrDefault(j => j.PrinterId == st.Id && j.Result == "running") is { } rj
                // Bis 1.3.0 stand bei Klipper der Fortschritt nach Zeit am Druck: nicht mit der Dateistelle vergleichen
                ? (rj.Id, rj.Name, rj.Percent, StoredSighting(rj.SeenAt, rj.SeenRemainingMin, rj.SeenPaused), st.Kind == "moonraker" && rj.PercentOfFile != true) : ((string?)null, (string?)null, (int?)null, (Sighting?)null, false));
            var runningId = running;
            // Letzte Meldung zum laufenden Druck und Zeitpunkt dieser Meldung (nach dem Aufwachen kommt erst der alte Stand)
            Sighting? lastSeen = running != null && _seen.TryGetValue(running, out var inMem) ? inMem : storedSeen;
            var reportAt = p.LastSeen ?? DateTime.Now;

            if (printing && !string.IsNullOrWhiteSpace(st.File))
            {
                if (running != null && Plan(true, runningName, runningPct, st, lastSeen, reportAt, byTime).FinishAs is { } before)
                {
                    Finish(running, before, st, out _);
                    running = null;
                }
                // Druck lief schon vor dem Programmstart: Aufnahme und Zeitraffer wieder aufnehmen
                if (running != null && _resumed.TryAdd(running, 0) && !_lastPercent.ContainsKey(running)) Resume(p, st, running);
                // Neu angelegt: gilt als gesehen, sonst nähme die nächste Meldung ihn für einen Druck von vor dem Programmstart
                if (running == null)
                {
                    // Schläft das NAS, dauert die Suche nach der Datei: nicht hier, sonst warten die Meldungen aller Drucker.
                    // Der Druck wird dann mit einer der nächsten Meldungen angelegt
                    if (!_fileLookup.Ready(st.Id, st.File, () => FindPrintFile(st), DateTime.Now, out var file))
                    {
                        _waiting[st.Id] = (st, reportAt);
                        return;
                    }
                    _waiting.TryRemove(st.Id, out _);
                    running = Continue(p, st, file) ?? StartJob(p, st, file);
                    _resumed.TryAdd(running, 0);
                }
                // Vorbereitung mit niedrigerem Wert beim laufenden Druck: das ist schon der Neustart derselben Datei,
                // er bestätigt den alten Druck nicht (sonst gälte eine Lücke davor als gesehen)
                var lowerBeforeRunning = st.Stage != "RUNNING" && running == runningId && st.Percent < (runningPct ?? 0);
                // Zeitpunkt der letzten echten Meldung, nicht jetzt: nach dem Aufwachen kommt erst noch der alte Stand
                // (z. B. ausgelöst durch die Kamera), bevor die Verbindung als getrennt erkannt ist
                if (!lowerBeforeRunning) _seen[running] = new Sighting(p.LastSeen ?? DateTime.Now, st.RemainingMin, st.Stage == "PAUSE");
                // Fortschritt am Druck merken (erst nach dem Beenden des vorigen, sonst bekäme der den neuen Wert).
                // In der Vorbereitung nie: dort steht noch 0 % oder, bei Druckern mit Teilmeldungen (P1/A1), der Wert des
                // vorigen Drucks. Beides würde den Neustart derselben Datei verdecken oder vortäuschen.
                var beforeRunning = st.Stage is "PREPARE" or "SLICING";
                // Fortschritt oder Pause geändert, oder seit 5 Minuten nicht gesichert: die letzte Meldung soll einen Neustart überstehen
                var stale = SightingStale(_seenStored.GetValueOrDefault(running), st.Stage == "PAUSE", DateTime.Now);
                if (!beforeRunning && (_lastPercent.GetValueOrDefault(running, -1) != st.Percent || stale))
                {
                    _seenStored[running] = (DateTime.Now, st.Stage == "PAUSE");
                    _lastPercent[running] = st.Percent;
                    var (jid, pct, at, rem, paused) = (running, st.Percent, Now.Iso(p.LastSeen), st.RemainingMin, st.Stage == "PAUSE");
                    _store.WriteQuiet(d =>
                    {
                        if (d.Jobs.FirstOrDefault(j => j.Id == jid) is not { } j) return;
                        j.Percent = pct; j.PercentOfFile = true; j.SeenAt = at; j.SeenRemainingMin = rem; j.SeenPaused = paused;
                    });
                }
                // Erst ab der ersten Schicht: davor (Aufheizen, Kalibrieren) steht oft noch das Fach vom vorigen Druck drin. Nicht in der
                // Meldung, die den Druck anlegt: die Zuordnung der Fächer folgt erst danach, dort steht noch die vorige Spule
                // Nennt der Drucker keine Schichten (PrusaLink, OctoPrint), zählen die ersten Prozent
                var noLayers = st.Kind != "bambu" && st.TotalLayers == 0 && st.Layer == 0;
                if (running == runningId && st.Stage == "RUNNING" && (st.Layer >= 1 || noLayers && st.Percent >= 1) && st.ActiveSlot is { } active)
                {
                    // Erstes gesehenes Fach, aber schon über Schicht 2 (PC schlief): davor kann es ein anderes gewesen sein
                    if ((st.Layer > 2 || noLayers && st.Percent > 5) && !_usedSlots.ContainsKey(running)) _fromStart.TryRemove(running, out _);
                    _usedSlots.GetOrAdd(running, _ => new()).TryAdd((active, _store.Read(d => d.SlotLinks.FirstOrDefault(l => l.PrinterId == st.Id && l.Slot == active)?.SpoolId)), 0);
                }
                if (st.Mapping.Any(x => x != null)) _mapping[running] = st.Mapping;
                if (st.GcodeFile is { Length: > 0 } onPrinter) _printerPath[running] = onPrinter;
                RearmRecording(st, running);
                RetryJobFile(p, st, running);
                Progress(st, running);
                // Neuer Druck läuft: das vorige Teil ist abgenommen, kein „Teil kann runter“ mehr dafür
                _coolWatch.TryRemove(st.Id, out _);
                return;
            }
            // Zu Ende, während noch nach seiner Datei gesucht wurde: trotzdem festhalten, die Mengen kommen vom Drucker
            if (!printing) _fileLookup.Forget(st.Id);
            if (!printing && _waiting.TryRemove(st.Id, out var w) && running == null)
            {
                running = Continue(p, w.Status, null) ?? StartJob(p, w.Status, null, w.At);
                _resumed.TryAdd(running, 0);
                _seen[running] = new Sighting(w.At, w.Status.RemainingMin, w.Status.Stage == "PAUSE");
                runningName = w.Status.File;
                var wid = running;
                // In der Vorbereitung bleibt der Wert am Druck: 0 beim neuen, der alte Stand beim fortgesetzten
                if (w.Status.Stage is "RUNNING" or "PAUSE") _store.WriteQuiet(d => { if (d.Jobs.FirstOrDefault(j => j.Id == wid) is { } j) (j.Percent, j.PercentOfFile) = (w.Status.Percent, true); });
                runningPct = _store.Read(d => d.Jobs.FirstOrDefault(j => j.Id == wid)?.Percent);
            }
            if (!printing && running != null)
            {
                var result = Plan(true, runningName, runningPct, st, lastSeen, reportAt).FinishAs ?? EndResult(st);
                Finish(running, result, st, out var late);
                // Spät erkannt (PC schlief, Drucker war aus): das Teil ist längst abgekühlt
                if (result == "finished" && !late && _store.Read(d => d.Settings.CoolNotify)) _coolWatch[st.Id] = (DateTime.Now, runningName ?? st.File);
            }
            // Gedruckt, ohne dass die App es sah: im Verlauf festhalten, damit geplante Drucke nicht auf sein Teil drucken
            else if (!printing && running == null) CheckForeign(st);
            else _endCandidate.TryRemove(st.Id, out _);
        }
        WatchCooling(p, st, printing);
    }

    /// <summary>Eben ins AMS geschickt: bis der Drucker die neuen Werte meldet (höchstens 2 Minuten), zählt auch der alte Stand.</summary>
    public static bool StillSending(string? oldFingerprint, string? pushedAt, string reported, DateTime now) =>
        oldFingerprint != null && reported == oldFingerprint && JustSent(pushedAt, now);

    public static bool JustSent(string? pushedAt, DateTime now) =>
        DateTime.TryParse(pushedAt, out var at) && now - at < TimeSpan.FromMinutes(2);

    /// <summary>Wo die Datei des laufenden Drucks auf dem Drucker liegen kann, die neueste zuerst. Aus Bambu Studio landet sie
    /// im Cache, aus der App oder vom Speicher im Hauptordner; ein älterer gleichnamiger Stand darf nicht gewinnen.</summary>
    public static async Task<List<string>> PrinterFileCandidates(PrinterConfig cfg, string? file)
    {
        var stem = Library.StripExt(file ?? "");
        if (stem.Length == 0) return [];
        // Erst den Cache (Druck aus Bambu Studio); ist er nicht lesbar, ist der Speicher meist ganz weg: dann die feste Liste
        List<RemoteFile> found;
        try { found = await PrinterStorage.List(cfg, "/cache"); }
        catch { return OrderCandidates([], stem); }
        foreach (var dir in new[] { "/", "/model" })
        {
            try { found.AddRange(await PrinterStorage.List(cfg, dir)); }
            catch { /* Ordner fehlt */ }
        }
        return OrderCandidates(found, stem);
    }

    public static List<string> OrderCandidates(IEnumerable<RemoteFile> found, string stem)
    {
        string[] names = [$"{stem}.gcode.3mf", $"{stem}.3mf"];
        var hits = found.Where(f => !f.IsDir && names.Contains(f.Name, StringComparer.OrdinalIgnoreCase))
            .OrderByDescending(f => DateTime.TryParse(f.Modified, out var m) ? m : DateTime.MinValue)
            .Select(f => f.Path).ToList();
        // Liste nicht lesbar: in fester Reihenfolge probieren, Cache zuerst (Druck aus Bambu Studio)
        return hits.Count > 0 ? hits : [$"/cache/{names[0]}", $"/cache/{names[1]}", $"/{names[0]}", $"/{names[1]}", $"/model/{names[0]}"];
    }

    /// <summary>Ende eines Drucks: jetzt, außer das Programm hat den Drucker länger als 10 Minuten nicht mehr gesehen
    /// (PC im Ruhezustand, WLAN weg). Dann die letzte Meldung, sonst zählen die Stunden ohne Verbindung mit.
    /// War das Programm zu, gilt die am Druck gesicherte letzte Meldung.</summary>
    public static DateTime JobEnd(DateTime now, Sighting? seen, string result = "finished")
    {
        if (seen is not { } s || now - s.At <= TimeSpan.FromMinutes(10)) return now;
        // Abgebrochen oder fehlgeschlagen: wann genau, ist unbekannt; die letzte Meldung zählt keine Schlafstunden mit
        if (result != "finished") return s.At;
        // Der Drucker druckte in der Lücke weiter: Ende, wie er es zuletzt angekündigt hat, höchstens jetzt
        var planned = s.At.AddMinutes(Math.Max(0, s.RemainingMin));
        return planned < now ? planned : now;
    }

    /// <summary>Lief der Druck auch aus einem Fach, das beim Start keinem Filament zugeordnet war (AMS-Nachfüllung)?</summary>
    public static bool SwitchedSlots(IEnumerable<string> used, IEnumerable<JobFilament> filaments)
    {
        var planned = filaments.Where(f => f.Slot != null && f.Grams > 0).Select(f => f.Slot!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return planned.Count > 0 && used.Any(s => !planned.Contains(s));
    }

    /// <summary>Steckte in einem benutzten Fach zeitweise eine andere Spule als die eingeplante (leer gelaufen und ersetzt)?</summary>
    public static bool SwitchedSpools(IEnumerable<(string Slot, string? SpoolId)> used, IEnumerable<JobFilament> filaments)
    {
        var planned = filaments.Where(f => f.Slot != null && f.SpoolId != null && f.Grams > 0).ToList();
        var all = used.ToList();
        // Zwei Spulen nacheinander im selben Fach: gilt auch, wenn die Verbrauchsliste noch fehlt
        return all.Where(u => u.SpoolId != null).GroupBy(u => u.Slot).Any(g => g.Select(u => u.SpoolId).Distinct().Count() > 1)
            || all.Any(u => planned.Any(f => string.Equals(f.Slot, u.Slot, StringComparison.OrdinalIgnoreCase) && f.SpoolId != u.SpoolId));
    }

    /// <summary>Druck mit einem Filament, der nur aus einem Fach lief: ein geratenes Fach durch das wirkliche ersetzen.
    /// War es genannt (von uns oder vom Drucker), ist die Abweichung ein echter Wechsel.</summary>
    public static void UseRealSlot(List<JobFilament> filaments, IEnumerable<(string Slot, string? SpoolId)> used)
    {
        var (real, seen) = (filaments.Where(f => f.Grams > 0).ToList(), used.ToList());
        if (real.Count != 1 || seen.Count != 1 || !real[0].Guessed && real[0].Slot != null) return;
        (real[0].Slot, real[0].SpoolId, real[0].Guessed) = (seen[0].Slot, seen[0].SpoolId, false);
    }

    /// <summary>Hat der Drucker das geratene Fach später genannt, war es richtig: kein Raten mehr. Bei Plätzen, die er nicht
    /// selbst meldet, steht die Zuordnung von vornherein fest und sagt nichts darüber, ob die Spule passt.</summary>
    public static void ConfirmGuesses(List<JobFilament> filaments, List<string?> mapping)
    {
        foreach (var f in filaments)
            if (f.Guessed && f.Slot != null && !IsManual(f.Slot) && mapping.ElementAtOrDefault(f.Index - 1) == f.Slot) f.Guessed = false;
    }

    /// <summary>Verbrauchsliste mit den wirklich benutzten Fächern abgleichen. Ergebnis: wurde die Spule gewechselt?</summary>
    private bool MatchUsed(string jobId, List<JobFilament> filaments)
    {
        ConfirmGuesses(filaments, _mapping.GetValueOrDefault(jobId) ?? []);
        if (!_usedSlots.TryGetValue(jobId, out var used)) return false;
        // Erst mittendrin gesehen: davor kann es ein anderes Fach gewesen sein, dann lieber nachfragen
        // Ohne gemeldete Fächer sagt das Fach nichts über das Material: passte die Spule nicht zur Datei, lieber fragen
        if (_fromStart.ContainsKey(jobId) && !used.Keys.All(u => IsManual(u.Slot))) UseRealSlot(filaments, used.Keys);
        return SwitchedSlots(used.Keys.Select(u => u.Slot), filaments) || SwitchedSpools(used.Keys, filaments);
    }

    private void ForgetSlots(string jobId)
    {
        _usedSlots.TryRemove(jobId, out _);
        _mapping.TryRemove(jobId, out _);
        _printerPath.TryRemove(jobId, out _);
        _fromStart.TryRemove(jobId, out _);
        _switchedBefore.TryRemove(jobId, out _);
        _noUsage.TryRemove(jobId, out _);
    }

    /// <summary>Mengen nur aus einer gleichnamigen Datei auf dem PC: sie kann älter oder anders geslict sein als die gedruckte.</summary>
    public static bool Provisional(PrintJob j) => !j.StartedByApp && !j.FileFetched && j.Filaments.Any(f => f.Grams > 0);

    /// <summary>Muss die letzte Meldung neu am Druck gesichert werden? Eine Pause sofort: endet das Programm gleich danach,
    /// gälte ein in der Pause abgebrochener Druck sonst nach der Restzeit als fertig.</summary>
    public static bool SightingStale((DateTime At, bool Paused) stored, bool paused, DateTime now) =>
        stored.Paused != paused || now - stored.At > TimeSpan.FromMinutes(5);

    /// <summary>Am Druck gesicherte letzte Meldung (übersteht einen Programmneustart).</summary>
    public static Sighting? StoredSighting(string? seenAt, int? remainingMin, bool paused = false) =>
        DateTime.TryParse(seenAt, out var at) ? new Sighting(at, remainingMin ?? 0, paused) : null;

    /// <summary>Was eine Druckermeldung für den laufenden Druck heißt: beenden (mit welchem Ergebnis) und ob ein neuer beginnt.</summary>
    /// <param name="byTime">Der gespeicherte Fortschritt zählt anders als der gemeldete: ein kleinerer Wert allein sagt dann nichts.</param>
    public static (string? FinishAs, bool Start) Plan(bool hasRunning, string? runningName, int? runningPct, PrinterStatus st,
        Sighting? seen = null, DateTime? reportAt = null, bool byTime = false)
    {
        var printing = st.Stage is "RUNNING" or "PREPARE" or "PAUSE" or "SLICING";
        if (printing && !string.IsNullOrWhiteSpace(st.File))
        {
            // Andere Datei: der vorige ist vorbei
            if (hasRunning && OtherFile(runningName, st)) return (runningPct >= 95 ? "finished" : "cancelled", true);
            // Gleiche Datei, aber der Fortschritt ist deutlich zurück: während einer Verbindungslücke fertig geworden
            // und neu gestartet. Der Fortschritt eines Drucks sinkt nie.
            if (hasRunning && !byTime && NewRunOfSameFile(runningPct, st)) return (runningPct >= 95 ? "finished" : "cancelled", true);
            // Gleiche Datei, aber die zuletzt angekündigte Restzeit ist seit über 30 Minuten um: in der Lücke fertig
            // geworden und neu gestartet, auch wenn der Fortschritt dabei nicht weit genug zurückging
            if (hasRunning && OverdueRun(seen, st, reportAt, runningPct)) return ("finished", true);
            return (null, !hasRunning);
        }
        if (printing || !hasRunning) return (null, false);
        // Ende einer anderen Datei (in der Lücke am Drucker oder per Handy gedruckt): deren Ergebnis gilt nicht für unseren Druck
        // (kurz vor Schluss zuletzt gesehen: fertig, wie bei einem neuen Durchlauf derselben Datei)
        if (OtherFile(runningName, st)) return (runningPct >= 95 ? "finished" : "cancelled", false);
        // „Bereit“ statt „fertig“: bei Klipper und PrusaLink ist „fertig“ weg, sobald man das Ende am Display bestätigt; einen
        // Abbruch melden sie eigens. Bambu Lab und OctoPrint bleiben bei „fertig“, dort heißt „bereit“ abgebrochen.
        // Nach einer Lücke kann auch der Strom weg gewesen sein: dann entscheidet AfterGap (oder der Nutzer)
        var confirmed = st.Stage == "IDLE" && st.Kind is "moonraker" or "prusalink" && runningPct >= 95 && !LateEnd(reportAt ?? DateTime.Now, seen);
        return (confirmed ? "finished" : EndResult(st), false);
    }

    /// <summary>Meldet der Drucker eine andere Datei als die des laufenden Drucks? Ohne Dateinamen gilt es als dieselbe.</summary>
    public static bool OtherFile(string? runningName, PrinterStatus st) =>
        !string.IsNullOrWhiteSpace(st.File) && !string.IsNullOrWhiteSpace(runningName)
        && !string.Equals(Library.StripExt(runningName), Library.StripExt(st.File), StringComparison.OrdinalIgnoreCase);

    /// <summary>Endzustand des Druckers als Ergebnis. Ein Stopp meldet die Firmware als „FAILED“ mit 0300400C
    /// („Aufgabe abgebrochen“) oder 0500400E („Auftrag storniert“).</summary>
    public static string EndResult(PrinterStatus st) => st.Cancelled && st.Stage == "FAILED" ? "cancelled" : EndResult(st.Stage, st.PrintErrorCode);

    public static string EndResult(string stage, string? printErrorCode) => stage switch
    {
        "FINISH" => "finished",
        "FAILED" => printErrorCode is "0300400C" or "0500400E" ? "cancelled" : "failed",
        _ => "cancelled",
    };

    /// <summary>Beginn eines Drucks, der erst bei <paramref name="percent"/> % gesehen wird: die bisherige Zeit verhält sich
    /// zur Restzeit wie der Fortschritt zum Rest. Ohne brauchbare Angaben jetzt.</summary>
    public static DateTime EstimatedStart(DateTime now, int percent, int remainingMin)
    {
        if (percent <= 0 || percent >= 100 || remainingMin <= 0) return now;
        var elapsedMin = remainingMin * (double)percent / (100 - percent);
        return now.AddMinutes(-Math.Min(elapsedMin, 7 * 24 * 60));
    }

    /// <summary>„Abgebrochen“ nur geraten (Drucker meldet nach einer Lücke „bereit“ oder eine andere Datei):
    /// war die angekündigte Restzeit bis dahin um, gilt der Druck als fertig.</summary>
    /// <summary>
    /// Ende nach einer Lücke: Ergebnis und ob der gedruckte Anteil unbekannt ist (dann nachfragen statt buchen).
    /// Einen Stopp meldet der Drucker selbst (FAILED): der bleibt, wie er ist, nur der Anteil stammt nach einer Lücke von davor. Ein geratenes „abgebrochen“ wird zu
    /// „fertig“, wenn die Lücke bei uns lag oder der Drucker inzwischen eine andere Datei hat (nach einem fertigen Druck
    /// meldet er „fertig“ bis zum nächsten). Meldet er „bereit“, war er aus (Neustart): dann ist es offen. Ebenso offen: in der
    /// Vorbereitung angelegt (0 %) und seither lange nichts gesehen, denn der Druck kann gelaufen sein.
    /// </summary>
    /// War beides aus, gilt „fertig“ nur vorläufig (<see cref="EndUnseen"/>).
    public static (string Result, bool AskShare) AfterGap(string result, string stage, int? percent, Sighting? seen, bool gapOurs, DateTime now, bool otherFile = false)
    {
        // Der Fehlschlag einer anderen Datei sagt nichts über unseren Druck: dann entscheidet die Restzeit
        var stale = result != "finished" && LateEnd(now, seen);
        if (stage == "FAILED" && !otherFile) return (result, stale);
        var flipped = ResultAfterGap(result, seen, now, percent);
        if (flipped != result) return stage != "IDLE" ? (flipped, false) : gapOurs ? (flipped, !otherFile) : (result, true);
        if (result == "cancelled" && percent == 0 && seen == null) return (result, true);
        return (result, stale);
    }

    /// <summary>„Bereit“, die Restzeit ist um, und zu diesem Druck sagt der Drucker nichts mehr (er war aus): fertig geworden
    /// oder vom Stromausfall abgebrochen? Das weiß nur der Nutzer.</summary>
    public static bool EndUnseen(string result, string stage, Sighting? seen, DateTime now, bool otherFile, int? percent = null) =>
        !otherFile && stage == "IDLE" && ResultAfterGap(result, seen, now, percent) != result;

    /// <summary>Antwort auf „Wurde der Druck fertig?“: Ergebnis, Ende und Mengen danach richten.</summary>
    public static void AnswerEndIn(AppData d, PrintJob j, bool finished)
    {
        NotRunning(j);
        if (j.EndOpen != true) return;
        (j.EndOpen, j.Result) = (false, finished ? "finished" : "cancelled");
        var end = JobEnd(DateTime.TryParse(j.EndSeenAt, out var noticed) ? noticed : DateTime.Now, StoredSighting(j.SeenAt, j.SeenRemainingMin, j.SeenPaused), j.Result);
        SetEnd(j, end);
        if (finished)
        {
            (j.ErrorCode, j.ErrorText) = (null, null);
            CountPrinted(d, j);
        }
        // 0 %: zuletzt beim Aufheizen gesehen, er kann trotzdem gelaufen sein. Volle Mengen zum Anpassen
        else if (!j.Booked && j.Percent is > 0 and int pct) foreach (var f in j.Filaments) f.Grams = Math.Round(f.Grams * pct / 100.0, 2);
    }

    public void AnswerEnd(string jobId, bool finished)
    {
        string? path = null;
        _store.Write(d =>
        {
            var j = d.Jobs.FirstOrDefault(x => x.Id == jobId) ?? throw new InvalidOperationException("Druckauftrag nicht gefunden.");
            if (j.EndOpen == true) path = j.FilePath;
            AnswerEndIn(d, j, finished);
        });
        if (path != null) _ = Task.Run(() => TidyQueue(jobId, path, finished ? "finished" : "cancelled"));
    }

    private static void SetEnd(PrintJob j, DateTime end)
    {
        j.EndedAt = Now.Iso(end);
        if (DateTime.TryParse(j.StartedAt, out var started)) j.DurationSec = (int)Math.Max(0, Since(started, end).TotalSeconds - (j.OffSec ?? 0));
    }

    /// <summary>„3× gedruckt“ an der Datei.</summary>
    private static void CountPrinted(AppData d, PrintJob j)
    {
        if (j.FilePath == null) return;
        var n = d.FileNotes.FirstOrDefault(x => x.Path.Equals(j.FilePath, StringComparison.OrdinalIgnoreCase));
        if (n == null) d.FileNotes.Add(n = new FileNote { Path = j.FilePath });
        n.Printed++;
        n.LastPrinted = Now.Iso();
    }

    /// <summary>„Bereit“ nach einer Lücke: war die Restzeit um, ist der Druck fertig. Nicht, wenn er zuletzt pausiert war:
    /// in der Pause läuft die Restzeit nicht ab. Restzeit 0 heißt „unbekannt“, außer ganz am Schluss (End-Makro).</summary>
    public static string ResultAfterGap(string result, Sighting? seen, DateTime now, int? percent = null) =>
        result == "cancelled" && seen is { } s && now - s.At > TimeSpan.FromMinutes(10) && (s.RemainingMin > 0 || percent >= 95) && !s.Paused
            && s.At.AddMinutes(s.RemainingMin) <= now ? "finished" : result;

    /// <summary>Die laufende Meldung kommt mehr als 30 Minuten nach dem zuletzt angekündigten Ende: ein neuer Durchlauf.
    /// Ein Druck, der die ganze Lücke über pausiert war, wird damit geteilt (bekannte Grenze, wie bei der Pause sonst).</summary>
    /// Nur mit bekannter Restzeit und wenn der Fortschritt jetzt kleiner ist: ein fortgesetzter (pausierter oder länger
    /// laufender) Druck steht mindestens beim alten Wert, sonst würde er zweimal gebucht.
    public static bool OverdueRun(Sighting? seen, PrinterStatus st, DateTime? reportAt, int? runningPct) =>
        st.Stage == "RUNNING" && seen is { } s && s.RemainingMin > 0 && reportAt is { } at
        && runningPct is int old && st.Percent < old && s.At.AddMinutes(s.RemainingMin + 30) < at;

    /// <summary>Gilt die vom AMS gemeldete Restmenge? Nur wenn nach dem Druck nicht gebucht wird (sonst zählt der Verbrauch
    /// doppelt) und kein Druck läuft; „unbekannt“ (gerade neu verbunden) zählt wie ein laufender Druck.</summary>
    public static bool RfidApplies(Settings s, string stage) =>
        s.UseRfidRemain && s.UsageBooking == "off" && stage is not ("RUNNING" or "PREPARE" or "PAUSE" or "SLICING" or "UNKNOWN");

    /// <summary>Spät erkanntes Ende: die letzte Meldung ist älter als 10 Minuten (wie bei <see cref="JobEnd"/>).</summary>
    public static bool LateEnd(DateTime now, Sighting? seen) => seen is { } s && now - s.At > TimeSpan.FromMinutes(10);

    /// <summary>Ist auf dem Drucker seit der geplanten Startzeit ein Druck zu Ende gegangen? Dann war er zur Startzeit belegt
    /// und das Teil liegt vermutlich noch auf der Platte. <paramref name="lastEnds"/> zählt auch, wenn der Eintrag im Verlauf
    /// inzwischen gelöscht ist.</summary>
    public static bool BusyAtStart(IEnumerable<PrintJob> jobs, string printerId, DateTime at, IReadOnlyDictionary<string, string>? lastEnds = null) =>
        lastEnds != null && lastEnds.TryGetValue(printerId, out var last) && DateTime.TryParse(last, out var l) && l > at
        || jobs.Any(j => j.PrinterId == printerId && (DateTime.TryParse(j.EndedAt, out var e) && e > at || DateTime.TryParse(j.EndSeenAt, out var s) && s > at));

    /// <summary>Eingespielte Sicherung: geplante Drucke und das Wissen über beendete bleiben die von jetzt. Sonst startete ein
    /// inzwischen gelöschter Plan von selbst, oder einer auf das Teil, das seit der Sicherung auf der Platte liegt.</summary>
    public static void KeepPlans(AppData backup, AppData here)
    {
        Store.Repair(backup);
        // Leerer Bestand (Daten verloren, neuer PC): die Pläne der Sicherung zeigen, aber nicht von selbst starten
        if (here.Printers.Count == 0)
            foreach (var x in backup.Scheduled.Where(x => x.State != "failed"))
                (x.State, x.Error) = ("failed", Tr.Message("Aus einer Sicherung eingespielt. Bitte die Druckplatte prüfen und neu planen."));
        else backup.Scheduled = here.Scheduled;
        foreach (var (id, at) in here.LastEndAt)
            if (!DateTime.TryParse(backup.LastEndAt.GetValueOrDefault(id), out var old) || DateTime.TryParse(at, out var seen) && seen > old) backup.LastEndAt[id] = at;
        foreach (var (id, key) in here.EndsSeen) backup.EndsSeen[id] = key;
    }

    /// <summary>Druckerdaten geändert: Zuordnungen zu Plätzen, die es nicht mehr gibt, lösen. Sonst gälten die Spulen für immer
    /// als eingelegt.</summary>
    /// <param name="places">Plätze, die der Drucker mit den neuen Angaben hat (0 = gerade nicht bekannt).</param>
    public static void DropGonePlaces(AppData d, PrinterConfig before, PrinterConfig after, int places)
    {
        if (IsBambu(before) != IsBambu(after)) d.SlotLinks.RemoveAll(l => l.PrinterId == after.Id);
        // 0 heißt „automatisch“: wie viele es dann sind, sagt nur der Drucker
        else if (!IsBambu(after) && after.Slots < before.Slots && Math.Max(after.Slots, places) is > 0 and var left)
            d.SlotLinks.RemoveAll(l => l.PrinterId == after.Id && IsManual(l.Slot) && int.Parse(l.Slot[4..]) >= left);
    }

    /// <summary>Läuft noch der Druck, für den gefragt wurde? Die Rückfrage kann offen bleiben, bis schon der nächste druckt.</summary>
    public static void SameJob(string? asked, PrinterStatus now)
    {
        if (!string.IsNullOrEmpty(asked) && !string.IsNullOrEmpty(now.File) && !Library.StripExt(asked).Equals(Library.StripExt(now.File), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Inzwischen läuft ein anderer Druck. Bitte noch einmal ansehen.");
    }

    /// <summary>Der Drucker meldet „fertig“ oder „abgebrochen“ für eine Datei, die nicht sein letzter bekannter Druck ist: gedruckt,
    /// während die App nicht zusah (PC schlief, Start am Drucker oder per Handy). Sein Teil kann noch auf der Platte liegen.</summary>
    public static bool ForeignEnd(IReadOnlyList<PrintJob> jobs, IReadOnlyDictionary<string, string> endsSeen, PrinterStatus st)
    {
        if (st.Stage is not ("FINISH" or "FAILED") || string.IsNullOrWhiteSpace(st.File)) return false;
        // Schon verarbeitet (auch wenn der Eintrag inzwischen gelöscht ist)
        if (endsSeen.TryGetValue(st.Id, out var seen) && seen == EndKey(st)) return false;
        // Der zuletzt angelegte Druck dieses Druckers (die Liste wird nur angehängt; geschätzte Beginnzeiten taugen nicht zum Sortieren)
        PrintJob? last = null;
        for (var i = jobs.Count - 1; i >= 0 && last == null; i--)
            if (jobs[i].PrinterId == st.Id) last = jobs[i];
        // Noch nie ein Druck bekannt (neu eingerichtet): das gemeldete Ende ist meist alt, kein Eintrag mit heutigem Datum
        return last != null && !string.Equals(Library.StripExt(last.Name), Library.StripExt(st.File), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Eben ein Start geschickt (die Antwort kommt in Sekunden), oder ein geplanter Start derselben Datei wartet noch
    /// auf die Bestätigung am Drucker-Bildschirm. Eine alte Vormerkung für eine andere Datei sperrt nicht.</summary>
    private bool StartingNow(PrinterStatus st) =>
        _pending.TryGetValue(st.Id, out var pe)
        && (DateTime.Now - pe.At < TimeSpan.FromMinutes(2)
            || DateTime.Now - pe.At <= pe.Keep && string.Equals(Library.StripExt(pe.Name), Library.StripExt(st.File), StringComparison.OrdinalIgnoreCase));

    /// <summary>Fremdes Druckende prüfen und, sobald derselbe Stand 30 Sekunden lang gemeldet wurde, im Verlauf festhalten.
    /// Nicht während eines Starts (die Antwort darauf kann schon den neuen Namen bei altem Stand tragen).
    /// Liefert true, solange ein fremdes Ende noch geprüft wird (dann darf kein geplanter Druck starten). Aufruf unter _jobGate.</summary>
    private bool CheckForeign(PrinterStatus st)
    {
        if (StartingNow(st) || _starting.ContainsKey(st.Id) || !_store.Read(d => ForeignEnd(d.Jobs, d.EndsSeen, st)))
        {
            _endCandidate.TryRemove(st.Id, out _);
            return false;
        }
        var key = EndKey(st);
        if (!EndMatured(_endCandidate, st.Id, key, DateTime.Now)) return true;
        var now = Now.Iso();
        var result = EndResult(st);
        _store.Write(d =>
        {
            if (!ForeignEnd(d.Jobs, d.EndsSeen, st)) return;
            d.EndsSeen[st.Id] = key;
            d.LastEndAt[st.Id] = now;
            d.Jobs.Add(new PrintJob
            {
                Name = st.File, PrinterId = st.Id, StartedAt = now, EndedAt = now, EndSeenAt = now,
                Result = result, Percent = st.Percent, Booked = true,
                Note = Tr.T("Gedruckt, während die App nicht zusah. Dauer und Verbrauch sind unbekannt.", "Printed while the app was not watching. Duration and usage are unknown."),
            });
            Data.Maintenance.TrimJobs(d, 3000);
        });
        _endCandidate.TryRemove(st.Id, out _);
        return false;
    }

    /// <summary>Derselbe Stand (Schlüssel) seit mindestens 30 Sekunden gemeldet; ein anderer Schlüssel beginnt von vorn.</summary>
    public static bool EndMatured(ConcurrentDictionary<string, (string Key, DateTime At)> cand, string printerId, string key, DateTime now)
    {
        var c = cand.AddOrUpdate(printerId, _ => (key, now), (_, old) => old.Key == key ? old : (key, now));
        return now - c.At >= TimeSpan.FromSeconds(30);
    }

    /// <summary>Ein geplanter Druck darf nur starten, wenn der Drucker bereit ist, kein fremdes Druckende mehr geprüft wird
    /// (sonst druckt er auf dessen Teil) und kein anderer Start auf die Bestätigung am Drucker wartet.</summary>
    public static bool FreeForPlan(bool ready, bool foreignPending, bool startingNow) => ready && !foreignPending && !startingNow;

    public static string EndKey(PrinterStatus st) => $"{st.Stage}|{Library.StripExt(st.File)}";

    /// <summary>Derselbe Dateiname, aber ein neuer Durchlauf: Fortschritt um mehr als 20 Punkte gesunken.</summary>
    public static bool NewRunOfSameFile(int? storedPercent, PrinterStatus st) =>
        st.Stage == "RUNNING" && storedPercent is int old && old >= 20 && st.Percent + 20 < old;

    /// <summary>Ungewollt beendete automatische Aufnahme (WLAN-Aussetzer, geänderte Druckerdaten) wieder aufnehmen:
    /// still, als nächster Teil, höchstens alle 2 Minuten und bis Teil 5.</summary>
    private void RearmRecording(PrinterStatus st, string jobId)
    {
        if (st.Stage != "RUNNING" || _recs.ContainsKey(st.Id) || !_recLost.TryGetValue(jobId, out var lost)) return;
        if (DateTime.Now - lost.Tried < TimeSpan.FromMinutes(2)) return;
        if (lost.Part > 5 || !_store.Read(d => d.Settings.RecordVideo)) { _recLost.TryRemove(jobId, out _); return; }
        _recLost[jobId] = (lost.Part, DateTime.Now);
        var printerId = st.Id;
        Task.Run(() =>
        {
            try
            {
                StartRecording(printerId, jobId, false, lost.Part);
                if (StopIfJobOver(printerId, jobId)) return;
                _recLost.TryRemove(jobId, out _);
                // Nach einem leeren Teil steht noch nicht fest, ob die Kamera wieder liefert: dann still
                if (!_recEmpty.ContainsKey(jobId)) Notify?.Invoke("toast", new { kind = "info", text = Tr.T("Videoaufnahme läuft wieder", "Video recording resumed") });
            }
            catch (Exception ex) { Log.Info("Aufnahme", $"Wiederaufnahme: {ex.Message}"); }
        });
    }

    /// <summary>„Teil kann runter“: einmal melden, sobald das Bett nach einem fertigen Druck unter die Grenze fällt.</summary>
    private void WatchCooling(PrinterLink p, PrinterStatus st, bool printing)
    {
        if (!_coolWatch.TryGetValue(st.Id, out var w)) return;
        var s = _store.Read(d => d.Settings);
        if (printing || !s.CoolNotify || DateTime.Now - w.Since > TimeSpan.FromHours(4)) { _coolWatch.TryRemove(st.Id, out _); return; }
        if (st.Bed is not double bed || bed > s.CoolTemp) return;
        if (!_coolWatch.TryRemove(st.Id, out _)) return;
        var name = Library.StripExt(w.Name);
        Notify?.Invoke("printer.cooled", new { id = st.Id, printer = st.Name, name, temp = Math.Round(bed) });
        PushRequest?.Invoke("cooled", Tr.T("Teil kann runter", "Part can come off"), Tr.T($"{name} auf {st.Name}: Druckbett hat {Math.Round(bed)} °C", $"{name} on {st.Name}: bed is at {Math.Round(bed)} °C"), "ok", null);
        if (s.CoolLightOff && st.Light == true && st.Caps.Light) _ = p.SetLight(false).ContinueWith(t => Log.Error("Licht", t.Exception!), TaskContinuationOptions.OnlyOnFaulted);
    }

    /// <summary>Nach einem Stromausfall meldet der Drucker erst „bereit“, dann druckt er dieselbe Datei beim alten Stand weiter:
    /// das ist noch derselbe Druck (auch ein nach der Restzeit nur vermutetes „fertig“). Ein echtes Ende (fertig, gestoppt, Fehler)
    /// steht in EndsSeen, da beginnt immer ein neuer.</summary>
    public static PrintJob? Interrupted(AppData d, PrinterStatus st, DateTime now)
    {
        if (st.Stage is not ("RUNNING" or "PAUSE" or "PREPARE") || d.EndsSeen.ContainsKey(st.Id)) return null;
        // Der Nutzer hat gesagt, dass er fertig wurde: dieselbe Datei ist ein neuer Druck
        if (d.Jobs.LastOrDefault(j => j.PrinterId == st.Id) is not { Result: "cancelled" or "finished", Percent: > 0 } j || j is { Result: "finished", EndOpen: false } || st.Percent < j.Percent || OtherFile(j.Name, st)) return null;
        if (j.FromPrinter || !DateTime.TryParse(j.EndSeenAt, out var end) || Since(end, now) >= TimeSpan.FromHours(24)) return null;
        // Erst viel weiter wieder gesehen (PC schlief) und nach dem Fortschritt erst nach dem alten Ende begonnen: neu gestartet
        return st.Percent > j.Percent + 5 && EstimatedStart(now, st.Percent, st.RemainingMin) > end ? null : j;
    }

    /// <summary>Was für diesen Druck gezählt und gebucht wurde, zurücknehmen.</summary>
    private static void Unbook(AppData d, PrintJob j)
    {
        if (j.Result == "finished" && j.EndOpen != true && d.FileNotes.FirstOrDefault(n => n.Path.Equals(j.FilePath, StringComparison.OrdinalIgnoreCase)) is { Printed: > 0 } note) note.Printed--;
        foreach (var id in d.Usage.Where(u => u.Kind == "print" && u.JobId == j.Id).Select(u => u.Id).ToList()) Inventory.DeleteUsageIn(d, id, true);
        j.Booked = false;
    }

    /// <summary>Einen zu früh beendeten Druck wieder öffnen; was schon für ihn gebucht war, kommt zurück auf die Spule.</summary>
    public static void Reopen(AppData d, PrintJob j, DateTime now, int percent)
    {
        // Die Zeit ohne Strom ist keine Druckzeit. Ein nur vermutetes „fertig“ liegt nach dem Ausfall: dann zählt die letzte Meldung,
        // außer der Drucker hat seither weitergedruckt
        var from = j.Result == "finished" && percent <= j.Percent + 1 ? j.SeenAt ?? j.EndedAt : j.EndedAt;
        if (DateTime.TryParse(from, out var stopped)) j.OffSec = (j.OffSec ?? 0) + (int)Math.Max(0, Since(stopped, now).TotalSeconds);
        Unbook(d, j);
        (j.Result, j.EndedAt, j.EndSeenAt, j.DurationSec, j.ErrorCode, j.ErrorText) = ("running", null, null, null, null, null);
        // Ein Spulenwechsel davor bleibt vermerkt: am Ende wird nachgefragt
        (j.UsageUnknown, j.FileFetched, j.EndOpen, j.EndLate) = (false, false, null, null);
        // Die Mengen sind auf den gedruckten Anteil gekürzt: neu aus der Datei lesen
        j.Filaments.Clear();
    }

    /// <summary>Liegt in einem schon benutzten Fach jetzt eine andere Spule? Gleich am Druck merken, _usedSlots übersteht keinen Neustart.</summary>
    private bool SwappedWhileOff(PrintJob job) => _usedSlots.TryGetValue(job.Id, out var used) && SwitchedSpools(used.Keys, job.Filaments.Where(f => !f.Guessed));

    // Fortgesetzte Drucke, bei denen schon vor dem Ausfall die Spule gewechselt wurde
    private readonly ConcurrentDictionary<string, byte> _switchedBefore = new();

    /// <param name="found">Ergebnis von <see cref="FindPrintFile"/>. Nur diese Datei wird hier gelesen: eine andere könnte auf
    /// einem NAS liegen, das nicht antwortet. Ohne sie holt FetchJobFile die Mengen vom Drucker</param>
    private string? Continue(PrinterLink p, PrinterStatus st, string? found)
    {
        if (StartingNow(st) || _store.Read(d => Interrupted(d, st, DateTime.Now) != null) == false) return null;
        PrintJob? job = null;
        List<JobFilament> before = [];
        _store.Write(d =>
        {
            if (Interrupted(d, st, DateTime.Now) is not { } j) return;
            before = j.Filaments.ToList();
            Reopen(d, j, DateTime.Now, st.Percent);
            job = System.Text.Json.JsonSerializer.Deserialize<PrintJob>(System.Text.Json.JsonSerializer.Serialize(j, Store.Json), Store.Json);
        });
        if (job == null) return null;
        // Womit bis zum Ausfall gedruckt wurde: liegt danach eine andere Spule im Fach, fällt es am Ende auf, auch wenn die
        // Verbrauchsliste erst später vom Drucker kommt
        foreach (var f in before.Where(f => f.Slot != null && f.SpoolId != null && !f.Guessed && f.Grams > 0))
            _usedSlots.GetOrAdd(job.Id, _ => new()).TryAdd((f.Slot!, f.SpoolId), 0);
        if (job.SpoolSwitched) _switchedBefore[job.Id] = 0;
        if (job.FilePath != null && IsFile(job.FilePath, found)) FillFilaments(job, job.FilePath, st, st.Mapping);
        _store.Write(d => { if (d.Jobs.FirstOrDefault(x => x.Id == job.Id) is { } j) { j.Filaments = job.Filaments; j.SpoolSwitched |= SwappedWhileOff(job); } });
        Notify?.Invoke("job.updated", new { id = job.Id });
        if (NeedsPrinterFile(job)) FetchJobFile(p.Config, job.Id, job.Name, st);
        Resume(p, st, job.Id);
        return job.Id;
    }

    // Letzte Meldung eines Drucks, der erst angelegt wird, wenn die Suche nach seiner Datei fertig ist
    private readonly ConcurrentDictionary<string, (PrinterStatus Status, DateTime At)> _waiting = new();
    private readonly SlowLookup _fileLookup = new(TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(60));

    /// <summary>Die Datei zum gemeldeten Druck, samt Inhalt und Vorschaubild vorab gelesen (danach kommen beide aus dem Zwischenspeicher).</summary>
    private static bool IsFile(string path, string? found) => path.Equals(found, StringComparison.OrdinalIgnoreCase);

    private string? FindPrintFile(PrinterStatus st)
    {
        var file = st.File;
        var path = _pending.TryGetValue(st.Id, out var pe) && string.Equals(Library.StripExt(pe.Name), Library.StripExt(file), StringComparison.OrdinalIgnoreCase)
            ? pe.LocalPath
            // Fortgesetzter oder geplanter Druck: genau seine Datei
            : _store.Read(d => Interrupted(d, st, DateTime.Now)?.FilePath
                ?? d.Scheduled.FirstOrDefault(x => x.State == "started" && Confirmable(x, st.Id, DateTime.Now) && SameName(file, x.Path))?.Path) is { } known && File.Exists(known)
                ? known : _lib.FindByName(file);
        if (path == null || !File.Exists(path)) return null;
        try { _lib.InfoFor(path); _lib.ThumbUrlFor(path); }
        catch (Exception ex)
        {
            // Nur gerade gesperrt: sie gehört trotzdem zum Druck. Das NAS ist weg: gilt als nicht gefunden
            Log.Info("Suche", ex.Message);
            if (!File.Exists(path)) return null;
        }
        return path;
    }

    /// <param name="found">Ergebnis von <see cref="FindPrintFile"/></param>
    /// <param name="at">Zeitpunkt der Meldung, wenn sie nicht von eben ist</param>
    private string StartJob(PrinterLink p, PrinterStatus st, string? found, DateTime? at = null)
    {
        _pending.TryGetValue(st.Id, out var pend);
        // Ein Start aus der App beginnt binnen Minuten; ältere Vormerkungen gehören zu einem Start, der nie kam
        if (pend != null && DateTime.Now - pend.At > pend.Keep) { _pending.TryRemove(new(st.Id, pend)); pend = null; }
        // Anderer Name (bei Teilmeldungen steht oft noch der vorige drin): die Vormerkung bleibt für den richtigen Druck
        if (pend != null && !string.Equals(Library.StripExt(pend.Name), Library.StripExt(st.File), StringComparison.OrdinalIgnoreCase)) pend = null;
        // Keine Vormerkung (Programm neu gestartet, Vormerkung abgelaufen), aber ein geschickter Plan mit dieser Datei:
        // dessen Platte und Fächer gelten, nicht geratene
        // Nur „geschickt“, nicht schon gescheitert (dann ist es eher ein Handstart derselben Datei), und dieselbe Platte
        var gm = Regex.Match(st.GcodeFile ?? "", @"plate_(\d+)\.gcode", RegexOptions.IgnoreCase);
        int? reportedPlate = gm.Success ? int.Parse(gm.Groups[1].Value) : null;
        var fromPlan = false;
        // Lange Vormerkung (geplanter Druck, Bestätigung am Bildschirm): nur, wenn der Plan noch besteht und die Platte passt,
        // sonst ist es ein späterer Handstart derselben Datei mit eigener Platte und eigenen Fächern
        if (pend != null && DateTime.Now - pend.At > TimeSpan.FromMinutes(15))
        {
            var p0 = pend;
            if ((reportedPlate == null || reportedPlate == p0.Plate)
                && _store.Read(d => d.Scheduled.Any(x => Confirmable(x, st.Id, DateTime.Now) && x.Path.Equals(p0.LocalPath, StringComparison.OrdinalIgnoreCase))))
                fromPlan = true;
            else { _pending.TryRemove(new(st.Id, p0)); pend = null; }
        }
        if (pend == null && _store.Read(d => d.Scheduled.FirstOrDefault(x => x.State == "started" && Confirmable(x, st.Id, DateTime.Now)
                && SameName(st.File, x.Path) && (reportedPlate == null || reportedPlate == x.Plate))) is { } plan)
        {
            pend = new PendingStart { Name = st.File, LocalPath = plan.Path, Plate = plan.Plate, Slots = plan.Slots };
            fromPlan = true;
        }
        if (pend != null)
        {
            _pending.TryRemove(new(st.Id, pend));
            ConfirmScheduled(st.Id, pend.LocalPath, st.Name);
        }

        var plate = 1;
        var m = Regex.Match(st.GcodeFile ?? "", @"plate_(\d+)\.gcode", RegexOptions.IgnoreCase);
        if (m.Success) plate = int.Parse(m.Groups[1].Value);
        if (pend != null) plate = pend.Plate;

        var local = pend?.LocalPath ?? found;
        var job = new PrintJob
        {
            Name = st.File,
            FilePath = local,
            PrinterId = st.Id,
            // Erst mitten im Druck gesehen (Programm war zu, PC schlief): Beginn aus Fortschritt und Restzeit
            StartedAt = Now.Iso((pend == null || fromPlan) && st.Stage is "RUNNING" or "PAUSE" ? EstimatedStart(at ?? DateTime.Now, st.Percent, st.RemainingMin) : at),
            Plate = plate,
            // In der Vorbereitung angelegt: noch nichts gedruckt (Abbruch beim Aufheizen bucht 0 g, ohne Nachfrage).
            // Der Wert, den der Drucker dort meldet, stammt oft noch vom vorigen Druck.
            Percent = st.Stage is "PREPARE" or "SLICING" ? 0 : null,
            Thumb = local != null && IsFile(local, found) ? _lib.ThumbUrlFor(local) : null,
            StartedByApp = pend != null,
            StartSlots = pend?.Slots.ToList(),
        };
        if (st.Stage is "PREPARE" or "SLICING" || st.Percent <= 1) _fromStart[job.Id] = 0;
        if (local != null && IsFile(local, found)) FillFilaments(job, local, st, st.Mapping);
        _store.Write(d =>
        {
            job.Nozzles = Failures.NozzlesIn(d, st.Id);
            d.Jobs.Add(job);
            // Ein neuer Druck macht das alte Ende gegenstandslos: dieselbe Datei später vom Handy ist wieder ein neues Ende
            d.EndsSeen.Remove(st.Id);
            Data.Maintenance.TrimJobs(d, 3000);
        });
        Notify?.Invoke("job.started", new { id = job.Id, name = job.Name, printer = st.Name });
        PushRequest?.Invoke("started", Tr.T("Druck gestartet", "Print started"), Tr.T($"{Library.StripExt(job.Name)} auf {st.Name}", $"{Library.StripExt(job.Name)} on {st.Name}"), "info", null);

        // Druck wurde z. B. aus Bambu Studio gestartet: die 3MF vom Drucker ist die gedruckte. Eine gleichnamige lokale
        // kann ungeslict oder älter sein; sie gibt nur vorläufige Werte, bis die vom Drucker da ist.
        // Auch beim eigenen Start, wenn die lokale Datei nicht lesbar war (NAS weg, verschoben).
        if (NeedsPrinterFile(job)) FetchJobFile(p.Config, job.Id, job.Name, st);
        if (IsBambu(p.Config) && _store.Read(d => d.Settings.FetchTimelapse)) _ = RememberTimelapses(p.Config, job.Id);
        if (_store.Read(d => d.Settings.RecordVideo)) AutoRecord(st.Id, job.Id);
        return job.Id;
    }

    /// <summary>Nur dort legt der Drucker selbst Zeitraffer und gedruckte 3MF ab.</summary>
    public static bool IsBambu(PrinterConfig cfg) => cfg.Kind is "" or "bambu";

    /// <summary>Automatische Aufnahme für einen Druck. Eine noch laufende automatische (Nachlauf des vorigen Drucks)
    /// endet zuerst; eine von Hand gestartete bleibt unangetastet.</summary>
    private void AutoRecord(string printerId, string jobId) => Task.Run(() =>
    {
        try
        {
            if (_recs.TryGetValue(printerId, out var old))
            {
                if (old.Manual || old.JobId == jobId) return;
                StopRecording(printerId, old.JobId);
            }
            StartRecording(printerId, jobId, false);
            StopIfJobOver(printerId, jobId);
        }
        catch (Exception ex)
        {
            Notify?.Invoke("toast", new { kind = "error", text = Tr.T("Videoaufnahme: ", "Video recording: ") + Tr.Message(ex.Message) });
            // NAS schläft noch, Ordner gesperrt: alle 2 Minuten erneut versuchen, solange der Druck läuft.
            // Nicht bei Fehlern, die bleiben (Kamera aus, kein ffmpeg): die kämen sonst den ganzen Druck lang
            if (ex is IOException or UnauthorizedAccessException && _store.Read(d => d.Jobs.Any(j => j.Id == jobId && j.Result == "running")))
                _recLost.TryAdd(jobId, (1, DateTime.Now));
        }
    });

    private void Resume(PrinterLink p, PrinterStatus st, string jobId)
    {
        var s = _store.Read(d => d.Settings);
        var stopped = _store.Read(d => d.Jobs.FirstOrDefault(j => j.Id == jobId)?.RecordStopped == true);
        if (s.RecordVideo && !stopped && !_recs.ContainsKey(st.Id)) AutoRecord(st.Id, jobId);
        if (IsBambu(p.Config) && s.FetchTimelapse && !_timelapseBefore.ContainsKey(jobId)) _ = RememberTimelapses(p.Config, jobId);
    }

    /// <summary>Während des Drucks: „fast fertig“ und Foto nach der ersten Schicht, je einmal.</summary>
    private void Progress(PrinterStatus st, string jobId)
    {
        if (st.Stage != "RUNNING") return;
        var s = _store.Read(d => d.Settings);
        var name = Library.StripExt(st.File);
        var (almostDone, firstDone) = _store.Read(d => d.Jobs.FirstOrDefault(j => j.Id == jobId) is { } j ? (j.AlmostSent, j.FirstLayerSent) : (true, true));
        if (s.AlmostDoneMinutes > 0 && st.RemainingMin > 0 && st.RemainingMin <= s.AlmostDoneMinutes && st.Percent >= 50
            && !almostDone && _almostSent.TryAdd(jobId, 0))
        {
            _store.Write(d => { if (d.Jobs.FirstOrDefault(j => j.Id == jobId) is { } j) j.AlmostSent = true; });
            Notify?.Invoke("job.almost", new { id = jobId, name, printer = st.Name, minutes = st.RemainingMin });
            PushRequest?.Invoke("almost", Tr.T("Druck fast fertig", "Print almost done"), Tr.T($"{name} auf {st.Name}: noch {st.RemainingMin} min", $"{name} on {st.Name}: {st.RemainingMin} min left"), "info", null);
        }
        // Nur kurz nach der ersten Schicht: nach einem Neustart mitten im Druck kein Foto von Schicht 300
        if (st.Layer is >= 2 and <= 5 && !firstDone && (s.FirstLayerPhoto || Util.Push.Wants(s, "firstlayer", DateTime.Now)) && _firstLayerSent.TryAdd(jobId, 0))
        {
            _store.Write(d => { if (d.Jobs.FirstOrDefault(j => j.Id == jobId) is { } j) j.FirstLayerSent = true; });
            _ = FirstLayer(st.Id, st.Name, jobId, name, s.FirstLayerPhoto);
        }
    }

    private async Task FirstLayer(string printerId, string printer, string jobId, string name, bool keep)
    {
        // nicht im Empfangs-Thread des Druckers arbeiten (ffmpeg suchen, Foto holen)
        await Task.Yield();
        try
        {
            var photo = await Snapshot(printerId);
            if (photo != null && keep)
            {
                await File.WriteAllBytesAsync(PhotoPath(jobId, true), photo);
                _store.Write(d => { if (d.Jobs.FirstOrDefault(j => j.Id == jobId) is { } j) j.FirstLayerPhoto = true; });
                Notify?.Invoke("job.updated", new { id = jobId });
            }
            PushRequest?.Invoke("firstlayer", Tr.T("Erste Schicht fertig", "First layer done"), Tr.T($"{name} auf {printer}", $"{name} on {printer}") + (photo == null ? Tr.T(" (kein Kamerabild)", " (no camera image)") : ""), "info",
                WantsPhotoFor("firstlayer") ? photo : null);
        }
        catch (Exception ex) { Log.Error("Foto", ex); }
    }

    public static string PhotoPath(string jobId, bool firstLayer = false) =>
        Path.Combine(AppPaths.Photos, firstLayer ? $"{jobId}-first.jpg" : $"{jobId}.jpg");

    /// <summary>Ein Kamerabild: aus der laufenden Liveansicht oder eigens geholt. null, wenn es keins gibt.</summary>
    public async Task<byte[]?> Snapshot(string printerId)
    {
        if (!_printers.TryGetValue(printerId, out var p) || p.Link != "online") return null;
        if (_cams.TryGetValue(printerId, out var live) && live.Latest != null && DateTime.UtcNow - live.LatestAt < TimeSpan.FromSeconds(3))
            return live.Latest;
        if (_recs.TryGetValue(printerId, out var rec) && rec.Stream.Latest != null && DateTime.UtcNow - rec.Stream.LatestAt < TimeSpan.FromSeconds(3))
            return rec.Stream.Latest;
        var kind = p.CameraKind;
        if (kind == "none") return null;
        string? ff = null;
        if (kind == "rtsp")
        {
            ff = ResolveFfmpeg();
            if (ff == null) return null;
        }
        return await CameraStream.SnapshotAsync(p.OpenCamera(ff), TimeSpan.FromSeconds(20));
    }

    private void FillFilaments(PrintJob job, string local, PrinterStatus st, List<string?> mapping)
    {
        try
        {
            var info = _lib.InfoFor(local);
            var plate = info.Plates.FirstOrDefault(x => x.Index == job.Plate) ?? info.Plates.FirstOrDefault(x => x.Sliced);
            if (plate == null) return;
            AddFilaments(job, plate.Filaments, st, mapping);
        }
        catch (Exception ex) { Log.Error("Job", ex); }
    }

    private void AddFilaments(PrintJob job, List<FilamentUse> filaments, PrinterStatus st, List<string?> mapping)
    {
        var trays = st.Ams.SelectMany(a => a.Trays).Concat(st.External).Where(t => !t.Empty).ToList();
        var used = new HashSet<string>();
        foreach (var f in filaments.Where(f => f.Grams > 0 || f.Meters > 0 && st.Kind != "bambu" || filaments.Count == 1))
        {
            var jf = new JobFilament { Index = f.Id, Type = f.Type, Color = f.Color, Grams = Math.Round(f.Grams, 2) };
            string? slot = null;
            // Beim eigenen Start gelten die gewählten Fächer, auch wenn die Datei erst später vom Drucker kommt
            if (job.StartSlots is { } chosen && f.Id - 1 >= 0 && f.Id - 1 < chosen.Count) slot = chosen[f.Id - 1];
            // Fremd gestartet: das Fach, das der Drucker meldet (der alte Wert eines vorigen Drucks fällt am Material auf), sonst raten
            if (slot == null && mapping.ElementAtOrDefault(f.Id - 1) is { } mapped && trays.Any(t => t.Slot == mapped && SameType(t.Type, f.Type))) slot = mapped;
            if (slot == null)
            {
                slot = BestTray(trays, f, used)?.Slot;
                // Der Drucker hat nur einen Platz und das Material passt: da gibt es nichts zu raten, egal welche Nummer das Filament
                // in der Datei hat. Alle Plätze zählen, auch leere: bei einer MMU mit einer Spule kann es ein anderer gewesen sein
                jf.Guessed = slot != null && !(st.Ams.Count == 0 && st.External is [{ Manual: true } only] && SameType(only.Type, f.Type));
            }
            if (slot != null)
            {
                used.Add(slot);
                jf.Slot = slot;
                var link = _store.Read(d => d.SlotLinks.FirstOrDefault(l => l.PrinterId == st.Id && l.Slot == slot)?.SpoolId);
                jf.SpoolId = link ?? trays.FirstOrDefault(t => t.Slot == slot)?.SpoolId;
            }
            // Manche Slicer (Cura) nennen nur die Länge: das Gewicht folgt aus der Spule im Fach
            if (jf.Grams <= 0 && f.Meters > 0) jf.Grams = _store.Read(d => GramsOf(f.Meters, d.Spools.FirstOrDefault(x => x.Id == jf.SpoolId), f.Type));
            job.Filaments.Add(jf);
        }
    }

    /// <summary>Gewicht einer Filamentlänge. Ohne bekannte Spule mit 1,75 mm und der Dichte des Materials, sonst der von PLA.</summary>
    public static double GramsOf(double meters, Spool? spool, string type)
    {
        var density = spool?.Density is > 0 and var own ? own : (Catalog.Find(spool?.Material ?? type) ?? Catalog.Find(type))?.Density ?? 1.24;
        var radius = (spool?.Diameter is > 0 and var d ? d : 1.75) / 20;   // cm
        return Math.Round(meters * 100 * Math.PI * radius * radius * density, 2);
    }

    /// <summary>Passendes Fach für ein Projektfilament: gleicher Typ, ähnlichste Farbe.</summary>
    public static TrayState? BestTray(List<TrayState> trays, FilamentUse f, HashSet<string> used)
    {
        return trays
            .Where(t => !used.Contains(t.Slot))
            // Stützmaterial („PLA-S“) nur dann in normales PLA, wenn keins eingelegt ist, und umgekehrt
            .Select(t => (t, score: (SameType(t.Type, f.Type) ? 0 : 1000) + (IsSupport(t.Type) == IsSupport(f.Type) ? 0 : 200) + Catalog.ColorDistance(t.Color, f.Color)))
            .Where(x => x.score < 1000 + 60)
            .OrderBy(x => x.score)
            .Select(x => x.t)
            .FirstOrDefault();
    }

    /// <summary>Gleiches Material? „PLA Matte“ und „PLA-S“ passen zu „PLA“, „PLA-CF“ nicht (Fasern), „PETG“ nicht zu „PET“.</summary>
    public static bool SameType(string a, string b)
    {
        static string N(string s) => s.ToUpperInvariant().Replace("-", "").Replace(" ", "");
        var x = N(a); var y = N(b);
        if (x.Length == 0 || y.Length == 0) return true;
        var fx = Catalog.FamilyOf(a); var fy = Catalog.FamilyOf(b);
        if (fx != null && fy != null) return fx == fy && Fibre(x[fx.Length..]) == Fibre(y[fy.Length..]);
        return x == y || x.StartsWith(y, StringComparison.Ordinal) || y.StartsWith(x, StringComparison.Ordinal);
    }

    /// <summary>Kohle- und Glasfaser sind verschiedene Materialien.</summary>
    private static string? Fibre(string rest) =>
        new[] { "CF", "GF" }.FirstOrDefault(f => rest.StartsWith(f, StringComparison.Ordinal) || rest.EndsWith(f, StringComparison.Ordinal));

    private static bool IsSupport(string type) => type.TrimEnd().EndsWith("-S", StringComparison.OrdinalIgnoreCase);

    /// <summary>Fehlt dem Druck noch die Verbrauchsliste aus der wirklich gedruckten Datei?</summary>
    public static bool NeedsPrinterFile(PrintJob j) =>
        !j.FileFetched && !j.Booked && (!j.StartedByApp || !j.Filaments.Any(f => f.Grams > 0));

    /// <summary>Beendet, aber ohne Verbrauchsliste? Vor dem ersten Prozent abgebrochen zählt nicht, da wurde nichts gedruckt.</summary>
    /// <param name="shareUnknown">Nach einer Lücke: der Druck kann trotz 0 % gelaufen sein.</param>
    public static bool UsageMissing(PrintJob j, bool shareUnknown = false) =>
        j.Result != "running" && !j.Booked && j.Filaments.Count == 0 && (shareUnknown || j.Result == "finished" || j.Percent > 0);

    /// <summary>Wieder versuchen (WLAN weg, Programm neu gestartet)? Alle 5 Minuten, höchstens 5 Versuche je Druck.</summary>
    public static bool FetchDue(int count, DateTime lastTry, DateTime now) => count < 5 && now - lastTry >= TimeSpan.FromMinutes(5);

    /// <summary>Während des Drucks: die Datei vom Drucker noch einmal holen, solange sie fehlt.</summary>
    private void RetryJobFile(PrinterLink p, PrinterStatus st, string jobId)
    {
        if (st.Stage != "RUNNING") return;
        var (count, at) = _fetchTries.GetValueOrDefault(jobId, (0, DateTime.MinValue));
        if (!FetchDue(count, at, DateTime.Now)) return;
        if (_store.Read(d => d.Jobs.FirstOrDefault(j => j.Id == jobId) is { } j && NeedsPrinterFile(j)))
            FetchJobFile(p.Config, jobId, st.File, st);
        else _fetchTries[jobId] = (int.MaxValue, DateTime.Now);
    }

    /// <param name="shareUnknown">Abgebrochen, aber wie viel gedruckt wurde, ist offen: volle Menge vorschlagen statt 0 g.</param>
    private void FetchJobFile(PrinterConfig cfg, string jobId, string file, PrinterStatus st, bool shareUnknown = false)
    {
        if (!_fetching.TryAdd(jobId, 0)) return;
        // Nur während des Drucks zählen: nach dem Ende gibt es keinen weiteren Versuch, der Eintrag bliebe liegen
        if (_store.Read(d => d.Jobs.Any(j => j.Id == jobId && j.Result == "running")))
            _fetchTries[jobId] = (_fetchTries.GetValueOrDefault(jobId).Count + 1, DateTime.Now);
        Task.Run(async () =>
        {
            try { if (!_noUsage.ContainsKey(jobId)) await FetchJobFileFromPrinter(cfg, jobId, file, st, shareUnknown); }
            catch (Exception ex) { Log.Info("Job", $"{file}: {ex.Message}"); }
            finally
            {
                // Nicht mitten im Druckende: das kann eben einen neuen Abruf starten, der sie noch braucht
                lock (_jobGate)
                {
                    _fetching.TryRemove(jobId, out _);
                    if (!_store.Read(d => d.Jobs.Any(j => j.Id == jobId && j.Result == "running"))) ForgetSlots(jobId);
                }
            }
            // Druck vorbei, die Datei war nicht zu bekommen, es gibt nur vorläufige Mengen: nachfragen
            if (_store.Read(d => d.Settings.UsageBooking != "off" && d.Jobs.FirstOrDefault(j => j.Id == jobId) is { Booked: false, Result: not "running" } j && Provisional(j)))
            {
                Notify?.Invoke("job.review", new { id = jobId });
                return;
            }
            // Druck vorbei und die Datei war nicht zu bekommen: den Verbrauch von Hand eintragen lassen
            if (!_store.Read(d => d.Settings.UsageBooking != "off" && d.Jobs.FirstOrDefault(j => j.Id == jobId) is { } j && UsageMissing(j, shareUnknown))) return;
            // Merken: ist gerade ein anderes Buchungsfenster offen, wartet der Druck auf der Startseite
            _store.Write(d => { if (d.Jobs.FirstOrDefault(j => j.Id == jobId) is { } j) j.UsageUnknown = true; });
            Notify?.Invoke("job.review", new { id = jobId });
        });
    }

    /// <summary>Die spät geholten Mengen auf den gedruckten Anteil kürzen? Nicht, solange er unbekannt ist: dann bleiben die vollen
    /// stehen und es wird nachgefragt (0 % hieße still nichts verbraucht). Ist noch offen, ob der Druck fertig wurde, kürzt erst die Antwort.</summary>
    public static bool CutToPrinted(PrintJob j, bool shareUnknown) => j.Result is not ("running" or "finished")
        && j.EndOpen switch { true => false, false => j.Percent > 0, null => !shareUnknown };

    private async Task FetchJobFileFromPrinter(PrinterConfig cfg, string jobId, string file, PrinterStatus st, bool shareUnknown)
    {
        if (!IsBambu(cfg))
        {
            // Die anderen nennen den Verbrauch selbst oder geben genau die gedruckte Datei heraus
            var path = _printerPath.GetValueOrDefault(jobId) ?? (Library.StripExt(st.File).Equals(Library.StripExt(file), StringComparison.OrdinalIgnoreCase) ? st.GcodeFile : null);
            if (string.IsNullOrEmpty(path)) return;
            if (_printers.TryGetValue(cfg.Id, out var link) && await link.Details(path) is { } info && _store.Snapshot(d => d.Jobs.FirstOrDefault(j => j.Id == jobId)) is { Booked: false } known)
            {
                if (info.Filaments.Count == 0) { _noUsage[jobId] = 0; return; }
                known.Filaments.Clear();
                AddFilaments(known, info.Filaments, st, _mapping.GetValueOrDefault(jobId) ?? st.Mapping);
                if (known.Filaments.Any(f => f.Grams > 0)) SaveFetched(known, info.Thumb, shareUnknown);
            }
            return;
        }
        var dir = Directory.CreateDirectory(Path.Combine(AppPaths.Local, "vom-drucker")).FullName;
        foreach (var remote in await PrinterFileCandidates(cfg, file))
        {
            var local = Path.Combine(dir, jobId + "-" + Path.GetFileName(remote));
            try
            {
                await PrinterStorage.Download(cfg, remote, local);
                if (!File.Exists(local) || new FileInfo(local).Length == 0) continue;
                var job = _store.Snapshot(d => d.Jobs.FirstOrDefault(j => j.Id == jobId));
                if (job == null || job.Booked) return;
                job.Filaments.Clear();
                FillFilaments(job, local, st, _mapping.GetValueOrDefault(jobId) ?? []);
                // Nicht geslict oder nicht lesbar: lieber die nächste Kopie probieren, als die Verbrauchsliste zu leeren
                if (!job.Filaments.Any(f => f.Grams > 0)) continue;
                SaveFetched(job, ModelReader.Thumbnail(local, job.Plate) ?? ModelReader.Thumbnail(local), shareUnknown);
                Log.Info("Job", $"3MF vom Drucker geladen: {remote}");
                return;
            }
            catch (Exception ex) { Log.Info("Job", $"{remote}: {ex.Message}"); }
            finally
            {
                // Nur zum Auslesen geholt: Vorschaubild und Verbrauch sind gesichert, die Kopie wird nicht mehr gebraucht.
                try { if (File.Exists(local)) File.Delete(local); } catch { }
            }
        }
    }

    /// <summary>Verbrauch und Vorschaubild der wirklich gedruckten Datei am Druck sichern.</summary>
    private void SaveFetched(PrintJob job, byte[]? thumb, bool shareUnknown)
    {
        var jobId = job.Id;
        var ended = false;
        string? thumbUrl = null;
        if (thumb != null)
        {
            var key = "job-" + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(jobId)))[..20].ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(AppPaths.Thumbs, key + ".img"), thumb);
            thumbUrl = "https://app.local/thumb/" + key;
        }
        _store.Write(d =>
        {
            var j = d.Jobs.FirstOrDefault(x => x.Id == jobId);
            if (j == null || j.Booked) return;
            // Stand erst hier lesen: der Druck kann seit dem Schnappschuss geendet haben.
            // Schon vorbei (z. B. während der Vorbereitung abgebrochen): nur den gedruckten Anteil, und nachfragen
            ended = j.Result != "running";
            // Beim Druckende gab es nur die vorläufige Liste oder keine: mit der richtigen neu abgleichen
            if (ended) j.SpoolSwitched = MatchUsed(jobId, job.Filaments) || _switchedBefore.ContainsKey(jobId);
            else j.SpoolSwitched |= SwappedWhileOff(job);
            if (CutToPrinted(j, shareUnknown) && j.Percent is int pct)
                foreach (var f in job.Filaments) f.Grams = Math.Round(f.Grams * pct / 100.0, 2);
            j.Filaments = job.Filaments;
            j.FileFetched = true;
            if (j.Plate <= 0) j.Plate = 1;
            j.Thumb ??= thumbUrl;
        });
        if (ended && job.Filaments.Any(f => f.Grams > 0) && _store.Read(d => d.Settings.UsageBooking) != "off")
            Notify?.Invoke("job.review", new { id = jobId });
    }

    private void Finish(string jobId, string result, PrinterStatus st, out bool late)
    {
        PrintJob? job = null;
        var unknownShare = false;
        _almostSent.TryRemove(jobId, out _);
        _firstLayerSent.TryRemove(jobId, out _);
        _lastPercent.TryRemove(jobId, out _);
        _recLost.TryRemove(jobId, out _);
        _recEmpty.TryRemove(jobId, out _);
        _seenStored.TryRemove(jobId, out _);
        _fetchTries.TryRemove(jobId, out _);
        var now = DateTime.Now;
        // Nach einer Lücke (Ruhezustand): ist die gemeldete Restzeit inzwischen um, war der Druck fertig,
        // auch wenn der Drucker jetzt „bereit“ oder schon eine andere Datei meldet
        _seen.TryRemove(jobId, out var seenEntry);
        // Nach einem Programmneustart ist nichts im Speicher: dann die am Druck gesicherte letzte Meldung
        var (stored, storedPct) = _store.Read(d => d.Jobs.FirstOrDefault(x => x.Id == jobId) is { } sj
            ? (StoredSighting(sj.SeenAt, sj.SeenRemainingMin, sj.SeenPaused), sj.Percent) : (null, null));
        Sighting? seen = seenEntry != default ? seenEntry : stored;
        // Lag die Lücke bei uns (Programm neu gestartet, PC schlief)? Sonst war der Drucker weg (ausgeschaltet)
        var gapOurs = seenEntry == default || _wokeAt > seenEntry.At;
        var other = OtherFile(_store.Read(d => d.Jobs.FirstOrDefault(x => x.Id == jobId)?.Name), st);
        // Nach einem Programmneustart erst beim Ende gesehen: neuere Firmware nennt die Fächer auch dort noch
        if (!other && st.Mapping.Any(x => x != null)) _mapping.TryAdd(jobId, st.Mapping);
        var open = EndUnseen(result, st.Stage, seen, now, other, storedPct);
        (result, var askShare) = AfterGap(result, st.Stage, storedPct, seen, gapOurs, now, other);
        late = LateEnd(now, seen);
        var lateEnd = late;
        var seenEnd = Now.Iso();
        _store.Write(d =>
        {
            var j = d.Jobs.FirstOrDefault(x => x.Id == jobId);
            if (j != null) j.EndSeenAt = seenEnd;
            d.LastEndAt[st.Id] = seenEnd;
            // Nur das Ende genau dieses Drucks: meldet der Drucker schon eine andere Datei (in der Lücke gedruckt),
            // muss die noch als fremdes Ende erkannt werden
            if (j != null && st.Stage is "FINISH" or "FAILED"
                && string.Equals(Library.StripExt(j.Name), Library.StripExt(st.File), StringComparison.OrdinalIgnoreCase))
                d.EndsSeen[st.Id] = EndKey(st);
            if (j == null) return;
            j.Result = result;
            j.EndOpen = open ? true : null;
            j.EndLate = lateEnd || askShare ? true : null;
            // Danach richtet sich das Ende, wenn die Antwort kommt (in der Vorbereitung stand sie nur im Speicher)
            if (open && seen is { } last) (j.SeenAt, j.SeenRemainingMin, j.SeenPaused) = (Now.Iso(last.At), last.RemainingMin, last.Paused);
            // Meldet der Drucker schon eine andere Datei, gehört auch der Fehler zu der
            if (result != "finished" && !other)
            {
                var hms = st.Hms.FirstOrDefault(h => h.Text != null);
                j.ErrorCode = st.PrintErrorCode ?? hms?.Code;
                j.ErrorText = st.PrintErrorText ?? hms?.Text;
            }
            var end = JobEnd(now, seen, result);
            SetEnd(j, end);
            Data.Maintenance.AddEarlierHours(d, st.Id, end, (j.DurationSec ?? 0) / 3600.0);
            // Auf eine Ersatzspule gewechselt (AMS-Nachfüllung oder von Hand): wie viel von welcher, weiß nur der Nutzer
            // (vor dem Kürzen unten, das auf 0 g gehen kann)
            j.SpoolSwitched |= MatchUsed(jobId, j.Filaments);
            // Abgebrochene Drucke: nur den gedruckten Anteil ansetzen; ist er unbekannt, nachfragen statt raten
            if (result != "finished")
            {
                if (!askShare && j.Percent is int pct) foreach (var f in j.Filaments) f.Grams = Math.Round(f.Grams * pct / 100.0, 2);
                else unknownShare = j.Filaments.Any(f => f.Grams > 0);
            }
            // Offen: gezählt wird erst mit der Antwort
            if (result == "finished" && !open) CountPrinted(d, j);
            // Eigene Kopie: holt ein Abruf gleich danach die gedruckte Datei, änderte sich sonst unten die Entscheidung
            // (von selbst gebucht und trotzdem nachgefragt)
            job = System.Text.Json.JsonSerializer.Deserialize<PrintJob>(System.Text.Json.JsonSerializer.Serialize(j, Store.Json), Store.Json);
        });
        if (job == null) { ForgetSlots(jobId); return; }

        // Nur ein geratenes Fach und nie eins im Druck gesehen: nachfragen statt von der falschen Spule buchen
        // (ein Platz, den der Drucker nicht selbst meldet, ist nie wirklich gesehen)
        var guess = job.Filaments.Any(f => f.Guessed && f.Grams > 0 && (f.Slot != null && IsManual(f.Slot) || !_usedSlots.ContainsKey(jobId)));

        // Zuerst, was nicht scheitern darf: Aufnahme beenden, Foto und Hinweis, Ende melden
        if (_recs.TryGetValue(st.Id, out var rec) && !rec.Manual && rec.JobId == job.Id)
        {
            var tail = Math.Clamp(_store.Read(d => d.Settings.RecordTailSec), 0, 300);
            _ = Task.Delay(TimeSpan.FromSeconds(tail)).ContinueWith(__ =>
            {
                // Inzwischen fortgesetzt (Stromausfall): weiter aufnehmen
                if (!_store.Read(d => d.Jobs.Any(x => x.Id == job.Id && x.Result == "running"))) StopRecording(st.Id, job.Id);
            });
        }
        if (_printers.TryGetValue(st.Id, out var printer)) _ = AfterJob(printer.Config, job, result, st.Name, lateEnd);
        Notify?.Invoke("job.ended", new { id = job.Id, name = job.Name, result, printer = st.Name, error = job.ErrorText, open });

        var mode = _store.Read(d => d.Settings.UsageBooking);
        var hasUsage = job.Filaments.Any(f => f.Grams > 0);
        // Nur vorläufige Mengen: erst noch einmal die gedruckte Datei holen, gefragt wird danach (mit oder ohne sie)
        var fetchFirst = mode != "off" && printer != null && NeedsPrinterFile(job) && Provisional(job);
        try
        {
            // Ende offen: erst fragen, ob er fertig wurde (auch ohne Buchen: am Ergebnis hängen Verlauf, Archiv und Warteschlange)
            // Mit Abruf kommt die Frage danach, gleich mit den richtigen Mengen
            if (fetchFirst) FetchJobFile(printer!.Config, job.Id, job.Name, st, askShare || unknownShare);
            else if (open) Notify?.Invoke("job.review", new { id = job.Id });
            else if (mode == "auto" && hasUsage && !Provisional(job) && !unknownShare && !guess && !job.SpoolSwitched && job.Filaments.All(f => f.SpoolId != null || f.Grams <= 0))
            {
                Book(job.Id, job.Filaments, true);
                Notify?.Invoke("toast", new { kind = "ok", text = Tr.T($"Verbrauch für „{job.Name}“ gebucht: {job.Filaments.Sum(f => f.Grams):0} g", $"Usage for “{job.Name}” booked: {job.Filaments.Sum(f => f.Grams):0} g") });
            }
            else if (mode != "off" && hasUsage)
            {
                Notify?.Invoke("job.review", new { id = job.Id });
            }
        }
        catch (Exception ex)
        {
            // z. B. eine Spule wurde während des Drucks gelöscht: zum Nachbuchen anbieten
            Log.Error("Buchen", ex);
            Notify?.Invoke("job.review", new { id = job.Id });
        }

        // Keine Verbrauchsliste bis zum Ende (kurzer Druck, WLAN war weg): ein letzter Versuch, danach wird nachgefragt
        if (mode != "off" && !hasUsage && NeedsPrinterFile(job) && printer != null) FetchJobFile(printer.Config, job.Id, job.Name, st, askShare);

        // Läuft noch ein Abruf, braucht er sie und räumt selbst auf
        if (!_fetching.ContainsKey(jobId)) ForgetSlots(jobId);

        // Im Hintergrund: hier hält noch die Sperre der Druckmeldungen, und auf dem NAS kostet jeder Dateizugriff einen Netzwerkaufruf
        if (!open && job.FilePath is { } printed) _ = Task.Run(() => TidyQueue(jobId, printed, result));
    }

    private readonly object _tidyGate = new();

    /// <summary>Nach dem Druck: Abgebrochenes wieder nach oben in die Warteschlange, Fertiges ins Archiv.</summary>
    private void TidyQueue(string jobId, string path, string result)
    {
        // Nacheinander: wird ein geratenes Ergebnis gleich berichtigt, liegt die Datei vielleicht noch auf dem Weg ins Archiv
        lock (_tidyGate) TidyQueueLocked(jobId, path, result);
    }

    private void TidyQueueLocked(string jobId, string path, string result)
    {
        if (_store.Snapshot(d => d.Jobs.FirstOrDefault(j => j.Id == jobId)) is { } job)
        {
            // Inzwischen berichtigt oder fortgesetzt
            if (result == "finished" && job.Result != "finished") return;
            path = job.FilePath ?? path;
            // Als „fertig“ geraten und weggelegt. Hat sie seither ein anderer Druck gebraucht, bleibt sie im Archiv
            if (result != "finished" && job.FileArchived)
                try
                {
                    var used = _store.Read(d => d.Jobs.Any(j => j.Id != jobId && j.Result is "finished" or "running" && string.Equals(j.FilePath, path, StringComparison.OrdinalIgnoreCase)));
                    if (!used && _lib.LocationOf(path) == "archive" && File.Exists(path)) path = _lib.Unarchive(path);
                    _store.Write(d => { if (d.Jobs.FirstOrDefault(j => j.Id == jobId) is { } j) j.FileArchived = false; });
                }
                catch (Exception ex) { Log.Error("Warteschlange", ex); }
        }

        // Abgebrochen oder fehlgeschlagen: Datei wieder nach oben in die Warteschlange
        try
        {
            if (result != "finished" && _store.Read(d => d.Settings.RequeueTop) && _lib.LocationOf(path) == "queue")
                _lib.Reorder([path]);
        }
        catch (Exception ex) { Log.Error("Warteschlange", ex); }

        // Fertige Drucke aus der Warteschlange ins Archiv legen
        // Nicht, solange ein geplanter Druck dieselbe Datei braucht oder sie noch andere Platten zum Drucken hat
        if (result == "finished" && _store.Read(d => d.Settings.ArchiveAfterPrint
                && !d.Scheduled.Any(x => x.State is "waiting" or "started" && x.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
            && _lib.LocationOf(path) == "queue")
        {
            try
            {
                if (_lib.InfoFor(path).Plates.Count(x => x.Sliced) <= 1)
                {
                    var moved = _lib.Archive(path);
                    _store.Write(d => { var j = d.Jobs.FirstOrDefault(x => x.Id == jobId); if (j != null) (j.FilePath, j.FileArchived) = (moved, true); });
                }
            }
            catch (Exception ex)
            {
                Log.Error("Archiv", ex);
                var file = Path.GetFileName(path);
                Notify?.Invoke("toast", new { kind = "error", text = Tr.T($"„{file}“ nicht ins Archiv gelegt: {Tr.Message(ex.Message)}", $"“{file}” not moved to the archive: {Tr.Message(ex.Message)}") });
            }
        }
    }

    /// <summary>Nach dem Druck im Hintergrund: Foto, Hinweis aufs Handy, Zeitraffer.</summary>
    private async Task AfterJob(PrinterConfig cfg, PrintJob job, string result, string printer, bool late)
    {
        var ev = result == "finished" ? "done" : "failed";
        var s = _store.Read(d => d.Settings);
        byte[]? photo = null;
        try
        {
            // Spät erkannt: die Kamera zeigt jetzt etwas anderes (leere Platte oder schon den nächsten Druck)
            if (!late && (s.JobPhoto || WantsPhotoFor(ev)))
            {
                // Kurz warten: Düse fährt weg, das Bild zeigt dann das fertige Teil
                await Task.Delay(TimeSpan.FromSeconds(result == "finished" ? 8 : 2));
                photo = await Snapshot(cfg.Id);
            }
            if (photo != null && s.JobPhoto)
            {
                await File.WriteAllBytesAsync(PhotoPath(job.Id), photo);
                _store.Write(d => { if (d.Jobs.FirstOrDefault(j => j.Id == job.Id) is { } j) j.Photo = true; });
                Notify?.Invoke("job.updated", new { id = job.Id });
            }
        }
        catch (Exception ex) { Log.Error("Foto", ex); }

        var name = Library.StripExt(job.Name);
        var title = job.EndOpen == true ? Tr.T("Wurde der Druck fertig?", "Did the print finish?") : result switch { "finished" => Tr.T("Druck fertig", "Print finished"), "failed" => Tr.T("Druck fehlgeschlagen", "Print failed"), _ => Tr.T("Druck abgebrochen", "Print cancelled") };
        var text = Tr.T($"{name} auf {printer}", $"{name} on {printer}");
        if (job.DurationSec is int sec && sec > 0) text += $" · {sec / 3600}:{sec / 60 % 60:00} h";
        if (job.ErrorText != null) text += "\n" + job.ErrorText;
        if (job.EndOpen == true) text += "\n" + Tr.T("Der Drucker war zwischendurch aus. Bitte im Programm angeben.", "The printer was off in between. Please answer in the app.");
        PushRequest?.Invoke(ev, title, text, job.EndOpen == true ? "info" : result == "finished" ? "ok" : "error", WantsPhotoFor(ev) ? photo : null);

        if (s.FetchTimelapse && _timelapseBefore.TryRemove(job.Id, out var before))
            await FetchTimelapse(cfg, job, before);
    }

    private async Task RememberTimelapses(PrinterConfig cfg, string jobId)
    {
        try
        {
            var list = await PrinterStorage.List(cfg, "/timelapse");
            _timelapseBefore[jobId] = list.Where(f => !f.IsDir).Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            // Ordner fehlt, wenn noch nie ein Zeitraffer aufgenommen wurde: dann ist alles Spätere neu.
            // Bei anderen Fehlern (Zeitüberschreitung …) lieber keinen holen als einen fremden.
            Log.Info("Zeitraffer", ex.Message);
            if (IsNotFound(ex)) _timelapseBefore[jobId] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static bool IsNotFound(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e.Message.Contains("550") || e.Message.Contains("not found", StringComparison.OrdinalIgnoreCase)
                || e.Message.Contains("No such file", StringComparison.OrdinalIgnoreCase) || e is DirectoryNotFoundException)
                return true;
        return false;
    }

    public static bool IsVideo(string name) =>
        name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".avi", StringComparison.OrdinalIgnoreCase);

    /// <summary>Holt einen neuen Zeitraffer vom Drucker. Der Drucker rendert ihn erst nach dem Druck, darum mehrere Versuche.</summary>
    private async Task FetchTimelapse(PrinterConfig cfg, PrintJob job, HashSet<string> before)
    {
        foreach (var wait in new[] { 45, 60, 90 })
        {
            await Task.Delay(TimeSpan.FromSeconds(wait));
            try
            {
                var fresh = (await PrinterStorage.List(cfg, "/timelapse"))
                    .Where(f => !f.IsDir && IsVideo(f.Name) && !before.Contains(f.Path) && f.Size > 0 && !_timelapseTaken.ContainsKey(cfg.Id + "|" + f.Path))
                    .OrderByDescending(f => f.Modified).FirstOrDefault();
                if (fresh == null) continue;
                // Wird die Datei noch geschrieben? Größe kurz vergleichen
                await Task.Delay(TimeSpan.FromSeconds(10));
                var again = (await PrinterStorage.List(cfg, "/timelapse")).FirstOrDefault(f => f.Path == fresh.Path);
                if (again == null || again.Size != fresh.Size) continue;

                var s = _store.Read(d => d.Settings);
                var dir = Directory.CreateDirectory(TimelapseDir(s)).FullName;
                var stem = string.Join("_", (Library.StripExt(job.Name) + PrinterSuffix(cfg.Id)).Split(Path.GetInvalidFileNameChars()));
                var target = Library.Unique(Path.Combine(dir, $"{stem} {DateTime.Now:yyyy-MM-dd HH-mm}{Path.GetExtension(fresh.Name)}"));
                var part = target + "." + job.Id + ".part";
                try
                {
                    await PrinterStorage.Download(cfg, fresh.Path, part);
                    File.Move(part, target);
                    _timelapseTaken[cfg.Id + "|" + fresh.Path] = 0;
                }
                catch
                {
                    try { File.Delete(part); } catch { }
                    throw;
                }
                _store.Write(d => { if (d.Jobs.FirstOrDefault(j => j.Id == job.Id) is { } j) j.Timelapse = target; });
                Notify?.Invoke("job.updated", new { id = job.Id });
                Notify?.Invoke("toast", new { kind = "ok", text = Tr.T($"Zeitraffer von „{Library.StripExt(job.Name)}“ gespeichert", $"Timelapse of “{Library.StripExt(job.Name)}” saved") });
                if (s.DeleteTimelapseOnPrinter && !Watched(cfg))
                {
                    try { await PrinterStorage.Delete(cfg, fresh.Path); }
                    catch (Exception ex) { Log.Info("Zeitraffer", "Löschen auf dem Drucker: " + ex.Message); }
                }
                return;
            }
            catch (Exception ex) { Log.Info("Zeitraffer", ex.Message); }
        }
    }

    public static string TimelapseDir(Settings s) => s.TimelapseFolder is { Length: > 0 } f ? f
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Materialmanager Zeitraffer");

    // ---------------------------------------------------------------- Geplante Drucke

    public ScheduledPrint Schedule(ScheduledPrint sp)
    {
        if (!File.Exists(sp.Path)) throw new InvalidOperationException("Die Datei gibt es nicht mehr.");
        if (!DateTime.TryParse(sp.At, out var at)) throw new InvalidOperationException("Die Startzeit ist ungültig.");
        if (at < DateTime.Now.AddMinutes(-1)) throw new InvalidOperationException("Die Startzeit liegt in der Vergangenheit.");
        NeedControl(Get(sp.PrinterId).Config);
        sp.Id = Now.Id();
        sp.At = Now.Iso(at);
        // Material je Fach merken, damit ein inzwischen getauschtes Fach den Druck nicht verdirbt
        var now = StatusOf(Get(sp.PrinterId));   // mit den von Hand zugeordneten Spulen
        var trays = now.Ams.SelectMany(a => a.Trays).Concat(now.External).ToList();
        sp.SlotTypes = sp.Slots.Select(s => s == null ? null : trays.FirstOrDefault(t => t.Slot == s && !t.Empty)?.Type).ToList();
        sp.State = "waiting";
        sp.SentAt = null;
        sp.Error = null;
        sp.CreatedAt = Now.Iso();
        _store.Write(d => d.Scheduled.Add(sp));
        Notify?.Invoke("schedule.changed", new { });
        return sp;
    }

    /// <summary>„Platte ist frei“: der wartende Plan darf trotz eines Druckendes seit dem Planen starten.</summary>
    public void PlateCleared(string id)
    {
        _store.Write(d => { if (d.Scheduled.FirstOrDefault(x => x.Id == id && x.State == "waiting") is { } x) { x.ClearedAt = Now.Iso(); x.Error = null; x.PlateTold = false; } });
        Notify?.Invoke("schedule.changed", new { });
    }

    public void Unschedule(string id)
    {
        ScheduledPrint? gone = null;
        _store.Write(d => { gone = d.Scheduled.FirstOrDefault(x => x.Id == id); d.Scheduled.RemoveAll(x => x.Id == id); });
        // Seine Vormerkung gehört keinem Druck mehr (sonst bekäme ein späterer Handstart Platte und Fächer des Plans)
        if (gone != null && _pending.TryGetValue(gone.PrinterId, out var pe) && pe.LocalPath.Equals(gone.Path, StringComparison.OrdinalIgnoreCase))
            _pending.TryRemove(new(gone.PrinterId, pe));
        Notify?.Invoke("schedule.changed", new { });
    }

    /// <summary>Startet fällige geplante Drucke, sobald der Drucker frei ist; nach 30 Minuten Warten gilt der Start als gescheitert.</summary>
    private async Task RunScheduled()
    {
        // Gerade aufgewacht: die Verbindung zum Drucker merkt erst nach bis zu einer Minute, dass sie tot ist,
        // bis dahin gilt der Stand von vor dem Schlaf (ein inzwischen belegter Drucker sähe frei aus)
        // Der Takt lief über eine Minute nicht (PC schlief): als Aufwachen werten, auch wenn Windows es noch nicht gemeldet hat
        var tick = DateTime.UtcNow;
        if (_lastTick != default && tick - _lastTick > TimeSpan.FromSeconds(60)) _wokeAt = DateTime.Now;
        _lastTick = tick;
        if ((DateTime.Now - _wokeAt).TotalSeconds < 90) return;
        if (Interlocked.Exchange(ref _scheduleBusy, 1) == 1) return;
        try
        {
            var now = DateTime.Now;
            // Programm beim Hochladen beendet: der Startbefehl ging nie hinaus, der Plan wartet wieder
            if (!_uploadsChecked)
            {
                _uploadsChecked = true;
                if (_store.Read(d => d.Scheduled.Any(x => x.Uploading))) _store.Write(ResetUploads);
            }
            // An den Drucker geschickt, aber nach 10 Minuten nicht angelaufen: abgelehnt (Fehlermeldung am Drucker, falsche Düse …)
            foreach (var sent in _store.Snapshot(d => d.Scheduled.Where(x => x.State == "started" && SentTooLong(x, now)).ToList()))
            {
                var stNow = _printers.TryGetValue(sent.PrinterId, out var pp) ? pp.Status() : null;
                // Seit dem Senden nichts Neues vom Drucker (WLAN weg, Programm neu gestartet): noch nicht entscheiden,
                // höchstens 2 Stunden lang
                var fresh = pp != null && pp.Link == "online" && stNow!.Stage != "UNKNOWN"
                            && DateTime.TryParse(sent.SentAt, out var sentAt) && pp.LastSeen > sentAt;
                if (!fresh && !SentTooLong(sent, now, TimeSpan.FromHours(2))) continue;
                // Lief doch an, nur ohne Vormerkung erkannt (Programm neu gestartet, PC schlief): gestartet, nicht gescheitert
                // Durchgehend zugesehen (kein Neustart, kein Ruhezustand, gleich nach der Frist)? Dann ist ein „fertig“ von vor dem
                // Senden noch das alte
                var watched = _pending.TryGetValue(sent.PrinterId, out var note) && note.LocalPath.Equals(sent.Path, StringComparison.OrdinalIgnoreCase)
                              && DateTime.TryParse(sent.SentAt, out var sentAt2) && _wokeAt <= sentAt2 && Since(sentAt2, now) < TimeSpan.FromMinutes(15);
                if (_store.Read(d => SeenStarted(sent, stNow, d.Jobs, watched && OldEnd(d, sent, stNow))))
                    ConfirmScheduled(sent.PrinterId, sent.Path, pp?.Config.Name ?? "", sent.Id);
                else
                    FailScheduled(sent, Library.StripExt(Path.GetFileName(sent.Path)), fresh ? "Der Drucker hat den Druck nicht gestartet. Bitte am Drucker nachsehen."
                        : "Der Drucker war nach dem Senden nicht mehr erreichbar. Bitte am Drucker nachsehen, ob der Druck läuft.");
            }
            var due = _store.Snapshot(d => d.Scheduled.Where(x => x.State == "waiting" && DateTime.TryParse(x.At, out var a) && a <= now).OrderBy(x => x.At).ToList());
            var startedNow = new HashSet<string>();
            foreach (var sp in due)
            {
                var name = Library.StripExt(Path.GetFileName(sp.Path));
                if (!File.Exists(sp.Path))
                {
                    // Ordner gerade nicht erreichbar (NAS schläft): weiter warten, die 30-Minuten-Regel unten greift trotzdem
                    var dir = Path.GetDirectoryName(sp.Path);
                    var overdue = DateTime.TryParse(sp.At, out var at0) && Since(at0, now) > TimeSpan.FromMinutes(30);
                    if (!overdue && (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))) continue;
                    FailScheduled(sp, name, overdue && !Directory.Exists(dir ?? "") ? "Der Ordner der Datei war nicht erreichbar." : "Die Datei gibt es nicht mehr.");
                    continue;
                }
                if (!_printers.TryGetValue(sp.PrinterId, out var p))
                {
                    // Eingerichtet, aber (noch) nicht geladen (Programmstart, Zugangsdaten eben geändert): beim nächsten Takt
                    if (_store.Read(d => d.Printers.All(x => x.Id != sp.PrinterId))) FailScheduled(sp, name, "Den Drucker gibt es nicht mehr.");
                    continue;
                }
                var st = StatusOf(p);
                var free = p.Link == "online" && st.Stage is "IDLE" or "FINISH" or "FAILED" && !_starting.ContainsKey(sp.PrinterId)
                           && !startedNow.Contains(sp.PrinterId)
                           && (DateTime.Now - _lastScheduledStart.GetValueOrDefault(sp.PrinterId)).TotalMinutes > 5;
                // Länger als 30 Minuten überfällig (Programm war zu, PC schlief, Drucker belegt): nicht Stunden später loslegen
                if (DateTime.TryParse(sp.At, out var at) && Since(at, now) > TimeSpan.FromMinutes(30))
                {
                    // Bereit, nur durch die eigene 5-Minuten-Pause zwischen Versuchen nicht „frei“: dann zählt der letzte Fehler
                    var ready = p.Link == "online" && st.Stage is "IDLE" or "FINISH" or "FAILED";
                    FailScheduled(sp, name, sp.Error is { Length: > 0 } last && ready ? last
                        : p.Link != "online" ? Tr.T($"{p.Config.Name} war nicht verbunden.", $"{p.Config.Name} was not connected.")
                        : !free ? Tr.T($"{p.Config.Name} war nicht frei.", $"{p.Config.Name} was not free.")
                        : StartingNow(st) ? Tr.T($"{p.Config.Name} wartete noch auf die Bestätigung eines anderen Starts am Drucker.", $"{p.Config.Name} was still waiting for another start to be confirmed on the printer.")
                        : Tr.T($"Startzeit {at:HH:mm} verpasst (Programm lief nicht).", $"Start time {at:HH:mm} missed (app was not running)."));
                    continue;
                }
                if (!free) continue;
                // Fremdes Druckende noch in der 30-Sekunden-Prüfung (gerade gestartet, wieder verbunden) oder ein anderer Start
                // wartet auf die Bestätigung am Drucker: weiter warten, sonst druckt der Plan auf dessen Teil
                bool foreign;
                lock (_jobGate) foreign = st.Stage != "IDLE" && _store.Read(d => !d.Jobs.Any(j => j.PrinterId == st.Id && j.Result == "running")) && CheckForeign(st);
                if (!FreeForPlan(true, foreign, StartingNow(st))) continue;
                // Seit dem Planen (oder zur Startzeit) ist ein Druck zu Ende gegangen: sein Teil liegt wohl noch auf der Platte
                if (DateTime.TryParse(sp.At, out var atB))
                {
                    var since = PlateCheckFrom(sp, atB);
                    if (_store.Read(d => BusyAtStart(d.Jobs, sp.PrinterId, since, d.LastEndAt)))
                    {
                        // Nicht gleich scheitern: bis 30 Minuten nach der Startzeit lässt sich „Platte ist frei“ noch wählen,
                        // danach scheitert der Plan über die Regel oben mit diesem Text
                        var plateError = Tr.Message("Seit dem Planen ist auf dem Drucker ein Druck fertig geworden. Bitte die Druckplatte prüfen und neu planen.");
                        if (sp.Error != plateError)
                        {
                            var first = !sp.PlateTold;
                            _store.Write(d => { if (d.Scheduled.FirstOrDefault(x => x.Id == sp.Id && x.State == "waiting") is { } x) { x.Error = plateError; x.PlateTold = true; } });
                            Notify?.Invoke("schedule.changed", new { });
                            // Einmal melden (nicht nach einem Sprachwechsel): wer nicht vor der Warteschlange sitzt, soll es erfahren
                            if (first)
                            {
                                var text = Tr.T($"Geplanter Druck „{name}“ wartet: Liegt noch etwas auf der Platte von {p.Config.Name}? Sonst „Platte ist frei“ wählen.",
                                    $"Scheduled print “{name}” is waiting: is something still on the plate of {p.Config.Name}? Otherwise choose “Plate is clear”.");
                                Notify?.Invoke("toast", new { kind = "warn", text });
                                PushRequest?.Invoke("scheduled", Tr.T("Geplanter Druck wartet", "Scheduled print waiting"), text, "warn", null);
                            }
                        }
                        continue;
                    }
                }
                if (SlotMismatch(sp, st, out var waitable) is { } wrong)
                {
                    // Leeres oder fehlendes Fach kurz nach dem Einschalten: das AMS meldet sich oft erst später, bis 5 Minuten warten
                    if (waitable && (!DateTime.TryParse(sp.At, out var at2) || Since(at2, now) < TimeSpan.FromMinutes(5))) continue;
                    FailScheduled(sp, name, wrong);
                    continue;
                }
                var attempt = DateTime.MaxValue;
                // Schon vor dem Senden „geschickt“: meldet der Drucker den Start, bevor StartPrint zurückkommt, findet ConfirmScheduled ihn.
                // Nur, wenn der Plan noch wartet: die Liste ist von vor dem Hochladen anderer Pläne, inzwischen kann er abgebrochen sein.
                var claimed = false;
                _store.Write(d => { if (d.Scheduled.FirstOrDefault(x => x.Id == sp.Id && x.State == "waiting") is { } x) { x.State = "started"; x.SentAt = Now.Iso(); x.Error = null; x.Uploading = claimed = true; } });
                if (!claimed) continue;
                try
                {
                    startedNow.Add(sp.PrinterId);
                    _lastScheduledStart[sp.PrinterId] = DateTime.Now;
                    attempt = DateTime.Now;
                    await StartPrint(sp.PrinterId, sp.Path, sp.Plate, sp.Slots, sp.BedLeveling, sp.FlowCali, sp.VibrationCali, sp.Timelapse, _ => { }, ConfirmWindow,
                        // Nach dem Hochladen noch einmal: Plan noch da, PC nicht eingeschlafen, kein Druck dazwischen fertig geworden
                        () => _wokeAt <= attempt && _store.Read(d => d.Scheduled.Any(x => x.Id == sp.Id)
                            && !(DateTime.TryParse(sp.At, out var atS) && BusyAtStart(d.Jobs, sp.PrinterId, PlateCheckFrom(sp, atS), d.LastEndAt))),
                        () => _store.Write(d => { if (d.Scheduled.FirstOrDefault(x => x.Id == sp.Id) is { } x) x.Uploading = false; }));
                    // Erst gestartet, wenn der Drucker ihn meldet (ConfirmScheduled); lehnt er ab, 10 Minuten nach dem Senden als gescheitert
                    var still = false;
                    _store.Write(d => { if (d.Scheduled.FirstOrDefault(x => x.Id == sp.Id && x.State == "started") is { } x) { x.SentAt = Now.Iso(); still = true; } });
                    if (still) Notify?.Invoke("toast", new { kind = "info", text = Tr.T($"Geplanter Druck „{name}“ an {p.Config.Name} geschickt", $"Scheduled print “{name}” sent to {p.Config.Name}") });
                }
                // Nur Netzaussetzer warten; was der Drucker ablehnt (voll, keine Karte, Anmeldung), scheitert sofort
                catch (Exception ex) when (ex is IOException and not PrinterStorage.RejectedException or TimeoutException or System.Net.Sockets.SocketException
                    or FluentFTP.Exceptions.FtpException and not (FluentFTP.Exceptions.FtpAuthenticationException or FluentFTP.Exceptions.FtpInvalidCertificateException
                        or FluentFTP.Exceptions.FtpCommandException))
                {
                    // Kurzer Netzaussetzer (Datei auf dem NAS, Hochladen): weiter warten (nächster Versuch in 5 Minuten),
                    // die 30-Minuten-Regel greift trotzdem
                    var msg = (ex is Library.ReadFailedException ? Tr.T("Datei gerade nicht lesbar: ", "File not readable right now: ")
                        : Tr.T("Hochladen fehlgeschlagen: ", "Upload failed: ")) + Tr.Message(ex.Message);
                    // Fehler erst beim Startbefehl (Datei war schon oben): der Drucker kann trotzdem starten, also nicht noch einmal
                    // schicken; „geschickt“ bleibt, nach 10 Minuten entscheidet SeenStarted
                    var reached = _pending.TryGetValue(sp.PrinterId, out var pe) && pe.At >= attempt && pe.LocalPath.Equals(sp.Path, StringComparison.OrdinalIgnoreCase);
                    _store.Write(d =>
                    {
                        if (d.Scheduled.FirstOrDefault(x => x.Id == sp.Id) is not { } x) return;
                        x.Error = msg;
                        if (!reached) { x.State = "waiting"; x.SentAt = null; }
                    });
                }
                // Während des Hochladens belegt: weiter warten, die Prüfungen oben (Platte, 30 Minuten) laufen beim nächsten Versuch neu
                catch (PrinterBusyException ex)
                {
                    _store.Write(d => { if (d.Scheduled.FirstOrDefault(x => x.Id == sp.Id) is { } x) { x.State = "waiting"; x.SentAt = null; x.Error = Tr.Message(ex.Message); } });
                }
                catch (Exception ex)
                {
                    // Nie beim Drucker angekommen: ohne Sendezeit, sonst hielte ConfirmScheduled einen späteren Handstart dafür
                    _store.Write(d => { if (d.Scheduled.FirstOrDefault(x => x.Id == sp.Id) is { } x) x.SentAt = null; });
                    FailScheduled(sp, name, ex.Message);
                }
                // Abgebrochen, bevor der Befehl hinausging: nichts mehr am Hochladen
                if (_store.Read(d => d.Scheduled.Any(x => x.Id == sp.Id && x.Uploading)))
                    _store.Write(d => { if (d.Scheduled.FirstOrDefault(x => x.Id == sp.Id) is { } x) x.Uploading = false; });
                Notify?.Invoke("schedule.changed", new { });
            }
        }
        catch (Exception ex) { Log.Error("Plan", ex); }
        finally { Interlocked.Exchange(ref _scheduleBusy, 0); }
    }

    private bool _uploadsChecked;

    public static void ResetUploads(AppData d)
    {
        foreach (var x in d.Scheduled.Where(x => x.Uploading))
        {
            x.Uploading = false;
            if (x.State == "started") (x.State, x.SentAt) = ("waiting", null);
        }
    }

    /// <summary>Liegt in einem der geplanten Fächer jetzt anderes Material als beim Planen?</summary>
    public static string? SlotMismatch(ScheduledPrint sp, PrinterStatus st) => SlotMismatch(sp, st, out _);

    /// <summary>waitable = nur leer oder (noch) nicht gemeldet, kein anderes Material.</summary>
    public static string? SlotMismatch(ScheduledPrint sp, PrinterStatus st, out bool waitable)
    {
        waitable = false;
        var trays = st.Ams.SelectMany(a => a.Trays).Concat(st.External).ToList();
        for (var i = 0; i < sp.Slots.Count && i < sp.SlotTypes.Count; i++)
        {
            var (slot, want) = (sp.Slots[i], sp.SlotTypes[i]);
            if (slot == null || string.IsNullOrEmpty(want)) continue;
            var t = trays.FirstOrDefault(x => x.Slot == slot);
            if (t == null || t.Empty)
            {
                waitable = true;
                return Tr.T($"Das Fach für Filament {i + 1} ist leer.", $"The slot for filament {i + 1} is empty.");
            }
            if (!string.Equals(t.Type, want, StringComparison.OrdinalIgnoreCase))
                return Tr.T($"Im Fach für Filament {i + 1} liegt jetzt {t.Type} statt {want}.", $"The slot for filament {i + 1} now holds {t.Type} instead of {want}.");
        }
        return null;
    }

    /// <summary>Der geschickte Plan lief an, auch wenn die Vormerkung fehlte: ein Druck dieser Datei auf dem Drucker seit dem
    /// Senden, oder der Drucker meldet gerade diese Datei.</summary>
    /// <param name="oldEnd">Das gemeldete „fertig“ stammt noch von einem Druck vor dem Senden (<see cref="OldEnd"/>).</param>
    public static bool SeenStarted(ScheduledPrint sp, PrinterStatus? st, IEnumerable<PrintJob> jobs, bool oldEnd = false)
    {
        if (!DateTime.TryParse(sp.SentAt, out var sent)) return false;
        var since = Now.Iso(sent.AddMinutes(-2));
        if (jobs.Any(j => j.PrinterId == sp.PrinterId && string.CompareOrdinal(j.StartedAt, since) >= 0
                && (string.Equals(j.FilePath, sp.Path, StringComparison.OrdinalIgnoreCase) || SameName(j.Name, sp.Path))))
            return true;
        return st != null && (st.Stage is "PREPARE" or "RUNNING" or "PAUSE" || st.Stage == "FINISH" && !oldEnd) && SameName(st.File, sp.Path);
    }

    /// <summary>Dieses Ende hat das Programm schon vor dem Senden des Plans verarbeitet (dieselbe Datei wurde davor gedruckt).</summary>
    public static bool OldEnd(AppData d, ScheduledPrint sp, PrinterStatus? st) =>
        st != null && d.EndsSeen.TryGetValue(sp.PrinterId, out var key) && key == EndKey(st)
        && d.LastEndAt.TryGetValue(sp.PrinterId, out var last) && string.CompareOrdinal(last, sp.SentAt) < 0;

    public static bool SentTooLong(ScheduledPrint sp, DateTime now) => SentTooLong(sp, now, TimeSpan.FromMinutes(10));

    public static bool SentTooLong(ScheduledPrint sp, DateTime now, TimeSpan limit) =>
        sp.State == "started" && (!DateTime.TryParse(sp.SentAt, out var sent) || Since(sent, now) > limit);

    /// <summary>Kann ein Druckstart auf diesem Drucker diesen Plan bestätigen? Geschickt (auch schon als gescheitert markiert,
    /// der Drucker wartete z. B. auf eine Bestätigung am Bildschirm), aber höchstens 3 Stunden nach dem Senden: ein späterer
    /// Handstart derselben Datei ist kein geplanter Start mehr.</summary>
    public static bool Confirmable(ScheduledPrint x, string printerId, DateTime now) =>
        x.PrinterId == printerId && x.State is "started" or "failed" && DateTime.TryParse(x.SentAt, out var sent)
        && Since(sent, now) < ConfirmWindow;

    /// <summary>So lange nach dem Senden darf ein Druckstart einen Plan bestätigen.</summary>
    public static readonly TimeSpan ConfirmWindow = TimeSpan.FromHours(3);

    /// <summary>Ab wann ein Druckende den Plan blockiert: seit dem Planen (spätestens ab der Startzeit), oder seit
    /// „Platte ist frei“, wenn das später war.</summary>
    public static DateTime PlateCheckFrom(ScheduledPrint sp, DateTime at)
    {
        var from = DateTime.TryParse(sp.CreatedAt, out var created) && created < at ? created : at;
        return DateTime.TryParse(sp.ClearedAt, out var cleared) && cleared > from ? cleared : from;
    }

    /// <summary>Vergangene Zeit, auch über die Zeitumstellung hinweg richtig (beide Zeiten sind Ortszeit).</summary>
    public static TimeSpan Since(DateTime from, DateTime to) => to.ToUniversalTime() - from.ToUniversalTime();

    /// <summary>Der Drucker kennt nur den bereinigten Namen (wie in StartPrint).</summary>
    public static bool SameName(string? reported, string path) => reported != null && string.Equals(Library.StripExt(reported),
        Library.StripExt(Regex.Replace(Path.GetFileName(path), @"[^\w\-. ()]", "_")), StringComparison.OrdinalIgnoreCase);

    /// <summary>Der Drucker meldet den Druck, den ein Plan geschickt hat: jetzt gilt er als gestartet.</summary>
    private void ConfirmScheduled(string printerId, string path, string printer, string? id = null)
    {
        ScheduledPrint? done = null;
        _store.Write(d =>
        {
            // Aus der Prüfung nach dem Senden: genau dieser Plan, ohne Zeitfenster (der PC kann Stunden geschlafen haben)
            if (id != null)
            {
                done = d.Scheduled.FirstOrDefault(x => x.Id == id && x.State is "started" or "failed");
                if (done != null) d.Scheduled.Remove(done);
                return;
            }
            // Auch schon als gescheitert markiert: der Drucker wartete z. B. auf eine Bestätigung am Bildschirm
            // Gibt es zur Datei auch einen älteren gescheiterten Plan: den eben geschickten nehmen, den neuesten zuerst
            done = d.Scheduled.Where(x => Confirmable(x, printerId, DateTime.Now) && x.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.State == "started" ? 0 : 1).ThenByDescending(x => x.SentAt, StringComparer.Ordinal).FirstOrDefault();
            if (done != null) d.Scheduled.Remove(done);
        });
        if (done == null) return;
        var name = Library.StripExt(Path.GetFileName(path));
        Notify?.Invoke("schedule.changed", new { });
        Notify?.Invoke("toast", new { kind = "ok", text = Tr.T($"Geplanter Druck „{name}“ auf {printer} gestartet", $"Scheduled print “{name}” started on {printer}") });
        PushRequest?.Invoke("scheduled", Tr.T("Geplanter Druck gestartet", "Scheduled print started"), Tr.T($"{name} auf {printer}", $"{name} on {printer}"), "info", null);
    }

    private void FailScheduled(ScheduledPrint sp, string name, string error)
    {
        error = Tr.Message(error);
        var found = false;
        _store.Write(d =>
        {
            // Inzwischen abgebrochen, bestätigt oder schon gescheitert: nichts melden
            if (d.Scheduled.FirstOrDefault(x => x.Id == sp.Id && x.State != "failed") is { } x) { x.State = "failed"; x.Error = error; found = true; }
        });
        if (!found) return;
        Notify?.Invoke("schedule.changed", new { });
        Notify?.Invoke("toast", new { kind = "error", text = Tr.T($"Geplanter Druck „{name}“ nicht gestartet: {error}", $"Scheduled print “{name}” not started: {error}") });
        PushRequest?.Invoke("scheduled", Tr.T("Geplanter Druck nicht gestartet", "Scheduled print not started"), $"{name}: {error}", "error", null);
    }

    /// <summary>Bucht alle Filamente eines Drucks in einem Schritt: entweder alles oder nichts.</summary>
    /// <param name="auto">Von selbst: der Verlauf des Druckers darf ein geratenes Ende danach noch berichtigen.</param>
    public void Book(string jobId, List<JobFilament> filaments, bool auto = false) => _store.Write(d =>
    {
        BookIn(d, jobId, filaments);
        if (!auto) d.Jobs.First(j => j.Id == jobId).EndLate = null;
    });

    /// <summary>Nach einem Stromausfall fortgesetzt, das Buchungsfenster war noch offen: gebucht wird am Ende, sonst fehlte der Rest.</summary>
    public static void NotRunning(PrintJob j)
    {
        if (j.Result == "running") throw new InvalidOperationException("Dieser Druck läuft wieder. Gebucht wird, wenn er fertig ist.");
    }

    public static void BookIn(AppData d, string jobId, List<JobFilament> filaments)
    {
        var j = d.Jobs.FirstOrDefault(x => x.Id == jobId) ?? throw new InvalidOperationException("Druckauftrag nicht gefunden.");
        if (j.Booked) throw new InvalidOperationException("Der Verbrauch dieses Drucks ist schon gebucht.");
        NotRunning(j);
        var book = filaments.Where(f => f.SpoolId != null && f.Grams > 0).ToList();
        if (book.Any(f => d.Spools.All(s => s.Id != f.SpoolId)))
            throw new InvalidOperationException("Eine der gewählten Spulen gibt es nicht mehr. Bitte neu zuordnen.");
        foreach (var f in book)
        {
            // Seit dem Druckende gewogen: der Rest stimmt schon, die Buchung erklärt nur einen Teil der gewogenen Differenz
            var later = j.EndedAt == null ? -1 : d.Usage.FindIndex(u => u.SpoolId == f.SpoolId && u.Kind is ("weigh" or "rfid") && string.CompareOrdinal(u.At, j.EndedAt) > 0);
            if (later < 0) { Inventory.ConsumeIn(d, f.SpoolId!, f.Grams, "print", j.Name, jobId); continue; }
            d.Usage[later].Grams = Math.Round(d.Usage[later].Grams - f.Grams, 1);
            var s = d.Spools.First(x => x.Id == f.SpoolId);
            s.OpenedAt ??= j.EndedAt![..10];
            if (string.CompareOrdinal(s.LastUsedAt, j.EndedAt) < 0) s.LastUsedAt = j.EndedAt;
            d.Usage.Insert(later, new UsageEntry { SpoolId = f.SpoolId!, At = j.EndedAt!, Grams = Math.Round(f.Grams, 1), Kind = "print", Note = j.Name, JobId = jobId });
        }
        j.Filaments = filaments;
        j.Booked = true;
    }

    // ---------------------------------------------------------------- Druck starten

    public async Task StartPrint(string printerId, string localPath, int plate, List<string?> slots, bool bedLeveling, bool flowCali,
        bool vibration, bool timelapse, Action<double> progress, TimeSpan? keepPending = null, Func<bool>? stillOk = null, Action? sending = null)
    {
        // Ein Start dauert (Hochladen); in der Zeit meldet der Drucker noch „bereit“. Ein zweiter Start (Zeitplan, Doppelklick)
        // würde dann mitlaufen, und der Drucker nähme nur einen davon.
        // „Belegt“: ein geplanter Druck, der genau dann fällig wird, wartet weiter, statt zu scheitern
        if (!_starting.TryAdd(printerId, 0)) throw new PrinterBusyException("Auf diesem Drucker wird gerade schon ein Druck gestartet.");
        try { await StartPrintCore(printerId, localPath, plate, slots, bedLeveling, flowCali, vibration, timelapse, progress, keepPending ?? TimeSpan.FromMinutes(15), stillOk, sending); }
        finally { _starting.TryRemove(printerId, out _); }
    }

    /// <summary>Der Drucker ist belegt: ein geplanter Druck wartet dann weiter, statt zu scheitern.</summary>
    public sealed class PrinterBusyException(string message) : InvalidOperationException(message);

    private static bool Busy(PrinterStatus st) => st.Stage is "RUNNING" or "PREPARE" or "PAUSE" or "SLICING";

    /// <summary>Startet gerade oder hat seinen Zustand nach dem Verbinden noch nicht gemeldet: er kann mitten im Druck sein.</summary>
    private static void NeedKnownStage(PrinterStatus st)
    {
        if (st.Stage == "BUSY") throw new PrinterBusyException("Der Drucker ist gerade beschäftigt.");
        if (st.Stage is "UNKNOWN" or "INIT" or "OFFLINE") throw new PrinterBusyException("Der Drucker hat seinen Zustand noch nicht gemeldet. Bitte gleich noch einmal versuchen.");
    }

    private const string OnlyWatched = "Für diesen Drucker ist „Nur mitlesen“ eingestellt. Befehle gehen erst mit „Mitlesen und steuern“.";

    /// <summary>„Nur mitlesen“ eingestellt? Das gibt es nur bei Bambu Lab.</summary>
    public static bool Watched(PrinterConfig cfg) => cfg.ReadOnly && IsBambu(cfg);

    public static void NeedControl(PrinterConfig cfg)
    {
        if (Watched(cfg)) throw new InvalidOperationException(OnlyWatched);
    }

    /// <summary>Auf „Nur mitlesen“ umgestellt: wartende Pläne gleich absagen, nicht erst zur Startzeit.</summary>
    public static void StopPlans(AppData d, PrinterConfig cfg)
    {
        if (Watched(cfg))
            foreach (var x in d.Scheduled.Where(x => x.PrinterId == cfg.Id && x.State == "waiting")) (x.State, x.Error) = ("failed", Tr.Message(OnlyWatched));
    }

    private async Task StartPrintCore(string printerId, string localPath, int plate, List<string?> slots, bool bedLeveling, bool flowCali,
        bool vibration, bool timelapse, Action<double> progress, TimeSpan keepPending, Func<bool>? stillOk, Action? sending)
    {
        var p = Get(printerId);
        NeedControl(p.Config);
        if (p.Link != "online") throw new InvalidOperationException("Der Drucker ist nicht verbunden.");
        // Ein beschäftigter Drucker ignoriert den Start; die Datei auf ihm würde trotzdem überschrieben
        if (Busy(p.Status())) throw new PrinterBusyException("Der Drucker ist gerade beschäftigt.");
        NeedKnownStage(p.Status());
        var name = Path.GetFileName(localPath);
        var bambu = p as BambuPrinter;
        if (bambu == null)
        {
            var can = p.Status().Caps.Files;
            if (!can.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException(Tr.T($"Dieser Drucker druckt nur G-Code ({string.Join(", ", can)}). Bitte im Slicer für ihn slicen und als G-Code speichern.",
                    $"This printer only prints G-code ({string.Join(", ", can)}). Slice for it in your slicer and save as G-code."));
        }
        else if (!name.EndsWith(".3mf", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Gedruckt werden können nur geslicte 3MF-Dateien (.gcode.3mf).");
        var info = _lib.InfoFor(localPath);
        if (bambu != null && !info.Sliced)
            throw new InvalidOperationException("Diese 3MF ist nicht geslict. Bitte in Bambu Studio slicen und als .gcode.3mf exportieren.");

        // Dateiname ohne Sonderzeichen, die die Druckerfirmware nicht mag
        var safe = Regex.Replace(name, @"[^\w\-. ()]", "_");
        var remote = await PrinterStorage.Upload(p.Config, localPath, "/" + safe, new Util.InlineProgress<double>(progress));

        // Das Hochladen kann Minuten dauern: inzwischen kann am Drucker ein anderer Druck laufen oder der PC geschlafen haben
        if (p.Link != "online") throw new IOException("Der Drucker ist nicht verbunden.");
        var st = p.Status();
        if (Busy(st)) throw new PrinterBusyException("Der Drucker ist gerade beschäftigt.");
        NeedKnownStage(st);
        if (stillOk != null && !stillOk()) throw new PrinterBusyException("Während des Hochladens hat sich etwas geändert. Der Start wird neu geprüft.");
        var trays = st.Ams.SelectMany(a => a.Trays).Concat(st.External).ToList();
        var mapping = new List<(int, int)>();
        foreach (var s in slots)
        {
            var t = trays.FirstOrDefault(x => x.Slot == s);
            if (t == null) mapping.Add((-1, -1));
            // Eine externe Spule: wie bisher; zwei (H2D/H3C): die eigene Kennung, sonst landen beide im selben Fach
            else if (t.Slot.StartsWith("ext:")) mapping.Add(st.External.Count > 1 ? (t.TrayId, 0) : (255, 0));
            else mapping.Add((t.AmsId, t.TrayId));
        }
        var useAms = slots.Any(s => s != null && s.StartsWith("ams:"));
        var note = new PendingStart { Name = safe, LocalPath = localPath, Plate = plate, Slots = slots, Keep = keepPending };
        _pending[printerId] = note;
        sending?.Invoke();
        try
        {
            if (bambu == null) await p.StartFile(remote);
            else await bambu.StartProject(remote, plate, mapping, useAms, bedLeveling, flowCali, vibration, timelapse, st.External.Count > 1, st.Ams.FirstOrDefault(a => a.Type == 5)?.Id);
        }
        // Abgelehnt (nicht bereit, Datei unlesbar): es läuft sicher nichts an
        catch (PrinterStorage.RejectedException)
        {
            _pending.TryRemove(new(printerId, note));
            throw;
        }
        // „Getrennt“ kommt auch, wenn die Verbindung erst nach dem Senden abriss: das zählt unten wie „keine Bestätigung“
        catch (Exception ex) when (ex is InvalidOperationException or MQTTnet.Exceptions.MqttClientNotConnectedException)
        {
            // Nie beim Drucker angekommen: Vormerkung weg, als Netzfehler weiter (ein geplanter Druck versucht es später noch einmal)
            _pending.TryRemove(new(printerId, note));
            throw new IOException("Der Drucker ist nicht verbunden.", ex);
        }
        catch (MQTTnet.Exceptions.MqttCommunicationException ex)
        {
            // Keine Bestätigung bekommen: der Befehl kann trotzdem angekommen sein (ein geplanter Druck bleibt „geschickt“)
            throw new TimeoutException("Der Drucker hat den Start nicht bestätigt.", ex);
        }
    }

    // ---------------------------------------------------------------- Videoaufnahme

    public static string RecordDir(Settings s) => s.RecordFolder is { Length: > 0 } f ? f
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Materialmanager Aufnahmen");

    private (string Key, string? Path, DateTime At) _ffCache;

    /// <summary>ffmpeg nur alle paar Minuten neu suchen: die Suche startet jedes installierte ffmpeg einmal
    /// (die Handy-Seite holt alle 4 Sekunden ein Bild).</summary>
    private string? ResolveFfmpeg()
    {
        var (mode, custom) = _store.Read(d => (d.Settings.FfmpegMode, d.Settings.FfmpegPath));
        var key = mode + "|" + custom;
        var c = _ffCache;
        if (c.Key == key && c.Path != null && DateTime.UtcNow - c.At < TimeSpan.FromMinutes(5) && File.Exists(c.Path)) return c.Path;
        var path = Util.Ffmpeg.Resolve(mode, custom, extract: true)?.Path;
        _ffCache = (key, path, DateTime.UtcNow);
        return path;
    }

    /// <summary>Startet eine Aufnahme. Läuft die Liveansicht, bekommt sie ihre Bilder danach aus der Aufnahme.</summary>
    public VideoFile StartRecording(string printerId, string? jobId, bool manual, int part = 1)
    {
        var p = Get(printerId);
        if (p.Link != "online") throw new InvalidOperationException("Der Drucker ist nicht verbunden.");
        var kind = p.CameraKind;
        if (kind == "none") throw new InvalidOperationException("Die Kamera ist für diesen Drucker ausgeschaltet.");
        lock (_recGate)
        {
            // Beim Beenden keine neue Aufnahme mehr: ffmpeg liefe sonst nach dem Programm weiter
            // (unter der Sperre, damit das Beenden jede schon begonnene sieht)
            if (_disposing) throw new InvalidOperationException("Das Programm wird gerade beendet.");
            if (_recs.ContainsKey(printerId)) throw new InvalidOperationException("Es läuft schon eine Aufnahme.");
            var s = _store.Read(d => d.Settings);
            // Sonst liefe sie bis zum nächsten stündlichen Aufräumen und würde dann abgebrochen
            if (FreeBytes(s) is { } free && free < Recordings.MinFreeBytes)
                throw new IOException("Auf dem Laufwerk der Aufnahmen sind weniger als 5 GB frei.");
            var jobName = jobId == null ? null : _store.Read(d => d.Jobs.FirstOrDefault(j => j.Id == jobId)?.Name);
            var stem = string.Join("_", (jobName != null ? Library.StripExt(jobName) + PrinterSuffix(printerId) : p.Config.Name).Split(Path.GetInvalidFileNameChars()));
            var dir = Directory.CreateDirectory(RecordDir(s)).FullName;
            var path = Library.Unique(Path.Combine(dir, $"{stem} {DateTime.Now:yyyy-MM-dd HH-mm}{(part > 1 ? $" Teil {part}" : "")}.mp4"));
            File.WriteAllBytes(path, []);   // Namen gleich belegen, damit ein zweiter Drucker ihn nicht auch bekommt

            // Erst die Aufnahme anlegen (scheitert z. B. ohne ffmpeg), dann die Liveansicht abgeben
            CameraStream cam;
            try { cam = p.OpenCamera(ResolveFfmpeg(), path); }
            catch { try { File.Delete(path); } catch { } throw; }
            var video = new VideoFile { Path = path, PrinterId = printerId, JobId = jobId, Manual = manual, Part = part };
            var session = new RecSession { Stream = cam, VideoId = video.Id, JobId = jobId, Manual = manual, Part = part };
            cam.Frame += f => { if (_liveViaRec.ContainsKey(printerId)) CameraFrame?.Invoke(printerId, f); };
            cam.Failed += e => OnRecordingFailed(printerId, session, e);
            CameraStream? live;
            // Im Kamera-Lock eintragen: eine gleichzeitig geöffnete Liveansicht sieht die Aufnahme und öffnet keine zweite Verbindung.
            // Lief die Liveansicht schon über die vorige Aufnahme (neuer Teil nach Aussetzer), bleibt sie dabei.
            lock (_camGate)
            {
                var wasLive = _cams.TryRemove(printerId, out live) | _liveViaRec.TryRemove(printerId, out _);
                _recs[printerId] = session;
                if (wasLive) _liveViaRec[printerId] = 0;
            }
            live?.Dispose();
            _store.Write(d => d.Videos.Add(video));
            cam.Start();
            Log.Info("Aufnahme", $"Start {path}");
            Notify?.Invoke("recording.changed", new { id = printerId, recording = true });
            EmitStatus(printerId);
            return video;
        }
    }

    /// <summary>Von Hand beendet: für diesen Druck nicht von selbst wieder anfangen.</summary>
    public void StopRecordingByUser(string printerId)
    {
        if (_recs.TryGetValue(printerId, out var rec) && rec.JobId is { } jid)
        {
            _recLost.TryRemove(jid, out _);
            // Auch nach einem Neustart des Programms (Update) mitten im Druck nicht wieder anfangen
            _store.Write(d => { if (d.Jobs.FirstOrDefault(j => j.Id == jid) is { } j) j.RecordStopped = true; });
        }
        StopRecording(printerId);
    }

    /// <summary>Beendet die Aufnahme eines Druckers; mit jobId nur, wenn sie zu diesem Druck gehört.</summary>
    public bool StopRecording(string printerId, string? jobId = null)
    {
        RecSession? rec;
        lock (_recGate)
        {
            if (!_recs.TryGetValue(printerId, out rec) || (jobId != null && rec.JobId != jobId)) return false;
            _recs.TryRemove(printerId, out _);
        }
        var watching = _liveViaRec.TryRemove(printerId, out _);
        rec.Stream.Dispose();
        CloseVideo(rec.VideoId);
        Notify?.Invoke("recording.changed", new { id = printerId, recording = false });
        EmitStatus(printerId);
        // Liveansicht ohne Unterbrechung weiter
        if (watching)
        {
            try { StartCamera(printerId); }
            catch (Exception ex) { CameraFailed?.Invoke(printerId, ex.Message); }
        }
        _ = Task.Run(CleanupRecordings);
        return true;
    }

    /// <summary>Schließt den Eintrag ab. true: die Aufnahme war leer und ist entfernt.</summary>
    private bool CloseVideo(string videoId)
    {
        // Datei außerhalb der Speichersperre ansehen: auf einem weggefallenen NAS hängt das bis zur Zeitüberschreitung
        var path = _store.Read(d => d.Videos.FirstOrDefault(v => v.Id == videoId)?.Path);
        if (path == null) return false;
        long? size = null;
        try { size = new FileInfo(path).Length; } catch { }
        // Leere Aufnahme (Kamera lieferte nichts): Datei weg. Nicht lesbar (NAS weg): Eintrag behalten, sonst wäre er verloren
        if (size == 0) try { File.Delete(path); } catch { }
        _store.Write(d =>
        {
            if (d.Videos.FirstOrDefault(v => v.Id == videoId) is not { } v) return;
            v.EndedAt = Now.Iso();
            if (size is { } n) v.Size = n;
            if (size == 0) d.Videos.Remove(v);
        });
        return size == 0;
    }

    /// <summary>Druck ist während des Startens einer Aufnahme zu Ende gegangen: mit dem üblichen Nachlauf beenden
    /// (wie beim Druckende, damit das fertige Teil noch drauf ist), statt den leeren Drucker weiter zu filmen.</summary>
    private bool StopIfJobOver(string printerId, string jobId)
    {
        if (_store.Read(d => d.Jobs.Any(j => j.Id == jobId && j.Result == "running"))) return false;
        var tail = Math.Clamp(_store.Read(d => d.Settings.RecordTailSec), 0, 300);
        _ = Task.Delay(TimeSpan.FromSeconds(tail)).ContinueWith(_ => StopRecording(printerId, jobId));
        return true;
    }

    /// <summary>Kamera ist während der Aufnahme abgebrochen: neuer Teil, solange der Druck läuft (höchstens 5 Teile).</summary>
    private void OnRecordingFailed(string printerId, RecSession session, string error)
    {
        lock (_recGate)
        {
            if (!_recs.TryGetValue(printerId, out var cur) || cur != session) return;
            _recs.TryRemove(printerId, out _);
        }
        session.Stream.Dispose();
        var empty = CloseVideo(session.VideoId);
        Log.Info("Aufnahme", $"Unterbrochen: {error}");
        var running = session.JobId != null && _store.Read(d => d.Jobs.Any(j => j.Id == session.JobId && j.Result == "running"));
        var emptyTries = 0;
        if (session.JobId is { } ej)
        {
            if (empty) emptyTries = _recEmpty.AddOrUpdate(ej, 1, (_, n) => n + 1);
            else _recEmpty.TryRemove(ej, out _);
        }
        var next = Recordings.Next(empty, session.Manual, running, session.Part, emptyTries);
        if (next == Recordings.AfterFailure.End && session.JobId is { } endJob) { _recLost.TryRemove(endJob, out _); _recEmpty.TryRemove(endJob, out _); }
        if (next == Recordings.AfterFailure.Rearm)
        {
            // Kamera gerade nicht erreichbar: still alle 2 Minuten neu versuchen (RearmRecording), ohne einen Teil zu verbrauchen
            _recLost[session.JobId!] = (session.Part, DateTime.Now);
            if (_liveViaRec.TryRemove(printerId, out _)) CameraFailed?.Invoke(printerId, error);
        }
        else if (next == Recordings.AfterFailure.NewPart)
        {
            _ = Task.Delay(5000).ContinueWith(__ =>
            {
                try
                {
                    // inzwischen fertig geworden? Dann nicht wieder anfangen
                    if (!session.Manual && !_store.Read(d => d.Jobs.Any(j => j.Id == session.JobId && j.Result == "running"))) return;
                    StartRecording(printerId, session.JobId, session.Manual, session.Part + 1);
                    if (!session.Manual && session.JobId is { } sj && StopIfJobOver(printerId, sj)) return;
                    Notify?.Invoke("toast", new { kind = "info", text = Tr.T("Kamera kurz unterbrochen, Aufnahme läuft in einem neuen Teil weiter", "Camera briefly interrupted, recording continues in a new part") });
                }
                catch (Exception ex)
                {
                    // Drucker gerade weg (WLAN): sobald er wieder druckend gemeldet wird, still neu versuchen
                    if (!session.Manual && session.JobId != null) _recLost[session.JobId] = (session.Part + 1, DateTime.Now);
                    Notify?.Invoke("toast", new { kind = "error", text = Tr.T("Videoaufnahme unterbrochen: ", "Video recording interrupted: ") + Tr.Message(ex.Message) });
                    if (_liveViaRec.TryRemove(printerId, out _)) CameraFailed?.Invoke(printerId, ex.Message);
                }
            });
        }
        else
        {
            Notify?.Invoke("toast", new { kind = "error", text = Tr.T("Videoaufnahme beendet: ", "Video recording stopped: ") + Tr.Message(error) });
            if (_liveViaRec.TryRemove(printerId, out _)) CameraFailed?.Invoke(printerId, error);
        }
        Notify?.Invoke("recording.changed", new { id = printerId, recording = false });
        EmitStatus(printerId);
    }

    private void EmitStatus(string printerId)
    {
        if (_printers.TryGetValue(printerId, out var p)) Emit(p, true);
    }

    /// <summary>Alte Aufnahmen weg: älter als die eingestellten Tage, dann die ältesten, bis die Größengrenze passt. Laufende bleiben.</summary>
    public int CleanupRecordings()
    {
        var s = _store.Read(d => d.Settings);
        var all = _store.Snapshot(d => d.Videos.ToList());
        // Laufend: was gerade aufnimmt, und frühere Teile eines Drucks, der noch läuft (Kamera kurz weg)
        var runningJobs = _store.Read(d => d.Jobs.Where(j => Recordings.StillRunning(j, DateTime.Now)).Select(j => j.Id).ToHashSet());
        var running = _recs.Values.Select(r => r.VideoId)
            .Concat(all.Where(v => v.JobId != null && runningJobs.Contains(v.JobId)).Select(v => v.Id)).ToHashSet();
        // Abgebrochene Aufnahmen (Absturz, Stromausfall, NAS weg beim Beenden) haben noch keine Größe: nachlesen,
        // sonst zählen sie nicht zur Grenze. Außerhalb der Speichersperre, ein NAS kann hängen.
        var sized = Recordings.MissingSizes(all, running, p => { try { return File.Exists(p) ? new FileInfo(p).Length : null; } catch { return null; } });
        if (sized.Count > 0)
        {
            _store.WriteQuiet(d =>
            {
                foreach (var (id, size) in sized)
                    if (d.Videos.FirstOrDefault(v => v.Id == id) is { } v) { v.Size = size; v.EndedAt ??= Now.Iso(); }
            });
            foreach (var (id, size) in sized) if (all.FirstOrDefault(v => v.Id == id) is { } v) v.Size = size;
        }
        DropStaleParts(s);
        var drop = Recordings.ToDelete(all, running, s.RecordKeepDays, s.RecordMaxGb, DateTime.Now);
        var ids = new HashSet<string>();
        foreach (var v in drop)
        {
            try
            {
                // Nur eigene Aufnahmen löschen; ein fremder Pfad verliert nur seinen Eintrag
                if (!Recordings.Deletable(v.Path)) { }
                else if (File.Exists(v.Path)) File.Delete(v.Path);
                // Aufnahmeordner gerade nicht erreichbar (NAS aus): Eintrag behalten, sonst bliebe die Datei für immer liegen
                else if (OfflineRecording(v.Path, s)) continue;
                ids.Add(v.Id);
            }
            catch (Exception ex) { Log.Info("Aufnahme", $"{v.Path}: {ex.Message}"); }   // z. B. gerade im Player offen: nächstes Mal
        }
        // Auch Einträge, deren Datei der Nutzer selbst gelöscht hat; nicht, wenn das ganze Laufwerk gerade fehlt
        var missing = all.Where(v => !running.Contains(v.Id) && !File.Exists(v.Path) && !OfflineRecording(v.Path, s)).Select(v => v.Id);
        ids.UnionWith(missing);
        if (ids.Count > 0)
        {
            _store.Write(d => d.Videos.RemoveAll(v => ids.Contains(v.Id)));
            Notify?.Invoke("recording.changed", new { });
        }
        // Erst nach dem Löschen alter Aufnahmen: das schafft vielleicht schon genug Platz
        StopIfDiskFull(s);
        return drop.Count(v => ids.Contains(v.Id));
    }

    /// <summary>Freier Platz auf dem Laufwerk der Aufnahmen; null, wenn nicht feststellbar (NAS-Freigabe, Laufwerk weg).</summary>
    private static long? FreeBytes(Settings s)
    {
        try { return new DriveInfo(Path.GetPathRoot(Library.Full(RecordDir(s)))!).AvailableFreeSpace; }
        catch { return null; }
    }

    /// <summary>Laufende Aufnahmen beenden, bevor sie das Laufwerk füllen (eine vergessene manuelle endet sonst nie).</summary>
    private void StopIfDiskFull(Settings s)
    {
        if (_recs.IsEmpty) return;
        // NAS-Freigabe ohne Laufwerksbuchstaben oder gerade weg: nicht raten
        if (FreeBytes(s) is not { } free || free >= Recordings.MinFreeBytes) return;
        var stopped = false;
        foreach (var id in _recs.Keys.ToList())
        {
            if (_recs.TryGetValue(id, out var r) && r.JobId != null) _recLost.TryRemove(r.JobId, out _);
            stopped |= StopRecording(id);
        }
        // Ein gleichzeitiges Aufräumen (nach dem Ende einer anderen Aufnahme) kann schon gemeldet haben
        if (stopped) Notify?.Invoke("toast", new { kind = "error", text = Tr.T("Videoaufnahme beendet: Auf dem Laufwerk sind weniger als 5 GB frei.", "Video recording stopped: less than 5 GB free on the drive.") });
    }

    /// <summary>Halbe Zeitraffer-Downloads (Programm während des Ladens beendet) wegräumen.</summary>
    private static void DropStaleParts(Settings s)
    {
        try
        {
            var dir = TimelapseDir(s);
            if (!Directory.Exists(dir)) return;
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.part"))
                if (Recordings.StalePart(f.Name, f.LastWriteTime, DateTime.Now)) try { f.Delete(); } catch { }
        }
        catch (Exception ex) { Log.Info("Zeitraffer", ex.Message); }
    }

    /// <summary>Liegt die Aufnahme im eingestellten Aufnahmeordner, und der ist gerade nicht erreichbar? Ein alter Ordner,
    /// den es nicht mehr gibt, zählt nicht: dessen Einträge gehen weg.</summary>
    public static bool OfflineRecording(string path, Settings s)
    {
        try
        {
            var root = Library.Full(RecordDir(s));
            // Erreichbarer Aufnahmeordner (nur ein Unterordner fehlt) oder alter Ordner: die Datei ist wirklich weg
            return Library.Full(path).StartsWith(Library.Sep(root), StringComparison.OrdinalIgnoreCase) && !Directory.Exists(root);
        }
        catch { return false; }
    }

    /// <summary>Bei mehreren Druckern kommt der Druckername in Aufnahme- und Zeitraffer-Namen (gleiche Datei auf zwei Druckern).</summary>
    private string PrinterSuffix(string printerId) =>
        _printers.Count > 1 && _printers.TryGetValue(printerId, out var p) ? " (" + p.Config.Name + ")" : "";

    public void DeleteRecording(string videoId)
    {
        if (_recs.Values.Any(r => r.VideoId == videoId)) throw new InvalidOperationException("Diese Aufnahme läuft noch.");
        var v = _store.Read(d => d.Videos.FirstOrDefault(x => x.Id == videoId)) ?? throw new InvalidOperationException("Die Aufnahme gibt es nicht mehr.");
        if (!Recordings.Deletable(v.Path)) { }   // fremder Pfad (alte Sicherung, von Hand geändert): nur den Eintrag entfernen
        else if (File.Exists(v.Path)) File.Delete(v.Path);
        else if (OfflineRecording(v.Path, _store.Read(d => d.Settings))) throw new DirectoryNotFoundException("Der Ordner der Aufnahme ist gerade nicht erreichbar.");
        _store.Write(d => d.Videos.RemoveAll(x => x.Id == videoId));
        Notify?.Invoke("recording.changed", new { });
    }

    // ---------------------------------------------------------------- Kamera

    // Start und Stopp der Liveansicht nie gleichzeitig: sonst bleibt ein unsichtbarer Strom bis zum Beenden offen
    private readonly object _camGate = new();
    private volatile bool _disposing;

    public void StartCamera(string printerId)
    {
        if (_disposing) return;
        var p = Get(printerId);
        lock (_camGate)
        {
            // Läuft eine Aufnahme, kommen die Bilder von dort (eine Verbindung zur Kamera genügt)
            if (_recs.ContainsKey(printerId))
            {
                _liveViaRec[printerId] = 0;
                return;
            }
            StopCamera(printerId);
            var kind = p.CameraKind;
            if (kind == "none") throw new InvalidOperationException("Die Kamera ist für diesen Drucker ausgeschaltet.");
            var cam = p.OpenCamera(kind == "rtsp" ? ResolveFfmpeg() : null);
            cam.Frame += f => CameraFrame?.Invoke(printerId, f);
            cam.Failed += e => { CameraFailed?.Invoke(printerId, e); StopCamera(printerId, cam); };
            _cams[printerId] = cam;
            cam.Start();
        }
    }

    public void StopCamera(string printerId) => StopCamera(printerId, null);

    /// <summary>only: nur genau diesen Strom beenden (ein Fehler des alten darf keinen neuen beenden).</summary>
    private void StopCamera(string printerId, CameraStream? only)
    {
        CameraStream? c;
        lock (_camGate)
        {
            if (only != null && (!_cams.TryGetValue(printerId, out var cur) || cur != only)) return;
            _liveViaRec.TryRemove(printerId, out _);
            _cams.TryRemove(printerId, out c);
        }
        c?.Dispose();
    }

    public void StopAllCameras()
    {
        // Auch Liveansichten, die ihre Bilder aus einer Aufnahme bekommen (die Aufnahme selbst läuft weiter)
        var ids = _cams.Keys.Concat(_liveViaRec.Keys).Distinct().ToList();
        foreach (var id in ids) StopCamera(id);
        // Die Oberfläche zeigt sonst weiter „Stoppen“ und das letzte Bild
        if (ids.Count > 0) CamerasStopped?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        _disposing = true;   // eine endende Aufnahme startet sonst die Liveansicht neu
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPower;
        _scheduleTimer.Dispose();   // nicht auf einen laufenden Durchgang warten, die Aufnahmen gehen vor
        StopAllCameras();
        List<string> recording;
        lock (_recGate) recording = _recs.Keys.ToList();
        foreach (var id in recording) StopRecording(id);
        foreach (var t in _emitTimers.Values) t.Dispose();
        foreach (var p in _printers.Values) await p.DisposeAsync();
        foreach (var l in _logs.Values) l.Dispose();
    }
}

/// <summary>Merkt sich je Schlüssel den zuletzt gestarteten Lauf; ein älterer erfährt so, dass er nicht mehr zählt.</summary>
public sealed class NewestRun
{
    private readonly ConcurrentDictionary<string, int> _runs = new();

    public Func<bool> Start(string key)
    {
        var run = _runs.AddOrUpdate(key, 1, (_, n) => n + 1);
        return () => _runs[key] == run;
    }
}
