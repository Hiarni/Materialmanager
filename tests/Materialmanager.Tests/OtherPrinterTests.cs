using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Printer;
using Materialmanager.Util;
using Xunit;

namespace Materialmanager.Tests;

/// <summary>Kleiner Webserver, der sich wie ein Drucker verhält; merkt sich, was er gefragt wurde.</summary>
internal sealed class FakePrinter : IDisposable
{
    public sealed record Request(string Method, string Path, string Body, Dictionary<string, string> Headers);

    private readonly HttpListener _http = new();
    private readonly Func<Request, (int Status, string Body)> _answer;
    public ConcurrentQueue<Request> Seen { get; } = new();
    public Dictionary<string, string> Reply { get; } = [];
    /// <summary>Diese Anfragen bleiben ohne Antwort (Verbindung steht).</summary>
    public volatile Func<Request, bool>? Silent;
    public string Address { get; }

    public FakePrinter(Func<Request, (int, string)> answer)
    {
        _answer = answer;
        using (var s = new TcpListener(IPAddress.Loopback, 0)) { s.Start(); Address = $"http://localhost:{((IPEndPoint)s.LocalEndpoint).Port}"; }
        _http.Prefixes.Add(Address + "/");
        _http.Start();
        _ = Task.Run(Loop);
    }

    private async Task Loop()
    {
        while (_http.IsListening)
        {
            HttpListenerContext c;
            try { c = await _http.GetContextAsync(); } catch { return; }
            try
            {
                using var ms = new MemoryStream();
                await c.Request.InputStream.CopyToAsync(ms);
                var q = new Request(c.Request.HttpMethod, c.Request.RawUrl!, Encoding.Latin1.GetString(ms.ToArray()), c.Request.Headers.AllKeys.ToDictionary(k => k!, k => c.Request.Headers[k]!, StringComparer.OrdinalIgnoreCase));
                Seen.Enqueue(q);
                if (Silent?.Invoke(q) == true) continue;
                var (status, body) = _answer(q);
                c.Response.StatusCode = status;
                foreach (var (k, v) in Reply) c.Response.Headers[k] = v;
                var b = Encoding.Latin1.GetBytes(body);
                c.Response.ContentLength64 = b.Length;
                await c.Response.OutputStream.WriteAsync(b);
                c.Response.Close();
            }
            catch { /* Gegenseite weg */ }
        }
    }

    public void Dispose() => _http.Close();
}

public class OtherPrinterTests
{
    private static JsonObject J(string s) => (JsonObject)JsonNode.Parse(s)!;
    private static PrinterConfig Cfg(string kind, string host = "printer.local", int slots = 0) => new() { Id = "p", Kind = kind, Host = host, AccessCode = "geheim", Slots = slots };

    // ---------------------------------------------------------------- Adressen

    [Theory]
    [InlineData("moonraker", "192.168.1.5", "http://192.168.1.5:7125/")]
    [InlineData("moonraker", "192.168.1.5:80", "http://192.168.1.5/")]
    [InlineData("moonraker", "http://k1.local", "http://k1.local/")]
    [InlineData("prusalink", " 192.168.1.6 ", "http://192.168.1.6/")]
    [InlineData("octoprint", "https://octopi.local/octoprint", "https://octopi.local/octoprint/")]
    public void AddressIsCompleted(string kind, string host, string expected) => Assert.Equal(expected, PrinterHttp.BaseOf(Cfg(kind, host))!.ToString());

    [Theory]
    [InlineData("")]
    [InlineData("ftp://x")]
    [InlineData("http://")]
    public void NonsenseIsNoAddress(string host) => Assert.Null(PrinterHttp.BaseOf(Cfg("moonraker", host)));

    [Theory]
    [InlineData("/webcam/?action=stream", "http://10.0.0.5:7125/", "http://10.0.0.5/webcam/?action=stream")]
    [InlineData("/webcam/?action=stream", "http://10.0.0.5:5000/", "http://10.0.0.5:5000/webcam/?action=stream")]
    [InlineData("http://localhost:8080/?action=stream", "http://10.0.0.5:7125/", "http://10.0.0.5:8080/?action=stream")]
    [InlineData("http://10.0.0.9/x", "http://10.0.0.5/", "http://10.0.0.9/x")]
    [InlineData("rtsp://10.0.0.9/x", "http://10.0.0.5/", null)]
    [InlineData("", "http://10.0.0.5/", null)]
    public void CameraAddressIsSeenFromHere(string url, string printer, string? expected) => Assert.Equal(expected, HttpPrinter.CameraUrl(url, new Uri(printer)));

    // ---------------------------------------------------------------- Anmeldung

    [Fact]
    public void DigestMatchesTheExampleOfTheStandard()
    {
        // RFC 7616, Abschnitt 3.9.1
        var d = new DigestAuth("Mufasa", "Circle of Life");
        const string nonce = "7ypf/xlj9XXwfDPEoM4URrv/xwf94BcCAzFZH4GiTo0v", cnonce = "f2/wE4q74E6zIJEtWaHKaf5wv/H5QzzpXusqGemxURZJ";
        Assert.Null(d.Header("GET", "/x"));
        Assert.True(d.Take($"realm=\"http-auth@example.org\", qop=\"auth, auth-int\", algorithm=MD5, nonce=\"{nonce}\", opaque=\"FQhe\""));
        Assert.Contains("response=\"8ca523f5e9506fed4657c9700eebdbec\"", d.Header("GET", "/dir/index.html", cnonce));
        Assert.Contains("nc=00000002", d.Header("GET", "/dir/index.html"));
        Assert.True(d.Take($"realm=\"http-auth@example.org\", qop=\"auth, auth-int\", algorithm=SHA-256, nonce=\"{nonce}\""));
        Assert.Contains("response=\"753927fa0e85d155564e2e272a28d1802ca10daf4496794697cf8db5856cb6c1\"", d.Header("GET", "/dir/index.html", cnonce));
        Assert.False(d.Take("realm=\"x\""));
    }

    // ---------------------------------------------------------------- Klipper

    private static JsonObject Klipper(string state, string more = "", string webhook = "ready") => J($$$$$"""
        {"info":{"klippy":"ready","version":"v0.12.0","nozzles":[0.4]},
         "status":{"webhooks":{"state":"{{{{{webhook}}}}}","state_message":"Hinweis"},"print_stats":{"state":"{{{{{state}}}}}","filename":"teile/Halter.gcode","print_duration":600,"message":"","info":{"total_layer":100,"current_layer":25}},
          "virtual_sdcard":{"progress":0.25},"display_status":{"progress":0.25},"gcode_move":{"speed_factor":1.1,"gcode_position":[0,0,5.0,0]},
          "toolhead":{"extruder":"extruder"},"extruder":{"temperature":219.8,"target":220},"heater_bed":{"temperature":64.9,"target":65},
          "temperature_sensor chamber":{"temperature":41},"output_pin caselight":{"value":1.0}{{{{{more}}}}}},
         "meta":{"estimated_time":2400,"layer_height":0.2,"first_layer_height":0.2,"object_height":20}}
        """);

    [Fact]
    public void KlipperStatusIsTranslated()
    {
        var s = MoonrakerPrinter.Parse(Klipper("printing"), Cfg("moonraker"));
        Assert.Equal(("RUNNING", "Halter.gcode", "teile/Halter.gcode", 25, 25, 100), (s.Stage, s.File, s.GcodeFile, s.Percent, s.Layer, s.TotalLayers));
        Assert.Equal((219.8, 220, 64.9, 41), (s.Nozzle, s.NozzleTarget, s.Bed, s.Chamber));
        Assert.Equal((110, true, "0.4"), (s.SpeedPercent, s.Light, s.NozzleDiameter));
        Assert.Equal(30, s.RemainingMin);   // Slicer und Tempo sind sich einig: noch 1800 s
        Assert.True(s.Caps.Light);
        Assert.False(s.Caps.Skip);
        Assert.Equal("ext:0", Assert.Single(s.External).Slot);
        Assert.Equal("ext:0", s.ActiveSlot);
    }

    [Theory]
    [InlineData("paused", "ready", "PAUSE", false)]
    [InlineData("complete", "ready", "FINISH", false)]
    [InlineData("cancelled", "ready", "FAILED", true)]
    [InlineData("error", "ready", "FAILED", false)]
    [InlineData("standby", "ready", "IDLE", false)]
    [InlineData("printing", "shutdown", "FAILED", false)]
    [InlineData("standby", "shutdown", "OFFLINE", false)]
    public void KlipperStagesAreTranslated(string state, string webhook, string stage, bool cancelled)
    {
        var s = MoonrakerPrinter.Parse(Klipper(state, "", webhook), Cfg("moonraker"));
        Assert.Equal((stage, cancelled), (s.Stage, s.Cancelled));
        if (webhook != "ready") Assert.Equal("Hinweis", s.PrintErrorText);
    }

    [Fact]
    public void KlipperObjectsCanBeSkippedByNumber()
    {
        var s = MoonrakerPrinter.Parse(Klipper("printing", ""","exclude_object":{"objects":[{"name":"A"},{"name":"B"}],"excluded_objects":["B"]}"""), Cfg("moonraker"));
        Assert.True(s.Caps.Skip);
        Assert.Equal([2], s.SkippedObjects);
    }

    [Fact]
    public void KlipperWithSeveralToolsHasOneSlotEach()
    {
        var s = MoonrakerPrinter.Parse(Klipper("printing", ""","extruder1":{"temperature":30,"target":0}"""), Cfg("moonraker"));
        Assert.Equal(["ext:0", "ext:1"], s.External.Select(x => x.Slot));
        Assert.Equal(2, s.Nozzles.Count);
        // MMU: mehr Plätze als Düsen, der gerade benutzte ist dann nicht bekannt
        var mmu = MoonrakerPrinter.Parse(Klipper("printing"), Cfg("moonraker", slots: 5));
        Assert.Equal((5, (string?)null), (mmu.External.Count, mmu.ActiveSlot));
    }

