using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Util;

namespace Materialmanager.Printer;

/// <summary>Drucker mit Klipper über Moonraker (Voron, Creality K1/K2, Qidi, Sovol, Elegoo Neptune 4, Flsun, Anycubic Kobra …).</summary>
public sealed class MoonrakerPrinter(PrinterConfig cfg) : HttpPrinter(cfg)
{
    private JsonObject? _query;       // was es an diesem Drucker gibt und abgefragt wird
    private JsonObject _info = new();
    private JsonNode? _meta;
    private string _metaFor = "";
    private DateTime _metaAt;
    private bool _wasActive;
    private DateTime _infoAt;

    protected override async Task<JsonObject> Poll(bool first, CancellationToken ct)
    {
        // Angaben, die sich kaum ändern: beim Verbinden und alle 5 Minuten (Kamera eingerichtet, printer.cfg geändert)
        if (first || _query == null || DateTime.UtcNow - _infoAt > TimeSpan.FromMinutes(5)) await Inspect(ct);
        if (_query == null) return new JsonObject { ["info"] = _info.DeepClone() };
        JsonObject? status;
        try
        {
            var r = await Http!.Send(HttpMethod.Post, "printer/objects/query", () => new StringContent(new JsonObject { ["objects"] = _query.DeepClone() }.ToJsonString(), System.Text.Encoding.UTF8, "application/json"), null, PrinterHttp.Short, ct);
            using (r) status = Js.Obj((await PrinterHttp.Read(r, ct))?["result"]?["status"]);
        }
        // Klipper startet neu oder ist abgestürzt, Moonraker antwortet weiter
        catch (PrinterStorage.RejectedException ex) when (ex.Status is not (401 or 403))
        {
            _query = null;
            await Inspect(ct);
            return new JsonObject { ["info"] = _info.DeepClone() };
        }
        // Eben verbunden, eine Lücke hinter uns (PC schlief) oder ein Druck zu Ende: den Verlauf des Druckers abgleichen
        if (first || DateTime.UtcNow - _polledAt > TimeSpan.FromMinutes(2)) HistoryDue = true;
        _polledAt = DateTime.UtcNow;
        var file = Js.Str(status?["print_stats"]?["filename"]) ?? "";
        // Neu lesen auch bei jedem neuen Druck (Datei unter gleichem Namen ersetzt) und solange Moonraker sie noch nicht ausgewertet hat
        var active = Js.Str(status?["print_stats"]?["state"]) is "printing" or "paused";
        var again = active && (!_wasActive || _meta == null && DateTime.UtcNow - _metaAt > TimeSpan.FromSeconds(15));
        if (_wasActive && !active) HistoryDue = true;
        _wasActive = active;
        if (file != _metaFor || again)
        {
            _meta = file.Length == 0 ? null : (await Http!.TryGet("server/files/metadata?filename=" + Uri.EscapeDataString(file), ct))?["result"];
            (_metaFor, _metaAt) = (file, DateTime.UtcNow);
        }
        return new JsonObject { ["info"] = _info.DeepClone(), ["status"] = status?.DeepClone(), ["meta"] = Slim(_meta) };
    }

    private DateTime _polledAt = DateTime.UtcNow;
    /// <summary>Der eigene Verlauf des Druckers wäre abzugleichen.</summary>
    public bool HistoryDue { get; set; }

    /// <summary>Verlauf des Druckers und seine Uhr. null, wenn er keinen führt.</summary>
    /// <param name="mark">Schon abgeglichen bis zu diesem Druckende. Ein langer Druck kann eine Woche davor begonnen haben.</param>
    public async Task<(List<PastPrint> Prints, double Clock)?> History(double mark, CancellationToken ct = default)
    {
        var all = new List<PastPrint>();
        const int page = 100;
        // Seitenweise, neueste zuerst; mehr als 3000 Drucke hält auch unser Verlauf nicht
        for (var start = 0; ; start += page)
        {
            // Vor dem ersten Abgleich gibt es nichts nachzutragen, da zählen nur die Uhr und der neueste Eintrag
            var query = mark > 0 ? $"limit={page}&start={start}&order=desc&since={(long)Math.Max(0, mark - 7 * 86400)}" : "limit=1&order=desc";
            HttpResponseMessage r;
            try { r = await Online().Send(HttpMethod.Get, "server/history/list?" + query, null, null, TimeSpan.FromSeconds(20), ct); }
            catch (PrinterStorage.RejectedException) { return null; }
            using var _ = r;
            // Geht die Uhr des Druckers falsch, verrät es die Zeit seiner Antwort
            var clock = r.Headers.Date ?? DateTimeOffset.UtcNow;
            var skew = DateTimeOffset.UtcNow - clock;
            if (skew.Duration() < TimeSpan.FromSeconds(10)) skew = TimeSpan.Zero;
            var result = (await PrinterHttp.Read(r, ct))?["result"];
            // Kam inzwischen ein neuer dazu, rutscht der letzte der vorigen Seite noch einmal herein
            all.AddRange(PrinterHistory.Read(result, skew).Where(x => !all.Any(y => y.EndMark == x.EndMark && y.File == x.File)));
            if (mark <= 0 || (result?["jobs"] as JsonArray)?.Count is not >= page || start >= 29 * page) return (all, clock.ToUnixTimeMilliseconds() / 1000.0);
        }
    }

