using System.Security.Cryptography;
using System.Text;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Printer;
using Materialmanager.Util;
using Xunit;

namespace Materialmanager.Tests;

public sealed class HmsTextTests
{
    [Fact]
    public void KeyHasEightHexDigitsEach()
    {
        Assert.Equal("0300100000010001", HmsText.Key(0x03001000, 0x00010001));
        // Negative Werte (vorzeichenbehaftet gemeldet) werden auf 32 Bit gekürzt
        Assert.Equal("FFFFFFFF00020003", HmsText.Key(-1, 0x00020003));
    }

    [Theory]
    [InlineData(0x00010001L, "fatal")]
    [InlineData(0x00020003L, "serious")]
    [InlineData(0x00030001L, "common")]
    [InlineData(0x00040002L, "info")]
    [InlineData(0x00000001L, "unknown")]
    public void SeverityComesFromUpperBits(long code, string expected) => Assert.Equal(expected, HmsText.Severity(code));

    [Fact]
    public void ParsesBambuResponse()
    {
        const string json = """
            {"result":0,"t":1,"ver":20261201,"data":{
              "device_hms":{"ver":1,"de":[{"ecode":"0300100000010001","intro":"  Düse zu heiß  "},{"ecode":"X","intro":""}]},
              "device_error":{"ver":1,"de":[{"ecode":"0300800A","intro":"Filament gerissen"}]}}}
            """;
        var t = HmsText.Parse(json);
        Assert.Equal(20261201, t.Ver);
        Assert.Equal("Düse zu heiß", t.Hms["0300100000010001"]);
        Assert.False(t.Hms.ContainsKey("X"));
        Assert.Equal("Filament gerissen", t.Err["0300800A"]);
    }

    [Fact]
    public void ParsesOwnFormat()
    {
        var t = HmsText.Parse("""{"ver":7,"hms":{"0700200000020003":"Trockenmittel feucht"},"err":{"0500400E":"Kamera"}}""");
        Assert.Equal(7, t.Ver);
        Assert.Single(t.Hms);
        Assert.Equal("Kamera", t.Err["0500400E"]);
    }

    [Fact]
    public void BuiltInListIsLoaded()
    {
        // Die eingebettete Liste von Bambu Lab muss mitkommen, sonst gibt es keine Klartexte ohne Internet
        Assert.True(HmsText.Count > 1000);
    }
}

public sealed class PushTests
{
    private static Settings With(Action<Settings> f)
    {
        var s = new Settings { PushNtfy = "https://ntfy.sh/test" };
        f(s);
        return s;
    }

    [Fact]
    public void NeedsATargetAndTheEvent()
    {
        var now = new DateTime(2026, 12, 22, 12, 0, 0);
        Assert.False(Push.Wants(new Settings(), "done", now));
        Assert.True(Push.Wants(With(_ => { }), "done", now));
        Assert.False(Push.Wants(With(s => s.PushEvents = ["failed"]), "done", now));
    }

    [Fact]
    public void TelegramNeedsTokenAndChat()
    {
        Assert.False(Push.AnyTarget(new Settings { PushTelegramToken = "123:abc" }));
        Assert.True(Push.AnyTarget(new Settings { PushTelegramToken = "123:abc", PushTelegramChat = "42" }));
    }

    [Fact]
    public void QuietHoursOnlyWhenWanted()
    {
        var night = new DateTime(2026, 12, 22, 23, 30, 0);
        var quiet = With(s => { s.QuietHours = true; s.QuietFrom = "22:00"; s.QuietTo = "07:00"; });
        Assert.False(Push.Wants(quiet, "done", night));
        quiet.PushQuiet = false;
        Assert.True(Push.Wants(quiet, "done", night));
    }

    [Fact]
    public void HeadersWithUmlautsAreEncoded()
    {
        Assert.Equal("Druck fertig", Push.Rfc2047("Druck fertig"));
        var enc = Push.Rfc2047("Düse");
        Assert.StartsWith("=?UTF-8?B?", enc);
        Assert.Equal("Düse", Encoding.UTF8.GetString(Convert.FromBase64String(enc[10..^2])));
    }

    [Fact]
    public void OnlyHttpsAddresses()
    {
        Push.CheckUrl("https://ntfy.sh/abc");
        Assert.ThrowsAny<Exception>(() => Push.CheckUrl("http://ntfy.sh/abc"));
        Assert.ThrowsAny<Exception>(() => Push.CheckUrl("ntfy.sh/abc"));
    }
}

public sealed class RecordingTests
{
    private static VideoFile V(string id, int daysAgo, long gb) => new()
    {
        Id = id, StartedAt = new DateTime(2026, 12, 22).AddDays(-daysAgo).ToString("s"), Size = gb * 1024L * 1024 * 1024,
    };

    [Fact]
    public void OldOnesGoFirstThenOldestUntilUnderLimit()
    {
        var now = new DateTime(2026, 12, 22);
        var all = new List<VideoFile> { V("a", 40, 1), V("b", 10, 6), V("c", 5, 6), V("d", 1, 6) };
        var drop = Recordings.ToDelete(all, [], 30, 15, now).Select(v => v.Id).ToList();
        // a ist zu alt; danach 18 GB > 15 GB, also fällt die älteste übrige (b)
        Assert.Equal(["a", "b"], drop);
    }

    [Fact]
    public void RunningRecordingIsNeverDeleted()
    {
        var now = new DateTime(2026, 12, 22);
        var all = new List<VideoFile> { V("live", 50, 30) };
        Assert.Empty(Recordings.ToDelete(all, ["live"], 30, 10, now));
    }

    [Fact]
    public void TheNewestRecordingSurvivesEvenAboveTheLimit()
    {
        var now = new DateTime(2026, 12, 22);
        // Ein 2-Tage-Druck mit 30 GB bei 20 GB Grenze: die älteren gehen, die eben fertige bleibt
        var all = new List<VideoFile> { V("alt", 5, 4), V("lang", 0, 30) };
        Assert.Equal(["alt"], Recordings.ToDelete(all, [], 0, 20, now).Select(v => v.Id));
    }

    [Fact]
    public void ZeroMeansKeepForever()
    {
        var all = new List<VideoFile> { V("a", 4000, 500) };
        Assert.Empty(Recordings.ToDelete(all, [], 0, 0, new DateTime(2026, 12, 22)));
    }
}

public sealed class QueueAndBackupTests
{
    [Fact]
    public void NewFilesGoToTheChosenEnd()
    {
        var s = new Settings { QueueOrder = ["a", "b"] };
        Library.AddToQueue(s, ["c", "A"]);
        Assert.Equal(["a", "b", "c"], s.QueueOrder);
        s.QueueInsert = "top";
        Library.AddToQueue(s, ["d", "e", "d"]);
        Assert.Equal(["d", "e", "a", "b", "c"], s.QueueOrder);
    }

    [Fact]
    public void OnlyOwnBackupsAreDroppedNewestStay()
    {
        var names = new[] { "daten-2026-12-01.json", "daten-2026-12-03.json", "daten-2026-12-02.json", "eigene.json", "daten-vorher.json" };
        Assert.Equal(["daten-2026-12-01.json"], Store.BackupsToDrop(names, 2).ToList());
    }
}

public sealed class DuplicateTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mm-dup-" + Guid.NewGuid().ToString("N")[..6]);

    public DuplicateTests() => Directory.CreateDirectory(Path.Combine(_root, "archiv", "2026-12"));

    public void Dispose() => Directory.Delete(_root, true);

    private static string? Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));

    private string Put(string rel, string content)
    {
        var p = Path.Combine(_root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, content);
        return p;
    }

    [Fact]
    public void FindsSameContentUnderOtherName()
    {
        var old = Put(@"archiv\2026-12\Halter.3mf", "modell-123");
        Put(@"archiv\Anderes.3mf", "modell-456");
        var fresh = Put(@"neu\Halter (1).3mf", "modell-123");
        var r = Library.FindDuplicatesIn([Path.Combine(_root, "archiv")], [fresh], Hash);
        Assert.Equal(old, r[fresh]);
    }

    [Fact]
    public void SameSizeButOtherContentIsNoDuplicate()
    {
        Put(@"archiv\A.3mf", "aaaa");
        var fresh = Put(@"neu\B.3mf", "bbbb");
        Assert.Empty(Library.FindDuplicatesIn([Path.Combine(_root, "archiv")], [fresh], Hash));
    }

    [Fact]
    public void FileIsNotItsOwnDuplicate()
    {
        var inArchive = Put(@"archiv\A.3mf", "x");
        Assert.Empty(Library.FindDuplicatesIn([Path.Combine(_root, "archiv")], [inArchive], Hash));
    }

    [Fact]
    public void TwoEqualFilesInOneImportKeepTheFirst()
    {
        // Beide liegen schon in der Warteschlange (Teil der Wurzeln): nur die spätere ist eine Kopie
        var a = Put(@"archiv\Benchy.3mf", "same");
        var b = Put(@"archiv\Benchy (1).3mf", "same");
        var r = Library.FindDuplicatesIn([Path.Combine(_root, "archiv")], [a, b], Hash);
        Assert.False(r.ContainsKey(a));
        Assert.Equal(a, r[b]);
    }

    [Fact]
    public void ManualBackupsAreKeptApartFromDailyOnes()
    {
        var names = new[] { "daten-2026-12-20.json", "daten-2026-12-21.json", "daten-2026-12-22.json", "daten-2026-12-22-140512.json" };
        Assert.Equal(["daten-2026-12-20.json"], Store.BackupsToDrop(names, 2).ToList());
    }
}

public class PrinterRound12Tests
{
    static PrinterStatus S(string stage, string file, int pct = 0) => new() { Stage = stage, File = file, Percent = pct };

    [Theory]
    [InlineData("ask", "IDLE", false)]
    [InlineData("auto", "FINISH", false)]
    [InlineData("off", "FINISH", true)]
    [InlineData("off", "UNKNOWN", false)]
    [InlineData("off", "RUNNING", false)]
    public void RfidOnlyWithoutBookingAndNotWhilePrinting(string booking, string stage, bool applies) =>
        Assert.Equal(applies, PrinterManager.RfidApplies(new Settings { UseRfidRemain = true, UsageBooking = booking }, stage));

    [Fact] public void RfidIsOffByDefault() => Assert.False(new Settings().UseRfidRemain);

    [Fact]
    public void ASameFileRunLongAfterTheAnnouncedEndIsANewRun()
    {
        var now = new DateTime(2026, 12, 22, 9, 0, 0);
        // Zuletzt bei 15 % gesehen, 2 h Rest angekündigt, PC schlief 10 h: jetzt läuft dieselbe Datei bei 10 %
        var seen = new PrinterManager.Sighting(now.AddHours(-10), 120);
        Assert.Equal(("finished", true), PrinterManager.Plan(true, "a", 15, S("RUNNING", "a", 10), seen, now));
    }

    [Fact]
    public void ALongPrintStillWithinItsTimeContinues()
    {
        var now = new DateTime(2026, 12, 22, 9, 0, 0);
        var seen = new PrinterManager.Sighting(now.AddHours(-10), 30 * 60);
        Assert.Equal((null, false), PrinterManager.Plan(true, "a", 15, S("RUNNING", "a", 40), seen, now));
    }