    [Fact]
    public void KlipperQueryAsksOnlyForWhatExists()
    {
        var q = MoonrakerPrinter.QueryFor(["webhooks", "print_stats", "extruder", "extruder1", "gcode_macro LIGHT", "led flash", "neopixel chamber_light", "output_pin fan0", "temperature_sensor mcu"]);
        Assert.Equal(["webhooks", "print_stats", "extruder", "extruder1", "neopixel chamber_light"], q.Select(x => x.Key));
    }

    [Fact]
    public void KlipperUsageComesFromTheFileDetails()
    {
        var one = Assert.Single(MoonrakerPrinter.Usage(J("""{"filament_weight_total":12.346,"filament_type":"PETG"}""")));
        Assert.Equal((1, 12.35, "PETG"), (one.Id, one.Grams, one.Type));
        var two = MoonrakerPrinter.Usage(J("""{"filament_weights":[5,0,7.5],"filament_type":["PLA","PLA","PETG"],"filament_colors":["#ff0000","#00ff00","#0000ff"]}"""));
        Assert.Equal([(1, 5.0, "PLA", "#FF0000"), (2, 0.0, "PLA", "#00FF00"), (3, 7.5, "PETG", "#0000FF")], two.Select(x => (x.Id, x.Grams, x.Type, x.Color)));
        // Zwei Filamente, aber nur eine Summe: welches wie viel, weiß nur die Datei
        Assert.Empty(MoonrakerPrinter.Usage(J("""{"filament_weight_total":12,"filament_type":"PLA;PETG"}""")));
        Assert.Empty(MoonrakerPrinter.Usage(null));
    }

    [Fact]
    public void KlipperCameraIsTheFirstThatCanBeShown()
    {
        var cams = (JsonArray)JsonNode.Parse("""
            [{"enabled":false,"service":"mjpegstreamer","stream_url":"/off"},
             {"enabled":true,"service":"webrtc-camerastreamer","stream_url":"/webcam/webrtc","snapshot_url":"/webcam/?action=snapshot","rotation":180,"flip_horizontal":true}]
            """)!;
        var c = MoonrakerPrinter.PickCamera(cams, new Uri("http://10.0.0.5:7125/"))!;
        Assert.Equal((null, "http://10.0.0.5/webcam/?action=snapshot", 180, true, false), (c.StreamUrl, c.SnapshotUrl, c.Rotate, c.FlipH, c.FlipV));
        Assert.Null(MoonrakerPrinter.PickCamera(null, new Uri("http://10.0.0.5/")));
    }

    [Theory]
    [InlineData(0, 0, 3600.0, 60)]     // ganz am Anfang nur die Schätzung des Slicers
    [InlineData(0.5, 1800, null, 30)]  // ohne Schätzung das Tempo
    [InlineData(0, 0, null, 0)]
    public void RemainingTime(double part, double spent, double? estimate, int minutes) => Assert.Equal(minutes, MoonrakerPrinter.Remaining(part, spent, estimate));

    [Fact]
    public async Task KlipperFromConnectingToPrinting()
    {
        var state = "standby";
        using var web = new FakePrinter(q => q.Path.Split('?')[0] switch
        {
            "/server/info" => (200, """{"result":{"klippy_state":"ready"}}"""),
            "/printer/info" => (200, """{"result":{"state_message":"","software_version":"v1"}}"""),
            "/printer/objects/list" => (200, """{"result":{"objects":["print_stats","webhooks","extruder","output_pin light"]}}"""),
            "/printer/objects/query" when q.Method == "GET" => (200, """{"result":{"status":{"configfile":{"settings":{"extruder":{"nozzle_diameter":0.6}}}}}}"""),
            "/printer/objects/query" => (200, $$$$$"""{"result":{"status":{"print_stats":{"state":"{{{{{state}}}}}","filename":"","print_duration":0},"webhooks":{"state":"ready"},"extruder":{"temperature":20,"target":0},"output_pin light":{"value":0}}}}"""),
            "/server/webcams/list" => (404, "{}"),
            "/server/files/upload" => (201, """{"item":{"path":"Teil 1.gcode","root":"gcodes"}}"""),
            _ => (200, """{"result":"ok"}"""),
        });
        var cfg = Cfg("moonraker", web.Address);
        await using var p = PrinterLink.Create(cfg);
        await Connected(p);
        var st = p.Status();
        Assert.Equal(("IDLE", "0.6", "v1", false, "none"), (st.Stage, st.NozzleDiameter, st.Firmware, st.CameraEnabled, st.CameraKind));
        Assert.All(web.Seen, q => Assert.Equal("geheim", q.Headers["X-Api-Key"]));

        var file = Path.Combine(Path.GetTempPath(), "mm-" + Guid.NewGuid().ToString("N") + ".gcode");
        try
        {
            await File.WriteAllTextAsync(file, "G28\nM84\n");
            var steps = new List<double>();
            var remote = await PrinterStorage.Upload(cfg, file, "/Teil 1.gcode", new InlineProgress<double>(steps.Add));
            Assert.Equal("/Teil 1.gcode", remote);
            Assert.Equal(100, steps[^1]);
            var up = web.Seen.Single(q => q.Path == "/server/files/upload");
            Assert.Contains("name=\"file\"; filename=\"Teil 1.gcode\"", up.Body);
            Assert.Contains("G28\nM84\n", up.Body);
            Assert.Contains("name=\"print\"\r\n\r\nfalse", up.Body);
            await p.StartFile(remote);
            await p.SetLight(true);
            await p.Speed(125);
        }
        finally { File.Delete(file); }
        Assert.Contains(web.Seen, q => q is { Method: "POST", Path: "/printer/print/start?filename=Teil%201.gcode" });
        Assert.Contains(web.Seen, q => q.Body.Contains("SET_PIN PIN=light VALUE=1"));
        Assert.Contains(web.Seen, q => q.Body.Contains("M220 S125"));
    }

