using System.IO.Compression;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Materialmanager.Data;
using Materialmanager.Util;

namespace Materialmanager.Printer;

/// <summary>Ein Schritt des Druckertests. State: ok | warn | bad | skip.</summary>
public sealed record CheckStep(string Id, string Title, string State, string Text);

/// <summary>
/// Macht Druckerdaten weitergebbar: Zugangscode, Seriennummern, Adressen, Kennungen und Dateinamen werden durch
/// gleichbleibende Platzhalter ersetzt („SN-1“, „Datei 2.gcode.3mf“). Gleiches bleibt dabei gleich, damit sich Abläufe
/// (dieselbe Spule, dieselbe Datei) weiter nachvollziehen lassen.
/// </summary>
public sealed class Scrubber
{
    private static readonly HashSet<string> Serials = new(StringComparer.OrdinalIgnoreCase) { "sn", "dev_sn", "ams_sn", "serial", "serial_number", "dev_id", "device_id" };
    private static readonly HashSet<string> Ids = new(StringComparer.OrdinalIgnoreCase)
    {
        "tray_uuid", "tag_uid", "uuid", "tagUid", "task_id", "subtask_id", "project_id", "profile_id", "design_id", "model_id", "job_id", "user_id", "uid", "queue_id",
    };
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase) { "subtask_name", "gcode_file", "file", "gcodeFile", "file_name", "project_name", "url", "path" };
    private static readonly HashSet<string> Drop = new(StringComparer.OrdinalIgnoreCase) { "access_code", "accessCode", "password", "token", "ttcode", "passwd", "authkey", "ssid", "nickname", "user_name", "ip", "gateway", "gw", "dns", "mac" };
    private static readonly HashSet<string> KnownDirs = new(StringComparer.OrdinalIgnoreCase) { "", "cache", "model", "models", "sdcard", "mnt", "data", "usr", "metadata", "timelapse", "ipcam", "media", "usb0", "ftp:", "file:" };

    // Eine Firmware wie „01.08.05.00“ ist keine Adresse: dort beginnen die Teile mit einer Null
    private static readonly Regex Ip = new(@"(?<![\d.])[1-9]\d{0,2}(\.(0|[1-9]\d{0,2})){3}(?![\d.])", RegexOptions.Compiled);
    private static readonly Regex Mac = new(@"\b[0-9A-Fa-f]{2}([:-][0-9A-Fa-f]{2}){5}\b", RegexOptions.Compiled);

    // Was Klipper, PrusaLink und OctoPrint so nennen, heißt bei Bambu auch etwas anderes (Modulnamen): nur dort ersetzen
    private static readonly HashSet<string> WebNames = new(StringComparer.OrdinalIgnoreCase) { "name", "display", "display_name", "display_path", "filename", "title", "download", "icon", "thumbnail" };
    private readonly bool _web;
    private readonly List<string> _secrets;
    private readonly Dictionary<string, string> _map = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _count = [];

    public Scrubber(PrinterConfig cfg)
    {
        _web = cfg.Kind != "bambu";
        _secrets = new[] { cfg.AccessCode.Trim(), cfg.Host.Trim(), PrinterHttp.BaseOf(cfg)?.Host ?? "", cfg.CameraUrl.Trim(), cfg.User.Trim() is "maker" ? "" : cfg.User.Trim() }.Where(x => x.Length >= 3).OrderByDescending(x => x.Length).ToList();
        if (cfg.Serial.Trim() is { Length: > 0 } sn) _map["SN|" + sn] = "SN-1";
        _count["SN"] = 1;
        _serial = cfg.Serial.Trim();
    }

    private readonly string _serial;

    public JsonNode? Clean(JsonNode? node, string key = "")
    {
        switch (node)
        {
            case JsonObject o:
                var r = new JsonObject();
                foreach (var kv in o) r[kv.Key] = Clean(kv.Value, kv.Key);
                return r;
            case JsonArray a:
                var list = new JsonArray();
                foreach (var x in a) list.Add(Clean(x, key));
                return list;
            case JsonValue v:
                if (key == "excluded_objects" || _web && key == "current_object") return Name(v.ToString());
                var isText = v.TryGetValue<string>(out var text);
                text ??= v.ToJsonString();
                if (Drop.Contains(key) || _web && key == "user") return text is "" or "0" ? v.DeepClone() : "***";
                if (Serials.Contains(key)) return Placeholder("SN", text) ?? v.DeepClone();
                if (Ids.Contains(key)) return Placeholder("ID", text) ?? v.DeepClone();
                // „param“ trägt meist Befehle, bei „gcode_file“ aber den Pfad der Datei
                if (isText && (Names.Contains(key) || _web && WebNames.Contains(key) || key == "param" && Regex.IsMatch(text, @"\.(gcode|3mf)$", RegexOptions.IgnoreCase))) return Name(text);
                return isText ? Text(text) : v.DeepClone();
            default:
                return null;
        }
    }

    /// <summary>Freier Text: Zugangsdaten und Adressen heraus.</summary>
    public string Text(string s)
    {
        foreach (var x in _secrets) s = s.Replace(x, "***", StringComparison.OrdinalIgnoreCase);
        if (_serial.Length > 0) s = s.Replace(_serial, "SN-1", StringComparison.OrdinalIgnoreCase);
        return Mac.Replace(Ip.Replace(s, "***"), "***");
    }

    /// <summary>Leer, null und lauter Nullen heißen „nicht gesetzt“ und bleiben: null.</summary>
    private string? Placeholder(string kind, string value)
    {
        if (value.Length == 0 || value is "-1" or "null" || value.All(c => c == '0')) return null;
        return For(kind, value, n => $"{kind}-{n}");
    }

    private string For(string kind, string value, Func<int, string> make)
    {
        var k = kind + "|" + value;
        if (_map.TryGetValue(k, out var known)) return known;
        _count[kind] = _count.GetValueOrDefault(kind) + 1;
        return _map[k] = make(_count[kind]);
    }

    /// <summary>Dateiname: Ordner des Druckers und Endung bleiben, der eigene Name wird „Datei 1“.</summary>
    private string Name(string s)
    {
        if (s.Length == 0 || s.StartsWith("/usr/", StringComparison.Ordinal)) return s;
        if (s.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return "***";
        var parts = s.Split('/');
        for (var i = 0; i < parts.Length - 1; i++)
            if (!KnownDirs.Contains(parts[i])) parts[i] = For("ORDNER", parts[i], n => $"Ordner {n}");
        var file = parts[^1];
        if (file.Length > 0 && !Regex.IsMatch(file, @"^plate_\d+\.gcode$", RegexOptions.IgnoreCase))
        {
            var stem = Files.Library.StripExt(file);
            parts[^1] = For("DATEI", stem, n => $"Datei {n}") + file[stem.Length..];
        }
        return string.Join('/', parts);
    }
}