    [Fact]
    public void APrintPausedThroughTheGapIsNotSplit()
    {
        var now = new DateTime(2026, 12, 22, 9, 0, 0);
        // Filament ging nachts aus, morgens fortgesetzt: Fortschritt steht beim alten Wert oder darüber
        Assert.Equal((null, false), PrinterManager.Plan(true, "a", 40, S("RUNNING", "a", 40), new PrinterManager.Sighting(now.AddHours(-10), 120), now));
        Assert.Equal((null, false), PrinterManager.Plan(true, "a", 40, S("RUNNING", "a", 41), new PrinterManager.Sighting(now.AddHours(-10), 120), now));
    }

    [Fact]
    public void AJobSeenOnlyInPreparationIsNotSplit()
    {
        var now = new DateTime(2026, 12, 22, 9, 0, 0);
        // In der Vorbereitung angelegt, Restzeit noch unbekannt: kein zweiter Druck, sonst würde doppelt gebucht
        Assert.Equal((null, false), PrinterManager.Plan(true, "a", 0, S("RUNNING", "a", 5), new PrinterManager.Sighting(now.AddHours(-2), 0), now));
    }

    [Fact]
    public void AStaleReplayAfterWakeIsNotANewRun()
    {
        var at = new DateTime(2026, 12, 21, 23, 0, 0);
        // Der alte Stand kommt mit seinem alten Zeitpunkt noch einmal
        Assert.Equal((null, false), PrinterManager.Plan(true, "a", 15, S("RUNNING", "a", 15), new PrinterManager.Sighting(at, 120), at));
    }

    [Fact]
    public void LateEndAfterTenMinutes()
    {
        var now = new DateTime(2026, 12, 22, 9, 0, 0);
        Assert.True(PrinterManager.LateEnd(now, new PrinterManager.Sighting(now.AddHours(-5), 10)));
        Assert.False(PrinterManager.LateEnd(now, new PrinterManager.Sighting(now.AddMinutes(-1), 10)));
        Assert.False(PrinterManager.LateEnd(now, null));
    }

    [Fact]
    public void APrintEndingAfterTheScheduledTimeBlocksTheStart()
    {
        var at = new DateTime(2026, 12, 22, 2, 0, 0);
        var jobs = new List<PrintJob>
        {
            new() { PrinterId = "p", Result = "finished", EndedAt = "2026-12-21T18:00:00" },
            new() { PrinterId = "q", Result = "finished", EndedAt = "2026-12-22T02:20:00" },
        };
        Assert.False(PrinterManager.BusyAtStart(jobs, "p", at));
        jobs.Add(new PrintJob { PrinterId = "p", Result = "finished", EndedAt = "2026-12-22T02:20:00" });
        Assert.True(PrinterManager.BusyAtStart(jobs, "p", at));
    }

    [Fact]
    public void CutOffRecordingsGetTheirSizeFromDisk()
    {
        var all = new List<VideoFile>
        {
            new() { Id = "a", Path = "a.mp4", Size = 0, EndedAt = null },
            new() { Id = "b", Path = "b.mp4", Size = 500, EndedAt = "x" },
            new() { Id = "c", Path = "c.mp4", Size = 0 },
            new() { Id = "d", Path = "d.mp4", Size = 0 },
        };
        var sizes = new Dictionary<string, long?> { ["a.mp4"] = 9_000_000_000, ["c.mp4"] = null, ["d.mp4"] = 100 };
        var r = Recordings.MissingSizes(all, ["d"], p => sizes.GetValueOrDefault(p));
        Assert.Equal([("a", 9_000_000_000L)], r);
    }
}

public class UnbookTests
{
    [Fact]
    public void TakingBackTheLastPrintBookingMakesTheJobBookableAgain()
    {
        var d = new AppData();
        d.Jobs.Add(new PrintJob { Id = "j", Booked = true });
        var a = new UsageEntry { Kind = "print", JobId = "j", SpoolId = "s1", Grams = 10 };
        var b = new UsageEntry { Kind = "print", JobId = "j", SpoolId = "s2", Grams = 5 };
        d.Usage.AddRange([a, b]);

        d.Usage.Remove(a);
        Inventory.UnbookIfEmpty(d, a);
        Assert.True(d.Jobs[0].Booked);   // die zweite Buchung des Drucks gilt noch

        d.Usage.Remove(b);
        Inventory.UnbookIfEmpty(d, b);
        Assert.False(d.Jobs[0].Booked);
    }

    [Fact]
    public void OtherBookingsLeaveJobsAlone()
    {
        var d = new AppData();
        d.Jobs.Add(new PrintJob { Id = "j", Booked = true });
        Inventory.UnbookIfEmpty(d, new UsageEntry { Kind = "manual", JobId = "j" });
        Assert.True(d.Jobs[0].Booked);
    }
}

public class CameraTimeoutTests
{
    /// <summary>Die Kamera nimmt die Verbindung an, antwortet aber nicht: das muss gemeldet werden, sonst wartet eine Aufnahme ewig.</summary>
    [Fact]
    public async Task SilentCameraReportsAFailure()
    {
        using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 6000);
        server.Start();
        CameraStream.ConnectTimeout = TimeSpan.FromMilliseconds(300);
        using var cam = new CameraStream(new PrinterConfig { Host = "127.0.0.1", AccessCode = "x" }, "jpeg", null);
        var failed = new TaskCompletionSource<string>();
        cam.Failed += failed.SetResult;
        cam.Start();
        Assert.Equal("Die Kamera antwortet nicht.", await failed.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}

public class WeighTareZeroTests
{
    [Theory]
    [InlineData(0.0, 800.0)]     // Waage mit leerer Spule genullt
    [InlineData(null, 550.0)]    // ohne Angabe: gespeichertes Leergewicht
    [InlineData(200.0, 600.0)]
    public void TareDecidesTheRemaining(double? tare, double remaining)
    {
        var s = new Spool { NetWeight = 1000, SpoolWeight = 250, Remaining = 900 };
        Inventory.ApplyWeigh(s, 800, tare);
        Assert.Equal(remaining, s.Remaining);
        Assert.Equal(tare is > 0 ? tare.Value : 250, s.SpoolWeight);   // genullte Waage sagt nichts über das Leergewicht
    }

    [Fact]
    public void WeighedMoreThanTheNetWeightIsNoConsumptionLater()
    {
        var d = new AppData();
        d.Spools.Add(new Spool { Id = "s", NetWeight = 1000, SpoolWeight = 250, Remaining = 1000 });
        Inventory.ApplyWeigh(d.Spools[0], 3250, 250);
        Inventory.ConsumeIn(d, "s", 50, "print", "");
        Assert.Equal(2950, d.Spools[0].Remaining);
        Assert.Equal(50, d.Usage[^1].Grams);
    }
}

public class PrinterRound13Tests
{
    [Fact]
    public void AllPartsOfTheNewestPrintSurviveTheSizeLimit()
    {
        const long Gb = 1024L * 1024 * 1024;
        var all = new List<VideoFile>
        {
            new() { Id = "old", PrinterId = "p", JobId = "a", StartedAt = "2026-12-01T10:00:00", Size = 5 * Gb },
            new() { Id = "p1", PrinterId = "p", JobId = "b", Part = 1, StartedAt = "2026-12-20T10:00:00", Size = 35 * Gb },
            new() { Id = "p2", PrinterId = "p", JobId = "b", Part = 2, StartedAt = "2026-12-21T10:00:00", Size = 8 * Gb },
        };
        var drop = Recordings.ToDelete(all, [], 0, 20, new DateTime(2026, 12, 22));
        Assert.Equal(["old"], drop.Select(v => v.Id));
    }

