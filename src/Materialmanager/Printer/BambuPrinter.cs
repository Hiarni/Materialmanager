using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Materialmanager.Data;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Protocol;

namespace Materialmanager.Printer;

public sealed class TrayState
{
    public string Slot { get; set; } = "";
    public int AmsId { get; set; }
    public int TrayId { get; set; }
    public bool Empty { get; set; } = true;
    public string Type { get; set; } = "";
    public string SubBrand { get; set; } = "";
    public string Color { get; set; } = "";
    public List<string> Colors { get; set; } = [];
    public int Remain { get; set; } = -1;
    public string? Uuid { get; set; }
    public string? TagUid { get; set; }
    public string? InfoIdx { get; set; }
    public int? NozzleMin { get; set; }
    public int? NozzleMax { get; set; }
    public double? Weight { get; set; }
    public double? Diameter { get; set; }
    public bool Rfid { get; set; }
    public bool Active { get; set; }
    public string? SpoolId { get; set; }
    /// <summary>Druckausgleich (Pressure Advance), den der Drucker für dieses Fach meldet.</summary>
    public double? K { get; set; }
    /// <summary>Gewähltes Kalibrierprofil im Drucker; -1 = Standardwert.</summary>
    public int? CaliIdx { get; set; }
    /// <summary>Düse, die dieses Fach speist: 0 = rechts (Hauptdüse), 1 = links; null bei einer Düse oder ohne Angabe.</summary>
    public int? Extruder { get; set; }
    /// <summary>Eine Spule steckt, der Drucker kennt ihr Filament aber nicht (gilt hier als leer).</summary>
    public bool Unidentified { get; set; }
    /// <summary>Der Drucker meldet hier nichts (alle außer Bambu Lab): was eingelegt ist, sagt allein die zugeordnete Spule.</summary>
    public bool Manual { get; set; }
    public string Fingerprint => $"{Type}|{Color}".ToUpperInvariant();
}

public sealed class AmsState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>1 AMS, 2 AMS Lite, 3 AMS 2 Pro, 4 AMS HT, 5 AMS Lite am A2L, 6 AMS 3H, 7 AMS 3P; null = nicht gemeldet.</summary>
    public int? Type { get; set; }
    public int? Humidity { get; set; }
    public int? HumidityLevel { get; set; }
    public double? Temp { get; set; }
    public int? DryRemainingMin { get; set; }
    public List<TrayState> Trays { get; set; } = [];
}

public sealed class NozzleState
{
    public int Id { get; set; }
    public double? Temp { get; set; }
    public double? Target { get; set; }
    public string? Diameter { get; set; }
    /// <summary>Düsenart, wie der Drucker sie meldet (z. B. hardened_steel, HS01); null = unbekannt.</summary>
    public string? Type { get; set; }
}

public sealed class HmsEntry
{
    public string Code { get; set; } = "";
    public string Url { get; set; } = "";
    /// <summary>Klartext aus Bambus Fehlerliste; null, wenn der Code dort fehlt.</summary>
    public string? Text { get; set; }
    /// <summary>fatal | serious | common | info | unknown</summary>
    public string Severity { get; set; } = "unknown";
}

public sealed class PrinterStatus
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Model { get; set; } = "";
    /// <summary>bambu | moonraker | prusalink | octoprint</summary>
    public string Kind { get; set; } = "bambu";
    public PrinterCaps Caps { get; set; } = new();
    /// <summary>off | connecting | online | error</summary>
    public string Link { get; set; } = "off";
    public string? LinkError { get; set; }
    public string? LastSeen { get; set; }
    public string Stage { get; set; } = "UNKNOWN";
    public int Percent { get; set; }
    public int RemainingMin { get; set; }
    public int Layer { get; set; }
    public int TotalLayers { get; set; }
    public string File { get; set; } = "";
    public string GcodeFile { get; set; } = "";
    public double? Nozzle { get; set; }
    public double? NozzleTarget { get; set; }
    public double? Bed { get; set; }
    public double? BedTarget { get; set; }
    public double? Chamber { get; set; }
    public List<NozzleState> Nozzles { get; set; } = [];
    public int SpeedLevel { get; set; }
    /// <summary>Druckgeschwindigkeit in Prozent (Drucker ohne die vier Bambu-Stufen).</summary>
    public int? SpeedPercent { get; set; }
    public bool? Light { get; set; }
    public int? PartFan { get; set; }
    public string? Wifi { get; set; }
    public string? Firmware { get; set; }
    public List<AmsState> Ams { get; set; } = [];
    public List<TrayState> External { get; set; } = [];
    public string? ActiveSlot { get; set; }
    /// <summary>Fach je Filament des Drucks (Stelle 0 = Filament 1), wie es der Drucker meldet; null = nicht benutzt oder unbekannt.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public List<string?> Mapping { get; set; } = [];
    public List<HmsEntry> Hms { get; set; } = [];
    public int PrintError { get; set; }
    public string? PrintErrorCode { get; set; }
    public string? PrintErrorText { get; set; }
    /// <summary>„FAILED“, weil jemand gestoppt hat, nicht wegen eines Fehlers (Drucker ohne Bambu-Fehlercodes).</summary>
    public bool Cancelled { get; set; }
    /// <summary>Düse bei Druckern mit einer Düse (X1, P1, A1, P2S); bei mehreren stehen sie in Nozzles.</summary>
    public string? NozzleDiameter { get; set; }
    public string? NozzleType { get; set; }
    /// <summary>Objekte, die im laufenden Druck übersprungen werden (identify_id aus slice_info).</summary>
    public List<int> SkippedObjects { get; set; } = [];
    /// <summary>Läuft gerade eine Videoaufnahme (vom Programm, nicht der Zeitraffer des Druckers)?</summary>
    public bool Recording { get; set; }
    public string? RecordingSince { get; set; }
    public bool RecordingManual { get; set; }
    /// <summary>Schreibt das Programm gerade die Meldungen dieses Druckers mit (Druckertest)?</summary>
    public bool Logging { get; set; }
    public string? LoggingSince { get; set; }
    public string CameraKind { get; set; } = "none";
    public bool CameraEnabled { get; set; }
}

