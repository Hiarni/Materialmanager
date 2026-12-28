using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Util;

namespace Materialmanager.Printer;

/// <summary>Beliebiger Drucker hinter OctoPrint.</summary>
public sealed class OctoPrintPrinter(PrinterConfig cfg) : HttpPrinter(cfg)
{
    private JsonObject _info = new();
    private bool _printing;
    private const long MaxRead = 250_000_000;

    protected override bool NeedsKey => true;

    protected override async Task<JsonObject> Poll(bool first, CancellationToken ct)
    {
        if (first)
        {
            var v = await Http!.Get("api/version", ct);
            _info = new JsonObject { ["version"] = Js.Str(v?["text"]) ?? Js.Str(v?["server"]) };
            // Ohne das Recht auf die Einstellungen geht nur die Kamera nicht von selbst
            var cam = (await Http.TryGet("api/settings", ct))?["webcam"];
            var (stream, still) = (CameraUrl(Js.Str(cam?["streamUrl"]), Http.Base), CameraUrl(Js.Str(cam?["snapshotUrl"]), Http.Base));
            FoundCamera = Js.Bool(cam?["webcamEnabled"]) != false && (stream ?? still) != null
                ? new(stream, still, Js.Bool(cam?["rotate90"]) == true ? 270 : 0, Js.Bool(cam?["flipH"]) == true, Js.Bool(cam?["flipV"]) == true) : null;
        }
        JsonNode? printer;
        try { printer = await Http!.Get("api/printer?exclude=sd", ct); }
        catch (PrinterStorage.RejectedException ex) when (ex.Status == 409) { printer = null; }   // OctoPrint läuft, der Drucker ist nicht verbunden
        var raw = new JsonObject { ["info"] = _info.DeepClone(), ["printer"] = printer?.DeepClone(), ["job"] = (await Http!.Get("api/job", ct))?.DeepClone(), ["was"] = _printing };
        _printing = Parse(raw, Config).Stage is "RUNNING" or "PREPARE" or "PAUSE";
        return raw;
    }

    protected override PrinterStatus Read(JsonObject raw, PrinterConfig cfg) => Parse(raw, cfg);