    /// <summary>Die Vorschaubilder stecken in manchen Fassungen im Text und machten jede Meldung riesig.</summary>
    private static JsonNode? Slim(JsonNode? meta)
    {
        if (meta?.DeepClone() is not JsonObject o) return null;
        o.Remove("thumbnails");
        return o;
    }

    private async Task Inspect(CancellationToken ct)
    {
        var server = (await Http!.Get("server/info", ct))?["result"];
        if (server == null) throw new PrinterStorage.RejectedException("Unter dieser Adresse antwortet etwas anderes. Bitte Drucksystem, Adresse und Port prüfen.");
        var printer = (await Http.TryGet("printer/info", ct))?["result"];
        _info = new JsonObject
        {
            ["klippy"] = Js.Str(server["klippy_state"]) ?? "",
            ["message"] = Js.Str(printer?["state_message"]),
            ["version"] = Js.Str(printer?["software_version"]),
        };
        _infoAt = DateTime.UtcNow;
        var names = ((await Http.TryGet("printer/objects/list", ct))?["result"]?["objects"] as JsonArray)?.Select(x => x?.ToString() ?? "").ToList() ?? [];
        // Klipper startet gerade: die Liste ist noch leer oder unvollständig
        if (names.Count == 0 || Js.Str(server["klippy_state"]) == "startup") { _query = null; return; }
        if (!names.Contains("print_stats")) _infoAt -= TimeSpan.FromSeconds(285);   // in 15 Sekunden noch einmal nachsehen
        _query = QueryFor(names);
        // Nur die Düsendurchmesser aus der großen Druckerdatei
        var tools = _query.Select(x => x.Key).Where(IsTool).ToList();
        var settings = (await Http.TryGet("printer/objects/query?configfile=settings", ct))?["result"]?["status"]?["configfile"]?["settings"];
        _info["nozzles"] = new JsonArray(tools.Select(t => (JsonNode?)JsonValue.Create(Js.Num(settings?[t]?["nozzle_diameter"]))).ToArray());
        FoundCamera = PickCamera((await Http.TryGet("server/webcams/list", ct))?["result"]?["webcams"] as JsonArray, Http.Base);
    }

    private const long MaxRead = 250_000_000;
    private static bool IsTool(string name) => Regex.IsMatch(name, @"^extruder\d*$");
    private static readonly Regex LightName = new(@"^(?:output_pin|led|neopixel|dotstar|pca9533|pca9632)\s+\S*(?:light|lamp|led|licht)\S*$", RegexOptions.IgnoreCase);
    private static readonly Regex ChamberName = new(@"^(?:heater_generic|temperature_sensor|temperature_fan)\s+\S*(?:chamber|enclosure|bauraum)\S*$", RegexOptions.IgnoreCase);

