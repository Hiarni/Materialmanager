using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Printer;
using Materialmanager.Util;
using Xunit;

namespace Materialmanager.Tests;

/// <summary>Sicherung einspielen, Befehle an den Drucker und die Handy-Seite in ungünstigen Momenten.</summary>
public sealed class RestoreAndCommandTests
{
    // ---------------------------------------------------------------- Sicherung

    [Fact]
    public void ARestoredBackupNeitherRevivesPlansNorForgetsFinishedPrints()
    {
        var backup = new AppData
        {
            Scheduled = [new ScheduledPrint { Id = "geloescht", PrinterId = "p", At = "2026-12-28T22:00:00" }],
            LastEndAt = new() { ["p"] = "2026-12-27T10:00:00", ["q"] = "2026-12-28T18:00:00" }, EndsSeen = new() { ["p"] = "FINISH|alt" },
        };
        var here = new AppData
        {
            Printers = [new PrinterConfig { Id = "p" }], Scheduled = [new ScheduledPrint { Id = "neu", PrinterId = "p" }],
            LastEndAt = new() { ["p"] = "2026-12-28T16:00:00", ["q"] = "2026-12-20T18:00:00" }, EndsSeen = new() { ["p"] = "FINISH|neu" },
        };
        PrinterManager.KeepPlans(backup, here);
        Assert.Equal("neu", Assert.Single(backup.Scheduled).Id);
        Assert.Equal(("2026-12-28T16:00:00", "2026-12-28T18:00:00", "FINISH|neu"), (backup.LastEndAt["p"], backup.LastEndAt["q"], backup.EndsSeen["p"]));
        Assert.True(PrinterManager.BusyAtStart(backup.Jobs, "p", new DateTime(2026, 12, 27, 20, 0, 0), backup.LastEndAt));
    }

    [Fact]
    public void AfterLosingTheDataPlansAreShownButDoNotStart()
    {
        var backup = new AppData { Scheduled = [new ScheduledPrint { State = "waiting" }, new ScheduledPrint { State = "failed", Error = "alt" }], EndsSeen = null! };
        PrinterManager.KeepPlans(backup, new AppData());
        Assert.All(backup.Scheduled, x => Assert.Equal("failed", x.State));
        Assert.Equal("alt", backup.Scheduled[1].Error);
    }

