using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Files;

namespace Materialmanager.Printer;

/// <summary>Was ein Drucker über seine Verbindung kann. Die Oberfläche zeigt nur, was davon geht.</summary>
public sealed class PrinterCaps
{
    /// <summary>Nimmt Befehle an. false = nur mitlesen: kein Start, keine Pause, kein Abbrechen.</summary>
    public bool Control { get; set; } = true;
    /// <summary>Licht lässt sich schalten.</summary>
    public bool Light { get; set; }
    /// <summary>levels = vier Stufen (Bambu), percent = frei in Prozent, none = nicht steuerbar.</summary>
    public string Speed { get; set; } = "none";
    /// <summary>Einzelne Objekte lassen sich überspringen.</summary>
    public bool Skip { get; set; }
    /// <summary>Der Drucker meldet, was in seinen Fächern liegt (AMS). Sonst ordnet man die Spulen hier zu.</summary>
    public bool Ams { get; set; }
    /// <summary>Vermessen, Kalibrieren und Zeitraffer beim Start wählbar.</summary>
    public bool StartOptions { get; set; }
    /// <summary>Dateiendungen, die er druckt.</summary>
    public List<string> Files { get; set; } = [];
}

/// <summary>Kamera, die der Drucker (oder der Nutzer) als Adresse nennt.</summary>
public sealed record CameraSource(string? StreamUrl, string? SnapshotUrl, int Rotate = 0, bool FlipH = false, bool FlipV = false, Func<string, CancellationToken, Task<HttpResponseMessage>>? Open = null);

/// <summary>Verbrauch und Vorschaubild eines Drucks, wie der Drucker sie kennt.</summary>
public sealed record PrintDetails(List<FilamentUse> Filaments, byte[]? Thumb);

/// <summary>Verbindung zu einem Drucker, unabhängig vom Hersteller. <see cref="Create"/> wählt die passende.</summary>
public abstract class PrinterLink(PrinterConfig cfg) : IAsyncDisposable
{
    public PrinterConfig Config { get; } = cfg;
    /// <summary>off | connecting | online | error</summary>
    public string Link { get; private set; } = "off";
    public string? LinkError { get; private set; }
    public DateTime? LastSeen { get; protected set; }

    public event Action<PrinterLink>? Updated;
    /// <summary>Jede Meldung im Wortlaut (Druckertest, Mitschnitt).</summary>
    public event Action<PrinterLink, string>? Received;

    public static PrinterLink Create(PrinterConfig cfg) => cfg.Kind switch
    {
        "moonraker" => new MoonrakerPrinter(cfg),
        "prusalink" => new PrusaLinkPrinter(cfg),
        "octoprint" => new OctoPrintPrinter(cfg),
        _ => new BambuPrinter(cfg),
    };

    protected void SetLink(string link, string? err)
    {
        if (Link == link && LinkError == err) return;
        Link = link;
        LinkError = err;
        Updated?.Invoke(this);
    }

    protected void RaiseUpdated() => Updated?.Invoke(this);

    protected void RaiseReceived(string text)
    {
        try { Received?.Invoke(this, text); }
        catch (Exception ex) { Log.Error("Mitschnitt", ex); }
    }

    public abstract void Start();
    public abstract PrinterStatus Status();
    public abstract JsonObject RawSnapshot();
    /// <summary>Den ganzen Stand neu anfordern.</summary>
    public abstract Task PushAll();
    public abstract Task Pause();
    public abstract Task Resume();
    public abstract Task Stop();

    private static InvalidOperationException NotHere() => new("Das kann dieser Drucker über seine Verbindung nicht.");

    /// <summary>Stufe 1 bis 4 (Bambu) oder Prozent, je nach <see cref="PrinterCaps.Speed"/>.</summary>
    public virtual Task Speed(int value) => throw NotHere();
    public virtual Task SetLight(bool on) => throw NotHere();
    /// <param name="names">Namen dazu, wie sie dem Nutzer gezeigt wurden.</param>
    public virtual Task SkipObjects(IEnumerable<int> ids, IReadOnlyList<string>? names = null) => throw NotHere();

    /// <summary>Objekte des laufenden Drucks, wenn der Drucker sie selbst nennt; sonst null (dann aus der Datei).</summary>
    public virtual List<PlateObject>? Objects() => null;
    /// <summary>Verbrauch einer Datei auf dem Drucker, wenn er ihn selbst kennt; sonst null.</summary>
    public virtual Task<PrintDetails?> Details(string gcodeFile, CancellationToken ct = default) => Task.FromResult<PrintDetails?>(null);
    /// <summary>Eine schon hochgeladene Datei drucken.</summary>
    public virtual Task StartFile(string remote) => throw NotHere();

    /// <summary>Selbst eingetragene Kameraadresse: ihre Art, sonst null.</summary>
    protected string? OwnCamera => Config.Camera != "url" ? null : Config.CameraUrl.Trim() is not { Length: > 0 } u ? "none"
        : u.StartsWith("rtsp", StringComparison.OrdinalIgnoreCase) ? "rtsp" : "http";

    /// <summary>rtsp (braucht ffmpeg) | jpeg (Bambu P1/A1) | http | none</summary>
    public abstract string CameraKind { get; }
    public virtual CameraSource? Camera => Config.Camera == "url" ? new(Config.CameraUrl.Trim(), null) : null;
    public CameraStream OpenCamera(string? ffmpeg, string? recordPath = null) => new(Config, CameraKind, ffmpeg, recordPath, Camera);

    public abstract ValueTask DisposeAsync();
}
