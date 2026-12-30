using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Printer;
using Xunit;

namespace Materialmanager.Tests;

/// <summary>Nur mitlesen, Drucker suchen, verpasste Drucke zuordnen, Wartungsverlauf.</summary>
public class WatchOnlyTests
{
    // ---------------------------------------------------------------- Nur mitlesen

    [Fact]
    public async Task AReadOnlyPrinterGetsNoCommand()
    {
        await using var p = new BambuPrinter(new PrinterConfig { Id = "p", ReadOnly = true });
        foreach (var send in new Func<Task>[] { p.Pause, p.Resume, p.Stop, () => p.SetLight(true), () => p.Speed(2), () => p.SetTray(0, 0, "GFL99", "#FF0000", 190, 230, "PLA") })
            Assert.Contains("Nur mitlesen", (await Assert.ThrowsAsync<PrinterStorage.RejectedException>(send)).Message);
        // Den Stand abfragen darf er weiterhin (hier scheitert es nur an der fehlenden Verbindung)
        Assert.Contains("nicht verbunden", (await Assert.ThrowsAsync<InvalidOperationException>(p.PushAll)).Message);
        Assert.True(p.Status().Caps is { Control: false, Light: false, Skip: false, StartOptions: false, Speed: "none", Ams: true });
        await using var full = new BambuPrinter(new PrinterConfig { Id = "p" });
        Assert.True(full.Status().Caps is { Control: true, Light: true, Skip: true });
        Assert.Contains("nicht verbunden", (await Assert.ThrowsAsync<InvalidOperationException>(full.Pause)).Message);
    }

    [Theory]
    [InlineData("""{"pushing":{"command":"pushall"}}""", true)]
    [InlineData("""{"info":{"command":"get_version"}}""", true)]
    [InlineData("""{"print":{"command":"stop"}}""", false)]
    [InlineData("""{"info":{"command":"get_version"},"system":{"command":"ledctrl"}}""", false)]
    public void OnlyQuestionsCountAsReading(string msg, bool reading) => Assert.Equal(reading, BambuPrinter.OnlyAsks((JsonObject)JsonNode.Parse(msg)!));

    [Fact]
    public async Task AReadOnlyPrinterTakesNoPlannedPrint()
    {
        var dir = Directory.CreateTempSubdirectory("mm-q-").FullName;
        var store = new Store();
        try
        {
            store.Write(d =>
            {
                (d.Settings.Libraries, d.Settings.QueueFolder, d.Settings.ArchiveFolder) = ([], dir, Path.Combine(dir, "archiv"));
                (d.Jobs, d.Scheduled) = ([], []);
                d.Printers = [new PrinterConfig { Id = "p", ReadOnly = true, Enabled = false }];
            });
            var file = Path.Combine(dir, "x.gcode.3mf");
            File.WriteAllText(file, "x");
            using var lib = new Library(store);
            await using var m = new PrinterManager(store, lib);
            m.ApplyConfigs();
            Assert.Contains("Nur mitlesen", Assert.Throws<InvalidOperationException>(() => m.Schedule(new ScheduledPrint { PrinterId = "p", Path = file, At = Now.Iso(DateTime.Now.AddHours(1)) })).Message);
            Assert.Contains("Nur mitlesen", (await Assert.ThrowsAsync<InvalidOperationException>(() => m.StartPrint("p", file, 1, [], false, false, false, false, _ => { }))).Message);
            Assert.Equal(0, store.Read(d => d.Scheduled.Count));
            // Vorher Geplantes wird gleich abgesagt, das eines anderen Druckers nicht
            store.Write(d =>
            {
                d.Scheduled = [new ScheduledPrint { PrinterId = "p", State = "waiting" }, new ScheduledPrint { PrinterId = "q", State = "waiting" }];
                PrinterManager.StopPlans(d, d.Printers.Single());
            });
            Assert.Equal(["failed", "waiting"], store.Read(d => d.Scheduled.Select(x => x.State).ToList()));
            // Umstellen wirkt sofort, auch ohne neue Verbindung
            store.Write(d => d.Printers.Single().ReadOnly = false);
            m.ApplyConfigs();
            Assert.True(m.All().Single().Caps.Control);
        }
        finally { store.Dispose(); Directory.Delete(dir, true); }
    }

    // ---------------------------------------------------------------- Suche

