using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Printer;
using Materialmanager.Util;
using Xunit;

namespace Materialmanager.Tests;

/// <summary>Inventur und die Spulen am Handy.</summary>
public class StocktakeTests
{
    private static AppData Shelf()
    {
        var d = new AppData();
        d.Spools.Add(new Spool { Id = "a", Number = 1, Location = "Regal", Remaining = 500, SpoolWeight = 250 });
        d.Spools.Add(new Spool { Id = "b", Number = 2, Location = "Regal", Remaining = 300, SpoolWeight = 250 });
        d.Spools.Add(new Spool { Id = "c", Number = 3, Location = "Keller", Remaining = 800, SpoolWeight = 250 });
        d.Settings.Locations = ["Regal", "Keller"];
        d.Settings.CountEmptySpools = false;
        return d;
    }

    [Fact]
    public void WeighingComparesWithTheAmountBeforeTheStocktake()
    {
        var d = Shelf();
        Stocktakes.StartIn(d, "Regal");
        Stocktakes.CheckIn(d, "a", 700, null);
        // Verwogen, noch einmal: der Vergleich bleibt bei 500 g
        var item = Stocktakes.CheckIn(d, "a", 720, null);
        Assert.Equal((500, 470, true), (item.Before, item.After, item.Weighed));
        Assert.Single(d.Stocktake!.Items);
        Assert.NotNull(d.Spools[0].CheckedAt);
        // Nach dem Abhaken kam ein Druck dazwischen: verglichen wird mit dem Stand beim Wiegen
        Stocktakes.CheckIn(d, "b", null, null);
        Inventory.ConsumeIn(d, "b", 100, "print", "");
        Assert.Equal(200, Stocktakes.CheckIn(d, "b", 440, null).Before);
    }

    [Fact]
    public void ASpoolFoundElsewhereMovesHereAndBack()
    {
        var d = Shelf();
        Stocktakes.StartIn(d, "Regal");
        Assert.Equal("Keller", Stocktakes.CheckIn(d, "c", null, null).From);
        Assert.Equal("Regal", d.Spools[2].Location);
        Stocktakes.UncheckIn(d, "c");
        Assert.Equal(("Keller", null), (d.Spools[2].Location, d.Spools[2].CheckedAt));
        // Im Drucker eingelegt: bleibt, wo sie ist
        d.SlotLinks.Add(new SlotLink { PrinterId = "p", Slot = "ams:0:0", SpoolId = "c" });
        Assert.Null(Stocktakes.CheckIn(d, "c", null, null).From);
        Assert.Equal("Keller", d.Spools[2].Location);
    }

    [Fact]
    public void WeighingElsewhereDuringAPausedStocktakeMovesNothing()
    {
        var d = Shelf();
        Stocktakes.StartIn(d, "Regal");
        WebRemote.SpoolActionIn(d, "weigh", "c", 700, null, "");
        Assert.Equal(("Keller", 450d, 0), (d.Spools[2].Location, d.Spools[2].Remaining, d.Stocktake!.Items.Count));
        WebRemote.SpoolActionIn(d, "weigh", "a", 700, null, "");
        Assert.Equal("a", Assert.Single(d.Stocktake.Items).SpoolId);
    }

    [Fact]
    public void UndoingATickKeepsAnAlreadyCountedEmptySpool()
    {
        var d = Shelf();
        d.Settings.CountEmptySpools = true;
        d.EmptySpools.Add(new EmptySpool { Id = "e", Count = 1 });
        (d.Spools[0].Status, d.Spools[0].Remaining, d.Spools[0].KeptIn) = ("archived", 0, "e");
        Stocktakes.StartIn(d, "Regal");
        Stocktakes.CheckIn(d, "a", null, null);
        Stocktakes.UncheckIn(d, "a");
        Assert.Equal(("archived", "e", 1), (d.Spools[0].Status, d.Spools[0].KeptIn, d.EmptySpools.Sum(e => e.Count)));
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(20_001, null)]
    [InlineData(700, -1.0)]
    [InlineData(700, 6000.0)]
    public void ImpossibleWeightsFromThePhoneChangeNothing(double gross, double? tare)
    {
        var d = Shelf();
        Assert.Throws<InvalidOperationException>(() => WebRemote.SpoolActionIn(d, "weigh", "a", gross, tare, ""));
        Assert.Equal((500d, 250d, 0), (d.Spools[0].Remaining, d.Spools[0].SpoolWeight, d.Usage.Count));
    }

    [Fact]
    public void ThePhoneGetsNeitherPricesNorNotes()
    {
        var d = Shelf();
        (d.Spools[0].Price, d.Spools[0].Shop, d.Spools[0].Notes) = (19.99, "Laden", "privat");
        var spool = JsonNode.Parse(JsonSerializer.Serialize(WebRemote.Spools(d), Store.Json))!["spools"]![0]!.AsObject();
        Assert.Equal(["brand", "colorName", "colors", "id", "loaded", "location", "lowStock", "material", "mount", "netWeight", "number", "remaining", "spoolWeight", "status", "variant"],
            spool.Select(x => x.Key).Order(StringComparer.Ordinal));
    }

