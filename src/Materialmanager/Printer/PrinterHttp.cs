using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Materialmanager.Data;

namespace Materialmanager.Printer;

/// <summary>Anmeldung nach RFC 7616 (PrusaLink). Von Hand statt über HttpClient: der schickte jede hochzuladende Datei erst
/// ohne Anmeldung und dann noch einmal.</summary>
public sealed class DigestAuth(string user, string password)
{
    private readonly object _gate = new();
    private string? _realm, _nonce, _opaque, _alg, _qop;
    private int _count;

    /// <summary>Aufforderung des Druckers merken. false = keine, die wir verstehen.</summary>
    public bool Take(string challenge)
    {
        var p = Regex.Matches(challenge, "(\\w+)\\s*=\\s*(?:\"([^\"]*)\"|([^\\s,]+))")
            .GroupBy(m => m.Groups[1].Value.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First().Groups[2].Success ? g.First().Groups[2].Value : g.First().Groups[3].Value);
        if (!p.TryGetValue("nonce", out var nonce)) return false;
        var alg = p.GetValueOrDefault("algorithm") ?? "MD5";
        if (!Regex.IsMatch(alg, "^(MD5|SHA-256)(-sess)?$", RegexOptions.IgnoreCase)) return false;
        lock (_gate)
        {
            (_realm, _nonce, _opaque, _alg, _count) = (p.GetValueOrDefault("realm") ?? "", nonce, p.GetValueOrDefault("opaque"), alg, 0);
            _qop = p.TryGetValue("qop", out var q) && q.Split(',').Any(x => x.Trim() == "auth") ? "auth" : null;
        }
        return true;
    }

    /// <summary>Inhalt des Authorization-Kopfs; null, solange der Drucker noch keine Aufforderung geschickt hat.</summary>
    public string? Header(string method, string uri, string? cnonce = null)
    {
        lock (_gate)
        {
            if (_nonce == null) return null;
            cnonce ??= Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            var nc = (++_count).ToString("x8");
            var a1 = Hash($"{user}:{_realm}:{password}");
            if (_alg!.EndsWith("-sess", StringComparison.OrdinalIgnoreCase)) a1 = Hash($"{a1}:{_nonce}:{cnonce}");
            var a2 = Hash($"{method}:{uri}");
            var response = Hash(_qop == null ? $"{a1}:{_nonce}:{a2}" : $"{a1}:{_nonce}:{nc}:{cnonce}:{_qop}:{a2}");
            var h = $"username=\"{user}\", realm=\"{_realm}\", nonce=\"{_nonce}\", uri=\"{uri}\", response=\"{response}\", algorithm={_alg}";
            if (_qop != null) h += $", qop={_qop}, nc={nc}, cnonce=\"{cnonce}\"";
            if (_opaque != null) h += $", opaque=\"{_opaque}\"";
            return h;
        }
    }

    private string Hash(string s)
    {
        var b = Encoding.UTF8.GetBytes(s);
        return Convert.ToHexString(_alg!.StartsWith("SHA", StringComparison.OrdinalIgnoreCase) ? SHA256.HashData(b) : MD5.HashData(b)).ToLowerInvariant();
    }
}

/// <summary>HTTP-Zugang zu einem Drucker im Heimnetz: Adresse, Anmeldung, verständliche Fehler.</summary>
public sealed class PrinterHttp : IDisposable
{
    public static readonly TimeSpan Short = TimeSpan.FromSeconds(10);
    private readonly HttpClient _client;
    private readonly DigestAuth? _digest;
    private readonly string _key;

    public Uri Base { get; }

