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

    /// <summary>Das Speichern scheitert seit etwa 15 Sekunden: einmal melden, sonst merkt es niemand vor dem Beenden.</summary>
    public event Action? SaveFailing;
    private int _saveFails;

    public Store()
    {
        (_data, LoadProblem, _readOnly, _fileReadable) = LoadFrom(_file, out var tmpNewer);
        Migrate(_data);
        _timer = new System.Threading.Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        // Neuerer Stand kam aus der Zwischendatei: gleich in die Hauptdatei, sonst sichern Tagessicherung und
        // „Jetzt sichern“ noch den alten Stand
        if (tmpNewer) { lock (_gate) _dirty = true; Flush(); }
        DailyBackup();
    }

    public string FilePath => _file;

    /// <summary>Sieht der Text wie eine Sicherung des Materialmanagers aus? Ein Studio-Profil oder „{}“ würde sonst alles leeren.</summary>
    /// <summary>Genau so geschrieben, wie das Einlesen es erwartet: „Settings“ statt „settings“ würde sonst still zu leeren Daten.</summary>
    public static bool LooksLikeBackup(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("settings", out var s) && s.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("spools", out var sp) && sp.ValueKind == JsonValueKind.Array;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Gesetzt, wenn daten.json beim Start nicht lesbar war; die App zeigt dann einen Hinweis.</summary>
    public string? LoadProblem { get; private set; }
    // false, solange auf der Platte noch die unlesbare Datei liegt (bis zum ersten Schreiben guter Daten)
    private volatile bool _fileReadable = true;
    // Die Datei war beim Start gesperrt: nie darüber schreiben, das Programm beendet sich (MainForm)
    private readonly bool _readOnly;
    public bool ReadOnly => _readOnly;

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

    /// <summary>Speichern ohne Änderungsmeldung an die Oberfläche: für Werte, die sie nicht aus den Daten liest
    /// (Fortschritt eines Drucks kommt über den Druckerstatus). Sonst lüde jeder Prozentschritt alles neu.</summary>
    public void WriteQuiet(Action<AppData> f)
    {
        lock (_gate) { f(_data); _dirty = true; }
        _timer.Change(400, Timeout.Infinite);
    }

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
        if (_readOnly) return false;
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
                // Erst ganz auf der Platte, dann umbenennen: sonst bleibt nach einem Stromausfall eine leere Datei
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(System.Text.Encoding.UTF8.GetBytes(json));
                    fs.Flush(true);
                }
                // Der vorige Stand bleibt als .bak: ist die neue Datei doch kaputt, startet das Programm damit
                if (File.Exists(_file)) File.Replace(tmp, _file, _file + ".bak");
                else File.Move(tmp, _file);
                _fileReadable = true;
                _saveFails = 0;
                return true;
            }
            catch (Exception ex)
            {
                // z. B. hält ein Sicherungsprogramm die Datei gerade offen: später erneut versuchen
                Log.Error("Store", ex);
                lock (_gate) _dirty = true;
                try { _timer.Change(3000, Timeout.Infinite); } catch (ObjectDisposedException) { }
                if (++_saveFails == 5) SaveFailing?.Invoke();
                return false;
            }
        }
    }

    /// <summary>
    /// Liest die Datendatei. Gesperrt (Sicherungsprogramm, Virenscanner): einige Sekunden neu versuchen, sonst nur lesend
    /// (das Programm beendet sich, statt die guten Daten mit leerem Bestand zu überschreiben). Kaputt: den letzten Stand
    /// (.bak) nehmen, sonst leer beginnen; die kaputte Datei bleibt daneben liegen.
    /// </summary>
    private static bool TmpIsNewer(string file)
    {
        try
        {
            var tmp = new FileInfo(file + ".tmp");
            return tmp.Exists && tmp.Length > 0 && tmp.LastWriteTimeUtc > File.GetLastWriteTimeUtc(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Leergewichte je Marke ohne Rücksicht auf Groß/klein; doppelte Marken („Sunlu“, „SUNLU“): der letzte Wert gilt,
    /// statt dass das Anlegen des Wörterbuchs mit einem Fehler abbricht.</summary>
    public static Dictionary<string, double> CaseFree(IEnumerable<KeyValuePair<string, double>>? src)
    {
        var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in src ?? []) if (k != null) d[k] = v;
        return d;
    }

    public static (AppData Data, string? Problem, bool ReadOnly, bool FileReadable) LoadFrom(string file, int tries = 15) => LoadFrom(file, out _, tries);

    /// <param name="fromTmp">Der Stand kam aus der neueren Zwischendatei (dann gleich in die Hauptdatei schreiben).</param>
    public static (AppData Data, string? Problem, bool ReadOnly, bool FileReadable) LoadFrom(string file, out bool fromTmp, int tries = 15)
    {
        fromTmp = false;
        if (!File.Exists(file))
        {
            // Beim Speichern wird die Datei kurz zur .bak, dann die fertige .tmp zur Datei. Absturz genau dazwischen
            // (nur dann liegt die .tmp noch da): die .tmp ist der neueste Stand, sonst die .bak.
            // Ohne .tmp hat jemand die Datei bewusst gelöscht: dann wirklich leer beginnen.
            if (File.Exists(file + ".tmp"))
                foreach (var candidate in new[] { file + ".tmp", file + ".bak" })
                {
                    try
                    {
                        // Wie aus der .tmp: gleich als Hauptdatei speichern, sonst gäbe es bis zur ersten Änderung weder Datei noch Sicherung
                        if (File.Exists(candidate) && JsonSerializer.Deserialize<AppData>(File.ReadAllText(candidate), Json) is { } last)
                        {
                            fromTmp = true;
                            return (last, null, false, false);
                        }
                    }
                    catch (Exception ex) { Log.Error("Store.Load", ex); }
                }
            return (new AppData(), null, false, true);
        }
        // Speichern schreibt erst die .tmp, dann den Tausch. Scheiterte der Tausch (Datei beim Beenden gesperrt),
        // liegt der neueste Stand nur in der .tmp: dann die nehmen, sonst gingen die letzten Änderungen still verloren
        try
        {
            var tmp = new FileInfo(file + ".tmp");
            if (TmpIsNewer(file) && LooksLikeBackup(File.ReadAllText(tmp.FullName))
                && JsonSerializer.Deserialize<AppData>(File.ReadAllText(tmp.FullName), Json) is { } newer)
            {
                Log.Info("Store.Load", "Neuerer Stand aus der Zwischendatei übernommen");
                fromTmp = true;
                return (newer, null, false, true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Error("Store.Load", ex); }

        string? text = null;
        for (var i = 0; i < tries && text == null; i++)
        {
            try { text = File.ReadAllText(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (i == tries - 1)
                {
                    Log.Error("Store.Load", ex);
                    return (new AppData(), $"Die Datei mit deinen Daten ist gerade gesperrt (z. B. durch ein Sicherungsprogramm):\n{file}\n\n" +
                        "Damit nichts überschrieben wird, beendet sich der Materialmanager jetzt. Bitte gleich noch einmal starten.", true, false);
                }
                Thread.Sleep(300);
            }
        }
        try { return (JsonSerializer.Deserialize<AppData>(text!, Json) ?? new AppData(), null, false, true); }
        catch (JsonException ex) { Log.Error("Store.Load", ex); }

        // Defekte Datei nicht überschreiben, sondern beiseitelegen. Geht das nicht, nur lesend.
        var aside = file + $".defekt-{DateTime.Now:yyyyMMdd-HHmmss}";
        try { File.Copy(file, aside, true); }
        catch (Exception ex)
        {
            Log.Error("Store.Load", ex);
            return (new AppData(), $"Die Datei mit deinen Daten ist beschädigt und ließ sich nicht sichern:\n{file}\n\n" +
                "Damit nichts verloren geht, beendet sich der Materialmanager jetzt.", true, false);
        }
        try
        {
            if (File.Exists(file + ".bak") && JsonSerializer.Deserialize<AppData>(File.ReadAllText(file + ".bak"), Json) is { } bak)
                return (bak, "Die gespeicherten Daten waren beschädigt. Der Materialmanager hat den Stand vor der letzten Änderung geladen.\n\n" +
                    $"Die beschädigte Datei liegt als\n{aside}", false, false);   // die kaputte Datei nicht als Tagessicherung ablegen
        }
        catch (Exception ex) { Log.Error("Store.Load", ex); }
        return (new AppData(), "Die gespeicherten Daten ließen sich nicht lesen, deshalb startet der Materialmanager mit leerem Bestand.\n\n" +
            $"Die alte Datei liegt unverändert als\n{aside}\n\n" +
            $"Tägliche Sicherungen findest du in\n{AppPaths.Backups}\n\nEine davon lässt sich unter Einstellungen → Daten → Sicherung einspielen.", false, false);
    }

    /// <summary>Wurde der Bestand in den letzten 14 Tagen ersetzt (unlesbare Datei beiseitegelegt, Sicherung eingespielt)?
    /// Dann kann ein älterer oder der richtige Stand noch zurückkommen, der die jetzt scheinbar unbenutzten Bilder braucht.</summary>
    public static bool JustReplaced(string dataDir, string backupDir, DateTime now)
    {
        static IEnumerable<string> Files(string dir, string pattern) => Directory.Exists(dir) ? Directory.EnumerateFiles(dir, pattern) : [];
        // Das Datum im Namen: eine Kopie behält das der alten Datei
        return Files(dataDir, "daten.json.defekt-*").Concat(Files(backupDir, "vor-import-*.json")).Any(f =>
            System.Text.RegularExpressions.Regex.Match(Path.GetFileName(f), @"\d{8}(?=-\d{6})") is { Success: true } m
            && DateTime.TryParseExact(m.Value, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var at)
            && now.Date - at <= TimeSpan.FromDays(14));
    }

    /// <summary>Fehlende Listen („"jobs": null“ in einer Sicherung) als leer: sonst stürzt danach jeder Start ab.</summary>
    public static void Repair(object? obj, int depth = 0)
    {
        if (obj == null || depth > 4) return;
        foreach (var p in obj.GetType().GetProperties())
        {
            if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length > 0) continue;
            var t = p.PropertyType;
            var value = p.GetValue(obj);
            if (t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(List<>) || t.GetGenericTypeDefinition() == typeof(Dictionary<,>)))
            {
                if (value == null) p.SetValue(obj, value = Activator.CreateInstance(t));
                if (value is System.Collections.IList list)
                {
                    // Lücken nur aus Listen, die keine haben dürfen: in List<string?> haben sie Bedeutung
                    // (Fach-Zuordnung eines geplanten Drucks je Filament)
                    if (!t.GetGenericArguments()[0].IsValueType && !ElementNullable(p))
                        for (var i = list.Count - 1; i >= 0; i--)
                            if (list[i] == null) list.RemoveAt(i);
                    if (t.GetGenericArguments()[0] is { Namespace: var ns, IsClass: true } && ns == typeof(AppData).Namespace)
                        foreach (var item in list) if (item != null) Repair(item, depth + 1);
                }
            }
            else if (t == typeof(string) && value == null && !IsNullable(p)) p.SetValue(obj, "");
            else if (t.Namespace == typeof(AppData).Namespace && t.IsClass)
            {
                if (value == null && !IsNullable(p) && t.GetConstructor(Type.EmptyTypes) != null) p.SetValue(obj, value = Activator.CreateInstance(t));
                Repair(value, depth + 1);
            }
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.PropertyInfo, bool> NullableCache = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.PropertyInfo, bool> ElementCache = new();
    private static bool ElementNullable(System.Reflection.PropertyInfo p) => ElementCache.GetOrAdd(p, x =>
        new System.Reflection.NullabilityInfoContext().Create(x).GenericTypeArguments is [var e, ..] && e.ReadState == System.Reflection.NullabilityState.Nullable);
    private static bool IsNullable(System.Reflection.PropertyInfo p) => NullableCache.GetOrAdd(p, x =>
        new System.Reflection.NullabilityInfoContext().Create(x).WriteState == System.Reflection.NullabilityState.Nullable);

    private static void Migrate(AppData d)
    {
        Repair(d);
        d.Settings ??= new Settings();
        d.Settings.BrandSpoolWeights = CaseFree(d.Settings.BrandSpoolWeights);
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
            Inventory.ClearEmptyDates(s);   // bis 1.0.0 als leerer Text gespeichert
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
        if (force)
        {
            // Auf der Platte liegt noch die unlesbare Datei: erst den geladenen Stand schreiben, sonst würde sie gesichert
            if (!_fileReadable) lock (_gate) _dirty = true;
            // Ging das Speichern nicht, läge in der Sicherung still der alte Stand
            if (!Flush()) throw new IOException("Die Daten ließen sich gerade nicht speichern. Bitte gleich noch einmal versuchen.");
        }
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
        // Nur lesend geöffnet: es gibt nichts zu speichern, also auch nichts abzuwarten
        for (int i = 0; i < 3 && !_readOnly && !Flush(); i++) Thread.Sleep(400);
    }
}
