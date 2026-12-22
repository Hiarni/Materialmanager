using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Materialmanager.Data;
using Materialmanager.Printer;

namespace Materialmanager.Util;

/// <summary>
/// Kleine Seite fürs Handy im Heimnetz: Status, Kamerabild, Pause/Fortsetzen/Abbrechen, Licht.
/// Eigener HTTP-Server auf TcpListener (braucht keine Adminrechte und keine URL-Freigabe),
/// Anmeldung mit PIN, nur private Adressen (einstellbar), gesperrt nach mehreren Fehlversuchen.
/// </summary>
public sealed class WebRemote : IDisposable
{
    private readonly Store _store;
    private readonly PrinterManager _printers;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private int _port;
    private readonly ConcurrentDictionary<string, DateTime> _sessions = new();
    private readonly ConcurrentDictionary<string, (int Fails, DateTime Until)> _fails = new();
    private readonly SemaphoreSlim _snapGate = new(2);

    public string? Error { get; private set; }
    public bool Running => _listener != null;
    public int Port => _port;

    public WebRemote(Store store, PrinterManager printers)
    {
        _store = store;
        _printers = printers;
    }

    /// <summary>Startet, stoppt oder startet neu, je nach Einstellungen.</summary>
    public void Apply()
    {
        var s = _store.Read(d => d.Settings);
        var want = s.WebEnabled && PinOk(s.WebPin);
        if (!want) { Stop(); Error = s.WebEnabled ? "Die PIN braucht mindestens 4 Zeichen." : null; return; }
        if (Running && _port == s.WebPort) return;
        Stop();
        try
        {
            _listener = new TcpListener(IPAddress.Any, s.WebPort);
            _listener.Start();
            _port = s.WebPort;
            _cts = new CancellationTokenSource();
            Error = null;
            _ = AcceptLoop(_listener, _cts.Token);
        }
        catch (Exception ex)
        {
            _listener = null;
            Error = ex is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse }
                ? $"Port {s.WebPort} ist schon belegt. Bitte einen anderen wählen."
                : ex.Message;
            Log.Error("Handy-Seite", ex);
        }
    }

    public static bool PinOk(string? pin) => (pin ?? "").Trim().Length >= 4;

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _listener = null;
        _sessions.Clear();
    }

    public void Dispose() => Stop();

    /// <summary>Adressen, unter denen die Seite im Heimnetz erreichbar ist.</summary>
    public List<string> Urls()
    {
        if (!Running) return [];
        var list = new List<string>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            foreach (var a in ni.GetIPProperties().UnicastAddresses)
                if (a.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a.Address))
                    list.Add($"http://{a.Address}:{_port}");
        }
        return list.Distinct().ToList();
    }

    public static bool IsPrivate(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.AddressFamily == AddressFamily.InterNetworkV6) return ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254)
               || (b[0] == 100 && b[1] is >= 64 and <= 127);   // CGNAT, z. B. Tailscale
    }

    private async Task AcceptLoop(TcpListener l, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await l.AcceptTcpClientAsync(ct); }
            catch { break; }
            _ = Task.Run(() => Handle(c, ct), ct);
        }
    }

    // ---------------------------------------------------------------- HTTP

    private sealed record Req(string Method, string Path, string Query, Dictionary<string, string> Headers, byte[] Body, IPAddress Ip);

    private async Task Handle(TcpClient c, CancellationToken ct)
    {
        using var _ = c;
        try
        {
            c.ReceiveTimeout = c.SendTimeout = 15000;
            var ip = (c.Client.RemoteEndPoint as IPEndPoint)?.Address ?? IPAddress.None;
            var stream = c.GetStream();
            if (_store.Read(d => d.Settings.WebLanOnly) && !IsPrivate(ip)) { await Send(stream, 403, "text/plain", "Nur im Heimnetz."u8.ToArray()); return; }
            var req = await Read(stream, ip, ct);
            if (req == null) { await Send(stream, 400, "text/plain", "Bad request"u8.ToArray()); return; }
            await Route(stream, req);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException) { }
        catch (Exception ex) { Log.Error("Handy-Seite", ex); }
    }

    private static async Task<Req?> Read(NetworkStream s, IPAddress ip, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(10000);
        var buf = new byte[16384];
        var len = 0;
        int headEnd;
        while ((headEnd = IndexOf(buf, len, "\r\n\r\n"u8)) < 0)
        {
            if (len >= buf.Length) return null;   // Kopf zu groß
            var n = await s.ReadAsync(buf.AsMemory(len), timeout.Token);
            if (n == 0) return null;
            len += n;
        }
        var head = Encoding.ASCII.GetString(buf, 0, headEnd).Split("\r\n");
        var first = head[0].Split(' ');
        if (first.Length < 3) return null;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in head.Skip(1))
        {
            var i = h.IndexOf(':');
            if (i > 0) headers[h[..i].Trim()] = h[(i + 1)..].Trim();
        }
        var bodyLen = headers.TryGetValue("Content-Length", out var cl) && int.TryParse(cl, out var v) ? v : 0;
        if (bodyLen is < 0 or > 4096) return null;
        var body = new byte[bodyLen];
        var have = Math.Min(len - headEnd - 4, bodyLen);
        Array.Copy(buf, headEnd + 4, body, 0, have);
        while (have < bodyLen)
        {
            var n = await s.ReadAsync(body.AsMemory(have), timeout.Token);
            if (n == 0) return null;
            have += n;
        }
        var target = first[1];
        var q = target.IndexOf('?');
        return new Req(first[0].ToUpperInvariant(), q < 0 ? target : target[..q], q < 0 ? "" : target[(q + 1)..], headers, body, ip);
    }

    private static int IndexOf(byte[] buf, int len, ReadOnlySpan<byte> pat)
    {
        var i = buf.AsSpan(0, len).IndexOf(pat);
        return i;
    }

    private static async Task Send(NetworkStream s, int code, string type, byte[] body, string? extraHeaders = null)
    {
        var reason = code switch { 200 => "OK", 204 => "No Content", 400 => "Bad Request", 401 => "Unauthorized", 403 => "Forbidden", 404 => "Not Found", 429 => "Too Many Requests", _ => "Error" };
        var head = $"HTTP/1.1 {code} {reason}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\n" +
                   "X-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n" + (extraHeaders ?? "") + "\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(head));
        if (body.Length > 0) await s.WriteAsync(body);
    }

    private static Task Json(NetworkStream s, object o, int code = 200) =>
        Send(s, code, "application/json; charset=utf-8", JsonSerializer.SerializeToUtf8Bytes(o, Store.Json));

    private bool Authed(Req r)
    {
        if (!r.Headers.TryGetValue("Cookie", out var cookie)) return false;
        foreach (var part in cookie.Split(';'))
        {
            var kv = part.Trim().Split('=', 2);
            if (kv.Length == 2 && kv[0] == "mm_s" && _sessions.TryGetValue(kv[1], out var exp))
            {
                if (exp > DateTime.UtcNow) return true;
                _sessions.TryRemove(kv[1], out _);
            }
        }
        return false;
    }

    private async Task Route(NetworkStream s, Req r)
    {
        var settings = _store.Read(d => d.Settings);
        switch (r.Method, r.Path)
        {
            case ("GET", "/"):
            case ("GET", "/index.html"):
                await Send(s, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(WebRemotePage.Html(settings.Language)));
                return;
            case ("GET", "/manifest.json"):
                await Send(s, 200, "application/manifest+json", Encoding.UTF8.GetBytes(
                    """{"name":"Materialmanager","short_name":"Drucker","display":"standalone","background_color":"#161A21","theme_color":"#161A21","start_url":"/"}"""));
                return;
            case ("POST", "/api/login"):
                await Login(s, r, settings);
                return;
        }
        if (!r.Path.StartsWith("/api/")) { await Send(s, 404, "text/plain", "Not found"u8.ToArray()); return; }
        if (!Authed(r)) { await Json(s, new { error = "login" }, 401); return; }
        // Befehle nur vom eigenen Ursprung (gegen Seiten, die im Browser des Handys Anfragen auslösen)
        if (r.Method == "POST" && r.Headers.TryGetValue("Origin", out var origin) && r.Headers.TryGetValue("Host", out var host)
            && !origin.Equals("http://" + host, StringComparison.OrdinalIgnoreCase))
        {
            await Json(s, new { error = "origin" }, 403);
            return;
        }
        switch (r.Method, r.Path)
        {
            case ("GET", "/api/status"):
                await Json(s, Status(settings));
                return;
            case ("GET", "/api/snap"):
                await Snap(s, r, settings);
                return;
            case ("POST", "/api/cmd"):
                await Command(s, r, settings);
                return;
            case ("POST", "/api/logout"):
                if (r.Headers.TryGetValue("Cookie", out var ck))
                    foreach (var part in ck.Split(';'))
                        if (part.Trim().Split('=', 2) is [ "mm_s", var tok ]) _sessions.TryRemove(tok, out _);
                await Send(s, 204, "text/plain", [], "Set-Cookie: mm_s=; Max-Age=0; Path=/; HttpOnly; SameSite=Strict\r\n");
                return;
        }
        await Send(s, 404, "text/plain", "Not found"u8.ToArray());
    }

    private async Task Login(NetworkStream s, Req r, Settings settings)
    {
        var key = r.Ip.ToString();
        if (_fails.TryGetValue(key, out var f) && f.Until > DateTime.UtcNow) { await Json(s, new { error = "locked", seconds = (int)(f.Until - DateTime.UtcNow).TotalSeconds }, 429); return; }
        string pin;
        try { pin = JsonDocument.Parse(r.Body).RootElement.GetProperty("pin").GetString() ?? ""; }
        catch { await Json(s, new { error = "bad" }, 400); return; }
        var want = Encoding.UTF8.GetBytes(settings.WebPin.Trim());
        var got = Encoding.UTF8.GetBytes(pin.Trim());
        var ok = want.Length >= 4 && CryptographicOperations.FixedTimeEquals(SHA256.HashData(want), SHA256.HashData(got));
        if (!ok)
        {
            var fails = (_fails.TryGetValue(key, out var old) ? old.Fails : 0) + 1;
            _fails[key] = (fails, fails >= 5 ? DateTime.UtcNow.AddMinutes(5 * (fails - 4)) : DateTime.MinValue);
            await Task.Delay(600);
            await Json(s, new { error = "pin" }, 401);
            return;
        }
        _fails.TryRemove(key, out _);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _sessions[token] = DateTime.UtcNow.AddDays(30);
        await Send(s, 204, "text/plain", [], $"Set-Cookie: mm_s={token}; Max-Age={30 * 86400}; Path=/; HttpOnly; SameSite=Strict\r\n");
    }

    private object Status(Settings settings)
    {
        var (spools, jobs, queue) = _store.Read(d => (
            d.Spools.ToDictionary(x => x.Id, x => new { x.Number, x.ColorName, x.Material, x.Remaining, x.Brand }),
            d.Jobs.Where(j => j.Result != "running").OrderByDescending(j => j.StartedAt).Take(5)
                .Select(j => new { j.Name, j.Result, j.EndedAt, j.DurationSec }).ToList(),
            d.Settings.QueueOrder.Count));
        return new
        {
            control = settings.WebControl,
            camera = settings.WebCamera,
            queue,
            jobs,
            printers = _printers.All().Select(p => new
            {
                p.Id, p.Name, p.Link, p.Stage, p.Percent, p.RemainingMin, p.Layer, p.TotalLayers,
                file = p.File, p.Nozzle, p.NozzleTarget, p.Bed, p.BedTarget, p.Chamber, p.Light, p.SpeedLevel,
                p.CameraEnabled, p.Recording,
                hms = p.Hms.Select(h => new { h.Code, h.Text, h.Severity }),
                error = p.PrintErrorText,
                trays = p.Ams.SelectMany(a => a.Trays).Concat(p.External).Select(t => new
                {
                    t.Slot, t.Empty, t.Type, t.Color, t.Active,
                    spool = t.SpoolId != null && spools.TryGetValue(t.SpoolId, out var sp) ? sp : null,
                }),
            }),
        };
    }

    private async Task Snap(NetworkStream s, Req r, Settings settings)
    {
        if (!settings.WebCamera) { await Send(s, 403, "text/plain", "Kamera ist ausgeschaltet."u8.ToArray()); return; }
        var id = Uri.UnescapeDataString(r.Query.Split('&').Select(x => x.Split('=', 2)).FirstOrDefault(x => x[0] == "id")?.ElementAtOrDefault(1) ?? "");
        if (!await _snapGate.WaitAsync(8000)) { await Send(s, 429, "text/plain", "Busy"u8.ToArray()); return; }
        try
        {
            var jpg = await _printers.Snapshot(id);
            if (jpg == null) await Send(s, 404, "text/plain", "Kein Bild."u8.ToArray());
            else await Send(s, 200, "image/jpeg", jpg);
        }
        finally { _snapGate.Release(); }
    }

    private async Task Command(NetworkStream s, Req r, Settings settings)
    {
        if (!settings.WebControl) { await Json(s, new { error = "Steuern ist ausgeschaltet." }, 403); return; }
        string id, cmd;
        try
        {
            var el = JsonDocument.Parse(r.Body).RootElement;
            id = el.GetProperty("id").GetString() ?? "";
            cmd = el.GetProperty("cmd").GetString() ?? "";
        }
        catch { await Json(s, new { error = "bad" }, 400); return; }
        try
        {
            var p = _printers.Get(id);
            switch (cmd)
            {
                case "pause": await p.Pause(); break;
                case "resume": await p.Resume(); break;
                case "stop": await p.Stop(); break;
                case "light-on": await p.SetLight(true); break;
                case "light-off": await p.SetLight(false); break;
                default: await Json(s, new { error = "unknown" }, 400); return;
            }
            Log.Info("Handy-Seite", $"{cmd} von {r.Ip}");
            await Json(s, new { ok = true });
        }
        catch (Exception ex) { await Json(s, new { error = ex.Message }, 400); }
    }
}
