using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Util;

namespace Materialmanager.Printer;

/// <summary>Prusa-Drucker über PrusaLink (MK4, MK4S, MK3.9, MK3.5, MINI, XL, CORE One; MK3 und älter mit Raspberry Pi).</summary>
public sealed class PrusaLinkPrinter(PrinterConfig cfg) : HttpPrinter(cfg)
{
    private JsonObject _info = new();
    private JsonNode? _job;
    private int? _jobId;

    protected override bool NeedsKey => true;

    protected override async Task<JsonObject> Poll(bool first, CancellationToken ct)
    {
        if (first)
        {
            var v = await Http!.Get("api/version", ct);
            var i = await Http.TryGet("api/v1/info", ct);
            _info = new JsonObject
            {
                ["version"] = Js.Str(v?["firmware"]) ?? Js.Str(v?["version"]) ?? Js.Str(v?["server"]),
                ["nozzle"] = Js.Num(i?["nozzle_diameter"]), ["mmu"] = Js.Bool(i?["mmu"]),
            };
            // Nur PrusaLink auf dem Raspberry Pi hat eine Kamera; auf dem Drucker selbst laufen sie über Prusa Connect
            FoundCamera = await HasCamera(ct) ? new CameraSource(null, new Uri(Http.Base, "api/v1/cameras/snap").ToString(),
                Open: (url, stop) => Http.Send(HttpMethod.Get, new Uri(url).PathAndQuery, null, null, TimeSpan.FromSeconds(15), stop)) : null;
        }
        var status = Js.Obj(await Http!.Get("api/v1/status", ct)) ?? throw new PrinterStorage.RejectedException("Unter dieser Adresse antwortet etwas anderes. Bitte Drucksystem, Adresse und Port prüfen.");
        // Die Datei gehört zum Auftrag; nach dem Ende bleibt die letzte bekannt, bis ein neuer kommt
        if (Js.Int(status["job"]?["id"]) is { } id && (id != _jobId || _job == null))
        {
            _job = await Http.TryGet("api/v1/job", ct);
            _jobId = _job == null ? null : id;
        }
        return new JsonObject { ["info"] = _info.DeepClone(), ["status"] = status.DeepClone(), ["job"] = _job?.DeepClone() };
    }

    private async Task<bool> HasCamera(CancellationToken ct)
    {
        try
        {
            using var r = await Http!.Send(HttpMethod.Get, "api/v1/cameras/snap", null, null, PrinterHttp.Short, ct);
            return r.StatusCode == System.Net.HttpStatusCode.OK && r.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException) { return false; }
    }

    protected override PrinterStatus Read(JsonObject raw, PrinterConfig cfg) => Parse(raw, cfg);

