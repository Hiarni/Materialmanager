using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Materialmanager.Files;

public sealed class FilamentUse
{
    public int Id { get; set; }
    public string Type { get; set; } = "";
    public string Color { get; set; } = "#888888";
    public double Grams { get; set; }
    public double Meters { get; set; }
    public string? TrayInfoIdx { get; set; }
}

public sealed class PlateInfo
{
    public int Index { get; set; }
    public string? Name { get; set; }
    public bool Thumb { get; set; }
    public bool Sliced { get; set; }
    public int? PrintSec { get; set; }
    public double? Grams { get; set; }
    public int Objects { get; set; }
    public List<FilamentUse> Filaments { get; set; } = [];
}

public sealed record PlateObject(int Id, string Name);

public sealed class ModelInfo
{
    public string Kind { get; set; } = "other";
    /// <summary>Lesefehler durch Netz, Sperre oder Zugriff: beim nächsten Mal neu versuchen, nie merken.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Transient { get; set; }
    public string? Title { get; set; }
    public string? Designer { get; set; }
    public string? Application { get; set; }
    public string? PrinterModel { get; set; }
    public string? Nozzle { get; set; }
    public string? LayerHeight { get; set; }
    public bool Sliced { get; set; }
    public int? PrintSec { get; set; }
    public double? Grams { get; set; }
    public bool HasThumb { get; set; }
    public List<PlateInfo> Plates { get; set; } = [];
    public List<FilamentUse> Filaments { get; set; } = [];
    public string? Error { get; set; }
}