/// <summary>
/// Verbindung zu einem Bambu-Lab-Drucker im LAN-Modus (Entwicklermodus): MQTT über TLS auf Port 8883,
/// Benutzer "bblp", Passwort = LAN-Zugangscode.
/// </summary>
public sealed class BambuPrinter : PrinterLink
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly IMqttClient _client;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private JsonObject _raw = new();
    // Nach dem Neuverbinden: Druckstand ist veraltet, bis der Drucker „gcode_state“ wieder meldet
    private bool _staleStage;
    private long _seq;
    private Task? _loop;
    private DateTime _lastPushall = DateTime.MinValue;
    private int _detailTries;

    public BambuPrinter(PrinterConfig cfg) : base(cfg)
    {
        _client = new MqttClientFactory().CreateMqttClient();
        _client.ApplicationMessageReceivedAsync += e =>
        {
            try { OnMessage(e.ApplicationMessage.Payload); }
            catch (Exception ex) { Log.Error("MQTT", ex); }
            return Task.CompletedTask;
        };
    }

    public override void Start()
    {
        if (!Config.Enabled || string.IsNullOrWhiteSpace(Config.Host) || string.IsNullOrWhiteSpace(Config.Serial) || string.IsNullOrWhiteSpace(Config.AccessCode))
        {
            SetLink("off", string.IsNullOrWhiteSpace(Config.Host) ? null : "Zugangsdaten unvollständig");
            return;
        }
        _loop ??= Task.Run(() => Loop(_cts.Token));
    }

    // Der Drucker meldet sich nur unter der Nummer in Großbuchstaben, ohne Leerzeichen
    private string Serial => NormalSerial(Config.Serial);
    public static string NormalSerial(string serial) => serial.Trim().ToUpperInvariant();
    private string ReportTopic => $"device/{Serial}/report";
    private string RequestTopic => $"device/{Serial}/request";

    private async Task Loop(CancellationToken ct)
    {
        int delay = 2;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!_client.IsConnected)
                {
                    SetLink("connecting", null);
                    var opts = new MqttClientOptionsBuilder()
                        .WithTcpServer(Config.Host.Trim(), 8883)
                        .WithCredentials("bblp", Config.AccessCode.Trim())
                        .WithClientId("materialmanager-" + Guid.NewGuid().ToString("N")[..8])
                        .WithProtocolVersion(MqttProtocolVersion.V311)
                        .WithTimeout(TimeSpan.FromSeconds(8))
                        .WithKeepAlivePeriod(TimeSpan.FromSeconds(30))
                        .WithCleanSession()
                        .WithTlsOptions(o => o
                            .UseTls()
                            .WithAllowUntrustedCertificates()
                            .WithIgnoreCertificateChainErrors()
                            .WithIgnoreCertificateRevocationErrors()
                            .WithCertificateValidationHandler(_ => true))
                        .Build();
                    await _client.ConnectAsync(opts, ct);
                    // Bis der Drucker seinen Druckstand neu meldet, gilt der alte nicht: sonst sähe es nach einer Lücke
                    // noch nach „druckt“ aus. AMS-Fächer bleiben, denn P1/A1 schicken danach nur Änderungen.
                    lock (_gate)
                    {
                        _staleStage = true;
                        ForgetMapping(_raw["print"] as JsonObject);   // kann vom vorigen Druck sein, neuere Firmware meldet sie gleich neu
                    }
                    await _client.SubscribeAsync(ReportTopic, MqttQualityOfServiceLevel.AtMostOnce, ct);
                    SetLink("online", null);
                    delay = 2;
                    await Send(new JsonObject { ["info"] = new JsonObject { ["command"] = "get_version" } });
                    await PushAll();
                }
                else if (DateTime.UtcNow - _lastPushall > TimeSpan.FromMinutes(5))
                {
                    await PushAll();
                }
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                SetLink("error", Friendly(ex));
                try { if (_client.IsConnected) await _client.DisconnectAsync(); } catch { }
                try { await Task.Delay(TimeSpan.FromSeconds(delay), ct); } catch { break; }
                delay = Math.Min(delay * 2, 60);
            }
        }
    }

    private static string Friendly(Exception ex)
    {
        var m = ex.Message;
        if (ex is MQTTnet.Adapter.MqttConnectingFailedException || m.Contains("NotAuthorized") || m.Contains("BadUserNameOrPassword"))
            return "Anmeldung abgelehnt: Bitte den Zugangscode am Drucker prüfen. Stimmt er, dort den LAN-Modus mit Entwicklermodus einschalten.";
        if (m.Contains("timed out", StringComparison.OrdinalIgnoreCase) || ex is TimeoutException || ex is OperationCanceledException)
            return "Keine Antwort vom Drucker. IP-Adresse prüfen und ob der Drucker eingeschaltet ist.";
        if (m.Contains("refused", StringComparison.OrdinalIgnoreCase))
            return "Der Drucker lehnt die Verbindung ab. Bitte die IP-Adresse prüfen. Stimmt sie, dort den LAN-Modus mit Entwicklermodus einschalten.";
        return m;
    }

    // ---------------------------------------------------------------- Empfang

    private void OnMessage(ReadOnlySequence<byte> payload)
    {
        var text = Encoding.UTF8.GetString(payload.ToArray());
        if (JsonNode.Parse(text) is not JsonObject msg) return;
        var (askAll, missing) = (false, false);
        lock (_gate)
        {
            foreach (var kv in msg.ToList())
            {
                if (kv.Value is not JsonObject part) continue;
                if (kv.Key == "print" && ReplyOnly(part) is { } reply)
                {
                    if (_raw["print"] is JsonObject known) Merge(known, reply);
                    continue;
                }
                if (kv.Key == "print" && part.ContainsKey("gcode_state")) _staleStage = false;
                var before = (_raw[kv.Key] as JsonObject)?["gcode_state"]?.ToString();
                if (_raw[kv.Key] is JsonObject existing) Merge(existing, part);
                else _raw[kv.Key] = part.DeepClone();
                if (kv.Key == "print") askAll |= ForgetProgress(_raw["print"] as JsonObject, before, part);
                // Druck vorbei: ältere Firmware meldet die Zuordnung nur einmal beim Start, sie gälte sonst auch für den nächsten
                if (kv.Key == "print" && before is "RUNNING" or "PAUSE" or "PREPARE" or "SLICING" && part["gcode_state"]?.ToString() is "FINISH" or "FAILED" or "IDLE" && !part.ContainsKey("mapping"))
                    ForgetMapping(_raw["print"] as JsonObject);
            }
            missing = LacksDetails(_raw["print"] as JsonObject);
        }
        // Höchstens dreimal: vielleicht kennt der Drucker die Angaben selbst nicht
        if (!missing) _detailTries = 0;
        else if (_detailTries < 3 && DateTime.UtcNow - _lastPushall > TimeSpan.FromSeconds(30)) { _detailTries++; askAll = true; }
        LastSeen = DateTime.Now;
        if (Link != "online") SetLink("online", null);
        RaiseReceived(text);
        if (askAll) _ = PushAll().ContinueWith(t => Log.Error("Drucker", t.Exception!), TaskContinuationOptions.OnlyOnFaulted);
        RaiseUpdated();
    }

    /// <summary>Antwort auf einen Befehl (auch eines anderen Programms), kein Druckerstand: ihre Felder („nozzle_diameter“ einer
    /// Kalibrierung, „param“ …) gälten sonst als gemeldet. Nur die Fächer eines Druckstarts zählen. null = Druckerstand.</summary>
    public static JsonObject? ReplyOnly(JsonObject print)
    {
        if (print["command"]?.ToString() is not { Length: > 0 } cmd || cmd == "push_status" || print.ContainsKey("gcode_state")) return null;
        var keep = new JsonObject();
        if (cmd == "project_file" && print["ams_mapping"] is { } map) keep["ams_mapping"] = map.DeepClone();
        return keep;
    }

    /// <summary>P1/A1 senden nur geänderte Felder: Arrays mit "id" werden je Eintrag zusammengeführt.</summary>
    public static void Merge(JsonObject target, JsonObject src)
    {
        foreach (var kv in src.ToList())
        {
            var val = kv.Value;
            if (val is JsonObject so && target[kv.Key] is JsonObject to)
                Merge(to, so);
            else if (val is JsonArray sa && target[kv.Key] is JsonArray ta && sa.All(x => x is JsonObject o && o.ContainsKey("id")) && sa.Count > 0)
            {
                var result = new JsonArray();
                foreach (var item in sa.OfType<JsonObject>())
                {
                    var id = item["id"]?.ToString();
                    var old = ta.OfType<JsonObject>().FirstOrDefault(o => o["id"]?.ToString() == id);
                    if (old != null)
                    {
                        var copy = (JsonObject)old.DeepClone();
                        // Leeres Fach: Drucker schickt nur {"id":"x"}, neuere Firmware mit Zustand -> alte Werte verwerfen
                        if (kv.Key is "tray" or "vir_slot" && SlotEmptied(item)) copy = (JsonObject)item.DeepClone();
                        else Merge(copy, item);
                        result.Add(copy);
                    }
                    else result.Add(item.DeepClone());
                }
                target[kv.Key] = result;
            }
            else target[kv.Key] = val?.DeepClone();
        }
    }

    /// <summary>Neuer Druck: P1/A1 melden beim Start oft nur den Zustand. Fortschritt, Restzeit und Schicht vom vorigen Druck
    /// gälten sonst für den neuen (falscher Beginn, falsches Fach), ebenso der Name. Ergebnis: Name fehlt, bitte alles anfordern.</summary>
    public static bool ForgetProgress(JsonObject? print, string? before, JsonObject part)
    {
        if (before is not ("FINISH" or "FAILED" or "IDLE") || part["gcode_state"]?.ToString() is not ("PREPARE" or "SLICING" or "RUNNING")) return false;
        foreach (var k in new[] { "mc_percent", "mc_remaining_time", "layer_num", "total_layer_num", "subtask_name", "gcode_file" })
            if (!part.ContainsKey(k)) print?.Remove(k);
        return !part.ContainsKey("subtask_name");
    }

    /// <summary>Ein Fach meldet „Filament bekannt“, die Angaben dazu fehlen aber: P1/A1 schicken nach dem Neueinlesen nur den Zustand.</summary>
    public static bool LacksDetails(JsonObject? print) =>
        print?["ams"] is JsonObject ams && ams["ams"] is JsonArray units && units.OfType<JsonObject>().Any(u => u["tray"] is JsonArray trays
            && trays.OfType<JsonObject>().Any(t => !t.ContainsKey("tray_type") && Int(t, "state") is int state && (state & 0x1F) == (1 | 2 | 8)));

    private static void ForgetMapping(JsonObject? print)
    {
        print?.Remove("mapping");
        print?.Remove("ams_mapping");
    }

    /// <summary>Nur die Fachnummer, oder dazu ein Zustand ohne Spule oder mit unbekanntem Filament?</summary>
    private static bool SlotEmptied(JsonObject tray) =>
        tray.All(x => x.Key is "id" or "state") && (!tray.ContainsKey("state") || Int(tray, "state") is int state && ((state & 1) == 0 || IsUnidentified(state)));

    /// <summary>Fachzustand (Bits wie bei ha-bambulab): 1 Spule da, 2 Filament bekannt, 4 bewegt sich, 8 in Ruhe, 16 liest den Chip.
    /// Nur in Ruhe zählt es: beim Einziehen und Lesen fehlt die Angabe bloß kurz.</summary>
    public static bool IsUnidentified(int state) => (state & 0x1F) == (1 | 8);

    /// <summary>Düse aus dem AMS-Feld „info“ (hex): Bits 8–11 = 0 rechts, 1 links, 0xE nicht zugeordnet; das AMS 3H (Typ 6/7) hängt immer an der Hauptdüse.</summary>
    public static int? ExtruderOf(JsonNode? info)
    {
        if (InfoBits(info) is not long bits) return null;
        var side = (int)(bits >> 8 & 0xF);
        return side is 0 or 1 ? side : side == 0xE && (bits & 0xF) is 6 or 7 ? 0 : null;
    }

    private static long? InfoBits(JsonNode? info)
    {
        if (info is not JsonValue v) return null;
        if (v.TryGetValue<string>(out var hex)) return long.TryParse(hex, NumberStyles.HexNumber, Inv, out var parsed) ? parsed : null;
        return v.TryGetValue(out long bits) ? bits : null;
    }

    public override JsonObject RawSnapshot()
    {
        lock (_gate) return (JsonObject)_raw.DeepClone();
    }

    // ---------------------------------------------------------------- Zustand aufbereiten

    public override PrinterStatus Status()
    {
        JsonObject raw;
        bool stale;
        lock (_gate) { raw = (JsonObject)_raw.DeepClone(); stale = _staleStage; }
        var p = raw["print"] as JsonObject ?? new JsonObject();
        var s = new PrinterStatus
        {
            Id = Config.Id,
            Name = Config.Name,
            Model = Config.Model,
            Caps = Config.ReadOnly ? new PrinterCaps { Control = false, Ams = true, Files = [".3mf"] }
                : new PrinterCaps { Light = true, Speed = "levels", Skip = true, Ams = true, StartOptions = true, Files = [".3mf"] },
            Link = Link,
            LinkError = LinkError,
            LastSeen = LastSeen?.ToString("s"),
            Stage = stale ? "UNKNOWN" : Str(p, "gcode_state") ?? "UNKNOWN",
            Percent = Int(p, "mc_percent") ?? 0,
            RemainingMin = Int(p, "mc_remaining_time") ?? 0,
            Layer = Int(p, "layer_num") ?? 0,
            TotalLayers = Int(p, "total_layer_num") ?? 0,
            File = Str(p, "subtask_name") ?? "",
            GcodeFile = Str(p, "gcode_file") ?? "",
            Nozzle = Dbl(p, "nozzle_temper"),
            NozzleTarget = Dbl(p, "nozzle_target_temper"),
            Bed = Dbl(p, "bed_temper"),
            BedTarget = Dbl(p, "bed_target_temper"),
            Chamber = Dbl(p, "chamber_temper"),
            SpeedLevel = Int(p, "spd_lvl") ?? 0,
            PartFan = Int(p, "cooling_fan_speed") is int fan ? (int)Math.Round(fan / 15.0 * 100) : null,
            Wifi = Str(p, "wifi_signal"),
            PrintError = Int(p, "print_error") ?? 0,
            NozzleDiameter = Str(p, "nozzle_diameter"),
            NozzleType = Str(p, "nozzle_type"),
        };
        if (s.File.Length == 0 && p.ContainsKey("subtask_name") && s.Stage is "RUNNING" or "PAUSE" or "FINISH" or "FAILED") s.File = NameFromGcode(s.GcodeFile);
        if (p["s_obj"] is JsonArray sobj)
            s.SkippedObjects = sobj.Select(x => x is JsonValue v && v.TryGetValue<int>(out var i) ? i : (int?)null).OfType<int>().ToList();
        if (s.PrintError != 0)
        {
            s.PrintErrorCode = $"{(uint)s.PrintError:X8}";
            s.PrintErrorText = Util.HmsText.ForError(s.PrintError);
        }

        // Mehrere Düsen (H2D/H2C/H3C): device.extruder.info[] – Feldnamen best effort
        if (p["device"] is JsonObject dev && dev["extruder"] is JsonObject ex && ex["info"] is JsonArray exInfo)
        {
            foreach (var e in exInfo.OfType<JsonObject>())
            {
                var n = new NozzleState { Id = Int(e, "id") ?? s.Nozzles.Count };
                // "temp" ist bei H2D als gepackter Wert (aktuell | Ziel << 16) übertragen
                if (Int(e, "temp") is int packed)
                {
                    n.Temp = packed & 0xFFFF;
                    n.Target = packed >> 16;
                }
                n.Diameter = Str(e, "diameter") ?? Str(e, "nozzle_diameter");
                n.Type = Str(e, "type") ?? Str(e, "nozzle_type");
                s.Nozzles.Add(n);
            }
        }
        // Eingesetzte Düsen (H2D/H2C/H3C): device.nozzle.info[] – Feldnamen best effort, nur ergänzen
        if (p["device"] is JsonObject dev3 && dev3["nozzle"] is JsonObject nz && nz["info"] is JsonArray nzInfo)
        {
            foreach (var e in nzInfo.OfType<JsonObject>())
            {
                var id = Int(e, "id") ?? -1;
                var n = s.Nozzles.FirstOrDefault(x => x.Id == id);
                if (n == null) continue;
                n.Diameter ??= Str(e, "diameter");
                n.Type ??= Str(e, "type");
            }
        }
        if (s.Chamber is null && p["device"] is JsonObject dev2 && dev2["ctc"] is JsonObject ctc && ctc["info"] is JsonObject ci && Int(ci, "temp") is int ct)
            s.Chamber = ct & 0xFFFF;

        if (p["lights_report"] is JsonArray lights)
        {
            var ch = lights.OfType<JsonObject>().FirstOrDefault(l => Str(l, "node") == "chamber_light");
            if (ch != null) s.Light = Str(ch, "mode") == "on";
        }

        if (p["hms"] is JsonArray hms)
        {
            foreach (var h in hms.OfType<JsonObject>())
            {
                var attr = (long)(Dbl(h, "attr") ?? 0);
                var code = (long)(Dbl(h, "code") ?? 0);
                var full = $"{attr >> 16:X4}_{attr & 0xFFFF:X4}_{code >> 16:X4}_{code & 0xFFFF:X4}";
                s.Hms.Add(new HmsEntry
                {
                    Code = full,
                    Url = $"https://wiki.bambulab.com/en/x1/troubleshooting/hmscode/{full}",
                    Text = Util.HmsText.ForHms(attr, code),
                    Severity = Util.HmsText.Severity(code),
                });
            }
        }

        // AMS
        string? trayNow = null;
        var twoNozzles = s.Nozzles.Count > 1;
        if (p["ams"] is JsonObject ams)
        {
            trayNow = Str(ams, "tray_now");
            if (ams["ams"] is JsonArray units)
            {
                foreach (var u in units.OfType<JsonObject>())
                {
                    var a = new AmsState
                    {
                        Id = Int(u, "id") ?? s.Ams.Count,
                        Temp = Dbl(u, "temp"),
                        DryRemainingMin = Int(u, "dry_time"),
                    };
                    var hRaw = Int(u, "humidity_raw");
                    var hIdx = Int(u, "humidity");
                    if (hRaw is int hr && hr > 0) a.Humidity = hr;
                    if (hIdx is int hi && hi is >= 1 and <= 5) a.HumidityLevel = hi;
                    else if (hIdx is int hp && hp > 5) a.Humidity ??= hp;
                    a.Type = AmsType(u["info"]) ?? (IsA1(Config.Model) ? 2 : null);
                    a.Name = AmsName(a.Id, a.Type);
                    if (u["tray"] is JsonArray trays)
                        foreach (var t in trays.OfType<JsonObject>())
                            a.Trays.Add(ParseTray(t, $"ams:{a.Id}:{Int(t, "id") ?? a.Trays.Count}", a.Id, Int(t, "id") ?? a.Trays.Count));
                    if (twoNozzles) foreach (var t in a.Trays) t.Extruder = ExtruderOf(u["info"]);
                    s.Ams.Add(a);
                }
            }
        }
        if (p["vt_tray"] is JsonObject vt)
            s.External.Add(ParseTray(vt, $"ext:{Int(vt, "id") ?? 254}", 255, Int(vt, "id") ?? 254));
        if (p["vir_slot"] is JsonArray vir)
            foreach (var v in vir.OfType<JsonObject>())
            {
                var id = Int(v, "id") ?? 254;
                if (s.External.All(e => e.TrayId != id)) s.External.Add(ParseTray(v, $"ext:{id}", 255, id));
            }

        // Außen: 254 = linke Düse, alles andere hängt an der Hauptdüse
        if (twoNozzles) foreach (var t in s.External) t.Extruder = t.TrayId == 254 ? 1 : 0;

        var slots = s.Ams.SelectMany(a => a.Trays).Concat(s.External).Select(t => t.Slot).ToList();
        var lite = s.Ams.FirstOrDefault(a => a.Type == 5)?.Id;
        s.Mapping = MappedSlots(p, slots, lite);
        var (known, activeSlot) = ActiveFromExtruder(p, slots);
        if (known) s.ActiveSlot = activeSlot;
        else if (trayNow != null && int.TryParse(trayNow, out var tn) && tn != 255)
        {
            if (tn is 254 or 255 || tn >= 254) s.ActiveSlot = $"ext:{tn}";
            else
            {
                // Klassisch: 4 Fächer je AMS -> id*4+fach; AMS HT/AMS 3H: eigene Kennung
                var unit = s.Ams.FirstOrDefault(a => a.Trays.Count <= 4 && a.Id == tn / 4 && a.Id < 128);
                if (lite != null && tn is >= 24 and < 28) s.ActiveSlot = $"ams:{lite}:{tn - 24}";
                else if (unit != null) s.ActiveSlot = $"ams:{unit.Id}:{tn % 4}";
                else
                {
                    var ht = s.Ams.FirstOrDefault(a => a.Id == tn);
                    if (ht != null) s.ActiveSlot = $"ams:{ht.Id}:0";
                    else
                    {
                        // Fortlaufende Nummerierung über alle Fächer (z. B. AMS mit 9 Plätzen)
                        int idx = 0;
                        foreach (var a in s.Ams)
                            foreach (var t in a.Trays)
                                if (idx++ == tn) s.ActiveSlot = t.Slot;
                    }
                }
            }
        }
        foreach (var t in s.Ams.SelectMany(a => a.Trays).Concat(s.External))
            t.Active = t.Slot == s.ActiveSlot && s.Stage is "RUNNING" or "PREPARE" or "PAUSE";

        if (raw["info"] is JsonObject info && info["module"] is JsonArray mods)
        {
            var ota = mods.OfType<JsonObject>().FirstOrDefault(m => Str(m, "name") == "ota");
            s.Firmware = ota != null ? Str(ota, "sw_ver") : null;
        }

        s.CameraKind = OwnCamera ?? CameraKindFor(Config, p);
        s.CameraEnabled = Config.Camera != "off";
        return s;
    }

    /// <summary>Aktives Fach aus device.extruder (Drucker mit mehreren Düsen, neuere Firmware): „snow“ der aktiven Düse,
    /// Einheit &lt;&lt; 8 | Fach. Known = false: dort nicht gemeldet, dann gilt tray_now.</summary>
    public static (bool Known, string? Slot) ActiveFromExtruder(JsonObject print, List<string> slots)
    {
        if (print["device"] is not JsonObject dev || dev["extruder"] is not JsonObject ex || ex["info"] is not JsonArray info) return (false, null);
        var entries = info.OfType<JsonObject>().Where(e => Int(e, "snow") != null).ToList();
        if (entries.Count == 0) return (false, null);
        var active = ((Int(ex, "state") ?? 0) >> 4) & 0xF;
        if (active == 0xF) return (true, null);   // wechselt gerade die Düse
        if (entries.FirstOrDefault(e => Int(e, "id") == active) is not { } entry) return (false, null);
        var snow = Int(entry, "snow")!.Value;
        if (snow is < 0 or 0xFF or 0xFFFF) return (true, null);   // nichts geladen
        var slot = SlotOf(snow >> 8, snow & 0xFF, slots);
        return (slot != null, slot);
    }

    /// <summary>Zuordnung Filament → Fach des laufenden Drucks: „mapping“ (neuere Firmware, Einheit &lt;&lt; 8 | Fach), sonst
    /// „ams_mapping“ vom Druckbeginn (fortlaufende Nummer).</summary>
    /// <param name="lite">AMS Lite am A2L: seine Fächer zählen 24 bis 27, egal welche Kennung es trägt.</param>
    public static List<string?> MappedSlots(JsonObject print, List<string> slots, int? lite = null)
    {
        static List<int> Numbers(JsonNode? n) =>
            n is JsonArray a ? a.Select(x => int.TryParse(x?.ToString(), out var i) ? i : -1).ToList() : [];
        var byUnit = Numbers(print["mapping"]);
        if (byUnit.Any(v => v is >= 0 and not 0xFFFF))
            return byUnit.Select(v => v is < 0 or 0xFFFF ? null : SlotOf(v >> 8, v & 0xFF, slots)).ToList();
        return Numbers(print["ams_mapping"]).Select(v => v switch
        {
            < 0 => null,
            >= 254 and <= 255 => SlotOf(v, 0, slots),
            >= 128 and < 254 => SlotOf(v, 0, slots),                       // AMS HT mit eigener Kennung
            >= 16 and < 24 => SlotOf(v / 4, v % 4, slots) ?? SlotOf(128 + v - 16, 0, slots),
            >= 24 and < 28 when lite is int unit => SlotOf(unit, v - 24, slots),
            >= 28 and < 37 => SlotOf(v / 4, v % 4, slots) ?? SlotOf(32, v - 28, slots),   // AMS 3H am H3C
            _ => SlotOf(v / 4, v % 4, slots),                              // auch 516 = 129 * 4 (Start am Display)
        }).ToList();
    }

    private static string? SlotOf(int unit, int tray, List<string> slots)
    {
        if (unit < 247) return slots.FirstOrDefault(x => x == $"ams:{unit}:{tray}");
        var ext = slots.Where(x => x.StartsWith("ext:", StringComparison.Ordinal)).ToList();
        // 247 bis 253: Fächer für 2,85-mm-Spulen
        return ext.FirstOrDefault(x => x == $"ext:{unit}") ?? (unit >= 254 && ext.Count == 1 ? ext[0] : null);
    }

    /// <summary>Vom Speicher gestartete .gcode ohne Auftragsnamen: der Dateiname, sonst bliebe der Druck unbemerkt.
    /// Eigene Abläufe des Druckers (Kalibrierung unter /usr) sind kein Druckauftrag, „plate_1.gcode“ aus einer 3MF ist kein Name.</summary>
    public static string NameFromGcode(string gcodeFile)
    {
        var name = gcodeFile[(gcodeFile.LastIndexOf('/') + 1)..];
        return gcodeFile.StartsWith("/usr/", StringComparison.Ordinal) || Regex.IsMatch(name, @"^plate_\d+\.gcode$", RegexOptions.IgnoreCase) ? "" : name;
    }

    public static string CameraKindFor(PrinterConfig cfg, JsonObject? print = null)
    {
        if (cfg.Camera is "rtsp" or "jpeg") return cfg.Camera;
        if (cfg.Camera == "off") return "none";
        if (print?["ipcam"] is JsonObject ip && Str(ip, "rtsp_url") is string url && url.StartsWith("rtsp", StringComparison.OrdinalIgnoreCase))
            return "rtsp";
        var m = cfg.Model.Trim().ToUpperInvariant();
        return m.StartsWith("P1") || m.StartsWith("A1") || m.StartsWith("A2") ? "jpeg" : "rtsp";
    }

    public override string CameraKind => OwnCamera ?? CameraKindFor(Config, RawSnapshot()["print"] as JsonObject);

    private static bool IsA1(string model) => model.Trim().StartsWith("A1", StringComparison.OrdinalIgnoreCase);

    /// <summary>Bauart aus dem AMS-Feld „info“ (hex, unterste 4 Bits); 0 = nicht angegeben.</summary>
    public static int? AmsType(JsonNode? info) => InfoBits(info) is long bits && (bits & 0xF) is > 0 and var t ? (int)t : null;

    /// <summary>Name eines AMS wie in Bambu Studio. Ohne Bauart zählt die Kennung: ab 128 ist es ein AMS HT.</summary>
    public static string AmsName(int id, int? type) => type switch
    {
        2 or 5 => id is > 0 and < 4 ? $"AMS Lite {id + 1}" : "AMS Lite",
        3 when id < 128 => $"AMS 2 Pro {id + 1}",
        6 => "AMS 3H",
        7 => "AMS 3P",
        _ => id >= 128 ? $"AMS HT {id - 127}" : $"AMS {id + 1}",
    };

    public static TrayState ParseTray(JsonObject t, string slot, int amsId, int trayId)
    {
        var type = Str(t, "tray_type") ?? "";
        var tr = new TrayState
        {
            Slot = slot,
            AmsId = amsId,
            TrayId = trayId,
            Type = type,
            Empty = string.IsNullOrWhiteSpace(type),
            SubBrand = Str(t, "tray_sub_brands") ?? "",
            Remain = Int(t, "remain") ?? -1,
            Uuid = NonZero(Str(t, "tray_uuid")),
            TagUid = NonZero(Str(t, "tag_uid")),
            InfoIdx = Str(t, "tray_info_idx"),
            NozzleMin = Int(t, "nozzle_temp_min"),
            NozzleMax = Int(t, "nozzle_temp_max"),
            Weight = Dbl(t, "tray_weight"),
            Diameter = Dbl(t, "tray_diameter"),
            K = Dbl(t, "k"),
            CaliIdx = Int(t, "cali_idx"),
        };
        var col = Str(t, "tray_color");
        if (!string.IsNullOrEmpty(col) && col.Length >= 6) tr.Color = "#" + col[..6].ToUpperInvariant();
        if (t["cols"] is JsonArray cols)
            tr.Colors = cols.Select(c => c?.ToString() ?? "").Where(c => c.Length >= 6).Select(c => "#" + c[..6].ToUpperInvariant()).ToList();
        if (tr.Colors.Count == 0 && tr.Color.Length > 0) tr.Colors.Add(tr.Color);
        tr.Rfid = tr.Uuid != null;
        if (tr.Empty) tr.Remain = -1;
        tr.Unidentified = tr.Empty && Int(t, "state") is int state && (state & 1) == 1;
        return tr;
    }

    private static string? NonZero(string? s) => string.IsNullOrWhiteSpace(s) || s.All(c => c == '0') ? null : s;

    private static string? Str(JsonObject o, string k) => o[k] switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        var n => n.ToJsonString().Trim('"'),
    };

    private static double? Dbl(JsonObject o, string k)
    {
        var s = Str(o, k);
        return double.TryParse(s, NumberStyles.Float, Inv, out var d) ? d : null;
    }

    private static int? Int(JsonObject o, string k) => Dbl(o, k) is double d ? (int)Math.Round(d) : null;

    // ---------------------------------------------------------------- Befehle

    /// <summary>Fragt die Nachricht nur den Stand ab? Alles andere ändert etwas am Drucker.</summary>
    public static bool OnlyAsks(JsonObject msg) => msg.All(kv => kv.Key is "pushing" or "info");

    private async Task Send(JsonObject msg)
    {
        if (Config.ReadOnly && !OnlyAsks(msg)) throw new PrinterStorage.RejectedException("Für diesen Drucker ist „Nur mitlesen“ eingestellt. Befehle gehen erst mit „Mitlesen und steuern“.");
        if (!_client.IsConnected) throw new InvalidOperationException("Der Drucker ist nicht verbunden.");
        foreach (var kv in msg)
            if (kv.Value is JsonObject inner && !inner.ContainsKey("sequence_id"))
                inner["sequence_id"] = Interlocked.Increment(ref _seq).ToString(Inv);
        var payload = msg.ToJsonString();
        await _client.PublishStringAsync(RequestTopic, payload, MqttQualityOfServiceLevel.AtLeastOnce);
    }

    public override Task PushAll()
    {
        _lastPushall = DateTime.UtcNow;
        return Send(new JsonObject { ["pushing"] = new JsonObject { ["command"] = "pushall", ["version"] = 1, ["push_target"] = 1 } });
    }

    public override Task Pause() => Send(new JsonObject { ["print"] = new JsonObject { ["command"] = "pause", ["param"] = "" } });
    public override Task Resume() => Send(new JsonObject { ["print"] = new JsonObject { ["command"] = "resume", ["param"] = "" } });
    public override Task Stop() => Send(new JsonObject { ["print"] = new JsonObject { ["command"] = "stop", ["param"] = "" } });

    public override Task Speed(int level) =>
        Send(new JsonObject { ["print"] = new JsonObject { ["command"] = "print_speed", ["param"] = Math.Clamp(level, 1, 4).ToString(Inv) } });

    public override Task SetLight(bool on) =>
        Send(new JsonObject
        {
            ["system"] = new JsonObject
            {
                ["command"] = "ledctrl", ["led_node"] = "chamber_light", ["led_mode"] = on ? "on" : "off",
                ["led_on_time"] = 500, ["led_off_time"] = 500, ["loop_times"] = 0, ["interval_time"] = 0,
            },
        });

    public Task SetTray(int amsId, int trayId, string infoIdx, string colorHex, int nozzleMin, int nozzleMax, string type) =>
        Send(new JsonObject
        {
            ["print"] = new JsonObject
            {
                ["command"] = "ams_filament_setting",
                ["ams_id"] = amsId,
                ["tray_id"] = trayId,
                ["slot_id"] = trayId,
                ["tray_info_idx"] = infoIdx,
                ["tray_color"] = colorHex.TrimStart('#').ToUpperInvariant().PadRight(6, '0')[..6] + "FF",
                ["nozzle_temp_min"] = nozzleMin,
                ["nozzle_temp_max"] = nozzleMax,
                ["tray_type"] = type,
                ["setting_id"] = "",
            },
        });

    // Externe Spulen: eine (254) oder zwei (254 und 255, H2D/H3C) mit eigener Kennung
    private static int TrayIndex(int amsId, int trayId) => amsId == 255 ? (trayId is 254 or 255 ? trayId : 254) : amsId >= 128 ? amsId : amsId * 4 + trayId;

    /// <summary>Wählt ein im Drucker gespeichertes Kalibrierprofil (K-Wert) für ein Fach; -1 = Standard.</summary>
    public Task SelectCalibration(int amsId, int trayId, int caliIdx, string filamentId, string nozzle) =>
        Send(new JsonObject
        {
            ["print"] = new JsonObject
            {
                ["command"] = "extrusion_cali_sel",
                ["tray_id"] = TrayIndex(amsId, trayId),
                ["ams_id"] = amsId,
                ["slot_id"] = trayId,
                ["cali_idx"] = caliIdx,
                ["filament_id"] = filamentId,
                ["nozzle_diameter"] = nozzle,
            },
        });

    /// <summary>Setzt den K-Wert eines Fachs direkt (ältere Firmware-Form, n_coef wie Bambu Studio 1.4).</summary>
    public Task SetK(int amsId, int trayId, double k) =>
        Send(new JsonObject
        {
            ["print"] = new JsonObject
            {
                ["command"] = "extrusion_cali_set",
                ["tray_id"] = TrayIndex(amsId, trayId),
                ["k_value"] = Math.Round(k, 4),
                ["n_coef"] = 1.4,
            },
        });

    /// <summary>Überspringt Objekte im laufenden Druck (IDs aus slice_info.config der 3MF).</summary>
    public override Task SkipObjects(IEnumerable<int> ids, IReadOnlyList<string>? names = null)
    {
        var list = new JsonArray();
        foreach (var i in ids.Distinct()) list.Add(i);
        return Send(new JsonObject
        {
            ["print"] = new JsonObject { ["command"] = "skip_objects", ["obj_list"] = list, ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() },
        });
    }

    /// <summary>Zuordnung Filament → Fach in beiden Feldern des Druckauftrags. Zwei externe Spulen (H2D/H3C):
    /// 254 und 255 sind zwei Fächer und bleiben auch im alten Feld getrennt. Eine externe Spule: wie bisher
    /// 254 im alten Feld, 255 im neuen.</summary>
    /// <param name="lite">Kennung des AMS Lite am A2L: seine Fächer zählen im alten Feld 24 bis 27.</param>
    public static (JsonArray Legacy, JsonArray Mapping2) Mapping(List<(int amsId, int slotId)> mapping, bool twoExternal, int? lite = null)
    {
        var legacy = new JsonArray();
        var mapping2 = new JsonArray();
        foreach (var (amsId, slotId) in mapping)
        {
            if (amsId < 0) { legacy.Add(-1); mapping2.Add(new JsonObject { ["ams_id"] = 255, ["slot_id"] = 255 }); continue; }
            if (amsId is 254 or 255 && twoExternal) { legacy.Add(amsId); mapping2.Add(new JsonObject { ["ams_id"] = amsId, ["slot_id"] = 0 }); continue; }
            if (amsId == 255) { legacy.Add(254); mapping2.Add(new JsonObject { ["ams_id"] = 255, ["slot_id"] = 0 }); continue; }
            legacy.Add(amsId == lite ? 24 + slotId : amsId >= 128 ? amsId : amsId * 4 + slotId);
            mapping2.Add(new JsonObject { ["ams_id"] = amsId, ["slot_id"] = slotId });
        }
        return (legacy, mapping2);
    }

    /// <summary>Startet eine bereits auf den Drucker geladene 3MF-Datei.</summary>
    public Task StartProject(string remoteName, int plate, List<(int amsId, int slotId)> mapping, bool useAms,
        bool bedLeveling, bool flowCali, bool vibrationCali, bool timelapse, bool twoExternal = false, int? lite = null)
    {
        var (legacy, mapping2) = Mapping(mapping, twoExternal, lite);
        var name = Path.GetFileName(remoteName);
        return Send(new JsonObject
        {
            ["print"] = new JsonObject
            {
                ["command"] = "project_file",
                ["param"] = $"Metadata/plate_{plate}.gcode",
                ["project_id"] = "0",
                ["profile_id"] = "0",
                ["task_id"] = "0",
                ["subtask_id"] = "0",
                ["subtask_name"] = Files.Library.StripExt(name),
                ["file"] = name,
                ["url"] = "ftp:///" + remoteName.TrimStart('/'),
                ["md5"] = "",
                ["timelapse"] = timelapse,
                ["bed_type"] = "auto",
                ["bed_levelling"] = bedLeveling,
                ["bed_leveling"] = bedLeveling,
                ["flow_cali"] = flowCali,
                ["vibration_cali"] = vibrationCali,
                ["layer_inspect"] = false,
                ["use_ams"] = useAms,
                ["ams_mapping"] = legacy,
                ["ams_mapping2"] = mapping2,
            },
        });
    }

    public override async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { if (_loop != null) await _loop.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
        try { if (_client.IsConnected) await _client.DisconnectAsync(); } catch { }
        _client.Dispose();
    }
}
