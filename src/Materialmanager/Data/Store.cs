using System.Text.Json;
using System.Text.Json.Serialization;

namespace Materialmanager.Data;

/// <summary>
/// Hält alle Daten im Speicher und schreibt sie verzögert und atomar nach %APPDATA%\Materialmanager\daten.json.
/// Jeder Zugriff läuft über <see cref="Read{T}"/> oder <see cref="Write{T}"/>.
/// </summary>
public sealed class Store : IDisposable
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private readonly string _file = Path.Combine(AppPaths.Data, "daten.json");
    private readonly object _gate = new();
    private readonly object _fileGate = new();
    private readonly System.Threading.Timer _timer;
    private AppData _data;
    private bool _dirty;

    public event Action? Changed;

    public Store()
    {
        _data = Load();
        Migrate(_data);
        _timer = new System.Threading.Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        DailyBackup();
    }

    public string FilePath => _file;

    /// <summary>Sieht der Text wie eine Sicherung des Materialmanagers aus? Ein Studio-Profil oder „{}“ würde sonst alles leeren.</summary>
    public static bool LooksLikeBackup(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            return doc.RootElement.EnumerateObject().Any(p => p.Name.ToLowerInvariant() is "settings" or "spools" or "jobs" or "printers");
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Gesetzt, wenn daten.json beim Start nicht lesbar war; die App zeigt dann einen Hinweis.</summary>
    public string? LoadProblem { get; private set; }
    // false, solange auf der Platte noch die unlesbare Datei liegt (bis zum ersten Schreiben guter Daten)
    private volatile bool _fileReadable = true;

    public T Read<T>(Func<AppData, T> f)
    {
        lock (_gate) return f(_data);
    }

    public T Write<T>(Func<AppData, T> f)
    {
        T r;
        lock (_gate)
        {
            r = f(_data);
            _dirty = true;
        }
        _timer.Change(400, Timeout.Infinite);
        Changed?.Invoke();
        return r;
    }

    public void Write(Action<AppData> f) => Write(d => { f(d); return 0; });

    /// <summary>Tiefe Kopie, damit die Oberfläche nie mit den Live-Objekten arbeitet.</summary>
    public T Snapshot<T>(Func<AppData, T> f)
    {
        lock (_gate)
        {
            var obj = f(_data);
            var s = JsonSerializer.Serialize(obj, Json);
            return JsonSerializer.Deserialize<T>(s, Json)!;
        }
    }

    public void Replace(AppData data)
    {
        Migrate(data);
        lock (_gate) { _data = data; _dirty = true; }
        Flush();
        LoadProblem = null;   // Sicherung eingespielt: ab jetzt wieder normal sichern und aufräumen
        Changed?.Invoke();
    }

    public string ExportJson()
    {
        lock (_gate) return JsonSerializer.Serialize(_data, Json);
    }

    /// <summary>Schreibt ungespeicherte Änderungen. Gibt false zurück, wenn das Schreiben scheiterte.</summary>
    public bool Flush()
    {
        lock (_fileGate)
        {
            string json;
            lock (_gate)
            {
                if (!_dirty) return true;
                json = JsonSerializer.Serialize(_data, Json);
                _dirty = false;
            }
            try
            {
                var tmp = _file + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(_file)) File.Replace(tmp, _file, null);
                else File.Move(tmp, _file);
                _fileReadable = true;
                return true;
            }
            catch (Exception ex)
            {
                // z. B. hält ein Sicherungsprogramm die Datei gerade offen: später erneut versuchen
                Log.Error("Store", ex);
                lock (_gate) _dirty = true;
                try { _timer.Change(3000, Timeout.Infinite); } catch (ObjectDisposedException) { }
                return false;
            }
        }
    }

    private AppData Load()
    {
        try
        {
            if (File.Exists(_file))
                return JsonSerializer.Deserialize<AppData>(File.ReadAllText(_file), Json) ?? new AppData();
        }
        catch (Exception ex)
        {
            Log.Error("Store.Load", ex);
            // Defekte Datei nicht überschreiben, sondern beiseitelegen.
            var aside = _file + $".defekt-{DateTime.Now:yyyyMMdd-HHmmss}";
            try { File.Copy(_file, aside, true); } catch { }
            _fileReadable = false;
            LoadProblem = "Die gespeicherten Daten ließen sich nicht lesen, deshalb startet der Materialmanager mit leerem Bestand.\n\n" +
                          $"Die alte Datei liegt unverändert als\n{aside}\n\n" +
                          $"Tägliche Sicherungen findest du in\n{AppPaths.Backups}\n\nEine davon lässt sich unter Einstellungen → Daten → Sicherung einspielen.";
        }
        return new AppData();
    }

    private static void Migrate(AppData d)
    {
        d.Settings ??= new Settings();
        d.Settings.BrandSpoolWeights = new Dictionary<string, double>(d.Settings.BrandSpoolWeights ?? [], StringComparer.OrdinalIgnoreCase);
        if (d.Settings.Libraries.Count == 0)
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var root = Path.Combine(docs, "3D-Druck");
            d.Settings.Libraries.Add(new LibraryFolder { Name = "3D-Druck", Path = root });
        }
        var first = d.Settings.Libraries[0].Path;
        if (string.IsNullOrWhiteSpace(d.Settings.QueueFolder)) d.Settings.QueueFolder = Path.Combine(first, "Warteschlange");
        if (string.IsNullOrWhiteSpace(d.Settings.ArchiveFolder)) d.Settings.ArchiveFolder = Path.Combine(first, "Archiv");
        foreach (var s in d.Spools)
        {
            s.Colors ??= ["#FFFFFF"];
            if (s.Colors.Count == 0) s.Colors.Add("#FFFFFF");
            s.Tags ??= [];
            if (s.Number <= 0) s.Number = d.NextSpoolNumber++;
        }
        if (d.Spools.Count > 0) d.NextSpoolNumber = Math.Max(d.NextSpoolNumber, d.Spools.Max(s => s.Number) + 1);
    }

    // Beim Start nur der Programmordner: ein abgeschaltetes NAS würde sonst den Start um den Netzwerk-Timeout bremsen.
    // Der zweite Ordner kommt 15 Sekunden später in der Hintergrundpflege dran.
    private void DailyBackup() => Backup(false, extraFolder: false);

    /// <summary>
    /// Tägliche Sicherung (einmal am Tag, mit force sofort) im Programmordner und, falls eingestellt, in einem zweiten Ordner.
    /// Je Ordner bleiben die neuesten Sicherungen der eingestellten Anzahl Tage. Gibt die geschriebenen Dateien zurück.
    /// </summary>
    public List<string> Backup(bool force, bool extraFolder = true)
    {
        var written = new List<string>();
        // Unlesbare Datendatei beim Start: weiter sichern (neue Eingaben sollen nicht verloren gehen),
        // aber keine alte Sicherung löschen, solange darunter noch die guten von vor dem Fehler liegen
        var prune = LoadProblem == null;
        if (!_fileReadable && !force) return written;   // die kaputte Datei selbst nie als Sicherung ablegen
        var (keep, extra) = Read(d => (Math.Clamp(d.Settings.BackupKeepDays, 1, 3650), d.Settings.BackupFolder.Trim()));
        if (force) Flush();
        if (!File.Exists(_file)) return written;
        var dirs = new List<string> { AppPaths.Backups };
        if (extra.Length > 0 && extraFolder) dirs.Add(extra);
        foreach (var dir in dirs)
        {
            try
            {
                Directory.CreateDirectory(dir);
                // „Jetzt sichern“ bekommt eine eigene Datei mit Uhrzeit, die Sicherung des Tages bleibt unberührt
                var target = Path.Combine(dir, force ? $"daten-{DateTime.Now:yyyy-MM-dd-HHmmss}.json" : $"daten-{DateTime.Now:yyyy-MM-dd}.json");
                if (force || !File.Exists(target))
                {
                    var tmp = target + ".tmp";
                    File.Copy(_file, tmp, true);
                    File.Move(tmp, target, true);
                    written.Add(target);
                }
                if (prune)
                    foreach (var old in BackupsToDrop(new DirectoryInfo(dir).GetFiles("daten-*.json").Select(f => f.Name), keep))
                        File.Delete(Path.Combine(dir, old));
                if (dir == extra) SetExtraError("");
            }
            catch (Exception ex)
            {
                Log.Error("Backup", ex);
                var msg = $"Sicherung nach {dir} fehlgeschlagen: {ex.Message}";
                if (dir == extra) SetExtraError(msg);
                if (force) throw new IOException(msg, ex);
            }
        }
        return written;
    }

    private void SetExtraError(string msg)
    {
        if (Read(d => d.Settings.BackupFolderError) != msg) Write(d => d.Settings.BackupFolderError = msg);
    }

    /// <summary>Nur eigene Dateien: von den täglichen (daten-JJJJ-MM-TT.json) bleiben die neuesten „keep“,
    /// von den Sicherungen per Knopf (daten-JJJJ-MM-TT-hhmmss.json) die neuesten zehn.</summary>
    public static IEnumerable<string> BackupsToDrop(IEnumerable<string> names, int keep)
    {
        var list = names.ToList();
        var daily = list.Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, @"^daten-\d{4}-\d{2}-\d{2}\.json$"))
            .OrderByDescending(n => n, StringComparer.Ordinal).Skip(keep);
        var manual = list.Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, @"^daten-\d{4}-\d{2}-\d{2}-\d{6}\.json$"))
            .OrderByDescending(n => n, StringComparer.Ordinal).Skip(10);
        return daily.Concat(manual);
    }

    public void Dispose()
    {
        _timer.Dispose();
        for (int i = 0; i < 3 && !Flush(); i++) Thread.Sleep(400);
    }
}