    public PrinterHttp(PrinterConfig cfg)
    {
        Base = BaseOf(cfg) ?? throw new InvalidOperationException("Die Adresse des Druckers ist ungültig.");
        _key = cfg.AccessCode.Trim();
        if (cfg.Kind == "prusalink") _digest = new DigestAuth(cfg.User.Trim() is { Length: > 0 } u ? u : "maker", _key);
        _client = new HttpClient(new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(6),
            AllowAutoRedirect = false,   // der Schlüssel soll nie bei einer anderen Adresse landen
            UseProxy = false,
            UseCookies = false,
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(20),
            // Selbst ausgestellte Zertifikate im Heimnetz, wie bei Bambu
            SslOptions = new() { RemoteCertificateValidationCallback = (_, _, _, _) => true },
        }) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>„192.168.1.5“, „drucker.local:7125“ oder eine ganze Adresse. Klipper ohne Port: 7125.</summary>
    public static Uri? BaseOf(PrinterConfig cfg)
    {
        var h = cfg.Host.Trim();
        if (h.Length == 0) return null;
        var bare = !h.Contains("://");
        if (!Uri.TryCreate(bare ? "http://" + h : h, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.Host.Length == 0) return null;
        var b = new UriBuilder(u) { Query = "", Fragment = "", UserName = "", Password = "" };
        if (cfg.Kind == "moonraker" && bare && !Regex.IsMatch(h, @":\d+(/|$)")) b.Port = 7125;
        if (!b.Path.EndsWith('/')) b.Path += "/";
        return b.Uri;
    }

    /// <summary>Mehr liest das Programm nicht in den Speicher (Dateien gehen gleich auf die Platte).</summary>
    public const int MaxAnswer = 32_000_000;

    /// <summary>Lädt eine Antwort ganz in den Speicher, aber nie mehr als <see cref="MaxAnswer"/>.</summary>
    public static async Task Buffer(HttpContent content, CancellationToken ct)
    {
        try { await content.LoadIntoBufferAsync(MaxAnswer, ct); }
        catch (HttpRequestException ex) { throw new IOException(ex.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded ? "Die Antwort ist zu groß. Bitte die Adresse prüfen." : ex.Message, ex); }
    }

    /// <summary>Pfad für eine Adresse, jeder Teil für sich verschlüsselt.</summary>
    public static string Escape(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    public async Task<JsonNode?> Get(string path, CancellationToken ct = default)
    {
        using var r = await Send(HttpMethod.Get, path, null, null, Short, ct);
        return await Read(r, ct);
    }

    /// <summary>Wie <see cref="Get"/>, aber null, wenn der Drucker das nicht hat oder nicht herausgibt.</summary>
    public async Task<JsonNode?> TryGet(string path, CancellationToken ct = default)
    {
        try { return await Get(path, ct); }
        catch (PrinterStorage.RejectedException) { return null; }
    }

    public async Task Do(HttpMethod method, string path, JsonNode? body = null, TimeSpan? limit = null, CancellationToken ct = default)
    {
        using var r = await Send(method, path, body == null ? null : () => new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), null, limit ?? Short, ct);
    }

    public static async Task<JsonNode?> Read(HttpResponseMessage r, CancellationToken ct)
    {
        if (r.StatusCode == HttpStatusCode.NoContent) return null;
        string text;
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            limit.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                await Buffer(r.Content, limit.Token);
                text = await r.Content.ReadAsStringAsync(limit.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("Keine Antwort vom Drucker."); }
        }
        if (text.Length == 0) return null;
        try { return JsonNode.Parse(text); }
        catch (JsonException) { throw new PrinterStorage.RejectedException("Unter dieser Adresse antwortet etwas anderes. Bitte Drucksystem, Adresse und Port prüfen."); }
    }