    private const string Hello = "NOTIFY * HTTP/1.1\r\nHOST: 239.255.255.250:1990\r\nLocation: 192.168.1.50\r\nNT: urn:bambulab-com:device:3dprinter:1\r\nUSN: 31B8BP000000001\r\nDevModel.bambu.com: O1C\r\nDevName.bambu.com: Werkstatt\r\nDevBind.bambu.com: free\r\n\r\n";

    [Fact]
    public void APrinterIntroducesItself()
    {
        var from = IPAddress.Parse("192.168.1.77");
        Assert.Equal(new FoundPrinter("192.168.1.50", "31B8BP000000001", "Werkstatt"), BambuDiscovery.Parse(Hello, from));
        // Unbrauchbare Adresse in der Meldung: der Absender gilt
        Assert.Equal("192.168.1.77", BambuDiscovery.Parse(Hello.Replace("192.168.1.50", "8.8.8.8"), from)!.Ip);
        Assert.Null(BambuDiscovery.Parse(Hello.Replace("192.168.1.50", "8.8.8.8"), IPAddress.Parse("9.9.9.9")));
        Assert.Null(BambuDiscovery.Parse(Hello.Replace("31B8BP000000001", "<script>"), from));
        Assert.Null(BambuDiscovery.Parse(Hello.Replace("bambulab-com", "anderer-hersteller"), from));
        Assert.Null(BambuDiscovery.Parse(Hello.Replace("NOTIFY", "M-SEARCH"), from));   // eigene Frage
        Assert.Equal(60, BambuDiscovery.Parse(Hello.Replace("Werkstatt", new string('x', 500)), from)!.Name.Length);
    }

    [Fact]
    public async Task APrinterThatOnlyAnswersIsFound()
    {
        // Nur innerhalb dieses PCs: der nachgestellte Drucker meldet sich nicht von selbst, er antwortet auf die Frage
        using var printer = new UdpClient(AddressFamily.InterNetwork);
        printer.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        printer.Client.Bind(new IPEndPoint(IPAddress.Loopback, 1990));
        var asked = 0;
        var answer = Task.Run(async () =>
        {
            while (true)
            {
                UdpReceiveResult q;
                try { q = await printer.ReceiveAsync(); } catch (ObjectDisposedException) { return; } catch (SocketException) { if (printer.Client == null) return; continue; }
                if (!Encoding.ASCII.GetString(q.Buffer).StartsWith("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1990\r\n")) continue;
                asked++;
                var hello = Hello.Replace("NOTIFY * HTTP/1.1", "HTTP/1.1 200 OK").Replace("31B8BP000000001", "31B8BPTEST00001");
                await printer.SendAsync(Encoding.UTF8.GetBytes(hello), q.RemoteEndPoint);
                // Ein anderes Gerät gibt sich als derselbe Drucker aus: es darf den echten nicht verdrängen
                await printer.SendAsync(Encoding.UTF8.GetBytes(hello.Replace("192.168.1.50", "192.168.1.66")), q.RemoteEndPoint);
            }
        });
        var found = await BambuDiscovery.Search(TimeSpan.FromSeconds(3), IPAddress.Loopback);
        printer.Dispose();
        Assert.True(asked >= 1, "Die Frage kam nicht an");
        Assert.Equal(["192.168.1.50", "192.168.1.66"], found.Where(f => f.Serial == "31B8BPTEST00001").Select(f => f.Ip));
    }

    // ---------------------------------------------------------------- Verlauf des Druckers

    private static readonly DateTime Day = new(2026, 12, 28);
    private static PastPrint Past(string file, string result, double from, double to) =>
        new(file, result, Day.AddHours(from), Day.AddHours(to), new DateTimeOffset(Day.AddHours(to)).ToUnixTimeSeconds(), (int)((to - from) * 3600), 1, [new FilamentUse { Id = 1, Grams = 10 }]);
    private static PrintJob Mine(string id, string name, double from, double? to, string result = "finished") =>
        new() { Id = id, Name = name, PrinterId = "p", StartedAt = Now.Iso(Day.AddHours(from)), EndedAt = to is { } t ? Now.Iso(Day.AddHours(t)) : null, Result = result };

