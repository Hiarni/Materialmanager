using Materialmanager.Data;
using Xunit;

namespace Materialmanager.Tests;

/// <summary>Leere Refill-Spulen zählen von selbst mit: +1 beim Leerwerden, −1 beim neuen Refill, nie doppelt.</summary>
public class EmptySpoolCountTests
{
    private static Spool Add(AppData d, string brand, double weight = 250, string mount = "spool")
    {
        var s = new Spool { Brand = brand, SpoolWeight = weight, NetWeight = 1000, Remaining = 1000, Mount = mount };
        d.Spools.Add(s);
        return s;
    }

    [Fact]
    public void AnEmptiedSpoolCountsForItsBrandOnceAndIsTakenBackWithTheBooking()
    {
        var d = new AppData();
        var s = Add(d, "SUNLU", 165);
        Inventory.ConsumeIn(d, s.Id, 1000, "manual", "");
        var e = Assert.Single(d.EmptySpools);
        Assert.Equal(("SUNLU", 1, 165.0, true, "empty"), (e.Brand, e.Count, e.Weight, e.Reusable, s.Status));
        // Noch einmal leer gebucht, von Hand als leer markiert, archiviert: bleibt bei einer
        Inventory.ConsumeIn(d, s.Id, 10, "manual", "");
        Inventory.SetStatusIn(d, [s.Id], "empty");
        Inventory.SetStatusIn(d, [s.Id], "archived");
        Assert.Equal(1, e.Count);
        Inventory.SetStatusIn(d, [s.Id], "active");
        Assert.Equal((1, "empty"), (e.Count, s.Status));
        // Buchung zurückgenommen: wieder etwas drauf, also keine leere Spule mehr
        Inventory.DeleteUsageIn(d, d.Usage[0].Id, true);
        Assert.Equal((0, "active"), (e.Count, s.Status));
        Assert.Null(s.KeptIn);
    }

    [Fact]
    public void KeepingACountedSpoolOnlyArchivesIt()
    {
        var d = new AppData();
        var s = Add(d, "eSUN", 224);
        Inventory.ConsumeIn(d, s.Id, 1000, "manual", "");
        Shopping.KeepEmptyIn(d, s.Id);
        Assert.Equal((1, "archived"), (d.EmptySpools[0].Count, s.Status));
    }

    [Fact]
    public void ARefillTakesAnEmptySpoolAndGivesTheSameOneBack()
    {
        var d = new AppData();
        d.EmptySpools.Add(new EmptySpool { Brand = "SUNLU", Reusable = true, Count = 3, Weight = 165 });
        d.EmptySpools.Add(new EmptySpool { Brand = "Bambu Lab", Reusable = true, Count = 1, Weight = 250 });
        var a = Add(d, "Bambu Lab", mount: "refill");
        Assert.True(Inventory.TakeEmptyFor(d, a));
        Assert.Equal((3, 0), (d.EmptySpools[0].Count, d.EmptySpools[1].Count));
        // Keine von Bambu Lab mehr da: die von SUNLU gehören deren Refills
        Assert.False(Inventory.TakeEmptyFor(d, Add(d, "Bambu Lab", mount: "refill")));
        Assert.Equal(3, d.EmptySpools[0].Count);
        Inventory.ConsumeIn(d, a.Id, 1000, "manual", "");
        Assert.Equal((3, 1), (d.EmptySpools[0].Count, d.EmptySpools[1].Count));
        Assert.Equal(2, d.EmptySpools.Count);
        // Doch nicht leer: das Refill sitzt wieder auf seiner Spule
        Inventory.DeleteUsageIn(d, d.Usage[0].Id, true);
        Assert.Equal((0, d.EmptySpools[1].Id), (d.EmptySpools[1].Count, a.EmptyFrom));
    }

    [Fact]
    public void AFewGramsFromWeighingDoNotOpenASecondEntry()
    {
        var d = new AppData();
        foreach (var w in new[] { 250.0, 253, 247 }) Inventory.ConsumeIn(d, Add(d, "Bambu Lab", w).Id, 1000, "manual", "");
        Assert.Equal(3, Assert.Single(d.EmptySpools).Count);
        Shopping.AddEmptyBrandIn(d, "bambu lab", 250);
        Assert.Equal(4, Assert.Single(d.EmptySpools).Count);
    }

