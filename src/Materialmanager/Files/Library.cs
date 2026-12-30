using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Materialmanager.Data;

namespace Materialmanager.Files;

public sealed class FileEntry
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public string Ext { get; set; } = "";
    public string Kind { get; set; } = "";
    public bool IsDir { get; set; }
    public long Size { get; set; }
    public string Modified { get; set; } = "";
    public int? Count { get; set; }
    public string? Thumb { get; set; }
    public bool NeedsRender { get; set; }
    public string? Location { get; set; }
    public ModelInfo? Info { get; set; }
    public FileNote? Note { get; set; }
    /// <summary>Gleiche Datei (gleicher Inhalt) liegt schon hier; nur bei Downloads gefüllt.</summary>
    public string? Duplicate { get; set; }
}

public sealed class RootInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Kind { get; set; } = "library";
    public bool Exists { get; set; }
    public int Count { get; set; }
}

/// <summary>Dateiverwaltung: Ordner der Bibliothek, Warteschlange, Archiv, Metadaten- und Vorschau-Cache.</summary>
public sealed class Library : IDisposable
{
    private sealed class CacheItem
    {
        public long Size { get; set; }
        public long Ticks { get; set; }
        public ModelInfo Info { get; set; } = new();
        public bool ThumbDone { get; set; }
    }

    private readonly Store _store;
    private readonly ConcurrentDictionary<string, CacheItem> _cache = new(StringComparer.OrdinalIgnoreCase);
    // Neue Fassung des Cache-Formats: neuer Name, der alte Index wird einmal verworfen (z. B. Düsen beider Extruder)
    private readonly string _cacheFile = Path.Combine(AppPaths.Local, "dateien-index-4.json");
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly System.Threading.Timer _changeTimer;
    private readonly System.Threading.Timer _saveTimer;
    private readonly HashSet<string> _changedDirs = new(StringComparer.OrdinalIgnoreCase);

    public event Action<string[]>? Changed;
    /// <summary>Im Download-Ordner ist eine neue Druckdatei fertig geladen.</summary>
    public event Action<string>? DownloadAdded;
    private readonly ConcurrentDictionary<string, System.Threading.Timer> _pendingDownloads = new(StringComparer.OrdinalIgnoreCase);

    public Library(Store store)
    {
        _store = store;
        _changeTimer = new System.Threading.Timer(_ => FireChanged(), null, Timeout.Infinite, Timeout.Infinite);
        _saveTimer = new System.Threading.Timer(_ => SaveCache(), null, Timeout.Infinite, Timeout.Infinite);
        LoadCache();
        // Ordner anlegen und überwachen im Hintergrund: eine ausgeschaltete NAS würde sonst das Fenster um den Netzwerk-Timeout bremsen
        Task.Run(() => { EnsureFolders(); RestartWatchers(); });
    }

    // ------------------------------------------------------------ Wurzeln

    public Settings S => _store.Read(d => d.Settings);

    public void EnsureFolders()
    {
        var s = S;
        foreach (var p in s.Libraries.Select(l => l.Path).Append(s.QueueFolder).Append(s.ArchiveFolder))
        {
            try { if (!string.IsNullOrWhiteSpace(p)) Directory.CreateDirectory(p); }
            catch (Exception ex) { Log.Error("Ordner", ex); }
        }
    }

    public List<RootInfo> Roots()
    {
        var s = S;
        var list = s.Libraries.Select(l => new RootInfo { Id = l.Id, Name = l.Name, Path = l.Path, Kind = "library" }).ToList();
        list.Add(new() { Id = "queue", Name = "Warteschlange", Path = s.QueueFolder, Kind = "queue" });
        list.Add(new() { Id = "archive", Name = "Gedruckt", Path = s.ArchiveFolder, Kind = "archive" });
        foreach (var r in list)
        {
            r.Exists = Directory.Exists(r.Path);
            if (!r.Exists) continue;
            try
            {
                var opt = new EnumerationOptions { RecurseSubdirectories = r.Kind != "library", IgnoreInaccessible = true };
                r.Count = r.Kind == "queue" ? QueueFiles(s).Count
                    : Directory.EnumerateFiles(r.Path, "*", opt).Count(f => ModelReader.IsModelFile(f) && !IsCopyRest(f));
            }
            catch { }
        }
        return list;
    }

    private IEnumerable<string> AllRootPaths()
    {
        var s = S;
        return s.Libraries.Select(l => l.Path).Append(s.QueueFolder).Append(s.ArchiveFolder)
            .Where(p => !string.IsNullOrWhiteSpace(p)).Select(Full).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Wurzeln ohne die, die in einer anderen liegen (Warteschlange und Archiv stehen standardmäßig in der
    /// ersten Bibliothek): sonst würde dort jede Durchsuchung doppelt laufen.</summary>
    public static List<string> TopRoots(IEnumerable<string> roots)
    {
        var list = roots.Select(System.IO.Path.TrimEndingDirectorySeparator).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return list.Where(r => Special(r) || !list.Any(o => !o.Equals(r, StringComparison.OrdinalIgnoreCase)
            && r.StartsWith(Sep(o), StringComparison.OrdinalIgnoreCase))).ToList();

        // Versteckte Ordner und Verknüpfungen (Junction) überspringt die Durchsuchung der äußeren Wurzel: die bleiben eigene
        static bool Special(string dir)
        {
            try { return (File.GetAttributes(dir) & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0; }
            catch { return false; }
        }
    }

    /// <summary>Voller Pfad ohne Trennzeichen am Ende, außer bei einer Laufwerkswurzel: „Z:\“ bleibt so
    /// („Z:“ wäre der aktuelle Ordner auf Z:).</summary>
    public static string Full(string p) => System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(p));

    /// <summary>Pfad als Anfang für „liegt darin“: genau ein Trennzeichen am Ende, auch bei „Z:\“.</summary>
    public static string Sep(string p) => p.EndsWith('\\') ? p : p + "\\";

    /// <summary>Liegt die Datei direkt in diesem Ordner (auch bei einer Laufwerkswurzel)?</summary>
    public static bool InFolder(string file, string dir) =>
        string.Equals(System.IO.Path.GetDirectoryName(Full(file)) is { } d ? Full(d) : null, Full(dir), StringComparison.OrdinalIgnoreCase);

    /// <summary>Die Oberfläche darf nur Dateien innerhalb der eingerichteten Ordner anfassen.</summary>
    public bool IsAllowed(string path)
    {
        try
        {
            var f = Full(path);
            return AllRootPaths().Any(r => f.Equals(r, StringComparison.OrdinalIgnoreCase) || f.StartsWith(Sep(r), StringComparison.OrdinalIgnoreCase))
                || InDownloads(f) || f.Equals(Full(DownloadsDir), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    // ------------------------------------------------------------ Downloads

    /// <summary>Mit vollem Pfad: ohne sucht Windows zuerst im Programmordner (portable EXE im Download-Ordner).</summary>
    public static string Explorer => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, out string path);

    /// <summary>Der Download-Ordner von Windows (kann der Nutzer verschoben haben, darum über die Shell).</summary>
    public static string SystemDownloads()
    {
        try
        {
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0 && p.Length > 0) return p;
        }
        catch { }
        return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    public string DownloadsDir => S.DownloadsFolder is { Length: > 0 } d ? d : SystemDownloads();

    /// <summary>Nur Dateien direkt im Download-Ordner, keine Unterordner: dort liegt oft alles Mögliche.</summary>
    public bool InDownloads(string path)
    {
        try
        {
            var dir = System.IO.Path.GetDirectoryName(Full(path));
            return dir != null && dir.Equals(Full(DownloadsDir), StringComparison.OrdinalIgnoreCase) && !Directory.Exists(path);
        }
        catch { return false; }
    }

    public List<FileEntry> Downloads()
    {
        var dir = DownloadsDir;
        if (!Directory.Exists(dir)) return [];
        var files = new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions { IgnoreInaccessible = true })
            .Where(f => ModelReader.IsModelFile(f.Name) && !IsUnfinishedDownload(f.FullName))
            .OrderByDescending(f => f.LastWriteTime)
            .Take(300)
            .ToList();
        var list = Describe(files);
        if (S.DuplicateCheck)
        {
            var dups = FindDuplicates(list.Select(e => e.Path));
            foreach (var e in list) e.Duplicate = dups.GetValueOrDefault(e.Path);
        }
        return list;
    }

    /// <summary>Verschiebt Dateien aus dem Download-Ordner in die Warteschlange (target "queue") oder einen Bibliotheksordner.</summary>
    public List<string> TakeDownloads(IEnumerable<string> paths, string target)
    {
        var list = paths.ToList();
        foreach (var p in list)
            if (!InDownloads(p) || !File.Exists(p)) throw new InvalidOperationException("Diese Datei liegt nicht (mehr) im Download-Ordner.");
        if (target != "queue") return Move(list, target);
        var moved = new List<string>();
        // Scheitert eine (noch geöffnet), stehen die schon verschobenen trotzdem richtig in der Reihe
        try { foreach (var p in list) moved.AddRange(Move([p], S.QueueFolder)); }
        finally { if (moved.Count > 0) _store.Write(d => AddToQueue(d.Settings, moved)); }
        return moved;
    }

    /// <summary>Neue Einträge oben oder unten in die Reihenfolge, je nach Einstellung; vorhandene bleiben, wo sie sind.</summary>
    public static void AddToQueue(Settings s, IEnumerable<string> paths)
    {
        var fresh = paths.Where(m => !s.QueueOrder.Contains(m, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (s.QueueInsert == "top") s.QueueOrder.InsertRange(0, fresh);
        else s.QueueOrder.AddRange(fresh);
    }

    // ------------------------------------------------------------ Doppelte Dateien

    private readonly ConcurrentDictionary<string, (long Len, long Ticks, string Hash)> _hashes = new(StringComparer.OrdinalIgnoreCase);

    private string? HashOf(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists) return null;
            if (_hashes.TryGetValue(path, out var h) && h.Len == fi.Length && h.Ticks == fi.LastWriteTimeUtc.Ticks) return h.Hash;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fs));
            _hashes[path] = (fi.Length, fi.LastWriteTimeUtc.Ticks, hash);
            return hash;
        }
        catch { return null; }
    }

    /// <summary>
    /// Für jede Datei: eine gleiche Datei in Warteschlange, Archiv oder Bibliothek (gleicher Inhalt, nicht nur gleicher Name).
    /// Erst die Größe vergleichen, nur bei gleicher Größe den Inhalt.
    /// </summary>
    public Dictionary<string, string> FindDuplicates(IEnumerable<string> paths) => FindDuplicatesIn(AllRootPaths(), paths, HashOf);

    /// <summary>Kern von <see cref="FindDuplicates"/>, ohne Zustand: Wurzelordner und Prüfsumme kommen herein (testbar).</summary>
    public static Dictionary<string, string> FindDuplicatesIn(IEnumerable<string> roots, IEnumerable<string> paths, Func<string, string?> hashOf)
    {
        var wanted = paths.Select(p => (Path: p, Len: SafeLength(p))).Where(x => x.Len > 0).ToList();
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0) return result;
        var sizes = wanted.Select(w => w.Len).ToHashSet();
        var bySize = new Dictionary<long, List<string>>();
        foreach (var r in TopRoots(roots))
        {
            if (!Directory.Exists(r)) continue;
            foreach (var f in new DirectoryInfo(r).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                if (!sizes.Contains(f.Length) || !ModelReader.IsModelFile(f.Name) || IsCopyRest(f.FullName)) continue;
                if (!bySize.TryGetValue(f.Length, out var l)) bySize[f.Length] = l = [];
                if (!l.Contains(f.FullName, StringComparer.OrdinalIgnoreCase)) l.Add(f.FullName);
            }
        }
        // Dateien desselben Imports: nur die spätere gilt als Kopie der früheren, nie beide gegenseitig
        var later = new HashSet<string>(wanted.Select(w => Full(w.Path)), StringComparer.OrdinalIgnoreCase);
        foreach (var (path, len) in wanted)
        {
            var full = Full(path);
            later.Remove(full);
            if (!bySize.TryGetValue(len, out var candidates)) continue;
            var others = candidates.Where(c => !Full(c).Equals(full, StringComparison.OrdinalIgnoreCase) && !later.Contains(Full(c))).ToList();
            if (others.Count == 0) continue;
            var mine = hashOf(path);
            if (mine == null) continue;
            // Derselbe Ordner über zwei Pfade (Z:\ und \\nas\…): die Datei ist keine Kopie ihrer selbst, „Kopie entfernen“ löschte die einzige
            var same = others.FirstOrDefault(c => hashOf(c) == mine && !SameFile(path, c));
            if (same != null) result[path] = same;
        }
        return result;
    }

