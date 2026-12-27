using Materialmanager.Util;
using Xunit;

namespace Materialmanager.Tests;

public sealed class FfmpegTests
{
    private const string Hash = "b9bbbb3a0000000000000000000000000000000000000000000000000000beef";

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
    public void ReadsTheApprovedVersion()
    {
        var r = Ffmpeg.ParsePinned($$"""{ "version": "9.1", "sha256": "{{Hash.ToUpperInvariant()}}" }""");
        Assert.Equal(("9.1", Hash, "9.1-essentials_build"), (r!.Version, r.Sha256, r.Build));
        Assert.Equal("https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip", r.ZipUrl.AbsoluteUri);
    }

    [Theory]
    [InlineData("9.1", null)]                 // ohne Prüfsumme
    [InlineData("9.1", "abcd")]               // zu kurz
    [InlineData("9.1", "z9bbbb3a0000000000000000000000000000000000000000000000000000beef")]
    [InlineData("../9.1", Hash)]              // zeigt auf einen anderen Ordner
    [InlineData("9.1/../../x", Hash)]
    [InlineData("9.1\n", Hash)]
    [InlineData("", Hash)]
    public void RejectsBrokenApprovals(string version, string? sha) =>
        Assert.Null(Ffmpeg.ParsePinned(System.Text.Json.JsonSerializer.Serialize(new { version, sha256 = sha })));

    [Fact]
    public void RejectsBrokenJson()
    {
        Assert.Null(Ffmpeg.ParsePinned("{ kaputt"));
        Assert.Null(Ffmpeg.ParsePinned("[]"));
    }

    [Fact]
    public void TheFileInTheRepoIsValid()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ffmpeg-version.json"))) dir = dir.Parent;
        Assert.NotNull(Ffmpeg.ParsePinned(File.ReadAllText(Path.Combine(dir!.FullName, "ffmpeg-version.json"))));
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
