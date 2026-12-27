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
    /// <summary>Liste in der Sprache der Oberfläche (Deutsch oder Englisch).</summary>
    private static string Lang => Tr.En ? "en" : "de";
    private static string CacheFile(string lang) => Path.Combine(AppPaths.Local, $"hms-{lang}.json");
    private static readonly object Gate = new();
    private static readonly Dictionary<string, Table> Tables = [];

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
            var lang = Lang;
            lock (Gate)
            {
                if (!Tables.TryGetValue(lang, out var t)) Tables[lang] = t = Load(lang);
                return t;
            }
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

    private static Table Load(string lang)
    {
        Table? cached = null;
        try
        {
            if (File.Exists(CacheFile(lang))) cached = Parse(File.ReadAllText(CacheFile(lang)), lang);
        }
        catch (Exception ex) { Log.Error("HMS", ex); }
        return Pick(cached, BuiltIn(lang));
    }

    /// <summary>Die geladene Liste gilt, außer ein Programm-Update hat eine neuere mitgebracht.</summary>
    public static Table Pick(Table? cached, Table builtIn) =>
        cached is { Hms.Count: > 100 } && (cached.Ver ?? 0) >= (builtIn.Ver ?? 0) ? cached : builtIn;

    private static Table BuiltIn(string lang)
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream($"hms-{lang}.json.gz");
            if (s != null)
            {
                using var gz = new GZipStream(s, CompressionMode.Decompress);
                using var r = new StreamReader(gz);
                return Parse(r.ReadToEnd(), lang);
            }
        }
        catch (Exception ex) { Log.Error("HMS", ex); }
        return new Table();
    }

    /// <summary>Eingebautes Format {ver, hms:{}, err:{}} oder Bambus Antwort {data:{device_hms:{de:[]}, device_error:{de:[]}}}.</summary>
    public static Table Parse(string json, string lang = "de")
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var t = new Table();
        if (root.TryGetProperty("data", out var data))
        {
            if (root.TryGetProperty("ver", out var v) && v.TryGetInt64(out var ver)) t.Ver = ver;
            Fill(t.Hms, data, "device_hms", lang);
            Fill(t.Err, data, "device_error", lang);
            return t;
        }
        if (root.TryGetProperty("ver", out var v2) && v2.TryGetInt64(out var ver2)) t.Ver = ver2;
        foreach (var (name, target) in new[] { ("hms", t.Hms), ("err", t.Err) })
            if (root.TryGetProperty(name, out var map) && map.ValueKind == JsonValueKind.Object)
                foreach (var p in map.EnumerateObject())
                    if (p.Value.GetString() is { Length: > 0 } text) target[p.Name] = text;
        return t;
    }

    private static void Fill(Dictionary<string, string> target, JsonElement data, string group, string lang)
    {
        if (!data.TryGetProperty(group, out var g) || !g.TryGetProperty(lang, out var list) || list.ValueKind != JsonValueKind.Array) return;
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
        var lang = Lang;
        var json = await http.GetStringAsync($"https://e.bambulab.com/query.php?lang={lang}", ct);
        var t = Parse(json, lang);
        if (t.Hms.Count < 100) throw new InvalidDataException(Tr.T("Bambu Lab hat keine vollständige Fehlerliste geliefert.", "Bambu Lab did not return a complete error list."));
        var compact = JsonSerializer.Serialize(new { ver = t.Ver, hms = t.Hms, err = t.Err });
        var tmp = CacheFile(lang) + ".tmp";
        await File.WriteAllTextAsync(tmp, compact, ct);
        File.Move(tmp, CacheFile(lang), true);
        lock (Gate) Tables[lang] = t;
        return t.Hms.Count + t.Err.Count;
    }
}
