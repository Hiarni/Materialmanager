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
}

public sealed class NozzleKeyTests
{
    [Theory]
    [InlineData("0.4", "0.4")]
    [InlineData("0.40", "0.4")]
    [InlineData("0.2", "0.2")]
    [InlineData("0.25", "0.25")]
    [InlineData(null, "0.4")]
    [InlineData("kaputt", "0.4")]
    public void NozzleKeyIsNormalised(string? raw, string expected) =>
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