    /// <summary>Schickt eine Anfrage und liefert die Antwort, sobald ihr Kopf da ist. Ablehnungen werfen <see cref="PrinterStorage.RejectedException"/>.</summary>
    /// <param name="body">Baut den Inhalt; wird nach einer Anmelde-Aufforderung ein zweites Mal gerufen.</param>
    public async Task<HttpResponseMessage> Send(HttpMethod method, string path, Func<HttpContent>? body, Action<HttpRequestHeaders>? headers, TimeSpan limit, CancellationToken ct)
    {
        // Adressen vom Drucker selbst enthalten einen Unterpfad (http://server/prusa/) schon
        var uri = new Uri(Base, Base.AbsolutePath.Length > 1 && path.StartsWith(Base.AbsolutePath, StringComparison.Ordinal) ? path : path.TrimStart('/'));
        // Der Drucker nennt selbst Adressen (Download): nur bei ihm abrufen, die Anmeldung geht mit
        if (Uri.Compare(uri, Base, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) != 0)
            throw new PrinterStorage.RejectedException("Der Drucker verweist auf ein anderes Gerät. Das wird nicht abgerufen.");
        for (var again = false; ; again = true)
        {
            using var req = new HttpRequestMessage(method, uri);
            req.Headers.Accept.ParseAdd("application/json, */*;q=0.5");
            if (_digest?.Header(method.Method, uri.PathAndQuery) is { } auth) req.Headers.TryAddWithoutValidation("Authorization", "Digest " + auth);
            else if (_digest == null && _key.Length > 0) req.Headers.TryAddWithoutValidation("X-Api-Key", _key);
            headers?.Invoke(req.Headers);
            if (body != null) req.Content = body();
            else if (method == HttpMethod.Post || method == HttpMethod.Put) req.Content = new ByteArrayContent([]);
            HttpResponseMessage r;
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                stop.CancelAfter(limit);
                try { r = await _client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, stop.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("Keine Antwort vom Drucker. Adresse prüfen und ob er eingeschaltet ist."); }
                catch (HttpRequestException ex)
                {
                    throw new IOException(ex.HttpRequestError switch
                    {
                        HttpRequestError.NameResolutionError => "Diesen Namen gibt es im Netzwerk nicht. Bitte die IP-Adresse eintragen.",
                        HttpRequestError.ConnectionError => "Der Drucker ist unter dieser Adresse nicht erreichbar. Adresse, Port und Netzwerk prüfen.",
                        _ => ex.Message,
                    }, ex);
                }
            }
            if (r.IsSuccessStatusCode) return r;
            using (r)
            {
                if (r.StatusCode == HttpStatusCode.Unauthorized && !again && _digest != null
                    && r.Headers.WwwAuthenticate.FirstOrDefault(x => x.Scheme.Equals("Digest", StringComparison.OrdinalIgnoreCase))?.Parameter is { } ch && _digest.Take(ch)) continue;
                throw new PrinterStorage.RejectedException(await Reason(r, ct), (int)r.StatusCode);
            }
        }
    }

    private async Task<string> Reason(HttpResponseMessage r, CancellationToken ct)
    {
        if (r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return _digest != null ? "Anmeldung abgelehnt: Benutzer und Passwort prüfen (am Drucker unter Einstellungen → Netzwerk → PrusaLink)."
                : "Zugriff verweigert: Der API-Schlüssel fehlt, ist falsch oder darf das nicht.";
        if ((int)r.StatusCode is >= 300 and < 400) return "Unter dieser Adresse antwortet etwas anderes. Bitte Drucksystem, Adresse und Port prüfen.";
        var said = "";
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(5));
            await Buffer(r.Content, limit.Token);
            var text = await r.Content.ReadAsStringAsync(limit.Token);
            // Moonraker: error.message, OctoPrint: error, PrusaLink: title und text
            var n = text.StartsWith('{') ? JsonNode.Parse(text) as JsonObject : null;
            said = n?["error"] is JsonObject e ? e["message"]?.ToString() ?? "" : n?["error"]?.ToString() ?? n?["text"]?.ToString() ?? n?["title"]?.ToString() ?? "";
        }
        catch { /* dann ohne Begründung */ }
        said = said.Trim();
        if (said.Length > 300) said = said[..300] + " …";
        return said.Length > 0 ? $"Der Drucker lehnt ab: {said}" : r.StatusCode switch
        {
            HttpStatusCode.NotFound => "Der Drucker kennt das nicht (404).",
            HttpStatusCode.Conflict => "Der Drucker ist dafür gerade nicht bereit.",
            _ => $"Der Drucker antwortet mit Fehler {(int)r.StatusCode}.",
        };
    }

    public async Task Download(string path, string local, long? firstBytes = null, CancellationToken ct = default)
    {
        using var r = await Send(HttpMethod.Get, path, null, null, TimeSpan.FromSeconds(30), ct);
        await using var from = await r.Content.ReadAsStreamAsync(ct);
        await using var to = File.Create(local);
        var buf = new byte[1 << 16];
        long total = 0;
        while (firstBytes == null || total < firstBytes)
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stall.CancelAfter(TimeSpan.FromSeconds(30));
            int n;
            try { n = await from.ReadAsync(buf, stall.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("Keine Antwort vom Drucker."); }
            catch (HttpRequestException ex) { throw new IOException(ex.Message, ex); }
            if (n == 0) return;
            await to.WriteAsync(buf.AsMemory(0, n), ct);
            total += n;
        }
    }

    public void Dispose() => _client.Dispose();
}