    [Fact]
    public void ASentScheduledPrintFailsAfterTenMinutesWithoutStart()
    {
        var now = new DateTime(2026, 12, 22, 2, 15, 0);
        Assert.False(PrinterManager.SentTooLong(new ScheduledPrint { State = "started", SentAt = "2026-12-22T02:10:00" }, now));
        Assert.True(PrinterManager.SentTooLong(new ScheduledPrint { State = "started", SentAt = "2026-12-22T02:00:00" }, now));
        Assert.False(PrinterManager.SentTooLong(new ScheduledPrint { State = "waiting", SentAt = "2026-12-22T02:00:00" }, now));
    }
}

public class DataRound13Tests
{
    [Fact]
    public void ADriveRootStaysARoot()
    {
        Assert.Equal(@"Z:\", Library.Full(@"Z:\"));
        Assert.Equal(@"Z:\Druck", Library.Full(@"Z:\Druck\"));
        Assert.Equal(@"Z:\", Library.Sep(@"Z:\"));
        Assert.Equal(@"Z:\Druck\", Library.Sep(@"Z:\Druck"));
        Assert.True(Library.InFolder(@"Z:\teil.3mf", @"Z:\"));
        Assert.True(Library.InFolder(@"Z:\Druck\teil.3mf", @"Z:\Druck\"));
        Assert.False(Library.InFolder(@"Z:\Druck\teil.3mf", @"Z:\"));
    }

    [Fact]
    public void TheListKeepsAReadError()
    {
        var s = Library.Summary(new ModelInfo { Kind = "3mf", Error = "Datei gerade nicht lesbar" });
        Assert.Equal("Datei gerade nicht lesbar", s.Error);
    }

    [Fact]
    public void ADataFileRestoredFromTmpIsSavedRightAway()
    {
        var dir = Directory.CreateTempSubdirectory("mm-store-").FullName;
        try
        {
            var file = Path.Combine(dir, "daten.json");
            File.WriteAllText(file + ".tmp", "{\"settings\":{},\"spools\":[{\"id\":\"y\"}]}");
            var r = Store.LoadFrom(file, out var fromTmp);
            Assert.Single(r.Data.Spools);
            Assert.True(fromTmp);
        }
        finally { Directory.Delete(dir, true); }
    }
}

public class UiRound13Tests
{
    [Fact]
    public void LowStockMeansBelowTheLimitLikeTheUi()
    {
        var d = new AppData();
        d.Settings.LowStockGrams = 200;
        d.Spools.Add(new Spool { Id = "at", Status = "active", Remaining = 200 });
        d.Spools.Add(new Spool { Id = "below", Status = "active", Remaining = 199 });
        d.Spools.Add(new Spool { Id = "own", Status = "active", Remaining = 150, LowStock = -1 });
        Assert.Equal(["below", "own"], Materialmanager.Bridge.AppHost.LowSpools(d));
    }

    [Fact]
    public void TheSerialIsSentInCapitals()
    {
        Assert.Equal("0948BB540200427", BambuPrinter.NormalSerial(" 0948bb540200427 "));
    }
}

public class BrandWeightCaseTests
{
    [Fact]
    public void BrandsDifferingOnlyInCaseDoNotBreakSaving()
    {
        var src = new Dictionary<string, double> { ["Bambu Lab"] = 250, ["bambu lab"] = 240 };
        var d = Store.CaseFree(src);
        Assert.Single(d);
        Assert.Equal(240, d["BAMBU LAB"]);
    }
}

public class ScheduleConfirmTests
{
    private static ScheduledPrint Sent() => new() { PrinterId = "p", Path = @"C:\Lib\Halter (v2)#1.gcode.3mf", State = "started", SentAt = "2026-12-22T02:00:00" };

    [Fact]
    public void AStartWithoutTheNoteStillCountsWhenTheJobExists()
    {
        var jobs = new[] { new PrintJob { PrinterId = "p", Name = "Halter (v2)_1.gcode.3mf", StartedAt = "2026-12-22T02:01:00" } };
        Assert.True(PrinterManager.SeenStarted(Sent(), null, jobs));
        // Älterer Druck derselben Datei zählt nicht
        var old = new[] { new PrintJob { PrinterId = "p", FilePath = @"C:\Lib\Halter (v2)#1.gcode.3mf", StartedAt = "2026-12-21T02:01:00" } };
        Assert.False(PrinterManager.SeenStarted(Sent(), null, old));
    }

    [Fact]
    public void ThePrinterReportingTheFileCountsAsStarted()
    {
        var st = new PrinterStatus { Stage = "RUNNING", File = "Halter (v2)_1.gcode.3mf" };
        Assert.True(PrinterManager.SeenStarted(Sent(), st, []));
        Assert.False(PrinterManager.SeenStarted(Sent(), new PrinterStatus { Stage = "IDLE", File = "Halter (v2)_1.gcode.3mf" }, []));
        Assert.False(PrinterManager.SeenStarted(Sent(), new PrinterStatus { Stage = "RUNNING", File = "anderes.gcode.3mf" }, []));
    }

    [Fact]
    public void AnOldFinishOfTheSameFileIsNotTheScheduledStart()
    {
        var st = new PrinterStatus { Id = "p", Stage = "FINISH", File = "Halter (v2)_1.gcode.3mf" };
        var d = new AppData();
        // Kein bekanntes Ende davor: der Plan kann gelaufen und schon fertig sein
        Assert.False(PrinterManager.OldEnd(d, Sent(), st));
        Assert.True(PrinterManager.SeenStarted(Sent(), st, []));
        d.EndsSeen["p"] = PrinterManager.EndKey(st);
        d.LastEndAt["p"] = "2026-12-22T01:00:00";
        Assert.True(PrinterManager.OldEnd(d, Sent(), st));
        Assert.False(PrinterManager.SeenStarted(Sent(), st, [], oldEnd: true));
        // Ende nach dem Senden: das war der Plan
        d.LastEndAt["p"] = "2026-12-22T02:08:00";
        Assert.False(PrinterManager.OldEnd(d, Sent(), st));
        // Läuft er gerade, zählt das alte Ende nicht
        Assert.True(PrinterManager.SeenStarted(Sent(), new PrinterStatus { Id = "p", Stage = "RUNNING", File = st.File }, [], oldEnd: true));
    }

    [Fact]
    public void AJobOfAPrinterThatIsGoneNoLongerProtectsItsRecordings()
    {
        var now = new DateTime(2026, 12, 22, 12, 0, 0);
        Assert.True(Recordings.StillRunning(new PrintJob { StartedAt = "2026-12-01T12:00:00", SeenAt = "2026-12-22T11:55:00" }, now));
        Assert.True(Recordings.StillRunning(new PrintJob { StartedAt = "2026-12-20T12:00:00" }, now));
        Assert.False(Recordings.StillRunning(new PrintJob { StartedAt = "2026-12-01T12:00:00", SeenAt = "2026-12-02T12:00:00" }, now));
        Assert.False(Recordings.StillRunning(new PrintJob { StartedAt = "2026-12-22T11:00:00", Result = "finished" }, now));
    }

    [Fact]
    public void ANewPrintDoesNotKeepTheProgressOfThePreviousOne()
    {
        static System.Text.Json.Nodes.JsonObject J(string s) => (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(s)!;
        const string old = """{"gcode_state":"RUNNING","mc_percent":50,"mc_remaining_time":120,"layer_num":40,"bed_temper":60}""";
        var print = J(old);
        BambuPrinter.ForgetProgress(print, "FAILED", J("""{"gcode_state":"RUNNING"}"""));
        Assert.Equal(["gcode_state", "bed_temper"], print.Select(x => x.Key));
        // Mitgemeldete Werte gelten, und bei einem laufenden Druck bleibt alles
        print = J(old);
        BambuPrinter.ForgetProgress(print, "FINISH", J("""{"gcode_state":"RUNNING","mc_percent":50}"""));
        Assert.True(print.ContainsKey("mc_percent"));
        Assert.False(print.ContainsKey("layer_num"));
        print = J(old);
        BambuPrinter.ForgetProgress(print, "PAUSE", J("""{"gcode_state":"RUNNING"}"""));
        Assert.Equal(5, print.Count);
    }

    [Fact]
    public void ANoteWithoutProjectIsRepairedOnLoading()
    {
        var d = System.Text.Json.JsonSerializer.Deserialize<AppData>("""{"fileNotes":[{"path":"C:\\a.3mf","project":null,"tags":null}]}""", Store.Json)!;
        Store.Repair(d);
        Assert.Equal("", d.FileNotes[0].Project);
        Assert.Empty(d.FileNotes[0].Tags);
    }

    [Fact]
    public void AnOldRecordingFolderThatIsGoneDoesNotKeepEntries()
    {
        var s = new Settings { RecordFolder = @"Q:\gibt-es-nicht\Aufnahmen" };
        Assert.True(PrinterManager.OfflineRecording(@"Q:\gibt-es-nicht\Aufnahmen\a.mp4", s));
        Assert.False(PrinterManager.OfflineRecording(@"Q:\alter-ordner\a.mp4", s));
        // Aufnahmeordner erreichbar, nur ein Unterordner fehlt: die Datei ist weg
        var dir = Directory.CreateTempSubdirectory("mm-rec-").FullName;
        try { Assert.False(PrinterManager.OfflineRecording(Path.Combine(dir, "2026-12", "a.mp4"), new Settings { RecordFolder = dir })); }
        finally { Directory.Delete(dir, true); }
    }
}

public class OpenRound14Tests
{
    [Fact]
    public void RevealOnlyTakesExistingAllowedPathsWithoutQuotes()
    {
        var dir = Directory.CreateTempSubdirectory("mm-rev-").FullName;
        try
        {
            var file = Path.Combine(dir, "teil.3mf");
            File.WriteAllText(file, "x");
            Assert.Equal(file, Materialmanager.Bridge.AppHost.RevealTarget(file, _ => true));
            // Anführungszeichen schöben eigene Schalter in die Befehlszeile des Explorers
            Assert.ThrowsAny<Exception>(() => Materialmanager.Bridge.AppHost.RevealTarget(dir + "\\x\" /root,\"" + file, _ => true));
            Assert.ThrowsAny<Exception>(() => Materialmanager.Bridge.AppHost.RevealTarget(Path.Combine(dir, "fehlt.3mf"), _ => true));
            Assert.ThrowsAny<Exception>(() => Materialmanager.Bridge.AppHost.RevealTarget(file, _ => false));
            Assert.Throws<InvalidOperationException>(() => Library.Reveal("C:\\a\" /root,\"C:\\b.bat"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint GetShortPathNameW(string longPath, System.Text.StringBuilder shortPath, uint size);

    [Fact]
    public void OpenChecksTheLongNameBehindAShortName()
    {
        var dir = Directory.CreateTempSubdirectory("mm-short-").FullName;
        try
        {
            var file = Path.Combine(dir, "programm.appref-ms");
            File.WriteAllText(file, "x");
            var sb = new System.Text.StringBuilder(1024);
            var n = GetShortPathNameW(file, sb, 1024);
            var shortPath = n > 0 ? sb.ToString() : file;
            Assert.Equal(file, Materialmanager.Bridge.AppHost.LongName(shortPath), ignoreCase: true);
            Assert.Throws<InvalidOperationException>(() => Materialmanager.Bridge.AppHost.GuardOpenable(shortPath));
        }
        finally { Directory.Delete(dir, true); }
    }
}

public class ScheduleRound14Tests
{
    [Fact]
    public void AnEndSincePlanningBlocksThePlan()
    {
        var sp = new ScheduledPrint { PrinterId = "p", CreatedAt = "2026-12-21T22:00:00", At = "2026-12-22T06:00:00" };
        var from = PrinterManager.PlateCheckFrom(sp, DateTime.Parse(sp.At));
        Assert.Equal(new DateTime(2026, 12, 21, 22, 0, 0), from);
        // Druck A endet um 01:00, also nach dem Planen und vor der Startzeit: Teil liegt noch auf der Platte
        var jobs = new[] { new PrintJob { PrinterId = "p", EndedAt = "2026-12-22T01:00:00" } };
        Assert.True(PrinterManager.BusyAtStart(jobs, "p", from));
        Assert.False(PrinterManager.BusyAtStart(jobs, "p", DateTime.Parse(sp.At)));
    }

    [Fact]
    public void OnlyARecentlySentPlanIsConfirmedByAStart()
    {
        var now = new DateTime(2026, 12, 22, 9, 0, 0);
        Assert.True(PrinterManager.Confirmable(new ScheduledPrint { PrinterId = "p", State = "failed", SentAt = "2026-12-22T08:00:00" }, "p", now));
        Assert.False(PrinterManager.Confirmable(new ScheduledPrint { PrinterId = "p", State = "failed", SentAt = "2026-12-21T08:00:00" }, "p", now));
        Assert.False(PrinterManager.Confirmable(new ScheduledPrint { PrinterId = "p", State = "failed", SentAt = null }, "p", now));
        Assert.False(PrinterManager.Confirmable(new ScheduledPrint { PrinterId = "q", State = "started", SentAt = "2026-12-22T08:50:00" }, "p", now));
        Assert.False(PrinterManager.Confirmable(new ScheduledPrint { PrinterId = "p", State = "waiting", SentAt = "2026-12-22T08:50:00" }, "p", now));
    }

    [Fact]
    public void AnOfflinePrinterGetsTwoHoursBeforeTheVerdict()
    {
        var sp = new ScheduledPrint { State = "started", SentAt = "2026-12-22T02:00:00" };
        Assert.True(PrinterManager.SentTooLong(sp, new DateTime(2026, 12, 22, 2, 15, 0)));
        Assert.False(PrinterManager.SentTooLong(sp, new DateTime(2026, 12, 22, 2, 15, 0), TimeSpan.FromHours(2)));
        Assert.True(PrinterManager.SentTooLong(sp, new DateTime(2026, 12, 22, 4, 1, 0), TimeSpan.FromHours(2)));
    }

    [Fact]
    public void ElapsedTimeIgnoresTheClockChange()
    {
        // Frühjahr: 01:59 → 03:00 sind in Wien 1 Minute; ohne Sommerzeit-Regel bleibt es bei der reinen Differenz
        var tz = TimeZoneInfo.Local;
        var a = new DateTime(2027, 3, 28, 1, 59, 0);
        var b = new DateTime(2027, 3, 28, 3, 0, 0);
        var expected = tz.IsDaylightSavingTime(b) && !tz.IsDaylightSavingTime(a) ? TimeSpan.FromMinutes(1) : b - a;
        Assert.Equal(expected, PrinterManager.Since(a, b));
    }
}

public class DataRound14Tests
{
    [Fact]
    public void SelfNestingComponentsDoNotHangThePreview()
    {
        var dir = Directory.CreateTempSubdirectory("mm-emit-").FullName;
        try
        {
            var path = Path.Combine(dir, "boese.3mf");
            var comps = string.Concat(Enumerable.Repeat("<component objectid=\"1\"/>", 10));
            var xml = "<?xml version=\"1.0\"?><model xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\"><resources>"
                      + $"<object id=\"1\" type=\"model\"><components>{comps}</components></object></resources>"
                      + "<build><item objectid=\"1\"/></build></model>";
            using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
            using (var w = new StreamWriter(zip.CreateEntry("3D/3dmodel.model").Open()))
                w.Write(xml);
            var run = Task.Run(() => { try { ModelReader.ThreeMfToStl(path); } catch { } });
            Assert.True(run.Wait(TimeSpan.FromSeconds(20)), "Vorschau hängt");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void OnlyFixedDrivesHaveARecycleBin()
    {
        Assert.True(Library.IsNetworkPath(@"\\nas\drucke\teil.3mf"));
        Assert.False(Library.IsNetworkPath(Path.Combine(Path.GetTempPath(), "teil.3mf")));
        var removable = DriveInfo.GetDrives().FirstOrDefault(d => d.DriveType is DriveType.Removable or DriveType.CDRom);
        if (removable != null) Assert.True(Library.IsNetworkPath(Path.Combine(removable.Name, "teil.3mf")));
    }

    [Fact]
    public void RenamingAModelIsNotANewDownload()
    {
        Assert.False(Library.FinishedDownload(@"C:\Downloads\Benchy.3mf"));
        Assert.True(Library.FinishedDownload(@"C:\Downloads\Benchy.3mf.crdownload"));
        Assert.True(Library.FinishedDownload(@"C:\Downloads\Benchy.3mf.part"));
    }
}

public class UiRound14Tests
{
    private static string Web(string rel)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "web", "src"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "web", "src", rel));
    }

    [Fact]
    public void WeightFieldsAcceptDecimals()
    {
        // Das Programm speichert Gramm mit einer Nachkommastelle; step="1" blockiert dann das Speichern
        foreach (var (file, field) in new[] { ("dialogs/SpoolEditor.svelte", "s.remaining"), ("dialogs/SpoolEditor.svelte", "s.spoolWeight"),
                     ("dialogs/SpoolEditor.svelte", "() => s.netWeight, setNet"), ("dialogs/SpoolEditor.svelte", "gross"),
                     ("dialogs/WeighDialog.svelte", "gross"), ("dialogs/WeighDialog.svelte", "tare") })
        {
            var line = Web(file).Split('\n').First(l => l.Contains("type=\"number\"") && l.Contains($"bind:value={{{field}}}"));
            Assert.Contains("step=\"any\"", line);
        }
    }
}

public class FixReview14Tests
{
    [Fact]
    public void RevealSaysUnreachableWhenTheFolderIsMissing()
    {
        var gone = Path.Combine(Path.GetTempPath(), "mm-fehlt-" + Guid.NewGuid().ToString("N"), "teil.3mf");
        var ex = Assert.ThrowsAny<IOException>(() => Materialmanager.Bridge.AppHost.RevealTarget(gone, _ => true));
        Assert.Equal("Der Ordner ist gerade nicht erreichbar.", ex.Message);
    }

}

public class PlateClearedTests
{
    [Fact]
    public void PlateClearedMovesTheCheckForward()
    {
        var at = new DateTime(2026, 12, 23, 2, 0, 0);
        var sp = new ScheduledPrint { CreatedAt = "2026-12-22T18:00:00", At = "2026-12-23T02:00:00" };
        Assert.Equal(new DateTime(2026, 12, 22, 18, 0, 0), PrinterManager.PlateCheckFrom(sp, at));
        // Druck endet 20:00, Platte um 21:00 geräumt: das Ende um 20:00 blockiert nicht mehr
        sp.ClearedAt = "2026-12-22T21:00:00";
        var from = PrinterManager.PlateCheckFrom(sp, at);
        Assert.Equal(new DateTime(2026, 12, 22, 21, 0, 0), from);
        Assert.False(PrinterManager.BusyAtStart([new PrintJob { PrinterId = "p", EndedAt = "2026-12-22T20:00:00" }], "p", from));
        // Bestätigt erst nach der Startzeit (Drucker war bis 03:00 belegt): zählt trotzdem ab dem Klick
        sp.ClearedAt = "2026-12-23T03:30:00";
        Assert.Equal(new DateTime(2026, 12, 23, 3, 30, 0), PrinterManager.PlateCheckFrom(sp, at));
    }
}

public class ProgramRound15Tests
{
    [Fact]
    public void RevealChecksPermissionBeforeTouchingTheDisk()
    {
        // Ein Server, den es nicht gibt: ohne Erlaubnis darf nicht erst nachgesehen werden (sonst „nicht erreichbar“)
        var ex = Assert.ThrowsAny<Exception>(() => Materialmanager.Bridge.AppHost.RevealTarget(@"\\mm-gibt-es-nicht.invalid\s\x.3mf", _ => false));
        Assert.IsType<UnauthorizedAccessException>(ex);
    }

    [Fact]
    public void SaveTextOnlyWritesCsvAndJson()
    {
        Assert.True(Materialmanager.Bridge.AppHost.SaveTextAllowed(@"C:\a\Spulen.csv"));
        Assert.True(Materialmanager.Bridge.AppHost.SaveTextAllowed(@"C:\a\profil.JSON"));
        Assert.False(Materialmanager.Bridge.AppHost.SaveTextAllowed(@"C:\a\Spulen-2026.cmd"));
        Assert.False(Materialmanager.Bridge.AppHost.SaveTextAllowed(@"C:\a\Spulen.csv.bat"));
        Assert.False(Materialmanager.Bridge.AppHost.SaveTextAllowed(@"C:\a\Spulen"));
    }

    [Fact]
    public void FfmpegFromAnOpenFolderNeedsChoose()
    {
        var open = new FfmpegFound(@"C:\ffmpeg\bin\ffmpeg.exe", "?", "system");
        var pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ffmpeg", "bin", "ffmpeg.exe");
        var safe = new FfmpegFound(pf, "7.1", "system");
        Assert.NotNull(Materialmanager.Bridge.AppHost.FfmpegPathProblem(open.Path, [open, safe]));
        Assert.Null(Materialmanager.Bridge.AppHost.FfmpegPathProblem(pf, [open, safe]));
        Assert.NotNull(Materialmanager.Bridge.AppHost.FfmpegPathProblem(@"D:\x\ffmpeg.exe", [open, safe]));
    }
}

public class ScheduleRound15Tests
{
    private static PrinterStatus Status(string stage, string file) => new() { Id = "p", Stage = stage, File = file };

    [Fact]
    public void AFinishOfAnUnknownFileIsAForeignPrint()
    {
        var none = new Dictionary<string, string>();
        // Der zuletzt angelegte zählt, auch wenn sein geschätzter Beginn früher liegt
        var jobs = new List<PrintJob>
        {
            new() { PrinterId = "p", Name = "X.gcode.3mf", StartedAt = "2026-12-22T10:00:00" },
            new() { PrinterId = "p", Name = "Benchy.gcode.3mf", StartedAt = "2026-12-22T09:09:00" },
        };
        Assert.True(PrinterManager.ForeignEnd(jobs, none, Status("FINISH", "Drache")));
        Assert.False(PrinterManager.ForeignEnd(jobs, none, Status("FINISH", "Benchy.gcode")));
        Assert.False(PrinterManager.ForeignEnd(jobs, none, Status("IDLE", "Drache")));
        // Noch nie ein Druck bekannt: kein Eintrag für ein altes Ende
        Assert.False(PrinterManager.ForeignEnd([], none, Status("FAILED", "Drache")));
        // Schon verarbeitet (Eintrag gelöscht): kommt nicht wieder
        var seen = new Dictionary<string, string> { ["p"] = PrinterManager.EndKey(Status("FINISH", "Drache")) };
        Assert.False(PrinterManager.ForeignEnd(jobs, seen, Status("FINISH", "Drache")));
    }

    [Fact]
    public void AnEndNoticedLaterStillBlocksThePlan()
    {
        // Ende um 03:00, bemerkt erst um 08:01; geplant um 08:00:20
        var jobs = new[] { new PrintJob { PrinterId = "p", EndedAt = "2026-12-22T03:00:00", EndSeenAt = "2026-12-22T08:01:00" } };
        Assert.True(PrinterManager.BusyAtStart(jobs, "p", new DateTime(2026, 12, 22, 8, 0, 20)));
        Assert.False(PrinterManager.BusyAtStart(jobs, "p", new DateTime(2026, 12, 22, 8, 2, 0)));
    }
}

public class DataRound15Tests
{
    [Fact]
    public void ManySelfReferencesAtEachLevelFinishQuickly()
    {
        var dir = Directory.CreateTempSubdirectory("mm-emit2-").FullName;
        try
        {
            var path = Path.Combine(dir, "boese.3mf");
            var comps = string.Concat(Enumerable.Repeat("<component objectid=\"1\"/>", 20000));
            var xml = "<?xml version=\"1.0\"?><model xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\"><resources>"
                      + $"<object id=\"1\" type=\"model\"><components>{comps}</components></object></resources>"
                      + "<build><item objectid=\"1\"/></build></model>";
            using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
            using (var w = new StreamWriter(zip.CreateEntry("3D/3dmodel.model").Open()))
                w.Write(xml);
            var run = Task.Run(() => { try { ModelReader.ThreeMfToStl(path); } catch { } });
            Assert.True(run.Wait(TimeSpan.FromSeconds(10)), "Vorschau hängt");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AReadOnlyFileMovesAndALockedOneStaysWithoutACopy()
    {
        var dir = Directory.CreateTempSubdirectory("mm-ctd-").FullName;
        try
        {
            var src = Path.Combine(dir, "teil.3mf");
            File.WriteAllText(src, "x");
            File.SetAttributes(src, FileAttributes.ReadOnly);
            var dst = Path.Combine(dir, "ziel.3mf");
            Library.CopyThenDelete(src, dst);
            Assert.False(File.Exists(src));
            Assert.True(File.Exists(dst));
            File.SetAttributes(dst, FileAttributes.Normal);

            var locked = Path.Combine(dir, "offen.3mf");
            File.WriteAllText(locked, "y");
            var dst2 = Path.Combine(dir, "ziel2.3mf");
            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Throws<IOException>(() => Library.CopyThenDelete(locked, dst2));
            Assert.True(File.Exists(locked));
            Assert.False(File.Exists(dst2));
        }
        finally { foreach (var f in Directory.GetFiles(dir)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(dir, true); }
    }
}

public class UiRound15Tests
{
    private static string Web(string rel)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "web", "src"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "web", "src", rel));
    }

    [Fact]
    public void KValueAndLowStockAcceptAnyValue()
    {
        // Messwerte wie K 0,0215 oder Warnschwelle 75 g: ein fester Schritt blockiert das Speichern
        foreach (var line in Web("dialogs/SpoolEditor.svelte").Split('\n').Where(l => l.Contains("type=\"number\"") && (l.Contains("bind:value={e.k}") || l.Contains("bind:value={s.lowStock}"))))
            Assert.Contains("step=\"any\"", line);
    }

    [Fact]
    public void FileDialogsShowAReadError()
    {
        Assert.Contains("readError", Web("dialogs/BookDialog.svelte"));
        Assert.Contains("readError", Web("dialogs/PrintDialog.svelte"));
    }
}

public class ShoppingTests
{
    private static ShoppingItem Item(string mount = "spool", int qty = 1) => new()
    {
        Brand = "Bambu Lab", Material = "PLA", Variant = "Matte", ColorName = "Charcoal", Colors = ["#2b2b2d"], Mount = mount, Quantity = qty, Price = 15.99,
    };

    [Fact]
    public void TheSameFilamentOpenOnTheListOnlyRaisesTheQuantity()
    {
        var d = new AppData();
        Shopping.SaveIn(d, Item(qty: 2));
        Shopping.SaveIn(d, Item(qty: 1));
        Assert.Single(d.Shopping);
        Assert.Equal(3, d.Shopping[0].Quantity);
        // Als Refill ist es ein anderer Eintrag
        Shopping.SaveIn(d, Item("refill"));
        Assert.Equal(2, d.Shopping.Count);
        // Zweifarbig mit gleicher erster Farbe auch
        var duo = Item();
        duo.Colors = ["#2B2B2D", "#FF0000"];
        Shopping.SaveIn(d, duo);
        Assert.Equal(3, d.Shopping.Count);
    }

    [Fact]
    public void BuyingARefillCreatesSpoolsAndTakesReusableEmptySpools()
    {
        var d = new AppData();
        d.EmptySpools.Add(new EmptySpool { Name = "Pappe", Reusable = false, Count = 5, Weight = 140 });
        d.EmptySpools.Add(new EmptySpool { Name = "Bambu Lab Mehrwegspule", Brand = "Bambu Lab", Reusable = true, Count = 1, Weight = 240 });
        var item = Shopping.SaveIn(d, Item("refill", 2));
        var made = Shopping.BuyIn(d, item.Id, "Regal", true);
        Assert.Equal(2, made.Count);
        Assert.All(made, s => Assert.Equal("refill", s.Mount));
        Assert.Equal(240, made[0].SpoolWeight);
        // Nur eine Mehrwegspule da: die zweite Spule behält ihr eigenes Gewicht, Pappspulen bleiben unberührt
        Assert.Equal(0, d.EmptySpools[1].Count);
        Assert.Equal(5, d.EmptySpools[0].Count);
        Assert.Equal("bought", item.Status);
        Assert.NotEqual(made[0].Number, made[1].Number);
        Assert.Throws<InvalidOperationException>(() => Shopping.BuyIn(d, item.Id, "", true));
    }

    [Fact]
    public void BoughtEntriesDisappearWhenNotKept()
    {
        var d = new AppData();
        d.Settings.ShoppingKeepBought = false;
        var item = Shopping.SaveIn(d, Item());
        Shopping.BuyIn(d, item.Id, "", true);
        Assert.Empty(d.Shopping);
        Assert.Single(d.Spools);
    }

    [Fact]
    public void ShopLinksAreOnlyWeb()
    {
        Assert.Equal("https://eu.store.bambulab.com/", Shopping.SafeUrl("eu.store.bambulab.com"));
        Assert.Equal("", Shopping.SafeUrl("file:///C:/Windows/System32/calc.exe"));
        const string coded = "https://www.awin1.com/cread.php?ued=https%3A%2F%2Fshop.de%2Fx%3Fa%3D1%26b%3D2&q=PLA%2BCF";
        Assert.Equal(coded, Shopping.SafeUrl(coded));
        Assert.Equal("", Shopping.SafeUrl("javascript:alert(1)"));
        Assert.Equal("", Shopping.SafeUrl("ms-settings://x"));
    }

    [Fact]
    public void KeepingAnEmptySpoolCountsItAndArchivesTheSpool()
    {
        var d = new AppData();
        var s = new Spool { Brand = "Bambu Lab", SpoolWeight = 250, Remaining = 0, Status = "empty" };
        d.Spools.Add(s);
        var e = Shopping.KeepEmptyIn(d, s.Id);
        Assert.Equal(1, e.Count);
        Assert.True(e.Reusable);
        Assert.Equal("archived", s.Status);
        var s2 = new Spool { Brand = "Bambu Lab", SpoolWeight = 250, Remaining = 0, Status = "empty" };
        d.Spools.Add(s2);
        Shopping.KeepEmptyIn(d, s2.Id);
        Assert.Single(d.EmptySpools);
        Assert.Equal(2, d.EmptySpools[0].Count);
    }
}

public class ScheduleRound16Tests
{
    [Fact]
    public void AForeignEndCountsOnlyAfterThirtySecondsOfTheSameState()
    {
        var cand = new System.Collections.Concurrent.ConcurrentDictionary<string, (string Key, DateTime At)>();
        var t0 = new DateTime(2026, 12, 22, 7, 5, 0);
        Assert.False(PrinterManager.EndMatured(cand, "pr1", "FINISH|C", t0));
        Assert.False(PrinterManager.EndMatured(cand, "pr1", "FINISH|C", t0.AddSeconds(20)));
        Assert.True(PrinterManager.EndMatured(cand, "pr1", "FINISH|C", t0.AddSeconds(30)));
        // Anderer Stand: von vorn
        Assert.False(PrinterManager.EndMatured(cand, "pr1", "FAILED|C", t0.AddSeconds(40)));
        // Je Drucker getrennt
        Assert.False(PrinterManager.EndMatured(cand, "pr2", "FINISH|C", t0.AddSeconds(40)));
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, false, false)]   // fremdes Ende noch in der Prüfung: nicht auf sein Teil drucken
    [InlineData(true, false, true, false)]   // anderer Start wartet auf Bestätigung am Drucker
    [InlineData(false, false, false, false)]
    public void APlanWaitsWhileAForeignEndOrAnotherStartIsPending(bool ready, bool foreign, bool starting, bool expected) =>
        Assert.Equal(expected, PrinterManager.FreeForPlan(ready, foreign, starting));
}

public class ShoppingRound16Tests
{
    private static ShoppingItem Item(string mount = "spool") => new()
    {
        Brand = "Bambu Lab", Material = "PLA", Variant = "Matte", ColorName = "Charcoal", Colors = ["#2b2b2d"], Mount = mount,
    };

    [Fact]
    public void MergingATwinKeepsNotesPriorityShopAndOrigin()
    {
        var d = new AppData();
        Shopping.SaveIn(d, Item());
        var second = Item();
        second.Notes = "für Projekt X"; second.Priority = "high"; second.Shop = "Amazon"; second.Article = "A1"; second.FromSpoolId = "sp9";
        Shopping.SaveIn(d, second);
        var x = Assert.Single(d.Shopping);
        Assert.Equal(2, x.Quantity);
        Assert.Equal("für Projekt X", x.Notes);
        Assert.Equal("high", x.Priority);
        Assert.Equal("Amazon", x.Shop);
        Assert.Equal("A1", x.Article);
        Assert.Equal("sp9", x.FromSpoolId);
        // Anderer Durchmesser ist ein anderes Filament
        var thick = Item(); thick.Diameter = 2.85;
        Shopping.SaveIn(d, thick);
        Assert.Equal(2, d.Shopping.Count);
    }

    [Fact]
    public void ARestockOnlyCopiesFromTheSameFilamentAndNotTheAmsSlot()
    {
        var d = new AppData();
        var old = new Spool { Brand = "Bambu Lab", Material = "PLA", Location = "AMS", NozzleMin = 190, SpoolWeight = 250 };
        d.Spools.Add(old);
        var item = Item(); item.FromSpoolId = old.Id;
        Shopping.SaveIn(d, item);
        var made = Shopping.BuyIn(d, item.Id, "", false);
        Assert.Equal(190, made[0].NozzleMin);
        Assert.Equal("", made[0].Location);
        // Im Eintrag inzwischen ein anderes Filament gewählt: keine PLA-Werte für PETG
        var other = Item(); other.Material = "PETG"; other.FromSpoolId = old.Id;
        Shopping.SaveIn(d, other);
        var petg = Shopping.BuyIn(d, other.Id, "", false);
        Assert.Null(petg[0].NozzleMin);
    }

    [Fact]
    public void KeepingAnEmptySpoolOnlyCountsOnceFreesTheSlotAndReturnsToItsReusableSpool()
    {
        var d = new AppData();
        var reusable = new EmptySpool { Name = "Bambu Lab Mehrwegspule", Brand = "Bambu Lab", Reusable = true, Count = 1, Weight = 240 };
        d.EmptySpools.Add(reusable);
        var item = Item("refill"); item.Brand = "Elegoo";
        Shopping.SaveIn(d, item);
        var s = Shopping.BuyIn(d, item.Id, "Regal", true)[0];
        Assert.Equal(0, reusable.Count);
        Assert.Equal(reusable.Id, s.EmptyFrom);
        // Ein Refill lehrt nicht das Spulengewicht der Marke
        Assert.False(d.Settings.BrandSpoolWeights.ContainsKey("Elegoo"));
        s.Status = "empty";
        d.SlotLinks.Add(new SlotLink { PrinterId = "pr1", Slot = "ams:0:1", SpoolId = s.Id });
        var e = Shopping.KeepEmptyIn(d, s.Id);
        Assert.Same(reusable, e);
        Assert.Equal(1, reusable.Count);
        Assert.Single(d.EmptySpools);
        Assert.Empty(d.SlotLinks);
        Assert.Equal("archived", s.Status);
        Assert.Throws<InvalidOperationException>(() => Shopping.KeepEmptyIn(d, s.Id));
        Assert.Equal(1, reusable.Count);
    }
}

public class UiRound16Tests
{
    private static string Web(string rel)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "web", "src"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "web", "src", rel));
    }

    [Fact]
    public void EmptyNumberFieldsDoNotCountAsValid()
    {
        // Ein geleertes Zahlenfeld ist null, und null >= 0 ist in JavaScript wahr
        Assert.Contains("Number.isInteger(x.count)", Web("dialogs/EmptySpoolEditor.svelte"));
        Assert.Contains("Number.isInteger(x.quantity)", Web("dialogs/ShoppingEditor.svelte"));
    }

    [Fact]
    public void CartAndKeepButtonsIgnoreADoubleClick()
    {
        var state = Web("lib/state.svelte.ts");
        Assert.Contains("this.once('cart:'", state);
        Assert.Contains("this.once('keep:'", state);
        Assert.DoesNotContain("'emptySpools.keepFrom'", Web("pages/EmptySpools.svelte"));
        Assert.DoesNotContain("'emptySpools.keepFrom'", Web("dialogs/SpoolDrawer.svelte"));
    }

    [Fact]
    public void CsvKeepsSpoolOrRefill()
    {
        Assert.Contains("'Art'", Web("pages/Spools.svelte"));
        Assert.Contains("col(r, 'Art', 'mount')", Web("pages/Settings.svelte"));
    }
}

public class Round16FollowUpTests
{
    private static string Web(string rel)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "web", "src"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "web", "src", rel));
    }

    [Fact]
    public void ASpoolThatIsNoLongerARefillForgetsItsReusableSpool()
    {
        var s = new Spool { Mount = "spool", EmptyFrom = "es1" };
        Inventory.NormalizeSpool(s);
        Assert.Null(s.EmptyFrom);
        var r = new Spool { Mount = "refill", EmptyFrom = "es1" };
        Inventory.NormalizeSpool(r);
        Assert.Equal("es1", r.EmptyFrom);
    }

    [Fact]
    public void DoubleClickGuardsHoldUntilTheNewStateIsLoaded()
    {
        // Die Brücke antwortet in Millisekunden, das Neuladen folgt erst nach store.changed: ohne Warten wäre die Sperre zu früh frei
        var state = Web("lib/state.svelte.ts");
        var once = state[state.IndexOf("private async once(")..];
        Assert.True(once.IndexOf("await this.reload()") is > 0 and var i && i < once.IndexOf("finally"));
        var qty = Web("pages/Shopping.svelte");
        var q = qty[qty.IndexOf("async function qty(")..];
        Assert.True(q.IndexOf("app.reload()") is > 0 and var j && j < q.IndexOf("finally"));
    }
}

public class RecordingRound17Tests
{
    [Theory]
    [InlineData(@"C:\Videos\Materialmanager Aufnahmen\Benchy 2026-12-22 14-05.mp4", true)]
    [InlineData(@"C:\Videos\Materialmanager Aufnahmen\Benchy (H3C) 2026-12-22 14-05 Teil 3 (2).mp4", true)]
    [InlineData(@"C:\Users\x\Dokumente\Steuer.pdf", false)]
    [InlineData(@"C:\Users\x\Videos\Urlaub.mp4", false)]
    [InlineData(null, false)]
    public void OnlyOwnRecordingsAreDeleted(string? path, bool ok) => Assert.Equal(ok, Recordings.Deletable(path));

    [Fact]
    public void HalfTimelapseDownloadsGoAfterAnHour()
    {
        var now = new DateTime(2026, 12, 22, 12, 0, 0);
        Assert.True(Recordings.StalePart("Benchy 2026-12-22 10-00.mp4.j123.part", now.AddHours(-2), now));
        Assert.False(Recordings.StalePart("Benchy 2026-12-22 10-00.mp4.j123.part", now.AddMinutes(-5), now));
        Assert.False(Recordings.StalePart("Benchy.mp4", now.AddDays(-9), now));
        Assert.False(Recordings.StalePart("model.3mf.part", now.AddDays(-9), now));
    }

    [Fact]
    public void EmptyPartsDoNotUseUpThePartLimit()
    {
        // Kamera gerade weg: still später neu, statt Teil um Teil sofort zu verbrauchen
        Assert.Equal(Recordings.AfterFailure.Rearm, Recordings.Next(emptyPart: true, manual: false, jobRunning: true, part: 2));
        Assert.Equal(Recordings.AfterFailure.Rearm, Recordings.Next(true, false, true, 5));
        Assert.Equal(Recordings.AfterFailure.NewPart, Recordings.Next(false, false, true, 2));
        Assert.Equal(Recordings.AfterFailure.End, Recordings.Next(false, false, true, 5));
        Assert.Equal(Recordings.AfterFailure.End, Recordings.Next(true, true, false, 1));
        Assert.Equal(Recordings.AfterFailure.NewPart, Recordings.Next(false, true, false, 1));
        Assert.Equal(Recordings.AfterFailure.End, Recordings.Next(false, false, false, 1));
    }

    [Fact]
    public void StoppedRecordingIsRememberedOnTheJob()
    {
        var j = System.Text.Json.JsonSerializer.Deserialize<PrintJob>(System.Text.Json.JsonSerializer.Serialize(new PrintJob { RecordStopped = true }, Store.Json), Store.Json)!;
        Assert.True(j.RecordStopped);
    }
}

public class FilesRound17Tests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "web", "src"))) dir = dir.Parent;
        return dir!.FullName;
    }
    private static string Web(string rel) => File.ReadAllText(Path.Combine(Root(), "web", "src", rel));

    [Theory]
    [InlineData("Benchy.3mf", true)]
    [InlineData("Halter.gcode.3mf", true)]
    [InlineData("Teil.STL", true)]
    [InlineData("model.zip", false)]
    [InlineData("Anleitung.pdf", false)]
    public void OnlyModelFilesGoIntoTheQueue(string name, bool ok) => Assert.Equal(ok, Materialmanager.Files.Library.Queueable(Path.Combine(Path.GetTempPath(), name)));

    [Fact]
    public void AFolderNeverGoesIntoTheQueue()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "mm-q-" + Guid.NewGuid().ToString("N") + ".3mf"));
        try { Assert.False(Materialmanager.Files.Library.Queueable(dir.FullName)); }
        finally { dir.Delete(); }
    }

