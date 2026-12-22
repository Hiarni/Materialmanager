using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Materialmanager.Util;

/// <param name="Signed">Prüfsumme mit dem Release-Schlüssel signiert; nur dann wird installiert.</param>
/// <param name="News">Hauptpunkte der Release-Notizen.</param>
public sealed record AppRelease(Version Version, Uri ZipUrl, Uri PageUrl, string? Sha256 = null, bool Signed = false, string[]? News = null)
{
    public string VersionText => Version.ToString(3);
}

/// <summary>Update aus den GitHub-Releases: ZIP laden, Signatur, Prüfsumme und Version prüfen, EXE tauschen.</summary>
public static partial class AppUpdate
{
    public const string Repo = "Hiarni/Materialmanager";
    public const string ExeName = "Materialmanager.exe";
    public static readonly Uri LatestUrl = new($"https://api.github.com/repos/{Repo}/releases/latest");
    public static readonly Uri ReleasesPage = new($"https://github.com/{Repo}/releases/latest");

    /// <summary>ECDSA P-256, derselbe Schlüssel wie bei den anderen Programmen des Autors.</summary>
    public const string ReleasePublicKey =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY17IkfehibhVpfmGC4h0kt1b6QXaCzVynZzdr0Ibz7iSvvnkT+8VSGMuR5zUBccxXTsyIMCxtP+lw90BXVDVWg==";