    [Theory]
    [InlineData("daten.json.defekt-20261220-101500", null, true)]
    [InlineData("daten.json.defekt-20261201-101500", null, false)]
    [InlineData(null, "vor-import-20261227-101500.json", true)]
    [InlineData(null, "vor-import-20261101-101500.json", false)]
    [InlineData("daten.json", "daten-20261227.json", false)]
    public void PicturesStayWhileAnOlderStateMayComeBack(string? data, string? backup, bool expected)
    {
        var dir = Directory.CreateTempSubdirectory("mm-q-").FullName;
        try
        {
            var backups = Directory.CreateDirectory(Path.Combine(dir, "b")).FullName;
            if (data != null) File.WriteAllText(Path.Combine(dir, data), "");
            if (backup != null) File.WriteAllText(Path.Combine(backups, backup), "");
            Assert.Equal(expected, Store.JustReplaced(dir, backups, new DateTime(2026, 12, 28)));
            Assert.False(Store.JustReplaced(Path.Combine(dir, "fehlt"), Path.Combine(dir, "fehlt"), DateTime.Now));
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---------------------------------------------------------------- Druckerdaten geändert

    [Theory]
    [InlineData("moonraker", 5, "moonraker", 1, 0, "ext:0")]
    [InlineData("moonraker", 5, "moonraker", 1, 2, "ext:0,ext:1")]     // zwei Düsen bleiben zwei Plätze
    [InlineData("moonraker", 5, "moonraker", 0, 0, "ext:0,ext:1,ext:4")]   // automatisch, Drucker aus: unbekannt
    [InlineData("moonraker", 5, "moonraker", 0, 1, "ext:0")]
    [InlineData("prusalink", 5, "prusalink", 1, 5, "ext:0,ext:1,ext:4")]   // MMU bleibt erkannt
    [InlineData("moonraker", 5, "octoprint", 5, 0, "ext:0,ext:1,ext:4")]
    [InlineData("moonraker", 5, "bambu", 0, 0, "")]
    public void PlacesThatAreGoneReleaseTheirSpools(string kind, int slots, string newKind, int newSlots, int places, string left)
    {
        var d = new AppData { SlotLinks = [.. new[] { "ext:0", "ext:1", "ext:4" }.Select(s => new SlotLink { PrinterId = "p", Slot = s, SpoolId = s }), new SlotLink { PrinterId = "x", Slot = "ext:4" }] };
        PrinterManager.DropGonePlaces(d, new PrinterConfig { Id = "p", Kind = kind, Slots = slots }, new PrinterConfig { Id = "p", Kind = newKind, Slots = newSlots }, places);
        Assert.Equal(left, string.Join(",", d.SlotLinks.Where(l => l.PrinterId == "p").Select(l => l.Slot)));
        Assert.Single(d.SlotLinks, l => l.PrinterId == "x");
    }

    // ---------------------------------------------------------------- Befehle

    [Theory]
    [InlineData("Teil.gcode", "Teil", true)]
    [InlineData("A.3mf", "B.3mf", false)]
    [InlineData("", "B.3mf", true)]     // ältere Seite auf dem Handy nennt keine Datei
    [InlineData(null, "B.3mf", true)]
    [InlineData("A.3mf", "", true)]
    public void AConfirmedCancelOnlyMeetsTheSamePrint(string? asked, string running, bool ok)
    {
        var ex = Record.Exception(() => PrinterManager.SameJob(asked, new PrinterStatus { File = running }));
        Assert.Equal(ok, ex == null);
    }

    [Fact]
    public async Task TheConfirmedCancelFromThePhoneSparesTheNextPrint()
    {
        using var k = FakeKlipper();   // druckt A.gcode
        var dir = Directory.CreateTempSubdirectory("mm-q-").FullName;
        var store = new Store();
        var port = FreePort();
        store.Write(d =>
        {
            d.Printers = [Klipper(k)];
            (d.Settings.WebEnabled, d.Settings.WebPin, d.Settings.WebPort, d.Settings.WebControl) = (true, "482915", port, true);
        });
        try
        {
            using var lib = new Library(store);
            await using var printers = new PrinterManager(store, lib);
            printers.ApplyConfigs();
            await Until(() => printers.All()[0] is { Link: "online", File: "A.gcode" });
            using var web = new WebRemote(store, printers, Path.Combine(dir, "sitzungen"), IPAddress.Loopback);
            web.Apply();
            Assert.True(web.Running, web.Error);
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            async Task<HttpStatusCode> Post(string path, string json) => (await http.PostAsync(path, new StringContent(json, Encoding.UTF8, "application/json"))).StatusCode;
            Assert.Equal(HttpStatusCode.NoContent, await Post("/api/login", """{"pin":"482915"}"""));
            Assert.Equal(HttpStatusCode.BadRequest, await Post("/api/cmd", """{"id":"p","cmd":"stop","file":"Vorher.gcode"}"""));
            Assert.DoesNotContain(k.Seen, q => q.Path == "/printer/print/cancel");
            Assert.Equal(HttpStatusCode.OK, await Post("/api/cmd", """{"id":"p","cmd":"stop","file":"A.gcode"}"""));
            Assert.Single(k.Seen, q => q.Path == "/printer/print/cancel");
        }
        finally { store.Dispose(); Directory.Delete(dir, true); }
    }

    [Fact]
    public void TheProgramUsesTheseRules()
    {
        // Diese Aufrufe stecken in Fenster und Brücke, die sich hier nicht starten lassen
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "web", "src"))) dir = dir.Parent;
        var host = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Materialmanager", "Bridge", "AppHost.cs"));
        foreach (var call in new[] { "if (!keep) CleanupPhotos();", "if (!keep) Library.CleanupThumbs();", "PrinterManager.KeepPlans(data, ", "PrinterManager.DropGonePlaces(d, ", """case "stop": PrinterManager.SameJob(S(p, "file"), pr.Status());""" })
            Assert.Contains(call, host);
    }

    [Fact]
    public void NothingReadsThePrintersWhileTheStoreIsLocked()
    {
        // Druckermeldungen nehmen erst ihre Sperre, dann die des Speichers: umgekehrt warten beide für immer aufeinander
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "web", "src"))) dir = dir.Parent;
        var calls = 0;
        foreach (var file in Directory.GetFiles(Path.Combine(dir!.FullName, "src", "Materialmanager"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\")))
        {
            var text = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"[sS]tore\.(?:Write|WriteQuiet|Read|Snapshot)\("))
            {
                var (depth, end) = (1, m.Index + m.Length);
                for (; end < text.Length && depth > 0; end++) depth += text[end] == '(' ? 1 : text[end] == ')' ? -1 : 0;
                calls++;
                Assert.DoesNotMatch(@"[pP]rinters\.All\(\)|(?<![\w.])Enrich\(|(?<![\w.])All\(\)|PlacesWith\(", text[m.Index..end]);
            }
        }
        Assert.True(calls > 200, $"nur {calls} Zugriffe gefunden");
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try { return ((IPEndPoint)l.LocalEndpoint).Port; }
        finally { l.Stop(); }
    }

    private static PrinterConfig Klipper(FakePrinter web) => new() { Id = "p", Kind = "moonraker", Host = web.Address, Camera = "off" };

    private static FakePrinter FakeKlipper(Func<string>? objects = null) => new(q => q.Path.Split('?')[0] switch
    {
        "/server/info" => (200, """{"result":{"klippy_state":"ready"}}"""),
        "/printer/objects/list" => (200, """{"result":{"objects":["webhooks","print_stats","exclude_object"]}}"""),
        "/printer/objects/query" when q.Method == "POST" => (200, """{"result":{"status":{"webhooks":{"state":"ready"},"print_stats":{"state":"printing","filename":"A.gcode","print_duration":9},"exclude_object":{"objects":[""" + (objects?.Invoke() ?? "") + """],"excluded_objects":[]}}}}"""),
        "/printer/gcode/script" or "/printer/print/cancel" => (200, """{"result":"ok"}"""),
        _ => (404, "{}"),
    });

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 400 && !done(); i++) await Task.Delay(25);
        Assert.True(done());
    }

    [Fact]
    public async Task ACommandWithoutAnswerOnlyCountsWhileThePrinterIsThere()
    {
        using var gone = FakeKlipper();
        using var busy = FakeKlipper();
        await using var a = PrinterLink.Create(Klipper(gone));
        await using var b = PrinterLink.Create(Klipper(busy));
        a.Start(); b.Start();
        await Until(() => a.Link == "online" && b.Link == "online");
        gone.Silent = _ => true;                                        // WLAN weg
        busy.Silent = q => q.Path == "/printer/print/cancel";           // Makro läuft noch, Moonraker antwortet sonst
        var lost = Assert.ThrowsAsync<TimeoutException>(a.Stop);
        await Task.WhenAll(lost, b.Stop());
    }

    [Fact]
    public async Task SkippingMeetsTheObjectWithTheShownName()
    {
        var list = """{"name":"a"},{"name":"b"}""";
        using var web = FakeKlipper(() => Volatile.Read(ref list));
        await using var p = PrinterLink.Create(Klipper(web));
        p.Start();
        await Until(() => p.Link == "online" && p.Objects()?.Count == 2);
        Volatile.Write(ref list, """{"name":"a"},{"name":"aa"},{"name":"b"}""");   // Klipper nimmt eines dazu und sortiert
        await Until(() => p.Objects()?.Count == 3);
        await p.SkipObjects([2], ["b"]);
        Assert.Contains("EXCLUDE_OBJECT NAME=b", Assert.Single(web.Seen, q => q.Path == "/printer/gcode/script").Body);
        await Assert.ThrowsAsync<InvalidOperationException>(() => p.SkipObjects([2], ["weg"]));
    }

    [Fact]
    public async Task TheSignInNeverGoesToAnotherDevice()
    {
        using var other = new FakePrinter(_ => (200, "x"));
        using var web = new FakePrinter(_ => (200, "ok"));
        using var http = new PrinterHttp(new PrinterConfig { Kind = "prusalink", Host = web.Address, AccessCode = "geheim" });
        var tmp = Path.GetTempFileName();
        try
        {
            await Assert.ThrowsAsync<PrinterStorage.RejectedException>(() => http.Download(other.Address + "/x", tmp));
            Assert.Empty(other.Seen);
            await http.Download(web.Address + "/x", tmp);
            Assert.Equal("ok", File.ReadAllText(tmp));
        }
        finally { File.Delete(tmp); }
    }

    [Fact]
    public async Task ASingleMissedConnectionDoesNotEndTheCamera()
    {
        using var bmp = new System.Drawing.Bitmap(8, 8);
        using var ms = new MemoryStream();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
        var calls = 0;
        var src = new CameraSource(null, "http://localhost:9/snap", Open: (_, _) => Interlocked.Increment(ref calls) == 2 ? throw new TimeoutException()
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ms.ToArray()) }));
        using var cam = new CameraStream(new PrinterConfig { Kind = "prusalink" }, "http", null, null, src);
        string? failed = null;
        cam.Failed += e => failed = e;
        cam.Frame += _ => { };
        cam.Start();
        await Until(() => failed != null || Volatile.Read(ref calls) >= 4);
        Assert.Null(failed);
    }

    // ---------------------------------------------------------------- Handy-Seite und Dateien

    [Fact]
    public void APictureCountsFromWhenItIsReady()
    {
        var now = DateTime.UtcNow;
        Assert.True(WebRemote.SnapHolds(new TaskCompletionSource<(byte[]?, DateTime)>().Task, now));
        Assert.True(WebRemote.SnapHolds(Task.FromResult<(byte[]?, DateTime)>(([1], now.AddSeconds(-2))), now));
        Assert.False(WebRemote.SnapHolds(Task.FromResult<(byte[]?, DateTime)>(([1], now.AddSeconds(-4))), now));
    }

    [Fact]
    public async Task SilentConnectionsAreLimited()
    {
        var store = new Store();
        var port = FreePort();
        store.Write(d => (d.Settings.WebEnabled, d.Settings.WebPin, d.Settings.WebPort) = (true, "482915", port));
        await using var printers = new PrinterManager(store, null!);
        using var web = new WebRemote(store, printers, Path.Combine(Path.GetTempPath(), "mm-sess-" + Guid.NewGuid().ToString("N")), IPAddress.Loopback);
        web.Apply();
        Assert.True(web.Running, web.Error);
        var silent = new List<TcpClient>();
        async Task<TcpClient> Open() { var c = new TcpClient(); await c.ConnectAsync(IPAddress.Loopback, port); return c; }
        try
        {
            for (var i = 0; i < WebRemote.MaxOpen; i++) silent.Add(await Open());
            using var extra = await Open();
            // Sofort geschlossen, statt auf eine Anfrage zu warten
            var read = extra.GetStream().ReadAsync(new byte[1]).AsTask();
            Assert.Same(read, await Task.WhenAny(read, Task.Delay(5000)));
            foreach (var c in silent) c.Dispose();
            using var http = new HttpClient();
            HttpResponseMessage? r = null;
            await Until(() => { try { r = http.GetAsync($"http://127.0.0.1:{port}/").GetAwaiter().GetResult(); return true; } catch (HttpRequestException) { return false; } });
            Assert.Equal(HttpStatusCode.OK, r!.StatusCode);
        }
        finally { foreach (var c in silent) c.Dispose(); store.Dispose(); }
    }

    [Fact]
    public void AnOverlongPathIsNamedAsTheReason()
    {
        var dir = Directory.CreateTempSubdirectory("mm-q-").FullName;
        var store = new Store();
        try
        {
            store.Write(d => d.Settings.Libraries = [new LibraryFolder { Path = dir }]);
            using var lib = new Library(store);
            var deep = Directory.CreateDirectory(Path.Combine(dir, new string('a', 120), new string('b', 120))).FullName;
            var file = Path.Combine(deep, "Teil.stl");
            File.WriteAllText(file, "solid");
            Assert.Contains("zu lang", Assert.Throws<IOException>(() => lib.Delete([file])).Message);
            Assert.True(File.Exists(file));
        }
        finally { store.Dispose(); Directory.Delete(dir, true); }
    }
}