    [Fact]
    public void DroppingFromExplorerAlwaysCopies()
    {
        var lib = File.ReadAllText(Path.Combine(Root(), "src", "Materialmanager", "Files", "Library.cs"));
        var import = lib[lib.IndexOf("public List<string> Import(")..];
        import = import[..import.IndexOf("return list;")];
        Assert.Contains("copy: true", import);
        Assert.DoesNotContain("IsAllowed", import);
    }

    [Fact]
    public void SearchViewAndDoubleClicksAreGuarded()
    {
        var files = Web("pages/Files.svelte");
        // Freie Fläche nimmt in Suche und Projekt nichts an (der Ordner dahinter ist nicht zu sehen)
        Assert.Contains("if (!results) return dropOn(e, path)", files);
        Assert.Contains("(e as any)._handled = true", files);
        Assert.Contains("ev.defaultPrevented || app.spoolDrawer", files);
        Assert.Contains("coll && results && !query.trim()", files);
        var dl = Web("pages/Downloads.svelte");
        var q = dl[dl.IndexOf("async function toQueue(")..];
        Assert.True(q.IndexOf("if (taking) return") is > 0 and var i && i < q.IndexOf("downloads.take"));
    }
}

public class PhoneRound17Tests
{
    private static string Src(string rel)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "web", "src"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "src", "Materialmanager", rel));
    }

    [Fact]
    public void HomeNetworkAddressesComeFirst()
    {
        var urls = Materialmanager.Util.WebRemote.OrderUrls([("http://172.20.0.1:8787", false), ("http://192.168.1.20:8787", true), ("http://192.168.56.1:8787", false)]);
        Assert.Equal(["http://192.168.1.20:8787"], urls);
        // Kein Adapter mit Gateway (Netz ohne Router): alle zeigen statt keine
        Assert.Equal(2, Materialmanager.Util.WebRemote.OrderUrls([("http://10.0.0.2:8787", false), ("http://10.0.1.2:8787", false)]).Count);
    }

    [Fact]
    public void ANewPinEndsOldLoginsAndLocks()
    {
        var w = Src("Util/WebRemote.cs");
        Assert.Contains("ClearSessions(); _guard = new LoginGuard();", w);
        var login = w[w.IndexOf("private async Task LoginOne(")..];
        login = login[..login.IndexOf("private object Status(")];
        // PIN frisch gelesen und unter der Sperre von Apply eingetragen
        Assert.Contains("settings = _store.Read(d => d.Settings);", login);
        Assert.True(login.IndexOf("lock (_gate)") is > 0 and var i && i < login.IndexOf("_sessions[HashOf(token)]"));
    }

    [Fact]
    public void CameraPicturesDoNotPileUp()
    {
        Assert.Contains("if(camBusy||document.hidden||!data)return;", Src("Util/WebRemotePage.cs"));
        var w = Src("Util/WebRemote.cs");
        // Die Regel selbst: RestoreAndCommandTests.APictureCountsFromWhenItIsReady
        Assert.Contains("SnapHolds(c, DateTime.UtcNow)) task = c;", w);
    }
}

