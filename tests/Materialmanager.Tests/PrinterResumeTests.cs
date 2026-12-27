using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Printer;
using Xunit;

namespace Materialmanager.Tests;

/// <summary>Unterbrochene Drucke, Antworten auf Befehle, geplante Drucke beim Programmende.</summary>
public class PrinterResumeTests
{
    private static JsonObject J(string s) => (JsonObject)JsonNode.Parse(s)!;
    private static readonly DateTime Noon = new(2026, 12, 27, 12, 0, 0);

    private static AppData Cut(int percent = 60)
    {
        var d = new AppData();
        d.Spools.Add(new Spool { Id = "s", NetWeight = 1000, Remaining = 1000 });
        d.Jobs.Add(new PrintJob
        {
            Id = "j", PrinterId = "p", Name = "Vase.gcode.3mf", Result = "cancelled", Percent = percent, EndedAt = "2026-12-27T11:50:00", EndSeenAt = "2026-12-27T11:55:00",
            Filaments = [new JobFilament { Index = 1, SpoolId = "s", Grams = 60 }],
        });
        return d;
    }

    private static PrinterStatus St(string stage = "RUNNING", int percent = 60, string file = "Vase") => new() { Id = "p", Stage = stage, Percent = percent, File = file };

    [Fact]
    public void AfterAPowerCutTheSamePrintGoesOn()
    {
        var d = Cut();
        PrinterManager.BookIn(d, "j", d.Jobs[0].Filaments);
        Assert.Equal(940, d.Spools[0].Remaining);
        Assert.Same(d.Jobs[0], PrinterManager.Interrupted(d, St(), Noon));
        PrinterManager.Reopen(d, d.Jobs[0], Noon, 60);
        Assert.Equal(600, d.Jobs[0].OffSec);
        // Das Buchungsfenster vom Ausfall ist noch offen: der laufende Druck lässt sich nicht buchen
        Assert.Throws<InvalidOperationException>(() => PrinterManager.BookIn(d, "j", [new JobFilament { SpoolId = "s", Grams = 60 }]));
        Assert.Equal(1000, d.Spools[0].Remaining);
        Assert.Equal(("running", false, null), (d.Jobs[0].Result, d.Jobs[0].Booked, d.Jobs[0].EndedAt));
        Assert.Empty(d.Usage);
    }

    [Fact]
    public void TheInterruptedPrintIsFoundWhileHeatingAndAfterAGuessedEnd()
    {
        Assert.NotNull(PrinterManager.Interrupted(Cut(), St("PREPARE"), Noon));
        var d = Cut();
        (d.Jobs[0].Result, d.Jobs[0].FilePath, d.Jobs[0].SpoolSwitched) = ("finished", @"C:\W\Vase.3mf", true);
        d.FileNotes.Add(new FileNote { Path = @"C:\W\vase.3mf", Printed = 3 });
        PrinterManager.Reopen(d, PrinterManager.Interrupted(d, St(), Noon)!, Noon, 60);
        Assert.Equal((2, "running", true), (d.FileNotes[0].Printed, d.Jobs[0].Result, d.Jobs[0].SpoolSwitched));
    }

    [Fact]
    public void ARealNewPrintIsNotTakenForTheInterruptedOne()
    {
        Assert.Null(PrinterManager.Interrupted(Cut(), St(percent: 3), Noon));
        Assert.Null(PrinterManager.Interrupted(Cut(), St("PREPARE", 0), Noon));
        // PC schlief: seit einer Stunde bei 40 %, das alte Ende (10 %) liegt länger zurück
        var restarted = St(percent: 40);
        restarted.RemainingMin = 90;
        Assert.Null(PrinterManager.Interrupted(Cut(10), restarted, Noon.AddHours(3)));
        Assert.Null(PrinterManager.Interrupted(Cut(), St(file: "Box"), Noon));
        Assert.Null(PrinterManager.Interrupted(Cut(), St(), Noon.AddDays(2)));
        // Am Drucker gestoppt oder fertig: das Ende hat er selbst gemeldet
        var d = Cut();
        d.EndsSeen["p"] = "FAILED|Vase";
        Assert.Null(PrinterManager.Interrupted(d, St(), Noon));
        d = Cut();
        d.Jobs.Add(new PrintJob { PrinterId = "p", Name = "Box", Result = "finished" });
        Assert.Null(PrinterManager.Interrupted(d, St(), Noon));
    }

    [Fact]
    public void TheSameNameWithAndWithoutExtensionIsOnePrint() =>
        Assert.Equal((null, false), PrinterManager.Plan(true, "Vase", 60, St(file: "Vase.gcode.3mf")));