/// <summary>Druckertest: prüft Verbindung, Meldungen, Befehle, AMS, Düsen, Speicher und Kamera der Reihe nach.</summary>
public static class PrinterCheck
{
    private static readonly string[] Expected = ["gcode_state", "mc_percent", "mc_remaining_time", "layer_num", "total_layer_num", "subtask_name", "nozzle_temper", "bed_temper"];

    public static async Task<List<CheckStep>> Run(PrinterLink p, Func<Task<byte[]?>> photo, bool hasFfmpeg, Action<CheckStep> report)
    {
        var steps = new List<CheckStep>();
        void Add(CheckStep s) { steps.Add(s); report(s); }

        var bambu = p as BambuPrinter;
        var kind = p.CameraKind;
        Add(await Network(p.Config, kind));
        var talking = await Talks(p);
        Add(talking);
        if (talking.State != "bad")
        {
            // Der volle Stand kommt nicht immer in einer einzigen Meldung
            await Task.Delay(1500);
            var raw = p.RawSnapshot()["print"] as JsonObject ?? [];
            var st = p.Status();
            Add(bambu == null ? WebFields(st) : Fields(raw, st));
            if (bambu != null) Add(await Command(bambu, raw));
            if (bambu != null) Add(Ams(st));
            // PrusaLink und OctoPrint nennen die Düse oft nicht; gebraucht wird sie nur für K-Werte
            if (bambu != null || st.NozzleDiameter != null) Add(Nozzles(st));
        }
        Add(await Storage(p.Config));
        // Erst jetzt: welche Kamera ein Drucker nennt, steht nach dem Verbinden fest
        Add(await Camera(p, p.CameraKind, photo, hasFfmpeg));
        return steps;
    }

