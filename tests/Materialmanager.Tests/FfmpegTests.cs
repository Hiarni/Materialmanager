using Materialmanager.Util;
using Xunit;

namespace Materialmanager.Tests;

public sealed class FfmpegTests
{
    private const string Hash = "b9bbbb3a0000000000000000000000000000000000000000000000000000beef";

    private static string Mirror(string tag, string asset, string url, string? digest, bool prerelease = false) => $$"""
        { "tag_name": "{{tag}}", "draft": false, "prerelease": {{(prerelease ? "true" : "false")}},
          "assets": [ { "name": "{{asset}}", "browser_download_url": "{{url}}"{{(digest is null ? "" : $", \"digest\": \"{digest}\"")}} } ] }
        """;

    [Theory]
    [InlineData("9.1", 9, 1, 0)]
    [InlineData("8.0.1-full_build-www.gyan.dev", 8, 0, 1)]
    [InlineData("n7.1", 7, 1, 0)]
    [InlineData("9.1-essentials_build", 9, 1, 0)]
    public void ParsesVersions(string text, int a, int b, int c) =>
        Assert.Equal(new Version(a, b, c), Ffmpeg.ParseVersion(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("N-118000-g1234abcd")]
    public void RejectsVersionsWithoutNumbers(string? text) => Assert.Null(Ffmpeg.ParseVersion(text));

    [Fact]
    public void ReadsTheEssentialsAssetWithDigest()
    {
        var r = Ffmpeg.ParseMirror(Mirror("9.1", "ffmpeg-9.1-essentials_build.zip", "https://github.com/x/ff.zip", "sha256:" + Hash));
        Assert.NotNull(r);
        Assert.Equal("9.1", r!.Version);
        Assert.Equal(Hash, r.Sha256);
        Assert.Equal("9.1-essentials_build", r.Build);
    }

    [Theory]
    [InlineData("ffmpeg-9.1-full_build.zip", "https://github.com/x/ff.zip", "sha256:" + Hash)]   // falsche Variante
    [InlineData("ffmpeg-9.1-essentials_build.zip", "http://github.com/x/ff.zip", "sha256:" + Hash)] // kein https
    [InlineData("ffmpeg-9.1-essentials_build.zip", "https://github.com/x/ff.zip", null)]            // ohne Prüfsumme
    [InlineData("ffmpeg-9.1-essentials_build.zip", "https://github.com/x/ff.zip", "sha1:abcd")]     // falsche Prüfsumme
    public void RejectsUnsafeOrWrongAssets(string asset, string url, string? digest) =>
        Assert.Null(Ffmpeg.ParseMirror(Mirror("9.1", asset, url, digest)));

    [Fact]
    public void IgnoresPrereleasesAndBrokenJson()
    {
        Assert.Null(Ffmpeg.ParseMirror(Mirror("9.1", "ffmpeg-9.1-essentials_build.zip", "https://github.com/x/ff.zip", "sha256:" + Hash, prerelease: true)));
        Assert.Null(Ffmpeg.ParseMirror("{ kaputt"));
        Assert.Null(Ffmpeg.ParseMirror(Mirror("../9.1", "ffmpeg-../9.1-essentials_build.zip", "https://github.com/x/ff.zip", "sha256:" + Hash)));
    }

    [Fact]
    public void OffersOnlyNewerVersions()
    {
        var offer = new FfmpegRelease("9.1", new Uri("https://github.com/x/ff.zip"), Hash);
        Assert.True(Ffmpeg.IsNewer(offer, "8.0.1-essentials_build"));
        Assert.True(Ffmpeg.IsNewer(offer, null));
        Assert.False(Ffmpeg.IsNewer(offer, "9.1-essentials_build"));
        Assert.False(Ffmpeg.IsNewer(offer, "9.2-essentials_build"));
    }

    [Fact]
    public void ResolveUsesTheListItIsGiven()
    {
        // ein Pfad, den es nicht gibt: würde Resolve selbst suchen, käme er nie in die Auswahl
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "gibt-es-nicht", "ffmpeg.exe");
        var given = new List<FfmpegFound> { new(path, "99.0-full_build", "system") };
        var r = Ffmpeg.Resolve("auto", "", extract: false, given);
        Assert.Equal(path, r?.Path);
    }

    [Fact]
    public void AutoIgnoresFfmpegInFoldersAnyoneCanWrite()
    {
        // C:\ffmpeg kann jeder Benutzer anlegen: eine „neuere“ Datei dort wird automatisch nie gewählt
        var given = new List<FfmpegFound> { new(@"C:\ffmpeg\bin\ffmpeg.exe", "99.0-full_build", "system") };
        var r = Ffmpeg.Resolve("auto", "", extract: false, given);
        Assert.NotEqual(@"C:\ffmpeg\bin\ffmpeg.exe", r?.Path);
    }
}