/// <summary>Datei als Inhalt einer Anfrage, mit Fortschritt in Prozent.</summary>
public sealed class FileUpload : HttpContent
{
    private readonly string _path;
    private readonly long _length;
    private readonly IProgress<double>? _progress;
    private readonly CancellationTokenSource? _stall;
    public static readonly TimeSpan StallLimit = TimeSpan.FromMinutes(5);

    /// <param name="stall">Wird bei jedem Stück neu aufgezogen: bricht ab, wenn nichts mehr weitergeht.</param>
    public FileUpload(string path, IProgress<double>? progress, CancellationTokenSource? stall = null)
    {
        (_path, _progress, _stall) = (path, progress, stall);
        _length = new FileInfo(path).Length;
        Headers.ContentType = new("application/octet-stream");
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => SerializeToStreamAsync(stream, context, CancellationToken.None);

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken ct)
    {
        await using var f = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var buf = new byte[1 << 16];
        long sent = 0;
        int n;
        while (sent < _length && (n = await f.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, _length - sent)), ct)) > 0)
        {
            await stream.WriteAsync(buf.AsMemory(0, n), ct);
            sent += n;
            _stall?.CancelAfter(StallLimit);
            _progress?.Report(sent * 100.0 / _length);
        }
    }

    protected override bool TryComputeLength(out long length) { length = _length; return true; }

    /// <summary>Formular mit einer Datei. Die Anführungszeichen setzt .NET anders als Browser, daran scheitern manche Server.</summary>
    public static HttpContent Form(string path, string name, IProgress<double>? progress, CancellationTokenSource? stall, params (string Key, string Value)[] fields)
    {
        var boundary = "mm" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        var form = new MultipartFormDataContent(boundary);
        form.Headers.Remove("Content-Type");
        form.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=" + boundary);
        foreach (var (k, v) in fields)
        {
            var c = new StringContent(v);
            c.Headers.ContentType = null;
            c.Headers.ContentDisposition = new("form-data") { Name = $"\"{k}\"" };
            form.Add(c);
        }
        var file = new FileUpload(path, progress, stall);
        // Selbst gesetzt und als UTF-8 geschickt: .NET macht aus Umlauten sonst „=?utf-8?B?…?=“
        file.Headers.TryAddWithoutValidation("Content-Disposition", $"form-data; name=\"file\"; filename=\"{name}\"");
        form.HeaderEncodingSelector = (_, _) => Encoding.UTF8;
        form.Add(file);
        return form;
    }
}

/// <summary>Dateien eines Druckers, der über HTTP angebunden ist. Pfade beginnen immer mit „/“.</summary>
public abstract class RemoteStore(PrinterConfig cfg) : IDisposable
{
    protected readonly PrinterHttp Http = new(cfg);

    public static RemoteStore? For(PrinterConfig cfg) => cfg.Kind switch
    {
        "moonraker" => new MoonrakerStore(cfg),
        "prusalink" => new PrusaLinkStore(cfg),
        "octoprint" => new OctoPrintStore(cfg),
        _ => null,
    };

    public abstract Task<List<RemoteFile>> List(string path, CancellationToken ct);
    /// <summary>Lädt in den Hauptordner und liefert den Pfad, unter dem der Drucker die Datei führt.</summary>
    public abstract Task<string> Upload(string local, string remote, IProgress<double>? progress, CancellationToken ct);
    public abstract Task Download(string remote, string local, CancellationToken ct);
    public abstract Task Delete(string remote, CancellationToken ct);

    protected static string? Time(JsonNode? unix) => Js.Num(unix) is { } s and > 0 ? DateTimeOffset.FromUnixTimeSeconds((long)s).LocalDateTime.ToString("s") : null;

