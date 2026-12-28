using System.Security.Authentication;
using FluentFTP;
using Materialmanager.Data;

namespace Materialmanager.Printer;

public sealed class RemoteFile
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsDir { get; set; }
    public long Size { get; set; }
    public string? Modified { get; set; }
}

/// <summary>Speicher des Druckers. Bambu Lab: SD-Karte/eMMC über FTPS mit impliziter TLS-Verschlüsselung auf Port 990;
/// alle anderen über ihre HTTP-Schnittstelle (<see cref="RemoteStore"/>).</summary>
public static class PrinterStorage
{
    private static async Task<AsyncFtpClient> Connect(PrinterConfig cfg, CancellationToken ct)
    {
        var client = new AsyncFtpClient(cfg.Host.Trim(), "bblp", cfg.AccessCode.Trim(), 990);
        client.Config.EncryptionMode = FtpEncryptionMode.Implicit;
        client.Config.ValidateAnyCertificate = true;
        client.Config.DataConnectionType = FtpDataConnectionType.PASV;
        client.Config.DataConnectionEncryption = true;
        client.Config.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
        client.Config.ConnectTimeout = 8000;
        client.Config.ReadTimeout = 20000;
        client.Config.DataConnectionConnectTimeout = 10000;
        client.Config.DataConnectionReadTimeout = 30000;
        client.Config.RetryAttempts = 2;
        try { await client.Connect(ct); }
        catch { await client.DisposeAsync(); throw; }
        return client;
    }

    public static async Task<List<RemoteFile>> List(PrinterConfig cfg, string path, CancellationToken ct = default)
    {
        if (RemoteStore.For(cfg) is { } web)
            using (web) return Sorted(await web.List(path, ct));
        await using var c = await Connect(cfg, ct);
        var items = await c.GetListing(path, FtpListOption.Auto, ct);
        return Sorted(items
            .Where(i => i.Name is not "." and not "..")
            .Select(i => new RemoteFile
            {
                Path = i.FullName,
                Name = i.Name,
                IsDir = i.Type == FtpObjectType.Directory,
                Size = i.Size,
                Modified = i.Modified == DateTime.MinValue ? null : i.Modified.ToString("s"),
            }));
    }

    private static List<RemoteFile> Sorted(IEnumerable<RemoteFile> items) => items.OrderByDescending(i => i.IsDir).ThenByDescending(i => i.Modified).ToList();

    /// <summary>Lädt eine Datei hoch und liefert den Pfad, unter dem der Drucker sie führt.</summary>
    public static async Task<string> Upload(PrinterConfig cfg, string local, string remote, IProgress<double>? progress, CancellationToken ct = default)
    {
        if (RemoteStore.For(cfg) is { } web)
            using (web) return await web.Upload(local, remote, progress, ct);
        await using var c = await Connect(cfg, ct);
        var p = progress == null ? null : new Util.InlineProgress<FtpProgress>(x => progress.Report(x.Progress));
        var status = await c.UploadFile(local, remote, FtpRemoteExists.Overwrite, true, FtpVerify.None, p, ct);
        if (status == FtpStatus.Failed) throw new RejectedException("Der Drucker hat die Datei nicht angenommen.");
        return remote;
    }

    /// <summary>Name der geladenen Datei: der angezeigte, denn Prusa-Drucker führen sie im Pfad als „HALTER~1.BGC“.</summary>
    public static string LocalName(string remote, string? shown)
    {
        var name = string.Join("_", (shown ?? "").Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        return name.Length > 0 ? name : Path.GetFileName(remote);
    }

    public static async Task Download(PrinterConfig cfg, string remote, string local, CancellationToken ct = default)
    {
        if (RemoteStore.For(cfg) is { } web)
        {
            using (web) await web.Download(remote, local, ct);
            return;
        }
        await using var c = await Connect(cfg, ct);
        var status = await c.DownloadFile(local, remote, FtpLocalExists.Overwrite, FtpVerify.None, null, ct);
        if (status == FtpStatus.Failed) throw new IOException("Die Datei konnte nicht vom Drucker geladen werden.");
    }

    public static async Task Delete(PrinterConfig cfg, string remote, CancellationToken ct = default)
    {
        if (RemoteStore.For(cfg) is { } web)
        {
            using (web) await web.Delete(remote, ct);
            return;
        }
        await using var c = await Connect(cfg, ct);
        if (await c.DirectoryExists(remote, ct)) await c.DeleteDirectory(remote, ct);
        else await c.DeleteFile(remote, ct);
    }

    public static async Task<string> Test(PrinterConfig cfg, CancellationToken ct = default)
    {
        return $"{(await List(cfg, "/", ct)).Count} Einträge im Druckerspeicher";
    }

    /// <summary>Der Drucker hat die Datei abgelehnt (kein Netzaussetzer): ein neuer Versuch hilft nicht.</summary>
    public sealed class RejectedException(string message, int status = 0) : IOException(message)
    {
        /// <summary>HTTP-Antwort, wenn es eine war.</summary>
        public int Status { get; } = status;
    }
}