    [Fact]
    public void CountingByHandNeverLandsInAnEntryThatDoesNotFitRefills()
    {
        var d = new AppData();
        d.EmptySpools.Add(new EmptySpool { Brand = "Polymaker", Reusable = false, Count = 1, Weight = 220 });
        var e = Shopping.AddEmptyBrandIn(d, "Polymaker", 220);
        Assert.Equal((true, 1, 1), (e.Reusable, e.Count, d.EmptySpools[0].Count));
    }

    [Fact]
    public void ACountedSpoolBackFromTheArchiveIsNotCountedAgain()
    {
        var d = new AppData();
        var s = Add(d, "Bambu Lab");
        Inventory.ConsumeIn(d, s.Id, 1000, "manual", "");
        Assert.True(Inventory.TakeEmptyFor(d, Add(d, "Bambu Lab", mount: "refill")));   // das Refill sitzt jetzt darauf
        Inventory.SetStatusIn(d, [s.Id], "archived");
        Inventory.SetStatusIn(d, [s.Id], "active");
        Assert.Equal((0, "empty"), (d.EmptySpools[0].Count, s.Status));
    }

    [Fact]
    public void SavingAnEntryKeepsWhatWasCountedMeanwhile()
    {
        var d = new AppData();
        d.EmptySpools.Add(new EmptySpool { Id = "a", Name = "x", Brand = "SUNLU", Count = 3, Weight = 165 });
        EmptySpool Edited(int count) => new() { Id = "a", Name = "x", Brand = "SUNLU", Count = count, Weight = 165, Location = "Regal" };
        Assert.Equal((3, "Regal"), (Shopping.SaveEmptyIn(d, Edited(2), 2).Count, d.EmptySpools[0].Location));
        Assert.Equal(5, Shopping.SaveEmptyIn(d, Edited(5), 2).Count);   // von Hand geändert gilt
    }

    private static Spool Copy(Spool s) => System.Text.Json.JsonSerializer.Deserialize<Spool>(System.Text.Json.JsonSerializer.Serialize(s, Store.Json), Store.Json)!;

    [Fact]
    public void TheEditorCountsWhenTheRestGoesToZeroAndTakesItBack()
    {
        var d = new AppData();
        var s = Add(d, "SUNLU", 165);
        var edit = Copy(s);
        edit.Remaining = 0;
        edit = Inventory.SaveIn(d, edit, 1000, Copy(s));
        Assert.Equal((1, "empty"), (Assert.Single(d.EmptySpools).Count, edit.Status));
        var up = Copy(edit);
        up.Remaining = 300;
        up = Inventory.SaveIn(d, up, 0, Copy(edit));
        Assert.Equal((0, "active", (string?)null), (d.EmptySpools[0].Count, up.Status, up.KeptIn));
    }

    [Fact]
    public void WeighedInTheEditorWithTheSameResultStillCoversAnOpenPrint()
    {
        var d = new AppData();
        var s = Add(d, "SUNLU", 165);
        s.Remaining = 500;
        d.Jobs.Add(new PrintJob { Id = "j", Name = "Teil", Result = "finished", EndedAt = Now.Iso(DateTime.Now.AddMinutes(-5)) });
        Inventory.SaveIn(d, Copy(s), 500, Copy(s), weighed: true);
        Materialmanager.Printer.PrinterManager.BookIn(d, "j", [new JobFilament { Index = 1, SpoolId = s.Id, Grams = 50 }]);
        Assert.Equal(500, d.Spools[0].Remaining);
    }