    /// <summary>Hochladen: keine feste Zeitgrenze, aber Schluss, wenn 5 Minuten nichts weitergeht.</summary>
    protected async Task<JsonNode?> Put(HttpMethod method, string path, Func<CancellationTokenSource, HttpContent> body, Action<HttpRequestHeaders>? headers, CancellationToken ct)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stall.CancelAfter(FileUpload.StallLimit);
        try
        {
            using var r = await Http.Send(method, path, () => body(stall), headers, TimeSpan.FromHours(6), stall.Token);
            await PrinterHttp.Buffer(r.Content, stall.Token);
            var text = await r.Content.ReadAsStringAsync(stall.Token);
            return text.StartsWith('{') ? JsonNode.Parse(text) : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("Das Hochladen ist stehen geblieben."); }
    }

    public void Dispose() => Http.Dispose();
}

/// <summary>Werte aus fremdem JSON, ohne über fehlende oder anders geformte Felder zu stolpern.</summary>
public static class Js
{
    public static double? Num(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        double d;
        if (v.TryGetValue<string>(out var s)) { if (!double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) return null; }
        else if (!v.TryGetValue(out d)) return null;
        return double.IsFinite(d) ? d : null;
    }

    public static int? Int(JsonNode? n) => Num(n) is { } d and > -2e9 and < 2e9 ? (int)Math.Round(d) : null;
    public static bool? Bool(JsonNode? n) => n is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;
    public static string? Str(JsonNode? n) => n is JsonValue v ? v.TryGetValue<string>(out var s) ? s : v.ToJsonString() : null;
    public static JsonObject? Obj(JsonNode? n) => n as JsonObject;
}

/// <summary>Drucker, die man regelmäßig fragen muss (statt dass sie sich melden).</summary>
public abstract class HttpPrinter : PrinterLink
{
    protected readonly PrinterHttp? Http;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly object _gate = new();
    private JsonObject _raw = new();
    private Task? _loop;

    protected HttpPrinter(PrinterConfig cfg) : base(cfg)
    {
        try { Http = new PrinterHttp(cfg); } catch (InvalidOperationException) { }
    }

    /// <summary>Alle Angaben auf einmal. first = eben verbunden: auch das holen, was sich kaum ändert.</summary>
    protected abstract Task<JsonObject> Poll(bool first, CancellationToken ct);
    protected abstract PrinterStatus Read(JsonObject raw, PrinterConfig cfg);
    protected virtual bool NeedsKey => false;

    public override void Start()
    {
        if (!Config.Enabled || string.IsNullOrWhiteSpace(Config.Host) || NeedsKey && string.IsNullOrWhiteSpace(Config.AccessCode))
        {
            SetLink("off", string.IsNullOrWhiteSpace(Config.Host) || !Config.Enabled ? null : "Zugangsdaten unvollständig");
            return;
        }
        if (Http == null) { SetLink("error", "Die Adresse des Druckers ist ungültig."); return; }
        _loop ??= Task.Run(() => Loop(_cts.Token));
    }

    private async Task Loop(CancellationToken ct)
    {
        var first = true;
        var failed = 0;
        SetLink("connecting", null);
        while (!ct.IsCancellationRequested)
        {
            TimeSpan wait;
            try
            {
                var raw = await Poll(first, ct);
                lock (_gate) _raw = raw;
                (first, failed) = (false, 0);
                LastSeen = DateTime.Now;
                SetLink("online", null);
                RaiseReceived(raw.ToJsonString());
                RaiseUpdated();
                wait = TimeSpan.FromSeconds(Status().Stage is "RUNNING" or "PREPARE" or "PAUSE" ? 2 : 4);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // Ein einzelner Aussetzer (Drucker beschäftigt, WLAN) trennt noch nicht
                failed++;
                if (Link != "online" || failed >= 3 || ex is PrinterStorage.RejectedException { Status: 401 or 403 })
                {
                    first = true;
                    SetLink("error", ex.Message);
                }
                wait = TimeSpan.FromSeconds(Math.Min(60, Link == "online" ? 2 : 2 << Math.Min(failed, 5)));
            }
            try { await _wake.WaitAsync(wait, ct); } catch (OperationCanceledException) { break; }
        }
    }

    public override JsonObject RawSnapshot()
    {
        lock (_gate) return (JsonObject)_raw.DeepClone();
    }