    [GeneratedRegex(@"v?(?<v>\d+\.\d+(?:\.\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRx();

    public static Version? ParseVersion(string? text)
    {
        var m = VersionRx().Match(text ?? "");
        return m.Success && Version.TryParse(m.Groups["v"].Value, out var v) ? Norm(v) : null;
    }

    public static Version Norm(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    public static Version Current => Norm(typeof(AppUpdate).Assembly.GetName().Version ?? new Version(0, 0, 0));

    /// <summary>Nur die portable Einzel-EXE kann sich selbst tauschen (im Entwicklungsbau liegen DLLs daneben).</summary>
    // Assembly.Location ist in der Einzel-EXE absichtlich leer: genau daran wird sie erkannt (IL3000 ist hier gewollt)
#pragma warning disable IL3000
    public static bool CanSelfUpdate => string.IsNullOrEmpty(typeof(AppUpdate).Assembly.Location) && Environment.ProcessPath is { Length: > 0 };
#pragma warning restore IL3000

    public static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Materialmanager");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    public static async Task<AppRelease?> CheckAsync(HttpClient http, CancellationToken ct = default)
    {
        using var resp = await http.GetAsync(LatestUrl, ct).ConfigureAwait(false);
        if (resp.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException("Auf GitHub ist noch keine Version abrufbar (Seite nicht öffentlich oder noch kein Release).");
        if (resp.StatusCode == HttpStatusCode.Forbidden)
            throw new InvalidOperationException("GitHub lässt gerade keine Abfrage zu (zu viele Anfragen). Später noch einmal versuchen.");
        resp.EnsureSuccessStatusCode();
        return Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
    }

    public static AppRelease? Parse(string json, string publicKey = ReleasePublicKey)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) return null;
        if (root.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True) return null;
        var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        var notes = root.TryGetProperty("body", out var b) ? b.GetString() : null;
        var page = root.TryGetProperty("html_url", out var h) && Uri.TryCreate(h.GetString(), UriKind.Absolute, out var hu) ? hu : ReleasesPage;
        var version = ParseVersion(tag);
        if (version is null || !root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var a in assets.EnumerateArray())
        {
            var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
            var url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) continue;
            var digest = a.TryGetProperty("digest", out var g) ? g.GetString() : null;
            var sha = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : null;
            // die Signatur zählt nur für ein Paket genau dieser Version (ein altes, signiertes Paket gilt nicht als neues)
            bool signed = sha is not null && name.Contains("-" + tag, StringComparison.OrdinalIgnoreCase) && IsSigned(notes, name, sha, publicKey);
            return new AppRelease(version, uri, page, sha, signed, Changelog.News(notes, Tr.En));
        }
        return null;
    }

    /// <summary>Unsichtbarer Block am Ende der Release-Notizen, je Paket „&lt;Name&gt; &lt;Signatur base64&gt;“, signiert über „&lt;Name&gt;\n&lt;sha256 klein&gt;“.</summary>
    internal static bool IsSigned(string? notes, string assetName, string sha256, string publicKey)
    {
        if (string.IsNullOrEmpty(notes)) return false;
        var m = Regex.Match(notes, $@"^{Regex.Escape(assetName)} ([A-Za-z0-9+/]+={{0,2}})\s*$", RegexOptions.Multiline);
        if (!m.Success) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(System.Text.Encoding.UTF8.GetBytes($"{assetName}\n{sha256.ToLowerInvariant()}"),
                Convert.FromBase64String(m.Groups[1].Value), HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return false;
        }
    }

    public static Version? ExeVersion(string exe)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exe);
            return ParseVersion(info.ProductVersion) ?? ParseVersion(info.FileVersion);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Legt die neue EXE als „…exe.new“ neben die laufende; stimmt etwas nicht, wird nichts ersetzt.</summary>
    public static async Task<string> PrepareAsync(HttpClient http, AppRelease release, string exePath, IProgress<(long got, long total)>? progress = null, CancellationToken ct = default)
    {
        // ohne Signatur nichts laden: ein übernommenes GitHub-Konto allein darf kein Update verteilen können
        if (!release.Signed)
            throw new InvalidOperationException("Dieses Update hat keine gültige Signatur und wird darum nicht installiert. Es wurde nichts geändert.");
        var dir = Path.GetDirectoryName(exePath)!;
        var newExe = exePath + ".new";
        var download = Path.Combine(dir, $".mm-update-{Guid.NewGuid().ToString("N")[..6]}.zip");
        try
        {
            using (var resp = await http.GetAsync(release.ZipUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                var total = resp.Content.Headers.ContentLength ?? -1;
                await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var dst = File.Create(download);
                var buf = new byte[81920];
                long got = 0;
                int n;
                while ((n = await ReadOrStall(src, buf, ct).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    got += n;
                    progress?.Report((got, total));
                }
            }
            // ohne Prüfsumme von GitHub kein Update: lieber gar nicht als eine unbekannte Datei
            if (release.Sha256 is not { Length: 64 } expected)
                throw new InvalidOperationException("GitHub liefert für dieses Update keine Prüfsumme. Es wurde nichts geändert.");
            {
                string actual;
                await using (var fs = File.OpenRead(download)) actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false)).ToLowerInvariant();
                if (actual != expected)
                    throw new InvalidOperationException("Das heruntergeladene Update ist beschädigt (Prüfsumme stimmt nicht). Es wurde nichts geändert.");
            }
            DeleteFile(newExe);
            using (var zip = ZipFile.OpenRead(download))
            {
                var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(ExeName, StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidOperationException("Im Update fehlt das Programm.");
                entry.ExtractToFile(newExe);
            }
            var fi = new FileInfo(newExe);
            if (fi.Length < 1_000_000) throw new InvalidOperationException("Das Update ist unvollständig.");
            var v = ExeVersion(newExe);
            if (v is null || v < Norm(release.Version))
                throw new InvalidOperationException($"Das Update hat nicht die erwartete Version {release.VersionText}. Es wurde nichts geändert.");
            return newExe;
        }
        catch
        {
            try { DeleteFile(newExe); } catch { }
            throw;
        }
        finally
        {
            try { DeleteFile(download); } catch { }
        }
    }

    /// <summary>Windows erlaubt das Umbenennen einer laufenden EXE.</summary>
    public static void Swap(string exePath, string newExe)
    {
        var old = exePath + ".old";
        DeleteFile(old);
        File.Move(exePath, old);
        try
        {
            File.Move(newExe, exePath);
        }
        catch
        {
            File.Move(old, exePath);
            throw;
        }
    }

    /// <summary>Eintrag des Setups unter „Installierte Apps“ (Inno Setup, Installation nur für das eigene Konto).</summary>
    internal const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{ABC32CDF-0B4E-4544-AD56-6405CECEA11C}_is1";

    /// <summary>Nach dem Tausch die Version unter „Installierte Apps“ nachführen, aber nur, wenn das Setup genau diesen
    /// Ordner installiert hat (eine portable Kopie anderswo lässt den Eintrag in Ruhe). true = geändert.</summary>
    public static bool SyncInstalledVersion(string exePath, string version, string keyPath = UninstallKey)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            if (key?.GetValue("InstallLocation") is not string { Length: > 0 } location) return false;
            var dir = Path.GetDirectoryName(Path.GetFullPath(exePath))!.TrimEnd('\\');
            if (!string.Equals(Path.GetFullPath(location).TrimEnd('\\'), dir, StringComparison.OrdinalIgnoreCase)) return false;
            key.SetValue("DisplayVersion", version);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Liest ein Stück; kommt 60 Sekunden lang nichts (PC im Ruhezustand, WLAN weg), Abbruch statt ewig warten.
    /// Die Zeitgrenze des HttpClient gilt nach den Kopfzeilen nicht mehr.</summary>
    public static async Task<int> ReadOrStall(Stream src, Memory<byte> buf, CancellationToken ct, TimeSpan? stall = null)
    {
        using var c = CancellationTokenSource.CreateLinkedTokenSource(ct);
        c.CancelAfter(stall ?? TimeSpan.FromSeconds(60));
        try { return await src.ReadAsync(buf, c.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IOException("Der Download kommt nicht mehr voran. Später noch einmal versuchen.");
        }
    }

    public static void CleanupOld(string exePath)
    {
        try { DeleteFile(exePath + ".old"); } catch { }
        try
        {
            if (Path.GetDirectoryName(exePath) is { Length: > 0 } dir && Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir, ".mm-update-*"))
                {
                    try { DeleteFile(f); } catch { }
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    internal static void DeleteFile(string file)
    {
        if (!File.Exists(file)) return;
        var a = File.GetAttributes(file);
        if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(file, a & ~FileAttributes.ReadOnly);
        File.Delete(file);
    }
}