    [Fact]
    public void KnownPrintsAreRecognised()
    {
        var a = Past("teile/Halter.gcode", "finished", 8, 10);
        var again = Past("teile/Halter.gcode", "finished", 11, 13);
        var other = Past("Vase.gcode", "finished", 14, 18);
        var renamed = Past("Teil_1.gcode", "finished", 19, 20);
        // Unser Eintrag reicht bis zum Wiedersehen um 22 Uhr und überschneidet alle; er gehört trotzdem zum ersten
        var open = Mine("offen", "Halter.gcode", 8.05, 22);
        open.EndOpen = true;
        var m = PrinterHistory.Match([open, Mine("umbenannt", "Teil 1.gcode", 19.01, 20)], [other, again, a, renamed], Day.AddHours(23));
        Assert.Equal(("offen", "umbenannt"), (m[a].Id, m[renamed].Id));
        Assert.Equal(2, m.Count);
        // Mitten im Druck gesehen: anderer Beginn, aber derselbe Name zur selben Zeit
        Assert.Equal("spät", PrinterHistory.Match([Mine("spät", "Vase.gcode", 15, 18)], [other], Day.AddHours(23))[other].Id);
        // Derselbe Druck läuft gerade wieder: der von gestern ist er nicht
        var now = Past("Vase.gcode", "", 21, 21);
        Assert.Equal("läuft", PrinterHistory.Match([Mine("läuft", "Vase.gcode", 21, null, "running")], [now, other], Day.AddHours(23)).Single().Value.Id);
    }

    [Fact]
    public void APrintResumedAfterAPowerCutStaysOne()
    {
        var store = new Store();
        try
        {
            store.Write(d => (d.Jobs, d.Printers) = ([Mine("einer", "Halter.gcode", 10, 13)], [new PrinterConfig { Id = "p" }]));
            store.Write(d => d.Jobs[0].SeenAt = Now.Iso(Day.AddHours(13)));
            // Der Drucker führt zwei Einträge; ein späterer Druck derselben Datei ist trotzdem ein neuer
            var names = PrinterManager.Import(store, "p", [Past("Halter.gcode", "failed", 10, 10.7), Past("Halter.gcode", "finished", 11, 13), Past("Halter.gcode", "finished", 14, 16)], 1, Day.AddHours(20), (_, _) => { });
            Assert.Equal(["Halter"], names);
            Assert.Equal(["2026-12-28T10:00:00", "2026-12-28T14:00:00"], store.Read(d => d.Jobs.Select(j => j.StartedAt).ToList()));
        }
        finally { store.Dispose(); }
    }

    private static List<PrintJob> Imported(List<PrintJob> jobs, List<PastPrint> past, double now, Action<AppData>? setup = null)
    {
        var store = new Store();
        try
        {
            store.Write(d => { (d.Jobs, d.Printers, d.LastEndAt) = (jobs, [new PrinterConfig { Id = "p" }], []); setup?.Invoke(d); });
            PrinterManager.Import(store, "p", past, 1, Day.AddHours(now), (j, uses) => j.Filaments.AddRange(uses.Select(u => new JobFilament { Index = u.Id, Grams = u.Grams })));
            return store.Snapshot(d => d.Jobs.ToList());
        }
        finally { store.Dispose(); }
    }

    [Theory]
    [InlineData("finished")]
    [InlineData("cancelled")]
    public void ASeriesAfterAPrintLastSeenHeatingIsNotLost(string guess)
    {
        // Beim Aufheizen ging der PC aus: unser Druck „reicht“ bis zum nächsten Morgen
        var first = Mine("erster", "Halter.gcode", 8, 31, guess);
        (first.EndSeenAt, first.Percent) = (Now.Iso(Day.AddHours(31)), 0);
        first.Filaments.Add(new JobFilament { Index = 1, Grams = 50 });
        var jobs = Imported([first], [Past("Halter.gcode", "finished", 8, 10), Past("Halter.gcode", "finished", 14, 16), Past("Halter.gcode", "finished", 17, 19)], 31);
        Assert.Equal(3, jobs.Count);
        Assert.All(jobs, j => Assert.Equal("finished", j.Result));
        Assert.Equal(50, jobs.Single(j => j.Id == "erster").Filaments.Single().Grams);
    }