    /// <summary>Abfrage aus den Objekten, die dieser Drucker kennt.</summary>
    public static JsonObject QueryFor(IReadOnlyList<string> names)
    {
        var q = new JsonObject();
        void Add(string name, params string[] fields)
        {
            if (names.Contains(name) && !q.ContainsKey(name)) q[name] = new JsonArray(fields.Select(f => (JsonNode?)JsonValue.Create(f)).ToArray());
        }
        Add("webhooks", "state", "state_message");
        Add("print_stats", "state", "filename", "print_duration", "total_duration", "message", "info");
        Add("virtual_sdcard", "progress");
        Add("display_status", "progress");
        Add("gcode_move", "speed_factor", "gcode_position");
        Add("toolhead", "extruder");
        Add("heater_bed", "temperature", "target");
        Add("fan", "speed");
        Add("exclude_object", "objects", "excluded_objects");
        foreach (var n in names.Where(IsTool).OrderBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal)) Add(n, "temperature", "target");
        if (names.FirstOrDefault(n => ChamberName.IsMatch(n)) is { } chamber) Add(chamber, "temperature");
        if (names.Where(n => LightName.IsMatch(n)).OrderBy(n => n.StartsWith("output_pin", StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault() is { } light) Add(light, light.StartsWith("output_pin", StringComparison.OrdinalIgnoreCase) ? "value" : "color_data");
        return q;
    }

    /// <summary>Erste eingeschaltete Kamera, die Bilder über HTTP liefert (WebRTC und HLS kann das Programm nicht zeigen, dort das Einzelbild).</summary>
    public static CameraSource? PickCamera(JsonArray? cams, Uri printer)
    {
        foreach (var c in cams?.OfType<JsonObject>() ?? [])
        {
            if (Js.Bool(c["enabled"]) == false) continue;
            var service = Js.Str(c["service"]) ?? "";
            var stream = service.Length == 0 || service.Contains("mjpeg", StringComparison.OrdinalIgnoreCase) ? HttpPrinter.CameraUrl(Js.Str(c["stream_url"]), printer) : null;
            var still = HttpPrinter.CameraUrl(Js.Str(c["snapshot_url"]), printer);
            if (stream != null || still != null)
                return new(stream, still, Js.Int(c["rotation"]) ?? 0, Js.Bool(c["flip_horizontal"]) == true, Js.Bool(c["flip_vertical"]) == true);
        }
        return null;
    }

    protected override PrinterStatus Read(JsonObject raw, PrinterConfig cfg) => Parse(raw, cfg);

    public static PrinterStatus Parse(JsonObject raw, PrinterConfig cfg)
    {
        var s = new PrinterStatus { Caps = new PrinterCaps { Speed = "percent", Files = [".gcode"] }, Firmware = Js.Str(raw["info"]?["version"]) };
        if (raw["status"] is not JsonObject st)
        {
            s.External = SpoolSlots(cfg, 1);
            if (raw["info"] == null) return s;
            s.Stage = "OFFLINE";
            s.PrintErrorText = Js.Str(raw["info"]!["message"]) is { Length: > 0 } m ? m.Trim() : Tr.T("Klipper läuft auf dem Drucker gerade nicht.", "Klipper is not running on the printer right now.");
            return s;
        }
        var ps = st["print_stats"];
        var meta = raw["meta"];
        var file = Js.Str(ps?["filename"]) ?? "";
        (s.GcodeFile, s.File) = (file, file[(file.LastIndexOf('/') + 1)..]);
        var spent = Js.Num(ps?["print_duration"]) ?? 0;
        var state = Js.Str(ps?["state"]) ?? "";
        (s.Stage, s.Cancelled) = state switch
        {
            "printing" => (spent <= 0 ? "PREPARE" : "RUNNING", false),
            "paused" => ("PAUSE", false),
            "complete" => ("FINISH", false),
            "error" => ("FAILED", false),
            "cancelled" => ("FAILED", true),
            "standby" => ("IDLE", false),
            _ => ("UNKNOWN", false),
        };
        if (state == "error") s.PrintErrorText = Js.Str(ps?["message"]) is { Length: > 0 } msg ? msg.Trim() : null;
        // Notaus oder Fehler: der Druck, der lief, ist damit zu Ende; sonst ist er nur nicht bereit
        if (Js.Str(st["webhooks"]?["state"]) is { } hook and not "ready")
        {
            s.Stage = state is "printing" or "paused" or "error" ? "FAILED" : "OFFLINE";
            s.PrintErrorText = Js.Str(st["webhooks"]?["state_message"])?.Trim() ?? hook;
        }

        // Immer die Stelle in der Datei: display_status zählt nach M73 (Zeit) und fällt in der Pause auf die Dateistelle zurück.
        // Der Wert spränge danach zurück, und das hieße „neuer Druck derselben Datei“
        var part = Math.Clamp(Js.Num(st["virtual_sdcard"]?["progress"]) ?? Js.Num(st["display_status"]?["progress"]) ?? 0, 0, 1);
        s.Percent = s.Stage == "FINISH" ? 100 : (int)(part * 100);
        if (s.Stage is "RUNNING" or "PAUSE" or "PREPARE") s.RemainingMin = Remaining(part, spent, Js.Num(meta?["estimated_time"]));

        s.TotalLayers = Js.Int(ps?["info"]?["total_layer"]) ?? Js.Int(meta?["layer_count"]) ?? Layers(Js.Num(meta?["object_height"]), meta);
        s.Layer = Js.Int(ps?["info"]?["current_layer"]) ?? (s.Stage is "RUNNING" or "PAUSE" ? Layers(Js.Num((st["gcode_move"]?["gcode_position"] as JsonArray)?.ElementAtOrDefault(2)), meta) : 0);
        if (s.TotalLayers > 0) s.Layer = Math.Min(s.Layer, s.TotalLayers);

        var tools = st.Select(x => x.Key).Where(IsTool).ToList();
        var active = Js.Str(st["toolhead"]?["extruder"]) is { Length: > 0 } a && tools.Contains(a) ? a : tools.FirstOrDefault() ?? "";
        s.Nozzle = Js.Num(st[active]?["temperature"]);
        s.NozzleTarget = Js.Num(st[active]?["target"]);
        var sizes = (raw["info"]?["nozzles"] as JsonArray)?.Select(Js.Num).ToList() ?? [];
        string? Size(int i) => sizes.ElementAtOrDefault(i)?.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture);
        s.NozzleDiameter = Size(0);
        if (tools.Count > 1)
            s.Nozzles = tools.Select((t, i) => new NozzleState { Id = i, Temp = Js.Num(st[t]?["temperature"]), Target = Js.Num(st[t]?["target"]), Diameter = Size(i) }).ToList();
        s.Bed = Js.Num(st["heater_bed"]?["temperature"]);
        s.BedTarget = Js.Num(st["heater_bed"]?["target"]);
        if (st.FirstOrDefault(x => ChamberName.IsMatch(x.Key)).Value is { } ch) s.Chamber = Js.Num(ch["temperature"]);
        if (Js.Num(st["fan"]?["speed"]) is { } fan) s.PartFan = (int)Math.Round(fan * 100);
        if (Js.Num(st["gcode_move"]?["speed_factor"]) is { } factor) s.SpeedPercent = (int)Math.Round(factor * 100);
        if (st.FirstOrDefault(x => LightName.IsMatch(x.Key)).Value is { } light)
        {
            s.Caps.Light = true;
            s.Light = light["value"] != null ? Js.Num(light["value"]) > 0
                : (light["color_data"] as JsonArray)?.OfType<JsonArray>().Any(px => px.Any(v => Js.Num(v) > 0)) == true;
        }

        var objects = ObjectNames(st);
        if (objects.Count > 0)
        {
            s.Caps.Skip = true;
            var gone = (st["exclude_object"]?["excluded_objects"] as JsonArray)?.Select(x => x?.ToString()).ToHashSet() ?? [];
            s.SkippedObjects = objects.Select((n, i) => gone.Contains(n) ? i + 1 : 0).Where(i => i > 0).ToList();
        }

        s.External = SpoolSlots(cfg, tools.Count);
        s.Mapping = s.External.Select(t => (string?)t.Slot).ToList();
        // Mehr Plätze als Düsen (MMU): welcher gerade druckt, meldet Klipper nicht einheitlich
        if (s.External.Count == Math.Max(1, tools.Count)) s.ActiveSlot = $"ext:{Math.Max(0, tools.IndexOf(active))}";
        return s;
    }