    public override PrinterStatus Status()
    {
        var st = Read(RawSnapshot(), Config);
        (st.Id, st.Name, st.Model, st.Kind, st.Link, st.LinkError, st.LastSeen) = (Config.Id, Config.Name, Config.Model, Config.Kind, Link, LinkError, LastSeen?.ToString("s"));
        st.CameraKind = CameraKind;
        st.CameraEnabled = Config.Camera != "off" && CameraKind != "none";
        foreach (var t in st.External) t.Active = t.Slot == st.ActiveSlot && st.Stage is "RUNNING" or "PREPARE" or "PAUSE";
        return st;
    }

    /// <summary>Wie viele Spulenplätze hätte dieser Drucker mit den Angaben <paramref name="cfg"/>? 0, wenn er es gerade nicht sagen kann.</summary>
    public int PlacesWith(PrinterConfig cfg) =>
        Link == "online" && Config.Kind == cfg.Kind && Config.Host == cfg.Host && Read(RawSnapshot(), cfg) is { Stage: not ("OFFLINE" or "UNKNOWN" or "INIT" or "") } st ? st.External.Count : 0;

    /// <summary>Spulenplätze: so viele, wie der Drucker Düsen hat, oder wie eingestellt (z. B. MMU mit 5).</summary>
    public static List<TrayState> SpoolSlots(PrinterConfig cfg, int tools) =>
        Enumerable.Range(0, Math.Clamp(Math.Max(tools, cfg.Slots), 1, 16)).Select(i => new TrayState { Slot = $"ext:{i}", AmsId = 255, TrayId = i, Manual = true }).ToList();

    public override Task PushAll()
    {
        if (_loop == null) throw new InvalidOperationException("Der Drucker ist nicht verbunden.");
        Wake();
        return Task.CompletedTask;
    }

    private void Wake()
    {
        try { _wake.Release(); } catch (SemaphoreFullException) { }
    }

    protected PrinterHttp Online() => Link == "online" && Http != null ? Http : throw new InvalidOperationException("Der Drucker ist nicht verbunden.");

    /// <summary>Befehl senden und gleich danach den neuen Stand holen.</summary>
    /// <param name="probe">Kommt keine Antwort, der Drucker beantwortet aber diese Abfrage, gilt der Befehl als angenommen.</param>
    protected async Task Do(HttpMethod method, string path, JsonNode? body = null, string? probe = null)
    {
        var http = Online();
        try { await http.Do(method, path, body, null, _cts.Token); }
        catch (TimeoutException) when (probe != null)
        {
            var there = false;
            try
            {
                using var r = await http.Send(HttpMethod.Get, probe, null, null, TimeSpan.FromSeconds(4), _cts.Token);
                there = true;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException) { }
            if (!there) throw;
        }
        Wake();
    }

    // ---------------------------------------------------------------- Kamera

    public override string CameraKind => Config.Camera == "off" ? "none" : OwnCamera ?? (FoundCamera != null ? "http" : "none");

    /// <summary>Kamera, die der Drucker selbst nennt.</summary>
    protected CameraSource? FoundCamera { get; set; }

    public override CameraSource? Camera => base.Camera ?? FoundCamera;

    /// <summary>Kameraadresse des Druckers von hier aus gesehen: ohne Rechnernamen liegt sie auf seinem Webserver (Port 80),
    /// „localhost“ meint den Drucker selbst.</summary>
    public static string? CameraUrl(string? url, Uri printer)
    {
        url = url?.Trim();
        if (string.IsNullOrEmpty(url)) return null;
        if (url.StartsWith("//")) url = printer.Scheme + ":" + url;
        if (!url.Contains("://"))
        {
            var root = printer.Port == 7125 ? new UriBuilder(printer) { Port = -1, Path = "/" }.Uri : new Uri(printer, "/");
            return Uri.TryCreate(root, url, out var full) ? full.ToString() : null;
        }
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return null;
        return u.IsLoopback && !printer.IsLoopback ? new UriBuilder(u) { Host = printer.Host }.Uri.ToString() : u.ToString();
    }

    public override async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { if (_loop != null) await _loop.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
        Http?.Dispose();
    }
}