    [Theory]
    [InlineData("finished")]
    [InlineData("cancelled")]
    [InlineData("failed")]
    public void TheRunningPrintIsNotTheOneFromYesterday(string first)
    {
        // Lauf 1 zuletzt beim Aufheizen gesehen; beim Programmstart druckt dieselbe Datei schon zum dritten Mal
        var j = Mine("läuft", "Halter.gcode", 8, null, "running");
        j.SeenAt = Now.Iso(Day.AddHours(31));
        List<PastPrint> past = [Past("Halter.gcode", first, 8, 10), Past("Halter.gcode", "finished", 14, 16), Past("Halter.gcode", "", 30, 30)];
        Assert.Equal([("Halter.gcode", first, "2026-12-28T08:00:00"), ("Halter.gcode", "finished", "2026-12-28T14:00:00"), ("Halter.gcode", "running", "2026-12-29T06:00:00")],
            Imported([j], past, 31).OrderBy(x => x.StartedAt).Select(x => (x.Name, x.Result, x.StartedAt)));
        // Nach einem Stromausfall fortgesetzt: ein Druck, Beginn bleibt (auch ein zu spät geschätzter)
        foreach (var start in new[] { 8, 8.5 })
        {
            j = Mine("läuft", "Halter.gcode", start, null, "running");
            j.SeenAt = Now.Iso(Day.AddHours(12));
            Assert.Equal(Now.Iso(Day.AddHours(start)), Assert.Single(Imported([j], [Past("Halter.gcode", "finished", 4, 6), Past("Halter.gcode", "failed", 8, 10), Past("Halter.gcode", "", 11, 11)], 12), x => x.Result == "running").StartedAt);
            Assert.Equal(2, Imported([j], [Past("Halter.gcode", "finished", 4, 6), Past("Halter.gcode", "failed", 8, 10), Past("Halter.gcode", "", 11, 11)], 12).Count);
        }
    }

    [Fact]
    public void OnlyAnUnfinishedPrintSeenRunningIsContinued()
    {
        // Unser geschätztes Ende reicht über den zweiten Lauf hinaus
        var j = Mine("a", "Halter.gcode", 8, 12);
        j.SeenAt = Now.Iso(Day.AddHours(9));
        Assert.Equal(2, Imported([j], [Past("Halter.gcode", "finished", 8, 9.5), Past("Halter.gcode", "finished", 10, 11.5)], 20).Count);
        // Nie laufend gesehen: „Ende“ ist nur das Wiedersehen
        var heating = Mine("a", "Halter.gcode", 8, 20, "cancelled");
        heating.EndSeenAt = heating.EndedAt;
        Assert.Equal(2, Imported([heating], [Past("Halter.gcode", "cancelled", 8, 8.1), Past("Halter.gcode", "finished", 14, 16)], 20).Count);
    }

    [Theory]
    [InlineData("cancelled", true)]   // Drucker beim Wiedersehen „bereit“
    [InlineData("finished", null)]    // er meldet noch „fertig“
    public void APrintResumedAfterAPowerCutButSeenOnlyHeatingStaysOne(string guess, bool? late)
    {
        PrintJob Heating()
        {
            var j = Mine("a", "Halter.gcode", 8, 20, guess);
            (j.EndSeenAt, j.EndLate, j.Percent) = (j.EndedAt, late, 0);
            j.Filaments.Add(new JobFilament { Index = 1, Grams = 50 });
            return j;
        }
        // Stromausfall: der Drucker kennt vom ersten Teil weder Ende noch Menge
        var cut = Past("Halter.gcode", "failed", 8, 8) with { Share = 0, Used = 0 };
        var rest = Past("Halter.gcode", "finished", 11, 14) with { Used = 0.6 };
        var one = Assert.Single(Imported([Heating()], [rest, cut], 20));
        Assert.Equal(("a", "finished", 50, "2026-12-28T08:00:00"), (one.Id, one.Result, one.Filaments.Single().Grams, one.StartedAt));
        if (late == true) Assert.Equal((Now.Iso(Day.AddHours(14)), 3 * 3600), (one.EndedAt, one.DurationSec));
        // Zweimal ausgefallen, und einmal mit bekannter Menge (nur Klipper stürzte ab)
        Assert.Single(Imported([Heating()], [cut, Past("Halter.gcode", "failed", 9, 9) with { Share = 0, Used = 0 }, rest], 20));
        Assert.Single(Imported([Heating()], [Past("Halter.gcode", "failed", 8, 9) with { Share = 0.4, Used = 0.4 }, rest], 20));
        // Von vorn begonnen, selbst abgebrochen, ohne Längenangabe, mit übersprungenen Teilen oder nach einer anderen Datei: zwei Drucke
        List<PastPrint>[] apart =
        [
            [cut, rest with { Used = 1 }],
            [cut with { Result = "cancelled" }, rest],
            [cut, rest with { Used = null }],
            [Past("Halter.gcode", "failed", 8, 9) with { Share = 0.1, Used = 0.1 }, rest],
            [Past("Halter.gcode", "failed", 8, 9) with { Share = 0.7, Used = 0.7 }, rest],
        ];
        Assert.All(apart, past => Assert.Equal(2, Imported([Heating()], past, 20).Count));
        Assert.Equal(3, Imported([Heating()], [cut, Past("Vase.gcode", "finished", 9, 10), rest], 20).Count);
        // Was der Nutzer als „nicht fertig“ beantwortet hat, bleibt; der Rest kommt wie bisher dazu
        var answered = Heating();
        (answered.Result, answered.EndOpen) = ("cancelled", false);
        Assert.Equal(["cancelled", "finished"], Imported([answered], [cut, rest], 20).Select(j => j.Result));
    }

