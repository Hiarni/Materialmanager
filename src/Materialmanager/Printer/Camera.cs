using System.Diagnostics;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using Materialmanager.Data;

namespace Materialmanager.Printer;

/// <summary>
/// Kamerabild eines Druckers als Folge von JPEG-Bildern.
/// RTSPS (X1, H2, H3, P2S) läuft über ffmpeg, P1/A1 über das JPEG-Protokoll auf Port 6000.
/// </summary>
public sealed class CameraStream : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly PrinterConfig _cfg;
    private readonly string _kind;
    private readonly string? _ffmpeg;
    private Process? _proc;
    private DateTime _lastFrame = DateTime.MinValue;

    public event Action<byte[]>? Frame;
    public event Action<string>? Failed;

    public CameraStream(PrinterConfig cfg, string kind, string? ffmpeg)
    {
        _cfg = cfg;
        _kind = kind;
        _ffmpeg = ffmpeg;
    }

    public void Start() => Task.Run(async () =>
    {
        try
        {
            if (_kind == "jpeg") await RunJpeg(_cts.Token);
            else await RunRtsp(_cts.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!_cts.IsCancellationRequested) Failed?.Invoke(ex.Message);
        }
    });

    private void Emit(byte[] jpeg)
    {
        // höchstens ~12 Bilder pro Sekunde an die Oberfläche
        var now = DateTime.UtcNow;
        if ((now - _lastFrame).TotalMilliseconds < 80) return;
        _lastFrame = now;
        Frame?.Invoke(jpeg);
    }

    private async Task RunJpeg(CancellationToken ct)
    {
        using var tcp = new TcpClient();
        using var cto = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cto.CancelAfter(8000);
        await tcp.ConnectAsync(_cfg.Host.Trim(), 6000, cto.Token);
        await using var ssl = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
        await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = _cfg.Host.Trim() }, ct);

        var auth = new byte[80];
        BitConverter.GetBytes(0x40u).CopyTo(auth, 0);
        BitConverter.GetBytes(0x3000u).CopyTo(auth, 4);
        Encoding.ASCII.GetBytes("bblp").CopyTo(auth, 16);
        var code = Encoding.ASCII.GetBytes(_cfg.AccessCode.Trim());
        Array.Copy(code, 0, auth, 48, Math.Min(32, code.Length));
        await ssl.WriteAsync(auth, ct);

        var header = new byte[16];
        while (!ct.IsCancellationRequested)
        {
            await ssl.ReadExactlyAsync(header, ct);
            int size = BitConverter.ToInt32(header, 0);
            if (size <= 0 || size > 8_000_000) throw new IOException("Unerwartete Antwort der Kamera.");
            var img = new byte[size];
            await ssl.ReadExactlyAsync(img, ct);
            if (img.Length > 4 && img[0] == 0xFF && img[1] == 0xD8) Emit(img);
        }
    }

    private async Task RunRtsp(CancellationToken ct)
    {
        if (_ffmpeg == null)
            throw new InvalidOperationException("Für die Kamera dieses Druckers wird ffmpeg gebraucht. Pfad in den Einstellungen angeben.");
        var url = $"rtsps://bblp:{Uri.EscapeDataString(_cfg.AccessCode.Trim())}@{_cfg.Host.Trim()}:322/streaming/live/1";
        var psi = new ProcessStartInfo(_ffmpeg)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "-hide_banner", "-loglevel", "error", "-rtsp_transport", "tcp", "-i", url,
                     "-an", "-vf", "scale='min(1280,iw)':-2", "-r", "10", "-f", "image2pipe", "-vcodec", "mjpeg", "-q:v", "6", "pipe:1" })
            psi.ArgumentList.Add(a);
        _proc = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg ließ sich nicht starten.");
        var errTask = _proc.StandardError.ReadToEndAsync(ct);

        var stream = _proc.StandardOutput.BaseStream;
        var buf = new byte[1 << 16];
        var frame = new MemoryStream();
        bool inFrame = false;
        byte prev = 0;
        while (!ct.IsCancellationRequested)
        {
            int n = await stream.ReadAsync(buf, ct);
            if (n <= 0) break;
            for (int i = 0; i < n; i++)
            {
                byte b = buf[i];
                if (!inFrame)
                {
                    if (prev == 0xFF && b == 0xD8)
                    {
                        inFrame = true;
                        frame.SetLength(0);
                        frame.WriteByte(0xFF);
                        frame.WriteByte(0xD8);
                    }
                }
                else
                {
                    frame.WriteByte(b);
                    if (prev == 0xFF && b == 0xD9)
                    {
                        inFrame = false;
                        Emit(frame.ToArray());
                    }
                }
                prev = b;
            }
        }
        if (!ct.IsCancellationRequested)
        {
            var err = "";
            try { err = await errTask; } catch { }
            throw new IOException(string.IsNullOrWhiteSpace(err)
                ? "Die Kamera hat den Stream beendet. Am Drucker „LAN-Liveansicht“ einschalten."
                : "Kamera: " + HideCode(err.Trim().Split('\n').Last()));
        }
    }

    /// <summary>ffmpeg nennt in Fehlern die ganze Adresse samt Zugangscode; der gehört nicht in eine Meldung.</summary>
    private string HideCode(string text)
    {
        text = System.Text.RegularExpressions.Regex.Replace(text, @"bblp:[^@\s]*@", "bblp:***@");
        var code = _cfg.AccessCode.Trim();
        return code.Length > 0 ? text.Replace(code, "***") : text;
    }

    public static string? FindFfmpeg(string configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var p = Path.Combine(dir.Trim(), "ffmpeg.exe");
                if (File.Exists(p)) return p;
            }
            catch { }
        }
        try
        {
            var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Packages");
            if (Directory.Exists(winget))
                return Directory.EnumerateFiles(winget, "ffmpeg.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true }).FirstOrDefault();
        }
        catch { }
        return null;
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { if (_proc is { HasExited: false }) _proc.Kill(true); } catch { }
        _proc?.Dispose();
    }
}