    public static PrinterStatus Parse(JsonObject raw, PrinterConfig cfg)
    {
        var s = new PrinterStatus { Caps = new PrinterCaps { Speed = "percent", Files = [".gcode"] }, Firmware = Js.Str(raw["info"]?["version"]) };
        var temps = raw["printer"]?["temperature"] as JsonObject;
        var tools = temps?.Select(x => x.Key).Where(k => k.StartsWith("tool", StringComparison.Ordinal)).OrderBy(k => k.Length).ThenBy(k => k, StringComparer.Ordinal).ToList() ?? [];
        s.External = SpoolSlots(cfg, tools.Count);
        s.Mapping = s.External.Select(t => (string?)t.Slot).ToList();
        if (s.External.Count == 1) s.ActiveSlot = s.External[0].Slot;
        if (raw["job"] is not JsonObject job) return s;

        var text = Js.Str(job["state"]) ?? Js.Str(raw["printer"]?["state"]?["text"]) ?? "";
        var done = Js.Num(job["progress"]?["completion"]) ?? 0;
        var file = job["job"]?["file"];
        s.File = Js.Str(file?["display"]) is { Length: > 0 } shown ? shown : Js.Str(file?["name"]) ?? "";
        s.GcodeFile = Js.Str(file?["origin"]) == "local" ? Js.Str(file?["path"]) ?? "" : "";
        var flags = raw["printer"]?["state"]?["flags"];
        bool Is(string flag) => Js.Bool(flags?[flag]) == true;
        var failed = Is("error") || text.StartsWith("Error", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Offline after error", StringComparison.OrdinalIgnoreCase);
        s.Stage = Is("paused") || Is("pausing") ? "PAUSE"
            : Is("printing") || Is("cancelling") || Is("resuming") || Is("finishing") ? Js.Num(job["progress"]?["filepos"]) is > 0 ? "RUNNING" : "PREPARE"
            // Brach die Verbindung zum Drucker im Druck ab, ist der Druck gescheitert; sonst ist er nur nicht da
            : failed ? Js.Bool(raw["was"]) == true ? "FAILED" : "OFFLINE"
            : flags == null || Is("closedOrError") ? "OFFLINE"
            // „Fertig“ kennt OctoPrint nicht: bereit und die Datei steht bei 100 %. Nach einem Abbruch steht sie wieder bei 0
            : done >= 99.99 && s.File.Length > 0 ? "FINISH" : "IDLE";
        if (failed) s.PrintErrorText = text;
        else if (s.Stage == "OFFLINE") s.PrintErrorText = Tr.T("OctoPrint läuft, ist aber nicht mit dem Drucker verbunden.", "OctoPrint is running but not connected to the printer.");
        if (s.Stage is "RUNNING" or "PAUSE" or "PREPARE" or "FINISH") s.Percent = (int)Math.Clamp(done, 0, 100);
        if (s.Stage is "RUNNING" or "PAUSE" or "PREPARE")
        {
            var left = Js.Num(job["progress"]?["printTimeLeft"]) ?? (Js.Num(job["job"]?["estimatedPrintTime"]) is { } est ? est - (Js.Num(job["progress"]?["printTime"]) ?? 0) : 0);
            s.RemainingMin = (int)Math.Ceiling(Math.Max(0, left) / 60);
        }
        s.Nozzle = Js.Num(temps?["tool0"]?["actual"]);
        s.NozzleTarget = Js.Num(temps?["tool0"]?["target"]);
        if (tools.Count > 1) s.Nozzles = tools.Select((t, i) => new NozzleState { Id = i, Temp = Js.Num(temps![t]?["actual"]), Target = Js.Num(temps[t]?["target"]) }).ToList();
        s.Bed = Js.Num(temps?["bed"]?["actual"]);
        s.BedTarget = Js.Num(temps?["bed"]?["target"]);
        s.Chamber = Js.Num(temps?["chamber"]?["actual"]);
        return s;
    }

    private Task Command(string command, string? action = null)
    {
        var body = new JsonObject { ["command"] = command };
        if (action != null) body["action"] = action;
        return Do(HttpMethod.Post, "api/job", body);
    }

    public override Task Pause() => Command("pause", "pause");
    public override Task Resume() => Command("pause", "resume");
    public override Task Stop() => Command("cancel");
    public override Task Speed(int value) => Do(HttpMethod.Post, "api/printer/printhead", new JsonObject { ["command"] = "feedrate", ["factor"] = Math.Clamp(value, 50, 200) });
    public override Task StartFile(string remote) =>
        Do(HttpMethod.Post, "api/files/local/" + PrinterHttp.Escape(remote.Trim('/')), new JsonObject { ["command"] = "select", ["print"] = true });

    public override Task<PrintDetails?> Details(string gcodeFile, CancellationToken ct = default) =>
        // Größe nur, wenn der Auftrag noch derselbe ist; sonst höchstens so viel laden
        !(RawSnapshot()["job"]?["job"]?["file"] is JsonObject f && Js.Str(f["path"]) == gcodeFile && Js.Num(f["size"]) is >= MaxRead)
            ? PrusaLinkPrinter.FromFile(Online(), OctoPrintStore.RawLink(gcodeFile), ".gcode", MaxRead, ct) : Task.FromResult<PrintDetails?>(null);
}

/// <summary>Dateien in OctoPrint (Speicher „local“, nicht die SD-Karte im Drucker).</summary>
public sealed class OctoPrintStore(PrinterConfig cfg) : RemoteStore(cfg)
{
    public static string RawLink(string path) => "downloads/files/local/" + PrinterHttp.Escape(path.Trim('/'));

    public override async Task<List<RemoteFile>> List(string path, CancellationToken ct)
    {
        var dir = path.Trim('/');
        var r = await Http.Get(dir.Length == 0 ? "api/files/local" : "api/files/local/" + PrinterHttp.Escape(dir) + "?recursive=true", ct);
        return ((r?["files"] ?? r?["children"]) as JsonArray)?.OfType<JsonObject>().Where(x => Js.Str(x["path"]) is { Length: > 0 }).Select(x => new RemoteFile
        {
            Path = "/" + Js.Str(x["path"]), Name = Js.Str(x["display"]) is { Length: > 0 } n ? n : Js.Str(x["name"]) ?? "",
            IsDir = Js.Str(x["type"]) == "folder", Size = (long)(Js.Num(x["size"]) ?? 0), Modified = Time(x["date"]),
        }).ToList() ?? [];
    }

    public override async Task<string> Upload(string local, string remote, IProgress<double>? progress, CancellationToken ct)
    {
        await Http.Get("api/version", ct);   // falscher Schlüssel: melden, bevor die Datei hinausgeht
        var name = remote[(remote.LastIndexOf('/') + 1)..];
        var r = await Put(HttpMethod.Post, "api/files/local", stall => FileUpload.Form(local, name, progress, stall, ("select", "false"), ("print", "false")), null, ct);
        return "/" + (Js.Str(r?["files"]?["local"]?["path"]) ?? name);
    }

    public override Task Download(string remote, string local, CancellationToken ct) => Http.Download(RawLink(remote), local, null, ct);
    public override Task Delete(string remote, CancellationToken ct) => Http.Do(HttpMethod.Delete, "api/files/local/" + PrinterHttp.Escape(remote.Trim('/')), null, null, ct);
}