    [Fact]
    public void AnOpenEndIsAnsweredForUnfinishedPrintsToo()
    {
        PrintJob Open()
        {
            var j = Mine("offen", "Halter.gcode", 8, 22);
            (j.EndOpen, j.EndSeenAt, j.SeenAt, j.Percent) = (true, Now.Iso(Day.AddHours(22)), Now.Iso(Day.AddHours(9)), 20);
            j.Filaments.Add(new JobFilament { Index = 1, Grams = 50 });
            return j;
        }
        // Ohne Gewicht in der Datei: die Länge ist gemessen, der Anteil trotzdem 30 %
        var j = Assert.Single(Imported([Open()], [Past("Halter.gcode", "cancelled", 8, 10) with { Share = 0.3, Measured = true }], 22));
        Assert.Equal((false, "cancelled", 30, 15, 7200), (j.EndOpen, j.Result, j.Percent, j.Filaments.Single().Grams, j.DurationSec));
        // Stromausfall: der Drucker kennt weder Menge noch Dauer
        j = Assert.Single(Imported([Open()], [Past("Halter.gcode", "failed", 8, 8) with { Share = 0 }], 22));
        Assert.Equal((false, "cancelled", 20, 10, Now.Iso(Day.AddHours(9))), (j.EndOpen, j.Result, j.Percent, j.Filaments.Single().Grams, j.EndedAt));
        // Ganz verpasst und ohne Gewicht: gemessene Menge bleibt, wie sie ist
        j = Assert.Single(Imported([], [Past("Halter.gcode", "cancelled", 8, 10) with { Share = 0.3, Measured = true }], 22));
        Assert.Equal((30, 10), (j.Percent, j.Filaments.Single().Grams));
    }