    [Fact]
    public void ARestOfAnInterruptedCopyIsNotInTheWay()
    {
        var dir = Directory.CreateTempSubdirectory("mm-rest").FullName;
        try
        {
            var a = Path.Combine(dir, "Vase.3mf");
            File.WriteAllText(a, "x");
            File.WriteAllText(a + Materialmanager.Files.Library.PartExt, "x");
            var rest = Directory.CreateDirectory(Path.Combine(dir, "Projekt" + Materialmanager.Files.Library.PartExt)).FullName;
            File.WriteAllText(Path.Combine(rest, "halb.3mf"), "x");
            Assert.Equal([a], Materialmanager.Files.Library.QueueFilesOf([dir]));
            // Der nächste Versuch räumt den Rest weg
            var src = Directory.CreateDirectory(Path.Combine(dir, "quelle")).FullName;
            File.WriteAllText(Path.Combine(src, "ganz.3mf"), "x");
            Materialmanager.Files.Library.CopyWhole(src, Path.Combine(dir, "Projekt"));
            Assert.False(Directory.Exists(rest));
            Assert.Equal(["ganz.3mf"], Directory.GetFiles(Path.Combine(dir, "Projekt")).Select(Path.GetFileName));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task ASecondCopyToTheSamePlaceDoesNotDestroyTheRunningOne()
    {
        var dir = Directory.CreateTempSubdirectory("mm-zwei").FullName;
        try
        {
            var src = Directory.CreateDirectory(Path.Combine(dir, "Projekt")).FullName;
            for (var i = 0; i < 400; i++) File.WriteAllText(Path.Combine(src, $"{i:000}.stl"), "x");
            var dst = Path.Combine(dir, "ziel");
            var first = Task.Run(() => Materialmanager.Files.Library.CopyWhole(src, dst));
            var part = dst + Materialmanager.Files.Library.PartExt;
            while (!first.IsCompleted && !(Directory.Exists(part) && Directory.EnumerateFiles(part).Skip(20).Any())) await Task.Yield();
            // Wer zuerst fertig ist, gewinnt; der andere scheitert am vorhandenen Ziel. Die Kopie ist in jedem Fall ganz
            var runs = new[] { first, Task.Run(() => Materialmanager.Files.Library.CopyWhole(src, dst)) };
            await Task.WhenAny(Task.WhenAll(runs));
            Assert.IsAssignableFrom<IOException>(Assert.Single(runs, r => r.IsFaulted).Exception!.InnerException);
            Assert.Equal(400, Directory.GetFiles(dst).Length);
            Assert.Equal(2, Directory.GetDirectories(dir).Length);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void TheOriginalOnlyGoesWhenEverythingWasCopied()
    {
        var dir = Directory.CreateTempSubdirectory("mm-ganz").FullName;
        try
        {
            var src = Directory.CreateDirectory(Path.Combine(dir, "a", "Teile")).Parent!.FullName;
            var one = Path.Combine(src, "Teile", "1.stl");
            File.WriteAllText(one, "xx");
            var dst = Path.Combine(dir, "b");
            Materialmanager.Files.Library.CopyWhole(src, dst);
            Assert.True(Materialmanager.Files.Library.CopiedAll(src, dst));
            // Währenddessen dazugekommen, geändert oder in der Kopie verschwunden
            var late = Path.Combine(src, "2.stl");
            File.WriteAllText(late, "x");
            Assert.False(Materialmanager.Files.Library.CopiedAll(src, dst));
            File.Delete(late);
            File.WriteAllText(one, "xxx");
            Assert.False(Materialmanager.Files.Library.CopiedAll(src, dst));
            Directory.Delete(Path.Combine(dst, "Teile"), true);
            Assert.False(Materialmanager.Files.Library.CopiedAll(src, dst));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ASlowSearchDoesNotHoldUpThePrinterMessages()
    {
        var look = new Materialmanager.Util.SlowLookup(TimeSpan.FromMilliseconds(20), TimeSpan.FromSeconds(60));
        using var awake = new ManualResetEventSlim();
        var runs = 0;
        // Wie das Programm: bei der nächsten Meldung wieder fragen (auf einem ausgelasteten PC startet auch eine schnelle Suche spät)
        string? Get(string key, string what, Func<string?> search)
        {
            string? got = null;
            Assert.True(SpinWait.SpinUntil(() => look.Ready(key, what, search, Noon, out got), 20000));
            return got;
        }
        string? Nas() { Interlocked.Increment(ref runs); awake.Wait(TimeSpan.FromSeconds(30)); return "nas"; }
        Assert.False(look.Ready("p", "Vase", Nas, Noon, out _));
        Assert.False(look.Ready("p", "Vase", Nas, Noon.AddSeconds(5), out _));
        Assert.Equal("pc", Get("q", "Vase", () => "pc"));                       // ein anderer Drucker wartet nicht mit
        Assert.True(look.Ready("p", "Vase", Nas, Noon.AddSeconds(61), out var late));  // NAS weg: ohne Datei weiter
        Assert.Null(late);
        awake.Set();
        Assert.Equal("nas", Get("p", "Vase", Nas));
        Assert.Null(Get("p", "Kaputt", () => throw new IOException("weg")));
        // Nicht abgeholt und vergessen: beim nächsten Druck wird neu gesucht
        using var gate = new ManualResetEventSlim();
        Assert.False(look.Ready("r", "Vase", () => { gate.Wait(TimeSpan.FromSeconds(30)); return "alt"; }, Noon, out _));
        look.Forget("r");
        gate.Set();
        Assert.Equal("neu", Get("r", "Vase", () => "neu"));
        Assert.Equal(2, runs);
    }

    [Fact]
    public void AnUnseenEndIsAskedForAndTheAnswerCounts()
    {
        PrinterManager.Sighting? seen = new PrinterManager.Sighting(Noon.AddHours(-5), 60);
        Assert.True(PrinterManager.EndUnseen("cancelled", "IDLE", seen, Noon, false));
        Assert.False(PrinterManager.EndUnseen("cancelled", "IDLE", seen, Noon, true));              // schon eine andere Datei
        Assert.False(PrinterManager.EndUnseen("finished", "FINISH", seen, Noon, false));            // der Drucker sagt es selbst
        Assert.False(PrinterManager.EndUnseen("cancelled", "IDLE", new PrinterManager.Sighting(Noon.AddHours(-5), 900), Noon, false)); // Restzeit nicht um

        AppData Open()
        {
            var d = Cut(40);
            var j = d.Jobs[0];
            (j.Result, j.EndOpen, j.FilePath, j.StartedAt) = ("finished", true, @"C:\W\Vase.3mf", "2026-12-27T06:00:00");
            (j.SeenAt, j.SeenRemainingMin, j.EndSeenAt) = ("2026-12-27T07:00:00", 60, "2026-12-27T12:00:00");
            return d;
        }
        var yes = Open();
        PrinterManager.AnswerEndIn(yes, yes.Jobs[0], true);
        Assert.Equal(("finished", false, 60.0, 7200), (yes.Jobs[0].Result, yes.Jobs[0].EndOpen, yes.Jobs[0].Filaments[0].Grams, yes.Jobs[0].DurationSec));
        Assert.Equal(1, yes.FileNotes.Single().Printed);
        PrinterManager.AnswerEndIn(yes, yes.Jobs[0], false);                                        // Doppelklick ändert nichts mehr
        Assert.Equal("finished", yes.Jobs[0].Result);

        var no = Open();
        PrinterManager.AnswerEndIn(no, no.Jobs[0], false);
        Assert.Equal(("cancelled", 24.0, 3600), (no.Jobs[0].Result, no.Jobs[0].Filaments[0].Grams, no.Jobs[0].DurationSec));
        Assert.Empty(no.FileNotes);

        // Bestätigt fertig: dieselbe Datei kurz danach ist ein neuer Druck, die Buchung bleibt. Nach „Nein“ kann er weitergehen
        PrinterManager.BookIn(yes, "j", yes.Jobs[0].Filaments);
        Assert.Null(PrinterManager.Interrupted(yes, St(percent: 42), Noon));
        Assert.Equal(940, yes.Spools[0].Remaining);
        Assert.NotNull(PrinterManager.Interrupted(no, St(percent: 42), Noon));

        // Zuletzt beim Aufheizen gesehen: wie viel gedruckt wurde, ist offen, also nicht auf 0 g kürzen
        var heating = Open();
        heating.Jobs[0].Percent = 0;
        PrinterManager.AnswerEndIn(heating, heating.Jobs[0], false);
        Assert.Equal(60, heating.Jobs[0].Filaments[0].Grams);

        // Mengen kommen erst danach vom Drucker: vor der Antwort voll, nach „Nein“ einmal gekürzt, 0 % nie
        PrintJob Late(bool? open, int percent = 40, string result = "cancelled") => new() { Result = result, EndOpen = open, Percent = percent };
        Assert.False(PrinterManager.CutToPrinted(Late(true), false));
        Assert.True(PrinterManager.CutToPrinted(Late(false), true));
        Assert.False(PrinterManager.CutToPrinted(Late(false, 0), false));
        Assert.True(PrinterManager.CutToPrinted(Late(null), false));
        Assert.False(PrinterManager.CutToPrinted(Late(null), true));
        Assert.False(PrinterManager.CutToPrinted(Late(null, result: "running"), false));

        // Läuft doch weiter: die Frage ist hinfällig
        var on = Open();
        on.FileNotes.Add(new FileNote { Path = @"C:\W\Vase.3mf", Printed = 3 });
        PrinterManager.Reopen(on, on.Jobs[0], Noon, 40);
        Assert.Equal((null, 3), (on.Jobs[0].EndOpen, on.FileNotes[0].Printed));
        Assert.Throws<InvalidOperationException>(() => PrinterManager.AnswerEndIn(on, on.Jobs[0], true));
    }

    [Fact]
    public void AfterAGuessedEndTheTimeWithoutPowerCountsFromTheLastReport()
    {
        PrintJob Job() => new() { Result = "finished", Percent = 60, SeenAt = "2026-12-27T07:00:00", EndedAt = "2026-12-27T09:00:00" };
        var (same, later) = (Job(), Job());
        PrinterManager.Reopen(new AppData(), same, Noon, 60);
        PrinterManager.Reopen(new AppData(), later, Noon, 90);
        Assert.Equal((5 * 3600, 3 * 3600), (same.OffSec, later.OffSec));
    }

    [Fact]
    public void AnUploadCutOffByTheEndOfTheProgramWaitsAgain()
    {
        var d = new AppData();
        d.Scheduled.Add(new ScheduledPrint { State = "started", SentAt = "2026-12-27T11:00:00", Uploading = true });
        d.Scheduled.Add(new ScheduledPrint { State = "started", SentAt = "2026-12-27T11:00:00" });
        PrinterManager.ResetUploads(d);
        Assert.Equal(["waiting", "started"], d.Scheduled.Select(x => x.State));
        Assert.Null(d.Scheduled[0].SentAt);
        Assert.False(d.Scheduled[0].Uploading);
    }

    [Fact]
    public void AnswersToCommandsAreNoPrinterState()
    {
        Assert.Null(BambuPrinter.ReplyOnly(J("""{"command":"push_status","mc_percent":5}""")));
        Assert.Null(BambuPrinter.ReplyOnly(J("""{"mc_percent":5}""")));
        Assert.Empty(BambuPrinter.ReplyOnly(J("""{"command":"extrusion_cali_get","nozzle_diameter":"0.2"}"""))!);
        Assert.Equal(["ams_mapping"], BambuPrinter.ReplyOnly(J("""{"command":"project_file","subtask_name":"x","ams_mapping":[1,0]}"""))!.Select(x => x.Key));
    }

    [Fact]
    public void APartialStartDoesNotKeepTheOldName()
    {
        var print = J("""{"gcode_state":"RUNNING","subtask_name":"Alt","gcode_file":"Alt.3mf"}""");
        Assert.True(BambuPrinter.ForgetProgress(print, "FINISH", J("""{"gcode_state":"RUNNING"}""")));
        Assert.False(print.ContainsKey("subtask_name"));
        Assert.False(BambuPrinter.ForgetProgress(print, "FINISH", J("""{"gcode_state":"RUNNING","subtask_name":"Neu"}""")));
    }

    [Theory]
    [InlineData("/sdcard/teile/Halter.gcode", "Halter.gcode")]
    [InlineData("Halter.gcode", "Halter.gcode")]
    [InlineData("/usr/etc/print/auto_cali_for_user.gcode", "")]
    [InlineData("/data/Metadata/plate_2.gcode", "")]
    [InlineData("", "")]
    public void PrintsWithoutAJobNameUseTheFileName(string gcode, string name) => Assert.Equal(name, BambuPrinter.NameFromGcode(gcode));

    [Fact]
    public void DeletingADryingBringsBackTheDateBefore()
    {
        var s = new Spool { DriedAt = "2026-12-20", Dryings = [new DryEntry { At = "2026-12-10T10:00:00", Before = "2026-10-01" }, new DryEntry { At = "2026-12-20T10:00:00", Before = "2026-12-10" }] };
        Inventory.DeleteDryingIn(s, "2026-12-10T10:00:00");
        Assert.Equal("2026-12-20", s.DriedAt);
        Inventory.DeleteDryingIn(s, "2026-12-20T10:00:00");
        Assert.Equal("2026-10-01", s.DriedAt);
    }
}
