using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Materialmanager.Bridge;
using Materialmanager.Data;
using Materialmanager.Util;
using Xunit;

namespace Materialmanager.Tests;

public sealed class ChangelogTests
{
    [Fact]
    public void ParsesVersionsPointsAndFixRows()
    {
        var md = """
            <div align="center"># Änderungen</div>

            ## 0.2.0

            - Programm-Update
            - **Seitenleiste** einklappbar ([mehr](x.md))

            | Bereich | Was jetzt besser ist |
            |:--|:--|
            | <picture><img src="a.svg" alt="Updates"></picture> | Prüfung hängt nicht mehr |

            ## 0.1.0

            - Erste Version
            """;
        var list = Changelog.Parse(md);
        Assert.Equal(2, list.Count);
        Assert.Equal("0.2.0", list[0].Version);
        Assert.Equal(["Programm-Update", "Seitenleiste einklappbar (mehr)"], list[0].Points);
        Assert.Equal(["Prüfung hängt nicht mehr"], list[0].Fixes);
        Assert.Equal(["Erste Version"], list[1].Points);
    }

    [Fact]
    public void NewsTakesOnlyGermanSection()
    {
        var notes = "### 🇩🇪 Deutsch\n* Neu A\n* Neu B\n### 🇬🇧 English\n* New A\n";
        Assert.Equal(["Neu A", "Neu B"], Changelog.News(notes));
    }

    [Fact]
    public void NewsInEnglishTakesTheEnglishSection()
    {
        var notes = "### 🇩🇪 Deutsch\n* Neu A\n* Neu B\n### 🇬🇧 English\n* New A\n";
        Assert.Equal(["New A"], Changelog.News(notes, en: true));
    }

    [Fact]
    public void EmbeddedChangelogMatchesAssemblyVersion()
    {
        var list = Changelog.Load();
        Assert.NotEmpty(list);
        Assert.Equal(AppUpdate.Current.ToString(3), list[0].Version);
    }
}

public sealed class UpdateTests
{
    private static string Release(string tag, string asset, string sha, string notes) => JsonSerializer.Serialize(new
    {
        tag_name = tag,
        draft = false,
        prerelease = false,
        html_url = "https://github.com/x/y/releases/tag/" + tag,
        body = notes,
        assets = new[] { new { name = asset, browser_download_url = "https://example.invalid/" + asset, digest = "sha256:" + sha } },
    });

    [Fact]
    public void UnsignedReleaseIsNotInstallable()
    {
        var sha = new string('a', 64);
        var r = AppUpdate.Parse(Release("v0.3.0", "Materialmanager-v0.3.0-Portable-win-x64.zip", sha, "* Neu"));
        Assert.NotNull(r);
        Assert.Equal(new Version(0, 3, 0), r!.Version);
        Assert.False(r.Signed);
    }

    [Fact]
    public void SignatureMustMatchKeyAndPackage()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        var asset = "Materialmanager-v0.3.0-Portable-win-x64.zip";
        var sha = new string('b', 64);
        var sig = Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes($"{asset}\n{sha}"), HashAlgorithmName.SHA256));
        var notes = $"* Neu\n<!-- gimbo-signature\n{asset} {sig}\n-->";

        Assert.True(AppUpdate.Parse(Release("v0.3.0", asset, sha, notes), pub)!.Signed);
        // andere Prüfsumme (ausgetauschtes Paket): ungültig
        Assert.False(AppUpdate.Parse(Release("v0.3.0", asset, new string('c', 64), notes), pub)!.Signed);
        // altes signiertes Paket unter einem neuen Tag: ungültig
        Assert.False(AppUpdate.Parse(Release("v0.4.0", asset, sha, notes), pub)!.Signed);
        // fremder Schlüssel: ungültig
        Assert.False(AppUpdate.Parse(Release("v0.3.0", asset, sha, notes))!.Signed);
    }

    [Fact]
    public void DraftsAndPrereleasesAreIgnored()
    {
        var json = Release("v9.0.0", "a-v9.0.0.zip", new string('a', 64), "").Replace("\"prerelease\":false", "\"prerelease\":true");
        Assert.Null(AppUpdate.Parse(json));
    }
}

public sealed class QuietAndMaintenanceTests
{
    [Theory]
    [InlineData("23:30", "22:00", "07:00", true)]
    [InlineData("06:59", "22:00", "07:00", true)]
    [InlineData("07:00", "22:00", "07:00", false)]
    [InlineData("12:00", "22:00", "07:00", false)]
    [InlineData("13:00", "12:00", "14:00", true)]
    [InlineData("13:00", "12:00", "12:00", false)]
    [InlineData("13:00", "kaputt", "14:00", false)]
    public void QuietTimeWorksAcrossMidnight(string now, string from, string to, bool quiet) =>
        Assert.Equal(quiet, AppHost.InQuietTime(TimeSpan.Parse(now), from, to));

    [Fact]
    public void MaintenanceIsDueByHoursOrDays()
    {
        var d = new AppData();
        d.Jobs.Add(new PrintJob { PrinterId = "p1", DurationSec = 3600 * 60, Result = "finished" });
        d.Jobs.Add(new PrintJob { PrinterId = "p2", DurationSec = 3600 * 500, Result = "finished" });
        var byHours = new MaintTask { PrinterId = "p1", EveryHours = 50, DoneHours = 0, DoneAt = DateTime.Now.ToString("s") };
        var notYet = new MaintTask { PrinterId = "p1", EveryHours = 50, DoneHours = 20, DoneAt = DateTime.Now.ToString("s") };
        var byDays = new MaintTask { PrinterId = "p1", EveryDays = 30, DoneHours = 60, DoneAt = DateTime.Now.AddDays(-31).ToString("s") };

        Assert.True(Maintenance.Evaluate(d, byHours).Due);
        var s = Maintenance.Evaluate(d, notYet);
        Assert.False(s.Due);
        Assert.Equal(40, s.HoursSince);   // nur Stunden dieses Druckers
        Assert.True(Maintenance.Evaluate(d, byDays).Due);
    }

    [Fact]
    public void EmptyingASpoolLogsOnce()
    {
        var d = new AppData();
        var s = new Spool { Id = "s1", Remaining = 10, NetWeight = 1000 };
        d.Spools.Add(s);
        Inventory.ConsumeIn(d, "s1", 10, "manual", "");
        Inventory.ConsumeIn(d, "s1", 5, "manual", "");
        Assert.Equal("empty", s.Status);
        Assert.Single(s.Log, e => e.Text == "Als leer markiert");
    }
}
