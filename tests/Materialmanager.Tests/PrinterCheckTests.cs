using System.IO.Compression;
using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Printer;
using Xunit;

namespace Materialmanager.Tests;

/// <summary>Druckertest: der Bericht darf nichts Vertrauliches enthalten und muss trotzdem brauchbar bleiben.</summary>
public class PrinterCheckTests
{
    private static readonly DateTime Noon = new(2026, 12, 27, 12, 0, 0);
    private static JsonObject J(string s) => (JsonObject)JsonNode.Parse(s)!;
    private static PrinterConfig Cfg() => new() { Id = "p1", Name = "Werkstatt", Model = "H3C", Host = "192.168.1.60", Serial = "31B8BP600100123", AccessCode = "87654321" };

    private const string Raw = """
        {"info":{"module":[{"name":"ota","sw_ver":"01.08.05.00","sn":"31B8BP600100123"},{"name":"ams","sn":"19C06A987654321"}]},
         "print":{"gcode_state":"RUNNING","subtask_name":"Geschenk für Eva","gcode_file":"/data/Metadata/plate_1.gcode","file":"Geschenk für Eva.gcode.3mf",
          "url":"ftp:///cache/Geschenk für Eva.gcode.3mf","task_id":"4711","subtask_id":"0","net":{"info":[{"ip":1006741696,"mask":16777215}]},
          "ipcam":{"rtsp_url":"rtsps://192.168.1.60:322/streaming/live/1"},"msg":"code 87654321 at 192.168.1.60, AA:BB:CC:DD:EE:FF",
          "ams":{"ams":[{"id":"0","tray":[{"id":"0","tray_uuid":"D1E2F3A4B5C6D7E8F9A0B1C2D3E4F5A6","tag_uid":"0000000000000000","tray_type":"PLA","state":9}]}],"tray_now":"0"},
          "vt_tray":{"id":"254","tray_uuid":"D1E2F3A4B5C6D7E8F9A0B1C2D3E4F5A6"}}}
        """;

    [Fact]
    public void ReportNamesNoSecrets()
    {
        var s = new Scrubber(Cfg());
        var clean = s.Clean(J(Raw))!;
        var text = clean.ToJsonString();
        foreach (var secret in new[] { "87654321", "31B8BP600100123", "19C06A987654321", "192.168.1.60", "1006741696", "Eva", "4711", "D1E2F3A4", "AA:BB:CC" })
            Assert.DoesNotContain(secret, text);
    }

    [Theory]
    [InlineData("/sdcard/Geschenk für Eva.gcode", "/sdcard/Datei 1.gcode")]
    [InlineData("Metadata/plate_1.gcode", "Metadata/plate_1.gcode")]
    [InlineData("M104 S0", "M104 S0")]
    public void CommandParametersHideOnlyFileNames(string param, string expected) =>
        Assert.Equal(expected, new Scrubber(Cfg()).Clean(new JsonObject { ["command"] = "gcode_file", ["param"] = param })!["param"]!.ToString());

    [Fact]
    public void AccountNetworkAndFolderNamesAreHidden()
    {
        var text = new Scrubber(Cfg()).Clean(J("""
            {"ssid":"HeimWLAN","password":"geheim1","passwd":"geheim2","token":"geheim3","access_code":"geheim4","authkey":"geheim5","user_name":"Eva","nickname":"Evi",
             "mac":"geheim6","gateway":"geheim7","gcode_file":"/sdcard/Eva privat/x.gcode","url":"http://host/Eva","dev_id":"GERAET9","user_id":"998877"}
            """))!.ToJsonString();
        foreach (var secret in new[] { "HeimWLAN", "geheim", "Eva", "Evi", "privat", "host", "GERAET9", "998877" }) Assert.DoesNotContain(secret, text);
    }

