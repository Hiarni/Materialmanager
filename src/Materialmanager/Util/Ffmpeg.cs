using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Materialmanager.Util;

/// <summary>Eine gefundene ffmpeg.exe. source: bundled (mit der App geliefert) | update (nachgeladen) | system (schon installiert) | custom (selbst gewählt).</summary>
public sealed record FfmpegFound(string Path, string Version, string Source)
{
    public Version? Parsed => Ffmpeg.ParseVersion(Version);
}

/// <summary>Ein ffmpeg-Paket des GitHub-Spiegels von gyan.dev, Prüfsumme aus der GitHub-API.</summary>
public sealed record FfmpegRelease(string Version, Uri ZipUrl, string Sha256)
{
    public string Build => Version + "-" + Ffmpeg.Variant;
    public Version? Parsed => Ffmpeg.ParseVersion(Version);
}

/// <summary>
/// ffmpeg für die Kamera: eingebettet in die EXE (beim ersten Gebrauch nach %LOCALAPPDATA%\Materialmanager\ffmpeg entpackt),
/// auf Wunsch nachgeladen vom Spiegel GyanD/codexffmpeg, oder ein schon installiertes. Wie im Gimbo Converter.
/// </summary>
public static partial class Ffmpeg
{
    public const string ResourceName = "ffmpeg-bundle.zip";
    public const string MirrorRepo = "GyanD/codexffmpeg";
    /// <summary>Statischer „Essentials“-Build: nur ffmpeg.exe, reicht für RTSPS und MJPEG.</summary>
    public const string Variant = "essentials_build";
    public static readonly Uri LatestUrl = new($"https://api.github.com/repos/{MirrorRepo}/releases/latest");

    public static string Root => System.IO.Path.Combine(AppPaths.Local, "ffmpeg");

    [GeneratedRegex(@"^n?(?<a>\d+)\.(?<b>\d+)(?:\.(?<c>\d+))?")]
    private static partial Regex VersionRx();

    [GeneratedRegex(@"ffmpeg version (\S+)")]
    private static partial Regex BannerRx();

    public static Version? ParseVersion(string? text)
    {
        var m = VersionRx().Match((text ?? "").Trim());
        if (!m.Success) return null;
        return new Version(int.Parse(m.Groups["a"].Value), int.Parse(m.Groups["b"].Value), m.Groups["c"].Success ? int.Parse(m.Groups["c"].Value) : 0);
    }

    // ------------------------------------------------------------ eingebettet

    /// <summary>Version des eingebetteten Pakets (version.txt), ohne zu entpacken. null = diese EXE hat keins (z. B. Entwicklung).</summary>
    public static string? BundledVersion
    {
        get
        {
            if (_bundledVersion is not null) return _bundledVersion.Length == 0 ? null : _bundledVersion;
            try
            {
                using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
                if (s is null) { _bundledVersion = ""; return null; }
                using var zip = new ZipArchive(s, ZipArchiveMode.Read);
                using var r = new StreamReader(zip.GetEntry("version.txt")!.Open());
                _bundledVersion = r.ReadToEnd().Trim();
            }
            catch { _bundledVersion = ""; }
            return _bundledVersion.Length == 0 ? null : _bundledVersion;
        }
    }
    private static string? _bundledVersion;
    private static readonly object ExtractGate = new();