    public static PrinterStatus Parse(JsonObject raw, PrinterConfig cfg)
    {
        var s = new PrinterStatus { Caps = new PrinterCaps { Files = [".bgcode", ".gcode"] }, Firmware = Js.Str(raw["info"]?["version"]), External = SpoolSlots(cfg, Js.Bool(raw["info"]?["mmu"]) == true ? 5 : 1) };
        s.Mapping = s.External.Select(t => (string?)t.Slot).ToList();
        if (s.External.Count == 1) s.ActiveSlot = s.External[0].Slot;
        if (raw["status"] is not JsonObject st || st["printer"] is not JsonObject p) return s;
        var running = st["job"] is JsonObject;
        (s.Stage, s.Cancelled) = (Js.Str(p["state"]) ?? "").ToUpperInvariant() switch
        {
            "IDLE" or "READY" => ("IDLE", false),
            "PRINTING" => ("RUNNING", false),
            "PAUSED" => ("PAUSE", false),
            "FINISHED" => ("FINISH", false),
            "STOPPED" => ("FAILED", true),
            "ERROR" => ("FAILED", false),
            // Rückfrage am Display (Filament leer, falsche Düse …): im Druck steht er so lange
            "ATTENTION" => (running ? "PAUSE" : "BUSY", false),
            "BUSY" => (running ? "RUNNING" : "BUSY", false),
            _ => ("UNKNOWN", false),
        };
        if (Js.Str(p["state"])?.ToUpperInvariant() == "ATTENTION") s.PrintErrorText = Tr.T("Der Drucker wartet auf eine Antwort an seinem Display.", "The printer is waiting for an answer on its display.");
        // Von PrusaLink auf dem Raspberry Pi
        if (Js.Bool(p["status_printer"]?["ok"]) == false && Js.Str(p["status_printer"]?["message"]) is { Length: > 0 } why) s.PrintErrorText = why;
        if (st["job"] is JsonObject j)
        {
            s.Percent = (int)Math.Clamp(Js.Num(j["progress"]) ?? 0, 0, 100);
            s.RemainingMin = (int)Math.Ceiling((Js.Num(j["time_remaining"]) ?? 0) / 60);
        }
        if (s.Stage == "FINISH") (s.Percent, s.RemainingMin) = (100, 0);
        if (raw["job"]?["file"] is JsonObject f && s.Stage is not ("IDLE" or "BUSY"))
        {
            s.File = Js.Str(f["display_name"]) is { Length: > 0 } shown ? shown : Js.Str(f["name"]) ?? "";
            s.GcodeFile = PathOf(f);
        }
        s.Nozzle = Js.Num(p["temp_nozzle"]);
        s.NozzleTarget = Js.Num(p["target_nozzle"]);
        s.Bed = Js.Num(p["temp_bed"]);
        s.BedTarget = Js.Num(p["target_bed"]);
        s.SpeedPercent = Js.Int(p["speed"]);
        s.NozzleDiameter = Js.Num(raw["info"]?["nozzle"])?.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture);
        return s;
    }

    /// <summary>„path“ ist der Ordner, „name“ die Datei darin (auf dem Drucker im alten 8.3-Format).</summary>
    private static string PathOf(JsonObject file)
    {
        var (dir, name) = ((Js.Str(file["path"]) ?? "").TrimEnd('/'), Js.Str(file["name"]) ?? "");
        return name.Length == 0 ? "" : dir.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase) ? dir : $"{dir}/{name}";
    }

    private int Job() => Js.Int(RawSnapshot()["status"]?["job"]?["id"]) ?? throw new InvalidOperationException("Es läuft gerade kein Druck.");
    public override Task Pause() => Do(HttpMethod.Put, $"api/v1/job/{Job()}/pause");
    public override Task Resume() => Do(HttpMethod.Put, $"api/v1/job/{Job()}/resume");
    public override Task Stop() => Do(HttpMethod.Delete, $"api/v1/job/{Job()}");
    public override Task StartFile(string remote) => Do(HttpMethod.Post, "api/v1/files/" + PrinterHttp.Escape(remote.Trim('/')));

    public override async Task<PrintDetails?> Details(string gcodeFile, CancellationToken ct = default)
    {
        // Der kleine Rechner im Drucker lädt langsam und druckt dabei. Bei .bgcode stehen die Angaben ganz vorn
        // Der Auftrag am Drucker kann schon der nächste sein
        var file = RawSnapshot()["job"]?["file"] is JsonObject f && PathOf(f) == gcodeFile ? f : null;
        var link = Js.Str(file?["refs"]?["download"]) ?? PrinterHttp.Escape(gcodeFile);
        var name = Js.Str(file?["display_name"]) ?? gcodeFile;
        var binary = name.EndsWith(".bgcode", StringComparison.OrdinalIgnoreCase) || gcodeFile.EndsWith(".bgc", StringComparison.OrdinalIgnoreCase);
        if (!binary && !(Js.Num(file?["size"]) is > 0 and < 40_000_000)) return null;
        return await FromFile(Online(), link, binary ? ".bgcode" : ".gcode", binary ? 4_000_000 : null, ct);
    }

    /// <summary>Datei (oder nur ihren Anfang) holen und die Angaben daraus lesen. Ohne Filamente: gelesen, nennt aber keinen Verbrauch.</summary>
    internal static async Task<PrintDetails?> FromFile(PrinterHttp http, string link, string ext, long? firstBytes, CancellationToken ct)
    {
        var tmp = Path.Combine(Directory.CreateDirectory(Path.Combine(AppPaths.Local, "vom-drucker")).FullName, Guid.NewGuid().ToString("N") + ext);
        try
        {
            await http.Download(link, tmp, firstBytes, ct);
            var use = ModelReader.Read(tmp).Filaments.Where(f => f.Grams > 0 || f.Meters > 0).ToList();
            return new(use, ModelReader.Thumbnail(tmp));
        }
        finally { try { File.Delete(tmp); } catch { } }
    }
}

