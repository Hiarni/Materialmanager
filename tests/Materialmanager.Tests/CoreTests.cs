using System.IO.Compression;
using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Printer;
using Materialmanager.Util;
using Xunit;

namespace Materialmanager.Tests;

public sealed class ModelReaderTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"mm-test-{Guid.NewGuid():N}.gcode.3mf");

    public ModelReaderTests()
    {
        // Aufbau wie eine von Bambu Studio geslicte Datei: zwei Filamente auf Platte 1
        using var zip = ZipFile.Open(_file, ZipArchiveMode.Create);
        Write(zip, "3D/3dmodel.model",
            """<?xml version="1.0" encoding="UTF-8"?><model xmlns="http://schemas.microsoft.com/3dmanufacturing/core/2015/02"><metadata name="Title">Testwuerfel</metadata><resources/></model>""");
        Write(zip, "Metadata/slice_info.config",
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <config><plate>
              <metadata key="index" value="1"/><metadata key="printer_model_id" value="H3C"/>
              <metadata key="prediction" value="2580"/><metadata key="weight" value="25.5"/>
              <filament id="1" type="PLA" color="#F2A33A" used_m="7.0" used_g="21.37"/>
              <filament id="3" type="PETG" color="#000000" used_m="1.4" used_g="4.13"/>
            </plate></config>
            """);
        Write(zip, "Metadata/project_settings.config", """{"filament_colour":["#F2A33A","#FFFFFF","#000000"],"filament_type":["PLA","PLA","PETG"]}""");
    }

    private static void Write(ZipArchive zip, string name, string text)
    {
        using var w = new StreamWriter(zip.CreateEntry(name).Open());
        w.Write(text);
    }

    [Fact]
    public void ReadsTimeAndGramsPerFilament()
    {
        var info = ModelReader.Read(_file);
        Assert.Null(info.Error);
        Assert.True(info.Sliced);
        Assert.Equal(2580, info.PrintSec);
        Assert.Equal("H3C", info.PrinterModel);
        var plate = Assert.Single(info.Plates);
        Assert.Equal([21.37, 4.13], plate.Filaments.Select(f => f.Grams));
        Assert.Equal([1, 3], plate.Filaments.Select(f => f.Id));
    }

    [Fact]
    public void BrokenNumbersAreIgnoredAndTheResultCanBeSaved()
    {
        // „nan“ aus einem kaputten Export: als JSON nicht speicherbar, darf nie ins Ergebnis
        var f = Path.Combine(Path.GetTempPath(), $"mm-nan-{Guid.NewGuid():N}.gcode.3mf");
        try
        {
            using (var zip = ZipFile.Open(f, ZipArchiveMode.Create))
                Write(zip, "Metadata/slice_info.config", """<config><plate><metadata key="index" value="1"/><metadata key="prediction" value="nan"/><metadata key="weight" value="Infinity"/><filament id="1" type="PLA" color="#000000" used_m="1" used_g="NaN"/></plate></config>""");
            var info = ModelReader.Read(f);
            var json = System.Text.Json.JsonSerializer.Serialize(info, Store.Json);
            Assert.DoesNotContain("NaN", json);
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void MovingAFileTakesScheduledPrintsAlong()
    {
        var d = new AppData();
        d.Scheduled.Add(new ScheduledPrint { Path = @"C:\Warteschlange\Halter.3mf" });
        Library.MovePaths(d, @"C:\Warteschlange\Halter.3mf", @"C:\Warteschlange\Halter v2.3mf");
        Assert.Equal(@"C:\Warteschlange\Halter v2.3mf", d.Scheduled[0].Path);
    }

    [Fact]
    public void SummaryKeepsFilamentsPerPlate()
    {
        // Die Warteschlange prüft den Bestand anhand der Kurzfassung; ohne Gramm je Platte bleibt die Prüfung leer.
        var summary = Library.Summary(ModelReader.Read(_file));
        Assert.Equal(25.5, summary.Plates[0].Filaments.Sum(f => f.Grams), 2);
    }

    public void Dispose()
    {
        try { File.Delete(_file); } catch { }
    }
}

public sealed class BookingTests
{
    private static AppData Data(out Spool a, out Spool b)
    {
        a = new Spool { Material = "PLA", NetWeight = 1000, Remaining = 500 };
        b = new Spool { Material = "PETG", NetWeight = 1000, Remaining = 10 };
        var d = new AppData();
        d.Spools.AddRange([a, b]);
        return d;
    }

    [Fact]
    public void ConsumeStopsAtZeroAndRecordsRealAmount()
    {
        var d = Data(out _, out var b);
        Inventory.ConsumeIn(d, b.Id, 25, "print", "Test");
        Assert.Equal(0, b.Remaining);
        Assert.Equal("empty", b.Status);
        Assert.Equal(10, Assert.Single(d.Usage).Grams);
    }

    [Fact]
    public void BookingIsAllOrNothing()
    {
        var d = Data(out var a, out _);
        var job = new PrintJob { Name = "Zwei Farben", Result = "finished" };
        d.Jobs.Add(job);
        var filaments = new List<JobFilament>
        {
            new() { SpoolId = a.Id, Grams = 40 },
            new() { SpoolId = "gelöscht", Grams = 5 },
        };

        Assert.Throws<InvalidOperationException>(() => PrinterManager.BookIn(d, job.Id, filaments));
        Assert.Equal(500, a.Remaining);
        Assert.Empty(d.Usage);
        Assert.False(job.Booked);
    }

    [Fact]
    public void BookingTwiceIsRefused()
    {
        var d = Data(out var a, out _);
        var job = new PrintJob { Name = "Einmal", Result = "finished" };
        d.Jobs.Add(job);
        var filaments = new List<JobFilament> { new() { SpoolId = a.Id, Grams = 40 } };

        PrinterManager.BookIn(d, job.Id, filaments);
        Assert.Throws<InvalidOperationException>(() => PrinterManager.BookIn(d, job.Id, filaments));
        Assert.Equal(460, a.Remaining);
    }
}

public sealed class MovePathTests
{
    [Fact]
    public void DeletingAFolderDropsTheNotesInside()
    {
        var d = new AppData();
        d.FileNotes.Add(new FileNote { Path = @"C:\Druck\CNC\Fräse.3mf" });
        d.FileNotes.Add(new FileNote { Path = @"C:\Druck\CNC\Teile\Halter.stl" });
        d.FileNotes.Add(new FileNote { Path = @"C:\Druck\CNC2\Anders.3mf" });
        d.FileNotes.Add(new FileNote { Path = @"C:\Druck\cnc" });

        Library.DropPaths(d, @"C:\Druck\CNC\");

        Assert.Equal([@"C:\Druck\CNC2\Anders.3mf"], d.FileNotes.Select(n => n.Path));
    }

    [Fact]
    public void DeletedFilesLeaveTheQueueOrder()
    {
        var d = new AppData();
        d.Settings.QueueOrder.AddRange([@"C:\W\a.3mf", @"C:\W\b.3mf", @"C:\W\Teile\c.3mf"]);
        Library.DropPaths(d, @"C:\W\A.3mf");
        Library.DropPaths(d, @"C:\W\Teile");
        Assert.Equal([@"C:\W\b.3mf"], d.Settings.QueueOrder);
    }

    [Fact]
    public void MovedRecordingsAndTimelapsesStayReachable()
    {
        var d = new AppData();
        d.Videos.Add(new VideoFile { Path = @"C:\Druck\Video\a.mp4" });
        d.Jobs.Add(new PrintJob { Timelapse = @"C:\Druck\Video\t.mp4" });
        Library.MovePaths(d, @"C:\Druck\Video", @"D:\Filme");
        Library.MovePaths(d, @"D:\Filme\t.mp4", @"D:\Filme\neu.mp4");
        Assert.Equal(@"D:\Filme\a.mp4", d.Videos[0].Path);
        Assert.Equal(@"D:\Filme\neu.mp4", d.Jobs[0].Timelapse);
    }

    [Theory]
    [InlineData("Deko usw.", "Deko usw")]
    [InlineData("  a. . ", "a")]
    [InlineData("v1.2.3mf", "v1.2.3mf")]
    [InlineData("...", "")]
    public void NamesEndLikeWindowsWritesThem(string typed, string name) => Assert.Equal(name, Library.CleanName(typed));

    [Fact]
    public void OneFileUnderTwoPathsIsNoCopy()
    {
        var dir = Directory.CreateTempSubdirectory("mm-same").FullName;
        try
        {
            var real = Directory.CreateDirectory(Path.Combine(dir, "real")).FullName;
            var a = Path.Combine(real, "a.3mf");
            File.WriteAllText(a, "x");
            File.WriteAllText(Path.Combine(dir, "b.3mf"), "x");
            var junction = Path.Combine(dir, "link");
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{real}\"") { CreateNoWindow = true, RedirectStandardOutput = true })!) p.WaitForExit();
            Assert.True(Library.SameFile(a, Path.Combine(junction, "a.3mf")));
            Assert.False(Library.SameFile(a, Path.Combine(dir, "b.3mf")));
            Assert.False(Library.SameFile(a, Path.Combine(dir, "fehlt.3mf")));
            Directory.Delete(junction);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void FolderMoveTakesNotesJobsAndQueueAlong()
    {
        var d = new AppData();
        d.FileNotes.Add(new FileNote { Path = @"C:\Druck\CNC\Fräse.3mf" });
        d.FileNotes.Add(new FileNote { Path = @"C:\Druck\CNC2\Anders.3mf" });
        d.Jobs.Add(new PrintJob { FilePath = @"C:\Druck\CNC\Teil\Halter.3mf" });
        d.Settings.QueueOrder.Add(@"C:\Druck\CNC\Fräse.3mf");

        Library.MovePaths(d, @"C:\Druck\CNC", @"D:\Archiv\CNC");

        Assert.Equal(@"D:\Archiv\CNC\Fräse.3mf", d.FileNotes[0].Path);
        Assert.Equal(@"C:\Druck\CNC2\Anders.3mf", d.FileNotes[1].Path);
        Assert.Equal(@"D:\Archiv\CNC\Teil\Halter.3mf", d.Jobs[0].FilePath);
        Assert.Equal(@"D:\Archiv\CNC\Fräse.3mf", d.Settings.QueueOrder[0]);
    }

    [Fact]
    public void FileMoveChangesOnlyThatFile()
    {
        var d = new AppData();
        d.FileNotes.Add(new FileNote { Path = @"C:\Druck\a.3mf" });
        d.FileNotes.Add(new FileNote { Path = @"C:\Druck\a.3mf.bak" });

        Library.MovePaths(d, @"C:\Druck\a.3mf", @"C:\Druck\b.3mf");

        Assert.Equal(@"C:\Druck\b.3mf", d.FileNotes[0].Path);
        Assert.Equal(@"C:\Druck\a.3mf.bak", d.FileNotes[1].Path);
    }

    [Fact]
    public void RenameOnlyInCaseKeepsTheNote()
    {
        var d = new AppData();
        d.FileNotes.Add(new FileNote { Path = @"C:\Druck\Benchy.3mf", Printed = 3 });
        Library.MovePaths(d, @"C:\Druck\benchy.3mf", @"C:\Druck\Benchy.3mf");
        Library.MovePaths(d, @"C:\Druck\Benchy.3mf", @"C:\Druck\Benchy.3mf");
        Assert.Equal(3, Assert.Single(d.FileNotes).Printed);
    }

    [Fact]
    public void MoveOntoAPathWithAnOldNoteLeavesOneNote()
    {
        // Archivierte Datei außerhalb gelöscht, Notiz blieb; eine neue gleichnamige landet am selben Pfad
        var d = new AppData();
        d.FileNotes.Add(new FileNote { Path = @"C:\Archiv\2026-12\Halter.3mf", Printed = 1 });
        d.FileNotes.Add(new FileNote { Path = @"C:\Warteschlange\Halter.3mf", Printed = 2 });

        Library.MovePaths(d, @"C:\Warteschlange\Halter.3mf", @"C:\Archiv\2026-12\Halter.3mf");

        var n = Assert.Single(d.FileNotes);
        Assert.Equal(2, n.Printed);
    }
}

public sealed class FileSafetyTests
{
    [Fact]
    public void AFileHeldByAnotherProgramIsATransientError()
    {
        var f = Path.Combine(Path.GetTempPath(), $"mm-lock-{Guid.NewGuid():N}.gcode.3mf");
        File.WriteAllBytes(f, [1, 2, 3]);
        try
        {
            using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var info = ModelReader.Read(f);
                Assert.NotNull(info.Error);
                Assert.True(info.Transient);   // wird nicht gemerkt, beim nächsten Öffnen neu gelesen
            }
            var broken = ModelReader.Read(f);
            Assert.NotNull(broken.Error);
            Assert.False(broken.Transient);    // kaputte Datei bleibt ein echter Fehler
        }
        finally { File.Delete(f); }
    }

    [Theory]
    [InlineData(@"C:\Bibliothek\a", @"C:\Warteschlange\a", true)]
    [InlineData(@"\\nas\drucke\a", @"C:\Warteschlange\a", false)]
    [InlineData(@"\\nas\drucke\a", @"\\nas\drucke\b", true)]
    [InlineData(@"\\nas\drucke\a", @"\\nas\archiv\a", false)]
    public void FoldersAreMovedDirectlyOnlyOnTheSameVolume(string a, string b, bool same) => Assert.Equal(same, Library.SameVolume(a, b));

    [Fact]
    public void SharesHaveNoRecycleBin()
    {
        Assert.True(Library.IsNetworkPath(@"\\nas\drucke\teil.3mf"));
        Assert.False(Library.IsNetworkPath(Path.Combine(Path.GetTempPath(), "teil.3mf")));
    }

    [Theory]
    [InlineData("{}", false)]
    [InlineData("[]", false)]
    [InlineData("""{"name":"PLA Basic","type":"filament","nozzle_temperature":["220"]}""", false)]
    [InlineData("kein json", false)]
    [InlineData("""{"settings":{},"spools":[]}""", true)]
    [InlineData("""{"Settings":{},"Spools":[]}""", false)]   // würde zu leeren Daten eingelesen
    [InlineData("""{"printers":[]}""", false)]
    [InlineData("""{"settings":null,"spools":[]}""", false)]
    [InlineData("{\"settings\": {}, \"spools\": [], // Hand-Notiz\n}", true)]
    public void OnlyRealBackupsCanBeImported(string json, bool ok) => Assert.Equal(ok, Store.LooksLikeBackup(json));
}

public sealed class SpoolEditorTests
{
    private static Spool Spool(string location, string status = "active") => new() { Id = "s1", Location = location, Status = status };

    [Fact]
    public void ChangesByTheAppWhileTheEditorIsOpenAreKept()
    {
        var opened = Spool("Regal");
        var existing = Spool("AMS", "empty");
        existing.OpenedAt = "2026-12-22";
        existing.Pa.Add(new PaEntry { PrinterId = "p1", Nozzle = "0.4", K = 0.021 });
        var input = Spool("Regal");
        input.Notes = "neue Notiz";

        Inventory.KeepAppChanges(input, opened, existing);

        Assert.Equal("AMS", input.Location);
        Assert.Equal("empty", input.Status);
        Assert.Equal("2026-12-22", input.OpenedAt);
        Assert.Equal(0.021, Assert.Single(input.Pa).K);
        Assert.Equal("neue Notiz", input.Notes);
    }

    [Fact]
    public void OwnChangesInTheEditorWin()
    {
        var opened = Spool("Regal");
        opened.Pa.Add(new PaEntry { PrinterId = "p1", Nozzle = "0.4", K = 0.02 });
        var existing = Spool("AMS");
        existing.Pa.Add(new PaEntry { PrinterId = "p1", Nozzle = "0.4", K = 0.02 });
        existing.Pa.Add(new PaEntry { PrinterId = "p2", Nozzle = "0.6", K = 0.03 });
        var input = Spool("Keller");
        input.Pa.Add(new PaEntry { PrinterId = "p1", Nozzle = "0.4", K = 0.025 });

        Inventory.KeepAppChanges(input, opened, existing);

        Assert.Equal("Keller", input.Location);
        Assert.Equal(2, input.Pa.Count);
        Assert.Equal(0.025, input.Pa.First(x => x.PrinterId == "p1").K);
        Assert.Contains(input.Pa, x => x.PrinterId == "p2");
    }
}

public sealed class PrinterGapTests
{
    [Theory]
    [InlineData(60, "RUNNING", 3, true)]     // während der Lücke fertig und neu gestartet
    [InlineData(60, "RUNNING", 55, false)]   // derselbe Druck
    [InlineData(10, "RUNNING", 0, false)]    // am Anfang zu unsicher
    [InlineData(60, "PREPARE", 0, false)]    // Vorbereitung meldet 0 %
    [InlineData(null, "RUNNING", 0, false)]
    public void AReprintOfTheSameFileIsANewJob(int? stored, string stage, int now, bool isNew) =>
        Assert.Equal(isNew, PrinterManager.NewRunOfSameFile(stored, new PrinterStatus { Stage = stage, Percent = now }));

    [Fact]
    public void TheEndIsTheLastSightingAfterALongGap()
    {
        var now = new DateTime(2026, 12, 23, 8, 0, 0);
        var seen = new DateTime(2026, 12, 22, 23, 0, 0);
        // PC schlief um 23:00 ein, der Drucker kündigte noch 7,5 Stunden an: Ende 06:30, nicht 23:00
        Assert.Equal(seen.AddMinutes(450), PrinterManager.JobEnd(now, new PrinterManager.Sighting(seen, 450)));
        // Restzeit länger als die Lücke: höchstens jetzt
        Assert.Equal(now, PrinterManager.JobEnd(now, new PrinterManager.Sighting(seen, 900)));
        // Keine Restzeit bekannt: die letzte Meldung
        Assert.Equal(seen, PrinterManager.JobEnd(now, new PrinterManager.Sighting(seen, 0)));
        Assert.Equal(now, PrinterManager.JobEnd(now, new PrinterManager.Sighting(now.AddMinutes(-1), 0)));
        Assert.Equal(now, PrinterManager.JobEnd(now, null));   // Programm war zu: Ende unbekannt
        // Abgebrochen oder fehlgeschlagen in der Lücke: die letzte Meldung, nicht die ganze Schlafzeit
        Assert.Equal(seen, PrinterManager.JobEnd(now, new PrinterManager.Sighting(seen, 300), "cancelled"));
        Assert.Equal(seen, PrinterManager.JobEnd(now, new PrinterManager.Sighting(seen, 300), "failed"));
    }

    [Fact]
    public void APrintThatRanOutDuringTheGapCountsAsFinished()
    {
        var now = new DateTime(2026, 12, 23, 8, 0, 0);
        var seen = new PrinterManager.Sighting(new DateTime(2026, 12, 22, 23, 0, 0), 450);
        Assert.Equal("finished", PrinterManager.ResultAfterGap("cancelled", seen, now));
        Assert.Equal("failed", PrinterManager.ResultAfterGap("failed", seen, now));
        Assert.Equal("cancelled", PrinterManager.ResultAfterGap("cancelled", seen with { RemainingMin = 900 }, now));
        Assert.Equal("cancelled", PrinterManager.ResultAfterGap("cancelled", seen with { At = now.AddMinutes(-2) }, now));
        Assert.Equal("cancelled", PrinterManager.ResultAfterGap("cancelled", null, now));
    }

    [Fact]
    public void TheNewestCopyOnThePrinterWins()
    {
        var files = new[]
        {
            new RemoteFile { Path = "/Halter.gcode.3mf", Name = "Halter.gcode.3mf", Modified = "2026-12-01T10:00:00" },
            new RemoteFile { Path = "/cache/Halter.gcode.3mf", Name = "Halter.gcode.3mf", Modified = "2026-12-22T09:00:00" },
            new RemoteFile { Path = "/cache/Anderes.gcode.3mf", Name = "Anderes.gcode.3mf", Modified = "2026-12-22T10:00:00" },
        };
        Assert.Equal(["/cache/Halter.gcode.3mf", "/Halter.gcode.3mf"], PrinterManager.OrderCandidates(files, "Halter"));
        Assert.Equal("/cache/Halter.gcode.3mf", PrinterManager.OrderCandidates([], "Halter")[0]);
    }

    [Fact]
    public void AFreshlySentSlotKeepsItsSpoolUntilThePrinterCatchesUp()
    {
        var now = new DateTime(2026, 12, 22, 12, 0, 0);
        Assert.True(PrinterManager.StillSending("PLA|FFFFFFFF", "2026-12-22T11:59:30", "PLA|FFFFFFFF", now));
        Assert.False(PrinterManager.StillSending("PLA|FFFFFFFF", "2026-12-22T11:50:00", "PLA|FFFFFFFF", now));
        Assert.False(PrinterManager.StillSending("PLA|FFFFFFFF", "2026-12-22T11:59:30", "PETG|000000FF", now));
        Assert.False(PrinterManager.StillSending(null, null, "PLA|FFFFFFFF", now));
        // Gleiche Angaben gesendet: der K-Wert im Fach gehört trotzdem noch zur vorigen Spule
        Assert.True(PrinterManager.JustSent("2026-12-22T11:59:30", now));
        Assert.False(PrinterManager.JustSent("2026-12-22T11:57:00", now));
        Assert.False(PrinterManager.JustSent(null, now));
    }
}

public sealed class DownloadAndVideoTests
{
    [Theory]
    [InlineData(null, 1000L, 0L, 999L)]
    [InlineData("bytes=0-", 1000L, 0L, 999L)]
    [InlineData("bytes=100-199", 1000L, 100L, 199L)]
    [InlineData("bytes=-100", 1000L, 900L, 999L)]      // die letzten 100 Bytes (MP4-Index am Ende)
    [InlineData("bytes=-5000", 1000L, 0L, 999L)]
    [InlineData("bytes=900-5000", 1000L, 900L, 999L)]
    public void VideoRangesAreRead(string? range, long total, long start, long end) =>
        Assert.Equal((start, end), MainForm.VideoRange(range, total));

    [Theory]
    [InlineData("bytes=1000-", 1000L)]
    [InlineData("bytes=500-100", 1000L)]
    [InlineData(null, 0L)]
    public void ImpossibleRangesAreRefused(string? range, long total) => Assert.Null(MainForm.VideoRange(range, total));

    [Fact]
    public void LargeRangesComeInPieces() => Assert.Equal((0L, 4L * 1024 * 1024 - 1), MainForm.VideoRange(null, 100_000_000));

    private sealed class Silent : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => 0; public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
        public override long Seek(long o, SeekOrigin s) => 0; public override void SetLength(long v) { }
        public override void Write(byte[] b, int o, int c) { }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        { await Task.Delay(Timeout.Infinite, ct); return 0; }
    }

    [Fact]
    public async Task AStalledDownloadStopsWithAMessage()
    {
        var ex = await Assert.ThrowsAsync<IOException>(() =>
            Materialmanager.Util.AppUpdate.ReadOrStall(new Silent(), new byte[16], CancellationToken.None, TimeSpan.FromMilliseconds(100)));
        Assert.Contains("nicht mehr voran", ex.Message);
    }

    [Fact]
    public async Task CancellingByTheUserIsNotAStall()
    {
        using var cts = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Materialmanager.Util.AppUpdate.ReadOrStall(new Silent(), new byte[16], cts.Token, TimeSpan.FromSeconds(30)));
    }
}


public sealed class StoreFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mm-store-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void ALockedFileIsNeverReplacedByEmptyData()
    {
        var file = Path.Combine(_dir, "daten.json");
        File.WriteAllText(file, """{"settings":{},"spools":[{"id":"a"}]}""");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = Store.LoadFrom(file, tries: 2);
            Assert.True(r.ReadOnly);
            Assert.NotNull(r.Problem);
        }
        Assert.Contains("\"a\"", File.ReadAllText(file));
    }

    [Fact]
    public void ABrokenFileFallsBackToTheLastGoodState()
    {
        var file = Path.Combine(_dir, "daten.json");
        File.WriteAllText(file, "{ kaputt");
        File.WriteAllText(file + ".bak", """{"settings":{},"spools":[{"id":"b"}]}""");
        var r = Store.LoadFrom(file);
        Assert.False(r.ReadOnly);
        Assert.Equal("b", Assert.Single(r.Data.Spools).Id);
        Assert.Single(Directory.GetFiles(_dir, "daten.json.defekt-*"));
    }

    [Fact]
    public void MissingListsInABackupBecomeEmpty()
    {
        var d = System.Text.Json.JsonSerializer.Deserialize<AppData>(
            """{"settings":{"queueOrder":null,"libraries":null},"spools":[{"id":"x","colors":null,"pa":null},null],"jobs":null}""", Store.Json)!;
        Store.Repair(d);
        Assert.NotNull(d.Jobs);
        Assert.NotNull(d.Settings.QueueOrder);
        Assert.NotNull(d.Settings.Libraries);
        var s = Assert.Single(d.Spools);
        Assert.NotNull(s.Pa);
        Assert.NotNull(s.Colors);
    }
}


public sealed class PhoneLoginTests
{
    private static Dictionary<string, string> H(params (string K, string V)[] h) =>
        h.ToDictionary(x => x.K, x => x.V, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void TheOwnPageMayLogIn() =>
        Assert.True(Materialmanager.Util.WebRemote.LoginAllowed(H(("Host", "pc:8080"), ("Origin", "http://pc:8080"), ("Content-Type", "application/json"))));

    [Fact]
    public void AForeignPageMayNotSendPinGuesses() =>
        Assert.False(Materialmanager.Util.WebRemote.LoginAllowed(H(("Host", "192.168.1.5:8080"), ("Origin", "https://evil.example"), ("Content-Type", "application/json"))));

    [Fact]
    public void PlainTextWithoutPreflightIsRefused() =>
        Assert.False(Materialmanager.Util.WebRemote.LoginAllowed(H(("Host", "pc:8080"), ("Content-Type", "text/plain"))));
}


public sealed class RepairAndMaterialTests
{
    [Fact]
    public void GapsInTheSlotsOfAScheduledPrintStay()
    {
        var d = new AppData();
        d.Scheduled.Add(new ScheduledPrint { Slots = [null, "ams:0:1", null, "ams:0:3"] });
        Materialmanager.Data.Store.Repair(d);
        Assert.Equal(new string?[] { null, "ams:0:1", null, "ams:0:3" }, d.Scheduled[0].Slots);
    }

    [Fact]
    public void GapsInPlainTextListsAreRemoved()
    {
        var d = new AppData();
        d.Settings.QueueOrder = [null!, "a.3mf"];
        Materialmanager.Data.Store.Repair(d);
        Assert.Equal(["a.3mf"], d.Settings.QueueOrder);
    }

    [Fact]
    public void ADeletedDataFileStaysDeleted()
    {
        var dir = Directory.CreateTempSubdirectory("mm-store-").FullName;
        try
        {
            var file = Path.Combine(dir, "daten.json");
            File.WriteAllText(file + ".bak", "{\"settings\":{},\"spools\":[{\"id\":\"x\"}]}");
            Assert.Empty(Materialmanager.Data.Store.LoadFrom(file).Data.Spools);
            // Absturz beim Speichern: die .tmp ist der neueste Stand
            File.WriteAllText(file + ".tmp", "{\"settings\":{},\"spools\":[{\"id\":\"y\"},{\"id\":\"z\"}]}");
            Assert.Equal(2, Materialmanager.Data.Store.LoadFrom(file).Data.Spools.Count);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("PLA", "PLA Matte", true)]
    [InlineData("PLA", "PLA-CF", false)]
    [InlineData("PET", "PETG", false)]
    [InlineData("PC", "PCTG", false)]
    [InlineData("PC", "PC FR", true)]
    [InlineData("PA6-CF", "PA6 CF", true)]
    [InlineData("PLA-S", "PLA", true)]
    [InlineData("PLA-S", "PLA-S", true)]
    [InlineData("PLA Silk", "PLA", true)]
    [InlineData("PLA-CF", "PLA-GF", false)]
    [InlineData("PET-CF", "PET-GF", false)]
    [InlineData("PLA-CF", "PLA Tough CF", true)]
    [InlineData("Support W", "Support W", true)]
    [InlineData("PET-GF", "PETG", false)]
    [InlineData("PETG-CF", "PETG", false)]
    public void MaterialsMatchLikeInTheInterface(string a, string b, bool same) =>
        Assert.Equal(same, PrinterManager.SameType(a, b));

    [Fact]
    public void SupportMaterialPrefersItsOwnSlot()
    {
        TrayState T(string slot, string type, string color) => new() { Slot = slot, Type = type, Color = color };
        var trays = new List<TrayState> { T("ams:0:0", "PLA", "#FFFFFF"), T("ams:0:1", "PLA-S", "#EFE9D6") };
        Assert.Equal("ams:0:1", PrinterManager.BestTray(trays, new FilamentUse { Id = 1, Type = "PLA-S", Color = "#FFFFFF" }, [])!.Slot);
        Assert.Equal("ams:0:0", PrinterManager.BestTray(trays, new FilamentUse { Id = 1, Type = "PLA", Color = "#EFE9D6" }, [])!.Slot);
        // Ohne eigenes Fach wie bisher das normale
        Assert.Equal("ams:0:0", PrinterManager.BestTray([trays[0]], new FilamentUse { Id = 1, Type = "PLA-S", Color = "#000000" }, [])!.Slot);
    }
}


public sealed class PrintStartTests
{
    [Fact]
    public void APrintSeenHalfwayStartedAsLongAgoAsItStillNeeds()
    {
        var now = new DateTime(2026, 12, 23, 8, 0, 0);
        Assert.Equal(now.AddMinutes(-120), PrinterManager.EstimatedStart(now, 50, 120));
        Assert.Equal(now.AddMinutes(-360), PrinterManager.EstimatedStart(now, 75, 120));
    }

    [Theory]
    [InlineData(0, 120)]
    [InlineData(100, 0)]
    [InlineData(40, 0)]
    public void WithoutUsefulValuesItStartsNow(int pct, int remaining)
    {
        var now = new DateTime(2026, 12, 23, 8, 0, 0);
        Assert.Equal(now, PrinterManager.EstimatedStart(now, pct, remaining));
    }
}


public sealed class HistoryAndCatalogTests
{
    [Fact]
    public void TrimmedJobsKeepTheirHoursForMaintenanceAndNozzles()
    {
        var d = new AppData();
        d.Printers.Add(new PrinterConfig { Id = "p" });
        d.Nozzles.Add(new Nozzle { Id = "n", State = "installed", PrinterId = "p", InstalledAt = "2026-01-01T00:00:00" });
        d.Nozzles.Add(new Nozzle { Id = "late", State = "installed", PrinterId = "p", InstalledAt = "2026-06-01T00:00:00" });
        for (var i = 0; i < 5; i++)
            d.Jobs.Add(new PrintJob { PrinterId = "p", DurationSec = 3600, StartedAt = $"2026-0{i + 2}-01T00:00:00" });
        var before = Maintenance.PrinterHours(d, "p");
        Maintenance.TrimJobs(d, 2);
        Assert.Equal(2, d.Jobs.Count);
        Assert.Equal(before, Maintenance.PrinterHours(d, "p"), 6);
        Assert.Equal(3, d.Nozzles[0].Hours, 6);       // drei gekürzte Drucke nach dem Einbau
        Assert.Equal(0, d.Nozzles[1].Hours, 6);       // erst danach eingebaut
    }

    [Fact]
    public void DeletingAPrintKeepsTheHoursOfTheMachine()
    {
        var d = new AppData();
        d.Printers.Add(new PrinterConfig { Id = "p" });
        d.Nozzles.Add(new Nozzle { Id = "n", State = "installed", PrinterId = "p", InstalledAt = "2026-01-01T00:00:00" });
        d.Jobs.Add(new PrintJob { Id = "seen", PrinterId = "p", DurationSec = 7200, StartedAt = "2026-02-01T00:00:00", SeenAt = "2026-02-01T02:00:00" });
        d.Jobs.Add(new PrintJob { Id = "typed", PrinterId = "p", DurationSec = 3600, StartedAt = "2026-02-02T00:00:00" });
        Maintenance.DeleteJob(d, "seen");
        Assert.Equal(3, Maintenance.PrinterHours(d, "p"), 6);
        Assert.Equal(3, d.Nozzles[0].Hours + Nozzles.HoursSinceInstall(d, d.Nozzles[0]), 6);
        Maintenance.DeleteJob(d, "typed");            // von Hand erfasst: nimmt seine Stunden mit
        Assert.Equal(2, Maintenance.PrinterHours(d, "p"), 6);
        Assert.Empty(d.Jobs);
    }

    [Theory]
    [InlineData("da-DK")]
    [InlineData("fi-FI")]
    [InlineData("th-TH")]
    public void TimestampsDoNotDependOnTheRegion(string culture)
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new(culture);
            Assert.Equal("2026-12-27T14:05:09", Now.Iso(new DateTime(2026, 12, 27, 14, 5, 9)));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void NewerBuiltInErrorListReplacesAnOlderDownload()
    {
        static HmsText.Table Make(long ver, int n) { var t = new HmsText.Table { Ver = ver }; for (var i = 0; i < n; i++) t.Hms[$"{i}"] = "x"; return t; }
        var builtIn = Make(2, 200);
        Assert.Same(builtIn, HmsText.Pick(Make(1, 200), builtIn));
        Assert.Same(builtIn, HmsText.Pick(null, builtIn));
        Assert.Same(builtIn, HmsText.Pick(Make(3, 5), builtIn));    // unvollständig
        var newer = Make(3, 200);
        Assert.Same(newer, HmsText.Pick(newer, builtIn));
    }

    [Theory]
    [InlineData("PPA-CF", 290)]
    [InlineData("PPS-CF", 310)]
    [InlineData("PP", 220)]
    [InlineData("PLA Basic", 190)]
    [InlineData("PETG HF", 230)]
    [InlineData("PA6-CF", 270)]
    [InlineData("PA12", 260)]
    [InlineData("PA12-CF", 260)]
    [InlineData("PAHT", 260)]
    public void TheCatalogDoesNotMistakeOneMaterialForAShorterOne(string material, int nozzleMin) =>
        Assert.Equal(nozzleMin, Catalog.Find(material)!.NozzleMin);

    [Fact]
    public void BambuGcodeCountsTheTotalTime()
    {
        var f = Path.Combine(Path.GetTempPath(), $"mm-time-{Guid.NewGuid():N}.gcode");
        try
        {
            File.WriteAllText(f, "; HEADER_BLOCK_START\n; model printing time: 1h 39m 22s; total estimated time: 1h 46m 2s\n; HEADER_BLOCK_END\nG28\n");
            Assert.Equal(1 * 3600 + 46 * 60 + 2, ModelReader.Read(f).PrintSec);
        }
        finally { File.Delete(f); }
    }
}


public sealed class FfmpegTrustTests
{
    [Fact]
    public void OnlyFoldersOtherUsersCannotWriteCountAutomatically()
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Assert.True(Materialmanager.Util.Ffmpeg.Trusted(Path.Combine(pf, "ffmpeg", "bin", "ffmpeg.exe")));
        Assert.False(Materialmanager.Util.Ffmpeg.Trusted(@"C:\ffmpeg\bin\ffmpeg.exe"));
        Assert.False(Materialmanager.Util.Ffmpeg.Trusted(@"C:\tools\ffmpeg.exe"));
        Assert.False(Materialmanager.Util.Ffmpeg.Trusted(pf + "-evil\\ffmpeg.exe"));
    }
}


public sealed class PrintEndAfterRestartTests
{
    [Fact]
    public void APrintThatEndedWhileTheAppWasClosedCountsAsFinished()
    {
        // Letzte Meldung um 22:00 mit 8 h Rest, Programm erst am Morgen wieder an, Drucker meldet „bereit“
        var seen = PrinterManager.StoredSighting("2026-12-21T22:00:00", 480);
        var now = new DateTime(2026, 12, 22, 9, 0, 0);
        Assert.Equal("finished", PrinterManager.ResultAfterGap("cancelled", seen, now));
        Assert.Equal(new DateTime(2026, 12, 22, 6, 0, 0), PrinterManager.JobEnd(now, seen, "finished"));
        Assert.Null(PrinterManager.StoredSighting(null, null));
    }

    [Theory]
    [InlineData("FINISH", null, "finished")]
    [InlineData("FAILED", "0300400C", "cancelled")]
    [InlineData("FAILED", "0500400E", "cancelled")]
    [InlineData("FAILED", "07008011", "failed")]
    [InlineData("IDLE", null, "cancelled")]
    public void StoppingIsNotAFailure(string stage, string? code, string expected) =>
        Assert.Equal(expected, PrinterManager.EndResult(stage, code));
}


public sealed class TrackPlanTests
{
    static PrinterStatus S(string stage, string file, int pct = 0, string? code = null) =>
        new() { Stage = stage, File = file, Percent = pct, PrintErrorCode = code };

    [Fact] public void FirstReportOfAPrintStartsAJob() => Assert.Equal((null, true), PrinterManager.Plan(false, null, null, S("PREPARE", "a")));
    [Fact] public void TheSamePrintContinues() => Assert.Equal((null, false), PrinterManager.Plan(true, "a", 40, S("RUNNING", "a", 41)));
    [Fact] public void AnotherFileEndsThePreviousOne() => Assert.Equal(("cancelled", true), PrinterManager.Plan(true, "a", 40, S("RUNNING", "b", 2)));
    [Fact] public void TheSameFileFromTheStartAgainIsANewRun() => Assert.Equal(("finished", true), PrinterManager.Plan(true, "a", 97, S("RUNNING", "a", 3)));
    [Fact] public void PreparingTheSameFileAgainDoesNotEndTheOldRunYet() => Assert.Equal((null, false), PrinterManager.Plan(true, "a", 60, S("PREPARE", "a", 0)));
    [Fact] public void ACancelInPreparationEndsAsCancelled() => Assert.Equal(("cancelled", false), PrinterManager.Plan(true, "a", 0, S("FAILED", "a", 0, "0300400C")));
    [Fact] public void FinishEndsAsFinished() => Assert.Equal(("finished", false), PrinterManager.Plan(true, "a", 99, S("FINISH", "a", 100)));
    [Fact] public void IdleWithoutAJobDoesNothing() => Assert.Equal((null, false), PrinterManager.Plan(false, null, null, S("IDLE", "")));

    [Fact]
    public void ASwitchToABackupSpoolIsNoticed()
    {
        var f = new List<JobFilament> { new() { Slot = "ams:0:0", Grams = 900 } };
        Assert.False(PrinterManager.SwitchedSlots(["ams:0:0"], f));
        Assert.True(PrinterManager.SwitchedSlots(["ams:0:0", "ams:0:1"], f));
        Assert.False(PrinterManager.SwitchedSlots(["ams:0:1"], [new JobFilament { Grams = 10 }]));   // ohne Zuordnung nichts zu vergleichen
    }

    [Fact]
    public void AManualLinkSurvivesAShortReread()
    {
        var now = new DateTime(2026, 12, 28, 12, 0, 0);
        Assert.True(PrinterManager.Settling(now, now.AddSeconds(30)));
        Assert.False(PrinterManager.Settling(now, now.AddMinutes(1)));
        // Unbekannt, gleich danach liest der Drucker den Chip: immer noch eine Spule, deren Filament fehlt
        static JsonObject O(string json) => (JsonObject)JsonNode.Parse(json)!;
        var raw = O("""{"ams":{"ams":[{"id":"0","tray":[{"id":"0","tray_type":"PLA","state":11}]}]}}""");
        TrayState After(int state)
        {
            BambuPrinter.Merge(raw, O($"{{\"ams\":{{\"ams\":[{{\"id\":\"0\",\"tray\":[{{\"id\":\"0\",\"state\":{state}}}]}}]}}}}"));
            return BambuPrinter.ParseTray((JsonObject)raw["ams"]!["ams"]![0]!["tray"]![0]!, "ams:0:0", 0, 0);
        }
        foreach (var state in new[] { 9, 25, 13 }) Assert.Equal((true, true), (After(state).Empty, After(state).Unidentified));
        Assert.False(BambuPrinter.LacksDetails(raw));
        // Wieder bekannt, aber nur der Zustand kam: alles anfordern
        After(11);
        Assert.True(BambuPrinter.LacksDetails(raw));
        Assert.False(After(10).Unidentified);
    }

    [Theory]
    [InlineData("\"1003\"", 0)]
    [InlineData("\"1103\"", 1)]
    [InlineData("\"E03\"", null)]      // nicht zugeordnet
    [InlineData("\"E06\"", 0)]         // AMS 3H: immer Hauptdüse
    [InlineData("4355", 1)]            // als Zahl: 0x1103
    [InlineData("\"kaputt\"", null)]
    [InlineData("null", null)]
    public void TheAmsTellsWhichNozzleItFeeds(string info, int? side) => Assert.Equal(side, BambuPrinter.ExtruderOf(JsonNode.Parse(info)));

    [Fact]
    public void KValuesOfLeftAndRightStayApart()
    {
        static PaEntry E(int? side, double k, string source = "printer", string nozzle = "0.4") => new() { PrinterId = "p", Nozzle = nozzle, Extruder = side, K = k, Source = source };
        List<PaEntry> pa = [E(null, 0.05), E(null, 0.06, nozzle: "0.6")];
        // Früher ohne Seite gelernt: gilt, bis der Drucker die Seite nennt
        Assert.Equal(0.05, PaEntry.Find(pa, "p", "0.4", 1)!.K);
        PaEntry.Learn(pa, E(0, 0.02));
        PaEntry.Learn(pa, E(1, 0.03));
        PaEntry.Learn(pa, E(1, 0.031));
        Assert.Equal((0.02, 0.031), (PaEntry.Find(pa, "p", "0.4", 0)!.K, PaEntry.Find(pa, "p", "0.4", 1)!.K));
        Assert.Equal(3, pa.Count);
        // Nur für rechts bekannt: links rät nicht
        Assert.Null(PaEntry.Find([E(0, 0.02)], "p", "0.4", 1));
        // Von Hand für beide eingetragen bleibt stehen
        pa = [E(null, 0.04, "manual")];
        PaEntry.Learn(pa, E(0, 0.02));
        Assert.Equal((0.04, 0.04), (PaEntry.Find(pa, "p", "0.4", 0)!.K, PaEntry.Find(pa, "p", "0.4", 1)!.K));
        // „Wert übernehmen“ am rechten Fach: rechts gilt der Drucker, links weiter der eigene
        PaEntry.Replace(pa, E(0, 0.025));
        Assert.Equal((0.025, 0.04, 2), (PaEntry.Find(pa, "p", "0.4", 0)!.K, PaEntry.Find(pa, "p", "0.4", 1)!.K, pa.Count));
        // Ohne gefragte Seite (Profil für Bambu Studio): die Hauptdüse
        Assert.Equal(0.02, PaEntry.Find([E(1, 0.03, "manual"), E(0, 0.02)], "p", "0.4", null)!.K);
        // Links hat schon einen eigenen Wert von Hand: der bleibt, wenn rechts der Drucker übernommen wird
        pa = [E(null, 0.04, "manual"), E(1, 0.05, "manual")];
        PaEntry.Replace(pa, E(0, 0.02));
        Assert.Equal((0.02, 0.05, 2), (PaEntry.Find(pa, "p", "0.4", 0)!.K, PaEntry.Find(pa, "p", "0.4", 1)!.K, pa.Count));
    }

    [Fact]
    public void EachNozzleHasItsOwnDiameter()
    {
        var st = new PrinterStatus { Nozzles = [new() { Id = 0, Diameter = "0.4" }, new() { Id = 1, Diameter = "0.6" }] };
        Assert.Equal(("0.4", "0.4", "0.6"), (PrinterManager.NozzleOf(st), PrinterManager.NozzleOf(st, 0), PrinterManager.NozzleOf(st, 1)));
        st.Nozzles[1].Diameter = null;
        Assert.Equal("0.4", PrinterManager.NozzleOf(st, 1));
    }

    [Fact]
    public void OnlyTheNewestRunCounts()
    {
        var runs = new NewestRun();
        var (first, other) = (runs.Start("a"), runs.Start("b"));
        Assert.True(first());
        var second = runs.Start("a");
        Assert.Equal((false, true, true), (first(), second(), other()));
    }

    [Fact]
    public void AnEmptiedSlotForgetsItsSpoolAlsoWithAState()
    {
        static JsonObject O(string json) => (JsonObject)JsonNode.Parse(json)!;
        const string loaded = """{"ams":[{"id":"0","tray":[{"id":"0","tray_type":"PLA","state":11},{"id":"1","tray_type":"PETG","state":11}]}]}""";
        JsonObject Tray(string update)
        {
            var raw = O(loaded);
            BambuPrinter.Merge(raw, O("{\"ams\":[{\"id\":\"0\",\"tray\":[" + update + ",{\"id\":\"1\"}]}]}"));
            return (JsonObject)raw["ams"]![0]!["tray"]![0]!;
        }
        Assert.Null(Tray("""{"id":"0"}""")["tray_type"]);
        Assert.Null(Tray("""{"id":"0","state":10}""")["tray_type"]);
        Assert.Null(Tray("""{"id":"0","state":0}""")["tray_type"]);
        Assert.Equal("PLA", (string?)Tray("""{"id":"0","state":11}""")["tray_type"]);      // Spule steckt noch
        Assert.Null(Tray("""{"id":"0","state":9}""")["tray_type"]);                       // in Ruhe, Filament unbekannt
        foreach (var busy in new[] { 1, 3, 5, 13, 15, 17, 25, 27 })                        // zieht ein, liest den Chip, alte Firmware
            Assert.Equal("PLA", (string?)Tray($"{{\"id\":\"0\",\"state\":{busy}}}")["tray_type"]);
        Assert.Equal("PLA", (string?)Tray("""{"id":"0","remain":50}""")["tray_type"]);     // Teilmeldung
    }

    [Fact]
    public void TheActiveSlotComesFromTheActiveNozzle()
    {
        List<string> slots = ["ams:0:0", "ams:0:1", "ams:32:4", "ext:251", "ext:254", "ext:255"];
        (bool, string?) A(int state, int right, int left) => BambuPrinter.ActiveFromExtruder((JsonObject)JsonNode.Parse(
            $"{{\"device\":{{\"extruder\":{{\"state\":{state},\"info\":[{{\"id\":0,\"snow\":{right}}},{{\"id\":1,\"snow\":{left}}}]}}}}}}")!, slots);
        Assert.Equal((true, "ams:0:1"), A(0x02, 1, 32 << 8 | 4));
        Assert.Equal((true, "ams:32:4"), A(0x12, 1, 32 << 8 | 4));
        Assert.Equal((true, "ext:254"), A(0x12, 1, 254 << 8));
        Assert.Equal((true, "ext:251"), A(0x12, 1, 251 << 8));   // 2,85-mm-Spule
        Assert.Equal((true, null), A(0x02, 0xFFFF, 1));     // nichts geladen
        Assert.Equal((true, null), A(0xF2, 1, 1));          // Düse wechselt gerade
        Assert.Equal((false, null), A(0x02, 7 << 8, 1));    // unbekanntes Fach: tray_now gilt
        Assert.Equal((false, null), BambuPrinter.ActiveFromExtruder([], slots));
    }

    [Fact]
    public void TheReportedMappingNamesTheSlots()
    {
        List<string> slots = ["ams:0:0", "ams:0:1", "ams:128:0", "ams:32:4", "ext:255"];
        List<string?> M(string json) => BambuPrinter.MappedSlots((JsonObject)JsonNode.Parse(json)!, slots);
        Assert.Equal(["ams:0:1", null, "ams:32:4", "ext:255"], M($"{{\"mapping\":[1,65535,{32 << 8 | 4},{255 << 8}],\"ams_mapping\":[0]}}"));
        Assert.Equal(["ams:0:1", null, "ams:128:0", "ams:128:0", "ams:128:0", "ams:32:4", "ext:255"], M("""{"mapping":[65535],"ams_mapping":[1,-1,128,16,512,32,254]}"""));
        Assert.Empty(M("{}"));
    }

    [Fact]
    public void AGuessedSlotGivesWayToTheOneReallyUsed()
    {
        List<JobFilament> F(bool guessed = true) => [new() { Index = 1, Slot = "ams:0:0", SpoolId = "alt", Grams = 40, Guessed = guessed }];
        var f = F();
        PrinterManager.UseRealSlot(f, [("ams:0:1", "neu")]);
        Assert.Equal(("ams:0:1", "neu"), (f[0].Slot, f[0].SpoolId));
        f = F(guessed: false);
        PrinterManager.ConfirmGuesses(f, ["ams:0:1"]);
        Assert.False(f[0].Guessed);
        var late = F();
        PrinterManager.ConfirmGuesses(late, ["ams:0:0"]);      // der Drucker nennt das geratene Fach erst später
        PrinterManager.UseRealSlot(late, [("ams:0:1", "neu")]);
        Assert.Equal("ams:0:0", late[0].Slot);
        // Platz ohne eigene Meldung: die feste Zuordnung bestätigt nichts
        List<JobFilament> place = [new() { Index = 1, Slot = "ext:0", Grams = 40, Guessed = true }];
        PrinterManager.ConfirmGuesses(place, ["ext:0"]);
        Assert.True(place[0].Guessed);
        PrinterManager.UseRealSlot(f, [("ams:0:1", "neu")]);   // genannt, nicht geraten: echter Wechsel
        Assert.Equal("ams:0:0", f[0].Slot);
        f = F();
        PrinterManager.UseRealSlot(f, [("ams:0:0", "alt"), ("ams:0:1", "neu")]);
        Assert.Equal("ams:0:0", f[0].Slot);
    }

    [Fact]
    public void AmountsFromASameNamedFileAreProvisional()
    {
        List<JobFilament> f = [new() { Grams = 40 }];
        Assert.True(PrinterManager.Provisional(new PrintJob { Filaments = f }));
        Assert.False(PrinterManager.Provisional(new PrintJob { Filaments = f, FileFetched = true }));
        Assert.False(PrinterManager.Provisional(new PrintJob { Filaments = f, StartedByApp = true }));
        Assert.False(PrinterManager.Provisional(new PrintJob()));
    }

    [Fact]
    public void AnotherSpoolInTheSameSlotIsNoticed()
    {
        var f = new List<JobFilament> { new() { Slot = "ams:0:1", SpoolId = "A", Grams = 200 } };
        Assert.False(PrinterManager.SwitchedSpools([("ams:0:1", "A")], f));
        Assert.True(PrinterManager.SwitchedSpools([("ams:0:1", "A"), ("ams:0:1", "B")], f));
        Assert.True(PrinterManager.SwitchedSpools([("ams:0:1", null)], f));   // herausgenommen, neue noch nicht zugeordnet
        Assert.False(PrinterManager.SwitchedSpools([("ams:0:1", "B")], [new JobFilament { Slot = "ams:0:1", Grams = 200 }]));
        Assert.True(PrinterManager.SwitchedSpools([("ams:0:1", "A"), ("ams:0:1", "B")], []));   // Liste kommt erst nach dem Ende
        Assert.False(PrinterManager.SwitchedSpools([("ams:0:1", "A"), ("ams:0:2", "B")], []));
    }

    [Fact]
    public void AFinishedPrintWithoutUsageListIsOfferedForBooking()
    {
        Assert.True(PrinterManager.UsageMissing(new PrintJob { Result = "finished" }));
        Assert.True(PrinterManager.UsageMissing(new PrintJob { Result = "failed", Percent = 40 }));
        Assert.False(PrinterManager.UsageMissing(new PrintJob { Result = "cancelled", Percent = 0 }));
        Assert.True(PrinterManager.UsageMissing(new PrintJob { Result = "cancelled", Percent = 0 }, shareUnknown: true));
        Assert.False(PrinterManager.UsageMissing(new PrintJob { Result = "running", Percent = 40 }));
        Assert.False(PrinterManager.UsageMissing(new PrintJob { Result = "finished", Booked = true }));
        Assert.False(PrinterManager.UsageMissing(new PrintJob { Result = "finished", Filaments = [new JobFilament { Grams = 5 }] }));
    }
}


public sealed class LibraryRootTests
{
    [Fact]
    public void NestedQueueAndArchiveAreNotWalkedTwice()
    {
        var r = Library.TopRoots([@"D:\Druck", @"D:\Druck\Warteschlange", @"D:\Druck\Archiv", @"D:\Druck2", @"E:\Archiv\"]);
        Assert.Equal([@"D:\Druck", @"D:\Druck2", @"E:\Archiv"], r);
    }

    [Fact]
    public void LargePhotosBecomeSmallPreviews()
    {
        var f = Path.Combine(Path.GetTempPath(), $"mm-photo-{Guid.NewGuid():N}.png");
        try
        {
            using (var bmp = new System.Drawing.Bitmap(2000, 1000)) bmp.Save(f, System.Drawing.Imaging.ImageFormat.Png);
            var small = ModelReader.SmallImage(f)!;
            using var ms = new MemoryStream(small);
            using var img = System.Drawing.Image.FromStream(ms);
            Assert.Equal(512, img.Width);
            Assert.Equal(256, img.Height);
        }
        finally { File.Delete(f); }
    }
}

public sealed class SystemPathTests
{
    [Fact]
    public void ExplorerIsStartedWithItsFullWindowsPath()
    {
        Assert.True(Path.IsPathRooted(Library.Explorer));
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), Library.Explorer);
    }
}

public sealed class HiddenRootTests
{
    [Fact]
    public void AHiddenNestedQueueStaysItsOwnRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), $"mm-roots-{Guid.NewGuid():N}");
        var hidden = Path.Combine(root, ".warteschlange");
        Directory.CreateDirectory(hidden);
        try
        {
            File.SetAttributes(hidden, File.GetAttributes(hidden) | FileAttributes.Hidden);
            Assert.Equal([root, hidden], Library.TopRoots([root, hidden]));
        }
        finally { File.SetAttributes(hidden, FileAttributes.Normal); Directory.Delete(root, true); }
    }
}

public sealed class MediaPathTests
{
    [Theory]
    [InlineData(@"C:\Videos\druck.mp4", true)]
    [InlineData(@"C:\Videos\zeitraffer.AVI", true)]
    [InlineData(@"C:\Users\x\.ssh\id_ed25519", false)]
    [InlineData(@"\\host\share\x.exe", false)]
    [InlineData(null, false)]
    public void OnlyVideosCountAsRecordings(string? path, bool ok) => Assert.Equal(ok, Materialmanager.Bridge.AppHost.IsMedia(path));
}

public sealed class AfterGapTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 9, 0, 0);
    private static PrinterManager.Sighting Seen(int hoursAgo, int remainingMin) => new(Now.AddHours(-hoursAgo), remainingMin);

    [Fact]
    public void PcAsleepAndTimeUpMeansFinishedButAsks() =>
        Assert.Equal(("finished", true), PrinterManager.AfterGap("cancelled", "IDLE", 50, Seen(3, 120), gapOurs: true, Now));

    [Fact]
    public void PrinterSwitchedOffStaysCancelledButAsks() =>
        Assert.Equal(("cancelled", true), PrinterManager.AfterGap("cancelled", "IDLE", 50, Seen(3, 120), gapOurs: false, Now));

    [Fact]
    public void AnotherFileAfterANetworkGapMeansFinished() =>
        Assert.Equal(("finished", false), PrinterManager.AfterGap("cancelled", "RUNNING", 50, Seen(3, 120), gapOurs: false, Now));

    [Theory]
    [InlineData(@"C:\Lib\Anleitung.txt", true)]
    [InlineData(@"C:\Lib\modell.zip", true)]
    [InlineData(@"C:\Lib\teil.3mf", true)]
    [InlineData(@"C:\Lib\teil.stl", true)]
    [InlineData(@"C:\Lib\teil.gcode", true)]
    [InlineData(@"C:\Lib\teil.step", true)]
    [InlineData(@"C:\Lib\teil.gcode.3mf", true)]
    [InlineData(@"C:\Users\x\Downloads\setup.exe", false)]
    [InlineData(@"C:\Lib\start.LNK", false)]
    [InlineData(@"C:\Lib\run.ps1", false)]
    [InlineData(@"C:\Users\x\Downloads\evil.exe.", false)]
    [InlineData(@"C:\Users\x\Downloads\evil.exe ", false)]
    [InlineData(@"C:\Users\x\Downloads\tool.pyw", false)]
    [InlineData(@"C:\Users\x\Downloads\app.msix", false)]
    [InlineData(@"C:\Lib\a.txt:evil.exe", false)]
    public void OpenRefusesProgramsAndScripts(string path, bool ok)
    {
        var ex = Record.Exception(() => Materialmanager.Bridge.AppHost.GuardOpenable(path, mustExist: false));
        Assert.Equal(ok, ex == null);
    }

    [Fact]
    public void OpenRefusesAMissingFileWithoutExtension()
    {
        // Windows hinge beim Öffnen .exe/.cmd an und startete das gleichnamige Programm
        var dir = Directory.CreateTempSubdirectory("mm-open-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "setup.cmd"), "echo x");
            Assert.ThrowsAny<IOException>(() => Materialmanager.Bridge.AppHost.GuardOpenable(Path.Combine(dir, "setup")));
            File.WriteAllText(Path.Combine(dir, "teil.stl"), "solid x");
            Assert.Equal(Path.Combine(dir, "teil.stl"), Materialmanager.Bridge.AppHost.GuardOpenable(Path.Combine(dir, "teil.stl")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void PausedBeforeTheGapIsNotTakenForFinished()
    {
        // Pausiert, PC schlief, am Drucker abgebrochen: in der Pause läuft die Restzeit nicht ab
        Assert.Equal(("cancelled", true), PrinterManager.AfterGap("cancelled", "IDLE", 50, Seen(3, 120) with { Paused = true }, gapOurs: true, Now));
        Assert.True(PrinterManager.StoredSighting("2026-12-21T22:00:00", 480, true)!.Value.Paused);
    }

    [Fact]
    public void APauseIsStoredAtOnce()
    {
        var at = Now.AddMinutes(-1);
        Assert.True(PrinterManager.SightingStale((at, false), true, Now));
        Assert.True(PrinterManager.SightingStale((at, true), false, Now));
        Assert.False(PrinterManager.SightingStale((at, true), true, Now));
        Assert.True(PrinterManager.SightingStale((Now.AddMinutes(-6), true), true, Now));
    }

    [Fact]
    public void StopAtThePrinterStaysAsReported() =>
        Assert.Equal(("cancelled", false), PrinterManager.AfterGap("cancelled", "FAILED", 50, new PrinterManager.Sighting(Now.AddMinutes(-1), 120), gapOurs: true, Now));

    [Fact]
    public void FailureAfterAGapAsksForTheShare() =>
        Assert.Equal(("failed", true), PrinterManager.AfterGap("failed", "FAILED", 30, Seen(10, 600), gapOurs: true, Now));

    [Fact]
    public void CreatedInPrepareAndNotSeenSinceAsks() =>
        Assert.Equal(("cancelled", true), PrinterManager.AfterGap("cancelled", "IDLE", 0, null, gapOurs: true, Now));

    [Fact]
    public void CancelDuringHeatUpWhileWatchedBooksNothing() =>
        Assert.Equal(("cancelled", false), PrinterManager.AfterGap("cancelled", "IDLE", 0, new PrinterManager.Sighting(Now.AddMinutes(-1), 0), gapOurs: true, Now));
}

public sealed class NewerTmpTests
{
    [Fact]
    public void ANewerTmpFromAFailedSwapIsLoaded()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"mm-tmp-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "daten.json");
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(new AppData(), Store.Json));
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-5));
            var newer = new AppData();
            newer.Spools.Add(new Spool { Brand = "Neu" });
            File.WriteAllText(file + ".tmp", System.Text.Json.JsonSerializer.Serialize(newer, Store.Json));
            var (data, problem, readOnly, _) = Store.LoadFrom(file);
            Assert.Single(data.Spools);
            Assert.Null(problem);
            Assert.False(readOnly);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AnOlderTmpIsIgnored()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"mm-tmp-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "daten.json");
            var current = new AppData();
            current.Spools.Add(new Spool { Brand = "Aktuell" });
            File.WriteAllText(file + ".tmp", System.Text.Json.JsonSerializer.Serialize(new AppData(), Store.Json));
            File.SetLastWriteTimeUtc(file + ".tmp", DateTime.UtcNow.AddMinutes(-5));
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(current, Store.Json));
            Assert.Single(Store.LoadFrom(file).Data.Spools);
        }
        finally { Directory.Delete(dir, true); }
    }
}
