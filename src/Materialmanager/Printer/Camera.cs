using System.Diagnostics;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using Materialmanager.Data;

namespace Materialmanager.Printer;

/// <summary>
/// Kamerabild eines Druckers als Folge von JPEG-Bildern, auf Wunsch zugleich als Videoaufnahme.
/// RTSPS (X1, H2, H3, P2S) läuft über ffmpeg, P1/A1 über das JPEG-Protokoll auf Port 6000.
/// Aufnahme bei RTSPS: der Videostrom wird unverändert in eine MP4 kopiert (volle Qualität, kein Neukodieren).
/// Aufnahme bei JPEG: die Einzelbilder werden mit x264 in nahezu verlustfreier Qualität zu einer MP4.
/// Die MP4 ist fragmentiert und bleibt darum auch bei einem Absturz bis kurz vor dem Ende abspielbar.
/// </summary>
public sealed class CameraStream : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly PrinterConfig _cfg;
    private readonly string _kind;
    private readonly string? _ffmpeg;
    private Process? _proc;
    private Process? _encoder;
    private DateTime _lastFrame = DateTime.MinValue;
    private volatile bool _stopping;
    private bool _encodeFailed;

    /// <summary>Ziel der Videoaufnahme; null = nur Bild.</summary>
    public string? RecordPath { get; }
    public DateTime StartedAt { get; } = DateTime.Now;

    private static readonly string[] Fragmented = ["-movflags", "+frag_keyframe+empty_moov+default_base_moof", "-f", "mp4"];

    public event Action<byte[]>? Frame;
    public event Action<string>? Failed;

    /// <summary>Letztes Bild und wann es kam (für Fotos, während die Liveansicht ohnehin läuft).</summary>
    public byte[]? Latest { get; private set; }
    public DateTime LatestAt { get; private set; }
    private int _frames;
    private DateTime _firstAt;

    public CameraStream(PrinterConfig cfg, string kind, string? ffmpeg, string? recordPath = null)
    {
        _cfg = cfg;
        _kind = kind;
        _ffmpeg = ffmpeg;
        RecordPath = recordPath;
        if (recordPath != null && ffmpeg == null)
            throw new InvalidOperationException("Für Videoaufnahmen wird ffmpeg gebraucht. In den Einstellungen unter „Programme“ eine Fassung wählen.");
    }

    /// <summary>Verbinden und Anmelden der JPEG-Kamera.</summary>
    public static TimeSpan ConnectTimeout = TimeSpan.FromSeconds(8);

    public void Start() => Task.Run(async () =>
    {
        try
        {
            if (_kind == "jpeg") await RunJpeg(_cts.Token);
            else await RunRtsp(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Nicht beendet, sondern Zeit abgelaufen (Verbinden, Anmelden): melden, sonst wartet die Aufnahme bis zum Druckende
            if (!_cts.IsCancellationRequested && !_stopping) Failed?.Invoke("Die Kamera antwortet nicht.");
        }
        catch (Exception ex)
        {
            if (!_cts.IsCancellationRequested && !_stopping) Failed?.Invoke(ex.Message);
        }
        finally
        {
            // Dispose kam, bevor ffmpeg lief: der Prozess wurde danach gestartet und muss hier weg
            if (_cts.IsCancellationRequested)
            {
                Finish(Interlocked.Exchange(ref _proc, null), false);
                Finish(Interlocked.Exchange(ref _encoder, null), false);
            }
        }
    });

    private void Emit(byte[] jpeg)
    {
        if (_encoder != null) Encode(jpeg);
        Latest = jpeg;
        LatestAt = DateTime.UtcNow;
        if (_frames++ == 0) _firstAt = LatestAt;
        // höchstens ~12 Bilder pro Sekunde an die Oberfläche
        var now = DateTime.UtcNow;
        if ((now - _lastFrame).TotalMilliseconds < 80) return;
        _lastFrame = now;
        Frame?.Invoke(jpeg);
    }

    /// <summary>JPEG-Kamera: Bilder an den Encoder geben, mit Zeitstempel der Wanduhr (die Kamera liefert keine feste Bildrate).</summary>
    private void StartEncoder()
    {
        var psi = new ProcessStartInfo(_ffmpeg!)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "-hide_banner", "-loglevel", "error", "-y", "-f", "image2pipe", "-c:v", "mjpeg", "-use_wallclock_as_timestamps", "1", "-i", "pipe:0",
                     "-c:v", "libx264", "-preset", "medium", "-crf", "17", "-pix_fmt", "yuv420p", "-fps_mode", "vfr" }.Concat(Fragmented).Append(RecordPath!))
            psi.ArgumentList.Add(a);
        _encoder = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg ließ sich nicht starten.");
        _ = _encoder.StandardError.ReadToEndAsync();
    }

    private void Encode(byte[] jpeg)
    {
        try { _encoder!.StandardInput.BaseStream.Write(jpeg); }
        catch (Exception ex)
        {
            // Encoder beendet (z. B. Platte voll): einmal melden statt still weiter „aufzunehmen“
            if (_encodeFailed || _stopping) return;
            _encodeFailed = true;
            Log.Info("Aufnahme", ex.Message);
            Failed?.Invoke(ex.Message);
        }
    }

    private async Task RunJpeg(CancellationToken ct)
    {
        if (RecordPath != null) StartEncoder();
        using var tcp = new TcpClient();
        using var cto = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cto.CancelAfter(ConnectTimeout);
        await tcp.ConnectAsync(_cfg.Host.Trim(), 6000, cto.Token);
        await using var ssl = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
        await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = _cfg.Host.Trim() }, cto.Token);

        var auth = new byte[80];
        BitConverter.GetBytes(0x40u).CopyTo(auth, 0);
        BitConverter.GetBytes(0x3000u).CopyTo(auth, 4);
        Encoding.ASCII.GetBytes("bblp").CopyTo(auth, 16);
        var code = Encoding.ASCII.GetBytes(_cfg.AccessCode.Trim());
        Array.Copy(code, 0, auth, 48, Math.Min(32, code.Length));
        await ssl.WriteAsync(auth, cto.Token);

        var header = new byte[16];
        while (!ct.IsCancellationRequested)
        {
            // Ohne Zeitgrenze wartet das Lesen nach einem WLAN-Aussetzer ewig (die Kamera schickt nur, wir nie):
            // nach 20 s ohne Bild gilt die Verbindung als weg, dann greift der Neustart über Failed
            using var frame = CancellationTokenSource.CreateLinkedTokenSource(ct);
            frame.CancelAfter(TimeSpan.FromSeconds(20));
            try
            {
                await ssl.ReadExactlyAsync(header, frame.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException("Die Kamera liefert keine Bilder mehr."); }
            int size = BitConverter.ToInt32(header, 0);
            if (size <= 0 || size > 8_000_000) throw new IOException("Unerwartete Antwort der Kamera.");
            var img = new byte[size];
            try
            {
                await ssl.ReadExactlyAsync(img, frame.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException("Die Kamera liefert keine Bilder mehr."); }
            if (img.Length > 4 && img[0] == 0xFF && img[1] == 0xD8) Emit(img);
        }
    }

    private async Task RunRtsp(CancellationToken ct)
    {
        if (_ffmpeg == null)
            throw new InvalidOperationException("Für die Kamera dieses Druckers wird ffmpeg gebraucht. In den Einstellungen unter „Drucker“ eine Fassung wählen.");
        var url = $"rtsps://bblp:{Uri.EscapeDataString(_cfg.AccessCode.Trim())}@{_cfg.Host.Trim()}:322/streaming/live/1";
        var psi = new ProcessStartInfo(_ffmpeg)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = RecordPath != null,
            CreateNoWindow = true,
        };
        var args = new List<string> { "-hide_banner", "-loglevel", "error", "-y", "-rtsp_transport", "tcp", "-i", url };
        // Aufnahme: Videostrom unverändert kopieren, dazu die Vorschaubilder für Liveansicht und Fotos
        if (RecordPath != null) args.AddRange(new[] { "-map", "0:v:0", "-c:v", "copy", "-an" }.Concat(Fragmented).Append(RecordPath).Append("-map").Append("0:v:0"));
        args.AddRange(["-an", "-vf", "scale='min(1280,iw)':-2", "-r", "10", "-f", "image2pipe", "-vcodec", "mjpeg", "-q:v", "6", "pipe:1"]);
        foreach (var a in args) psi.ArgumentList.Add(a);
        _proc = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg ließ sich nicht starten.");
        var errTask = _proc.StandardError.ReadToEndAsync(ct);

        var stream = _proc.StandardOutput.BaseStream;
        var buf = new byte[1 << 16];
        var frame = new MemoryStream();
        bool inFrame = false;
        byte prev = 0;
        var first = true;
        while (!ct.IsCancellationRequested)
        {
            // RTSP über TCP schickt von sich aus nichts: nach Ruhezustand oder WLAN-Aussetzer wartete ffmpeg sonst ewig.
            // Kommt nichts mehr, gilt die Verbindung als weg, dann greift der Neustart über Failed.
            int n;
            using (var rd = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                rd.CancelAfter(TimeSpan.FromSeconds(first ? 30 : 20));
                // Lesen aus der Pipe lässt sich unter Windows nicht sicher abbrechen: ffmpeg beenden, dann endet es sicher
                var proc = _proc;
                using var kill = rd.Token.Register(() => { if (!ct.IsCancellationRequested) try { proc?.Kill(true); } catch { } });
                try { n = await stream.ReadAsync(buf, rd.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { n = 0; }
                if (rd.IsCancellationRequested && !ct.IsCancellationRequested) throw new IOException("Die Kamera liefert keine Bilder mehr.");
            }
            first = false;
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

    /// <summary>
    /// Ein einzelnes Foto. RTSP liefert die ersten Bilder oft grau oder verwischt, deshalb wird gut eine Sekunde gewartet.
    /// </summary>
    public static async Task<byte[]?> SnapshotAsync(PrinterConfig cfg, string kind, string? ffmpeg, TimeSpan timeout)
    {
        using var cam = new CameraStream(cfg, kind, ffmpeg);
        var done = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        cam.Failed += e => { Log.Info("Foto", e); done.TrySetResult(null); };
        cam.Frame += _ => { };
        cam.Start();
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until && !done.Task.IsCompleted)
        {
            if (cam.Latest != null && (kind == "jpeg" || cam._frames >= 12 || DateTime.UtcNow - cam._firstAt > TimeSpan.FromSeconds(1.5)))
                return cam.Latest;
            await Task.Delay(150);
        }
        return done.Task.IsCompleted ? await done.Task : cam.Latest;
    }

    /// <summary>ffmpeg nennt in Fehlern die ganze Adresse samt Zugangscode; der gehört nicht in eine Meldung.</summary>
    private string HideCode(string text)
    {
        text = System.Text.RegularExpressions.Regex.Replace(text, @"bblp:[^@\s]*@", "bblp:***@");
        var code = _cfg.AccessCode.Trim();
        return code.Length > 0 ? text.Replace(code, "***") : text;
    }

    public void Dispose()
    {
        _stopping = true;
        // Aufnahme sauber beenden: erst „q“, während die Bilder weiter gelesen werden (sonst hängt ffmpeg an der vollen Leitung),
        // dann erst den Lesevorgang abbrechen
        if (RecordPath != null && _kind != "jpeg" && _proc is { } rec)
        {
            try
            {
                if (!rec.HasExited)
                {
                    rec.StandardInput.Write('q');
                    rec.StandardInput.Flush();
                    rec.WaitForExit(5000);
                }
            }
            catch { }
        }
        // Encoder vor dem Abbrechen an uns nehmen, sonst beendet ihn Start() hart und das Ende des Videos fehlt
        var enc = Interlocked.Exchange(ref _encoder, null);
        _cts.Cancel();
        Finish(Interlocked.Exchange(ref _proc, null), false);
        if (enc != null)
        {
            try { enc.StandardInput.Close(); } catch { }
            Finish(enc, true);
        }
    }

    /// <summary>Prozess beenden; wait = auf das Schreiben des Endes warten (Encoder nach geschlossener Eingabe).</summary>
    private static void Finish(Process? p, bool wait)
    {
        if (p == null) return;
        try
        {
            if (!p.HasExited && !p.WaitForExit(wait ? 5000 : 0)) p.Kill(true);
        }
        catch { }
        p.Dispose();
    }
}