    /// <summary>Klipper, PrusaLink, OctoPrint: läuft der Drucker dahinter, und meldet er Temperaturen?</summary>
    public static CheckStep WebFields(PrinterStatus st)
    {
        var text = Tr.T($"Zustand {st.Stage}, Firmware {st.Firmware ?? "unbekannt"}", $"State {st.Stage}, firmware {st.Firmware ?? "unknown"}");
        if (st.PrintErrorText is { Length: > 0 } why) text += ". " + why;
        else if (st.Nozzle == null) text += Tr.T(". Es fehlen die Temperaturen.", ". Temperatures are missing.");
        return new("fields", Tr.T("Angaben zum Druck", "Print details"), st.Stage is "OFFLINE" or "UNKNOWN" ? "bad" : st.Nozzle == null ? "warn" : "ok", text);
    }

    private static async Task<CheckStep> Network(PrinterConfig cfg, string kind)
    {
        if (cfg.Kind != "bambu")
        {
            var at = PrinterHttp.BaseOf(cfg);
            var up = at != null && await Reachable(at.Host, at.Port);
            return new("net", Tr.T("Netzwerk", "Network"), up ? "ok" : "bad", at == null ? Tr.T("Die Adresse ist ungültig.", "The address is invalid.")
                : $"Port {at.Port} {(up ? Tr.T("offen", "open") : Tr.T("nicht erreichbar", "not reachable"))}");
        }
        var ports = new List<(string Name, int Port)> { (Tr.T("Status", "Status"), 8883), (Tr.T("Speicher", "Storage"), 990) };
        if (kind != "none") ports.Add((Tr.T("Kamera", "Camera"), kind == "jpeg" ? 6000 : 322));
        var open = await Task.WhenAll(ports.Select(x => Reachable(cfg.Host.Trim(), x.Port)));
        var text = string.Join(", ", ports.Select((x, i) => $"{x.Name} ({x.Port}) {(open[i] ? Tr.T("offen", "open") : Tr.T("nicht erreichbar", "not reachable"))}"));
        return new("net", Tr.T("Netzwerk", "Network"), !open[0] ? "bad" : open.All(x => x) ? "ok" : "warn", text);
    }

    private static async Task<bool> Reachable(string host, int port)
    {
        if (host.Length == 0) return false;
        using var tcp = new TcpClient();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        try { await tcp.ConnectAsync(host, port, limit.Token); return true; }
        catch { return false; }
    }

    private static async Task<CheckStep> Talks(PrinterLink p)
    {
        var title = Tr.T("Statusmeldungen", "Status messages");
        var from = DateTime.Now;
        try { if (p.Link == "online") await p.PushAll(); } catch { /* gleich zeigt sich, ob etwas ankommt */ }
        while (DateTime.Now - from < TimeSpan.FromSeconds(15))
        {
            if (p.LastSeen > from) return new("mqtt", title, "ok", Tr.T("Der Drucker meldet sich.", "The printer responds."));
            if (p.Link == "off") break;
            await Task.Delay(250);
        }
        var why = p.LinkError is { Length: > 0 } e ? Tr.Message(e)
            : p.Link == "off" ? Tr.T("Die Verbindung ist ausgeschaltet.", "The connection is turned off.") : Tr.T("Keine Antwort innerhalb von 15 Sekunden.", "No reply within 15 seconds.");
        return new("mqtt", title, "bad", why);
    }

    public static CheckStep Fields(JsonObject print, PrinterStatus st)
    {
        var missing = Expected.Where(k => !print.ContainsKey(k)).ToList();
        var text = Tr.T($"Zustand {st.Stage}, Firmware {st.Firmware ?? "unbekannt"}", $"State {st.Stage}, firmware {st.Firmware ?? "unknown"}");
        if (missing.Count > 0) text += Tr.T(". Es fehlen: ", ". Missing: ") + string.Join(", ", missing);
        return new("fields", Tr.T("Angaben zum Druck", "Print details"), missing.Count == 0 ? "ok" : missing.Contains("gcode_state") ? "bad" : "warn", text);
    }