public class UiRound17Tests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "web", "src"))) dir = dir.Parent;
        return dir!.FullName;
    }
    private static string Web(string rel) => File.ReadAllText(Path.Combine(Root(), "web", "src", rel));

    [Fact]
    public void HiddenWindowEndsTheLiveView()
    {
        Assert.Contains("addEventListener('visibilitychange', onVisibility)", Web("pages/Printers.svelte"));
        var form = File.ReadAllText(Path.Combine(Root(), "src", "Materialmanager", "MainForm.cs"));
        Assert.True(form.IndexOf("StopAllCameras()") is > 0 and var i && i < form.IndexOf("core.Reload()"));
        var hide = form[form.IndexOf("e.Cancel = true;")..];
        Assert.True(hide.IndexOf("StopAllCameras()") < hide.IndexOf("_trayHintShown"));
    }

    [Fact]
    public void NewNozzleHoursOnlyWhenUsed()
    {
        var ed = Web("dialogs/NozzleEditor.svelte");
        Assert.Contains("x.state === 'used' && Number.isFinite(x.hours) ? Math.max(0, x.hours) : 0", ed);
        Assert.Contains("nozzle: x,", ed);
    }

    [Fact]
    public void ForecastSortsStayOnTheCopiedList()
    {
        Assert.Contains("const spare = !forecast.has(s.id) &&", Web("pages/Home.svelte"));
    }
}