    /// <summary>Entpackt das eingebettete ffmpeg nach Root\&lt;version&gt;, falls nötig. Gibt den Pfad zur ffmpeg.exe zurück.</summary>
    public static string? EnsureBundled()
    {
        if (BundledVersion is not { } ver) return null;
        lock (ExtractGate)
        {
            var target = System.IO.Path.Combine(Root, Safe(ver));
            var exe = System.IO.Path.Combine(target, "ffmpeg.exe");
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)!;
            using var zip = new ZipArchive(s, ZipArchiveMode.Read);
            var entry = zip.GetEntry("ffmpeg.exe") ?? throw new InvalidOperationException("ffmpeg.exe fehlt im eingebetteten Paket.");
            if (File.Exists(exe) && new FileInfo(exe).Length == entry.Length) return exe;

            Directory.CreateDirectory(Root);
            var temp = target + ".tmp-" + Guid.NewGuid().ToString("N")[..6];
            Directory.CreateDirectory(temp);
            try
            {
                entry.ExtractToFile(System.IO.Path.Combine(temp, "ffmpeg.exe"), true);
                File.WriteAllText(System.IO.Path.Combine(temp, "version.txt"), ver);
                if (Directory.Exists(target)) Directory.Delete(target, true);
                Retry(() => Directory.Move(temp, target));
            }
            finally
            {
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
            }
            Log.Info("ffmpeg", $"eingebettetes ffmpeg {ver} entpackt");
            return exe;
        }
    }

    // ------------------------------------------------------------ suchen

    /// <summary>Nachgeladene Fassungen in Root (ohne die eingebettete), neueste zuerst.</summary>
    public static List<FfmpegFound> Downloaded()
    {
        var list = new List<FfmpegFound>();
        try
        {
            if (!Directory.Exists(Root)) return list;
            var bundled = BundledVersion is { } b ? Safe(b) : null;
            foreach (var dir in Directory.GetDirectories(Root))
            {
                var name = System.IO.Path.GetFileName(dir);
                if (name.Contains(".tmp-") || name.Contains(".alt-") || name.Equals(bundled, StringComparison.OrdinalIgnoreCase)) continue;
                var exe = System.IO.Path.Combine(dir, "ffmpeg.exe");
                var vf = System.IO.Path.Combine(dir, "version.txt");
                if (File.Exists(exe) && File.Exists(vf)) list.Add(new FfmpegFound(exe, File.ReadAllText(vf).Trim(), "update"));
            }
        }
        catch { }
        return [.. list.OrderByDescending(f => f.Parsed ?? new Version(0, 0))];
    }

    /// <summary>Schon installierte ffmpeg.exe: PATH, winget (Gyan.FFmpeg), übliche Ordner. Liest die Version (startet ffmpeg kurz).</summary>
    public static List<FfmpegFound> Installed()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<FfmpegFound>();
        foreach (var exe in CandidateFiles())
        {
            string full;
            try { full = System.IO.Path.GetFullPath(exe); } catch { continue; }
            if (full.StartsWith(Root, StringComparison.OrdinalIgnoreCase) || !seen.Add(full) || !File.Exists(full)) continue;
            // Aus Ordnern, in die jeder schreiben kann, nichts starten (auch nicht zum Lesen der Version): nur auflisten
            if (!Trusted(full)) list.Add(new FfmpegFound(full, "?", "system"));
            else if (ReadVersion(full) is { } v) list.Add(new FfmpegFound(full, v, "system"));
        }
        return list;
    }

    private static IEnumerable<string> CandidateFiles()
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return System.IO.Path.Combine(pf, "ffmpeg", "bin", "ffmpeg.exe");
        yield return @"C:\ffmpeg\bin\ffmpeg.exe";
        var winget = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
        if (Directory.Exists(winget))
        {
            string[] pkgs;
            try { pkgs = Directory.GetDirectories(winget, "Gyan.FFmpeg*"); } catch { pkgs = []; }
            foreach (var pkg in pkgs)
            {
                string[] subs;
                try { subs = Directory.GetDirectories(pkg); } catch { subs = []; }
                foreach (var sub in subs) yield return System.IO.Path.Combine(sub, "bin", "ffmpeg.exe");
            }
        }
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string p;
            try { p = System.IO.Path.Combine(dir.Trim(), "ffmpeg.exe"); } catch { continue; }
            yield return p;
        }
    }

    /// <summary>„ffmpeg version 9.1-essentials_build-www.gyan.dev“ → „9.1-essentials_build-www.gyan.dev“. null, wenn es nicht startet.</summary>
    public static string? ReadVersion(string exe)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, "-hide_banner -version")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (p is null) return null;
            var outTask = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(8000)) { try { p.Kill(true); } catch { } return null; }
            var m = BannerRx().Match(outTask.Result);
            return m.Success ? m.Groups[1].Value : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Welche ffmpeg.exe die Kamera nimmt. mode: auto (neueste aus eigener und installierter, bei gleicher die eigene) |
    /// bundled (nur die eigene: nachgeladen oder eingebettet) | custom (der gewählte Pfad).
    /// installed = schon gesuchte Liste aus <see cref="Installed"/> (sonst wird gesucht; jede Suche startet jedes ffmpeg kurz).
    /// </summary>
    public static FfmpegFound? Resolve(string mode, string customPath, bool extract, IReadOnlyList<FfmpegFound>? installed = null)
    {
        if (mode == "custom")
            return !string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath)
                ? new FfmpegFound(customPath, ReadVersion(customPath) ?? "?", "custom") : null;

        var own = Own(extract);
        if (mode == "bundled") return own;
        installed ??= Installed();
        // Automatisch nur aus Ordnern, in die kein anderer Benutzer schreiben kann: C:\ffmpeg oder ein Ordner im Suchpfad
        // kann jeder anlegen, eine dort abgelegte „neuere“ Datei liefe sonst unter diesem Konto. Die gibt es nur gezielt gewählt.
        return installed.Where(f => Trusted(f.Path)).Concat(own is null ? [] : [own])
            .OrderByDescending(f => f.Parsed ?? new Version(0, 0))
            .ThenBy(f => f.Source == "system" ? 1 : 0)
            .FirstOrDefault();
    }

    /// <summary>Unter „Programme“ (nur mit Administratorrechten beschreibbar) oder im eigenen WinGet-Ordner.</summary>
    public static bool Trusted(string path)
    {
        string full;
        try { full = System.IO.Path.GetFullPath(path); } catch { return false; }
        var dirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages"),
        };
        return dirs.Any(d => d.Length > 0 && full.StartsWith(d.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Eigene Fassung: die neuere aus nachgeladen und eingebettet. extract=false meldet die eingebettete, ohne sie zu entpacken.</summary>
    public static FfmpegFound? Own(bool extract)
    {
        var upd = Downloaded().FirstOrDefault();
        FfmpegFound? emb = null;
        if (BundledVersion is { } bv)
        {
            var path = extract ? EnsureBundled() : System.IO.Path.Combine(Root, Safe(bv), "ffmpeg.exe");
            if (path is not null) emb = new FfmpegFound(path, bv, "bundled");
        }
        if (upd is null) return emb;
        if (emb is null) return upd;
        return (upd.Parsed ?? new Version(0, 0)) > (emb.Parsed ?? new Version(0, 0)) ? upd : emb;
    }

    // ------------------------------------------------------------ aktualisieren

    public static async Task<FfmpegRelease?> CheckAsync(HttpClient http, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(30));
        using var req = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var resp = await http.SendAsync(req, cts.Token);
        resp.EnsureSuccessStatusCode();
        return ParseMirror(await resp.Content.ReadAsStringAsync(cts.Token));
    }

    /// <summary>Genau „ffmpeg-&lt;tag&gt;-essentials_build.zip“, nur über https und mit sha256-Digest.</summary>
    public static FfmpegRelease? ParseMirror(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("draft", out var dr) && dr.ValueKind == JsonValueKind.True) return null;
            if (root.TryGetProperty("prerelease", out var pr) && pr.ValueKind == JsonValueKind.True) return null;
            var tag = root.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? (t.GetString() ?? "").Trim() : "";
            if (tag.Length is 0 or >= 40 || ParseVersion(tag) is null || tag.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))) return null;
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
            var wanted = $"ffmpeg-{tag}-{Variant}.zip";
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (!name.Equals(wanted, StringComparison.OrdinalIgnoreCase)) continue;
                var url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                var digest = a.TryGetProperty("digest", out var d) ? d.GetString() : null;
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) continue;
                if (digest is null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) || digest.Length != 71
                    || !digest[7..].All(char.IsAsciiHexDigit)) continue;
                return new FfmpegRelease(tag, uri, digest[7..].ToLowerInvariant());
            }
        }
        catch (JsonException) { }
        return null;
    }

    /// <summary>Ist das Angebot neuer als die eigene Fassung?</summary>
    public static bool IsNewer(FfmpegRelease offer, string? current) =>
        offer.Parsed is { } o && (ParseVersion(current) is not { } c || o > c);

    /// <summary>Lädt, prüft die SHA-256, entpackt nur ffmpeg.exe, startet sie zur Probe und legt sie unter Root\&lt;build&gt; ab.</summary>
    public static async Task<string> InstallAsync(HttpClient http, FfmpegRelease release, IProgress<(long got, long total)>? progress, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Root);
        var stamp = Guid.NewGuid().ToString("N")[..6];
        var zipFile = System.IO.Path.Combine(Root, $"download-{stamp}.zip");
        var temp = System.IO.Path.Combine(Root, $"{Safe(release.Build)}.tmp-{stamp}");
        try
        {
            using (var resp = await http.GetAsync(release.ZipUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                var total = resp.Content.Headers.ContentLength ?? 0;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(zipFile);
                var buf = new byte[1 << 16];
                long got = 0, last = 0;
                int n;
                while ((n = await AppUpdate.ReadOrStall(src, buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    got += n;
                    if (got - last > 1 << 20) { last = got; progress?.Report((got, total)); }
                }
                progress?.Report((got, total));
            }

            string actual;
            await using (var fs = File.OpenRead(zipFile)) actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
            if (actual != release.Sha256)
                throw new InvalidOperationException("Die geladene Datei ist beschädigt (Prüfsumme stimmt nicht). Es wurde nichts geändert.");

            Directory.CreateDirectory(temp);
            using (var zip = ZipFile.OpenRead(zipFile))
            {
                var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) && e.FullName.Replace('\\', '/').Contains("/bin/"))
                            ?? throw new InvalidOperationException("ffmpeg.exe fehlt im Paket.");
                entry.ExtractToFile(System.IO.Path.Combine(temp, "ffmpeg.exe"), true);
            }
            await File.WriteAllTextAsync(System.IO.Path.Combine(temp, "version.txt"), release.Build, ct);
            if (ReadVersion(System.IO.Path.Combine(temp, "ffmpeg.exe")) is null)
                throw new InvalidOperationException("Die neue Fassung startet nicht. Es bleibt die bisherige.");

            var target = System.IO.Path.Combine(Root, Safe(release.Build));
            if (Directory.Exists(target))
            {
                var aside = target + ".alt-" + stamp;
                Directory.Move(target, aside);
                try { Directory.Delete(aside, true); } catch { }
            }
            Retry(() => Directory.Move(temp, target));
            Log.Info("ffmpeg", $"aktualisiert auf {release.Build}");
            return System.IO.Path.Combine(target, "ffmpeg.exe");
        }
        finally
        {
            try { if (File.Exists(zipFile)) File.Delete(zipFile); } catch { }
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
        }
    }

    /// <summary>Räumt auf: alte nachgeladene Fassungen, Reste abgebrochener Downloads, Ordner älterer eingebetteter Fassungen.
    /// keep = Pfad einer gerade laufenden ffmpeg.exe, deren Ordner bleiben muss.</summary>
    public static void Prune(string? keep = null)
    {
        // nie während EnsureBundled entpackt: sonst verschwände dessen Zwischenordner (.tmp-…) mitten im Entpacken
        lock (ExtractGate)
        try
        {
            if (!Directory.Exists(Root)) return;
            var own = Own(false);
            var keepDirs = new[] { own?.Path, keep }
                .Where(p => !string.IsNullOrEmpty(p))
                .Select(p => System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(p!))!.TrimEnd('\\'))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            // die eingebettete bleibt immer (Rückfall), auch wenn noch nicht entpackt
            if (BundledVersion is { } bv) keepDirs.Add(System.IO.Path.Combine(Root, Safe(bv)));
            foreach (var d in Directory.GetDirectories(Root))
                if (!keepDirs.Contains(d.TrimEnd('\\'))) try { Directory.Delete(d, true); } catch { }
            foreach (var f in Directory.GetFiles(Root, "download-*.zip"))
                try { File.Delete(f); } catch { }
        }
        catch { }
    }

    internal static string Safe(string version)
    {
        var s = string.Concat(version.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) || c == ' ' ? '_' : c));
        return s.Length == 0 ? "ffmpeg" : s;
    }

    /// <summary>Frisch entpackt hält der Virenscanner Dateien oft kurz fest: mehrmals versuchen.</summary>
    private static void Retry(Action a)
    {
        for (int i = 0; ; i++)
        {
            try { a(); return; }
            catch (Exception ex) when (i < 8 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(250 * (i + 1)); }
        }
    }
}