/// <summary>USB-Stick oder Speicher eines Druckers mit PrusaLink. Oberste Ebene ist der erste verfügbare Speicher.</summary>
public sealed class PrusaLinkStore(PrinterConfig cfg) : RemoteStore(cfg)
{
    private async Task<string> Root(CancellationToken ct)
    {
        var all = ((await Http.Get("api/v1/storage", ct))?["storage_list"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
        var best = all.Where(x => Js.Bool(x["available"]) != false && Js.Bool(x["read_only"]) != true).Select(x => Js.Str(x["path"])?.Trim('/')).FirstOrDefault(x => !string.IsNullOrEmpty(x));
        return best ?? throw new PrinterStorage.RejectedException("Am Drucker steckt kein USB-Stick, oder er ist nicht lesbar.");
    }

    public override async Task<List<RemoteFile>> List(string path, CancellationToken ct)
    {
        var dir = path.Trim('/');
        if (dir.Length == 0) dir = await Root(ct);
        var r = await Http.Get("api/v1/files/" + PrinterHttp.Escape(dir), ct);
        return (r?["children"] as JsonArray)?.OfType<JsonObject>().Where(x => Js.Str(x["name"]) is { Length: > 0 }).Select(x => new RemoteFile
        {
            Path = $"/{dir}/{Js.Str(x["name"])}", Name = Js.Str(x["display_name"]) is { Length: > 0 } n ? n : Js.Str(x["name"])!,
            IsDir = Js.Str(x["type"]) == "FOLDER", Size = (long)(Js.Num(x["size"]) ?? 0), Modified = Time(x["m_timestamp"]),
        }).ToList() ?? [];
    }

    public override async Task<string> Upload(string local, string remote, IProgress<double>? progress, CancellationToken ct)
    {
        // Die Anmeldung steht danach schon: sonst ginge die ganze Datei einmal umsonst hinaus
        var target = $"{await Root(ct)}/{remote[(remote.LastIndexOf('/') + 1)..]}";
        static void Headers(HttpRequestHeaders h)
        {
            h.TryAddWithoutValidation("Print-After-Upload", "?0");
            h.TryAddWithoutValidation("Overwrite", "?1");
        }
        await Put(HttpMethod.Put, "api/v1/files/" + PrinterHttp.Escape(target), stall => new FileUpload(local, progress, stall), Headers, ct);
        return "/" + target;
    }

    public override async Task Download(string remote, string local, CancellationToken ct)
    {
        var info = await Http.TryGet("api/v1/files/" + PrinterHttp.Escape(remote.Trim('/')), ct);
        await Http.Download(Js.Str(info?["refs"]?["download"]) ?? PrinterHttp.Escape(remote), local, null, ct);
    }

    public override async Task Delete(string remote, CancellationToken ct)
    {
        // „Force“: auch Ordner mit Inhalt, wie bei den anderen Druckern
        using var r = await Http.Send(HttpMethod.Delete, "api/v1/files/" + PrinterHttp.Escape(remote.Trim('/')), null, h => h.TryAddWithoutValidation("Force", "?1"), PrinterHttp.Short, ct);
    }
}