    /// <summary>Nimmt der Drucker Befehle an? Das Licht wird so geschaltet, wie es schon ist: sichtbar ändert sich nichts.</summary>
    private static async Task<CheckStep> Command(BambuPrinter p, JsonObject print)
    {
        var title = Tr.T("Befehle", "Commands");
        if (p.Config.ReadOnly) return new("cmd", title, "skip", Tr.T("Nicht geprüft: Für diesen Drucker ist „Nur mitlesen“ eingestellt.", "Not checked: this printer is set to “Read only”."));
        var mode = (print["lights_report"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(l => l["node"]?.ToString() == "chamber_light")?["mode"]?.ToString();
        if (mode is not ("on" or "off"))
            return new("cmd", title, "skip", Tr.T("Nicht geprüft: Der Drucker meldet kein Bauraumlicht.", "Not checked: the printer reports no chamber light."));
        var answer = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Listen(PrinterLink _, string text)
        {
            if (LightReply(text) is { } r) answer.TrySetResult(r);
        }
        p.Received += Listen;
        try
        {
            await p.SetLight(mode == "on");
            if (await Task.WhenAny(answer.Task, Task.Delay(8000)) != answer.Task)
                return new("cmd", title, "warn", Tr.T("Auf einen Testbefehl kam keine Antwort. Ist der Entwicklermodus eingeschaltet?", "No reply to a test command. Is developer mode turned on?"));
            return CommandResult(answer.Task.Result);
        }
        catch (Exception ex) { return new("cmd", title, "bad", Tr.Message(ex.Message)); }
        finally { p.Received -= Listen; }
    }

    /// <summary>Antwort auf den Lichtbefehl, egal unter welchem Abschnitt der Drucker sie schickt.</summary>
    public static JsonObject? LightReply(string text)
    {
        try
        {
            return (JsonNode.Parse(text) as JsonObject)?.Select(kv => kv.Value).OfType<JsonObject>()
                .FirstOrDefault(x => x["command"]?.ToString() == "ledctrl" && x["result"] != null);
        }
        catch (JsonException) { return null; }
    }

    public static CheckStep CommandResult(JsonObject reply)
    {
        var title = Tr.T("Befehle", "Commands");
        if (string.Equals(reply["result"]?.ToString(), "success", StringComparison.OrdinalIgnoreCase))
            return new("cmd", title, "ok", Tr.T("Der Drucker nimmt Befehle an.", "The printer accepts commands."));
        var reason = reply["reason"]?.ToString() is { Length: > 0 } r ? $" ({r})" : "";
        return new("cmd", title, "bad", Tr.T($"Der Drucker lehnt Befehle ab{reason}. Meist fehlt der Entwicklermodus: Er schaltet Pause, Abbrechen und Druckstart frei.",
            $"The printer rejects commands{reason}. Usually developer mode is missing: it enables pause, cancel and starting prints."));
    }

    public static CheckStep Ams(PrinterStatus st)
    {
        if (st.Ams.Count == 0)
            return new("ams", "AMS", st.External.Count > 0 ? "warn" : "bad", Tr.T("Der Drucker meldet kein AMS", "The printer reports no AMS")
                + (st.External.Count > 0 ? Tr.T($", nur {st.External.Count} externe Spule(n).", $", only {st.External.Count} external spool(s).") : "."));
        var text = string.Join("; ", st.Ams.Select(a => Tr.T(
            $"{a.Name}: {a.Trays.Count} Fächer, {a.Trays.Count(t => !t.Empty)} belegt, {a.Trays.Count(t => t.Rfid)} mit RFID",
            $"{a.Name}: {a.Trays.Count} slots, {a.Trays.Count(t => !t.Empty)} loaded, {a.Trays.Count(t => t.Rfid)} with RFID")));
        return new("ams", "AMS", st.Ams.Any(a => a.Trays.Count == 0) ? "warn" : "ok", text);
    }

    public static CheckStep Nozzles(PrinterStatus st)
    {
        var title = Tr.T("Düsen", "Nozzles");
        var list = st.Nozzles.Select(n => (n.Id, n.Diameter, n.Type)).ToList();
        if (list.Count == 0 && st.NozzleDiameter != null) list.Add((0, st.NozzleDiameter, st.NozzleType));
        if (list.Count == 0) return new("nozzles", title, "warn", Tr.T("Der Drucker meldet keine Düse.", "The printer reports no nozzle."));
        var text = string.Join("; ", list.Select(n => $"{Tr.T("Düse", "Nozzle")} {n.Id + 1}: {(n.Diameter != null ? n.Diameter + " mm" : Tr.T("Größe unbekannt", "size unknown"))}{(n.Type != null ? ", " + n.Type : "")}"));
        return new("nozzles", title, list.Any(n => n.Diameter == null) ? "warn" : "ok", text);
    }

    private static async Task<CheckStep> Storage(PrinterConfig cfg)
    {
        var title = Tr.T("Speicher", "Storage");
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var items = await PrinterStorage.List(cfg, "/", limit.Token);
            var lapse = items.Any(i => i.IsDir && i.Name is "timelapse" or "ipcam");
            return new("ftp", title, "ok", Tr.T($"Lesbar, {items.Count} Einträge", $"Readable, {items.Count} entries")
                + (lapse ? Tr.T(", Ordner für Zeitraffer vorhanden", ", timelapse folder present") : ""));
        }
        catch (Exception ex) { return new("ftp", title, "bad", Tr.Message(ex.Message)); }
    }

    private static async Task<CheckStep> Camera(PrinterLink p, string kind, Func<Task<byte[]?>> photo, bool hasFfmpeg)
    {
        var title = Tr.T("Kamera", "Camera");
        if (kind == "none" && p is not BambuPrinter && p.Config.Camera != "off") return new("cam", title, "skip", Tr.T("Der Drucker nennt keine Kamera. Eine eigene Adresse lässt sich in der Verbindung eintragen.", "The printer reports no camera. You can enter your own address in the connection settings."));
        if (kind == "none") return new("cam", title, "skip", Tr.T("In der Verbindung ausgeschaltet.", "Turned off in the connection settings."));
        if (p.Link != "online") return new("cam", title, "skip", Tr.T("Nicht geprüft: keine Verbindung.", "Not checked: no connection."));
        if (kind == "rtsp" && !hasFfmpeg) return new("cam", title, "warn", Tr.T("Nicht geprüft: Für diese Kamera fehlt ffmpeg (Einstellungen, Programme).", "Not checked: this camera needs ffmpeg (Settings, Programs)."));
        try
        {
            var img = await photo();
            return img is { Length: > 0 }
                ? new("cam", title, "ok", Tr.T($"Bild empfangen ({img.Length / 1024} KB)", $"Picture received ({img.Length / 1024} KB)"))
                : new("cam", title, "bad", p is BambuPrinter && p.Config.Camera != "url" ? Tr.T("Es kam kein Bild. Am Drucker „LAN-Liveansicht“ einschalten.", "No picture arrived. Turn on “LAN live view” on the printer.")
                    : Tr.T("Es kam kein Bild. Adresse der Kamera prüfen.", "No picture arrived. Check the camera address."));
        }
        catch (Exception ex) { return new("cam", title, "bad", Tr.Message(ex.Message)); }
    }

    // ---------------------------------------------------------------- Bericht

    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Bericht als ZIP: lesbarer Text, die bereinigten Druckerdaten und, wenn es einen gibt, der Mitschnitt.</summary>
    public static void WriteReport(Stream target, PrinterConfig cfg, IReadOnlyList<CheckStep> steps, JsonObject raw, PrinterStatus st, string version, DateTime at, string? logFile)
    {
        var scrub = new Scrubber(cfg);
        var clean = steps.Select(s => s with { Text = scrub.Text(s.Text) }).ToList();
        var read = JsonSerializer.SerializeToNode(st, Pretty)!.AsObject();
        read.Remove("name");
        read.Remove("id");
        using var zip = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true);

        var text = new StringBuilder();
        text.AppendLine(Tr.T("Materialmanager: Druckertest", "Materialmanager: printer test"));
        text.AppendLine($"{at:yyyy-MM-dd HH:mm}, Materialmanager {version}, {Environment.OSVersion.VersionString}");
        text.AppendLine($"{scrub.Text(cfg.Model)}, Firmware {st.Firmware ?? "?"}");
        text.AppendLine(Tr.T("Zugangscode, Seriennummern, Adressen und Dateinamen sind durch Platzhalter ersetzt.", "Access code, serial numbers, addresses and file names are replaced by placeholders."));
        text.AppendLine();
        foreach (var s in clean)
            text.AppendLine($"[{s.State switch { "ok" => "OK", "warn" => "!!", "bad" => Tr.T("FEHLER", "ERROR"), _ => "--" }}] {s.Title}: {s.Text}");
        Put(zip, Tr.T("Bericht.txt", "Report.txt"), text.ToString());

        Put(zip, "drucker.json", new JsonObject
        {
            ["version"] = version, ["at"] = at.ToString("s"), ["model"] = scrub.Text(cfg.Model), ["kind"] = cfg.Kind, ["camera"] = cfg.Camera,
            ["steps"] = JsonSerializer.SerializeToNode(clean, Pretty), ["read"] = scrub.Clean(read), ["raw"] = scrub.Clean(raw),
        }.ToJsonString(Pretty));

        if (logFile == null || !File.Exists(logFile)) return;
        using var o = new StreamWriter(zip.CreateEntry("mitschnitt.jsonl", CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
        foreach (var line in MessageRecorder.Lines(logFile)) o.WriteLine(line);
    }

    private static void Put(ZipArchive zip, string name, string content)
    {
        using var w = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
        w.Write(content);
    }
}

/// <summary>
/// Schreibt mit, was ein Drucker meldet, bereinigt und gepackt: je Zeile Zeit und Meldung. Endet kurz nach dem Druck
/// von selbst. Damit lässt sich ein Ablauf später ohne den Drucker nachspielen.
/// </summary>
public sealed class MessageRecorder : IDisposable
{
    /// <summary>Danach ist Schluss, auch ohne Druckende.</summary>
    public const long MaxBytes = 60_000_000;
    public static readonly TimeSpan MaxTime = TimeSpan.FromDays(4);
    /// <summary>So lange läuft er nach dem Druck weiter: Abkühlen, Fachwechsel und späte Meldungen gehören dazu.</summary>
    public static readonly TimeSpan Tail = TimeSpan.FromMinutes(3);

    private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly object _gate = new();
    private readonly Scrubber _scrub;
    private readonly FileStream _file;
    private readonly StreamWriter _out;
    private DateTime _flushed;
    private bool _printed;
    private DateTime? _over;
    private bool _closed;

    public DateTime Since { get; }
    public string Path { get; }
    public int Count { get; private set; }

    public MessageRecorder(string path, PrinterConfig cfg, JsonObject state, DateTime now)
    {
        Path = path;
        Since = _flushed = now;
        _scrub = new Scrubber(cfg);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        _file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        _out = new StreamWriter(new GZipStream(_file, CompressionLevel.Optimal), new UTF8Encoding(false));
        // Der Stand beim Start gehört dazu: P1/A1 melden danach nur noch Änderungen
        Write("start", state, now);
    }

    /// <summary>Eine Meldung anhängen. false = fertig, der Mitschnitt kann geschlossen werden.</summary>
    public bool Add(string text, string stage, DateTime now)
    {
        lock (_gate)
        {
            if (_closed) return false;
            if (JsonNode.Parse(text) is { } msg) Write("msg", msg, now);
            Count++;
            Stage(stage, now);
            if (now - _flushed > TimeSpan.FromSeconds(30))
            {
                _flushed = now;
                _out.Flush();
            }
            return !Done(now);
        }
    }

    private void Stage(string stage, DateTime now)
    {
        if (stage is "RUNNING" or "PAUSE" or "PREPARE" or "SLICING") (_printed, _over) = (true, null);
        else if (_printed && stage is "FINISH" or "FAILED" or "IDLE") _over ??= now;
    }

    /// <summary>Genug gesammelt? Auch ohne neue Meldung fragen: nach dem Druck schaltet mancher gleich aus.</summary>
    public bool Done(DateTime now)
    {
        lock (_gate) return _closed || now - Since > MaxTime || _file.Length > MaxBytes || (_over is { } end && now - end > Tail);
    }

    private void Write(string kind, JsonNode data, DateTime now) =>
        _out.WriteLine(new JsonObject { ["t"] = now.ToString("yyyy-MM-ddTHH:mm:ss.fff"), [kind] = _scrub.Clean(data) }.ToJsonString(Compact));

    /// <summary>Alle Zeilen. Nach einem Absturz oder mitten im Schreiben fehlt das Ende: dann bis dahin.</summary>
    public static IEnumerable<string> Lines(string path)
    {
        using var r = new StreamReader(new GZipStream(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), CompressionMode.Decompress));
        while (true)
        {
            string? line;
            try { line = r.ReadLine(); }
            catch (Exception ex) when (ex is InvalidDataException or IOException) { yield break; }
            if (line == null) yield break;
            // Halbe letzte Zeile weglassen
            if (line.EndsWith('}')) yield return line;
        }
    }

    public void Flush()
    {
        lock (_gate) if (!_closed) _out.Flush();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            _out.Dispose();
        }
    }
}