    [Fact]
    public void AGuessedEndIsCorrected()
    {
        PrintJob Guess(string result, bool booked, Action<PrintJob>? change = null)
        {
            var j = Mine("a", "Halter.gcode", 8, 10, result);
            (j.SeenAt, j.EndSeenAt, j.EndLate, j.Percent, j.Booked, j.FilePath) = (Now.Iso(Day.AddHours(8.3)), Now.Iso(Day.AddHours(12)), true, 20, booked, "x");
            j.Filaments.Add(new JobFilament { Index = 1, Grams = 50, SpoolId = "s" });
            change?.Invoke(j);
            return j;
        }
        void Booked(AppData d)
        {
            d.Spools = [new Spool { Id = "s", NetWeight = 1000, Remaining = 450 }];
            d.Usage = [new UsageEntry { SpoolId = "s", Grams = 50, Kind = "print", JobId = "a", At = Now.Iso(Day.AddHours(12)) }];
            d.FileNotes = [new FileNote { Path = "x", Printed = 1 }];
        }
        var cancelled = Past("Halter.gcode", "cancelled", 8, 9) with { Share = 0.3 };
        // „Fertig“ geraten und von selbst gebucht: kommt zurück, gefragt wird mit dem richtigen Anteil
        double left = 0; var (usage, printed) = (-1, -1);
        var store = new Store();
        try
        {
            store.Write(d => { (d.Jobs, d.Printers, d.LastEndAt) = ([Guess("finished", true)], [new PrinterConfig { Id = "p" }], []); Booked(d); });
            var ended = new List<(PrintJob Job, bool Unbooked)>();
            Assert.Empty(PrinterManager.Import(store, "p", [cancelled], 1, Day.AddHours(12), (_, _) => { }, ended));
            Assert.True(Assert.Single(ended).Unbooked);
            (left, usage, printed) = (store.Read(d => d.Spools[0].Remaining), store.Read(d => d.Usage.Count), store.Read(d => d.FileNotes[0].Printed));
            var j = store.Snapshot(d => d.Jobs.Single());
            Assert.Equal(("cancelled", 30, 15, false, 3600), (j.Result, j.Percent, j.Filaments.Single().Grams, j.Booked, j.DurationSec));
        }
        finally { store.Dispose(); }
        Assert.Equal((500, 0, 0), (left, usage, printed));
        // „Fehlgeschlagen“ gehörte zum nächsten Lauf
        Assert.Equal("finished", Imported([Guess("failed", false)], [Past("Halter.gcode", "finished", 8, 10)], 12).Single().Result);
        Assert.Equal(("failed", 15), Imported([Guess("failed", false)], [cancelled], 12).Select(j => (j.Result, j.Filaments.Single().Grams)).Single());
        // Selbst gebucht, bewertet oder beantwortet, oder das Ende gesehen: bleibt
        foreach (var kept in new[] { Guess("finished", true, j => j.EndLate = null), Guess("finished", false, j => j.Rating = "good"), Guess("finished", false, j => j.EndOpen = false), Guess("finished", false, j => j.FromPrinter = true) })
            Assert.Equal(("finished", 50), Imported([kept], [cancelled], 12).Select(j => (j.Result, j.Filaments.Single().Grams)).Single());
        Assert.Equal(("cancelled", 50), Imported([Guess("cancelled", false, j => j.FailReason = "Haftung")], [Past("Halter.gcode", "finished", 8, 10)], 12).Select(j => (j.Result, j.Filaments.Single().Grams)).Single());
        // Beim Aufheizen zuletzt gesehen und auf 0 g gekürzt
        var none = Mine("a", "Halter.gcode", 8, 8.1, "cancelled");
        (none.EndSeenAt, none.Percent) = (Now.Iso(Day.AddHours(8.2)), 0);
        none.Filaments.Add(new JobFilament { Index = 1, Grams = 0 });
        Assert.Equal(("finished", 10), Imported([none], [Past("Halter.gcode", "finished", 8, 8.1)], 9).Select(j => (j.Result, j.Filaments.Single().Grams)).Single());
    }

    [Fact]
    public void ACorrectedDurationDoesNotCountAgainstLaterMaintenance()
    {
        var j = Mine("a", "Halter.gcode", 8, 10);
        (j.EndOpen, j.SeenAt, j.EndSeenAt, j.DurationSec) = (true, Now.Iso(Day.AddHours(8.5)), Now.Iso(Day.AddHours(11)), 7200);
        var task = new MaintTask { Id = "m", PrinterId = "p", EveryHours = 50, DoneAt = Now.Iso(Day.AddHours(11.5)), DoneHours = 2 };
        var jobs = Imported([j], [Past("Halter.gcode", "finished", 8, 11)], 12, d => d.Maintenance = [task]);
        Assert.Equal(3, task.DoneHours, 3);
        Assert.Equal(0, Maintenance.Evaluate(new AppData { Jobs = jobs, Printers = [new PrinterConfig { Id = "p" }] }, task).HoursSince);
    }

    [Fact]
    public void APrintEndingUnseenIsNotAddedTwice()
    {
        // Beginn zu früh geschätzt, nach drei Minuten schlief der PC, abgebrochen wurde erst drei Stunden später
        var j = Mine("einer", "Halter.gcode", 7.08, 8.13, "cancelled");
        (j.EndSeenAt, j.SeenAt) = (Now.Iso(Day.AddHours(12)), Now.Iso(Day.AddHours(8.13)));
        Assert.Single(Imported([j], [Past("Halter.gcode", "cancelled", 8, 11)], 12));
        // Ein zweiter Lauf bis zum Bemerken bekommt seinen Platz nicht
        j.EndSeenAt = Now.Iso(Day.AddHours(30));
        Assert.Equal(["2026-12-28T07:04:48", "2026-12-28T14:00:00"], Imported([j], [Past("Halter.gcode", "cancelled", 8, 11), Past("Halter.gcode", "finished", 14, 20)], 30).Select(x => x.StartedAt));
    }

    [Fact]
    public void AnotherFileRightAfterACancelledOneIsItsOwnPrint()
    {
        var a = Mine("a", "A.gcode", 8, 12, "cancelled");
        a.SeenAt = Now.Iso(Day.AddHours(8.005));
        Assert.Equal(["A.gcode", "B.gcode"], Imported([a], [Past("A.gcode", "cancelled", 8, 8.01), Past("B.gcode", "finished", 8.03, 10)], 12).Select(x => x.Name));
    }