    /// <summary>„Wiegen“ am PC und am Handy laufen beide hier durch.</summary>
    [Fact]
    public void ASpoolWeighedDuringAStocktakeIsNotArchivedAsMissing()
    {
        var d = Shelf();
        Stocktakes.StartIn(d, "Regal");
        Assert.Equal(450, Stocktakes.WeighIn(d, "a", 700, null).Remaining);
        Stocktakes.FinishIn(d, ["a", "b"]);
        Assert.Equal(("active", "archived"), (d.Spools[0].Status, d.Spools[1].Status));
    }

    [Fact]
    public void ASpoolWeighedInTheEditorCountsAsFound()
    {
        var d = Shelf();
        Spool Edited(int i, double rest)
        {
            var s = JsonSerializer.Deserialize<Spool>(JsonSerializer.Serialize(d.Spools[i]))!;
            s.Remaining = rest;
            return s;
        }
        Stocktakes.StartIn(d, "Regal");
        // Nur von Hand geändert: niemand hat sie gesehen
        Inventory.SaveIn(d, Edited(0, 480));
        Assert.Empty(d.Stocktake!.Items);
        Inventory.SaveIn(d, Edited(0, 450), weighed: true);
        Inventory.SaveIn(d, Edited(0, 440), weighed: true);
        var item = Assert.Single(d.Stocktake.Items);
        Assert.Equal((480d, 440d, true), (item.Before, item.After, item.Weighed));
        Assert.NotNull(d.Spools[0].CheckedAt);
        // Gehört an einen anderen Ort: nur gewogen
        var other = d.Spools.FindIndex(s => s.Location != "Regal");
        Inventory.SaveIn(d, Edited(other, 100), weighed: true);
        Assert.Single(d.Stocktake.Items);
        Stocktakes.FinishIn(d, ["a", "b"]);
        Assert.Equal(("active", "archived"), (d.Spools[0].Status, d.Spools[1].Status));
    }

    [Fact]
    public void ArchivedSpoolsReachThePhoneOnlyDuringAStocktake()
    {
        var d = Shelf();
        d.Spools[0].Status = "archived";
        int Sent() => JsonNode.Parse(JsonSerializer.Serialize(WebRemote.Spools(d)))!["spools"]!.AsArray().Count;
        Assert.Equal(2, Sent());
        Stocktakes.StartIn(d, "Regal");
        Assert.Equal(3, Sent());
        WebRemote.SpoolActionIn(d, "check", "a", null, null, "");
        Assert.Equal("active", d.Spools[0].Status);
    }

    [Fact]
    public void ThePhoneDoesNotChangeArchivedSpools()
    {
        var d = Shelf();
        d.Spools[0].Status = "archived";
        foreach (var action in new[] { "weigh", "move", "empty" })
            Assert.Throws<InvalidOperationException>(() => WebRemote.SpoolActionIn(d, action, "a", 700, null, "Keller"));
        Assert.Equal((500d, "Regal", 0), (d.Spools[0].Remaining, d.Spools[0].Location, d.Usage.Count));
    }

    [Fact]
    public void AnOpenEditorKeepsWhatThePhoneDid()
    {
        var d = Shelf();
        Spool Copy() => JsonSerializer.Deserialize<Spool>(JsonSerializer.Serialize(d.Spools[0]))!;
        var (opened, input) = (Copy(), Copy());
        Stocktakes.StartIn(d, "Regal");
        Stocktakes.CheckIn(d, "a", 630, 230);
        var at = d.Spools[0].CheckedAt;
        input.Notes = "neu";
        var s = Inventory.SaveIn(d, input, 500, opened);
        Assert.Equal((400d, 230d, at, "neu"), (s.Remaining, s.SpoolWeight, s.CheckedAt, s.Notes));
        // Im Editor selbst geändert: das gilt
        (opened, input) = (Copy(), Copy());
        input.SpoolWeight = 210;
        Assert.Equal(210, Inventory.SaveIn(d, input, 400, opened).SpoolWeight);
        // Inzwischen wurde ein Druck gebucht, die Waage zeigt genau den Stand vom Öffnen: die Waage gilt
        (opened, input) = (Copy(), Copy());
        d.Spools[0].Remaining = 350;
        Assert.Equal(400, Inventory.SaveIn(d, input, 400, opened, weighed: true).Remaining);
        // Eine Kopie wurde nie bei einer Inventur gesehen
        Assert.All(Inventory.DuplicateIn(d, "a", 1).Concat(Inventory.DuplicateIn(d, "a", 1, asEntered: true)), c => Assert.Null(c.CheckedAt));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(0)]
    public void UndoingATickReturnsASpoolToTheArchive(double rest)
    {
        var d = Shelf();
        d.Settings.CountEmptySpools = true;
        (d.Spools[2].Status, d.Spools[2].Remaining) = ("archived", rest);
        Stocktakes.StartIn(d, "Regal");
        Stocktakes.CheckIn(d, "c", null, null);
        Assert.NotEqual("archived", d.Spools[2].Status);
        Stocktakes.UncheckIn(d, "c");
        Assert.Equal(("archived", "Keller", 0), (d.Spools[2].Status, d.Spools[2].Location, d.EmptySpools.Sum(e => e.Count)));
    }