    /// <summary>Restzeit: Schätzung des Slicers und bisheriges Tempo gemittelt, am Anfang nur der Slicer.</summary>
    public static int Remaining(double part, double spentSec, double? estimateSec)
    {
        double? byFile = estimateSec is > 0 ? estimateSec * (1 - part) : null;
        double? byPace = part > 0.03 && spentSec > 60 ? spentSec * (1 - part) / part : null;
        var sec = byFile is { } f && byPace is { } p ? (f + p) / 2 : byFile ?? byPace ?? 0;
        return (int)Math.Ceiling(sec / 60);
    }

    private static int Layers(double? z, JsonNode? meta)
    {
        if (z is not > 0 || Js.Num(meta?["layer_height"]) is not { } height || height <= 0) return 0;
        var firstLayer = Js.Num(meta?["first_layer_height"]) is > 0 and var f ? f : height;
        return Math.Max(0, (int)Math.Round((z.Value - firstLayer) / height) + 1);
    }

    private static List<string> ObjectNames(JsonNode? status) =>
        (status?["exclude_object"]?["objects"] as JsonArray)?.OfType<JsonObject>().Select(o => Js.Str(o["name"]) ?? "").Where(n => n.Length > 0).ToList() ?? [];

    // ---------------------------------------------------------------- Befehle