    [Fact]
    public void AddedPrintsDoNotCountForLaterMaintenanceAndNozzles()
    {
        var before = new MaintTask { Id = "vorher", PrinterId = "p", EveryHours = 50, DoneAt = Now.Iso(Day.AddHours(7)) };
        var after = new MaintTask { Id = "nachher", PrinterId = "p", EveryHours = 50 };
        List<double> hours = [];
        var jobs = Imported([], [Past("Lang.gcode", "finished", 8, 48)], 60, d =>
        {
            (d.Maintenance, d.Nozzles) = ([before, after], [new Nozzle { Id = "alt", State = "installed", PrinterId = "p", InstalledAt = Now.Iso(Day) }, new Nozzle { Id = "neu", State = "installed", PrinterId = "p", InstalledAt = Now.Iso(Day.AddHours(50)) }]);
            Maintenance.Done(d, "nachher");
            (after.DoneAt, after.Log[0].At) = (Now.Iso(Day.AddHours(50)), Now.Iso(Day.AddHours(50)));
        });
        Assert.Equal(["alt"], Assert.Single(jobs).Nozzles);
        var check = new AppData { Jobs = jobs, Printers = [new PrinterConfig { Id = "p" }], Maintenance = [before, after] };
        hours.AddRange(check.Maintenance.Select(t => Maintenance.Evaluate(check, t).HoursSince));
        Assert.Equal([40, 0], hours);
        Assert.Equal(40, after.Log.Single().Hours);
    }

    [Fact]
    public void AnAddedPrintIsNotTakenForTheRunningOne()
    {
        var store = new Store();
        try
        {
            store.Write(d => (d.Jobs, d.Printers, d.EndsSeen, d.LastEndAt) = ([], [new PrinterConfig { Id = "p" }], [], []));
            PrinterManager.Import(store, "p", [Past("Halter.gcode", "cancelled", 8, 9) with { Share = 0.1 }], 1, Day.AddHours(10), (_, _) => { });
            // Dieselbe Datei läuft gerade neu, kaum weiter als der abgebrochene
            var st = new PrinterStatus { Id = "p", Stage = "RUNNING", File = "Halter.gcode", Percent = 12, RemainingMin = 100 };
            Assert.Null(store.Read(d => PrinterManager.Interrupted(d, st, Day.AddHours(10))));
            Assert.Equal("2026-12-28T09:00:00", store.Read(d => d.LastEndAt["p"]));   // nicht „eben“
        }
        finally { store.Dispose(); }
    }

    [Fact]
    public void AnOpenEndIsAnsweredAndAnUnknownPrintIsFilledIn()
    {
        var store = new Store();
        try
        {
            var open = Mine("offen", "Halter.gcode", 8, 22, "cancelled");
            (open.EndOpen, open.EndSeenAt, open.Percent) = (true, Now.Iso(Day.AddHours(22)), 40);
            open.Filaments.Add(new JobFilament { Index = 1, Grams = 50 });
            var end = Now.Iso(Day.AddHours(22));
            var seen = new PrintJob { Id = "gesehen", Name = "Vase.gcode", PrinterId = "p", StartedAt = end, EndedAt = end, EndSeenAt = end, Result = "finished", Booked = true };
            store.Write(d => (d.Jobs, d.Printers) = ([open, Mine("anderer", "x", 9, 10), seen], [new PrinterConfig { Id = "p" }]));
            var ended = new List<(PrintJob Job, bool Unbooked)>();
            var names = PrinterManager.Import(store, "p", [Past("Vase.gcode", "finished", 14, 18), Past("Neu.gcode", "failed", 11, 12), Past("Halter.gcode", "finished", 8, 8.9)], 1, Day.AddHours(23),
                (j, uses) => j.Filaments.AddRange(uses.Select(u => new JobFilament { Index = u.Id, Grams = u.Grams, Slot = "ext:0" })), ended);
            Assert.Equal(["Neu", "Vase"], names);
            var jobs = store.Snapshot(d => d.Jobs.ToList());
            Assert.Equal(["offen", "anderer", "gesehen"], jobs.Where(j => j.Name != "Neu.gcode").Select(j => j.Id));
            Assert.Equal("Neu.gcode", jobs[2].Name);   // der Zeit nach eingereiht, der letzte bleibt der letzte
            Assert.Equal((false, "finished", 50, 3240), (jobs[0].EndOpen, jobs[0].Result, jobs[0].Filaments.Single().Grams, jobs[0].DurationSec));
            Assert.Equal("offen", Assert.Single(ended).Job.Id);
            Assert.Equal((false, 14400, 10, Now.Iso(Day.AddHours(18))), (jobs[3].Booked, jobs[3].DurationSec, jobs[3].Filaments.Single().Grams, jobs[3].EndedAt));
        }
        finally { store.Dispose(); }
    }

