using System.IO.Compression;
using System.Net;
using Materialmanager.Files;
using Materialmanager.Printer;
using Materialmanager.Util;
using Xunit;

namespace Materialmanager.Tests;

public sealed class WebRemoteTests
{
    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.3.1", true)]
    [InlineData("172.31.255.1", true)]
    [InlineData("100.101.5.9", true)]     // Tailscale
    [InlineData("127.0.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("100.128.0.1", false)]
    [InlineData("::ffff:192.168.0.3", true)]
    [InlineData("2a00:1450:4001::1", false)]
    public void OnlyPrivateAddressesCount(string ip, bool expected) =>
        Assert.Equal(expected, WebRemote.IsPrivate(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("1234", true)]
    [InlineData(" 482915 ", true)]
    [InlineData("12", false)]
    [InlineData(null, false)]
    public void PinNeedsFourCharacters(string? pin, bool ok) => Assert.Equal(ok, WebRemote.PinOk(pin));

    [Theory]
    [InlineData("192.168.1.20:8787", true)]
    [InlineData("[fe80::1]:8787", true)]
    [InlineData("localhost:8787", true)]
    [InlineData("WERKSTATT-PC:8787", true)]
    [InlineData("werkstatt-pc.fritz.box:8787", true)]
    [InlineData("angreifer.example:8787", false)]
    [InlineData("werkstatt-pc-fake.example", false)]
    [InlineData("werkstatt-pc.angreifer.example:8787", false)]
    [InlineData("werkstatt-pc.local:8787", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyOwnHostNamesAreServed(string? host, bool ok) => Assert.Equal(ok, WebRemote.HostOk(host, ["WERKSTATT-PC"], ["fritz.box"]));

    [Fact]
    public void LongPcNamesWorkWithTheFullDnsName()
    {
        // NetBIOS-Name auf 15 Zeichen gekürzt, der DNS-Name nicht
        Assert.True(WebRemote.HostOk("werkstatt-drucker.fritz.box:8787", ["WERKSTATT-DRUCK", "werkstatt-drucker"], ["fritz.box"]));
        Assert.False(WebRemote.HostOk("werkstatt-drucker.fritz.box:8787", ["WERKSTATT-DRUCK", ""], ["fritz.box"]));
    }

    [Fact]
    public void ManyAddressesTogetherLockAllLogins()
    {
        var g = new LoginGuard();
        var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        // 20 Adressen mit je einem falschen Versuch: keine sperrt sich selbst, zusammen sperren sie alles
        for (var i = 0; i < LoginGuard.GlobalMax - 1; i++) g.Fail("192.168.1." + i, now);
        Assert.Null(g.Locked("192.168.1.200", now));
        g.Fail("192.168.1.99", now);
        Assert.NotNull(g.Locked("192.168.1.200", now));
        Assert.Null(g.Locked("192.168.1.200", now + LoginGuard.Window + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void EachFurtherGlobalLockLastsLonger()
    {
        var g = new LoginGuard();
        var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < LoginGuard.GlobalMax; i++) g.Fail("10.0.0." + i, now);
        var later = now + LoginGuard.Window + TimeSpan.FromSeconds(1);
        for (var i = 0; i < LoginGuard.GlobalMax; i++) g.Fail("10.0.1." + i, later);
        // Zweite Sperre: doppelt so lang wie die erste
        Assert.NotNull(g.Locked("10.0.2.1", later + LoginGuard.Window + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void OneAddressIsLockedAfterFiveFailures()
    {
        var g = new LoginGuard();
        var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 4; i++) g.Fail("192.168.1.5", now);
        Assert.Null(g.Locked("192.168.1.5", now));
        g.Fail("192.168.1.5", now);
        Assert.NotNull(g.Locked("192.168.1.5", now));
        Assert.Null(g.Locked("192.168.1.6", now));
        g.Success("192.168.1.5");
        Assert.Null(g.Locked("192.168.1.5", now));
    }
}

public sealed class PlateObjectTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), "mm-obj-" + Guid.NewGuid().ToString("N")[..6] + ".gcode.3mf");

    public void Dispose()
    {
        try { File.Delete(_file); } catch { }
    }

    private void Write(string sliceInfo)
    {
        using var zip = ZipFile.Open(_file, ZipArchiveMode.Create);
        using var w = new StreamWriter(zip.CreateEntry("Metadata/slice_info.config").Open());
        w.Write(sliceInfo);
    }

    [Fact]
    public void ReadsTheObjectsOfTheRightPlate()
    {
        Write("""
            <config>
              <plate><metadata key="index" value="1"/><object identify_id="11" name="Würfel"/></plate>
              <plate><metadata key="index" value="2"/><object identify_id="100" name="Körper"/><object identify_id="117" name="Flügel"/><object name="ohne Id"/></plate>
            </config>
            """);
        var o = ModelReader.PlateObjects(_file, 2);
        Assert.Equal([new PlateObject(100, "Körper"), new PlateObject(117, "Flügel")], o);
    }

    [Fact]
    public void UnknownPlateFallsBackToTheFirst()
    {
        Write("""<config><plate><metadata key="index" value="1"/><object identify_id="7" name="A"/></plate></config>""");
        Assert.Equal(7, Assert.Single(ModelReader.PlateObjects(_file, 5)).Id);
    }

    [Fact]
    public void FileWithoutSliceInfoHasNoObjects()
    {
        using (var zip = ZipFile.Open(_file, ZipArchiveMode.Create)) zip.CreateEntry("3D/3dmodel.model");
        Assert.Empty(ModelReader.PlateObjects(_file, 1));
    }

    [Fact]
    public void UnknownPlateOfSeveralGivesNothing()
    {
        Write("""<config><plate><metadata key="index" value="1"/><object identify_id="7" name="A"/></plate><plate><metadata key="index" value="2"/><object identify_id="8" name="B"/></plate></config>""");
        Assert.Empty(ModelReader.PlateObjects(_file, 5));
    }
}

public sealed class NozzleKeyTests
{
    [Theory]
    [InlineData("0.4", "0.4")]
    [InlineData("0.40", "0.4")]
    [InlineData("0.2", "0.2")]
    [InlineData("0.25", "0.25")]
    [InlineData(null, null)]   // unbekannt: kein Raten mehr
    [InlineData("kaputt", null)]
    public void NozzleKeyIsNormalised(string? raw, string? expected) =>
        Assert.Equal(expected, PrinterManager.NozzleOf(new PrinterStatus { NozzleDiameter = raw }));

    [Fact]
    public void CooledIsAPushEvent() => Assert.Contains("cooled", Push.Events);
}

[Collection("Sprache")]
public sealed class LanguageTests
{
    [Fact]
    public void BambuResponseIsReadInTheRequestedLanguage()
    {
        var json = """
            {"result":0,"ver":9,"data":{
              "device_hms":{"de":[{"ecode":"0300100000010001","intro":"Düse zu heiß"}],"en":[{"ecode":"0300100000010001","intro":"Nozzle too hot"}]},
              "device_error":{"en":[{"ecode":"0300800A","intro":"Filament broke"}]}}}
            """;
        var en = HmsText.Parse(json, "en");
        Assert.Equal("Nozzle too hot", en.Hms["0300100000010001"]);
        Assert.Equal("Filament broke", en.Err["0300800A"]);
        Assert.Equal("Düse zu heiß", HmsText.Parse(json, "de").Hms["0300100000010001"]);
    }

    [Fact]
    public void BuiltInListsExistForBothLanguages()
    {
        var asm = typeof(HmsText).Assembly;
        Assert.NotNull(asm.GetManifestResourceStream("hms-de.json.gz"));
        Assert.NotNull(asm.GetManifestResourceStream("hms-en.json.gz"));
    }

    [Fact]
    public void TextFollowsTheLanguage()
    {
        try
        {
            Tr.Set("en");
            Assert.Equal("Print finished", Tr.T("Druck fertig", "Print finished"));
            Tr.Set("de");
            Assert.Equal("Druck fertig", Tr.T("Druck fertig", "Print finished"));
            Tr.Set(null);
            Assert.False(Tr.En);
        }
        finally { Tr.Set("de"); }
    }
}

[Collection("Sprache")]
public sealed class MessageTranslationTests
{
    [Fact]
    public void ErrorMessagesAreTranslatedOnlyInEnglish()
    {
        try
        {
            Tr.Set("de");
            Assert.Equal("Drucker nicht gefunden.", Tr.Message("Drucker nicht gefunden."));
            Tr.Set("en");
            Assert.Equal("Printer not found.", Tr.Message("Drucker nicht gefunden."));
            Assert.Equal("The brand “Sunlu” already exists.", Tr.Message("Die Marke „Sunlu“ gibt es schon."));
            Assert.StartsWith("This brand still has 2", Tr.Message("Zu dieser Marke gehören noch 2 Spulen. Erst diese löschen oder einer anderen Marke zuordnen."));
            Assert.Equal("Something from Windows", Tr.Message("Something from Windows"));
        }
        finally { Tr.Set("de"); }
    }
}

public sealed class PrinterFixTests
{
    private static PrinterStatus WithTrays(params TrayState[] trays)
    {
        var st = new PrinterStatus();
        var ams = new AmsState { Id = 0 };
        ams.Trays.AddRange(trays);
        st.Ams.Add(ams);
        return st;
    }

    [Fact]
    public void ScheduledPrintStopsWhenTheSlotHoldsOtherMaterial()
    {
        var sp = new Materialmanager.Data.ScheduledPrint { Slots = ["ams:0:1", null], SlotTypes = ["PLA", null] };
        Assert.Null(PrinterManager.SlotMismatch(sp, WithTrays(new TrayState { Slot = "ams:0:1", Type = "PLA", Empty = false })));
        Assert.NotNull(PrinterManager.SlotMismatch(sp, WithTrays(new TrayState { Slot = "ams:0:1", Type = "TPU", Empty = false })));
        Assert.NotNull(PrinterManager.SlotMismatch(sp, WithTrays(new TrayState { Slot = "ams:0:1", Type = "PLA", Empty = true })));
    }

    [Fact]
    public void OnlyTheSecondExternalSpoolKeepsItsOwnIdInBothFields()
    {
        // H2D/H3C mit zwei externen Spulen, gedruckt wird nur aus der zweiten
        var (legacy, mapping2) = BambuPrinter.Mapping([(255, 0)], twoExternal: true);
        Assert.Equal(255, (int)legacy[0]!);
        Assert.Equal(255, (int)mapping2[0]!["ams_id"]!);
        // Eine externe Spule wie bisher: 254 im alten Feld
        var (one, _) = BambuPrinter.Mapping([(255, 0)], twoExternal: false);
        Assert.Equal(254, (int)one[0]!);
        // AMS-Fach 2 von Einheit 1
        var (ams, _) = BambuPrinter.Mapping([(1, 2)], twoExternal: false);
        Assert.Equal(6, (int)ams[0]!);
    }

    [Fact]
    public void EmptySlotMayStillFillButOtherMaterialMayNot()
    {
        var sp = new Materialmanager.Data.ScheduledPrint { Slots = ["ams:0:1"], SlotTypes = ["PLA"] };
        PrinterManager.SlotMismatch(sp, new PrinterStatus(), out var waitMissing);
        PrinterManager.SlotMismatch(sp, WithTrays(new TrayState { Slot = "ams:0:1", Type = "TPU", Empty = false }), out var waitOther);
        Assert.True(waitMissing);
        Assert.False(waitOther);
    }

    [Fact]
    public void OldScheduledPrintsWithoutTypesStillStart()
    {
        var sp = new Materialmanager.Data.ScheduledPrint { Slots = ["ams:0:1"] };
        Assert.Null(PrinterManager.SlotMismatch(sp, WithTrays(new TrayState { Slot = "ams:0:1", Type = "TPU", Empty = false })));
    }

    [Fact]
    public void UnknownNozzleIsNotGuessed()
    {
        Assert.Null(PrinterManager.NozzleOf(new PrinterStatus()));
        Assert.Equal("0.6", PrinterManager.NozzleOf(new PrinterStatus { NozzleDiameter = "0.60" }));
    }

    [Theory]
    [InlineData("550 No such file or directory", true)]
    [InlineData("Timed out trying to read data from the socket stream!", false)]
    public void OnlyAMissingFolderCountsAsNoTimelapsesYet(string msg, bool notFound) =>
        Assert.Equal(notFound, PrinterManager.IsNotFound(new Exception(msg)));
}
