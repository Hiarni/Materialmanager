namespace Materialmanager.Data;

public sealed record MaterialInfo(string Name, string Family, double Density, int NozzleMin, int NozzleMax, int BedMin, int BedMax, string GenericIdx, int DryTemp, int DryHours, string Note);

/// <summary>Eingebaute Richtwerte. Alles lokal, keine Online-Datenbank nötig.</summary>
public static class Catalog
{
    public static readonly List<MaterialInfo> Materials =
    [
        new("PLA", "PLA", 1.24, 190, 230, 45, 65, "GFL99", 55, 8, "Einfach zu drucken, steif, nicht hitzefest"),
        new("PLA+", "PLA", 1.24, 200, 230, 45, 65, "GFL99", 55, 8, "Zäher als Standard-PLA"),
        new("PLA Matte", "PLA", 1.32, 190, 230, 45, 65, "GFL99", 55, 8, "Matte Oberfläche"),
        new("PLA Silk", "PLA", 1.24, 200, 230, 45, 65, "GFL99", 55, 8, "Seidenglanz, etwas spröder"),
        new("PLA-CF", "PLA", 1.30, 210, 240, 45, 65, "GFL99", 55, 8, "Gehärtete Düse nötig"),
        new("PETG", "PETG", 1.27, 230, 260, 65, 80, "GFG99", 65, 8, "Zäh, chemikalienbeständig, zieht Fäden"),
        new("PETG-CF", "PETG", 1.30, 240, 270, 65, 80, "GFG99", 65, 8, "Gehärtete Düse nötig"),
        new("ABS", "ABS", 1.04, 240, 270, 90, 100, "GFB99", 80, 8, "Gehäuse empfohlen, riecht"),
        new("ASA", "ASA", 1.07, 240, 270, 90, 100, "GFB98", 80, 8, "UV-beständig, Gehäuse empfohlen"),
        new("TPU", "TPU", 1.21, 200, 240, 30, 50, "GFU99", 70, 8, "Flexibel, langsam drucken"),
        new("PA", "PA", 1.14, 260, 290, 80, 100, "GFN99", 80, 12, "Nylon, sehr feuchteempfindlich"),
        new("PA-CF", "PA", 1.25, 270, 300, 80, 100, "GFN99", 80, 12, "Gehärtete Düse nötig, trocknen"),
        new("PC", "PC", 1.20, 260, 290, 100, 110, "GFC99", 80, 8, "Sehr hitzefest, Gehäuse nötig"),
        new("PVA", "Stütz", 1.23, 190, 220, 45, 60, "GFS99", 50, 8, "Wasserlöslich, trocken lagern"),
        new("HIPS", "Stütz", 1.04, 230, 250, 90, 100, "GFB99", 70, 8, "Stützmaterial für ABS"),
        new("PET", "PETG", 1.38, 230, 260, 65, 80, "GFG99", 65, 8, ""),
        new("PP", "PP", 0.90, 220, 250, 80, 100, "GFL99", 70, 8, "Spezielle Druckplatte nötig"),
        new("PCTG", "PETG", 1.23, 240, 270, 65, 80, "GFG99", 65, 8, "Zäher als PETG"),
        new("PET-CF", "PETG", 1.29, 260, 290, 80, 100, "GFG99", 80, 8, "Gehärtete Düse nötig"),
        new("PAHT-CF", "PA", 1.06, 260, 290, 80, 100, "GFN99", 80, 12, "Gehärtete Düse nötig, trocknen"),
        new("PA6-CF", "PA", 1.25, 270, 300, 80, 100, "GFN99", 80, 12, "Gehärtete Düse nötig, trocknen"),
        new("PA6-GF", "PA", 1.21, 270, 300, 80, 100, "GFN99", 80, 12, "Gehärtete Düse nötig, trocknen"),
        new("PPA-CF", "PA", 1.26, 290, 320, 100, 120, "GFN99", 80, 12, "Gehärtete Düse und Gehäuse nötig"),
        new("PPS-CF", "PPS", 1.26, 310, 340, 100, 120, "GFN99", 80, 12, "Gehärtete Düse und Gehäuse nötig"),
    ];

    // Grundmaterialien, längste zuerst (wie match.ts in der Oberfläche): PETG ist kein PET, PPA kein PP
    public static readonly string[] Families = ["PETG", "PCTG", "PET", "PLA", "ABS", "ASA", "PAHT", "PA12", "PA6", "PA", "PC", "TPU", "PVA", "BVOH", "HIPS", "PPS", "PPA", "PP", "PVB", "PE"];