/// <summary>Liest 3MF (Bambu Studio, Orca, Prusa), G-Code, STL und OBJ ohne fremde Bibliotheken.</summary>
public static class ModelReader
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string KindOf(string path)
    {
        var n = path.ToLowerInvariant();
        if (n.EndsWith(".gcode.3mf") || n.EndsWith(".3mf")) return "3mf";
        if (n.EndsWith(".stl")) return "stl";
        if (n.EndsWith(".obj")) return "obj";
        if (n.EndsWith(".step") || n.EndsWith(".stp")) return "step";
        if (n.EndsWith(".gcode") || n.EndsWith(".bgcode")) return "gcode";
        if (n.EndsWith(".f3d") || n.EndsWith(".scad") || n.EndsWith(".blend")) return "cad";
        if (n.EndsWith(".png") || n.EndsWith(".jpg") || n.EndsWith(".jpeg") || n.EndsWith(".webp")) return "image";
        if (n.EndsWith(".zip")) return "zip";
        if (n.EndsWith(".pdf")) return "pdf";
        return "other";
    }

    public static bool IsModelFile(string path) => KindOf(path) is "3mf" or "stl" or "obj" or "step" or "gcode" or "cad";

    /// <summary>Objekte einer geslicten Platte (identify_id und Name) für „Objekte überspringen“.</summary>
    public static List<PlateObject> PlateObjects(string path, int plate)
    {
        using var zip = ZipFile.OpenRead(path);
        var e = zip.GetEntry("Metadata/slice_info.config");
        if (e == null) return [];
        using var s = e.Open();
        var x = XDocument.Load(s);
        var plates = x.Descendants("plate").ToList();
        // Nur bei einer einzigen Platte auf sie ausweichen; sonst lieber nichts als die Objekte einer anderen Platte
        var p = plates.FirstOrDefault(pl =>
            pl.Elements("metadata").Any(m => (string?)m.Attribute("key") == "index" && (string?)m.Attribute("value") == plate.ToString()))
            ?? (plates.Count == 1 ? plates[0] : null);
        if (p == null) return [];
        return p.Elements("object")
            .Select(o => (Id: ToInt((string?)o.Attribute("identify_id")), Name: (string?)o.Attribute("name") ?? ""))
            .Where(o => o.Id != null)
            .Select(o => new PlateObject(o.Id!.Value, o.Name))
            .ToList();
    }

    public static ModelInfo Read(string path)
    {
        var info = new ModelInfo { Kind = KindOf(path) };
        try
        {
            switch (info.Kind)
            {
                case "3mf": Read3mf(path, info); break;
                case "gcode": ReadGcode(path, info); break;
                case "image": info.HasThumb = true; break;
            }
        }
        catch (Exception ex)
        {
            info.Error = ex.Message;
            info.Transient = IsIo(ex);
        }
        return info;
    }

    // Netz weg, Virenscanner hält die Datei, Zugriff verweigert: kein Fehler der Datei selbst.
    // Innere Teile schlucken nur Fehler im Inhalt, damit ein Aussetzer nicht als „nicht geslict“ hängen bleibt.
    private static bool IsIo(Exception e) => e is IOException or UnauthorizedAccessException;

    // ---------------------------------------------------------------- 3MF

    private static void Read3mf(string path, ModelInfo info)
    {
        using var zip = ZipFile.OpenRead(path);
        var entries = zip.Entries.ToDictionary(e => e.FullName.TrimStart('/'), StringComparer.OrdinalIgnoreCase);

        // Metadaten aus dem Hauptmodell (Titel, Designer, Programm)
        if (entries.TryGetValue("3D/3dmodel.model", out var model))
        {
            try
            {
                using var s = model.Open();
                using var xr = XmlReader.Create(s, new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore });
                // ReadElementContentAsString steht danach schon auf dem nächsten Element: dort nicht noch einmal weiterlesen,
                // sonst fehlt jeder zweite Eintrag
                var more = xr.Read();
                while (more && !xr.EOF)
                {
                    if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "metadata")
                    {
                        var name = xr.GetAttribute("name");
                        var val = xr.ReadElementContentAsString().Trim();
                        switch (name)
                        {
                            case "Title": if (val.Length > 0) info.Title = val; break;
                            case "Designer": if (val.Length > 0) info.Designer = val; break;
                            case "Application": info.Application = val; break;
                        }
                        continue;
                    }
                    if (xr.NodeType == XmlNodeType.Element && xr.LocalName is "resources" or "build") break; // Metadaten stehen immer vorne
                    more = xr.Read();
                }
            }
            catch (Exception e) when (!IsIo(e)) { }
        }

        // Projekt-Einstellungen (Bambu/Orca): Filamentfarben, Typen, Drucker
        if (entries.TryGetValue("Metadata/project_settings.config", out var proj))
        {
            try
            {
                using var s = proj.Open();
                using var doc = JsonDocument.Parse(s);
                var r = doc.RootElement;
                var colors = StrList(r, "filament_colour");
                var types = StrList(r, "filament_type");
                var ids = StrList(r, "filament_ids");
                for (int i = 0; i < Math.Max(colors.Count, types.Count); i++)
                {
                    info.Filaments.Add(new FilamentUse
                    {
                        Id = i + 1,
                        Color = NormColor(i < colors.Count ? colors[i] : "#888888"),
                        Type = i < types.Count ? types[i] : "",
                        TrayInfoIdx = i < ids.Count ? ids[i] : null,
                    });
                }
                info.PrinterModel ??= Str(r, "printer_model");
                info.LayerHeight ??= Str(r, "layer_height");
                var noz = StrList(r, "nozzle_diameter");
                // Alle Düsen (H2D/H2C/H3C haben zwei Extruder, die verschieden bestückt sein können)
                if (noz.Count > 0) info.Nozzle = string.Join(",", noz.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct());
            }
            catch (Exception e) when (!IsIo(e)) { }
        }

        // Geslicte Platten: Zeit, Gewicht, Filament je Platte
        if (entries.TryGetValue("Metadata/slice_info.config", out var slice))
        {
            try
            {
                using var s = slice.Open();
                var x = XDocument.Load(s);
                foreach (var plate in x.Descendants("plate"))
                {
                    var meta = plate.Elements("metadata").ToDictionary(m => (string?)m.Attribute("key") ?? "", m => (string?)m.Attribute("value") ?? "");
                    var p = new PlateInfo { Index = ToInt(meta.GetValueOrDefault("index")) ?? info.Plates.Count + 1 };
                    p.PrintSec = ToInt(meta.GetValueOrDefault("prediction"));
                    p.Grams = ToDouble(meta.GetValueOrDefault("weight"));
                    p.Sliced = p.PrintSec is > 0;
                    p.Objects = plate.Elements("object").Count();
                    foreach (var f in plate.Elements("filament"))
                    {
                        p.Filaments.Add(new FilamentUse
                        {
                            Id = ToInt((string?)f.Attribute("id")) ?? 0,
                            Type = (string?)f.Attribute("type") ?? "",
                            Color = NormColor((string?)f.Attribute("color") ?? "#888888"),
                            Grams = ToDouble((string?)f.Attribute("used_g")) ?? 0,
                            Meters = ToDouble((string?)f.Attribute("used_m")) ?? 0,
                            TrayInfoIdx = (string?)f.Attribute("tray_info_idx"),
                        });
                    }
                    info.PrinterModel ??= meta.GetValueOrDefault("printer_model_id");
                    if (meta.TryGetValue("nozzle_diameters", out var nd) && nd.Length > 0) info.Nozzle ??= nd;
                    info.Plates.Add(p);
                }
            }
            catch (Exception e) when (!IsIo(e)) { }
        }

        // Platten, die nur als Vorschaubild existieren (nicht geslict)
        foreach (var e in entries.Keys)
        {
            var m = Regex.Match(e, @"^Metadata/plate_(\d+)\.png$", RegexOptions.IgnoreCase);
            if (!m.Success) continue;
            int idx = int.Parse(m.Groups[1].Value, Inv);
            var p = info.Plates.FirstOrDefault(x => x.Index == idx);
            if (p == null) info.Plates.Add(p = new PlateInfo { Index = idx });
            p.Thumb = true;
        }

        // Plattennamen aus model_settings.config
        if (entries.TryGetValue("Metadata/model_settings.config", out var ms))
        {
            try
            {
                using var s = ms.Open();
                var x = XDocument.Load(s);
                foreach (var plate in x.Descendants("plate"))
                {
                    var meta = plate.Elements("metadata").ToDictionary(m => (string?)m.Attribute("key") ?? "", m => (string?)m.Attribute("value") ?? "");
                    var idx = ToInt(meta.GetValueOrDefault("plater_id"));
                    if (idx is null) continue;
                    var p = info.Plates.FirstOrDefault(x => x.Index == idx);
                    if (p == null) info.Plates.Add(p = new PlateInfo { Index = idx.Value });
                    var name = meta.GetValueOrDefault("plater_name");
                    if (!string.IsNullOrWhiteSpace(name)) p.Name = name;
                    if (p.Objects == 0) p.Objects = plate.Elements("model_instance").Count();
                }
            }
            catch (Exception e) when (!IsIo(e)) { }
        }

        info.Plates = info.Plates.OrderBy(p => p.Index).ToList();
        info.Sliced = info.Plates.Any(p => p.Sliced) || entries.Keys.Any(k => k.EndsWith(".gcode", StringComparison.OrdinalIgnoreCase));
        var sliced = info.Plates.Where(p => p.Sliced).ToList();
        if (sliced.Count > 0)
        {
            info.PrintSec = sliced.Sum(p => p.PrintSec ?? 0);
            info.Grams = Math.Round(sliced.Sum(p => p.Grams ?? 0), 2);
        }
        if (info.Filaments.Count == 0)
        {
            foreach (var f in info.Plates.SelectMany(p => p.Filaments).GroupBy(f => f.Id).Select(g => g.First()))
                info.Filaments.Add(new FilamentUse { Id = f.Id, Type = f.Type, Color = f.Color, TrayInfoIdx = f.TrayInfoIdx });
        }
        info.HasThumb = FindThumbEntry(entries) != null;
    }

    private static ZipArchiveEntry? FindThumbEntry(Dictionary<string, ZipArchiveEntry> entries, int plate = 0)
    {
        string[] prefer = plate > 0
            ? [$"Metadata/plate_{plate}.png"]
            : ["Metadata/plate_1.png", "Metadata/thumbnail.png", "Auxiliaries/.thumbnails/thumbnail_middle.png",
               "Auxiliaries/.thumbnails/thumbnail_3mf.png", "Metadata/plate_1_small.png", "Metadata/top_1.png"];
        foreach (var p in prefer)
            if (entries.TryGetValue(p, out var e)) return e;
        if (plate > 0) return null;
        return entries.Values
            .Where(e => e.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || e.FullName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            .Where(e => !e.Name.StartsWith("pick_", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.Length)
            .FirstOrDefault();
    }

    /// <summary>Foto als Vorschau: höchstens 512 Pixel. Ein Handyfoto in voller Größe (mehrere MB) wäre sonst
    /// im Vorschau-Speicher und in jeder Kachel. Kann Windows das Format nicht lesen (WebP), nur kleine Dateien direkt.</summary>
    public static byte[]? SmallImage(string path, int max = 512)
    {
        var len = new FileInfo(path).Length;
        try
        {
            using var fs = File.OpenRead(path);
            using var src = System.Drawing.Image.FromStream(fs, false, false);
            if (src.Width <= max && src.Height <= max && len < 300_000) return File.ReadAllBytes(path);
            // Handyfotos stehen oft nur per EXIF aufrecht; die neu erzeugte Vorschau hat diese Angabe nicht mehr
            if (src.PropertyIdList.Contains(0x0112) && src.GetPropertyItem(0x0112)?.Value is { Length: > 0 } o)
            {
                var flip = o[0] switch
                {
                    2 => System.Drawing.RotateFlipType.RotateNoneFlipX, 3 => System.Drawing.RotateFlipType.Rotate180FlipNone,
                    4 => System.Drawing.RotateFlipType.Rotate180FlipX, 5 => System.Drawing.RotateFlipType.Rotate90FlipX,
                    6 => System.Drawing.RotateFlipType.Rotate90FlipNone, 7 => System.Drawing.RotateFlipType.Rotate270FlipX,
                    8 => System.Drawing.RotateFlipType.Rotate270FlipNone, _ => System.Drawing.RotateFlipType.RotateNoneFlipNone,
                };
                src.RotateFlip(flip);
            }
            var scale = Math.Min(1.0, (double)max / Math.Max(src.Width, src.Height));
            int w = Math.Max(1, (int)(src.Width * scale)), h = Math.Max(1, (int)(src.Height * scale));
            using var bmp = new System.Drawing.Bitmap(w, h);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, 0, 0, w, h);
            }
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }
        catch { return len < 1_000_000 ? File.ReadAllBytes(path) : null; }
    }

    /// <summary>Vorschaubild als Bytes (PNG/JPEG) oder null.</summary>
    public static byte[]? Thumbnail(string path, int plate = 0)
    {
        try
        {
            switch (KindOf(path))
            {
                case "3mf":
                {
                    using var zip = ZipFile.OpenRead(path);
                    var entries = zip.Entries.ToDictionary(e => e.FullName.TrimStart('/'), StringComparer.OrdinalIgnoreCase);
                    var e = FindThumbEntry(entries, plate);
                    if (e == null) return null;
                    using var s = e.Open();
                    using var ms = new MemoryStream();
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
                case "gcode":
                    return GcodeThumbnail(path);
                case "image":
                    return SmallImage(path);
            }
        }
        catch (Exception ex) { Log.Info("Thumb", $"{path}: {ex.Message}"); }
        return null;
    }

    // ---------------------------------------------------------------- G-Code

    private static IEnumerable<string> HeadAndTail(string path, int headBytes = 600_000, int tailBytes = 200_000)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var lines = new List<string>();
        var head = new byte[Math.Min(headBytes, fs.Length)];
        fs.ReadExactly(head);
        lines.AddRange(Encoding.UTF8.GetString(head).Split('\n'));
        if (fs.Length > headBytes)
        {
            fs.Seek(Math.Max(headBytes, fs.Length - tailBytes), SeekOrigin.Begin);
            var tail = new byte[fs.Length - fs.Position];
            fs.ReadExactly(tail);
            lines.AddRange(Encoding.UTF8.GetString(tail).Split('\n'));
        }
        return lines;
    }

    private static void ReadGcode(string path, ModelInfo info)
    {
        List<double> grams = [], meters = [];
        bool gramsPerTool = false, metersPerTool = false;
        foreach (var raw in IsBinary(path) ? BinaryGcode.Lines(path) : HeadAndTail(path))
        {
            var l = raw.Trim();
            if (!l.StartsWith(';')) continue;
            var t = l.TrimStart(';', ' ');
            var perTool = false;
            if (t.StartsWith("thumbnail begin") || t.StartsWith("thumbnail_JPG begin") || t.StartsWith("thumbnail_PNG begin")) info.HasThumb = true;
            else if (Match(t, @"^(?:estimated printing time \(normal mode\)|total estimated time|model printing time)\s*[:=]\s*(.+)$", out var time))
            {
                var sec = ParseDuration(time.Split(';')[0]);
                if (sec > 0 && (info.PrintSec is null || t.StartsWith("total"))) info.PrintSec = sec;
                // Bambu schreibt beides in eine Zeile („model printing time: …; total estimated time: …“): die Gesamtzeit gilt
                if (Match(t, @"total estimated time\s*[:=]\s*([^;]+)", out var total) && ParseDuration(total) is > 0 and var all) info.PrintSec = all;
            }
            else if (Match(t, @"^total filament weight(?: \[g\])?\s*[:=]\s*([\d.,\s]+)", out var w) ||
                     (perTool = Match(t, @"^filament used \[g\]\s*=\s*([\d.,\s]+)", out w)))
            {
                grams = w.Split(',').Select(x => ToDouble(x.Trim()) ?? 0).ToList();
                gramsPerTool = perTool;
                info.Grams = grams.Sum();
            }
            // PrusaSlicer in Millimetern, Cura in Metern („Filament used: 1.2m, 0.4m“)
            else if (Match(t, @"^filament used \[mm\]\s*=\s*([\d.,\s]+)", out var mm))
                (meters, metersPerTool) = (mm.Split(',').Select(x => (ToDouble(x.Trim()) ?? 0) / 1000).ToList(), true);
            else if (Match(t, @"^Filament used:\s*([\d.]+m(?:\s*,\s*[\d.]+m)*)\s*$", out var m))
                meters = m.Split(',').Select(x => ToDouble(x.Trim().TrimEnd('m')) ?? 0).ToList();
            else if (Match(t, @"^TIME:\s*(\d+(?:\.\d+)?)\s*$", out var secs)) info.PrintSec ??= (int)(ToDouble(secs) ?? 0);
            else if (Match(t, @"^filament_colou?r\s*=\s*(.+)$", out var cols))
            {
                var cl = cols.Split(';', ',').Where(c => c.Trim().StartsWith('#')).Select(c => NormColor(c.Trim())).ToList();
                // In .bgcode stehen die Sorten vor den Farben
                if (info.Filaments.Count == 0) info.Filaments.AddRange(cl.Select((c, i) => new FilamentUse { Id = i + 1, Color = c }));
                else if (cl.Count == info.Filaments.Count) for (var i = 0; i < cl.Count; i++) info.Filaments[i].Color = cl[i];
            }
            else if (Match(t, @"^filament_type\s*=\s*(.+)$", out var types))
            {
                var tl = types.Split(';', ',');
                for (int i = 0; i < tl.Length; i++)
                {
                    if (i < info.Filaments.Count) info.Filaments[i].Type = tl[i].Trim();
                    else info.Filaments.Add(new FilamentUse { Id = i + 1, Type = tl[i].Trim() });
                }
            }
            else if (Match(t, @"^printer_model\s*=\s*(.+)$", out var pm)) info.PrinterModel = pm.Trim();
            else if (Match(t, @"^(?:layer_height\s*=|Layer height:)\s*(.+)$", out var lh)) info.LayerHeight ??= lh.Trim();
            else if (Match(t, @"^nozzle_diameter\s*=\s*(.+)$", out var nd)) info.Nozzle ??= nd.Split(',')[0].Trim();
        }
        info.Sliced = true;
        // Ohne Angabe zum Filament (Cura): je Düse ein Eintrag, damit sich der Verbrauch buchen lässt
        if (info.Filaments.Count == 0)
            for (var i = 0; i < Math.Max(grams.Count, meters.Count); i++) info.Filaments.Add(new FilamentUse { Id = i + 1 });
        // Je Düse eine Zahl, aber nur bis zur letzten benutzten (PrusaSlicer, OrcaSlicer): die übrigen brauchten nichts
        if (gramsPerTool) Pad(grams, info.Filaments.Count);
        if (metersPerTool) Pad(meters, info.Filaments.Count);
        if (info.Filaments.Count == 1) (info.Filaments[0].Grams, info.Filaments[0].Meters) = (grams.Sum(), meters.Sum());
        else
            for (var i = 0; i < info.Filaments.Count; i++)
            {
                // Mehrere Filamente: nur, wenn die Listen zusammenpassen, sonst gehörten die Mengen zum falschen
                if (grams.Count == info.Filaments.Count) info.Filaments[i].Grams = grams[i];
                if (meters.Count == info.Filaments.Count) info.Filaments[i].Meters = meters[i];
            }
        info.Plates.Add(new PlateInfo { Index = 1, Sliced = true, PrintSec = info.PrintSec, Grams = info.Grams, Thumb = info.HasThumb, Filaments = info.Filaments.ToList() });
    }

    private static void Pad(List<double> list, int count)
    {
        if (list.Count > 0) while (list.Count < count) list.Add(0);
    }

    private static bool IsBinary(string path) => path.EndsWith(".bgcode", StringComparison.OrdinalIgnoreCase);

    private static byte[]? GcodeThumbnail(string path)
    {
        if (IsBinary(path)) return BinaryGcode.Thumbnail(path);
        byte[]? best = null;
        int bestSize = 0;
        StringBuilder? sb = null;
        int size = 0;
        foreach (var raw in HeadAndTail(path, 2_000_000, 0))
        {
            var l = raw.Trim().TrimStart(';').Trim();
            if (l.StartsWith("thumbnail begin") || l.StartsWith("thumbnail_JPG begin") || l.StartsWith("thumbnail_PNG begin"))
            {
                sb = new StringBuilder();
                var m = Regex.Match(l, @"(\d+)x(\d+)");
                size = m.Success ? int.Parse(m.Groups[1].Value, Inv) * int.Parse(m.Groups[2].Value, Inv) : 0;
            }
            else if (l.StartsWith("thumbnail end") || l.StartsWith("thumbnail_JPG end") || l.StartsWith("thumbnail_PNG end"))
            {
                if (sb != null && size >= bestSize)
                {
                    try { best = Convert.FromBase64String(sb.ToString()); bestSize = size; } catch { }
                }
                sb = null;
            }
            else sb?.Append(l);
        }
        return best;
    }

    // ---------------------------------------------------------------- 3D-Daten für die Vorschau

    /// <summary>Wandelt alle Netze eines 3MF (mit Komponenten und Transformationen) in ein binäres STL.</summary>
    public static byte[] ThreeMfToStl(string path, int maxTriangles = 4_000_000)
    {
        using var zip = ZipFile.OpenRead(path);
        var files = new Dictionary<string, Dictionary<string, MeshObj>>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in zip.Entries.Where(e => e.FullName.EndsWith(".model", StringComparison.OrdinalIgnoreCase)))
        {
            using var s = e.Open();
            files["/" + e.FullName.TrimStart('/')] = ParseModelFile(s, "/" + e.FullName.TrimStart('/'));
        }
        const string root = "/3D/3dmodel.model";
        var tris = new List<float>(1 << 20);
        if (files.TryGetValue(root, out var rootObjs) && rootObjs.TryGetValue("__build__", out var build))
        {
            // Gemeinsames Budget: Objekte ohne Netz, die sich gegenseitig mehrfach enthalten, wüchsen sonst mit jeder Ebene
            var budget = EmitBudget;
            foreach (var c in build.Components)
                Emit(files, c.Path ?? root, c.ObjectId, c.M, tris, maxTriangles * 9, 0, ref budget);
        }
        // Fallback: kein Build-Abschnitt -> alle Netze unverändert
        if (tris.Count == 0)
            foreach (var f in files.Values)
                foreach (var o in f.Values.Where(o => o.Vertices != null))
                    AppendMesh(o, Mat.Identity, tris, maxTriangles * 9);

        int count = tris.Count / 9;
        using var ms = new MemoryStream(84 + count * 50);
        using var bw = new BinaryWriter(ms);
        bw.Write(new byte[80]);
        bw.Write((uint)count);
        for (int i = 0; i < count; i++)
        {
            bw.Write(0f); bw.Write(0f); bw.Write(0f);
            for (int k = 0; k < 9; k++) bw.Write(tris[i * 9 + k]);
            bw.Write((ushort)0);
        }
        bw.Flush();
        return ms.ToArray();
    }

    private sealed class Comp { public string? Path; public string ObjectId = ""; public Mat M = Mat.Identity; }

    private sealed class MeshObj
    {
        public List<float>? Vertices;
        public List<int>? Triangles;
        public List<Comp> Components = [];
    }

    private readonly record struct Mat(float A, float B, float C, float D, float E, float F, float G, float H, float I, float X, float Y, float Z)
    {
        public static readonly Mat Identity = new(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0);

        public static Mat Parse(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return Identity;
            var p = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, Inv)).ToArray();
            return p.Length == 12 ? new Mat(p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7], p[8], p[9], p[10], p[11]) : Identity;
        }

        // Zeilenvektor-Konvention von 3MF: p' = p * M
        public (float, float, float) Apply(float x, float y, float z) =>
            (x * A + y * D + z * G + X, x * B + y * E + z * H + Y, x * C + y * F + z * I + Z);

        /// <summary>Erst this, dann other.</summary>
        public Mat Then(Mat o) => new(
            A * o.A + B * o.D + C * o.G, A * o.B + B * o.E + C * o.H, A * o.C + B * o.F + C * o.I,
            D * o.A + E * o.D + F * o.G, D * o.B + E * o.E + F * o.H, D * o.C + E * o.F + F * o.I,
            G * o.A + H * o.D + I * o.G, G * o.B + H * o.E + I * o.H, G * o.C + H * o.F + I * o.I,
            X * o.A + Y * o.D + Z * o.G + o.X, X * o.B + Y * o.E + Z * o.H + o.Y, X * o.C + Y * o.F + Z * o.I + o.Z);
    }

    private static Dictionary<string, MeshObj> ParseModelFile(Stream s, string self)
    {
        var objs = new Dictionary<string, MeshObj>();
        var build = new MeshObj();
        objs["__build__"] = build;
        MeshObj? cur = null;
        using var xr = XmlReader.Create(s, new XmlReaderSettings { IgnoreWhitespace = true, IgnoreComments = true, DtdProcessing = DtdProcessing.Ignore });
        while (xr.Read())
        {
            if (xr.NodeType != XmlNodeType.Element) continue;
            switch (xr.LocalName)
            {
                case "object":
                    cur = new MeshObj();
                    objs[xr.GetAttribute("id") ?? ""] = cur;
                    break;
                case "vertex":
                    if (cur == null) break;
                    cur.Vertices ??= new List<float>(4096);
                    cur.Vertices.Add(F(xr.GetAttribute("x")));
                    cur.Vertices.Add(F(xr.GetAttribute("y")));
                    cur.Vertices.Add(F(xr.GetAttribute("z")));
                    break;
                case "triangle":
                    if (cur == null) break;
                    cur.Triangles ??= new List<int>(8192);
                    cur.Triangles.Add(I(xr.GetAttribute("v1")));
                    cur.Triangles.Add(I(xr.GetAttribute("v2")));
                    cur.Triangles.Add(I(xr.GetAttribute("v3")));
                    break;
                case "component":
                    cur?.Components.Add(new Comp { Path = PathAttr(xr), ObjectId = xr.GetAttribute("objectid") ?? "", M = Mat.Parse(xr.GetAttribute("transform")) });
                    break;
                case "item":
                    build.Components.Add(new Comp { Path = PathAttr(xr) ?? self, ObjectId = xr.GetAttribute("objectid") ?? "", M = Mat.Parse(xr.GetAttribute("transform")) });
                    break;
            }
        }
        return objs;

        static string? PathAttr(XmlReader x)
        {
            for (int i = 0; i < x.AttributeCount; i++)
            {
                x.MoveToAttribute(i);
                if (x.LocalName == "path") { var v = x.Value; x.MoveToElement(); return v; }
            }
            x.MoveToElement();
            return null;
        }
        static float F(string? v) => float.TryParse(v, NumberStyles.Float, Inv, out var f) ? f : 0;
        static int I(string? v) => int.TryParse(v, NumberStyles.Integer, Inv, out var i) ? i : 0;
    }

    /// <summary>So viele Objekt-Verweise löst die Vorschau höchstens auf; echte Platten brauchen ein paar Hundert.</summary>
    public const int EmitBudget = 200_000;

    private static void Emit(Dictionary<string, Dictionary<string, MeshObj>> files, string file, string id, Mat m, List<float> tris, int max, int depth, ref int budget)
    {
        // Das Budget zuerst: auch Aufrufe, die an der Tiefengrenze enden, kosten (20.000 Selbstverweise je Ebene)
        if (--budget < 0 || depth > 16 || tris.Count >= max) return;
        if (!files.TryGetValue(file, out var objs) || !objs.TryGetValue(id, out var o)) return;
        if (o.Vertices != null) AppendMesh(o, m, tris, max);
        foreach (var c in o.Components)
        {
            if (budget < 0) break;
            Emit(files, c.Path ?? file, c.ObjectId, c.M.Then(m), tris, max, depth + 1, ref budget);
        }
    }

    private static void AppendMesh(MeshObj o, Mat m, List<float> tris, int max)
    {
        var v = o.Vertices!;
        var t = o.Triangles;
        if (t == null) return;
        int vc = v.Count / 3;
        for (int i = 0; i + 2 < t.Count && tris.Count < max; i += 3)
        {
            for (int k = 0; k < 3; k++)
            {
                int idx = t[i + k];
                if (idx < 0 || idx >= vc) idx = 0;
                var (x, y, z) = m.Apply(v[idx * 3], v[idx * 3 + 1], v[idx * 3 + 2]);
                tris.Add(x); tris.Add(y); tris.Add(z);
            }
        }
    }

    // ---------------------------------------------------------------- Hilfen

    private static bool Match(string s, string pattern, out string value)
    {
        var m = Regex.Match(s, pattern, RegexOptions.IgnoreCase);
        value = m.Success ? m.Groups[1].Value : "";
        return m.Success;
    }

    public static int ParseDuration(string s)
    {
        s = s.Trim();
        int total = 0;
        foreach (Match m in Regex.Matches(s, @"(\d+)\s*([dhms])"))
        {
            int v = int.Parse(m.Groups[1].Value, Inv);
            total += m.Groups[2].Value switch { "d" => v * 86400, "h" => v * 3600, "m" => v * 60, _ => v };
        }
        if (total == 0 && int.TryParse(s, out var plain)) total = plain;
        return total;
    }

    private static List<string> StrList(JsonElement r, string name)
    {
        if (!r.TryGetProperty(name, out var e)) return [];
        if (e.ValueKind == JsonValueKind.Array) return e.EnumerateArray().Select(x => x.ToString()).ToList();
        return [e.ToString()];
    }

    private static string? Str(JsonElement r, string name)
    {
        if (!r.TryGetProperty(name, out var e)) return null;
        if (e.ValueKind == JsonValueKind.Array) return e.EnumerateArray().FirstOrDefault().ToString();
        return e.ToString();
    }

    public static string NormColor(string c)
    {
        c = c.Trim();
        if (!c.StartsWith('#')) c = "#" + c;
        if (c.Length == 9) c = c[..7];          // #RRGGBBAA -> #RRGGBB
        return c.Length == 7 ? c.ToUpperInvariant() : "#888888";
    }

    private static int? ToInt(string? s) =>
        double.TryParse(s, NumberStyles.Float, Inv, out var d) && double.IsFinite(d) ? (int)Math.Round(d) : null;

    private static double? ToDouble(string? s) =>
        // „nan“ oder „inf“ aus einem kaputten Slicer-Export nie übernehmen: JSON kann das nicht speichern
        double.TryParse(s?.Replace(',', '.'), NumberStyles.Float, Inv, out var d) && double.IsFinite(d) ? d : null;
}