    /// <summary>Klipper antwortet erst, wenn das Makro durch ist. Dauert es zu lange, zeigt diese Abfrage, ob der Drucker noch da ist.</summary>
    private const string Probe = "server/info";

    private Task Script(string gcode) => Do(HttpMethod.Post, "printer/gcode/script", new JsonObject { ["script"] = gcode }, probe: Probe);

    public override Task Pause() => Do(HttpMethod.Post, "printer/print/pause", probe: Probe);
    public override Task Resume() => Do(HttpMethod.Post, "printer/print/resume", probe: Probe);
    public override Task Stop() => Do(HttpMethod.Post, "printer/print/cancel", probe: Probe);
    public override Task Speed(int value) => Script($"M220 S{Math.Clamp(value, 10, 300)}");
    public override Task StartFile(string remote) => Do(HttpMethod.Post, "printer/print/start?filename=" + Uri.EscapeDataString(remote.TrimStart('/')), probe: Probe);

    public override Task SetLight(bool on)
    {
        var name = (RawSnapshot()["status"] as JsonObject)?.Select(x => x.Key).FirstOrDefault(k => LightName.IsMatch(k)) ?? throw new InvalidOperationException("Der Drucker meldet kein Licht.");
        var (kind, id) = (name[..name.IndexOf(' ')], name[(name.IndexOf(' ') + 1)..].Trim());
        var v = on ? 1 : 0;
        return Script(kind.Equals("output_pin", StringComparison.OrdinalIgnoreCase) ? $"SET_PIN PIN={id} VALUE={v}" : $"SET_LED LED={id} RED={v} GREEN={v} BLUE={v} WHITE={v}");
    }

    public override List<PlateObject>? Objects() => ObjectNames(RawSnapshot()["status"]).Select((n, i) => new PlateObject(i + 1, n)).ToList();

    public override Task SkipObjects(IEnumerable<int> ids, IReadOnlyList<string>? names = null)
    {
        var known = ObjectNames(RawSnapshot()["status"]);
        // Die Nummer ist nur die Stelle in der Liste, und die verschiebt sich, wenn Klipper ein Objekt dazunimmt: der Name gilt
        var wanted = names != null ? names.Distinct().Select(n => known.Contains(n) ? n : null).ToList()
            : ids.Distinct().Select(i => known.ElementAtOrDefault(i - 1)).ToList();
        if (wanted.Count == 0 || wanted.Any(n => n == null || n.Any(c => char.IsWhiteSpace(c) || c is ';' or '"'))) throw new InvalidOperationException("Diese Objekte kennt der Drucker nicht mehr. Bitte neu öffnen.");
        return Script(string.Join('\n', wanted.Select(n => "EXCLUDE_OBJECT NAME=" + n)));
    }

    public override async Task<PrintDetails?> Details(string gcodeFile, CancellationToken ct = default)
    {
        var http = Online();
        var meta = (await http.TryGet("server/files/metadata?filename=" + Uri.EscapeDataString(gcodeFile), ct))?["result"];
        var use = Usage(meta);
        // Kein Gewicht in den Angaben (Cura) oder nur eine Summe für mehrere Filamente: die Datei selbst lesen
        if (use.Count == 0)
            return Js.Num(meta?["size"]) is >= MaxRead ? null
                : await PrusaLinkPrinter.FromFile(http, "server/files/gcodes/" + PrinterHttp.Escape(gcodeFile), ".gcode", MaxRead, ct);
        byte[]? thumb = null;
        var best = (meta!["thumbnails"] as JsonArray)?.OfType<JsonObject>().OrderByDescending(t => Js.Num(t["width"]) ?? 0).FirstOrDefault();
        if (Js.Str(best?["relative_path"]) is { Length: > 0 } rel)
        {
            var dir = gcodeFile.Contains('/') ? gcodeFile[..(gcodeFile.LastIndexOf('/') + 1)] : "";
            var tmp = Path.GetTempFileName();
            try
            {
                await http.Download("server/files/gcodes/" + PrinterHttp.Escape(dir + rel), tmp, 5_000_000, ct);
                thumb = await File.ReadAllBytesAsync(tmp, ct);
            }
            catch (IOException ex) { Log.Info("Vorschaubild", ex.Message); }
            finally { try { File.Delete(tmp); } catch { } }
        }
        return new(use, thumb);
    }

