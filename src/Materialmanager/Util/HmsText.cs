using System.IO.Compression;
using System.Reflection;
using System.Text.Json;

namespace Materialmanager.Util;

/// <summary>
/// Klartext zu den Fehlercodes des Druckers (HMS und print_error), aus Bambu Labs eigener Liste.
/// Eine Fassung ist eingebaut; auf Wunsch wird sie gelegentlich online aufgefrischt und im Programmordner zwischengespeichert.
/// </summary>
public static class HmsText
{
    public const string Source = "https://e.bambulab.com/query.php?lang=de";
    private static readonly string CacheFile = Path.Combine(AppPaths.Local, "hms-de.json");
    private static readonly object Gate = new();
    private static Table? _table;

    public sealed class Table
    {
        public long? Ver { get; set; }
        public Dictionary<string, string> Hms { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Err { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private static Table Current
    {
        get
        {
            lock (Gate) return _table ??= Load();
        }
    }

    public static long? Version => Current.Ver;
    public static int Count => Current.Hms.Count + Current.Err.Count;

    /// <summary>Schlüssel wie in Bambus Liste: attr und code je 8 Hex-Stellen.</summary>
    public static string Key(long attr, long code) => $"{attr & 0xFFFFFFFF:X8}{code & 0xFFFFFFFF:X8}";

    public static string? ForHms(long attr, long code) => Current.Hms.GetValueOrDefault(Key(attr, code));

    public static string? ForError(int printError) =>
        printError == 0 ? null : Current.Err.GetValueOrDefault($"{(uint)printError:X8}");

    /// <summary>fatal | serious | common | info | unknown, aus den oberen 16 Bit des Codes.</summary>
    public static string Severity(long code) => (code >> 16) switch
    {
        1 => "fatal",
        2 => "serious",
        3 => "common",
        4 => "info",
        _ => "unknown",
    };

    private static Table Load()
    {
        try
        {
            if (File.Exists(CacheFile))
            {
                var cached = Parse(File.ReadAllText(CacheFile));
                if (cached.Hms.Count > 100) return cached;
            }
        }
        catch (Exception ex) { Log.Error("HMS", ex); }
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("hms-de.json.gz");
            if (s != null)
            {
                using var gz = new GZipStream(s, CompressionMode.Decompress);
                using var r = new StreamReader(gz);
                return Parse(r.ReadToEnd());
            }
        }
        catch (Exception ex) { Log.Error("HMS", ex); }
        return new Table();
    }

    /// <summary>Eingebautes Format {ver, hms:{}, err:{}} oder Bambus Antwort {data:{device_hms:{de:[]}, device_error:{de:[]}}}.</summary>
    public static Table Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var t = new Table();
        if (root.TryGetProperty("data", out var data))
        {
            if (root.TryGetProperty("ver", out var v) && v.TryGetInt64(out var ver)) t.Ver = ver;
            Fill(t.Hms, data, "device_hms");
            Fill(t.Err, data, "device_error");
            return t;
        }
        if (root.TryGetProperty("ver", out var v2) && v2.TryGetInt64(out var ver2)) t.Ver = ver2;
        foreach (var (name, target) in new[] { ("hms", t.Hms), ("err", t.Err) })
            if (root.TryGetProperty(name, out var map) && map.ValueKind == JsonValueKind.Object)
                foreach (var p in map.EnumerateObject())
                    if (p.Value.GetString() is { Length: > 0 } text) target[p.Name] = text;
        return t;
    }

    private static void Fill(Dictionary<string, string> target, JsonElement data, string group)
    {
        if (!data.TryGetProperty(group, out var g) || !g.TryGetProperty("de", out var list) || list.ValueKind != JsonValueKind.Array) return;
        foreach (var e in list.EnumerateArray())
        {
            var code = e.TryGetProperty("ecode", out var c) ? c.GetString() : null;
            var text = e.TryGetProperty("intro", out var i) ? i.GetString()?.Trim() : null;
            if (!string.IsNullOrEmpty(code) && !string.IsNullOrEmpty(text)) target[code] = text;
        }
    }

    /// <summary>Lädt Bambus aktuelle Liste. Nur übernommen, wenn sie vollständig aussieht.</summary>
    public static async Task<int> RefreshAsync(HttpClient http, CancellationToken ct = default)
    {
        var json = await http.GetStringAsync(Source, ct);
        var t = Parse(json);
        if (t.Hms.Count < 100) throw new InvalidDataException("Bambu Lab hat keine vollständige Fehlerliste geliefert.");
        var compact = JsonSerializer.Serialize(new { ver = t.Ver, hms = t.Hms, err = t.Err });
        var tmp = CacheFile + ".tmp";
        await File.WriteAllTextAsync(tmp, compact, ct);
        File.Move(tmp, CacheFile, true);
        lock (Gate) _table = t;
        return t.Hms.Count + t.Err.Count;
    }
}
