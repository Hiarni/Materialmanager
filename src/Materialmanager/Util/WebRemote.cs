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
/// Kleine Seite fürs Handy im Heimnetz: Status, Kamerabild, Pause/Fortsetzen/Abbrechen, Licht und die Spulen am Regal.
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
    private readonly object _gate = new();
    /// <summary>Angemeldete Handys: SHA-256 des Cookies → Ablauf (UTC). Liegt in einer Datei, damit ein Neustart niemanden abmeldet.</summary>
    private readonly ConcurrentDictionary<string, DateTime> _sessions = new();
    private string _pinHash = "";
    private LoginGuard _guard = new();
    private readonly SemaphoreSlim _snapGate = new(2);
    /// <summary>Letztes Kamerabild je Drucker: mehrere Handys und überlappende Abrufe teilen sich einen ffmpeg-Lauf.</summary>
    private readonly Dictionary<string, Task<(byte[]? Jpg, DateTime At)>> _snaps = [];
    /// <summary>Gleichzeitige Verbindungen: ein Handy braucht höchstens sechs, stumme halten ihren Platz bis zu 10 Sekunden.</summary>
    private readonly SemaphoreSlim _open = new(MaxOpen);
    public const int MaxOpen = 64;
    private readonly string _sessionFile;
    private readonly IPAddress _bind;

    public string? Error { get; private set; }
    public bool Running => _listener != null;
    public int Port => _port;

    /// <param name="bind">Nur für Tests: allein auf diesem Rechner lauschen, sonst fragt die Firewall nach.</param>
    public WebRemote(Store store, PrinterManager printers, string? sessionFile = null, IPAddress? bind = null)
    {
        _bind = bind ?? IPAddress.Any;
        _store = store;
        _printers = printers;
        _sessionFile = sessionFile ?? Path.Combine(AppPaths.Local, "handy-sitzungen.json");
        LoadSessions();
    }

    /// <summary>Startet, stoppt oder startet neu, je nach Einstellungen. Neue PIN oder ausgeschaltet meldet alle Handys ab.</summary>
    public void Apply()
    {
        lock (_gate)
        {
            var s = _store.Read(d => d.Settings);
            var pinHash = HashOf((s.WebPin ?? "").Trim());
            // Neue PIN: alle abmelden, und die Fehlversuche mit der alten PIN zählen nicht mehr (eine Sperre durch ein
            // fremdes Gerät endet so mit dem PIN-Wechsel statt erst mit einem Programmneustart)
            if (pinHash != _pinHash) { _pinHash = pinHash; ClearSessions(); _guard = new LoginGuard(); }
            var want = s.WebEnabled && PinOk(s.WebPin);
            if (!want)
            {
                StopLocked();
                if (!s.WebEnabled && !_sessions.IsEmpty) ClearSessions();
                Error = s.WebEnabled ? Tr.T("Die PIN braucht mindestens 4 Zeichen.", "The PIN needs at least 4 characters.") : null;
                return;
            }
            if (Running && _port == s.WebPort) return;
            StopLocked();
            try
            {
                _listener = new TcpListener(_bind, s.WebPort);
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
                    ? Tr.T($"Port {s.WebPort} ist schon belegt. Bitte einen anderen wählen.", $"Port {s.WebPort} is already in use. Please choose another one.")
                    : Tr.Message(ex.Message);
                Log.Error("Handy-Seite", ex);
            }
        }
    }

    public static bool PinOk(string? pin) => (pin ?? "").Trim().Length >= 4;

    /// <summary>Hält den Server an; angemeldete Handys bleiben gespeichert (z. B. beim Beenden).</summary>
    public void Stop()
    {
        lock (_gate) StopLocked();
    }

    private void StopLocked()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _listener = null;
    }

    private static string HashOf(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    private sealed class SessionFileData
    {
        public string Pin { get; set; } = "";
        public Dictionary<string, DateTime> Sessions { get; set; } = [];
    }

    private void LoadSessions()
    {
        try
        {
            if (!File.Exists(_sessionFile)) return;
            var data = JsonSerializer.Deserialize<SessionFileData>(File.ReadAllText(_sessionFile));
            if (data == null) return;
            _pinHash = data.Pin;
            foreach (var (k, v) in data.Sessions)
                if (v > DateTime.UtcNow) _sessions[k] = v;
        }
        catch (Exception ex) { Log.Error("Handy-Seite", ex); }
    }

    private void SaveSessions()
    {
        try
        {
            lock (_sessionFile)
            {
                var data = new SessionFileData { Pin = _pinHash, Sessions = _sessions.Where(x => x.Value > DateTime.UtcNow).ToDictionary() };
                var tmp = _sessionFile + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(data));
                File.Move(tmp, _sessionFile, true);
            }
        }
        catch (Exception ex) { Log.Error("Handy-Seite", ex); }
    }

    private void ClearSessions()
    {
        _sessions.Clear();
        SaveSessions();
    }

    /// <summary>Host-Kopf prüfen gegen DNS-Rebinding: nur IP-Adressen, localhost oder der Name dieses PCs,
    /// allein oder mit „.local“ bzw. der Domäne des eigenen Netzes (z. B. „.fritz.box“). „pc.fremde-domain“ nie.</summary>
    public static bool HostOk(string? host, IEnumerable<string> machines, IEnumerable<string> suffixes)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        var name = host.Trim();
        if (name.StartsWith('[')) return name.Contains(']');   // IPv6-Adresse
        var colon = name.LastIndexOf(':');
        if (colon > 0) name = name[..colon];
        if (IPAddress.TryParse(name, out _) || name.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        name = name.TrimEnd('.');
        var ends = suffixes.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim('.')).Append("local").ToList();
        return machines.Any(m => m.Length > 0 && (name.Equals(m, StringComparison.OrdinalIgnoreCase)
            || ends.Any(e => name.Equals(m + "." + e, StringComparison.OrdinalIgnoreCase))));
    }

    private static readonly string HostName = SafeHostName();
    private static string SafeHostName() { try { return System.Net.Dns.GetHostName(); } catch { return ""; } }

    private static (List<string> List, DateTime At) _suffixes = ([], DateTime.MinValue);

    /// <summary>Domänen der eigenen Netzwerkverbindungen (vom Router vergeben), alle 10 Minuten neu gelesen.</summary>
    private static List<string> DnsSuffixes()
    {
        var c = _suffixes;
        if (DateTime.UtcNow - c.At < TimeSpan.FromMinutes(10)) return c.List;
        var list = new List<string>();
        try
        {
            list.Add(System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().DomainName);
            foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                try { list.Add(n.GetIPProperties().DnsSuffix); } catch { }
        }
        catch { }
        // Globale Suchliste und Domäne (Tailscale MagicDNS, feste IP ohne Verbindungs-Suffix)
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters");
            foreach (var name in new[] { "SearchList", "Domain", "NV Domain" })
                if (k?.GetValue(name) is string v) list.AddRange(v.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries));
        }
        catch { }
        list = list.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        _suffixes = (list, DateTime.UtcNow);
        return list;
    }

    public void Dispose() => Stop();

    /// <summary>Adressen, unter denen die Seite im Heimnetz erreichbar ist.</summary>
    public List<string> Urls()
    {
        if (!Running) return [];
        var list = new List<(string Url, bool Gateway)>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var props = ni.GetIPProperties();
            // Virtuelle Adapter (WSL, Hyper-V, VirtualBox) haben kein Standard-Gateway: das Handy erreicht sie nie
            var gateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            foreach (var a in props.UnicastAddresses)
                if (a.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a.Address))
                    // Tailscale (100.64.0.0/10) hat kein Gateway, ist aber gerade für unterwegs gedacht
                    list.Add(($"http://{a.Address}:{_port}", gateway || IsCgnat(a.Address)));
        }
        return OrderUrls(list);
    }

    /// <summary>Adressen mit Standard-Gateway (das echte Heimnetz) zuerst; gibt es welche, fallen die anderen weg.</summary>
    public static bool IsCgnat(IPAddress ip) => ip.AddressFamily == AddressFamily.InterNetwork && ip.GetAddressBytes() is [100, var b, ..] && (b & 0xC0) == 64;

    public static List<string> OrderUrls(IEnumerable<(string Url, bool Gateway)> all)
    {
        var list = all.ToList();
        // Heimnetz vor Tailscale
        var real = list.Where(x => x.Gateway).OrderBy(x => x.Url.StartsWith("http://100.")).Select(x => x.Url).Distinct().ToList();
        return real.Count > 0 ? real : list.Select(x => x.Url).Distinct().ToList();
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
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException || ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // Einzelne Verbindungsfehler (z. B. Abbruch beim Annehmen) beenden den Server nicht
                Log.Error("Handy-Seite", ex);
                try { await Task.Delay(500, ct); } catch { break; }
                continue;
            }
            if (!_open.Wait(0)) { c.Dispose(); continue; }
            _ = Task.Run(async () => { try { await Handle(c, ct); } finally { _open.Release(); } });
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
            var req = await Read(stream, ip, ct);
            // Erst nach dem Lesen antworten, sonst sieht der Browser nur „Verbindung zurückgesetzt“
            if (_store.Read(d => d.Settings.WebLanOnly) && !IsPrivate(ip)) { await Send(stream, 403, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(Tr.T("Nur im Heimnetz.", "Home network only."))); return; }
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
        // Ein Handy, das nicht mehr liest, darf die Verbindung nicht ewig festhalten
        using var timeout = new CancellationTokenSource(15000);
        await s.WriteAsync(Encoding.ASCII.GetBytes(head), timeout.Token);
        if (body.Length > 0) await s.WriteAsync(body, timeout.Token);
    }

    private static Task Json(NetworkStream s, object o, int code = 200) =>
        Send(s, code, "application/json; charset=utf-8", JsonSerializer.SerializeToUtf8Bytes(o, Store.Json));

    private bool Authed(Req r)
    {
        if (!r.Headers.TryGetValue("Cookie", out var cookie)) return false;
        foreach (var part in cookie.Split(';'))
        {
            var kv = part.Trim().Split('=', 2);
            if (kv.Length == 2 && kv[0] == "mm_s" && _sessions.TryGetValue(HashOf(kv[1]), out var exp))
            {
                if (exp > DateTime.UtcNow) return true;
                if (_sessions.TryRemove(HashOf(kv[1]), out _)) SaveSessions();
            }
        }
        return false;
    }

    private async Task Route(NetworkStream s, Req r)
    {
        var settings = _store.Read(d => d.Settings);
        // MachineName ist auf 15 Zeichen gekürzt, der DNS-Name nicht; andere Namen (Router-Aliase) bleiben gesperrt
        if (!HostOk(r.Headers.GetValueOrDefault("Host"), [Environment.MachineName, HostName], DnsSuffixes()))
        {
            await Send(s, 403, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(Tr.T(
                "Diese Adresse ist gesperrt. Bitte die Seite über die IP-Adresse des PCs öffnen (steht in den Einstellungen unter „Handy im Heimnetz“).",
                "This address is blocked. Please open the page using the PC's IP address (shown in Settings under “Phone on home network”).")));
            return;
        }
        switch (r.Method, r.Path)
        {
            case ("GET", "/"):
            case ("GET", "/index.html"):
            // Aus dem QR-Code eines Etiketts: dieselbe Seite, sie öffnet die Spule selbst
            case ("GET", var path) when SpoolPath(path):
                await Send(s, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(WebRemotePage.Html(settings.Language, settings.WebPin.Trim().All(char.IsAsciiDigit))));
                return;
            case ("GET", "/manifest.json"):
                await Send(s, 200, "application/manifest+json", Encoding.UTF8.GetBytes(
                    """{"name":"Materialmanager","short_name":"Material","display":"standalone","background_color":"#161A21","theme_color":"#161A21","start_url":"/"}"""));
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
            case ("GET", "/api/spools"):
                await Json(s, _store.Read(d => Spools(d)));
                return;
            case ("POST", "/api/spool"):
                await SpoolCommand(s, r, settings);
                return;
            case ("POST", "/api/cmd"):
                await Command(s, r, settings);
                return;
            case ("POST", "/api/logout"):
                if (r.Headers.TryGetValue("Cookie", out var ck))
                    foreach (var part in ck.Split(';'))
                        if (part.Trim().Split('=', 2) is [ "mm_s", var tok ] && _sessions.TryRemove(HashOf(tok), out _)) SaveSessions();
                await Send(s, 204, "text/plain", [], "Set-Cookie: mm_s=; Max-Age=0; Path=/; HttpOnly; SameSite=Strict\r\n");
                return;
        }
        await Send(s, 404, "text/plain", "Not found"u8.ToArray());
    }

    // Anmeldungen nacheinander: sonst kommen hundert gleichzeitige Versuche alle vor der ersten gezählten Sperre durch
    private readonly SemaphoreSlim _loginGate = new(1, 1);

    /// <summary>Anmeldung nur von der eigenen Seite: eine fremde Seite im Heimnetz könnte sonst PIN-Versuche schicken und
    /// mit der Sperre den Besitzer aussperren. JSON verlangt im Browser eine Vorabfrage, die dieser Server nie beantwortet.</summary>
    public static bool LoginAllowed(IReadOnlyDictionary<string, string> headers)
    {
        if (headers.TryGetValue("Origin", out var origin)
            && (!headers.TryGetValue("Host", out var host) || !origin.Equals("http://" + host, StringComparison.OrdinalIgnoreCase)))
            return false;
        return headers.TryGetValue("Content-Type", out var type) && type.StartsWith("application/json", StringComparison.OrdinalIgnoreCase);
    }

    private async Task Login(NetworkStream s, Req r, Settings settings)
    {
        if (!LoginAllowed(r.Headers)) { await Json(s, new { error = "origin" }, 403); return; }
        await _loginGate.WaitAsync();
        try { await LoginOne(s, r, settings); }
        finally { _loginGate.Release(); }
    }

    private async Task LoginOne(NetworkStream s, Req r, Settings settings)
    {
        // Frisch lesen: die Anfrage kann vor einem PIN-Wechsel oder dem Ausschalten angekommen sein und hier gewartet haben
        settings = _store.Read(d => d.Settings);
        var key = r.Ip.ToString();
        if (_guard.Locked(key, DateTime.UtcNow) is { } wait) { await Json(s, new { error = "locked", seconds = (int)wait.TotalSeconds }, 429); return; }
        string pin;
        try { pin = JsonDocument.Parse(r.Body).RootElement.GetProperty("pin").GetString() ?? ""; }
        catch { await Json(s, new { error = "bad" }, 400); return; }
        var want = Encoding.UTF8.GetBytes(settings.WebPin.Trim());
        var got = Encoding.UTF8.GetBytes(pin.Trim());
        var ok = want.Length >= 4 && CryptographicOperations.FixedTimeEquals(SHA256.HashData(want), SHA256.HashData(got));
        if (!ok)
        {
            _guard.Fail(key, DateTime.UtcNow);
            await Task.Delay(600);
            await Json(s, new { error = "pin" }, 401);
            return;
        }
        _guard.Success(key);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        // Unter derselben Sperre wie Apply: zwischen Prüfen und Eintragen kann keine neue PIN alle abmelden
        bool current;
        lock (_gate)
        {
            current = Running && HashOf(settings.WebPin.Trim()) == _pinHash;
            if (current) _sessions[HashOf(token)] = DateTime.UtcNow.AddDays(30);
        }
        if (!current) { await Json(s, new { error = "pin" }, 401); return; }
        SaveSessions();
        await Send(s, 204, "text/plain", [], $"Set-Cookie: mm_s={token}; Max-Age={30 * 86400}; Path=/; HttpOnly; SameSite=Strict\r\n");
    }

    private object Status(Settings settings)
    {
        var (spools, jobs, queue) = _store.Read(d => (
            d.Spools.ToDictionary(x => x.Id, x => new { x.Number, x.ColorName, x.Material, x.Remaining, x.Brand }),
            d.Jobs.Where(j => j.Result != "running").OrderByDescending(j => j.StartedAt).Take(5)
                .Select(j => new { j.Name, Result = j.EndOpen == true ? "open" : j.Result, j.EndedAt, j.DurationSec }).ToList(),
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
                p.CameraEnabled, p.Recording, p.Caps.Control,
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

    public static bool SpoolPath(string path) => path.StartsWith("/s/", StringComparison.Ordinal) && path.Length is > 3 and < 12 && path[3..].All(char.IsAsciiDigit);

    /// <summary>Bestand fürs Handy: nur, was am Regal gebraucht wird, ohne Preise.</summary>
    public static object Spools(AppData d)
    {
        var slots = d.SlotLinks.Select(l => l.SpoolId).ToHashSet();
        return new
        {
            can = d.Settings.WebControl,
            low = d.Settings.LowStockGrams,
            locations = d.Settings.Locations.Concat(d.Spools.Select(x => x.Location)).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            stocktake = d.Stocktake is { } st ? new { st.Location, found = st.Items.Select(i => i.SpoolId).ToList() } : null,
            // Bei einer Inventur kann auch Archiviertes auftauchen; die Seite zeigt es nur, wenn man genau diese Nummer öffnet
            spools = d.Spools.Where(x => x.Status != "archived" || d.Stocktake != null).OrderBy(x => x.Number).Select(x => new
            {
                x.Id, x.Number, x.Brand, x.Material, x.Variant, x.ColorName, colors = x.Colors.ToList(), x.Remaining, x.NetWeight, x.SpoolWeight, x.Location, x.Status, x.LowStock, x.Mount,
                loaded = slots.Contains(x.Id),
            }).ToList(),
        };
    }

    /// <summary>Eine Änderung vom Handy. Wirft mit einer Meldung, wenn sie nicht geht.</summary>
    public static void SpoolActionIn(AppData d, string action, string id, double? gross, double? tare, string location)
    {
        if (action != "stocktake" && d.Spools.All(x => x.Id != id)) throw new InvalidOperationException("Diese Spule gibt es nicht mehr.");
        // Die Ansicht am Handy kann älter sein; „Ist da“ holt eine Spule dagegen bewusst aus dem Archiv
        if (action is "weigh" or "move" or "empty" && d.Spools.Any(x => x.Id == id && x.Status == "archived")) throw new InvalidOperationException("Diese Spule liegt inzwischen im Archiv.");
        if (gross is < 0 or > 20_000 || tare is < 0 or > 5_000 || gross is { } g && !double.IsFinite(g)) throw new InvalidOperationException("Dieses Gewicht kann nicht stimmen.");
        location = string.Concat(location.Where(c => !char.IsControl(c))).Trim();
        if (location.Length > 60) location = location[..60];
        switch (action)
        {
            case "weigh":
                if (gross == null) throw new InvalidOperationException("Dieses Gewicht kann nicht stimmen.");
                Stocktakes.WeighIn(d, id, gross.Value, tare);
                break;
            case "move": Inventory.SetLocationIn(d, [id], location); break;
            case "empty": Inventory.EmptyIn(d, id); break;
            case "check": Stocktakes.CheckIn(d, id, null, null); break;
            case "uncheck": Stocktakes.UncheckIn(d, id); break;
            case "stocktake": Stocktakes.StartIn(d, location); break;
            default: throw new InvalidOperationException("Unbekannte Funktion: " + action);
        }
    }

    private async Task SpoolCommand(NetworkStream s, Req r, Settings settings)
    {
        if (!settings.WebControl) { await Json(s, new { error = Tr.T("Steuern ist ausgeschaltet.", "Control is turned off.") }, 403); return; }
        try
        {
            using var doc = JsonDocument.Parse(r.Body);
            var el = doc.RootElement;
            string Text(string k) => el.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            double? Number(string k) => el.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
            await Json(s, _store.Write(d =>
            {
                SpoolActionIn(d, Text("action"), Text("id"), Number("gross"), Number("tare"), Text("location"));
                return Spools(d);
            }));
            Log.Info("Handy-Seite", $"Spule {Text("action")} von {r.Ip}");
        }
        catch (JsonException) { await Json(s, new { error = "bad" }, 400); }
        catch (InvalidOperationException ex) { await Json(s, new { error = Tr.Message(ex.Message) }, 400); }
    }

    private async Task Snap(NetworkStream s, Req r, Settings settings)
    {
        if (!settings.WebCamera) { await Send(s, 403, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(Tr.T("Kamera ist ausgeschaltet.", "Camera is turned off."))); return; }
        var id = Uri.UnescapeDataString(r.Query.Split('&').Select(x => x.Split('=', 2)).FirstOrDefault(x => x[0] == "id")?.ElementAtOrDefault(1) ?? "");
        // Nur bekannte Drucker: eine erfundene ID legte sonst einen Eintrag im Zwischenspeicher an
        if (!_printers.All().Any(p => p.Id == id)) { await Send(s, 404, "text/plain", "No image"u8.ToArray()); return; }
        Task<(byte[]? Jpg, DateTime At)> task;
        lock (_snaps)
        {
            // Ein laufender Abruf wird geteilt, ein fertiges Bild gilt 3 Sekunden
            if (_snaps.TryGetValue(id, out var c) && SnapHolds(c, DateTime.UtcNow)) task = c;
            else _snaps[id] = task = GatedSnapshot(id);
        }
        var (jpg, _) = await task;
        if (jpg == null) await Send(s, 404, "text/plain", "No image"u8.ToArray());
        else await Send(s, 200, "image/jpeg", jpg);
    }

    /// <summary>Gezählt ab dem fertigen Bild: ein Abruf über RTSP dauert selbst schon Sekunden.</summary>
    public static bool SnapHolds(Task<(byte[]? Jpg, DateTime At)> snap, DateTime now) => !snap.IsCompleted || snap.IsCompletedSuccessfully && now - snap.Result.At < TimeSpan.FromSeconds(3);

    private async Task<(byte[]? Jpg, DateTime At)> GatedSnapshot(string id)
    {
        if (!await _snapGate.WaitAsync(8000)) return (null, DateTime.UtcNow);
        try { return (await _printers.Snapshot(id), DateTime.UtcNow); }
        catch { return (null, DateTime.UtcNow); }
        finally { _snapGate.Release(); }
    }

    private async Task Command(NetworkStream s, Req r, Settings settings)
    {
        if (!settings.WebControl) { await Json(s, new { error = Tr.T("Steuern ist ausgeschaltet.", "Control is turned off.") }, 403); return; }
        string id, cmd;
        string? file;
        try
        {
            var el = JsonDocument.Parse(r.Body).RootElement;
            id = el.GetProperty("id").GetString() ?? "";
            cmd = el.GetProperty("cmd").GetString() ?? "";
            file = el.TryGetProperty("file", out var f) ? f.GetString() : null;
        }
        catch { await Json(s, new { error = "bad" }, 400); return; }
        try
        {
            var p = _printers.Get(id);
            switch (cmd)
            {
                case "pause": await p.Pause(); break;
                case "resume": await p.Resume(); break;
                case "stop": PrinterManager.SameJob(file, p.Status()); await p.Stop(); break;
                case "light-on": await p.SetLight(true); break;
                case "light-off": await p.SetLight(false); break;
                default: await Json(s, new { error = "unknown" }, 400); return;
            }
            Log.Info("Handy-Seite", $"{cmd} von {r.Ip}");
            await Json(s, new { ok = true });
        }
        catch (Exception ex) { await Json(s, new { error = Tr.Message(ex.Message) }, 400); }
    }
}

/// <summary>Sperre nach falschen PINs: je Adresse (ab 5 Fehlern 5, 10, 15 … Minuten) und gesamt
/// (20 Fehler in 10 Minuten sperren alle Anmeldungen, erst 10 Minuten, bei jeder weiteren Sperre doppelt so lang,
/// gegen Versuche von vielen Adressen; eine richtige PIN setzt das zurück).</summary>
public sealed class LoginGuard
{
    public const int GlobalMax = 20;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    private readonly object _g = new();
    private readonly Dictionary<string, (int Fails, DateTime Until)> _ip = [];
    private readonly Queue<DateTime> _recent = new();
    private DateTime _allUntil;
    private int _allLocks;

    public TimeSpan? Locked(string ip, DateTime now)
    {
        lock (_g)
        {
            if (_allUntil > now) return _allUntil - now;
            return _ip.TryGetValue(ip, out var f) && f.Until > now ? f.Until - now : null;
        }
    }

    public void Fail(string ip, DateTime now)
    {
        lock (_g)
        {
            var fails = (_ip.TryGetValue(ip, out var old) ? old.Fails : 0) + 1;
            _ip[ip] = (fails, fails >= 5 ? now.AddMinutes(5 * (fails - 4)) : DateTime.MinValue);
            _recent.Enqueue(now);
            while (_recent.Count > 0 && now - _recent.Peek() > Window) _recent.Dequeue();
            if (_recent.Count >= GlobalMax) { _allUntil = now + Window * (1 << Math.Min(_allLocks++, 8)); _recent.Clear(); }
        }
    }

    public void Success(string ip)
    {
        lock (_g) { _ip.Remove(ip); _allLocks = 0; }
    }
}