public class Round17FollowUpTests
{
    [Fact]
    public void ACameraThatNeverDeliversEndsAfterFiveTries()
    {
        Assert.Equal(Recordings.AfterFailure.Rearm, Recordings.Next(true, false, true, 1, emptyTries: 4));
        Assert.Equal(Recordings.AfterFailure.End, Recordings.Next(true, false, true, 1, emptyTries: 5));
    }

    [Fact]
    public void AFolderPutsItsModelsIntoTheQueue()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "mm-qf-" + Guid.NewGuid().ToString("N")));
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "a.3mf"), "x");
            File.WriteAllText(Path.Combine(dir.FullName, "notes.txt"), "x");
            Directory.CreateDirectory(Path.Combine(dir.FullName, "sub"));
            File.WriteAllText(Path.Combine(dir.FullName, "sub", "b.stl"), "x");
            var got = Materialmanager.Files.Library.QueueFilesOf(dir.FullName).Select(Path.GetFileName).OrderBy(x => x).ToList();
            Assert.Equal(["a.3mf", "b.stl"], got);
            Assert.Empty(Materialmanager.Files.Library.QueueFilesOf(Path.Combine(dir.FullName, "notes.txt")));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void TailscaleStaysInTheList()
    {
        Assert.True(Materialmanager.Util.WebRemote.IsCgnat(System.Net.IPAddress.Parse("100.101.5.7")));
        Assert.False(Materialmanager.Util.WebRemote.IsCgnat(System.Net.IPAddress.Parse("100.200.5.7")));
        var urls = Materialmanager.Util.WebRemote.OrderUrls([("http://100.101.5.7:8787", true), ("http://192.168.1.20:8787", true), ("http://172.20.0.1:8787", false)]);
        Assert.Equal(["http://192.168.1.20:8787", "http://100.101.5.7:8787"], urls);
    }
}

/// <summary>Audit 5ad02f8, Drucker.</summary>
public sealed class PrinterRound18Tests
{
    private static readonly DateTime Now = new(2026, 12, 22, 6, 0, 0);
    private static PrinterStatus S(string stage, string file, string? code = null) => new() { Id = "p", Stage = stage, File = file, PrintErrorCode = code };

    [Theory]
    [InlineData("FINISH", "b.gcode.3mf", "cancelled")]
    [InlineData("FAILED", "b.gcode.3mf", "cancelled")]
    [InlineData("FINISH", "a.gcode.3mf", "finished")]
    [InlineData("FINISH", "a", "finished")]
    [InlineData("FAILED", "a.gcode.3mf", "failed")]
    [InlineData("FINISH", "", "finished")]
    public void TheEndOfAnotherFileIsNotOurResult(string stage, string file, string expected) =>
        Assert.Equal((expected, false), PrinterManager.Plan(true, "a.gcode.3mf", 20, S(stage, file)));

    [Fact]
    public void AnotherFilesFailureLeavesTheRemainingTimeToDecide()
    {
        // Seit 6 Stunden nichts gesehen, 2 Stunden Rest: unser Druck war fertig, bevor der andere scheiterte
        Assert.Equal(("finished", false), PrinterManager.AfterGap("cancelled", "FAILED", 50, new(Now.AddHours(-6), 120), true, Now, otherFile: true));
        // 8 Stunden Rest, nach 7 Stunden schon eine andere Datei: abgebrochen, der Anteil ist von vor 7 Stunden
        Assert.Equal(("cancelled", true), PrinterManager.AfterGap("cancelled", "FINISH", 20, new(Now.AddHours(-7), 480), true, Now, otherFile: true));
        // Eigener Fehlschlag bleibt einer, bei welchem Stand ist offen
        Assert.Equal(("failed", true), PrinterManager.AfterGap("failed", "FAILED", 50, new(Now.AddHours(-6), 120), true, Now));
    }

    [Fact]
    public void ADeletedHistoryEntryStillProtectsThePlate()
    {
        var planned = new DateTime(2026, 12, 22, 15, 0, 0);
        var ends = new Dictionary<string, string> { ["p"] = "2026-12-22T20:00:00" };
        Assert.True(PrinterManager.BusyAtStart([], "p", planned, ends));
        Assert.False(PrinterManager.BusyAtStart([], "q", planned, ends));
        // „Platte ist frei“ um 21:00
        Assert.False(PrinterManager.BusyAtStart([], "p", new DateTime(2026, 12, 22, 21, 0, 0), ends));
    }