    [Fact]
    public void ThePrintersHistoryIsReadWithItsClock()
    {
        var r = JsonNode.Parse("""
            {"jobs":[
              {"filename":"a.gcode","status":"completed","start_time":1700000000.5,"end_time":1700003600,"total_duration":3500,"filament_used":8000,"metadata":{"filament_weight_total":24,"filament_type":"PETG"}},
              {"filename":"b.gcode","status":"klippy_shutdown","start_time":1700010000,"end_time":null,"total_duration":600,"filament_used":2000,"metadata":{"filament_weight_total":24,"filament_total":8000}},
              {"filename":"c.gcode","status":"cancelled","start_time":1700020000,"end_time":1700020060,"total_duration":60,"filament_used":0,"metadata":{"filament_weight_total":24,"filament_total":8000}},
              {"filename":"d.gcode","status":"completed","start_time":1700030000,"end_time":1700030900,"filament_used":5000,"metadata":null},
              {"filename":"e.gcode","status":"in_progress","start_time":1700040000,"end_time":null},
              {"filename":"","status":"completed","start_time":1700040000}, {"filename":"f.gcode"}, 5]}
            """);
        var l = PrinterHistory.Read(r, TimeSpan.FromHours(2));
        Assert.Equal(["finished", "failed", "cancelled", "finished", ""], l.Select(x => x.Result));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700007200).LocalDateTime, l[0].Start.AddMilliseconds(-l[0].Start.Millisecond));
        Assert.Equal((1700003600, 3500, 24, "PETG"), (l[0].EndMark, l[0].DurationSec, l[0].Uses.Single().Grams, l[0].Uses.Single().Type));
        Assert.Equal((0.25, 1700010600), (l[1].Share, l[1].EndMark));
        Assert.Equal([null, 0.25, 0, null], l.Take(4).Select(x => x.Used));
        Assert.Equal((false, true), (l[1].Measured, l[3].Measured));
        Assert.Equal((5, 1, 900), (l[3].Uses.Single().Meters, l[3].Share, l[3].DurationSec));   // Datei gelöscht: die geförderte Länge zählt
        Assert.Equal([true, true, false, true, false], l.Select(x => PrinterHistory.Counts(x, 1)));
        Assert.False(PrinterHistory.Counts(l[0], 1700003600));   // schon abgeglichen
        Assert.Empty(PrinterHistory.Read(null, TimeSpan.Zero));
    }

    // ---------------------------------------------------------------- Wartungsverlauf

    [Fact]
    public void MaintenanceIsLoggedAndCanBeTakenBack()
    {
        var d = new AppData { Printers = [new PrinterConfig { Id = "p", TrimmedHours = 300 }], Maintenance = [new MaintTask { Id = "m", PrinterId = "p", EveryHours = 50, DoneAt = "2026-12-01T10:00:00", DoneHours = 200, Notified = true }] };
        var m = d.Maintenance[0];
        Maintenance.Done(d, "m", " Isopropanol ");
        Assert.Equal((300, false), (m.DoneHours, m.Notified));
        Maintenance.Done(d, "m");
        Assert.Equal(["Isopropanol", ""], m.Log.Select(x => x.Note));
        Maintenance.Note(d, "m", m.Log[1].Id, "Düse");
        Assert.Contains("\"Düse\"", JsonSerializer.Serialize(Maintenance.View(d), new JsonSerializerOptions(Store.Json) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        // Den älteren löschen, dann den neuesten: gezählt wird wieder ab dem Stand ganz davor
        Maintenance.Undo(d, "m", m.Log[0].Id);
        Assert.Equal((1, 300), (m.Log.Count, m.DoneHours));
        Maintenance.Undo(d, "m", m.Log[0].Id);
        Assert.Equal((0, 200, "2026-12-01T10:00:00"), (m.Log.Count, m.DoneHours, m.DoneAt));
        Maintenance.Undo(d, "m", "weg");
        Assert.Throws<InvalidOperationException>(() => Maintenance.Done(d, "weg"));
    }
}