    // Nylon-Sorten ohne eigenen Katalogeintrag (PA12, PA6, PAHT) bekommen die Werte von PA
    private static string? CatalogFamily(string? f) => f is "PA6" or "PA12" or "PAHT" ? "PA" : f;

    /// <summary>Grundmaterial am ersten Wort („PET-GF“ → PET, nicht „PETG“ aus dem zusammengeschriebenen Namen).</summary>
    public static string? FamilyOf(string material)
    {
        var first = material.ToUpperInvariant().Trim().Split([' ', '-', '/'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        return Families.FirstOrDefault(f => first.StartsWith(f, StringComparison.Ordinal));
    }

    public static MaterialInfo? Find(string material)
    {
        if (string.IsNullOrWhiteSpace(material)) return null;
        var m = Materials.FirstOrDefault(x => x.Name.Equals(material, StringComparison.OrdinalIgnoreCase));
        if (m != null) return m;
        var n = material.ToUpperInvariant().Replace(" ", "").Replace("-", "");
        var family = CatalogFamily(FamilyOf(material));
        // Längster passender Anfang, aber nur im selben Grundmaterial: „PPA-CF“ ist kein „PP“
        return Materials.OrderByDescending(x => x.Name.Length)
            .FirstOrDefault(x => n.StartsWith(x.Name.ToUpperInvariant().Replace(" ", "").Replace("-", ""), StringComparison.Ordinal)
                && (family == null || CatalogFamily(FamilyOf(x.Name)) == family));
    }

    /// <summary>Generische Filament-ID für das AMS (der Drucker zeigt sonst „Unbekannt“).</summary>
    public static string GenericIdx(string material) => Find(material)?.GenericIdx ?? "GFL99";

    private static readonly (string Name, string Hex)[] Named =
    [
        ("Weiß", "#FFFFFF"), ("Elfenbein", "#F2EAD3"), ("Schwarz", "#000000"), ("Anthrazit", "#3A3D42"), ("Grau", "#8E9089"),
        ("Hellgrau", "#C8C8C8"), ("Silber", "#A6A9AA"), ("Rot", "#C12E1F"), ("Dunkelrot", "#8B1A1A"), ("Orange", "#FF6A13"),
        ("Gelb", "#F4D53F"), ("Gold", "#E4BD68"), ("Beige", "#D9C8A9"), ("Braun", "#7D5A44"), ("Grün", "#00AE42"),
        ("Dunkelgrün", "#1F5D3A"), ("Mintgrün", "#91E3B5"), ("Oliv", "#6B6F3A"), ("Türkis", "#00B1B7"), ("Hellblau", "#8BD5EE"),
        ("Blau", "#0A2989"), ("Kobaltblau", "#0047BB"), ("Marineblau", "#1B2A4A"), ("Violett", "#5E43B7"), ("Lila", "#9B59B6"),
        ("Pink", "#F55A74"), ("Rosa", "#F5B6CD"), ("Magenta", "#EC008C"), ("Bronze", "#847D48"), ("Kupfer", "#B87333"),
        ("Transparent", "#E8EEF2"), ("Hautfarbe", "#F0C7A8"), ("Sand", "#D4B98C"), ("Petrol", "#1F6F78"), ("Bordeaux", "#5C1A2A"),
    ];

    public static string ColorName(string hex)
    {
        if (!TryRgb(hex, out var c)) return "";
        return Named.OrderBy(n => TryRgb(n.Hex, out var o) ? Dist(c, o) : double.MaxValue).First().Name;
    }

    public static double ColorDistance(string a, string b)
    {
        if (!TryRgb(a, out var x) || !TryRgb(b, out var y)) return 500;
        return Dist(x, y);
    }

    // "Redmean"-Näherung an die wahrgenommene Farbdistanz, Ergebnis ungefähr 0..765
    private static double Dist((int r, int g, int b) a, (int r, int g, int b) b)
    {
        double rm = (a.r + b.r) / 2.0;
        int dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b;
        return Math.Sqrt((2 + rm / 256) * dr * dr + 4 * dg * dg + (2 + (255 - rm) / 256) * db * db) / 3.0;
    }

    private static bool TryRgb(string hex, out (int r, int g, int b) c)
    {
        c = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        hex = hex.Trim().TrimStart('#');
        if (hex.Length < 6) return false;
        try
        {
            c = (Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex[2..4], 16), Convert.ToInt32(hex[4..6], 16));
            return true;
        }
        catch { return false; }
    }
}
