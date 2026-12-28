using System.IO.Compression;
using System.Text;

namespace Materialmanager.Files;

/// <summary>Kopf eines binären G-Codes von Prusa (.bgcode): Angaben zum Druck und Vorschaubilder. Der eigentliche G-Code
/// dahinter wird nicht gelesen. Aufbau: github.com/prusa3d/libbgcode, doc/specifications.md.</summary>
public static class BinaryGcode
{
    private const int MaxBlock = 16_000_000, MaxTotal = 32_000_000, MaxBlocks = 500;

    public sealed record Block(int Type, byte[] Data, int Format, int Width, int Height);

    /// <summary>Alle Blöcke vor dem ersten G-Code. Eine abgeschnittene Datei (nur der Anfang geladen) liefert, was da ist.</summary>
    public static List<Block> Head(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var r = new BinaryReader(fs);
        var blocks = new List<Block>();
        try
        {
            if (!r.ReadBytes(4).AsSpan().SequenceEqual("GCDE"u8)) throw new InvalidDataException("Keine gültige .bgcode-Datei.");
            r.ReadUInt32();
            var checksum = r.ReadUInt16() == 1 ? 4 : 0;
            var total = 0L;
            while (fs.Position + 8 <= fs.Length && blocks.Count < MaxBlocks)
            {
                int type = r.ReadUInt16(), compression = r.ReadUInt16();
                if (type == 1) break;   // ab hier nur noch G-Code
                long size = r.ReadUInt32(), stored = compression == 0 ? size : r.ReadUInt32();
                var (format, width, height) = (0, 0, 0);
                if (type == 5) (format, width, height) = (r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16());
                else r.ReadUInt16();
                if (stored > MaxBlock || size > MaxBlock) break;
                // Nur, was hier jemand liest: 2 Slicer, 3 Drucker, 4 Druck, 5 Vorschau
                if (type is < 2 or > 5) { fs.Seek(stored + checksum, SeekOrigin.Current); continue; }
                // Eine kleine Datei könnte sich sonst auf mehrere GB entpacken
                if ((total += size) > MaxTotal) break;
                var raw = r.ReadBytes((int)stored);
                if (raw.Length < stored) break;
                fs.Seek(checksum, SeekOrigin.Current);
                if (Unpack(raw, compression, (int)size) is { } data) blocks.Add(new(type, data, format, width, height));
            }
        }
        catch (EndOfStreamException) { }
        return blocks;
    }

    private static byte[]? Unpack(byte[] raw, int compression, int size)
    {
        if (compression == 0) return raw;
        if (compression != 1) return null;   // Heatshrink kommt nur beim G-Code selbst vor
        try
        {
            using var z = new ZLibStream(new MemoryStream(raw), CompressionMode.Decompress);
            var data = new byte[size];
            z.ReadExactly(data);
            return data;
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { return null; }
    }

    /// <summary>Angaben als Kommentarzeilen, wie sie im gewöhnlichen G-Code stehen.</summary>
    public static IEnumerable<string> Lines(string path)
    {
        var blocks = Head(path);
        if (blocks.Any(b => b.Type == 5)) yield return "; thumbnail begin";
        // Angaben zum Druck (4) zuerst, dann Drucker (3) und die Einstellungen des Slicers (2)
        foreach (var b in blocks.Where(b => b.Type is 2 or 3 or 4).OrderByDescending(b => b.Type))
            foreach (var line in Encoding.UTF8.GetString(b.Data).Split('\n'))
                if (line.Trim().Length > 0) yield return "; " + line.Trim();
    }

    /// <summary>Größtes Vorschaubild als PNG oder JPEG (Prusa legt für das Display auch QOI ab, das kann hier niemand anzeigen).</summary>
    public static byte[]? Thumbnail(string path) =>
        Head(path).Where(b => b.Type == 5 && b.Format is 0 or 1).OrderByDescending(b => b.Width * b.Height).FirstOrDefault()?.Data;
}