    [Fact]
    public void TheUsageListIsFetchedUntilItIsThere()
    {
        var j = new PrintJob();
        Assert.True(PrinterManager.NeedsPrinterFile(j));
        // Vorläufige Werte einer gleichnamigen lokalen Datei reichen nicht
        j.Filaments.Add(new JobFilament { Grams = 10 });
        Assert.True(PrinterManager.NeedsPrinterFile(j));
        j.FileFetched = true;
        Assert.False(PrinterManager.NeedsPrinterFile(j));
        Assert.True(PrinterManager.NeedsPrinterFile(new PrintJob { StartedByApp = true }));
        Assert.False(PrinterManager.NeedsPrinterFile(new PrintJob { StartedByApp = true, Filaments = [new JobFilament { Grams = 5 }] }));
        Assert.True(PrinterManager.FetchDue(0, DateTime.MinValue, Now));
        Assert.False(PrinterManager.FetchDue(1, Now.AddMinutes(-4), Now));
        Assert.True(PrinterManager.FetchDue(1, Now.AddMinutes(-5), Now));
        Assert.False(PrinterManager.FetchDue(5, Now.AddHours(-5), Now));
    }
}

/// <summary>Audit 5ad02f8, Daten und Dateien.</summary>
public sealed class DataRound18Tests
{
    private static ShoppingItem Item(string brand, string mount = "spool") => new() { Brand = brand, Material = "PLA", Mount = mount };

    [Fact]
    public void BuyingUsesAKnownEmptyWeightAndDoesNotLearnAGuess()
    {
        var d = new AppData();
        d.Settings.DefaultSpoolWeight = 200;
        ShoppingItem a = Item("Unbekannt"), b = Item("Polymaker"), c = Item("eSun");
        d.Settings.BrandSpoolWeights["eSun"] = 224;
        d.Shopping.AddRange([a, b, c]);
        Assert.Equal(200, Shopping.BuyIn(d, a.Id, "", true)[0].SpoolWeight);
        Assert.Equal(140, Shopping.BuyIn(d, b.Id, "", true, 140)[0].SpoolWeight);
        Assert.Equal(224, Shopping.BuyIn(d, c.Id, "", true, 999)[0].SpoolWeight);
        Assert.Equal(["eSun"], d.Settings.BrandSpoolWeights.Keys);
    }

    [Fact]
    public void ARefillTemplateDoesNotPassOnTheWeightOfItsReusableSpool()
    {
        var d = new AppData();
        d.Settings.BrandSpoolWeights["Sunlu"] = 165;
        var old = new Spool { Brand = "Sunlu", Material = "PLA", Mount = "refill", SpoolWeight = 250, NozzleMin = 200 };
        d.Spools.Add(old);
        var item = Item("Sunlu"); item.FromSpoolId = old.Id;
        d.Shopping.Add(item);
        var s = Shopping.BuyIn(d, item.Id, "", true)[0];
        Assert.Equal(165, s.SpoolWeight);
        Assert.Equal(200, s.NozzleMin);
    }

    [Fact]
    public void RenamingABrandAlsoRenamesShoppingListAndEmptySpools()
    {
        var d = new AppData();
        d.Spools.Add(new Spool { Brand = "Bambulab" });
        d.Shopping.Add(Item("bambulab"));
        d.EmptySpools.Add(new EmptySpool { Brand = "Bambulab" });
        d.EmptySpools.Add(new EmptySpool { Brand = "Sunlu" });
        Inventory.SaveBrandIn(d, "Bambulab", new BrandInfo { Name = "Bambu Lab" });
        Assert.Equal("Bambu Lab", d.Shopping[0].Brand);
        Assert.Equal(["Bambu Lab", "Sunlu"], d.EmptySpools.Select(e => e.Brand));
    }

    [Fact]
    public void UndoingABookingKeepsALaterWeighing()
    {
        var d = new AppData();
        var s = new Spool { NetWeight = 1000, Remaining = 1000 };
        d.Spools.Add(s);
        Inventory.ConsumeIn(d, s.Id, 100, "print", "", "j1");
        // Gewogen: 1000 g sind da, die Buchung war falsch
        s.Remaining = 1000;
        d.Usage.Add(new UsageEntry { SpoolId = s.Id, Grams = -100, Kind = "weigh" });
        Inventory.DeleteUsageIn(d, d.Usage[0].Id, true);
        Assert.Equal(1000, s.Remaining);
        Assert.Equal(0, Assert.Single(d.Usage).Grams);
        // Buchung nach der Wägung: wird gutgeschrieben wie immer
        Inventory.ConsumeIn(d, s.Id, 50, "manual", "");
        Inventory.DeleteUsageIn(d, d.Usage[1].Id, true);
        Assert.Equal(1000, s.Remaining);
    }

    [Fact]
    public void SeveralSpoolsAtOnceKeepTheEnteredAmount()
    {
        var d = new AppData();
        var s = new Spool { NetWeight = 1000, Remaining = 500, OpenedAt = "2026-12-01", Location = "Regal" };
        d.Spools.Add(s);
        var copies = Inventory.DuplicateIn(d, s.Id, 2, asEntered: true);
        Assert.All(copies, c => { Assert.Equal(500, c.Remaining); Assert.Equal("2026-12-01", c.OpenedAt); Assert.Equal("Regal", c.Location); });
        // „Duplizieren“ bleibt eine neue, volle Spule
        var fresh = Assert.Single(Inventory.DuplicateIn(d, s.Id, 1));
        Assert.Equal(1000, fresh.Remaining);
        Assert.Null(fresh.OpenedAt);
    }

    [Fact]
    public void AClearedDateIsNoDate()
    {
        var s = new Spool { OpenedAt = "", DriedAt = " ", PurchaseDate = "" };
        Inventory.NormalizeSpool(s);
        Assert.Null(s.OpenedAt);
        Assert.Null(s.DriedAt);
        Assert.Null(s.PurchaseDate);
        var d = new AppData();
        d.Spools.Add(s);
        Inventory.ConsumeIn(d, s.Id, 10, "print", "");
        Assert.NotNull(s.OpenedAt);
    }

    [Fact]
    public void ANewFullRefillTakesAnEmptySpoolAndGivesItBack()
    {
        var d = new AppData();
        d.EmptySpools.Add(new EmptySpool { Brand = "Bambu Lab", Reusable = true, Count = 2, Weight = 250 });
        var open = new Spool { Brand = "Sunlu", Mount = "refill", Remaining = 400 };
        Assert.False(Inventory.TakeEmptyFor(d, open));   // sitzt schon auf einer
        Assert.False(Inventory.TakeEmptyFor(d, new Spool()));
        var full = new Spool { Brand = "Sunlu", Mount = "refill", SpoolWeight = 250 };
        Assert.True(Inventory.TakeEmptyFor(d, full));
        d.Spools.Add(full);
        Inventory.DuplicateIn(d, full.Id, 1, asEntered: true);
        Assert.Equal(0, d.EmptySpools[0].Count);
        foreach (var s in d.Spools.ToList()) Shopping.KeepEmptyIn(d, s.Id);
        Assert.Equal(2, Assert.Single(d.EmptySpools).Count);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void EveryMetadataEntryOfA3mfIsRead(int count)
    {
        var f = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".3mf");
        try
        {
            string[] all = ["Application", "Copyright", "Designer", "Title", "License"];
            using (var zip = System.IO.Compression.ZipFile.Open(f, System.IO.Compression.ZipArchiveMode.Create))
            using (var w = new StreamWriter(zip.CreateEntry("3D/3dmodel.model").Open()))
                w.Write("<?xml version=\"1.0\"?><model xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\">\n"
                    + string.Join("\n", all.Take(count).Select(n => $"<metadata name=\"{n}\">{n}-Wert</metadata>"))
                    + "<resources><metadata name=\"Title\">falsch</metadata></resources><build/></model>");
            var info = Materialmanager.Files.ModelReader.Read(f);
            Assert.Equal("Title-Wert", info.Title);
            Assert.Equal("Designer-Wert", info.Designer);
            Assert.Equal("Application-Wert", info.Application);
        }
        finally { File.Delete(f); }
    }
}

/// <summary>Audit 5ad02f8, Programm.</summary>
public sealed class ProgramRound18Tests
{
    [Fact]
    public void AOneTimeNoticeWaitsForTheEndOfTheQuietHours()
    {
        var once = new Materialmanager.Util.NoticeOnce();
        once.Seed(["alt"]);
        // Nachts: Windows schweigt, das Handy (dort gilt die Ruhezeit nicht) meldet einmal
        var (show, push) = once.Take(["alt", "neu"], quiet: true, pushQuiet: false);
        Assert.Empty(show);
        Assert.Equal(["neu"], push);
        (show, push) = once.Take(["alt", "neu"], quiet: true, pushQuiet: false);
        Assert.Empty(show);
        Assert.Empty(push);
        // Danach kommt der Hinweis von Windows nach, aufs Handy nicht noch einmal
        (show, push) = once.Take(["alt", "neu"], quiet: false, pushQuiet: false);
        Assert.Equal(["neu"], show);
        Assert.Empty(push);
        Assert.Empty(once.Take(["alt", "neu"], false, false).Show);
        // Aufgefüllt und wieder knapp: neue Meldung
        once.Take(["alt"], false, false);
        Assert.Equal(["neu"], once.Take(["alt", "neu"], false, false).Show);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("\"C:\\Neu\\M.exe\" --autostart", null)]
    [InlineData("\"C:\\Andere\\M.exe\" --autostart", null)]          // gibt es noch: bleibt
    [InlineData("\"C:\\Alt Weg\\M.exe\" --autostart", "\"C:\\Neu\\M.exe\" --autostart")]
    [InlineData("C:\\Alt Weg\\M.exe --autostart", "\"C:\\Neu\\M.exe\" --autostart")]
    public void AutostartFollowsAMovedExe(string? entry, string? expected) =>
        Assert.Equal(expected, Materialmanager.Util.Autostart.FixedEntry(entry, @"C:\Neu\M.exe", p => p is @"C:\Neu\M.exe" or @"C:\Andere\M.exe"));
}

/// <summary>Nachprüfung zu Audit 5ad02f8.</summary>
public sealed class FollowUpRound18Tests
{
    [Fact]
    public void BookingAgainAfterAWeighingLeavesTheWeighedAmount()
    {
        var d = new AppData();
        var s = new Spool { NetWeight = 1000, Remaining = 1000 };
        d.Spools.Add(s);
        var job = new PrintJob { Name = "a", Result = "finished", EndedAt = "2026-12-22T10:00:00" };
        d.Jobs.Add(job);
        PrinterManager.BookIn(d, job.Id, [new JobFilament { SpoolId = s.Id, Grams = 100 }]);
        d.Usage[0].At = "2026-12-22T10:01:00";
        s.Remaining = 880;
        d.Usage.Add(new UsageEntry { SpoolId = s.Id, At = "2026-12-22T11:00:00", Grams = 20, Kind = "weigh" });
        Inventory.DeleteUsageIn(d, d.Usage[0].Id, true);
        Assert.False(job.Booked);
        PrinterManager.BookIn(d, job.Id, [new JobFilament { SpoolId = s.Id, Grams = 90 }]);
        Assert.Equal(880, s.Remaining);
        Assert.Equal(DateTime.Now.ToString("yyyy-MM-dd"), s.OpenedAt![..10]);
        Assert.Equal([("print", 90.0), ("weigh", 30.0)], d.Usage.Select(u => (u.Kind, u.Grams)));
        // Vor dem Druck gewogen: wird abgezogen wie immer
        var next = new PrintJob { Name = "b", Result = "finished", EndedAt = "2026-12-22T12:00:00" };
        d.Jobs.Add(next);
        PrinterManager.BookIn(d, next.Id, [new JobFilament { SpoolId = s.Id, Grams = 80 }]);
        Assert.Equal(800, s.Remaining);
    }