    /// <summary>Verbrauch je Filament aus den Angaben, die Moonraker aus der Datei gelesen hat.</summary>
    public static List<FilamentUse> Usage(JsonNode? meta)
    {
        // Ohne Gewicht gibt es nichts zu buchen, dann liest das Programm die Datei selbst
        var total = Js.Num(meta?["filament_weight_total"]) ?? 0;
        var each = (meta?["filament_weights"] as JsonArray)?.Select(x => Js.Num(x) ?? 0).ToList() ?? [];
        var types = List(meta?["filament_type"]);
        var colors = List(meta?["filament_colors"]);
        if (total <= 0 && each.Sum() <= 0) return [];
        if (each.Count == 0)
        {
            if (types.Count > 1) return [];   // welches wie viel, sagt nur die Datei
            each = [total];
        }
        return each.Select((g, i) => new FilamentUse
        {
            Id = i + 1, Grams = Math.Round(g, 2), Type = types.ElementAtOrDefault(i) ?? (types.Count == 1 ? types[0] : ""),
            Color = colors.ElementAtOrDefault(i) is { Length: >= 7 } c && c[0] == '#' ? c[..7].ToUpperInvariant() : "#888888",
        }).ToList();

        static List<string> List(JsonNode? n) => n is JsonArray a ? a.Select(x => x?.ToString().Trim() ?? "").ToList()
            : (Js.Str(n) ?? "").Trim('[', ']').Split([';', ',']).Select(x => x.Trim(' ', '"')).Where(x => x.Length > 0).ToList();
    }
}

/// <summary>G-Code-Ordner eines Klipper-Druckers.</summary>
public sealed class MoonrakerStore(PrinterConfig cfg) : RemoteStore(cfg)
{
    public override async Task<List<RemoteFile>> List(string path, CancellationToken ct)
    {
        var dir = path.Trim('/');
        var r = (await Http.Get("server/files/directory?path=" + Uri.EscapeDataString(dir.Length == 0 ? "gcodes" : "gcodes/" + dir), ct))?["result"];
        var at = dir.Length == 0 ? "/" : $"/{dir}/";
        RemoteFile One(JsonObject x, string name, bool folder) => new() { Path = at + name, Name = name, IsDir = folder, Size = folder ? 0 : (long)(Js.Num(x["size"]) ?? 0), Modified = Time(x["modified"]) };
        return ((r?["dirs"] as JsonArray)?.OfType<JsonObject>().Select(x => One(x, Js.Str(x["dirname"]) ?? "", true)) ?? [])
            .Concat((r?["files"] as JsonArray)?.OfType<JsonObject>().Select(x => One(x, Js.Str(x["filename"]) ?? "", false)) ?? [])
            // „.thumbs“ und andere versteckte Ordner gehören dem Drucker
            .Where(x => x.Name.Length > 0 && !x.Name.StartsWith('.')).ToList();
    }

    public override async Task<string> Upload(string local, string remote, IProgress<double>? progress, CancellationToken ct)
    {
        await Http.Get("server/info", ct);   // falsche Adresse oder Schlüssel melden, bevor die Datei hinausgeht
        var name = remote[(remote.LastIndexOf('/') + 1)..];
        var r = await Put(HttpMethod.Post, "server/files/upload", stall => FileUpload.Form(local, name, progress, stall, ("root", "gcodes"), ("print", "false")), null, ct);
        return "/" + (Js.Str((r?["result"] ?? r)?["item"]?["path"]) ?? name);
    }

    public override Task Download(string remote, string local, CancellationToken ct) => Http.Download("server/files/gcodes/" + PrinterHttp.Escape(remote.Trim('/')), local, null, ct);

    public override async Task Delete(string remote, CancellationToken ct)
    {
        var path = remote.Trim('/');
        try { await Http.Do(HttpMethod.Delete, "server/files/gcodes/" + PrinterHttp.Escape(path), null, null, ct); }
        // Ordner gehen nur über den Ordnerbefehl, samt Inhalt nur mit „force“ (wie bei den anderen Druckern)
        catch (PrinterStorage.RejectedException asFile)
        {
            try { await Http.Do(HttpMethod.Delete, $"server/files/directory?path={Uri.EscapeDataString("gcodes/" + path)}&force=true", null, null, ct); }
            catch (PrinterStorage.RejectedException) { throw asFile; }   // war doch eine Datei: deren Grund zählt
        }
    }
}
