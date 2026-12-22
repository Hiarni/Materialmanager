using Materialmanager.Data;
using Xunit;

namespace Materialmanager.Tests;

public sealed class BrandTests
{
    [Fact]
    public void BrandsFromSpoolsAreAddedOnce()
    {
        var d = new AppData();
        d.Spools.AddRange([new Spool { Brand = "Sunlu" }, new Spool { Brand = " sunlu " }, new Spool { Brand = "" }]);
        Assert.True(Inventory.SyncBrands(d));
        Assert.Equal("Sunlu", Assert.Single(d.Brands).Name);
        Assert.False(Inventory.SyncBrands(d));
    }

    [Fact]
    public void RenamingABrandRenamesItsSpoolsAndSpoolWeight()
    {
        var d = new AppData();
        var s = new Spool { Brand = "Esun" };
        d.Spools.Add(s);
        d.Brands.Add(new BrandInfo { Name = "Esun" });
        d.Settings.BrandSpoolWeights = new(StringComparer.OrdinalIgnoreCase) { ["Esun"] = 224 };

        Inventory.SaveBrandIn(d, "Esun", new BrandInfo { Name = "eSun" });

        Assert.Equal("eSun", s.Brand);
        Assert.Equal("eSun", Assert.Single(d.Brands).Name);
        Assert.Equal(224, d.Settings.BrandSpoolWeights["eSun"]);
    }

    [Fact]
    public void RenamingABrandThatOnlyStandsOnSpoolsRenamesTheSpools()
    {
        // z. B. nach dem Einspielen einer alten Sicherung oder einer Spule aus dem AMS
        var d = new AppData();
        var s = new Spool { Brand = "Sunlu" };
        d.Spools.Add(s);

        Inventory.SaveBrandIn(d, "Sunlu", new BrandInfo { Name = "SUNLU" });

        Assert.Equal("SUNLU", s.Brand);
        Assert.Equal("SUNLU", Assert.Single(d.Brands).Name);
    }

    [Fact]
    public void ANewBrandWithAnExistingNameIsRefused()
    {
        var d = new AppData();
        d.Brands.Add(new BrandInfo { Name = "Polymaker" });
        Assert.Throws<InvalidOperationException>(() => Inventory.SaveBrandIn(d, null, new BrandInfo { Name = "polymaker" }));
    }
}

public sealed class NozzleTests
{
    private static AppData Data(out Nozzle a, out Nozzle b)
    {
        var d = new AppData();
        d.Printers.Add(new PrinterConfig { Id = "p1", Name = "H3C" });
        a = new Nozzle { Number = 1 };
        b = new Nozzle { Number = 2 };
        d.Nozzles.AddRange([a, b]);
        return d;
    }

    [Fact]
    public void InstallingReplacesTheNozzleAtTheSamePosition()
    {
        var d = Data(out var a, out var b);
        Nozzles.InstallIn(d, a.Id, "p1", "links");
        Nozzles.InstallIn(d, b.Id, "p1", "Links");

        Assert.Equal("used", a.State);
        Assert.Null(a.PrinterId);
        Assert.Equal("installed", b.State);
        Assert.Equal("p1", b.PrinterId);
    }

    [Fact]
    public void RemovingAddsThePrintHoursSinceInstall()
    {
        var d = Data(out var a, out _);
        Nozzles.InstallIn(d, a.Id, "p1", "");
        a.InstalledAt = DateTime.Now.AddDays(-2).ToString("s");
        d.Jobs.Add(new PrintJob { PrinterId = "p1", StartedAt = DateTime.Now.AddDays(-1).ToString("s"), DurationSec = 5400 });
        d.Jobs.Add(new PrintJob { PrinterId = "p1", StartedAt = DateTime.Now.AddDays(-3).ToString("s"), DurationSec = 9999 });
        d.Jobs.Add(new PrintJob { PrinterId = "p2", StartedAt = DateTime.Now.AddHours(-1).ToString("s"), DurationSec = 9999 });

        Nozzles.RemoveIn(d, a.Id, "retired");

        Assert.Equal(1.5, a.Hours);
        Assert.Equal("retired", a.State);
        Assert.Contains(a.Log, e => e.Text.Contains("ausgemustert"));
    }
}