    [Fact]
    public void EachRefillGetsTheWeightOfTheSpoolItSitsOn()
    {
        var d = new AppData();
        d.EmptySpools.Add(new EmptySpool { Brand = "Sunlu", Reusable = true, Count = 1, Weight = 165 });
        d.EmptySpools.Add(new EmptySpool { Brand = "Bambu Lab", Reusable = true, Count = 5, Weight = 250 });
        var s = new Spool { Brand = "Sunlu", Mount = "refill", SpoolWeight = 165 };
        Assert.True(Inventory.TakeEmptyFor(d, s));
        d.Spools.Add(s);
        Inventory.DuplicateIn(d, s.Id, 2, asEntered: true);
        Assert.Equal([165, 250, 250], d.Spools.Select(x => x.SpoolWeight));
    }

    [Fact]
    public void KeepingAnEmptySpoolGivesTheReusableSpoolBackOnlyOnce()
    {
        var d = new AppData();
        d.EmptySpools.Add(new EmptySpool { Brand = "Bambu Lab", Reusable = true, Count = 1, Weight = 250 });
        // Selbst eingetragenes Leergewicht bleibt
        var s = new Spool { Brand = "Sunlu", Mount = "refill", SpoolWeight = 230 };
        Assert.True(Inventory.TakeEmptyFor(d, s));
        Assert.Equal(230, s.SpoolWeight);
        d.Spools.Add(s);
        Shopping.KeepEmptyIn(d, s.Id);
        Assert.Equal(1, d.EmptySpools[0].Count);
        Assert.Null(s.EmptyFrom);
    }

    [Fact]
    public void ReusableSpoolsAreCountedOnCopyDeleteAndReturn()
    {
        var d = new AppData();
        d.EmptySpools.Add(new EmptySpool { Brand = "Bambu Lab", Reusable = true, Count = 3, Weight = 250 });
        var s = new Spool { Brand = "Sunlu", Mount = "refill", SpoolWeight = 165 };
        Assert.True(Inventory.TakeEmptyFor(d, s));
        d.Spools.Add(s);
        // Duplizieren nimmt eine weitere, mit deren Gewicht
        var copy = Assert.Single(Inventory.DuplicateIn(d, s.Id, 1));
        Assert.Equal((1, 250), (d.EmptySpools[0].Count, copy.SpoolWeight));
        // Irrtümlich angelegt und gelöscht: wieder da; eine angebrochene nicht
        Inventory.DeleteIn(d, [copy.Id]);
        Assert.Equal(2, d.EmptySpools[0].Count);
        // Aufheben, zurück in den Bestand (sie ist immer noch leer), wieder aufheben: zählt einmal
        s.Remaining = 0;
        Shopping.KeepEmptyIn(d, s.Id);
        Assert.Equal(3, d.EmptySpools[0].Count);
        Inventory.SetStatusIn(d, [s.Id], "active");
        Assert.Equal((3, "empty"), (d.EmptySpools[0].Count, s.Status));
        Shopping.KeepEmptyIn(d, s.Id);
        Assert.Equal(3, d.EmptySpools[0].Count);
        Inventory.DeleteIn(d, [s.Id]);
        Assert.Equal(3, d.EmptySpools[0].Count);
    }

    [Fact]
    public void TheDefaultSpoolWeightIsNotLearnedForABrand()
    {
        var d = new AppData();
        Inventory.AddNewIn(d, new Spool { Brand = "Sunlu", SpoolWeight = d.Settings.DefaultSpoolWeight });
        Assert.Empty(d.Settings.BrandSpoolWeights);
        Inventory.AddNewIn(d, new Spool { Brand = "Sunlu", SpoolWeight = 165 });
        Assert.Equal(165, d.Settings.BrandSpoolWeights["Sunlu"]);
        // Von Hand eingetippt zählt auch der Standardwert
        Inventory.AddNewIn(d, new Spool { Brand = "eSun", SpoolWeight = d.Settings.DefaultSpoolWeight }, weightTyped: true);
        Assert.Equal(d.Settings.DefaultSpoolWeight, d.Settings.BrandSpoolWeights["eSun"]);
    }

    [Fact]
    public void ADiscardedUpdateIsNotAnnouncedAgain()
    {
        var once = new Materialmanager.Util.NoticeOnce();
        List<string> Show(string state) => once.Take(Materialmanager.Bridge.AppHost.UpdateKeys("1.0.1", state), false, false).Show;
        Assert.Single(Show("available"));
        Assert.Equal(["1.0.1ready"], Show("ready"));
        Assert.Empty(Show("available"));

        // Nach einem Neustart auch nicht, erst bei der nächsten Version
        var next = new Materialmanager.Util.NoticeOnce();
        next.Restore(once.Done().Shown, once.Done().Pushed);
        var again = next.Take(Materialmanager.Bridge.AppHost.UpdateKeys("1.0.1", "available"), false, false);
        Assert.Empty(again.Show);
        Assert.Empty(again.Push);
        // War es schon bereit und wird nach dem Neustart erneut geladen: erst „da“, dann „bereit“, beides schon gemeldet
        var third = new Materialmanager.Util.NoticeOnce();
        third.Restore(["1.0.1available", "1.0.1ready"], []);
        foreach (var state in new[] { "available", "ready" })
            Assert.Empty(third.Take(Materialmanager.Bridge.AppHost.UpdateKeys("1.0.1", state, third.Done().Shown), false, false).Show);
        Assert.Single(next.Take(Materialmanager.Bridge.AppHost.UpdateKeys("1.0.2", "available"), false, false).Push);
    }

    [Fact]
    public void AnUnreachableFolderIsNotADeletedFile()
    {
        var dir = Directory.CreateTempSubdirectory("mm-da-").FullName;
        try
        {
            Assert.True(Materialmanager.Files.Library.StillThere(dir));
            Assert.False(Materialmanager.Files.Library.StillThere(Path.Combine(dir, "weg.3mf")));
            Assert.Throws<IOException>(() => Materialmanager.Files.Library.StillThere(Path.Combine(dir, "nas", "teil.3mf")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AFolderWithAReadOnlyFileIsDeletedCompletely()
    {
        var dir = Directory.CreateTempSubdirectory("mm-weg-").FullName;
        var sub = Directory.CreateDirectory(Path.Combine(dir, "unter"));
        File.WriteAllText(Path.Combine(dir, "a.stl"), "x");
        File.WriteAllText(Path.Combine(sub.FullName, "b.stl"), "x");
        File.SetAttributes(Path.Combine(sub.FullName, "b.stl"), FileAttributes.ReadOnly);
        sub.Attributes |= FileAttributes.ReadOnly;
        Materialmanager.Files.Library.DeleteTree(dir);
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void TablesSavedByExcelKeepTheirUmlauts()
    {
        var file = Path.GetTempFileName();
        try
        {
            string Read(byte[] bytes) { File.WriteAllBytes(file, bytes); return Materialmanager.Bridge.AppHost.ReadText(file); }
            Assert.Equal("Weiß;Düse", Read([0x57, 0x65, 0x69, 0xDF, 0x3B, 0x44, 0xFC, 0x73, 0x65]));   // Windows-1252
            Assert.Equal("Weiß;Düse", Read(System.Text.Encoding.UTF8.GetBytes("Weiß;Düse")));
            Assert.Equal("Weiß;Düse", Read([.. System.Text.Encoding.UTF8.Preamble, .. System.Text.Encoding.UTF8.GetBytes("Weiß;Düse")]));
            Assert.Equal("", Read([]));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void AFailedFolderCopyLeavesNothingBehind()
    {
        var dir = Directory.CreateTempSubdirectory("mm-kopie-").FullName;
        try
        {
            var src = Directory.CreateDirectory(Path.Combine(dir, "a")).FullName;
            File.WriteAllText(Path.Combine(src, "1.stl"), "x");
            File.WriteAllText(Path.Combine(src, "2.stl"), "x");
            File.SetAttributes(Path.Combine(src, "1.stl"), FileAttributes.ReadOnly);
            using (File.Open(Path.Combine(src, "2.stl"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsAny<IOException>(() => Materialmanager.Files.Library.CopyWhole(src, Path.Combine(dir, "b")));
            Assert.False(Directory.Exists(Path.Combine(dir, "b")));
            Materialmanager.Files.Library.CopyWhole(src, Path.Combine(dir, "b"));
            Assert.Equal(2, Directory.GetFiles(Path.Combine(dir, "b")).Length);
        }
        finally
        {
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void AMissingFolderDoesNotStopTheOtherFiles()
    {
        var f = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".3mf");
        File.WriteAllText(f, "x");
        try { Assert.Equal([f], Materialmanager.Files.Library.QueueFilesOf([Path.Combine(Path.GetTempPath(), "gibt-es-nicht"), f, f])); }
        finally { File.Delete(f); }
    }

    [Fact]
    public void AlmostFinishedBeforeAnotherFileCountsAsFinished()
    {
        var other = new PrinterStatus { Id = "p", Stage = "FINISH", File = "b" };
        Assert.Equal("finished", PrinterManager.Plan(true, "a", 99, other).FinishAs);
        Assert.Equal("cancelled", PrinterManager.Plan(true, "a", 60, other).FinishAs);
        var running = new PrinterStatus { Id = "p", Stage = "RUNNING", File = "b" };
        Assert.Equal(("finished", true), PrinterManager.Plan(true, "a", 99, running));
        Assert.Equal(("cancelled", true), PrinterManager.Plan(true, "a", 60, running));
    }

    [Fact]
    public void AHeldBackLowSpoolIsReportedAfterARestart()
    {
        var once = new Materialmanager.Util.NoticeOnce();
        once.Seed(["alt"]);
        once.Take(["alt", "neu"], quiet: true, pushQuiet: false);
        var held = once.Held(["alt", "neu"]);
        Assert.Equal(["neu"], held.Show);
        Assert.Empty(held.Push);
        var restarted = new Materialmanager.Util.NoticeOnce();
        restarted.Seed(["alt", "neu"], held.Show, held.Push);
        var (show, push) = restarted.Take(["alt", "neu"], false, false);
        Assert.Equal(["neu"], show);
        Assert.Empty(push);
    }

    [Fact]
    public void MaintenancePushedAtNightIsNotPushedAgainInTheMorning()
    {
        var d = new AppData();
        d.Maintenance.Add(new MaintTask { Name = "Schmieren", EveryDays = 1, DoneAt = "2020-01-01T00:00:00" });
        Assert.Equal((0, 1), Counts(true, false));
        Assert.Equal((0, 0), Counts(true, false));
        Assert.Equal((1, 0), Counts(false, false));
        Assert.Equal((0, 0), Counts(false, false));
        // Ruhezeit auch am Handy: beides kommt danach
        d.Maintenance[0].Notified = false;
        Assert.Equal((0, 0), Counts(true, true));
        Assert.Equal((1, 1), Counts(false, false));

        (int, int) Counts(bool quiet, bool pushQuiet)
        {
            var (show, push) = Materialmanager.Bridge.AppHost.TakeMaintenance(d, quiet, pushQuiet);
            return (show.Count, push.Count);
        }
    }
}
