using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Materialmanager.Data;
using Materialmanager.Files;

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
    }

    private readonly Store _store;
    private readonly Inventory _inv;
    private readonly Library _lib;
    private readonly ConcurrentDictionary<string, BambuPrinter> _printers = new();
    private readonly ConcurrentDictionary<string, PrinterStatus> _last = new();
    private readonly ConcurrentDictionary<string, DateTime> _lastEmit = new();
    private readonly ConcurrentDictionary<string, int> _lastPercent = new();
    private readonly ConcurrentDictionary<string, PendingStart> _pending = new();
    private readonly ConcurrentDictionary<string, CameraStream> _cams = new();
    private readonly ConcurrentDictionary<string, System.Threading.Timer> _emitTimers = new();
    private readonly object _jobGate = new();
    private readonly object _enrichGate = new();

    public event Action<PrinterStatus>? StatusChanged;
    public event Action<string, object>? Notify;           // (Ereignis, Daten)
    public event Action<string, byte[]>? CameraFrame;
    public event Action<string, string>? CameraFailed;

    public PrinterManager(Store store, Inventory inv, Library lib)
    {
        _store = store;
        _inv = inv;
        _lib = lib;
    }

    public void ApplyConfigs()
    {
        var cfgs = _store.Snapshot(d => d.Printers);
        foreach (var id in _printers.Keys.Except(cfgs.Select(c => c.Id)).ToList())
            if (_printers.TryRemove(id, out var gone)) _ = gone.DisposeAsync();
        foreach (var cfg in cfgs)
        {
            if (_printers.TryGetValue(cfg.Id, out var p))
            {
                var o = p.Config;
                if (o.Host == cfg.Host && o.Serial == cfg.Serial && o.AccessCode == cfg.AccessCode && o.Enabled == cfg.Enabled)
                {
                    o.Name = cfg.Name; o.Model = cfg.Model; o.Camera = cfg.Camera;
                    Emit(p, true);
                    continue;
                }
                _printers.TryRemove(cfg.Id, out _);
                _ = p.DisposeAsync();
                StopCamera(cfg.Id);
            }
            var np = new BambuPrinter(cfg);
            np.Updated += x => Emit(x, false);
            _printers[cfg.Id] = np;
            np.Start();
            Emit(np, true);
        }
    }

    public List<PrinterStatus> All() => _printers.Values.Select(p => Enrich(p.Status())).ToList();

    public BambuPrinter Get(string id) =>
        _printers.TryGetValue(id, out var p) ? p : throw new InvalidOperationException("Diesen Drucker gibt es nicht.");

    // ---------------------------------------------------------------- Statusmeldungen

    private void Emit(BambuPrinter p, bool force)
    {
        var id = p.Config.Id;
        var now = DateTime.UtcNow;
        var last = _lastEmit.GetValueOrDefault(id);
        if (!force && (now - last).TotalMilliseconds < 300)
        {
            // gebündelt nachliefern
            _emitTimers.GetOrAdd(id, _ => new System.Threading.Timer(_ => Emit(p, true), null, Timeout.Infinite, Timeout.Infinite))
                .Change(320, Timeout.Infinite);
            return;
        }
        _lastEmit[id] = now;
        PrinterStatus st;
        try
        {
            st = p.Status();
            Track(p, st);
            st = Enrich(st);
        }
        catch (Exception ex)
        {
            Log.Error("Status", ex);
            return;
        }
        _last[id] = st;
        StatusChanged?.Invoke(st);
    }

    /// <summary>Spulen den AMS-Fächern zuordnen (RFID automatisch, sonst gespeicherte Verknüpfung).</summary>
    private PrinterStatus Enrich(PrinterStatus st)
    {
        // Läuft aus dem Druckerempfang und aus der Statusabfrage; nie gleichzeitig, sonst entstehen RFID-Spulen doppelt.
        lock (_enrichGate) return EnrichLocked(st);
    }

    private PrinterStatus EnrichLocked(PrinterStatus st)
    {
        var trays = st.Ams.SelectMany(a => a.Trays).Concat(st.External).ToList();
        if (st.Link != "online" || trays.Count == 0) return st;
        var s = _store.Read(d => d.Settings);
        var printing = st.Stage is "RUNNING" or "PREPARE" or "PAUSE";
        var changes = new List<Action<AppData>>();
        var created = new List<string>();

        var snapshot = _store.Read(d => (
            Links: d.SlotLinks.Where(l => l.PrinterId == st.Id).Select(l => (l.Slot, l.SpoolId, l.Fingerprint)).ToList(),
            Spools: d.Spools.Select(x => (x.Id, x.RfidUuid, x.Remaining, x.NetWeight, x.Status)).ToList()));

        foreach (var t in trays)
        {
            var link = snapshot.Links.FirstOrDefault(l => l.Slot == t.Slot);
            if (t.Empty)
            {
                if (link.SpoolId != null) changes.Add(d => d.SlotLinks.RemoveAll(l => l.PrinterId == st.Id && l.Slot == t.Slot));
                continue;
            }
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
                            d.SlotLinks.RemoveAll(l => l.PrinterId == st.Id && (l.Slot == t.Slot || l.SpoolId == sid));
                            d.SlotLinks.Add(new SlotLink { PrinterId = st.Id, Slot = t.Slot, SpoolId = sid, Fingerprint = t.Fingerprint });
                        });
                    }
                    // Restmenge aus dem RFID-Chip übernehmen (nur wenn gewünscht und kein Druck läuft)
                    if (s.UseRfidRemain && !printing && t.Remain >= 0)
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
                                if (sp.Status != "archived") sp.Status = grams <= 0.5 ? "empty" : "active";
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
                if (!string.IsNullOrEmpty(link.Fingerprint) && link.Fingerprint != t.Fingerprint)
                    changes.Add(d => d.SlotLinks.RemoveAll(l => l.PrinterId == st.Id && l.Slot == t.Slot));
                else if (snapshot.Spools.Any(x => x.Id == link.SpoolId))
                    t.SpoolId = link.SpoolId;
            }
        }
        if (changes.Count > 0)
            _store.Write(d => { foreach (var c in changes) c(d); });
        if (created.Count > 0)
            Notify?.Invoke("toast", new { kind = "info", text = $"Neue Bambu-Spule erkannt und angelegt: {string.Join(", ", created)}" });
        return st;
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

    private void Track(BambuPrinter p, PrinterStatus st)
    {
        if (st.Link != "online" || st.Stage == "UNKNOWN") return;
        var printing = st.Stage is "RUNNING" or "PREPARE" or "PAUSE" or "SLICING";
        lock (_jobGate)
        {
            var running = _store.Read(d => d.Jobs.FirstOrDefault(j => j.PrinterId == st.Id && j.Result == "running")?.Id);
            var runningName = running == null ? null : _store.Read(d => d.Jobs.First(j => j.Id == running).Name);

            if (printing && !string.IsNullOrWhiteSpace(st.File))
            {
                _lastPercent[st.Id] = st.Percent;
                if (running != null && !string.Equals(runningName, st.File, StringComparison.OrdinalIgnoreCase))
                {
                    Finish(running, "cancelled", st);
                    running = null;
                }
                if (running == null) StartJob(p, st);
                return;
            }
            if (!printing && running != null)
            {
                var result = st.Stage switch { "FINISH" => "finished", "FAILED" => "failed", _ => "cancelled" };
                Finish(running, result, st);
            }
        }
    }

    private void StartJob(BambuPrinter p, PrinterStatus st)
    {
        _pending.TryRemove(st.Id, out var pend);
        if (pend != null && (DateTime.Now - pend.At).TotalHours > 6) pend = null;
        if (pend != null && !string.Equals(Library.StripExt(pend.Name), Library.StripExt(st.File), StringComparison.OrdinalIgnoreCase)) pend = null;

        var plate = 1;
        var m = Regex.Match(st.GcodeFile ?? "", @"plate_(\d+)\.gcode", RegexOptions.IgnoreCase);
        if (m.Success) plate = int.Parse(m.Groups[1].Value);
        if (pend != null) plate = pend.Plate;

        var local = pend?.LocalPath ?? _lib.FindByName(st.File);
        var job = new PrintJob
        {
            Name = st.File,
            FilePath = local,
            PrinterId = st.Id,
            Plate = plate,
            Thumb = local != null ? _lib.ThumbUrlFor(local) : null,
        };
        if (local != null) FillFilaments(job, local, st, pend);
        _store.Write(d =>
        {
            d.Jobs.Add(job);
            if (d.Jobs.Count > 3000) d.Jobs.RemoveRange(0, d.Jobs.Count - 3000);
        });
        Notify?.Invoke("job.started", new { id = job.Id, name = job.Name, printer = st.Name });

        // Druck wurde z. B. aus Bambu Studio gestartet: 3MF vom Drucker holen, um den Verbrauch zu kennen
        if (local == null) _ = FetchJobFileFromPrinter(p.Config, job.Id, st);
    }

    private void FillFilaments(PrintJob job, string local, PrinterStatus st, PendingStart? pend)
    {
        try
        {
            var info = _lib.InfoFor(local);
            var plate = info.Plates.FirstOrDefault(x => x.Index == job.Plate) ?? info.Plates.FirstOrDefault(x => x.Sliced);
            if (plate == null) return;
            var trays = st.Ams.SelectMany(a => a.Trays).Concat(st.External).Where(t => !t.Empty).ToList();
            var used = new HashSet<string>();
            foreach (var f in plate.Filaments.Where(f => f.Grams > 0 || plate.Filaments.Count == 1))
            {
                var jf = new JobFilament { Index = f.Id, Type = f.Type, Color = f.Color, Grams = Math.Round(f.Grams, 2) };
                string? slot = null;
                if (pend != null && f.Id - 1 >= 0 && f.Id - 1 < pend.Slots.Count) slot = pend.Slots[f.Id - 1];
                slot ??= BestTray(trays, f, used)?.Slot;
                if (slot != null)
                {
                    used.Add(slot);
                    jf.Slot = slot;
                    var link = _store.Read(d => d.SlotLinks.FirstOrDefault(l => l.PrinterId == st.Id && l.Slot == slot)?.SpoolId);
                    jf.SpoolId = link ?? trays.FirstOrDefault(t => t.Slot == slot)?.SpoolId;
                }
                job.Filaments.Add(jf);
            }
        }
        catch (Exception ex) { Log.Error("Job", ex); }
    }

    /// <summary>Passendes Fach für ein Projektfilament: gleicher Typ, ähnlichste Farbe.</summary>
    public static TrayState? BestTray(List<TrayState> trays, FilamentUse f, HashSet<string> used)
    {
        return trays
            .Where(t => !used.Contains(t.Slot))
            .Select(t => (t, score: (SameType(t.Type, f.Type) ? 0 : 1000) + Catalog.ColorDistance(t.Color, f.Color)))
            .Where(x => x.score < 1000 + 60)
            .OrderBy(x => x.score)
            .Select(x => x.t)
            .FirstOrDefault();
    }

    private static bool SameType(string a, string b)
    {
        static string N(string s) => s.ToUpperInvariant().Replace("-", "").Replace(" ", "");
        return N(a) == N(b) || N(a).StartsWith(N(b)) || N(b).StartsWith(N(a));
    }

    private async Task FetchJobFileFromPrinter(PrinterConfig cfg, string jobId, PrinterStatus st)
    {
        var dir = Directory.CreateDirectory(Path.Combine(AppPaths.Local, "vom-drucker")).FullName;
        var stem = Library.StripExt(st.File);
        foreach (var remote in new[] { $"/cache/{stem}.gcode.3mf", $"/cache/{stem}.3mf", $"/{stem}.gcode.3mf", $"/{stem}.3mf", $"/model/{stem}.gcode.3mf" })
        {
            var local = Path.Combine(dir, Path.GetFileName(remote));
            try
            {
                await PrinterStorage.Download(cfg, remote, local);
                if (!File.Exists(local) || new FileInfo(local).Length == 0) continue;
                var job = _store.Snapshot(d => d.Jobs.FirstOrDefault(j => j.Id == jobId));
                if (job == null) return;
                job.Filaments.Clear();
                FillFilaments(job, local, st, null);
                var thumb = ModelReader.Thumbnail(local, job.Plate) ?? ModelReader.Thumbnail(local);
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
                    if (j == null) return;
                    j.Filaments = job.Filaments;
                    if (j.Plate <= 0) j.Plate = 1;
                    j.Thumb ??= thumbUrl;
                });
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

    private void Finish(string jobId, string result, PrinterStatus st)
    {
        PrintJob? job = null;
        _store.Write(d =>
        {
            var j = d.Jobs.FirstOrDefault(x => x.Id == jobId);
            if (j == null) return;
            j.Result = result;
            j.EndedAt = Now.Iso();
            if (DateTime.TryParse(j.StartedAt, out var started)) j.DurationSec = (int)(DateTime.Now - started).TotalSeconds;
            // Abgebrochene Drucke: nur den gedruckten Anteil ansetzen
            if (result != "finished")
            {
                var pct = _lastPercent.GetValueOrDefault(st.Id, 0) / 100.0;
                foreach (var f in j.Filaments) f.Grams = Math.Round(f.Grams * pct, 2);
            }
            if (j.FilePath != null)
            {
                var n = d.FileNotes.FirstOrDefault(x => x.Path.Equals(j.FilePath, StringComparison.OrdinalIgnoreCase));
                if (n == null && result == "finished") d.FileNotes.Add(n = new FileNote { Path = j.FilePath });
                if (n != null && result == "finished") { n.Printed++; n.LastPrinted = Now.Iso(); }
            }
            job = j;
        });
        if (job == null) return;
        var mode = _store.Read(d => d.Settings.UsageBooking);
        var hasUsage = job.Filaments.Any(f => f.Grams > 0);
        if (mode == "auto" && hasUsage && job.Filaments.All(f => f.SpoolId != null || f.Grams <= 0))
        {
            Book(job.Id, job.Filaments);
            Notify?.Invoke("toast", new { kind = "ok", text = $"Verbrauch für „{job.Name}“ gebucht: {job.Filaments.Sum(f => f.Grams):0} g" });
        }
        else if (mode != "off" && hasUsage)
        {
            Notify?.Invoke("job.review", new { id = job.Id });
        }
        Notify?.Invoke("job.ended", new { id = job.Id, name = job.Name, result, printer = st.Name });

        // Fertige Drucke aus der Warteschlange ins Archiv legen
        if (result == "finished" && job.FilePath != null && _store.Read(d => d.Settings.ArchiveAfterPrint) && _lib.LocationOf(job.FilePath) == "queue")
        {
            try
            {
                var moved = _lib.Archive(job.FilePath);
                _store.Write(d => { var j = d.Jobs.FirstOrDefault(x => x.Id == job.Id); if (j != null) j.FilePath = moved; });
            }
            catch (Exception ex) { Log.Error("Archiv", ex); }
        }
    }

    /// <summary>Bucht alle Filamente eines Drucks in einem Schritt: entweder alles oder nichts.</summary>
    public void Book(string jobId, List<JobFilament> filaments) => _store.Write(d => BookIn(d, jobId, filaments));

    public static void BookIn(AppData d, string jobId, List<JobFilament> filaments)
    {
        var j = d.Jobs.FirstOrDefault(x => x.Id == jobId) ?? throw new InvalidOperationException("Druckauftrag nicht gefunden.");
        if (j.Booked) throw new InvalidOperationException("Der Verbrauch dieses Drucks ist schon gebucht.");
        var book = filaments.Where(f => f.SpoolId != null && f.Grams > 0).ToList();
        if (book.Any(f => d.Spools.All(s => s.Id != f.SpoolId)))
            throw new InvalidOperationException("Eine der gewählten Spulen gibt es nicht mehr. Bitte neu zuordnen.");
        foreach (var f in book) Inventory.ConsumeIn(d, f.SpoolId!, f.Grams, "print", j.Name, jobId);
        j.Filaments = filaments;
        j.Booked = true;
    }

    // ---------------------------------------------------------------- Druck starten

    public async Task StartPrint(string printerId, string localPath, int plate, List<string?> slots, bool bedLeveling, bool flowCali,
        bool vibration, bool timelapse, Action<double> progress)
    {
        var p = Get(printerId);
        if (p.Link != "online") throw new InvalidOperationException("Der Drucker ist nicht verbunden.");
        var name = Path.GetFileName(localPath);
        if (!name.EndsWith(".3mf", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Gedruckt werden können nur geslicte 3MF-Dateien (.gcode.3mf).");
        var info = _lib.InfoFor(localPath);
        if (!info.Sliced)
            throw new InvalidOperationException("Diese 3MF ist nicht geslict. Bitte in Bambu Studio slicen und als .gcode.3mf exportieren.");

        // Dateiname ohne Sonderzeichen, die die Druckerfirmware nicht mag
        var safe = Regex.Replace(name, @"[^\w\-. ()]", "_");
        await PrinterStorage.Upload(p.Config, localPath, "/" + safe, new Progress<double>(progress));

        var st = p.Status();
        var trays = st.Ams.SelectMany(a => a.Trays).Concat(st.External).ToList();
        var mapping = new List<(int, int)>();
        foreach (var s in slots)
        {
            var t = trays.FirstOrDefault(x => x.Slot == s);
            if (t == null) mapping.Add((-1, -1));
            else if (t.Slot.StartsWith("ext:")) mapping.Add((255, 0));
            else mapping.Add((t.AmsId, t.TrayId));
        }
        var useAms = slots.Any(s => s != null && s.StartsWith("ams:"));
        _pending[printerId] = new PendingStart { Name = safe, LocalPath = localPath, Plate = plate, Slots = slots };
        await p.StartProject("/" + safe, plate, mapping, useAms, bedLeveling, flowCali, vibration, timelapse);
    }

    // ---------------------------------------------------------------- Kamera

    public void StartCamera(string printerId)
    {
        var p = Get(printerId);
        StopCamera(printerId);
        var kind = BambuPrinter.CameraKindFor(p.Config, p.RawSnapshot()["print"] as System.Text.Json.Nodes.JsonObject);
        if (kind == "none") throw new InvalidOperationException("Die Kamera ist für diesen Drucker ausgeschaltet.");
        string? ff = null;
        if (kind != "jpeg")
        {
            var (mode, custom) = _store.Read(d => (d.Settings.FfmpegMode, d.Settings.FfmpegPath));
            ff = Util.Ffmpeg.Resolve(mode, custom, extract: true)?.Path;
        }
        var cam = new CameraStream(p.Config, kind, ff);
        cam.Frame += f => CameraFrame?.Invoke(printerId, f);
        cam.Failed += e => { CameraFailed?.Invoke(printerId, e); StopCamera(printerId); };
        _cams[printerId] = cam;
        cam.Start();
    }

    public void StopCamera(string printerId)
    {
        if (_cams.TryRemove(printerId, out var c)) c.Dispose();
    }

    public void StopAllCameras()
    {
        foreach (var id in _cams.Keys.ToList()) StopCamera(id);
    }

    public async ValueTask DisposeAsync()
    {
        StopAllCameras();
        foreach (var t in _emitTimers.Values) t.Dispose();
        foreach (var p in _printers.Values) await p.DisposeAsync();
    }
}