    [Fact]
    public void ARecordingSurvivesASecondPrintButNotForever()
    {
        var file = Path.Combine(Path.GetTempPath(), "mm-log-" + Guid.NewGuid().ToString("N") + ".gz");
        try
        {
            using var r = new MessageRecorder(file, Cfg(), [], Noon);
            r.Add("{}", "RUNNING", Noon);
            r.Add("{}", "FINISH", Noon.AddMinutes(10));
            // Gleich der nächste Druck: der Nachlauf des ersten zählt nicht mehr
            Assert.True(r.Add("{}", "RUNNING", Noon.AddMinutes(11)));
            Assert.False(r.Done(Noon.AddMinutes(60)));
            Assert.False(r.Done(Noon + MessageRecorder.MaxTime));
            Assert.True(r.Done(Noon + MessageRecorder.MaxTime + TimeSpan.FromMinutes(1)));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void ReportKeepsWhatMattersForFindingErrors()
    {
        var c = new Scrubber(Cfg()).Clean(J(Raw))!;
        var p = c["print"]!;
        Assert.Equal("01.08.05.00", c["info"]!["module"]![0]!["sw_ver"]!.ToString());
        Assert.Equal("/data/Metadata/plate_1.gcode", p["gcode_file"]!.ToString());
        // Dieselbe Datei bleibt erkennbar, Ordner und Endung auch
        Assert.Equal(("Datei 1", "Datei 1.gcode.3mf", "ftp:///cache/Datei 1.gcode.3mf"), (p["subtask_name"]!.ToString(), p["file"]!.ToString(), p["url"]!.ToString()));
        // Dieselbe Spule hat denselben Platzhalter, „nicht gesetzt“ bleibt stehen
        var tray = p["ams"]!["ams"]![0]!["tray"]![0]!;
        Assert.Equal(p["vt_tray"]!["tray_uuid"]!.ToString(), tray["tray_uuid"]!.ToString());
        Assert.StartsWith("ID-", tray["tray_uuid"]!.ToString());
        Assert.Equal(("0000000000000000", 9, "0"), (tray["tag_uid"]!.ToString(), (int)tray["state"]!, p["subtask_id"]!.ToString()));
    }

    [Theory]
    [InlineData("""{"system":{"command":"ledctrl","result":"success"}}""", "ok")]
    [InlineData("""{"system":{"command":"ledctrl","result":"failed","reason":"mqtt message verify failed"}}""", "bad")]
    [InlineData("""{"print":{"command":"push_status"}}""", null)]
    [InlineData("""{"system":{"command":"ledctrl"}}""", null)]
    public void CommandAnswerIsRead(string message, string? state) =>
        Assert.Equal(state, PrinterCheck.LightReply(message) is { } r ? PrinterCheck.CommandResult(r).State : null);

    [Fact]
    public void MissingFieldsAreNamed()
    {
        var step = PrinterCheck.Fields(J("""{"gcode_state":"IDLE","mc_percent":0}"""), new PrinterStatus { Stage = "IDLE" });
        Assert.Equal("warn", step.State);
        Assert.Contains("total_layer_num", step.Text);
        Assert.Equal("bad", PrinterCheck.Fields([], new PrinterStatus()).State);
    }

    [Fact]
    public void RecordingEndsAfterThePrintAndGoesIntoTheReport()
    {
        var file = Path.Combine(Path.GetTempPath(), "mm-log-" + Guid.NewGuid().ToString("N") + ".gz");
        try
        {
            using (var r = new MessageRecorder(file, Cfg(), J(Raw), Noon))
            {
                // Vor dem Druck gemeldetes FINISH ist der vorige Druck
                Assert.True(r.Add("""{"print":{"gcode_state":"FINISH"}}""", "FINISH", Noon.AddMinutes(1)));
                Assert.True(r.Add("""{"print":{"gcode_state":"RUNNING"}}""", "RUNNING", Noon.AddMinutes(10)));
                Assert.True(r.Add("""{"print":{"gcode_state":"FINISH","sn":"31B8BP600100123"}}""", "FINISH", Noon.AddMinutes(60)));
                Assert.False(r.Done(Noon.AddMinutes(62)));
                Assert.True(r.Done(Noon.AddMinutes(64)));
                // Mitten im Schreiben lesbar
                r.Flush();
                Assert.Equal(4, MessageRecorder.Lines(file).Count());
            }
            using var ms = new MemoryStream();
            PrinterCheck.WriteReport(ms, Cfg(), [new("mqtt", "Statusmeldungen", "bad", "Keine Antwort von 192.168.1.60")], J(Raw), new PrinterStatus { Name = "Werkstatt", File = "Geschenk für Eva" }, "1.2.0", Noon, file);
            ms.Position = 0;
            using var zip = new ZipArchive(ms);
            Assert.Equal(3, zip.Entries.Count);
            foreach (var e in zip.Entries)
            {
                using var sr = new StreamReader(e.Open());
                var text = sr.ReadToEnd();
                foreach (var secret in new[] { "192.168.1.60", "31B8BP600100123", "Eva", "87654321", "Werkstatt" }) Assert.DoesNotContain(secret, text);
            }
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void ACutOffRecordingIsReadUpToTheEnd()
    {
        var file = Path.Combine(Path.GetTempPath(), "mm-log-" + Guid.NewGuid().ToString("N") + ".gz");
        try
        {
            using (var r = new MessageRecorder(file, Cfg(), [], Noon))
            {
                for (var i = 0; i < 50; i++) r.Add($$$"""{"print":{"mc_percent":{{{i}}}}}""", "RUNNING", Noon.AddMinutes(i));
                r.Flush();
            }
            using (var f = new FileStream(file, FileMode.Open)) f.SetLength(f.Length - 12);
            Assert.InRange(MessageRecorder.Lines(file).Count(), 40, 51);
        }
        finally { File.Delete(file); }
    }
}
