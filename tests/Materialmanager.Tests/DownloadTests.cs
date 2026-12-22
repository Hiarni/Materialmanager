using Materialmanager.Files;
using Xunit;

namespace Materialmanager.Tests;

public sealed class DownloadTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mm-dl-" + Guid.NewGuid().ToString("N")[..6]);

    public DownloadTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void FirefoxPlaceholderCountsAsUnfinished()
    {
        // Firefox legt beim Start eine leere Datei mit dem fertigen Namen an und schreibt in name.part
        var file = Path.Combine(_dir, "Box.3mf");
        File.WriteAllBytes(file, []);
        File.WriteAllBytes(file + ".part", [1, 2, 3]);
        Assert.True(Library.IsUnfinishedDownload(file));

        // Am Ende ersetzt Firefox den Platzhalter durch die fertige Datei
        File.Delete(file);
        File.Move(file + ".part", file);
        Assert.False(Library.IsUnfinishedDownload(file));
    }

    [Fact]
    public void EmptyFileCountsAsUnfinished()
    {
        var file = Path.Combine(_dir, "Leer.stl");
        File.WriteAllBytes(file, []);
        Assert.True(Library.IsUnfinishedDownload(file));
    }
}