    /// <summary>Zwei Pfade, eine Datei? Verglichen wird die Kennung auf dem Datenträger. Nicht feststellbar heißt nein.</summary>
    public static bool SameFile(string a, string b)
    {
        return Id(a) is { } x && Id(b) is { } y && x == y;

        static (uint Volume, ulong Index)? Id(string path)
        {
            try
            {
                using var h = File.OpenHandle(path, share: FileShare.ReadWrite | FileShare.Delete);
                if (!GetFileInformationByHandle(h, out var i)) return null;
                var index = ((ulong)i.IndexHigh << 32) | i.IndexLow;
                return index == 0 ? null : (i.Volume, index);
            }
            catch { return null; }
        }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct FileIdInfo
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, out FileIdInfo info);

    private static long SafeLength(string p)
    {
        try { return new FileInfo(p).Length; } catch { return 0; }
    }

    /// <summary>Leer oder mit einer gleichnamigen .part daneben: Firefox lädt noch (es legt den Namen vorab als leere Datei an).</summary>
    public static bool IsUnfinishedDownload(string path)
    {
        try
        {
            return File.Exists(path + ".part") || new FileInfo(path).Length == 0;
        }
        catch { return true; }
    }

    /// <summary>Umbenennen meldet nur dann einen neuen Download, wenn der alte Name keine Modelldatei war (die Zwischendatei
    /// des Browsers, „.crdownload“, „.part“); „Benchy.3mf“ → „Benchy v2.3mf“ ist kein Download.</summary>
    public static bool FinishedDownload(string oldPath) => !ModelReader.IsModelFile(oldPath);

    private void DownloadSeen(string path)
    {
        if (!ModelReader.IsModelFile(path)) return;
        // Browser schreiben erst eine Zwischendatei und benennen sie am Ende um; trotzdem kurz warten, bis die Datei ruht
        for (var i = 0; i < 3; i++)
        {
            var t = _pendingDownloads.GetOrAdd(path, p => new System.Threading.Timer(_ => DownloadSettled(p), null, Timeout.Infinite, Timeout.Infinite));
            // Läuft die Uhr gerade ab (Firefox benennt um, während sie feuert), ist sie schon freigegeben: neue anlegen.
            // Ein Fehler hier im Wächter-Thread würde das ganze Programm beenden.
            try { t.Change(2000, Timeout.Infinite); return; }
            catch (ObjectDisposedException) { _pendingDownloads.TryRemove(new KeyValuePair<string, System.Threading.Timer>(path, t)); }
        }
    }