    [Fact]
    public async Task UploadKeepsUmlautsInTheName()
    {
        var file = Path.Combine(Path.GetTempPath(), "mm-" + Guid.NewGuid().ToString("N") + ".gcode");
        try
        {
            await File.WriteAllTextAsync(file, "G28\n");
            using var form = FileUpload.Form(file, "Lüfter groß.gcode", null, null, ("print", "false"));
            var length = form.Headers.ContentLength;   // vor dem Lesen: so geht sie an den Drucker
            var bytes = await form.ReadAsByteArrayAsync();
            Assert.Equal(bytes.Length, length);
            var body = Encoding.UTF8.GetString(bytes);
            Assert.Contains("Content-Disposition: form-data; name=\"file\"; filename=\"Lüfter groß.gcode\"\r\n", body);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public async Task AnAddressWithAPathIsNotDoubled()
    {
        using var web = new FakePrinter(_ => (200, "{}"));
        using var http = new PrinterHttp(Cfg("prusalink", web.Address + "/prusa"));
        foreach (var path in new[] { "api/a", "/api/b", "/prusa/api/c", "/prusage/d" }) await http.Get(path);
        Assert.Equal(["/prusa/api/a", "/prusa/api/b", "/prusa/api/c", "/prusa/prusage/d"], web.Seen.Select(q => q.Path));
    }

    [Fact]
    public async Task AnEndlessAnswerIsRefused()
    {
        using var web = new FakePrinter(_ => (200, new string('x', PrinterHttp.MaxAnswer + 1)));
        using var http = new PrinterHttp(Cfg("octoprint", web.Address));
        Assert.Contains("zu groß", (await Assert.ThrowsAsync<IOException>(() => http.Get("api/job"))).Message);
        var cfg = Cfg("moonraker", "http://localhost:9");
        var said = new TaskCompletionSource<string>();
        using var cam = new CameraStream(cfg, "http", null, null, new CameraSource(null, web.Address + "/live.mp4"));
        cam.Failed += e => said.TrySetResult(e);
        cam.Start();
        Assert.Contains("zu groß", await said.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    // ---------------------------------------------------------------- Ganzer Druck mit Buchung

    /// <summary>Klipper-Drucker, dessen Druck man von außen weiterschaltet.</summary>
    private sealed class KlipperJob : IDisposable
    {
        public volatile string State = "standby", File = "";
        public double Progress;
        public double? Shown;   // display_status (M73), wenn der Drucker es hat
        public string? Refuse;
        public Func<string, (int, string)> Meta = _ => (200, """{"result":{"estimated_time":200,"filament_weight_total":20.5,"filament_type":"PLA"}}""");
        /// <summary>Eigener Verlauf des Druckers; null = er führt keinen.</summary>
        public volatile Func<string>? History;
        public volatile Func<string, string>? Pages;
        public FakePrinter Web { get; }
        public KlipperJob() => Web = new FakePrinter(q => q.Path.Split('?')[0] switch
        {
            "/server/info" => (200, """{"result":{"klippy_state":"ready"}}"""),
            "/printer/info" => (200, """{"result":{}}"""),
            "/printer/objects/list" => (200, """{"result":{"objects":["print_stats","webhooks","virtual_sdcard","display_status","extruder"]}}"""),
            "/printer/objects/query" when q.Method == "GET" => (404, "{}"),
            "/printer/objects/query" => (200, new JsonObject { ["result"] = new JsonObject { ["status"] = new JsonObject
            {
                ["print_stats"] = new JsonObject { ["state"] = State, ["filename"] = File, ["print_duration"] = 100 },
                ["virtual_sdcard"] = new JsonObject { ["progress"] = Progress },
                ["display_status"] = new JsonObject { ["progress"] = Shown ?? Progress },
                ["webhooks"] = new JsonObject { ["state"] = "ready" },
                ["extruder"] = new JsonObject { ["temperature"] = 200, ["target"] = 200 },
            } } }.ToJsonString()),
            "/server/history/list" when Pages is { } h => (200, "{\"result\":{\"jobs\":[" + h(q.Path) + "]}}"),
            "/server/history/list" when History is { } h => (200, "{\"result\":{\"count\":1,\"jobs\":[" + h() + "]}}"),
            "/server/files/metadata" => Meta(q.Path),
            "/server/files/gcodes/Cura.gcode" => (200, ";FLAVOR:Marlin\n;TIME:600\n;Filament used: 4.0m\nG28\n"),
            "/server/files/gcodes/Leer.gcode" => (200, "G28\nG1 X5\n"),
            "/server/files/upload" => (201, """{"item":{"path":"Teil.gcode"}}"""),
            "/printer/print/start" when Refuse != null => (400, new JsonObject { ["error"] = new JsonObject { ["code"] = 400, ["message"] = Refuse } }.ToJsonString()),
            "/printer/print/start" => Started(),
            _ => (404, "{}"),
        });
        private (int, string) Started() { (State, File, Progress) = ("printing", "Teil.gcode", 0.01); return (200, """{"result":"ok"}"""); }
        public void Dispose() => Web.Dispose();
    }

    private static Store StoreFor(KlipperJob k, string dir)
    {
        var store = new Store();
        store.Write(d =>
        {
            (d.Settings.Libraries, d.Settings.QueueFolder, d.Settings.ArchiveFolder) = ([], dir, Path.Combine(dir, "archiv"));
            (d.Settings.UsageBooking, d.Settings.JobPhoto) = ("auto", false);
            (d.Jobs, d.Usage, d.Spools) = ([], [], [new Spool { Id = "s", Material = "PLA", Remaining = 500 }]);
            var cfg = Cfg("moonraker", k.Web.Address);
            (cfg.Name, cfg.Camera) = ("Voron", "off");
            d.Printers = [cfg];
            d.SlotLinks = [new SlotLink { PrinterId = "p", Slot = "ext:0", SpoolId = "s" }];
        });
        return store;
    }

    private static async Task Until(Func<bool> done, string what)
    {
        for (var i = 0; i < 300; i++) { if (done()) return; await Task.Delay(50); }
        Assert.Fail("Nicht eingetreten: " + what);
    }

    [Theory]
    [InlineData("complete", 479.5)]    // ganz: 20,5 g
    [InlineData("cancelled", 491.8)]   // bei 40 % abgebrochen: nur dieser Anteil
    public async Task APrintStartedElsewhereIsBookedOnTheAssignedSpool(string end, double left)
    {
        var dir = Directory.CreateTempSubdirectory("mm-q-").FullName;
        using var k = new KlipperJob();
        var store = StoreFor(k, dir);
        try
        {
            using var lib = new Library(store);
            await using var m = new PrinterManager(store, lib);
            var asked = false;
            m.Notify += (ev, _) => asked |= ev == "job.review";
            m.ApplyConfigs();
            await Until(() => m.All()[0].Link == "online", "verbunden");
            Assert.Equal("s", m.All()[0].External[0].SpoolId);
            (k.File, k.Progress, k.State) = ("Vase.gcode", 0.4, "printing");
            await Until(() => store.Read(d => d.Jobs.Any(j => j.FileFetched)), "Verbrauch gelesen");
            var job = store.Snapshot(d => d.Jobs.Single());
            Assert.Equal(("Vase", "running", 20.5, "s"), (Library.StripExt(job.Name), job.Result, job.Filaments.Single().Grams, job.Filaments.Single().SpoolId));
            (k.State, k.Progress) = (end, end == "complete" ? 1 : 0.4);
            await Until(() => store.Read(d => d.Jobs.Single().Result != "running"), "Druckende");
            await Until(() => asked || store.Read(d => d.Jobs.Single().Booked), "gebucht oder gefragt");
            Assert.Equal(end == "complete" ? "finished" : "cancelled", store.Read(d => d.Jobs.Single().Result));
            Assert.Equal(left, store.Read(d => d.Spools.Single().Remaining), 1);
        }
        finally { store.Dispose(); Directory.Delete(dir, true); }
    }

    private static async Task WithManager(KlipperJob k, Func<Store, PrinterManager, Task> run, Action<AppData>? prepare = null)
    {
        var dir = Directory.CreateTempSubdirectory("mm-q-").FullName;
        var store = StoreFor(k, dir);
        if (prepare != null) store.Write(prepare);
        try
        {
            using var lib = new Library(store);
            await using var m = new PrinterManager(store, lib);
            m.ApplyConfigs();
            await Until(() => m.All()[0].Link == "online", "verbunden");
            await run(store, m);
        }
        finally { store.Dispose(); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task PrintsMissedWhileTheAppWasOffAreAddedFromThePrintersHistory()
    {
        using var k = new KlipperJob();
        double Unix(double hoursAgo) => DateTimeOffset.UtcNow.AddHours(-hoursAgo).ToUnixTimeSeconds();
        string Past(string file, string status, double from, double to, double mm) => string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $$$"""{"filename":"teile/{{{file}}}","status":"{{{status}}}","start_time":{{{Unix(from)}}},"end_time":{{{Unix(to)}}},"total_duration":{{{(from - to) * 3600}}},"filament_used":{{{mm}}},"metadata":{"filament_total":10000,"filament_weight_total":30,"filament_type":"PLA"}}""");
        k.History = () => string.Join(",", Past("Neu.gcode", "completed", 3, 2, 10000), Past("Abbruch.gcode", "cancelled", 5, 4.5, 4000), Past("Nichts.gcode", "cancelled", 6, 5.9, 0), Past("Alt.gcode", "completed", 60, 59, 10000));
        await WithManager(k, async (store, m) =>
        {
            await Until(() => store.Read(d => d.Jobs.Count == 2), "nachgetragen");
            await Task.Delay(300);
            var jobs = store.Snapshot(d => d.Jobs.ToList());
            var (left, mark) = store.Read(d => (d.Spools.Single().Remaining, d.Printers.Single().HistoryMark));
            Assert.Equal(["Abbruch.gcode", "Neu.gcode"], jobs.Select(j => j.Name));   // nichts gedruckt und längst abgeglichen: beide nicht dabei
            Assert.Equal(["cancelled", "finished"], jobs.Select(j => j.Result));
            Assert.Equal([12, 30], jobs.Select(j => j.Filaments.Single().Grams));
            // Welche Spule damals steckte, ist nicht sicher: vorgeschlagen, aber nichts von selbst abgebucht
            Assert.All(jobs, j => Assert.Equal(("s", true, false), (j.Filaments.Single().SpoolId, j.Filaments.Single().Guessed, j.Booked)));
            Assert.Equal((500, 3600), (left, jobs[1].DurationSec!.Value));
            Assert.InRange(mark - Unix(2), -5, 5);
            // Beim nächsten Verbinden kommt nichts doppelt
            ((MoonrakerPrinter)m.Get("p")).HistoryDue = true;
            await Until(() => k.Web.Seen.Count(q => q.Path.StartsWith("/server/history")) > 1, "noch einmal gefragt");
            await Task.Delay(300);
            Assert.Equal(2, store.Read(d => d.Jobs.Count));
        }, d => d.Printers.Single().HistoryMark = Unix(48));
    }

    [Fact]
    public async Task TheFirstLookAtAPrintersHistoryOnlyRemembersTheTime()
    {
        using var k = new KlipperJob { History = () => """{"filename":"Alt.gcode","status":"completed","start_time":1700000000,"end_time":1700003600,"filament_used":10000}""" };
        await WithManager(k, async (store, _) =>
        {
            await Until(() => store.Read(d => d.Printers.Single().HistoryMark > 1700003600), "gemerkt");
            Assert.Equal(0, store.Read(d => d.Jobs.Count));
        });
    }

    private static string PastJob(string file, string status, double hoursAgo, double hours = 0.01) => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $$$"""{"filename":"{{{file}}}","status":"{{{status}}}","start_time":{{{UnixAgo(hoursAgo + hours)}}},"end_time":{{{(status == "in_progress" ? "null" : UnixAgo(hoursAgo))}}},"total_duration":{{{hours * 3600}}},"filament_used":10000,"metadata":{"filament_total":10000,"filament_weight_total":30}}""");
    private static long UnixAgo(double hours) => DateTimeOffset.UtcNow.AddHours(-hours).ToUnixTimeSeconds();

    [Fact]
    public async Task MoreThanOnePageOfMissedPrintsIsRead()
    {
        var all = Enumerable.Range(0, 150).Select(i => PastJob($"T{i}.gcode", "completed", 1 + i)).ToList();
        using var k = new KlipperJob { Pages = path => string.Join(",", all.Skip(int.Parse(System.Text.RegularExpressions.Regex.Match(path, @"[?&]start=(\d+)").Groups[1].Value)).Take(100)) };
        await WithManager(k, async (store, _) => await Until(() => store.Read(d => d.Jobs.Count) == 150, "alle nachgetragen"), d => d.Printers.Single().HistoryMark = UnixAgo(400));
    }

    [Fact]
    public async Task APrintSlidingOntoTheNextPageIsAddedOnce()
    {
        // Während des Lesens kam ein Eintrag dazu: der letzte der ersten Seite steht auch am Anfang der zweiten
        var all = Enumerable.Range(0, 120).Select(i => PastJob($"T{i}.gcode", "completed", 1 + i)).ToList();
        using var k = new KlipperJob { Pages = path => string.Join(",", path.Contains("start=100") ? all.Skip(99) : all.Take(100)) };
        await WithManager(k, async (store, _) =>
        {
            await Until(() => store.Read(d => d.Jobs.Count) >= 120, "alle nachgetragen");
            await Task.Delay(200);
            Assert.Equal(120, store.Read(d => d.Jobs.Count));
        }, d => d.Printers.Single().HistoryMark = UnixAgo(400));
    }

    [Fact]
    public async Task AClockRunningBehindDoesNotBringOldPrintsBack()
    {
        // Der Drucker hat seine Uhr nach dem Einschalten noch nicht gestellt
        using var k = new KlipperJob { History = () => PastJob("Alt.gcode", "completed", 60) };
        k.Web.Reply["Date"] = DateTimeOffset.UtcNow.AddDays(-30).ToString("r");
        var mark = UnixAgo(48);
        await WithManager(k, async (store, _) =>
        {
            await Until(() => k.Web.Seen.Any(q => q.Path.StartsWith("/server/history")), "gefragt");
            await Task.Delay(500);
            Assert.Equal((mark, 0), store.Read(d => ((long)d.Printers.Single().HistoryMark, d.Jobs.Count)));
        }, d => d.Printers.Single().HistoryMark = mark);
    }

    [Fact]
    public async Task WhatTheUserBookedIsNoLongerCorrected()
    {
        using var k = new KlipperJob();
        await WithManager(k, (store, m) =>
        {
            foreach (var auto in new[] { true, false })
            {
                store.Write(d => d.Jobs = [new PrintJob { Id = "a", PrinterId = "p", Result = "finished", EndLate = true, StartedAt = Now.Iso(), EndedAt = Now.Iso() }]);
                m.Book("a", [new JobFilament { Index = 1, Grams = 5, SpoolId = "s" }], auto);
                Assert.Equal(auto ? true : null, store.Read(d => d.Jobs.Single().EndLate));
            }
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task AWrongPrinterClockNeitherBringsOldPrintsNorBlocksNewOnes()
    {
        // Erster Kontakt, bevor der Drucker seine Uhr gestellt hat: sein neuester Eintrag liegt für ihn in der Zukunft
        using (var k = new KlipperJob { History = () => PastJob("Alt.gcode", "completed", -24) })
            await WithManager(k, async (store, _) => await Until(() => store.Read(d => d.Printers.Single().HistoryMark) >= UnixAgo(-23.9), "neuester Eintrag gemerkt"));
        // Die Uhr ging früher ein Jahr vor
        var done = PastJob("Falsch.gcode", "completed", -8000);
        using var k2 = new KlipperJob { History = () => done };
        await WithManager(k2, async (store, m) =>
        {
            await Until(() => store.Read(d => d.Printers.Single().HistoryMark) <= UnixAgo(-0.01), "Marke zurückgesetzt");
            await Task.Delay(1100);
            done += "," + PastJob("Neu.gcode", "completed", 0);
            ((MoonrakerPrinter)m.Get("p")).HistoryDue = true;
            await Until(() => store.Read(d => d.Jobs.Count) > 0, "nachgetragen");
            Assert.Equal("Neu.gcode", store.Read(d => d.Jobs.Single().Name));
        }, d => d.Printers.Single().HistoryMark = UnixAgo(-8760));
    }

    [Fact]
    public async Task AGuessedEndIsCorrectedByThePrintersHistory()
    {
        // Vor 5 Stunden bei 20 % zuletzt gesehen, dann schlief der PC. Am Drucker abgebrochen, seither lief eine andere Datei
        using var k = new KlipperJob { State = "complete", File = "Vase.gcode", Progress = 1 };
        k.History = () => string.Join(",", PastJob("Vase.gcode", "completed", 1, 2), PastJob("Halter.gcode", "cancelled", 4.5, 1).Replace("\"filament_used\":10000", "\"filament_used\":3000"));
        await WithManager(k, async (store, _) =>
        {
            await Until(() => store.Read(d => d.Jobs.Count == 2 && d.Jobs[0].EndOpen == false), "geklärt und nachgetragen");
            var j = store.Snapshot(d => d.Jobs[0]);
            Assert.Equal(("cancelled", 30, 15, false), (j.Result, j.Percent, j.Filaments.Single().Grams, j.Booked));
            // Von selbst gebucht und wieder zurückgenommen
            Assert.Equal("500 ", store.Read(d => d.Spools.Single().Remaining + " " + string.Join("; ", d.Usage.Select(u => $"{u.Note} {u.Grams}"))));
            // Die Wartung wurde erst nach beiden Drucken erledigt
            var m = store.Read(d => Maintenance.Evaluate(d, d.Maintenance.Single()).HoursSince);
            Assert.InRange(m, 0, 0.1);
        }, d =>
        {
            d.Settings.UsageBooking = "auto";
            d.Printers.Single().HistoryMark = UnixAgo(48);
            d.Jobs = [new PrintJob { Id = "a", Name = "Halter.gcode", PrinterId = "p", Result = "running", StartedAt = Now.Iso(DateTime.Now.AddHours(-5.5)), SeenAt = Now.Iso(DateTime.Now.AddHours(-5)), SeenRemainingMin = 100, Percent = 20, PercentOfFile = true, FileFetched = true, Filaments = [new JobFilament { Index = 1, Grams = 50, SpoolId = "s", Type = "PLA" }] }];
            d.Maintenance = [new MaintTask { Id = "m", PrinterId = "p", EveryHours = 50, DoneAt = Now.Iso(DateTime.Now.AddMinutes(-10)) }];
        });
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]   // inzwischen noch einmal aus dem Archiv gedruckt: dort gehört die Datei hin
    public async Task AFileArchivedOnAGuessReturnsToTheQueue(bool printedAgain, bool returns)
    {
        // Als „fertig“ geraten und die Datei weggelegt; erst danach sagt der Verlauf des Druckers „abgebrochen“
        var known = false;
        using var k = new KlipperJob { State = "complete", File = "Vase.gcode", Progress = 1 };
        k.History = () => string.Join(",", new[] { PastJob("Vase.gcode", "completed", 1, 2) }.Concat(Volatile.Read(ref known) ? [PastJob("Halter.gcode", "cancelled", 4.5, 1)] : []));
        string queued = "", other = "";
        await WithManager(k, async (store, m) =>
        {
            await Until(() => store.Read(d => d.Jobs.Any(j => j.Id == "a" && j.FilePath!.Contains("archiv"))), "ins Archiv gelegt");
            Assert.False(File.Exists(queued));
            store.Write(d =>
            {
                d.Printers.Single().HistoryMark = UnixAgo(48);
                if (printedAgain) d.Jobs.Add(new PrintJob { Id = "b", Name = "Halter", PrinterId = "x", Result = "finished", FilePath = d.Jobs.Single(j => j.Id == "a").FilePath });
            });
            Volatile.Write(ref known, true);
            ((MoonrakerPrinter)m.Get("p")).HistoryDue = true;
            await Until(() => store.Read(d => d.Jobs.Single(j => j.Id == "a").Result == "cancelled"), "berichtigt");
            if (returns) await Until(() => File.Exists(queued) && store.Read(d => d.Settings.QueueOrder.FirstOrDefault() == queued), "wieder oben in der Warteschlange");
            else await Task.Delay(400);
            Assert.Equal(returns, File.Exists(queued));
            var path = store.Read(d => d.Jobs.Single(j => j.Id == "a").FilePath!);
            Assert.True(File.Exists(path));
            Assert.Equal(returns ? [queued, other] : [other], store.Read(d => d.Settings.QueueOrder.ToList()));
        }, d =>
        {
            (queued, other) = (Path.Combine(d.Settings.QueueFolder, "Halter.gcode"), Path.Combine(d.Settings.QueueFolder, "Andere.gcode"));
            File.WriteAllText(queued, "G28\n");
            File.WriteAllText(other, "G28\n");
            (d.Settings.ArchiveAfterPrint, d.Settings.ArchiveByMonth, d.Settings.RequeueTop, d.Settings.QueueOrder) = (true, false, true, [queued, other]);
            d.Printers.Single().HistoryMark = UnixAgo(0.5);
            d.Jobs = [new PrintJob { Id = "a", Name = "Halter.gcode", FilePath = queued, PrinterId = "p", Result = "running", StartedAt = Now.Iso(DateTime.Now.AddHours(-5.5)), SeenAt = Now.Iso(DateTime.Now.AddHours(-5)), SeenRemainingMin = 100, Percent = 20, PercentOfFile = true, FileFetched = true, Filaments = [new JobFilament { Index = 1, Grams = 50, SpoolId = "s", Type = "PLA" }] }];
        });
    }

    [Fact]
    public async Task AnEntryStillBeingWrittenIsReadAgain()
    {
        var asked = 0;
        using var k = new KlipperJob { History = () => PastJob("Eben.gcode", ++asked == 1 ? "in_progress" : "completed", 0.1) };
        await WithManager(k, async (store, _) =>
        {
            await Until(() => store.Read(d => d.Printers.Single().HistoryMark) > UnixAgo(1), "beim zweiten Mal gelesen");
            Assert.Equal(2, asked);
        }, d => d.Printers.Single().HistoryMark = UnixAgo(48));
    }

    [Fact]
    public async Task APlannedPrintNoticesAnotherSpool()
    {
        using var k = new KlipperJob();
        await WithManager(k, async (store, m) =>
        {
            await Task.CompletedTask;
            store.Write(d => d.Spools.Add(new Spool { Id = "petg", Material = "PETG" }));
            var file = Path.Combine(Path.GetTempPath(), "mm-" + Guid.NewGuid().ToString("N") + ".gcode");
            File.WriteAllText(file, "G28\n");
            try
            {
                var sp = m.Schedule(new ScheduledPrint { PrinterId = "p", Path = file, At = Now.Iso(DateTime.Now.AddHours(1)), Slots = ["ext:0"] });
                Assert.Equal(["PLA"], sp.SlotTypes);
                Assert.Null(PrinterManager.SlotMismatch(sp, m.All()[0]));
                store.Write(d => d.SlotLinks.Single(l => l.PrinterId == "p").SpoolId = "petg");
                Assert.Contains("PETG", PrinterManager.SlotMismatch(sp, m.All()[0]));
            }
            finally { File.Delete(file); }
        });
    }

    [Fact]
    public async Task ALateLookupNeverTakesTheNextPrintsFile()
    {
        // A lässt sich erst nach seinem Ende auslesen, da druckt schon B
        var open = false;
        using var k = new KlipperJob { Meta = p => p.Contains("B.gcode") ? (200, """{"result":{"filament_weight_total":99,"filament_type":"PLA"}}""")
            : Volatile.Read(ref open) ? (200, """{"result":{"filament_weight_total":7,"filament_type":"PLA"}}""") : (500, "{}") };
        await WithManager(k, async (store, m) =>
        {
            (k.File, k.Progress, k.State) = ("A.gcode", 0.5, "printing");
            await Until(() => store.Read(d => d.Jobs.Count == 1 && d.Jobs[0].Percent == 50), "A läuft");
            Volatile.Write(ref open, true);
            (k.File, k.Progress) = ("B.gcode", 0.1);
            await Until(() => store.Read(d => d.Jobs.Count == 2 && d.Jobs.All(j => j.FileFetched)), "beide ausgelesen");
            // Abgebrochen bei 50 %: die Hälfte von A, nicht etwas von B
            Assert.Equal(3.5, store.Read(d => d.Jobs.Single(j => j.Name.StartsWith('A')).Filaments.Single().Grams), 1);
            Assert.Equal(99, store.Read(d => d.Jobs.Single(j => j.Name.StartsWith('B')).Filaments.Single().Grams));
        });
    }

    [Fact]
    public async Task WithoutAWeightTheFileItselfIsRead()
    {
        using var k = new KlipperJob { Meta = _ => (200, """{"result":{"estimated_time":600,"size":60}}""") };
        await WithManager(k, async (store, m) =>
        {
            (k.File, k.Progress, k.State) = ("Cura.gcode", 0.5, "printing");
            await Until(() => store.Read(d => d.Jobs.Any(j => j.FileFetched)), "Datei gelesen");
            Assert.InRange(store.Read(d => d.Jobs.Single().Filaments.Single().Grams), 11.5, 12.5);
        });
    }

    [Fact]
    public async Task APausedPrintStaysOnePrint()
    {
        // Klipper: M73 zählt nach Zeit (30 %), in der Pause meldet display_status die Stelle in der Datei (60 %)
        using var k = new KlipperJob();
        await WithManager(k, async (store, m) =>
        {
            (k.File, k.Shown, k.Progress, k.State) = ("Vase.gcode", 0.30, 0.60, "printing");
            await Until(() => store.Read(d => d.Jobs.Any(j => j.FileFetched)), "läuft");
            (k.Shown, k.State) = (0.60, "paused");
            await Until(() => m.All()[0].Stage == "PAUSE", "Pause");
            await Task.Delay(300);
            (k.Shown, k.Progress, k.State) = (0.31, 0.61, "printing");
            await Until(() => store.Read(d => d.Jobs[0].Percent == 61), "läuft weiter");
            Assert.Equal("running", store.Read(d => d.Jobs.Single().Result));
        });
    }

    [Fact]
    public async Task TheWrongMaterialInAPlaceIsAskedAbout()
    {
        using var k = new KlipperJob { Meta = _ => (200, """{"result":{"estimated_time":200,"filament_weight_total":20.5,"filament_type":"PETG","filament_colors":["#888888"]}}""") };
        await WithManager(k, async (store, m) =>
        {
            store.Write(d => d.Spools[0].Colors = ["#888888"]);   // gleiche Farbe, aber PLA
            var asked = false;
            m.Notify += (ev, _) => asked |= ev == "job.review";
            (k.File, k.Progress, k.State) = ("Halter.gcode", 0.4, "printing");
            await Until(() => store.Read(d => d.Jobs.Any(j => j.FileFetched)), "läuft");
            Assert.Equal("ext:0", store.Read(d => d.Jobs[0].Filaments[0].Slot));
            (k.State, k.Progress) = ("complete", 1);
            await Until(() => asked, "nachgefragt");
            Assert.Equal((false, 500.0), store.Read(d => (d.Jobs.Single().Booked, d.Spools[0].Remaining)));
        });
    }

    [Theory]
    [InlineData("prusalink", 97, "finished")]    // Ende am Display schon bestätigt
    [InlineData("moonraker", 97, "finished")]
    [InlineData("prusalink", 60, "cancelled")]
    [InlineData("bambu", 97, "cancelled")]       // meldet „fertig“ bis zum nächsten Druck
    [InlineData("octoprint", 97, "cancelled")]   // steht nach dem Ende bei 100 %, nach einem Abbruch bei 0
    [InlineData("moonraker", 97, "cancelled", 30)]   // nach einer Lücke: vielleicht Stromausfall, AfterGap entscheidet
    public void ReadyShortlyBeforeTheEndMeansFinished(string kind, int percent, string expected, int minutesAgo = 0)
    {
        var now = DateTime.Now;
        Assert.Equal((expected, false), PrinterManager.Plan(true, "a", percent, new PrinterStatus { Kind = kind, Stage = "IDLE" }, new(now.AddMinutes(-minutesAgo), 2), now));
    }

    [Fact]
    public async Task ALaterFilamentOfTheFileInTheOnlyPlaceIsNotAGuess()
    {
        using var k = new KlipperJob { Meta = _ => (200, """{"result":{"estimated_time":200,"filament_weight_total":20.5,"filament_weights":[0,0,20.5],"filament_type":"PLA;PLA;PLA"}}""") };
        await WithManager(k, async (store, m) =>
        {
            (k.File, k.Progress, k.State) = ("Halter.gcode", 0.4, "printing");
            await Until(() => store.Read(d => d.Jobs.Any(j => j.FileFetched)), "läuft");
            (k.State, k.Progress) = ("complete", 1);
            await Until(() => store.Read(d => d.Jobs[0].Booked), "gebucht");
            Assert.Equal(479.5, store.Read(d => d.Spools[0].Remaining));
        });
    }

    [Fact]
    public async Task TheOnlySpoolOfSeveralPlacesIsStillAGuess()
    {
        using var k = new KlipperJob { Meta = _ => (200, """{"result":{"estimated_time":200,"filament_weight_total":20.5,"filament_weights":[0,0,20.5],"filament_type":"PLA;PLA;PLA"}}""") };
        await WithManager(k, async (store, m) =>
        {
            var asked = false;
            m.Notify += (ev, _) => asked |= ev == "job.review";
            (k.File, k.Progress, k.State) = ("Halter.gcode", 0.4, "printing");
            await Until(() => store.Read(d => d.Jobs.Any(j => j.FileFetched)), "läuft");
            (k.State, k.Progress) = ("complete", 1);
            await Until(() => asked, "nachgefragt");
            Assert.Equal((false, 500.0), store.Read(d => (d.Jobs.Single().Booked, d.Spools[0].Remaining)));
        }, d => d.Printers[0].Slots = 5);
    }

    [Fact]
    public async Task AFinishedMacroBeforeAGapIsAskedAbout()
    {
        using var k = new KlipperJob();   // „bereit“, das Ende ist am Display schon bestätigt
        await WithManager(k, async (store, m) =>
        {
            await Until(() => store.Read(d => d.Jobs[0].Result != "running"), "beendet");
            Assert.True(store.Read(d => d.Jobs[0].EndOpen));
        }, d => d.Jobs = [new PrintJob { Id = "alt", Name = "Vase.gcode", PrinterId = "p", Percent = 100, PercentOfFile = true, SeenAt = Now.Iso(DateTime.Now.AddMinutes(-30)), SeenRemainingMin = 0 }]);
    }

    [Fact]
    public void AProgressByTimeStillShowsAnOverdueOrFinishedPrint()
    {
        var now = DateTime.Now;
        PrinterStatus Runs(string file, int pct) => new() { Kind = "moonraker", Stage = "RUNNING", File = file, Percent = pct };
        Assert.Equal((null, false), PrinterManager.Plan(true, "a", 70, Runs("a", 45), new(now.AddMinutes(-2), 40), now, byTime: true));
        Assert.Equal(("finished", true), PrinterManager.Plan(true, "a", 60, Runs("a", 10), new(now.AddHours(-10), 120), now, byTime: true));
        Assert.Equal(("finished", true), PrinterManager.Plan(true, "a", 97, Runs("b", 5), new(now.AddMinutes(-2), 1), now, byTime: true));
    }

    [Theory]
    [InlineData(null, 1)]    // aus 1.3.0: 70 % nach Zeit, in der Datei erst 45 %
    [InlineData(true, 2)]    // Dateistelle: wirklich ein neuer Durchlauf
    public async Task AProgressByTimeIsNotComparedWithTheFile(bool? ofFile, int jobs)
    {
        using var k = new KlipperJob();
        (k.File, k.Progress, k.State) = ("Vase.gcode", 0.45, "printing");
        await WithManager(k, async (store, m) =>
        {
            await Until(() => store.Read(d => d.Jobs.Any(j => j.Percent == 45)), "läuft");
            Assert.Equal(jobs, store.Read(d => d.Jobs.Count));
        }, d => d.Jobs = [new PrintJob { Id = "alt", Name = "Vase.gcode", PrinterId = "p", Percent = 70, PercentOfFile = ofFile, SeenAt = Now.Iso(DateTime.Now.AddMinutes(-2)), SeenRemainingMin = 40 }]);
    }

    [Theory]
    [InlineData(false, 5, 0, 1)]
    [InlineData(false, 5, 3, 3)]
    [InlineData(true, 5, 1, 5)]    // die erkannte MMU behält ihre fünf
    [InlineData(true, 5, 0, 5)]
    public async Task ThePrinterSaysHowManyPlacesRemain(bool mmu, int before, int after, int expected)
    {
        using var web = new FakePrinter(q => q.Path switch
        {
            "/api/version" => (200, """{"firmware":"6.1"}"""),
            "/api/v1/status" => (200, """{"printer":{"state":"IDLE"}}"""),
            "/api/v1/info" => (200, $$"""{"mmu":{{(mmu ? "true" : "false")}}}"""),
            _ => (404, "{}"),
        });
        await using var p = (HttpPrinter)PrinterLink.Create(Cfg("prusalink", web.Address, before));
        Assert.Equal(0, p.PlacesWith(Cfg("prusalink", web.Address, after)));   // noch nicht verbunden
        await Connected(p);
        Assert.Equal(expected, p.PlacesWith(Cfg("prusalink", web.Address, after)));
        Assert.Equal(0, p.PlacesWith(Cfg("octoprint", web.Address, after)));
        Assert.Equal(0, p.PlacesWith(Cfg("prusalink", "http://anderer.local", after)));
    }

    [Fact]
    public async Task AFileWithoutAmountsIsReadOnlyOnce()
    {
        using var k = new KlipperJob { Meta = _ => (200, """{"result":{"estimated_time":600,"size":60}}""") };
        await WithManager(k, async (store, m) =>
        {
            var asked = false;
            m.Notify += (ev, _) => asked |= ev == "job.review";
            (k.File, k.Progress, k.State) = ("Leer.gcode", 0.5, "printing");
            await Until(() => k.Web.Seen.Any(q => q.Path == "/server/files/gcodes/Leer.gcode"), "gelesen");
            await Task.Delay(300);
            (k.State, k.Progress) = ("complete", 1);
            await Until(() => asked, "nachgefragt");
            Assert.Single(k.Web.Seen, q => q.Path == "/server/files/gcodes/Leer.gcode");
        });
    }

    [Theory]
    [InlineData("; filament used [mm] = 3500, 750\n; filament used [g] = 10.5, 2.25", 10.5, 2.25)]   // PrusaSlicer, OrcaSlicer: bis zur letzten benutzten Düse
    [InlineData("; filament used [g] = 0, 2.25", 0, 2.25)]
    [InlineData("; total filament weight [g] : 10.5,2.25", 0, 0)]   // Bambu Studio: nur die benutzten, welche das sind, steht hier nicht
    public void UnusedLastFilamentsCountAsZero(string lines, double first, double second)
    {
        var file = Path.Combine(Path.GetTempPath(), "mm-" + Guid.NewGuid().ToString("N") + ".gcode");
        File.WriteAllText(file, $"G28\n{lines}\n; filament_type = PLA;PLA;PETG;PLA;PLA\n");
        try { Assert.Equal([first, second, 0, 0, 0], ModelReader.Read(file).Filaments.Select(f => f.Grams)); }
        finally { File.Delete(file); }
    }

    [Fact]
    public async Task AnotherSpoolDuringAPrintWithoutLayersIsAskedAbout()
    {
        using var k = new KlipperJob();   // meldet keine Schichten, wie PrusaLink und OctoPrint
        await WithManager(k, async (store, m) =>
        {
            store.Write(d => d.Spools.Add(new Spool { Id = "neu", Material = "PLA", Remaining = 1000 }));
            var asked = false;
            m.Notify += (ev, _) => asked |= ev == "job.review";
            (k.File, k.Progress, k.State) = ("Vase.gcode", 0.02, "printing");
            await Until(() => store.Read(d => d.Jobs.Any(j => j.FileFetched)), "läuft");
            k.Progress = 0.6;
            await Until(() => store.Read(d => d.Jobs.Single().Percent == 60), "60 %");
            store.Write(d => d.SlotLinks.Single().SpoolId = "neu");
            k.Progress = 0.7;
            await Until(() => store.Read(d => d.Jobs.Single().Percent == 70), "70 %");
            (k.State, k.Progress) = ("complete", 1);
            await Until(() => asked, "nachgefragt");
            Assert.Equal((true, false, 500.0), store.Read(d => (d.Jobs.Single().SpoolSwitched, d.Jobs.Single().Booked, d.Spools[0].Remaining)));
        });
    }

    [Fact]
    public async Task ARestartingKlipperIsReadAgain()
    {
        var lists = 0;
        using var web = new FakePrinter(q => q.Path.Split('?')[0] switch
        {
            "/server/info" => (200, lists == 0 ? """{"result":{"klippy_state":"startup"}}""" : """{"result":{"klippy_state":"ready"}}"""),
            "/printer/objects/list" => (200, ++lists == 1 ? """{"result":{"objects":["webhooks"]}}""" : """{"result":{"objects":["webhooks","print_stats"]}}"""),
            "/printer/objects/query" => (200, """{"result":{"status":{"webhooks":{"state":"ready"},"print_stats":{"state":"standby","filename":""}}}}"""),
            _ => (404, "{}"),
        });
        await using var p = PrinterLink.Create(Cfg("moonraker", web.Address));
        await Connected(p);
        await Until(() => p.Status().Stage == "IDLE", "bereit");
    }

    [Fact]
    public async Task FoldersGoWithTheirContents()
    {
        using var klipper = new FakePrinter(q => q.Path.StartsWith("/server/files/gcodes/") ? (400, """{"error":{"message":"File not found"}}""") : q.Path.Contains("fehlt") ? (400, """{"error":{"message":"No such directory"}}""") : (200, "{}"));
        await PrinterStorage.Delete(Cfg("moonraker", klipper.Address), "/Teile v2.0");
        Assert.Contains(klipper.Seen, q => q.Path == "/server/files/directory?path=gcodes%2FTeile%20v2.0&force=true");
        Assert.Contains("File not found", (await Assert.ThrowsAsync<PrinterStorage.RejectedException>(() => PrinterStorage.Delete(Cfg("moonraker", klipper.Address), "/fehlt.gcode"))).Message);
        using var prusa = new FakePrinter(_ => (204, ""));
        await PrinterStorage.Delete(Cfg("prusalink", prusa.Address), "/usb/Teile");
        Assert.Equal("?1", prusa.Seen.Single().Headers["Force"]);
    }

    [Theory]
    [InlineData("/usb/HALTER~1.BGC", "Halter.bgcode", "Halter.bgcode")]
    [InlineData("/cache/a.gcode.3mf", null, "a.gcode.3mf")]
    [InlineData("/x/a.gcode", "../b:c.gcode", "_b_c.gcode")]
    public void DownloadsGetTheShownName(string remote, string? shown, string expected) => Assert.Equal(expected, PrinterStorage.LocalName(remote, shown));

    [Fact]
    public async Task APrintStartedFromHereRunsAndARefusalIsSaid()
    {
        var dir = Directory.CreateTempSubdirectory("mm-q-").FullName;
        using var k = new KlipperJob { Refuse = "Must home axis first" };
        var store = StoreFor(k, dir);
        try
        {
            var file = Path.Combine(dir, "Teil.gcode");
            await File.WriteAllTextAsync(file, "; filament used [g] = 12.5\n; filament_type = PLA\n; estimated printing time (normal mode) = 10m 0s\nG28\n");
            using var lib = new Library(store);
            await using var m = new PrinterManager(store, lib);
            m.ApplyConfigs();
            await Until(() => m.All()[0].Link == "online", "verbunden");
            Task Start(string path) => m.StartPrint("p", path, 0, ["ext:0"], false, false, false, false, _ => { });
            Assert.Contains("Must home axis first", (await Assert.ThrowsAsync<PrinterStorage.RejectedException>(() => Start(file))).Message);
            Assert.Equal(0, store.Read(d => d.Jobs.Count));
            k.Refuse = null;
            await Start(file);
            await Until(() => store.Read(d => d.Jobs.Count == 1), "Druck angelegt");
            var job = store.Snapshot(d => d.Jobs.Single());
            Assert.Equal((true, 12.5, "s"), (job.StartedByApp, job.Filaments.Single().Grams, job.Filaments.Single().SpoolId));
            // Ein Bambu-Projekt gehört nicht auf einen Klipper-Drucker und wird gar nicht erst hochgeladen
            var project = Path.Combine(dir, "x.gcode.3mf");
            await File.WriteAllTextAsync(project, "x");
            k.State = "complete";
            await Until(() => m.All()[0].Stage == "FINISH", "fertig");
            await Assert.ThrowsAsync<InvalidOperationException>(() => Start(project));
            Assert.Equal(2, k.Web.Seen.Count(q => q.Path == "/server/files/upload"));
        }
        finally { store.Dispose(); Directory.Delete(dir, true); }
    }

    // ---------------------------------------------------------------- PrusaLink

    [Theory]
    [InlineData("PRINTING", true, "RUNNING", false)]
    [InlineData("PAUSED", true, "PAUSE", false)]
    [InlineData("FINISHED", true, "FINISH", false)]
    [InlineData("STOPPED", true, "FAILED", true)]
    [InlineData("ERROR", false, "FAILED", false)]
    [InlineData("ATTENTION", true, "PAUSE", false)]
    [InlineData("ATTENTION", false, "BUSY", false)]
    [InlineData("BUSY", false, "BUSY", false)]
    [InlineData("READY", false, "IDLE", false)]
    public void PrusaStagesAreTranslated(string state, bool job, string stage, bool cancelled)
    {
        var raw = J($$$$$"""{"info":{"version":"6.4.0","nozzle":0.4},"status":{"printer":{"state":"{{{{{state}}}}}","temp_nozzle":215.1,"target_nozzle":215,"temp_bed":60,"target_bed":60,"speed":100}{{{{{(job ? ""","job":{"id":7,"progress":42.7,"time_remaining":601}""" : "")}}}}}},"job":{"file":{"name":"HALTER~1.BGC","display_name":"Halter.bgcode","path":"/usb"}}}""");
        var s = PrusaLinkPrinter.Parse(raw, Cfg("prusalink"));
        Assert.Equal((stage, cancelled), (s.Stage, s.Cancelled));
        if (stage == "RUNNING") Assert.Equal((42, 11, "Halter.bgcode", "/usb/HALTER~1.BGC"), (s.Percent, s.RemainingMin, s.File, s.GcodeFile));
        Assert.Equal("none", s.Caps.Speed);
        Assert.False(s.Caps.Light);
    }

    [Fact]
    public async Task PrusaUploadSignsInFirstAndStartsTheFile()
    {
        // Wie die Firmware: erst Aufforderung, dann mit Digest
        FakePrinter? web = null;
        using var server = web = new FakePrinter(q =>
        {
            if (!q.Headers.TryGetValue("Authorization", out var a) || !a.StartsWith("Digest username=\"maker\"")) return (401, "");
            return q.Path switch
            {
                "/api/version" => (200, """{"firmware":"6.4.0"}"""),
                "/api/v1/info" => (200, """{"nozzle_diameter":0.4,"mmu":true}"""),
                "/api/v1/status" => (200, """{"printer":{"state":"IDLE"}}"""),
                "/api/v1/storage" => (200, """{"storage_list":[{"path":"/local","available":true,"read_only":true},{"path":"/usb/","available":true,"read_only":false}]}"""),
                "/api/v1/cameras/snap" => (404, ""),
                _ => (q.Method == "PUT" ? 201 : 204, ""),
            };
        });
        server.Reply["WWW-Authenticate"] = "Digest realm=\"Printer API\", nonce=\"abc\", stale=false";
        var cfg = Cfg("prusalink", server.Address);
        await using var p = PrinterLink.Create(cfg);
        await Connected(p);
        Assert.Equal(5, p.Status().External.Count);   // MMU
        var file = Path.Combine(Path.GetTempPath(), "mm-" + Guid.NewGuid().ToString("N") + ".bgcode");
        try
        {
            await File.WriteAllTextAsync(file, "GCDE-Inhalt");
            var remote = await PrinterStorage.Upload(cfg, file, "/Halter (2).bgcode", new InlineProgress<double>(_ => { }));
            Assert.Equal("/usb/Halter (2).bgcode", remote);
            await p.StartFile(remote);
        }
        finally { File.Delete(file); }
        var put = Assert.Single(web.Seen, q => q.Method == "PUT");   // nicht erst einmal umsonst ohne Anmeldung
        Assert.Equal(("/api/v1/files/usb/Halter%20%282%29.bgcode", "GCDE-Inhalt", "?0"), (put.Path, put.Body, put.Headers["Print-After-Upload"]));
        Assert.Contains(web.Seen, q => q is { Method: "POST", Path: "/api/v1/files/usb/Halter%20%282%29.bgcode" });
    }

    [Fact]
    public async Task AWrongPasswordIsSaidAndNotRepeatedForever()
    {
        using var web = new FakePrinter(_ => (401, ""));
        web.Reply["WWW-Authenticate"] = "Digest realm=\"Printer API\", nonce=\"abc\"";
        await using var p = PrinterLink.Create(Cfg("prusalink", web.Address));
        p.Start();
        for (var i = 0; i < 100 && p.Link != "error"; i++) await Task.Delay(50);
        Assert.StartsWith("Anmeldung abgelehnt", p.LinkError);
        Assert.InRange(web.Seen.Count, 2, 4);
        Assert.StartsWith("Sign-in rejected", English(p.LinkError!));
    }

    private static string English(string de)
    {
        Tr.Set("en");
        try { return Tr.Message(de); } finally { Tr.Set("de"); }
    }

    // ---------------------------------------------------------------- OctoPrint

    private static JsonObject Octo(string flags, double completion, string text = "Operational", bool was = false, string file = "Halter.gcode") => J($$$$$"""
        {"info":{"version":"OctoPrint 1.11"},"was":{{{{{(was ? "true" : "false")}}}}},
         "printer":{"temperature":{"tool0":{"actual":210.5,"target":210},"bed":{"actual":60,"target":60}},"state":{"text":"{{{{{text}}}}}","flags":{ {{{{{flags}}}}} }}},
         "job":{"state":"{{{{{text}}}}}","job":{"file":{"name":"{{{{{file}}}}}","path":"{{{{{file}}}}}","origin":"local","size":1000}},"progress":{"completion":{{{{{completion.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}}},"filepos":500,"printTimeLeft":620}}}
        """);

    [Theory]
    [InlineData("\"printing\":true", 33.9, "RUNNING")]
    [InlineData("\"paused\":true", 33.9, "PAUSE")]
    [InlineData("\"ready\":true", 100, "FINISH")]
    [InlineData("\"ready\":true", 0, "IDLE")]
    public void OctoPrintStagesAreTranslated(string flags, double done, string stage)
    {
        var s = OctoPrintPrinter.Parse(Octo(flags, done), Cfg("octoprint"));
        Assert.Equal((stage, "Halter.gcode", 210.5), (s.Stage, s.File, s.Nozzle));
        if (stage == "RUNNING") Assert.Equal((33, 11), (s.Percent, s.RemainingMin));
    }

    [Fact]
    public void OctoPrintErrorEndsOnlyARunningPrint()
    {
        Assert.Equal("FAILED", OctoPrintPrinter.Parse(Octo("\"error\":true", 40, "Error: Thermal runaway", was: true), Cfg("octoprint")).Stage);
        var idle = OctoPrintPrinter.Parse(Octo("\"error\":true", 0, "Error: Thermal runaway"), Cfg("octoprint"));
        Assert.Equal(("OFFLINE", "Error: Thermal runaway"), (idle.Stage, idle.PrintErrorText));
    }

    [Fact]
    public async Task OctoPrintCommandsAndFiles()
    {
        using var web = new FakePrinter(q => q.Path.Split('?')[0] switch
        {
            "/octo/api/version" => (200, """{"text":"OctoPrint 1.11"}"""),
            "/octo/api/settings" => (403, "{}"),
            "/octo/api/printer" => (409, """{"error":"Printer is not operational"}"""),
            "/octo/api/job" when q.Method == "GET" => (200, """{"state":"Offline","job":{"file":{}},"progress":{}}"""),
            "/octo/api/files/local" when q.Method == "GET" => (200, """{"files":[{"name":"a.gcode","path":"a.gcode","type":"machinecode","size":12,"date":1700000000},{"name":"Ordner","path":"Ordner","type":"folder"}]}"""),
            "/octo/api/files/local" => (201, """{"files":{"local":{"path":"b.gcode"}}}"""),
            _ => (204, ""),
        });
        var cfg = Cfg("octoprint", web.Address + "/octo");
        await using var p = PrinterLink.Create(cfg);
        await Connected(p);
        Assert.Equal("OFFLINE", p.Status().Stage);
        var list = await PrinterStorage.List(cfg, "/");
        Assert.Equal([("Ordner", true, 0L), ("a.gcode", false, 12L)], list.Select(x => (x.Name, x.IsDir, x.Size)));
        await p.StartFile("/Unter Ordner/b.gcode");
        var start = web.Seen.Single(q => q.Path == "/octo/api/files/local/Unter%20Ordner/b.gcode");
        Assert.True((bool)J(start.Body)["print"]!);
        await p.Stop();
        Assert.Contains(web.Seen, q => q is { Method: "POST", Path: "/octo/api/job" } && q.Body.Contains("cancel"));
    }

    private static async Task Connected(PrinterLink p)
    {
        p.Start();
        for (var i = 0; i < 200 && p.Link != "online"; i++)
        {
            Assert.True(p.Link != "error", p.LinkError);
            await Task.Delay(25);
        }
        Assert.Equal("online", p.Link);
    }

    // ---------------------------------------------------------------- Kamera

    private static byte[] Jpeg(int w, int h)
    {
        using var b = new System.Drawing.Bitmap(w, h);
        using var ms = new MemoryStream();
        b.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
        return ms.ToArray();
    }

    [Fact]
    public void PicturesAreCutOutOfAStreamWhereverItIsSplit()
    {
        byte[] a = [0xFF, 0xD8, 1, 2, 0xFF, 0xD9], b = [0xFF, 0xD8, 3, 0xFF, 0xD9];
        byte[] all = [.. "--x\r\n\r\n"u8, .. a, .. "\r\n--x\r\n"u8, .. b];
        var scan = new JpegScanner();
        var found = all.SelectMany(x => scan.Add([x])).ToList();
        Assert.Equal([a, b], found);
    }

    [Theory]
    [InlineData(0, false, false, System.Drawing.RotateFlipType.RotateNoneFlipNone)]
    [InlineData(90, false, false, System.Drawing.RotateFlipType.Rotate90FlipNone)]
    [InlineData(270, false, false, System.Drawing.RotateFlipType.Rotate270FlipNone)]
    [InlineData(0, true, false, System.Drawing.RotateFlipType.RotateNoneFlipX)]
    [InlineData(0, false, true, System.Drawing.RotateFlipType.RotateNoneFlipY)]
    [InlineData(0, true, true, System.Drawing.RotateFlipType.RotateNoneFlipXY)]
    [InlineData(90, false, true, System.Drawing.RotateFlipType.Rotate90FlipY)]
    [InlineData(-90, false, false, System.Drawing.RotateFlipType.Rotate270FlipNone)]
    public void CameraTurnsLikeThePrinterSays(int degrees, bool h, bool v, System.Drawing.RotateFlipType expected) => Assert.Equal(expected, CameraStream.Turn(degrees, h, v));

    [Fact]
    public async Task ASinglePictureCameraIsTurnedAndNeverGetsTheKey()
    {
        using var web = new FakePrinter(_ => (200, Encoding.Latin1.GetString(Jpeg(40, 20))));
        var cfg = Cfg("moonraker", "http://localhost:9");
        cfg.Camera = "url";
        cfg.CameraUrl = web.Address.Replace("http://", "http://eva:pass@") + "/snap.jpg";
        var img = await CameraStream.SnapshotAsync(new CameraStream(cfg, "http", null, null, new CameraSource(cfg.CameraUrl, null, 90)), TimeSpan.FromSeconds(10));
        using var pic = System.Drawing.Image.FromStream(new MemoryStream(img!));
        Assert.Equal((20, 40), (pic.Width, pic.Height));
        Assert.All(web.Seen, q => Assert.False(q.Headers.ContainsKey("X-Api-Key")));
        Assert.Contains(web.Seen, q => q.Headers.GetValueOrDefault("Authorization") == "Basic " + Convert.ToBase64String("eva:pass"u8));
    }

    [Fact]
    public void OwnCameraAddressChoosesTheWay()
    {
        PrinterConfig With(string kind, string url) { var c = Cfg(kind); (c.Camera, c.CameraUrl) = ("url", url); return c; }
        Assert.Equal("rtsp", PrinterLink.Create(With("bambu", "rtsp://10.0.0.9/live")).CameraKind);
        Assert.Equal("http", PrinterLink.Create(With("prusalink", "http://10.0.0.9/x")).CameraKind);
        Assert.Equal("none", PrinterLink.Create(With("octoprint", "")).CameraKind);
    }

    // ---------------------------------------------------------------- Dateien

    private static T WithFile<T>(string ext, byte[] content, Func<string, T> use)
    {
        var f = Path.Combine(Path.GetTempPath(), "mm-" + Guid.NewGuid().ToString("N") + ext);
        File.WriteAllBytes(f, content);
        try { return use(f); } finally { File.Delete(f); }
    }

    private static byte[] Bgcode()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("GCDE"u8); w.Write(1u); w.Write((ushort)1);
        void Block(int type, byte[] data, bool packed, params ushort[] head)
        {
            var body = data;
            if (packed)
            {
                using var o = new MemoryStream();
                using (var z = new ZLibStream(o, CompressionMode.Compress, true)) z.Write(data);
                body = o.ToArray();
            }
            w.Write((ushort)type); w.Write((ushort)(packed ? 1 : 0)); w.Write((uint)data.Length);
            if (packed) w.Write((uint)body.Length);
            foreach (var h in head) w.Write(h);
            w.Write(body); w.Write(0u);
        }
        Block(3, "printer_model=COREONE\nfilament_type=PLA;PETG\nnozzle_diameter=0.4,0.4\n"u8.ToArray(), false, 0);
        Block(5, [0x89, 0x50, 0x4E, 0x47, 1], false, 0, 16, 16);
        Block(5, [0x89, 0x50, 0x4E, 0x47, 2], false, 0, 220, 124);
        Block(4, "filament used [g]=10.5, 2.25\nfilament used [mm]=3500, 750\nestimated printing time (normal mode)=1h 2m 3s\n"u8.ToArray(), true, 0);
        Block(2, "filament_colour=#FF0000;#00FF00\n"u8.ToArray(), true, 0);
        Block(1, new byte[50], false, 0);
        return ms.ToArray();
    }

    [Fact]
    public void BinaryGcodeIsReadLikeText()
    {
        var bytes = Bgcode();
        var info = WithFile(".bgcode", bytes, f => ModelReader.Read(f));
        Assert.True(info.Sliced);
        Assert.Equal((3723, "COREONE"), (info.PrintSec, info.PrinterModel));
        Assert.Equal([("PLA", 10.5, "#FF0000"), ("PETG", 2.25, "#00FF00")], info.Filaments.Select(f => (f.Type, f.Grams, f.Color)));
        Assert.Equal(2, WithFile(".bgcode", bytes, f => ModelReader.Thumbnail(f))![4]);   // das größte Bild
        // Nur der Anfang geladen: was da ist, zählt; Müll ist keine Datei
        Assert.Equal("COREONE", WithFile(".bgcode", bytes[..200], f => ModelReader.Read(f)).PrinterModel);
        Assert.NotNull(WithFile(".bgcode", new byte[100], f => ModelReader.Read(f)).Error);
    }

    [Fact]
    public void ABinaryGcodeBombIsCutOff()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("GCDE"u8); w.Write(1u); w.Write((ushort)0);
        void Zeros(int type, int size)
        {
            using var o = new MemoryStream();
            using (var z = new ZLibStream(o, CompressionLevel.Fastest, true)) z.Write(new byte[size]);
            w.Write((ushort)type); w.Write((ushort)1); w.Write((uint)size); w.Write((uint)o.Length); w.Write((ushort)0); w.Write(o.ToArray());
        }
        Zeros(0, 15_000_000);   // Sorte, die niemand braucht: übergangen
        for (var i = 0; i < 6; i++) Zeros(2, 15_000_000);
        var head = WithFile(".bgcode", ms.ToArray(), BinaryGcode.Head);
        Assert.Equal((2, 30_000_000), (head.Count, head.Sum(b => b.Data.Length)));
    }

    [Fact]
    public void CuraNamesOnlyTheLength()
    {
        var info = WithFile(".gcode", Encoding.UTF8.GetBytes(";FLAVOR:Marlin\n;TIME:3600\n;Filament used: 4.0m\n;Layer height: 0.2\nG28\n"), f => ModelReader.Read(f));
        Assert.Equal((3600, "0.2"), (info.PrintSec, info.LayerHeight));
        Assert.Equal(4, Assert.Single(info.Filaments).Meters);
        Assert.Equal(11.93, PrinterManager.GramsOf(4, null, "PLA"), 1);
        Assert.Equal(2 * PrinterManager.GramsOf(4, new Spool { Material = "PLA", Density = 1 }, "PLA"), PrinterManager.GramsOf(4, new Spool { Material = "PLA", Density = 2 }, "PLA"), 1);
    }

    // ---------------------------------------------------------------- Spulenplätze und Ergebnis

    [Fact]
    public void AnAssignedSpoolFillsAPlaceThatThePrinterDoesNotReport()
    {
        var d = new AppData();
        d.Spools.Add(new Spool { Id = "s", Material = "PETG", Variant = "HF", Colors = ["#112233"] });
        d.SlotLinks.Add(new SlotLink { PrinterId = "p", Slot = "ext:1", SpoolId = "s" });
        var st = PrusaLinkPrinter.Parse([], Cfg("prusalink", slots: 3));
        st.Id = "p";
        PrinterManager.FillManual(d, st);
        Assert.Equal([true, false, true], st.External.Select(t => t.Empty));
        Assert.Equal(("s", "PETG", "HF", "#112233"), (st.External[1].SpoolId, st.External[1].Type, st.External[1].SubBrand, st.External[1].Color));
    }

    [Theory]
    [InlineData("ext:0", true)]
    [InlineData("ext:15", true)]
    [InlineData("ext:254:0", false)]
    [InlineData("ext:255", false)]
    [InlineData("ams:0:1", false)]
    public void OnlyUnreportedPlacesAreManual(string slot, bool manual) => Assert.Equal(manual, PrinterManager.IsManual(slot));

    [Fact]
    public void ACancelledPrintIsNotAFailedOne()
    {
        Assert.Equal("cancelled", PrinterManager.EndResult(new PrinterStatus { Stage = "FAILED", Cancelled = true }));
        Assert.Equal("failed", PrinterManager.EndResult(new PrinterStatus { Stage = "FAILED" }));
        Assert.Equal("finished", PrinterManager.EndResult(new PrinterStatus { Stage = "FINISH" }));
    }

    // ---------------------------------------------------------------- Bambu Lab

    [Theory]
    [InlineData(0, 1, "AMS 1")]
    [InlineData(0, 2, "AMS Lite")]
    [InlineData(1, 3, "AMS 2 Pro 2")]
    [InlineData(128, 4, "AMS HT 1")]
    public void AmsUnitsCarryTheirRealName(int id, int type, string name) => Assert.Equal(name, BambuPrinter.AmsName(id, type));

    [Fact]
    public void TheReportHidesFileNamesOfOtherSystems()
    {
        var cfg = Cfg("moonraker", "http://drucker-eva.local");
        var text = new Scrubber(cfg).Clean(J("""{"status":{"print_stats":{"filename":"Geschenk Eva.gcode"},"exclude_object":{"current_object":"Evas_Teil","objects":[{"name":"Evas_Teil"}],"excluded_objects":["Evas_Teil"]}},"note":"http://drucker-eva.local geheim"}"""))!.ToJsonString();
        foreach (var secret in new[] { "Geschenk", "Evas_Teil", "drucker-eva", "geheim" }) Assert.DoesNotContain(secret, text);
        Assert.DoesNotContain("eva.muster", new Scrubber(Cfg("octoprint")).Clean(J("""{"job":{"user":"eva.muster"}}"""))!.ToJsonString());
        // Bei Bambu ist „name“ auch der Name eines Bauteils und muss lesbar bleiben
        Assert.Contains("ota", new Scrubber(new PrinterConfig()).Clean(J("""{"name":"ota"}"""))!.ToJsonString());
    }
}
