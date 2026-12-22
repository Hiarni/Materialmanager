using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Materialmanager.Data;

namespace Materialmanager.Util;

/// <summary>
/// Hinweise aufs Handy über Dienste, die der Nutzer selbst einrichtet: Discord-Webhook, ntfy-Thema, Telegram-Bot.
/// Es geht nur hinaus, was der Nutzer eingetragen hat; ohne Eintrag passiert nichts.
/// </summary>
public static class Push
{
    public static readonly string[] Events = ["done", "failed", "almost", "firstlayer", "started", "low", "maint", "download", "update", "scheduled", "cooled"];

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public static bool AnyTarget(Settings s) =>
        s.PushDiscord.Trim().Length > 0 || s.PushNtfy.Trim().Length > 0 ||
        (s.PushTelegramToken.Trim().Length > 0 && s.PushTelegramChat.Trim().Length > 0);

    /// <summary>Gilt das Ereignis für die Handy-Hinweise (gewählt und nicht in der Ruhezeit)?</summary>
    public static bool Wants(Settings s, string ev, DateTime now) =>
        AnyTarget(s) && s.PushEvents.Contains(ev, StringComparer.OrdinalIgnoreCase) &&
        !(s.PushQuiet && s.QuietHours && Bridge.AppHost.InQuietTime(now.TimeOfDay, s.QuietFrom, s.QuietTo));

    /// <summary>Schickt an alle eingetragenen Dienste. Fehler je Dienst kommen zurück, nichts wird geworfen.</summary>
    public static async Task<List<string>> SendAsync(Settings s, string title, string text, string kind, byte[]? jpeg, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var jobs = new List<(string Name, Task Task)>();
        if (s.PushDiscord.Trim() is { Length: > 0 } hook) jobs.Add(("Discord", Discord(hook, title, text, kind, jpeg, ct)));
        if (s.PushNtfy.Trim() is { Length: > 0 } topic) jobs.Add(("ntfy", Ntfy(topic, title, text, kind, jpeg, ct)));
        if (s.PushTelegramToken.Trim() is { Length: > 0 } token && s.PushTelegramChat.Trim() is { Length: > 0 } chat)
            jobs.Add(("Telegram", Telegram(token, chat, title, text, jpeg, ct)));
        foreach (var (name, task) in jobs)
        {
            try { await task; }
            catch (Exception ex)
            {
                var msg = $"{name}: {Short(ex)}";
                errors.Add(msg);
                Log.Info("Push", msg);
            }
        }
        return errors;
    }

    private static string Short(Exception ex) => ex is TaskCanceledException ? Tr.T("keine Antwort (Zeitüberschreitung)", "no answer (timeout)") : ex.Message;

    private static int Color(string kind) => kind switch
    {
        "ok" => 0x3FB950,
        "error" => 0xE5534B,
        "low" or "maint" => 0xF2A33A,
        _ => 0x6CB6FF,
    };

    public static void CheckUrl(string url, string service)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException($"{service}: Die Adresse muss mit https:// beginnen.");
    }

    private static async Task Discord(string hook, string title, string text, string kind, byte[]? jpeg, CancellationToken ct)
    {
        CheckUrl(hook, "Discord");
        var embed = new Dictionary<string, object?>
        {
            ["title"] = title,
            ["description"] = text,
            ["color"] = Color(kind),
            ["footer"] = new { text = "Materialmanager" },
            ["timestamp"] = DateTime.UtcNow.ToString("o"),
        };
        if (jpeg != null) embed["image"] = new { url = "attachment://foto.jpg" };
        var payload = JsonSerializer.Serialize(new { username = "Materialmanager", embeds = new[] { embed } });
        HttpContent body;
        if (jpeg == null) body = new StringContent(payload, Encoding.UTF8, "application/json");
        else
        {
            var form = new MultipartFormDataContent { { new StringContent(payload, Encoding.UTF8, "application/json"), "payload_json" } };
            var img = new ByteArrayContent(jpeg);
            img.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(img, "files[0]", "foto.jpg");
            body = form;
        }
        using var res = await Http.PostAsync(hook, body, ct);
        await Ensure(res, ct);
    }

    private static async Task Ntfy(string topic, string title, string text, string kind, byte[]? jpeg, CancellationToken ct)
    {
        CheckUrl(topic, "ntfy");
        using var req = new HttpRequestMessage(jpeg == null ? HttpMethod.Post : HttpMethod.Put, topic);
        // UTF-8 in Kopfzeilen nach RFC 2047, das versteht ntfy
        req.Headers.TryAddWithoutValidation("Title", Rfc2047(title));
        req.Headers.TryAddWithoutValidation("Tags", kind switch { "ok" => "white_check_mark", "error" => "x", "low" => "warning", "maint" => "wrench", _ => "printer" });
        if (kind == "error") req.Headers.TryAddWithoutValidation("Priority", "high");
        if (jpeg == null) req.Content = new StringContent(text, Encoding.UTF8, "text/plain");
        else
        {
            req.Headers.TryAddWithoutValidation("Message", Rfc2047(text));
            req.Headers.TryAddWithoutValidation("Filename", "foto.jpg");
            req.Content = new ByteArrayContent(jpeg);
        }
        using var res = await Http.SendAsync(req, ct);
        await Ensure(res, ct);
    }

    private static async Task Telegram(string token, string chat, string title, string text, byte[]? jpeg, CancellationToken ct)
    {
        var baseUrl = $"https://api.telegram.org/bot{Uri.EscapeDataString(token)}/";
        var caption = $"{title}\n{text}";
        HttpResponseMessage res;
        if (jpeg == null)
        {
            var payload = JsonSerializer.Serialize(new { chat_id = chat, text = caption });
            res = await Http.PostAsync(baseUrl + "sendMessage", new StringContent(payload, Encoding.UTF8, "application/json"), ct);
        }
        else
        {
            var form = new MultipartFormDataContent
            {
                { new StringContent(chat), "chat_id" },
                { new StringContent(caption.Length > 1000 ? caption[..1000] : caption), "caption" },
            };
            var img = new ByteArrayContent(jpeg);
            img.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(img, "photo", "foto.jpg");
            res = await Http.PostAsync(baseUrl + "sendPhoto", form, ct);
        }
        using (res) await Ensure(res, ct, token);
    }

    private static async Task Ensure(HttpResponseMessage res, CancellationToken ct, string? secret = null)
    {
        if (res.IsSuccessStatusCode) return;
        var body = "";
        try { body = (await res.Content.ReadAsStringAsync(ct)).Trim(); } catch { }
        if (body.Length > 160) body = body[..160] + " …";
        if (secret is { Length: > 0 }) body = body.Replace(secret, "***");
        throw new HttpRequestException(Tr.T("Antwort ", "Response ") + $"{(int)res.StatusCode}{(body.Length > 0 ? ": " + body : "")}");
    }

    public static string Rfc2047(string s) =>
        s.All(c => c is >= ' ' and < (char)127) ? s : "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(s)) + "?=";
}