    private void DownloadSettled(string path)
    {
        if (_pendingDownloads.TryRemove(path, out var t)) t.Dispose();
        try
        {
            // Der fertige Download kommt später als Umbenennung noch einmal an
            if (!File.Exists(path) || IsUnfinishedDownload(path)) return;
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read)) { }
            DownloadAdded?.Invoke(path);
        }
        catch (IOException) { DownloadSeen(path); }
        catch (UnauthorizedAccessException) { }
    }

    public void Guard(string path)
    {
        if (!IsAllowed(path)) throw new InvalidOperationException("Dieser Pfad liegt außerhalb deiner Bibliotheksordner.");
    }

    /// <summary>Eingerichtete Ordner (Bibliotheken, Warteschlange, Archiv, Downloads, Aufnahmen, Zeitraffer) und Ordner, die einen davon enthalten,
    /// dürfen nicht umbenannt, verschoben oder gelöscht werden: die Einstellungen zeigten sonst ins Leere.</summary>
    public void GuardNotRoot(string path)
    {
        var f = Full(path);
        var s = S;
        var fixedDirs = AllRootPaths().Append(Full(DownloadsDir))
            .Append(Full(Printer.PrinterManager.RecordDir(s))).Append(Full(Printer.PrinterManager.TimelapseDir(s)));
        if (fixedDirs.Any(r => r.Equals(f, StringComparison.OrdinalIgnoreCase) || r.StartsWith(Sep(f), StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Dieser Ordner ist in den Einstellungen eingerichtet und lässt sich hier nicht umbenennen, verschieben oder löschen.");
    }

    public string? LocationOf(string path)
    {
        var f = Full(path);
        var s = S;
        // Liegt ein Ordner im anderen (Archiv in der Warteschlange), gilt der genauere
        var inQueue = Under(f, s.QueueFolder);
        var inArchive = Under(f, s.ArchiveFolder);
        if (inQueue && inArchive) return Full(s.ArchiveFolder).Length > Full(s.QueueFolder).Length ? "archive" : "queue";
        if (inQueue) return "queue";
        if (inArchive) return "archive";
        if (InDownloads(f)) return "downloads";
        return "library";
    }

    private static bool Under(string f, string root) =>
        !string.IsNullOrWhiteSpace(root) && (f.Equals(Full(root), StringComparison.OrdinalIgnoreCase) || f.StartsWith(Sep(Full(root)), StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------ Auflisten

    public object List(string path)
    {
        Guard(path);
        var dir = new DirectoryInfo(path);
        if (!dir.Exists) throw new DirectoryNotFoundException("Den Ordner gibt es nicht mehr.");
        var dirs = dir.EnumerateDirectories().Where(d => (d.Attributes & FileAttributes.Hidden) == 0 && !IsCopyRest(d.FullName)).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        // Einträge je Unterordner zählen, bis zu 6 gleichzeitig: auf dem NAS ist jede Abfrage ein Netzweg
        var counts = new int[dirs.Count];
        Parallel.For(0, dirs.Count, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            try { counts[i] = dirs[i].EnumerateFileSystemInfos().Count(); } catch { }
        });
        var folders = dirs.Select((d, i) => new FileEntry { Path = d.FullName, Name = d.Name, IsDir = true, Kind = "folder", Modified = d.LastWriteTime.ToString("s"), Count = counts[i] }).ToList();
        var files = dir.EnumerateFiles().Where(f => (f.Attributes & FileAttributes.Hidden) == 0 && !f.Name.StartsWith("~$") && !IsCopyRest(f.FullName)).ToList();
        var entries = Describe(files);

        // Brotkrumen bis zur Wurzel
        var crumbs = new List<object>();
        var root = AllRootPaths().Where(r => Under(Full(path), r)).OrderByDescending(r => r.Length).FirstOrDefault();
        for (var cur = new DirectoryInfo(Full(path)); cur != null; cur = cur.Parent)
        {
            crumbs.Insert(0, new { name = cur.Name, path = cur.FullName });
            if (root != null && System.IO.Path.TrimEndingDirectorySeparator(cur.FullName).Equals(root, StringComparison.OrdinalIgnoreCase)) break;
        }
        return new { path = Full(path), folders, files = entries, crumbs, location = LocationOf(path) };
    }

    /// <summary>Bibliotheken durchsuchen. Abgebrochen (<paramref name="stop"/>): leere Liste, die Antwort wird verworfen.</summary>
    public List<FileEntry> Search(string query, string? kind, int max = 400, CancellationToken stop = default)
    {
        var words = (query ?? "").ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new List<FileInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Auch in Projekt, Schlagwörtern und Notiz suchen, nicht nur im Namen
        var noteText = _store.Read(d => d.FileNotes.GroupBy(n => n.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key,
            g => string.Join(' ', g.Select(n => $"{n.Project} {string.Join(' ', n.Tags)} {n.Note}")).ToLowerInvariant(), StringComparer.OrdinalIgnoreCase));
        foreach (var r in TopRoots(AllRootPaths()))
        {
            if (!Directory.Exists(r)) continue;
            var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            foreach (var f in new DirectoryInfo(r).EnumerateFiles("*", opt))
            {
                if (stop.IsCancellationRequested) return [];
                if (!ModelReader.IsModelFile(f.Name) || IsCopyRest(f.FullName)) continue;
                if (kind is { Length: > 0 } && ModelReader.KindOf(f.Name) != kind) continue;
                // Nur der Teil unterhalb des Bibliotheksordners: „druck“ träfe sonst bei „…\3D-Druck“ jede Datei
                var n = f.FullName[Math.Min(r.Length, f.FullName.Length)..].ToLowerInvariant() + " " + noteText.GetValueOrDefault(f.FullName, "");
                if (words.All(w => n.Contains(w)) && seen.Add(f.FullName)) found.Add(f);
            }
        }
        // Erst sortieren, dann kürzen: sonst fehlten die neuesten Treffer, wenn der erste Ordner schon genug liefert
        return Describe(found.OrderByDescending(f => f.LastWriteTime).Take(max).ToList());
    }

    public List<FileEntry> Describe(List<FileInfo> files)
    {
        // Doppelte Notizen zum selben Pfad (ältere Stände) dürfen die Liste nicht sprengen: die letzte gilt
        var notes = _store.Read(d => d.FileNotes.GroupBy(n => n.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase));
        var result = new FileEntry[files.Count];
        Parallel.For(0, files.Count, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            var f = files[i];
            var e = new FileEntry
            {
                Path = f.FullName,
                Name = f.Name,
                Ext = ExtOf(f.Name),
                Kind = ModelReader.KindOf(f.Name),
                Size = f.Length,
                Modified = f.LastWriteTime.ToString("s"),
                Location = LocationOf(f.FullName),
            };
            if (e.Kind is "3mf" or "gcode" or "stl" or "obj" or "image")
            {
                var c = Meta(f);
                e.Info = Summary(c.Info);
                var key = ThumbKey(f);
                if (File.Exists(ThumbFile(key))) e.Thumb = ThumbUrl(key);
                else if (e.Kind is "stl" or "obj") e.NeedsRender = f.Length < 150_000_000;
                else if (c.Info.HasThumb && EnsureThumb(f, key)) e.Thumb = ThumbUrl(key);
            }
            if (notes.TryGetValue(f.FullName, out var note)) e.Note = note;
            result[i] = e;
        });
        _saveTimer.Change(3000, Timeout.Infinite);
        return result.ToList();
    }

    private static string ExtOf(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.EndsWith(".gcode.3mf")) return "gcode.3mf";
        var e = System.IO.Path.GetExtension(n).TrimStart('.');
        return e;
    }

    public static ModelInfo Summary(ModelInfo i) => new()
    {
        Kind = i.Kind,
        Title = i.Title,
        Designer = i.Designer,
        Sliced = i.Sliced,
        PrintSec = i.PrintSec,
        Grams = i.Grams,
        PrinterModel = i.PrinterModel,
        Nozzle = i.Nozzle,
        HasThumb = i.HasThumb,
        // Lesefehler mitgeben: sonst zeigt die Liste eine unlesbare Datei als „nicht geslict“
        Error = i.Error,
        Filaments = i.Filaments,
        Plates = i.Plates.Select(p => new PlateInfo { Index = p.Index, Name = p.Name, Sliced = p.Sliced, PrintSec = p.PrintSec, Grams = p.Grams, Thumb = p.Thumb, Filaments = p.Filaments }).ToList(),
    };

    private CacheItem Meta(FileInfo f)
    {
        if (_cache.TryGetValue(f.FullName, out var c) && c.Size == f.Length && c.Ticks == f.LastWriteTimeUtc.Ticks)
            return c;
        c = new CacheItem { Size = f.Length, Ticks = f.LastWriteTimeUtc.Ticks, Info = ModelReader.Read(f.FullName) };
        // Lesefehler gleich nach dem Schreiben (Slicer hält die Datei noch offen) und Netz- oder Sperrfehler nicht merken,
        // sonst bleibt die Datei „nicht geslict“
        if (c.Info.Error == null || (!c.Info.Transient && DateTime.UtcNow - f.LastWriteTimeUtc > TimeSpan.FromMinutes(2))) { _cache[f.FullName] = c; _cacheDirty = true; }
        return c;
    }

    public object Details(string path)
    {
        Guard(path);
        var f = new FileInfo(path);
        if (!f.Exists) throw new FileNotFoundException("Die Datei gibt es nicht mehr.");
        var e = Describe([f])[0];
        var full = Meta(f).Info;
        var name = System.IO.Path.GetFileNameWithoutExtension(f.Name.Replace(".gcode.3mf", ".3mf", StringComparison.OrdinalIgnoreCase));
        var jobs = _store.Snapshot(d => d.Jobs.Where(j =>
                string.Equals(j.FilePath, f.FullName, StringComparison.OrdinalIgnoreCase) ||
                j.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                j.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(j => j.StartedAt).Take(30).ToList());
        return new { entry = e, info = full, jobs, plateUrl = $"https://app.local/plate?p={Uri.EscapeDataString(f.FullName)}&t={f.LastWriteTimeUtc.Ticks}" };
    }

    // ------------------------------------------------------------ Vorschaubilder

    private static string ThumbKey(FileInfo f)
    {
        // Ohne Ordner: beim Archivieren bleiben Größe und Zeit gleich, das Bild muss nicht neu entstehen
        var h = SHA1.HashData(Encoding.UTF8.GetBytes($"{f.Name.ToLowerInvariant()}|{f.Length}|{f.LastWriteTimeUtc.Ticks}"));
        return Convert.ToHexString(h)[..20].ToLowerInvariant();
    }

    private static string ThumbFile(string key) => System.IO.Path.Combine(AppPaths.Thumbs, key + ".img");
    private static string ThumbUrl(string key) => $"https://app.local/thumb/{key}";

    private static bool EnsureThumb(FileInfo f, string key)
    {
        var target = ThumbFile(key);
        if (File.Exists(target)) return true;
        var bytes = ModelReader.Thumbnail(f.FullName);
        if (bytes == null || bytes.Length == 0) return false;
        try { WriteAtomic(target, bytes); return true; } catch { return false; }
    }

    /// <summary>Erst in eine eigene .tmp schreiben, dann umbenennen: zwei gleichzeitige Listen oder ein Absturz
    /// hinterlassen nie ein halbes Vorschaubild.</summary>
    private static void WriteAtomic(string target, byte[] bytes)
    {
        var tmp = target + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, target, true);
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    public string SaveRenderedThumb(string path, string dataUrl)
    {
        Guard(path);
        var f = new FileInfo(path);
        var comma = dataUrl.IndexOf(',');
        var bytes = Convert.FromBase64String(comma >= 0 ? dataUrl[(comma + 1)..] : dataUrl);
        var key = ThumbKey(f);
        WriteAtomic(ThumbFile(key), bytes);
        return ThumbUrl(key);
    }

    public static string? ThumbPathForKey(string key)
    {
        if (key.Length != 20 || !key.All(Uri.IsHexDigit)) return null;
        var p = ThumbFile(key);
        return File.Exists(p) ? p : null;
    }

    /// <summary>Vorschaubild einer Datei als Cache-URL (für Druckaufträge).</summary>
    public string? ThumbUrlFor(string path)
    {
        try
        {
            var f = new FileInfo(path);
            if (!f.Exists) return null;
            var key = ThumbKey(f);
            if (File.Exists(ThumbFile(key)) || EnsureThumb(f, key))
            {
                // Dauerhafte Kopie, damit die Druckhistorie das Bild behält, auch wenn die Datei wandert
                var keep = System.IO.Path.Combine(AppPaths.Thumbs, "job-" + key + ".img");
                if (!File.Exists(keep))
                {
                    File.Copy(ThumbFile(key), keep, true);
                    File.SetLastWriteTimeUtc(keep, DateTime.UtcNow);   // Kopie behält sonst das alte Datum (Aufräumen)
                }
                return $"https://app.local/thumb/job-{key}";
            }
        }
        catch { }
        return null;
    }

    public static string? JobThumbPath(string id)
    {
        if (!id.StartsWith("job-") || !id[4..].All(Uri.IsHexDigit)) return null;
        var p = System.IO.Path.Combine(AppPaths.Thumbs, id + ".img");
        return File.Exists(p) ? p : null;
    }

    private DateTime _thumbsCleaned = DateTime.MinValue;

    /// <summary>Vorschaubilder aufräumen (höchstens einmal am Tag): Bilder gelöschter oder gekürzter Drucke und
    /// lange nicht neu erzeugte Vorschauen (ein neu geslicter Stand bekommt eine neue, die alte bliebe sonst ewig).
    /// Was noch gebraucht wird, entsteht beim nächsten Anzeigen neu.</summary>
    public void CleanupThumbs()
    {
        if (DateTime.UtcNow - _thumbsCleaned < TimeSpan.FromDays(1) || !Directory.Exists(AppPaths.Thumbs)) return;
        _thumbsCleaned = DateTime.UtcNow;
        var used = _store.Read(d => d.Jobs.Select(j => j.Thumb).OfType<string>().Select(t => t[(t.LastIndexOf('/') + 1)..])
            .ToHashSet(StringComparer.OrdinalIgnoreCase));
        foreach (var f in Directory.EnumerateFiles(AppPaths.Thumbs, "*.img"))
        {
            try
            {
                var id = System.IO.Path.GetFileNameWithoutExtension(f);
                var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(f);
                // Bild eines Drucks: erst nach einem Tag, falls der Druck es gerade erst bekommt
                if (id.StartsWith("job-") ? !used.Contains(id) && age > TimeSpan.FromDays(1) : age > TimeSpan.FromDays(180))
                    File.Delete(f);
            }
            catch { }
        }
    }

    public void ClearThumbCache()
    {
        foreach (var f in Directory.EnumerateFiles(AppPaths.Thumbs, "*.img").Where(f => !System.IO.Path.GetFileName(f).StartsWith("job-")))
            try { File.Delete(f); } catch { }
        _cache.Clear();
        _cacheDirty = true;
        SaveCache();
    }

    // ------------------------------------------------------------ Dateioperationen

    /// <summary>Windows lässt Punkte und Leerzeichen am Ende weg („Deko usw.“ → „Deko usw“): gleich so merken, sonst passen
    /// Projekte, Schlagwörter und Notizen nicht mehr zum Pfad.</summary>
    public static string CleanName(string name) => name.Trim().TrimEnd('.', ' ');

    public string Rename(string path, string newName)
    {
        Guard(path);
        GuardNotRoot(path);
        newName = CleanName(newName);
        if (newName.Length == 0 || newName.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("Der Name enthält Zeichen, die Windows nicht erlaubt.");
        var dir = System.IO.Path.GetDirectoryName(path)!;
        var target = System.IO.Path.Combine(dir, newName);
        if (Directory.Exists(path)) Directory.Move(path, target);
        else File.Move(path, target);
        RenameInQueue(path, target);
        MoveNotes(path, target);
        return target;
    }

    public List<string> Move(IEnumerable<string> paths, string targetDir, bool copy = false)
    {
        Guard(targetDir);
        Directory.CreateDirectory(targetDir);
        var result = new List<string>();
        foreach (var p in paths)
        {
            if (!copy) { Guard(p); GuardNotRoot(p); }
            var name = System.IO.Path.GetFileName(p.TrimEnd('\\'));
            if (InFolder(p, targetDir) && !copy)
            {
                result.Add(p);
                continue;
            }
            var target = Unique(System.IO.Path.Combine(targetDir, name));
            if (Directory.Exists(p))
            {
                // In sich selbst kopieren hört nie auf (jede Ebene enthält die nächste)
                if ((Sep(Full(target))).StartsWith(Sep(Full(p)), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Ein Ordner lässt sich nicht in sich selbst kopieren oder verschieben.");
                if (copy) CopyWhole(p, target);
                else
                {
                    // Directory.Move kann nicht zwischen Laufwerken (NAS → C:): dort kopieren und danach löschen
                    if (SameVolume(p, target)) { Directory.Move(p, target); MoveNotes(p, target); }
                    else
                    {
                        CopyWhole(p, target);
                        // Während des Kopierens kam eine Datei dazu oder etwas griff in die Kopie ein: dann bleibt das Original
                        if (!CopiedAll(p, target))
                            throw new IOException("Kopiert, aber nicht vollständig: Der Ordner wurde währenddessen geändert. Das Original bleibt, bitte vergleichen.");
                        // Die Kopie ist vollständig: Notizen gehören ab jetzt zu ihr, auch wenn das Original nicht ganz weggeht
                        MoveNotes(p, target);
                        try { DeleteTree(p); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            throw new IOException("Kopiert, aber das Original ließ sich nicht ganz löschen (Datei noch geöffnet?).");
                        }
                    }
                }
            }
            else if (copy) CopyFile(p, target);
            else
            {
                if (SameVolume(p, target)) File.Move(p, target);
                else
                {
                    CopyThenDelete(p, target);
                }
                RenameInQueue(p, target);
                MoveNotes(p, target);
            }
            result.Add(target);
        }
        return result;
    }

    /// <summary>Verschieben über Laufwerke: kopieren, dann das Original löschen. Nur wenn das Löschen wirklich scheitert
    /// (Rechte, NAS, Virenscanner), die Kopie wieder weg: alles bleibt, wie es war. Nach einem gelungenen Löschen nie mit
    /// File.Exists prüfen, eine zum Löschen vorgemerkte Datei gibt es da noch. Meldet das Löschen einen Fehler, obwohl das
    /// Original schon weg ist (NAS hat gelöscht, dann brach die Verbindung ab), bleibt die Kopie: sonst wäre die Datei an
    /// beiden Orten weg. Schreibschutz verhindert das Verschieben nicht (wie auf einem Laufwerk).</summary>
    public static void CopyThenDelete(string p, string target)
    {
        CopyFile(p, target);
        var attrs = File.GetAttributes(p);
        try
        {
            if (attrs.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(p, attrs & ~FileAttributes.ReadOnly);
            File.Delete(p);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // File.Exists meldet auch bei abgerissener Verbindung „nicht da“: nur bei erreichbarem Ordner gilt das Original als gelöscht
            var dir = System.IO.Path.GetDirectoryName(p);
            if (!File.Exists(p))
            {
                if (dir != null && Directory.Exists(dir)) return;
                // Ordner nicht erreichbar: Kopie behalten (nichts geht verloren), aber nicht als verschoben melden
                throw new IOException("Kopiert, aber das Original ließ sich nicht löschen (Ordner nicht erreichbar).");
            }
            try { File.SetAttributes(p, attrs); } catch { }
            try { File.SetAttributes(target, FileAttributes.Normal); File.Delete(target); } catch { }
            throw new IOException("Die Datei ließ sich nicht verschieben (noch geöffnet?).");
        }
    }

    /// <summary>Hauptfenster als Besitzer der Rückfragen von Windows (sonst liegen sie womöglich hinter der App).</summary>
    public static IntPtr OwnerWindow { get; set; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOp
    {
        public IntPtr Hwnd;
        public uint Func;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool AnyAborted;
        public IntPtr NameMappings;
        public string? Title;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref ShFileOp op);

    /// <summary>In den Papierkorb. Passt etwas nicht hinein (zu groß, Papierkorb abgeschaltet), fragt Windows vor dem
    /// endgültigen Löschen nach. Auf Netzlaufwerken und Wechseldatenträgern hat die Oberfläche das schon gesagt.</summary>
    private static void Recycle(string path)
    {
        // Mehr kann der Papierkorb von Windows nicht; endgültig löschen wäre etwas anderes als gewollt
        if (System.IO.Path.GetFullPath(path).Length >= 260) throw new IOException("Der Pfad ist zu lang für den Papierkorb. Bitte Datei oder Ordner kürzer benennen.");
        const ushort FofSilent = 0x4, FofNoConfirmation = 0x10, FofAllowUndo = 0x40, FofNoConfirmMkdir = 0x200, FofWantNukeWarning = 0x4000;
        var flags = (ushort)(FofSilent | FofNoConfirmation | FofAllowUndo | FofNoConfirmMkdir);
        if (!IsNetworkPath(path)) flags |= FofWantNukeWarning;
        var op = new ShFileOp { Hwnd = OwnerWindow, Func = 3 /* FO_DELETE */, From = System.IO.Path.GetFullPath(path) + "\0\0", Flags = flags };
        var rc = SHFileOperationW(ref op);
        if (op.AnyAborted) throw new IOException("Löschen abgebrochen.");
        if (rc != 0) throw new IOException("Die Datei ließ sich nicht löschen (noch geöffnet?).");
    }

    public static bool SameVolume(string a, string b) =>
        string.Equals(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(a)), System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    /// <summary>Kein Papierkorb, Löschen ist endgültig: Freigaben, Netzlaufwerke, aber auch USB-Sticks und SD-Karten.
    /// Nur feste Platten haben einen; im Zweifel lieber einmal zu viel warnen.</summary>
    public static bool IsNetworkPath(string path)
    {
        try
        {
            var full = System.IO.Path.GetFullPath(path);
            if (full.StartsWith(@"\\")) return true;
            var root = System.IO.Path.GetPathRoot(full);
            return string.IsNullOrEmpty(root) || new DriveInfo(root).DriveType != DriveType.Fixed;
        }
        catch { return true; }
    }

    /// <summary>Ordner an einen neuen Platz kopieren. Halbe Kopie nicht liegen lassen: sie sähe vollständig aus, und beim nächsten
    /// Versuch entstünde „Name (2)“.</summary>
    public static void CopyWhole(string src, string dst)
    {
        var part = PartFor(dst);
        try
        {
            CopyDir(src, part);
            // Virenscanner oder Suche haben eine frisch kopierte Datei noch offen: Windows benennt den Ordner dann kurz nicht um
            for (var i = 1; ; i++)
                try { Directory.Move(part, dst); break; }
                catch (Exception ex) when (i < 10 && !Directory.Exists(dst) && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(200); }
        }
        catch
        {
            try { DeleteTree(part); }
            catch (Exception ex) { Log.Info("Kopieren", $"{part}: {ex.Message}"); }
            throw;
        }
        finally { Release(part); }
    }

    /// <summary>Endung während des Kopierens. Eine eigene, nicht „.part“: das gilt als laufender Download von Firefox.</summary>
    public const string PartExt = ".mmkopie";

    /// <summary>Gerade beim Kopieren oder nach einem harten Programmende liegen geblieben (auch alles in so einem Ordner)?</summary>
    public static bool IsCopyRest(string path) =>
        path.EndsWith(PartExt, StringComparison.OrdinalIgnoreCase) || path.Contains(PartExt + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // Laufende Kopien: ihr Ziel ist kein alter Rest
    private static readonly HashSet<string> _copying = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Platz für die Kopie, bis <see cref="Release"/> reserviert. Ein alter Rest vom letzten Versuch weicht, eine noch
    /// laufende Kopie an dieselbe Stelle (zweimal gezogen) nie: sonst fehlten Dateien, und das Original würde danach gelöscht.</summary>
    private static string PartFor(string dst)
    {
        lock (_copying)
            for (var i = 1; ; i++)
            {
                var part = dst + (i == 1 ? "" : $" ({i})") + PartExt;
                if (_copying.Contains(part)) continue;
                try
                {
                    if (Directory.Exists(part)) DeleteTree(part);
                    else if (File.Exists(part)) { File.SetAttributes(part, FileAttributes.Normal); File.Delete(part); }
                }
                catch (Exception ex) { Log.Info("Kopieren", $"{part}: {ex.Message}"); }
                if (Directory.Exists(part) || File.Exists(part)) continue;
                _copying.Add(part);
                return part;
            }
    }

    private static void Release(string part)
    {
        lock (_copying) _copying.Remove(part);
    }

    /// <summary>Erst unter „….mmkopie“ kopieren, dann umbenennen: wird das Programm mittendrin beendet oder bricht das Netz ab,
    /// liegt unter dem echten Namen nie eine halbe Datei.</summary>
    private static void CopyFile(string src, string dst)
    {
        var part = PartFor(dst);
        try { File.Copy(src, part); File.Move(part, dst); }
        catch
        {
            try { if (File.Exists(part)) { File.SetAttributes(part, FileAttributes.Normal); File.Delete(part); } }
            catch (Exception ex) { Log.Info("Kopieren", $"{part}: {ex.Message}"); }
            throw;
        }
        finally { Release(part); }
    }

    /// <summary>Ordner endgültig löschen, auch mit schreibgeschützten Dateien darin (Directory.Delete bräche mittendrin ab).
    /// Verknüpfte Ordner bleiben außen vor: ihr Inhalt gehört nicht dazu.</summary>
    public static void DeleteTree(string dir)
    {
        if (new DirectoryInfo(dir).LinkTarget != null) { Directory.Delete(dir); return; }   // selbst nur eine Verknüpfung
        var inside = new DirectoryInfo(dir).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint });
        foreach (var e in inside.Prepend(new DirectoryInfo(dir)))
            if (e.Attributes.HasFlag(FileAttributes.ReadOnly)) e.Attributes &= ~FileAttributes.ReadOnly;
        Directory.Delete(dir, true);
    }

    /// <summary>Liegt jede Datei des Originals in gleicher Größe in der Kopie? Letzte Prüfung vor dem Löschen des Originals.</summary>
    public static bool CopiedAll(string src, string dst) =>
        Directory.GetFiles(src).All(f => new FileInfo(System.IO.Path.Combine(dst, System.IO.Path.GetFileName(f))) is { Exists: true } c && c.Length == new FileInfo(f).Length)
        && Directory.GetDirectories(src).All(d => System.IO.Path.Combine(dst, System.IO.Path.GetFileName(d)) is var t && Directory.Exists(t) && CopiedAll(d, t));

    private static void CopyDir(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, System.IO.Path.Combine(dst, System.IO.Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(src)) CopyDir(d, System.IO.Path.Combine(dst, System.IO.Path.GetFileName(d)));
    }

    public static string Unique(string target)
    {
        if (!File.Exists(target) && !Directory.Exists(target)) return target;
        var dir = System.IO.Path.GetDirectoryName(target)!;
        var name = System.IO.Path.GetFileName(target);
        var ext = name.EndsWith(".gcode.3mf", StringComparison.OrdinalIgnoreCase) ? ".gcode.3mf" : System.IO.Path.GetExtension(name);
        var stem = name[..^ext.Length];
        for (int i = 2; ; i++)
        {
            var t = System.IO.Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(t) && !Directory.Exists(t)) return t;
        }
    }

    public void Delete(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            Guard(p);
            GuardNotRoot(p);
            if (StillThere(p)) Recycle(p);
            _store.Write(d => DropPaths(d, p));
        }
    }

    /// <summary>Gibt es die Datei oder den Ordner noch? Ist schon der Ordner darüber weg (NAS aus), lässt sich das nicht sagen:
    /// dann Fehler, sonst gingen Projekt, Schlagwörter und Notiz verloren, die Datei aber nicht.</summary>
    public static bool StillThere(string path)
    {
        if (Directory.Exists(path) || File.Exists(path)) return true;
        if (!Directory.Exists(System.IO.Path.GetDirectoryName(path.TrimEnd('\\')))) throw new IOException("Der Ordner ist gerade nicht erreichbar.");
        return false;
    }

    public string NewFolder(string parent, string name)
    {
        Guard(parent);
        name = CleanName(name);
        if (name.Length == 0 || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("Der Ordnername enthält Zeichen, die Windows nicht erlaubt.");
        var p = Unique(System.IO.Path.Combine(parent, name));
        Directory.CreateDirectory(p);
        return p;
    }

    public List<string> Import(IEnumerable<string> sources, string targetDir)
    {
        Guard(targetDir);
        var list = new List<string>();
        // Von außen abgelegt wird immer kopiert, wie der Hinweis sagt: auch aus einem eigenen Ordner (NAS) bleibt das Original
        var into = Full(targetDir);
        foreach (var s in sources)
        {
            // Aus demselben Ordner abgelegt: nichts zu tun (sonst entstünde „Name (2)“)
            if (string.Equals(System.IO.Path.GetDirectoryName(Full(s)), into, StringComparison.OrdinalIgnoreCase)) continue;
            list.AddRange(Move([s], targetDir, copy: true));
        }
        return list;
    }

    public static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    public static void Reveal(string path)
    {
        if (path.Contains('"')) throw new InvalidOperationException("Ungültiger Pfad.");
        if (Directory.Exists(path)) Process.Start(Explorer, $"\"{path}\"");
        else Process.Start(Explorer, $"/select,\"{path}\"");
    }

    public void OpenInSlicer(string path)
    {
        var slicer = FindSlicer();
        if (slicer == null) { Open(path); return; }
        Process.Start(new ProcessStartInfo(slicer) { UseShellExecute = false, ArgumentList = { path } });
    }

    public string? FindSlicer()
    {
        var s = S.SlicerPath;
        if (!string.IsNullOrWhiteSpace(s) && File.Exists(s)) return s;
        string[] candidates =
        [
            @"C:\Program Files\Bambu Studio\bambu-studio.exe",
            @"C:\Program Files\BambuStudio\bambu-studio.exe",
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Bambu Studio\bambu-studio.exe"),
            @"C:\Program Files\OrcaSlicer\orca-slicer.exe",
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    // ------------------------------------------------------------ Notizen, Markierungen

    /// <summary>Ist das Laufwerk einer Datei da (je Laufwerk einmal geprüft)? Bei ausgeschaltetem NAS wartete sonst jede einzelne Dateiprüfung.</summary>
    public static Func<string, bool> DriveCheck()
    {
        var roots = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        return file =>
        {
            var r = System.IO.Path.GetPathRoot(file) ?? "";
            if (!roots.TryGetValue(r, out var ok)) roots[r] = ok = r.Length > 0 && Directory.Exists(r);
            return ok;
        };
    }

    /// <summary>Projekte und Schlagwörter mit der Zahl der Dateien, die es noch gibt.</summary>
    public object Collections()
    {
        // Nur Notizen mit Projekt oder Schlagwort zählen; die anderen (jeder Druck legt eine an) nicht auf dem NAS prüfen
        var reachable = DriveCheck();
        var notes = _store.Read(d => d.FileNotes.Where(n => n.Project.Length > 0 || n.Tags.Count > 0)
                .Select(n => (n.Path, n.Project, Tags: n.Tags.ToList())).ToList())
            .Where(n => IsAllowed(n.Path) && reachable(n.Path) && File.Exists(n.Path)).ToList();
        return new
        {
            projects = notes.Where(n => n.Project.Length > 0).GroupBy(n => n.Project, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => new { name = g.First().Project, count = g.Count() }).OrderBy(x => x.name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            tags = notes.SelectMany(n => n.Tags).Where(t => t.Length > 0).GroupBy(t => t, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => new { name = g.First(), count = g.Count() }).OrderByDescending(x => x.count).ThenBy(x => x.name).ToList(),
        };
    }

    /// <summary>Alle Dateien eines Projekts oder mit einem Schlagwort, quer durch Archiv, Warteschlange und Bibliotheken.</summary>
    public List<FileEntry> InCollection(string? project, string? tag)
    {
        var paths = _store.Read(d => d.FileNotes
            .Where(n => (project is { Length: > 0 } && n.Project.Equals(project, StringComparison.CurrentCultureIgnoreCase))
                     || (tag is { Length: > 0 } && n.Tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase)))
            .Select(n => n.Path).ToList());
        var reachable = DriveCheck();
        return Describe(paths.Where(p => IsAllowed(p) && reachable(p) && File.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).Select(p => new FileInfo(p))
            .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    /// <summary>Projekt oder Schlagwort umbenennen; leerer neuer Name entfernt es.</summary>
    public void RenameCollection(string kind, string from, string to)
    {
        to = to.Trim();
        _store.Write(d =>
        {
            foreach (var n in d.FileNotes)
            {
                if (kind == "project" && n.Project.Equals(from, StringComparison.CurrentCultureIgnoreCase)) n.Project = to;
                if (kind == "tag" && n.Tags.RemoveAll(t => t.Equals(from, StringComparison.CurrentCultureIgnoreCase)) > 0 && to.Length > 0 && !n.Tags.Contains(to, StringComparer.CurrentCultureIgnoreCase))
                    n.Tags.Add(to);
            }
        });
        FireChanged();
    }

    public FileNote SetNote(string path, Action<FileNote> change)
    {
        Guard(path);
        // Inzwischen verschoben (nach dem Druck ins Archiv): die Notiz hinge sonst an einem Pfad, den niemand mehr öffnet
        if (!StillThere(path)) throw new FileNotFoundException("Die Datei gibt es nicht mehr.");
        return _store.Write(d =>
        {
            var n = d.FileNotes.FirstOrDefault(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (n == null) d.FileNotes.Add(n = new FileNote { Path = path });
            change(n);
            return JsonSerializer.Deserialize<FileNote>(JsonSerializer.Serialize(n, Store.Json), Store.Json)!;
        });
    }

    /// <summary>Zieht Notizen, Druckaufträge und (bei Ordnern) die Warteschlangen-Reihenfolge auf den neuen Pfad nach.</summary>
    private void MoveNotes(string from, string to) =>
        _store.Write(d => MovePaths(d, from, to));

    /// <summary>Gelöscht: Notizen zu genau diesem Pfad und, bei einem Ordner, zu allem darunter.</summary>
    public static void DropPaths(AppData d, string path)
    {
        path = path.TrimEnd('\\');
        d.FileNotes.RemoveAll(n => n.Path.Equals(path, StringComparison.OrdinalIgnoreCase)
                                   || n.Path.StartsWith(Sep(path), StringComparison.OrdinalIgnoreCase));
        // Auch aus der Reihenfolge: eine neue Datei desselben Namens käme sonst auf den alten Platz
        d.Settings.QueueOrder.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase) || p.StartsWith(Sep(path), StringComparison.OrdinalIgnoreCase));
    }

    public static void MovePaths(AppData d, string from, string to)
    {
        from = from.TrimEnd('\\');
        to = to.TrimEnd('\\');
        // Datei: genau dieser Pfad. Ordner: auch alles darunter.
        string? Map(string? p) =>
            p == null ? null :
            p.Equals(from, StringComparison.OrdinalIgnoreCase) ? to :
            p.StartsWith(Sep(from), StringComparison.OrdinalIgnoreCase) ? to + p[from.Length..] : p;
        // Alte Notizen am Ziel (Datei dort wurde außerhalb gelöscht) weichen, sonst gäbe es zwei für denselben Pfad
        // (Nie die Notizen, die selbst gerade umziehen: Umbenennen nur in Groß-/Kleinschreibung oder auf denselben Namen)
        d.FileNotes.RemoveAll(n => (n.Path.Equals(to, StringComparison.OrdinalIgnoreCase) || n.Path.StartsWith(Sep(to), StringComparison.OrdinalIgnoreCase))
                                   && !n.Path.Equals(from, StringComparison.OrdinalIgnoreCase) && !n.Path.StartsWith(Sep(from), StringComparison.OrdinalIgnoreCase));
        foreach (var n in d.FileNotes) n.Path = Map(n.Path)!;
        foreach (var j in d.Jobs) (j.FilePath, j.Timelapse) = (Map(j.FilePath), Map(j.Timelapse));
        foreach (var v in d.Videos) v.Path = Map(v.Path)!;
        foreach (var s in d.Scheduled) s.Path = Map(s.Path)!;
        for (int i = 0; i < d.Settings.QueueOrder.Count; i++)
            if (d.Settings.QueueOrder[i].StartsWith(Sep(from), StringComparison.OrdinalIgnoreCase))
                d.Settings.QueueOrder[i] = Map(d.Settings.QueueOrder[i])!;
    }

    // ------------------------------------------------------------ Warteschlange und Archiv

    /// <summary>Modelldateien der Warteschlange. Liegt das Archiv darin, gehören dessen Dateien nicht dazu.</summary>
    private static List<FileInfo> QueueFiles(Settings s)
    {
        var archiveInside = !string.IsNullOrWhiteSpace(s.ArchiveFolder) && Under(Full(s.ArchiveFolder), s.QueueFolder)
            && Full(s.ArchiveFolder).Length > Full(s.QueueFolder).Length;
        return new DirectoryInfo(s.QueueFolder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            .Where(f => ModelReader.IsModelFile(f.Name) && !IsCopyRest(f.FullName) && !(archiveInside && Under(f.FullName, s.ArchiveFolder))).ToList();
    }

    public List<FileEntry> Queue()
    {
        var s = S;
        if (!Directory.Exists(s.QueueFolder)) return [];
        var files = QueueFiles(s);
        var order = _store.Read(d => d.Settings.QueueOrder.ToList());   // Kopie: der Drucker archiviert gleichzeitig
        files = files.OrderBy(f =>
        {
            var i = order.FindIndex(o => o.Equals(f.FullName, StringComparison.OrdinalIgnoreCase));
            return i < 0 ? int.MaxValue : i;
        }).ThenBy(f => f.CreationTime).ToList();
        return Describe(files);
    }

    /// <summary>Kann das in die Warteschlange? Nur einzelne Modelldateien: die Warteschlange zeigt nichts anderes,
    /// und ein Ordner käme mit allen Nebendateien hinein.</summary>
    public static bool Queueable(string path) => ModelReader.IsModelFile(path) && !Directory.Exists(path);

    /// <summary>Was von einem Pfad in die Warteschlange kommt: eine Modelldatei selbst, ein Ordner mit allen Modellen darin
    /// (einzeln, ohne Nebendateien), sonst nichts.</summary>
    public static IEnumerable<string> QueueFilesOf(string path)
    {
        if (Directory.Exists(path))
        {
            // Der Ordner selbst muss lesbar sein (sonst „Zugriff verweigert“ statt „keine Druckdateien“),
            // ein gesperrter Unterordner darf aber nicht den ganzen Import verhindern
            _ = Directory.EnumerateFileSystemEntries(path).FirstOrDefault();
            return Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.None })
                .Where(f => ModelReader.IsModelFile(f) && !IsUnfinishedDownload(f) && !IsCopyRest(f)).ToList();
        }
        return Queueable(path) ? [path] : [];
    }

    /// <summary>Alle Druckdateien aus mehreren Pfaden. Ein gesperrter Ordner hält die übrigen nicht auf; gemeldet wird er nur,
    /// wenn sonst nichts dabei war.</summary>
    public static List<string> QueueFilesOf(IEnumerable<string> paths)
    {
        var found = new List<string>();
        Exception? locked = null;
        foreach (var p in paths)
            try { found.AddRange(QueueFilesOf(p)); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { locked ??= ex; Log.Info("Import", $"{p}: {ex.Message}"); }
        if (found.Count == 0 && locked != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(locked);
        return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public List<string> Enqueue(IEnumerable<string> paths)
    {
        var s = S;
        var moved = new List<string>();
        var list = QueueFilesOf(paths);
        if (list.Count == 0) throw new InvalidOperationException("In die Warteschlange können nur 3MF-, G-Code-, STL-, OBJ- oder STEP-Dateien.");
        try
        {
            foreach (var p in list)
            {
                if (LocationOf(p) == "queue") { moved.Add(p); continue; }
                var copy = s.QueueMode == "copy" || !IsAllowed(p);
                moved.AddRange(Move([p], s.QueueFolder, copy));
            }
        }
        finally { if (moved.Count > 0) _store.Write(d => AddToQueue(d.Settings, moved)); }
        return moved;
    }

    public void Reorder(List<string> paths)
    {
        // Außerhalb der Speichersperre prüfen (auf dem NAS kostet jede Datei einen Netzwerkaufruf).
        // Ist der Ordner nicht erreichbar (NAS aus), nichts streichen: sonst wäre die ganze Reihenfolge weg.
        var before = _store.Read(d => d.Settings.QueueOrder.ToList());
        var wanted = paths.Concat(before.Where(p => !paths.Contains(p, StringComparer.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var keep = Directory.Exists(S.QueueFolder) ? wanted.Where(File.Exists).ToList() : wanted;
        _store.Write(d =>
        {
            // Inzwischen neu eingereiht (Druckende, Download): nicht verlieren
            var added = d.Settings.QueueOrder.Where(p => !before.Contains(p, StringComparer.OrdinalIgnoreCase) && !keep.Contains(p, StringComparer.OrdinalIgnoreCase));
            d.Settings.QueueOrder = keep.Concat(added).ToList();
        });
    }

    public string Dequeue(string path, string? targetDir)
    {
        var s = S;
        var target = targetDir ?? s.Libraries.FirstOrDefault()?.Path ?? s.QueueFolder;
        var r = Move([path], target)[0];
        _store.Write(d => d.Settings.QueueOrder.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase)));
        return r;
    }

    public string Archive(string path)
    {
        var s = S;
        var target = s.ArchiveByMonth ? System.IO.Path.Combine(s.ArchiveFolder, DateTime.Now.ToString("yyyy-MM")) : s.ArchiveFolder;
        var r = Move([path], target)[0];
        _store.Write(d => d.Settings.QueueOrder.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase)));
        return r;
    }

    /// <summary>Zurück in die Warteschlange: der Druck, nach dem sie ins Archiv kam, war doch nicht fertig.</summary>
    public string Unarchive(string path)
    {
        var r = Move([path], S.QueueFolder)[0];
        _store.Write(d => AddToQueue(d.Settings, [r]));
        return r;
    }

    private void RenameInQueue(string from, string to) =>
        _store.Write(d =>
        {
            var i = d.Settings.QueueOrder.FindIndex(p => p.Equals(from, StringComparison.OrdinalIgnoreCase));
            if (i >= 0)
            {
                if (LocationOf(to) == "queue") d.Settings.QueueOrder[i] = to;
                else d.Settings.QueueOrder.RemoveAt(i);
            }
        });

    /// <summary>Sucht eine Datei in allen Ordnern anhand des Namens (für Drucke, die am Drucker gestartet wurden).</summary>
    public string? FindByName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var stem = StripExt(name);
        // Warteschlange zuerst (dort liegt, was gerade gedruckt wird), dann Bibliotheken, das Archiv zuletzt:
        // eine schon einmal gedruckte Datei liegt sonst auch als alte Fassung im Archiv
        var s = S;
        var roots = new[] { s.QueueFolder }.Concat(s.Libraries.Select(l => l.Path)).Append(s.ArchiveFolder)
            .Where(p => !string.IsNullOrWhiteSpace(p)).Select(Full).Distinct(StringComparer.OrdinalIgnoreCase);
        string? archived = null;
        var walked = new List<string>();
        foreach (var r in roots)
        {
            // Schon mit einer früheren Wurzel durchsucht (Archiv in der Bibliothek): nicht noch einmal
            if (walked.Any(o => r.StartsWith(Sep(o), StringComparison.OrdinalIgnoreCase)) || !Directory.Exists(r)) continue;
            walked.Add(r);
            foreach (var f in Directory.EnumerateFiles(r, "*.3mf", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                if (!StripExt(System.IO.Path.GetFileName(f)).Equals(stem, StringComparison.OrdinalIgnoreCase) || IsCopyRest(f)) continue;
                if (LocationOf(f) != "archive") return f;
                archived ??= f;
            }
        }
        return archived;
    }

    public static string StripExt(string n)
    {
        foreach (var e in new[] { ".gcode.3mf", ".3mf", ".gcode", ".bgcode" })
            if (n.EndsWith(e, StringComparison.OrdinalIgnoreCase)) return n[..^e.Length];
        return n;
    }

    /// <summary>Datei gerade nicht lesbar (Netz, Sperre): kein „nicht geslict“, sondern später noch einmal versuchen.</summary>
    public sealed class ReadFailedException(string message) : IOException(message);

    public ModelInfo InfoFor(string path)
    {
        var info = Meta(new FileInfo(path)).Info;
        if (info.Error != null && info.Transient) throw new ReadFailedException(info.Error);
        return info;
    }

    // ------------------------------------------------------------ Überwachung

    private volatile bool _disposed;

    public void RestartWatchers()
    {
        lock (_watchers) RestartWatchersLocked();
    }

    private void RestartWatchersLocked()
    {
        // Die alten Wächter laufen weiter, bis die neuen stehen: ein ausgeschaltetes NAS bremst das Aufsetzen sonst
        // um seine Wartezeit, und so lange gingen Änderungen und neue Downloads unbemerkt durch
        var old = _watchers.ToList();
        _watchers.Clear();
        try { RestartWatchersCore(); }
        finally { foreach (var w in old) w.Dispose(); }
        // Ein Ordner ist wieder da (NAS hochgefahren) oder ein Wächter war ausgefallen: was inzwischen geschah, hat niemand gemeldet
        var back = _missingRoots.Any(r => Directory.Exists(r));
        _missingRoots = AllRootPaths().Append(S.DownloadsFolder).Where(r => r.Length > 0 && !Directory.Exists(r)).ToList();
        if (_disposed || (!back && !_watcherLost)) return;
        _watcherLost = false;
        try { _changeTimer.Change(500, Timeout.Infinite); } catch (ObjectDisposedException) { }
    }

    private List<string> _missingRoots = [];
    private volatile bool _watcherLost;

    private void RestartWatchersCore()
    {
        // Beim Beenden kann der Start im Hintergrund (NAS mit langer Wartezeit) noch laufen: dann keine neuen Wächter
        if (_disposed) return;
        var missing = false;
        foreach (var r in AllRootPaths())
        {
            if (!Directory.Exists(r)) { missing = true; continue; }
            // verschachtelte Wurzeln nur einmal überwachen; aus dem Ziel einer Verknüpfung (Junction) meldet der äußere Wächter nichts
            if (!IsLink(r) && AllRootPaths().Any(o => !o.Equals(r, StringComparison.OrdinalIgnoreCase) && r.StartsWith(Sep(o), StringComparison.OrdinalIgnoreCase))) continue;
            try
            {
                var w = new FileSystemWatcher(r) { IncludeSubdirectories = true, InternalBufferSize = 64 * 1024 };
                w.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size;
                FileSystemEventHandler h = (_, e) => Touch(e.FullPath);
                // Liegt der Download-Ordner in einer Bibliothek, meldet dieser Wächter die neuen Downloads
                w.Created += (_, e) => { Touch(e.FullPath); if (InDownloads(e.FullPath)) DownloadSeen(e.FullPath); };
                w.Deleted += h; w.Changed += h;
                w.Renamed += (_, e) => { Touch(e.OldFullPath); Touch(e.FullPath); if (InDownloads(e.FullPath) && FinishedDownload(e.OldFullPath)) DownloadSeen(e.FullPath); };
                w.Error += (_, _) => RestartWatchersLater();
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
                _watchFailed.TryRemove(r, out _);
            }
            catch (Exception ex)
            {
                // Bei jedem Versuch alle 5 Minuten wieder: nur das erste Mal ins Protokoll
                if (_watchFailed.TryAdd(r, 0)) Log.Error("Watcher", ex);
                missing = true;
            }
            if (_disposed) break;
        }
        // Download-Ordner nur oberste Ebene, ohne Unterordner
        try
        {
            var dl = DownloadsDir;
            // Eigener Download-Ordner auf NAS oder USB, der noch nicht da ist: wie die Bibliotheken später neu versuchen
            if (!Directory.Exists(dl) && S.DownloadsFolder.Length > 0) missing = true;
            if (Directory.Exists(dl) && !IsUnderRoots(dl))
            {
                var w = new FileSystemWatcher(dl) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
                w.Created += (_, e) => { Touch(e.FullPath); DownloadSeen(e.FullPath); };
                w.Deleted += (_, e) => Touch(e.FullPath);
                w.Renamed += (_, e) => { Touch(e.OldFullPath); Touch(e.FullPath); if (FinishedDownload(e.OldFullPath)) DownloadSeen(e.FullPath); };
                w.Error += (_, _) => RestartWatchersLater();
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
                _watchFailed.TryRemove("downloads", out _);
            }
        }
        catch (Exception ex)
        {
            // Nur beim ersten Mal protokollieren: der Neuversuch läuft alle 5 Minuten
            if (_watchFailed.TryAdd("downloads", 0)) Log.Error("Watcher", ex);
            missing = true;
        }
        // Während des Aufsetzens beendet (Dispose kam nicht an die Sperre): selbst aufräumen
        if (_disposed)
        {
            foreach (var w in _watchers) w.Dispose();
            _watchers.Clear();
        }
        // Ein Ordner fehlt (NAS bootet noch, ist aus): alle 5 Minuten wieder versuchen, nicht erst in der stündlichen Runde
        else if (missing) RetryMissingLater();
    }

    private readonly ConcurrentDictionary<string, byte> _watchFailed = new(StringComparer.OrdinalIgnoreCase);
    private int _retryPending;

    /// <summary>Eigener Termin, damit er den schnellen Neustart nach einem Wächter-Ausfall nicht verdrängt.</summary>
    private void RetryMissingLater()
    {
        if (Interlocked.Exchange(ref _retryPending, 1) == 1) return;
        Task.Delay(TimeSpan.FromMinutes(5)).ContinueWith(_ =>
        {
            Interlocked.Exchange(ref _retryPending, 0);
            if (_disposed) return;
            try { RestartWatchers(); } catch (Exception ex) { Log.Error("Watcher", ex); }
        });
    }

    private int _restartPending;

    /// <summary>Wächter fällt aus (NAS weg, Netzwerk getrennt): in einer Minute alle neu aufsetzen.</summary>
    private void RestartWatchersLater()
    {
        _watcherLost = true;
        if (Interlocked.Exchange(ref _restartPending, 1) == 1) return;
        Task.Delay(TimeSpan.FromMinutes(1)).ContinueWith(_ =>
        {
            Interlocked.Exchange(ref _restartPending, 0);
            if (_disposed) return;
            try { RestartWatchers(); } catch (Exception ex) { Log.Error("Watcher", ex); }
        });
    }

    private static bool IsLink(string dir)
    {
        try { return new DirectoryInfo(dir).LinkTarget != null; } catch { return false; }
    }

    private bool IsUnderRoots(string dir)
    {
        var f = Full(dir);
        return AllRootPaths().Any(r => f.Equals(r, StringComparison.OrdinalIgnoreCase) || f.StartsWith(Sep(r), StringComparison.OrdinalIgnoreCase));
    }

    private void Touch(string path)
    {
        lock (_changedDirs) _changedDirs.Add(System.IO.Path.GetDirectoryName(path) ?? path);
        try { _changeTimer.Change(500, Timeout.Infinite); } catch (ObjectDisposedException) { }
    }

    private void FireChanged()
    {
        string[] dirs;
        lock (_changedDirs) { dirs = _changedDirs.ToArray(); _changedDirs.Clear(); }
        Changed?.Invoke(dirs);
    }

    // ------------------------------------------------------------ Cache

    private void LoadCache()
    {
        try
        {
            foreach (var old in new[] { "dateien-index.json", "dateien-index-2.json", "dateien-index-3.json" })
                try { File.Delete(Path.Combine(AppPaths.Local, old)); } catch { }
            if (!File.Exists(_cacheFile)) return;
            var d = JsonSerializer.Deserialize<Dictionary<string, CacheItem>>(File.ReadAllText(_cacheFile), Store.Json);
            if (d != null) foreach (var kv in d) _cache[kv.Key] = kv.Value;
        }
        catch { }
    }

    private volatile bool _cacheDirty;
    private int _cacheSaving;
    private DateTime _cachePruned = DateTime.MinValue;

    private void SaveCache()
    {
        // Nur bei neuen Einträgen, nie zweimal gleichzeitig (Zeitgeber, Beenden, Vorschaubilder leeren)
        if (!_cacheDirty || Interlocked.Exchange(ref _cacheSaving, 1) == 1) return;
        try
        {
            _cacheDirty = false;
            // Verschwundene Dateien nur selten aussortieren: auf dem NAS kostet jede Prüfung einen Netzwerkaufruf
            var prune = DateTime.UtcNow - _cachePruned > TimeSpan.FromHours(6);
            if (prune) _cachePruned = DateTime.UtcNow;
            // Einträge auf gerade nicht erreichbaren Laufwerken (NAS aus) behalten, sonst wird später alles neu gelesen.
            // Nur das Laufwerk zählt: ein umbenannter oder gelöschter Ordner auf einem erreichbaren Laufwerk fliegt raus.
            var reachable = DriveCheck();
            var gone = prune ? _cache.Keys.Where(k => reachable(k) && !File.Exists(k)).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
            // Aussortiertes auch aus dem Speicher nehmen, sonst schreibt es das nächste Speichern wieder zurück
            // (nur genau diese: was während der Prüfung dazukam, bleibt)
            foreach (var k in gone) _cache.TryRemove(k, out _);
            var snapshot = _cache.Where(kv => !gone.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
            File.WriteAllText(_cacheFile, JsonSerializer.Serialize(snapshot, Store.Json));
        }
        catch (Exception ex) { Log.Error("Cache", ex); _cacheDirty = true; }
        finally { Volatile.Write(ref _cacheSaving, 0); }
    }

    public void Dispose()
    {
        _disposed = true;
        // Höchstens kurz warten: hängt das Aufsetzen an einem NAS, räumt es nach dem Ende selbst auf
        if (Monitor.TryEnter(_watchers, 2000))
        {
            try
            {
                foreach (var w in _watchers) w.Dispose();
                _watchers.Clear();
            }
            finally { Monitor.Exit(_watchers); }
        }
        foreach (var t in _pendingDownloads.Values) t.Dispose();
        _changeTimer.Dispose();
        _saveTimer.Dispose();
        SaveCache();
    }
}