    [Fact]
    public void ARefillEmptiedWhileTheEditorIsOpenIsCountedOnce()
    {
        var d = new AppData();
        d.EmptySpools.Add(new EmptySpool { Brand = "Bambu Lab", Reusable = true, Count = 1, Weight = 250 });
        var s = Add(d, "Bambu Lab", mount: "refill");
        Assert.True(Inventory.TakeEmptyFor(d, s));
        var opened = Copy(s);
        Inventory.ConsumeIn(d, s.Id, 1000, "manual", "");
        var edit = Copy(opened);
        edit.Notes = "x";
        edit = Inventory.SaveIn(d, edit, 1000, opened);
        Assert.Equal((1, "empty", 0.0, (string?)null), (d.EmptySpools[0].Count, edit.Status, edit.Remaining, edit.EmptyFrom));
    }

    [Fact]
    public void AKeptSpoolWithSomeLeftComesBackAndIsNoLongerCounted()
    {
        var d = new AppData();
        var s = Add(d, "eSUN", 224);
        s.Remaining = 100;
        Shopping.KeepEmptyIn(d, s.Id);
        Assert.Equal(1, d.EmptySpools[0].Count);
        Inventory.SetStatusIn(d, [s.Id], "active");
        Assert.Equal((0, "active", (string?)null), (d.EmptySpools[0].Count, s.Status, s.KeptIn));
    }

    [Fact]
    public void KeepingACountedSpoolWhoseEntryWasDeletedCountsItAgain()
    {
        var d = new AppData();
        var s = Add(d, "eSUN", 224);
        Inventory.ConsumeIn(d, s.Id, 1000, "manual", "");
        d.EmptySpools.Clear();
        Shopping.KeepEmptyIn(d, s.Id);
        Assert.Equal((1, s.KeptIn), (Assert.Single(d.EmptySpools).Count, d.EmptySpools[0].Id));
    }

    [Fact]
    public void AClearlyDifferentWeightIsAnotherKind()
    {
        var d = new AppData();
        foreach (var w in new[] { 250.0, 266 }) Inventory.ConsumeIn(d, Add(d, "Bambu Lab", w).Id, 1000, "manual", "");
        Assert.Equal([1, 1], d.EmptySpools.Select(e => e.Count));
    }

    [Fact]
    public void CountingCanBeSwitchedOff()
    {
        var d = new AppData();
        d.Settings.CountEmptySpools = false;
        var s = Add(d, "Polymaker");
        Inventory.ConsumeIn(d, s.Id, 1000, "manual", "");
        Assert.Empty(d.EmptySpools);
        Shopping.KeepEmptyIn(d, s.Id);
        Assert.Equal(1, d.EmptySpools[0].Count);
    }

    [Fact]
    public void AFavoriteStaysOneWhenTheBrandIsRenamed()
    {
        var d = new AppData();
        Add(d, "Sunlu");
        Inventory.SyncBrands(d);
        d.Brands[0].Favorite = true;
        Inventory.SaveBrandIn(d, "Sunlu", new BrandInfo { Name = "SUNLU", Favorite = true });
        var b = Assert.Single(d.Brands);
        Assert.Equal(("SUNLU", true), (b.Name, b.Favorite));
        Assert.Equal("SUNLU", d.Spools[0].Brand);
        var copy = System.Text.Json.JsonSerializer.Deserialize<BrandInfo>(System.Text.Json.JsonSerializer.Serialize(b, Store.Json), Store.Json)!;
        Assert.True(copy.Favorite);
    }

    [Fact]
    public void EditingANoteOfAnOverweightSpoolBooksNothing()
    {
        var d = new AppData();
        d.Spools.Add(new Spool { Id = "s", NetWeight = 1000, SpoolWeight = 250, Remaining = 2950 });
        var edited = System.Text.Json.JsonSerializer.Deserialize<Spool>(System.Text.Json.JsonSerializer.Serialize(d.Spools[0]))!;
        edited.Notes = "neu";
        Inventory.SaveIn(d, edited, 2950);
        Assert.Equal(2950, d.Spools[0].Remaining);
        Assert.Empty(d.Usage);
    }

    [Fact]
    public void ASpoolEnteredEmptyIsEmpty()
    {
        var d = new AppData();
        Assert.Equal("empty", Inventory.SaveIn(d, new Spool { Remaining = 0 }).Status);
        Assert.Equal("active", Inventory.SaveIn(d, new Spool { Remaining = 500 }).Status);
    }
}