    [Fact]
    public void FinishingArchivesOnlyWhatWasNotFound()
    {
        var d = Shelf();
        Assert.Throws<InvalidOperationException>(() => Stocktakes.CheckIn(d, "a", null, null));
        Stocktakes.StartIn(d, "Regal");
        Assert.Throws<InvalidOperationException>(() => Stocktakes.StartIn(d, ""));
        Stocktakes.CheckIn(d, "a", null, null);
        // „a“ wurde am Handy noch gefunden, während am PC die Auswertung offen war
        Stocktakes.FinishIn(d, ["a", "b"]);
        Assert.Equal(["active", "archived", "active"], d.Spools.Select(s => s.Status));
        Assert.Contains(d.Spools[1].Log, e => e.Text == "Bei der Inventur nicht gefunden");
        Assert.Null(d.Stocktake);
    }

    [Fact]
    public void PhoneActionsAreChecked()
    {
        var d = Shelf();
        void Act(string a, string id, double? g = null, double? t = null, string l = "") => WebRemote.SpoolActionIn(d, a, id, g, t, l);
        Act("weigh", "a", 650, 200);
        Assert.Equal((450, 200), (d.Spools[0].Remaining, d.Spools[0].SpoolWeight));
        Act("move", "a", l: "  Werkstatt\n ");
        Assert.Equal("Werkstatt", d.Spools[0].Location);
        Assert.Contains("Werkstatt", d.Settings.Locations);
        Act("empty", "a");
        Assert.Equal((0, "empty"), (d.Spools[0].Remaining, d.Spools[0].Status));
        // Der Rest einer leeren Spule ist eine Korrektur, kein Verbrauch
        Assert.Equal(("weigh", 450), (d.Usage[^1].Kind, d.Usage[^1].Grams));
        Assert.Throws<InvalidOperationException>(() => Act("weigh", "b", 99_999));
        Assert.Throws<InvalidOperationException>(() => Act("weigh", "b", double.NaN));
        Assert.Throws<InvalidOperationException>(() => Act("weigh", "b"));
        Assert.Throws<InvalidOperationException>(() => Act("delete", "b"));
        Assert.Throws<InvalidOperationException>(() => Act("move", "zz", l: "x"));
        Assert.Equal(300, d.Spools[1].Remaining);
    }

    [Theory]
    [InlineData("/s/12", true)]
    [InlineData("/s/", false)]
    [InlineData("/s/12/../x", false)]
    [InlineData("/s/1234567890", false)]
    [InlineData("/s/x", false)]
    public void OnlySpoolNumbersOpenThePage(string path, bool ok) => Assert.Equal(ok, WebRemote.SpoolPath(path));

    [Fact]
    public async Task ThePhonePageNeedsThePinAndTheRightToChange()
    {
        var store = new Store();
        store.Write(d =>
        {
            var s = Shelf();
            (d.Spools, d.Settings.Locations) = (s.Spools, s.Settings.Locations);
            (d.Settings.WebEnabled, d.Settings.WebPin, d.Settings.WebPort, d.Settings.WebControl) = (true, "482915", FreePort(), true);
        });
        await using var printers = new PrinterManager(store, null!);
        using var web = new WebRemote(store, printers, Path.Combine(Path.GetTempPath(), "mm-sess-" + Guid.NewGuid().ToString("N")), IPAddress.Loopback);
        web.Apply();
        Assert.True(web.Running, web.Error);
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{web.Port}") };
        Assert.Contains("vSpools", await http.GetStringAsync("/s/2"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/spools")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(http, "/api/spool", new { action = "empty", id = "a" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(http, "/api/login", new { pin = "482915" })).StatusCode);

        var list = JsonNode.Parse(await http.GetStringAsync("/api/spools"))!;
        Assert.Equal((3, true), (list["spools"]!.AsArray().Count, (bool)list["can"]!));
        var r = await Post(http, "/api/spool", new { action = "weigh", id = "a", gross = 600.5 });
        Assert.Equal(350.5, (double)JsonNode.Parse(await r.Content.ReadAsStringAsync())!["spools"]![0]!["remaining"]!);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(http, "/api/spool", new { action = "weigh", id = "a" })).StatusCode);

        // „Steuern erlauben“ aus: ansehen ja, ändern nein
        store.Write(d => d.Settings.WebControl = false);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(http, "/api/spool", new { action = "empty", id = "a" })).StatusCode);
        Assert.Equal(350.5, store.Read(d => d.Spools[0].Remaining));
        store.Dispose();
    }

    // Wie der Browser: mit Content-Length, nicht in Stücken
    private static Task<HttpResponseMessage> Post(HttpClient http, string path, object body) =>
        http.PostAsync(path, new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));

    private static int FreePort()
    {
        var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try { return ((IPEndPoint)l.LocalEndpoint).Port; }
        finally { l.Stop(); }
    }
}
