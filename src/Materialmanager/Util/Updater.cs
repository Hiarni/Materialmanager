using Materialmanager.Data;

namespace Materialmanager.Util;

/// <summary>
/// Prüft beim Start und einmal am Tag auf ein neues Release. „Automatisch“ lädt ein signiertes Update im Hintergrund
/// und tauscht die EXE erst beim Beenden; „Nur Hinweis“ meldet es nur; „Aus“ fragt nie von selbst.
/// </summary>
public sealed class Updater : IDisposable
{
    private readonly Store _store;
    private readonly HttpClient _http = AppUpdate.CreateClient();
    private readonly System.Threading.Timer _timer;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private AppRelease? _latest;
    private string? _prepared;

    public string State { get; private set; } = "idle";   // idle | checking | current | available | downloading | ready | error
    public string? Error { get; private set; }
    public DateTime? CheckedAt { get; private set; }
    public (long got, long total) Progress { get; private set; }
    public string? Latest => _latest?.VersionText;

    // ffmpeg für die Kamera: gleiche Prüfung, gleicher Modus (Automatisch lädt selbst, Nur Hinweis meldet)
    private FfmpegRelease? _ffOffer;
    public string FfState { get; private set; } = "idle";   // idle | checking | current | available | downloading | error
    public string? FfError { get; private set; }
    public (long got, long total) FfProgress { get; private set; }
    public string? FfLatest => _ffOffer is { } o && Ffmpeg.IsNewer(o, Ffmpeg.Own(false)?.Version) ? o.Build : null;

    /// <summary>Zustand hat sich geändert (für Oberfläche und Infobereich).</summary>
    public event Action? Changed;

    public Updater(Store store)
    {
        _store = store;
        if (Environment.ProcessPath is { } exe) AppUpdate.CleanupOld(exe);
        // Reste und überholte ffmpeg-Fassungen (z. B. wenn ein App-Update ein neueres mitbringt)
        _ = Task.Run(() => Ffmpeg.Prune());
        _timer = new System.Threading.Timer(_ => _ = AutoCheckAsync(), null, TimeSpan.FromSeconds(25), TimeSpan.FromHours(6));
    }

    private string Mode => _store.Read(d => d.Settings.UpdateMode);

    public object Snapshot() => new
    {
        current = AppUpdate.Current.ToString(3),
        state = State,
        latest = _latest?.VersionText,
        news = _latest?.News ?? [],
        signed = _latest?.Signed ?? false,
        canInstall = AppUpdate.CanSelfUpdate,
        checkedAt = CheckedAt?.ToString("o"),
        error = Error,
        got = Progress.got,
        total = Progress.total,
        page = (_latest?.PageUrl ?? AppUpdate.ReleasesPage).ToString(),
        ffmpeg = new
        {
            current = Ffmpeg.Own(false)?.Version,
            source = Ffmpeg.Own(false)?.Source,
            state = FfState,
            latest = FfLatest,
            error = FfError,
            got = FfProgress.got,
            total = FfProgress.total,
        },
    };

    private void SetFf(string state, string? error = null)
    {
        FfState = state;
        FfError = error is null ? null : Tr.Message(error);
        Changed?.Invoke();
    }

    /// <summary>Fragt beim Spiegel von gyan.dev nach einem neueren ffmpeg; bei „Automatisch“ wird es gleich geladen.</summary>
    public async Task CheckFfmpegAsync(bool manual)
    {
        // Gleiche Sperre wie beim Laden: eine Prüfung während eines Downloads zeigte sonst kurz einen falschen Stand
        if (Interlocked.Exchange(ref _ffBusy, 1) == 1) return;
        SetFf("checking");
        try
        {
            _ffOffer = await Ffmpeg.CheckAsync(_http);
            if (FfLatest is null) { SetFf("current"); return; }
            SetFf("available");
            var mode = _store.Read(d => d.Settings.FfmpegMode);
            if (!manual && Mode == "auto" && mode != "custom") await InstallFfmpegOnceAsync();
        }
        catch (Exception ex)
        {
            Log.Info("ffmpeg", "Prüfung: " + ex.Message);
            SetFf("error", FfErrorText(ex));
        }
        finally { Volatile.Write(ref _ffBusy, 0); }
    }

    private static string FfErrorText(Exception ex) => ex is HttpRequestException or TaskCanceledException ? "Keine Verbindung zum Download-Server." : ex.Message;

    public async Task InstallFfmpegAsync()
    {
        // Doppelklick: nur ein Download zugleich (läuft im Hintergrund, nicht mehr nur im Fenster-Thread)
        if (Interlocked.Exchange(ref _ffBusy, 1) == 1) return;
        try { await InstallFfmpegOnceAsync(); }
        finally { Volatile.Write(ref _ffBusy, 0); }
    }

    private int _ffBusy;

    private async Task InstallFfmpegOnceAsync()
    {
        try
        {
            if (_ffOffer is null) _ffOffer = await Ffmpeg.CheckAsync(_http);
            if (_ffOffer is null || FfLatest is null) { SetFf("current"); return; }
            SetFf("downloading");
            var progress = new InlineProgress<(long got, long total)>(p => { var old = FfProgress; FfProgress = p; if (Pct(old) != Pct(p)) Changed?.Invoke(); });
            await Ffmpeg.InstallAsync(_http, _ffOffer, progress);
            await Task.Run(() => Ffmpeg.Prune());
            SetFf("current");
        }
        catch (Exception ex)
        {
            Log.Info("ffmpeg", "Laden fehlgeschlagen: " + ex.Message);
            SetFf("error", FfErrorText(ex));
        }
    }

    // Fortschritt nur bei jedem neuen Prozent melden, nicht bei jedem gelesenen Block (tausende je Download)
    private static long Pct((long got, long total) p) => p.total > 0 ? p.got * 100 / p.total : p.got >> 20;

    private void Set(string state, string? error = null)
    {
        State = state;
        Error = error is null ? null : Tr.Message(error);
        Changed?.Invoke();
    }

    private async Task AutoCheckAsync()
    {
        if (Mode == "off" || State is "downloading" or "ready") return;
        // höchstens alle 20 Stunden von selbst fragen
        var last = _store.Read(d => d.Settings.UpdateCheckedAt);
        if (last is { } l && DateTime.Now - l < TimeSpan.FromHours(20) && State != "idle") return;
        await CheckAsync(manual: false);
    }

    public async Task CheckAsync(bool manual)
    {
        await CheckAppAsync(manual);
        await CheckFfmpegAsync(manual);
    }

    private async Task CheckAppAsync(bool manual)
    {
        if (!await _gate.WaitAsync(0)) return;
        try
        {
            if (State is "downloading" or "ready") return;
            Set("checking");
            try
            {
                _latest = await AppUpdate.CheckAsync(_http);
                CheckedAt = DateTime.Now;
                _store.Write(d => d.Settings.UpdateCheckedAt = CheckedAt);
                if (_latest is null || _latest.Version <= AppUpdate.Current)
                {
                    Set("current");
                    return;
                }
                Set("available");
                if (Mode == "auto" && _latest.Signed && AppUpdate.CanSelfUpdate) await PrepareLockedAsync();
            }
            catch (Exception ex)
            {
                CheckedAt = DateTime.Now;
                Log.Info("Update", ex.Message);
                // Kein Fenster, nur das Abzeichen in den Einstellungen
                Set("error", ex is HttpRequestException or TaskCanceledException ? "Keine Verbindung zu GitHub." : ex.Message);
            }
        }
        finally { _gate.Release(); }
    }

    private async Task PrepareLockedAsync()
    {
        if (_latest is null || Environment.ProcessPath is not { } exe) return;
        Set("downloading");
        try
        {
            var progress = new InlineProgress<(long got, long total)>(p => { var old = Progress; Progress = p; if (Pct(old) != Pct(p)) Changed?.Invoke(); });
            _prepared = await AppUpdate.PrepareAsync(_http, _latest, exe, progress);
            Set("ready");
        }
        catch (Exception ex)
        {
            Log.Info("Update", "Laden fehlgeschlagen: " + ex.Message);
            _prepared = null;
            Set("error", ex.Message);
        }
    }

    /// <summary>Lädt (falls nötig) und meldet, ob neu gestartet werden kann.</summary>
    public async Task<bool> InstallNowAsync()
    {
        if (!AppUpdate.CanSelfUpdate) throw new InvalidOperationException("Diese Ausgabe kann sich nicht selbst aktualisieren. Die neue Version gibt es auf der Release-Seite.");
        await _gate.WaitAsync();
        try
        {
            if (_prepared is null || !File.Exists(_prepared))
            {
                if (_latest is null || _latest.Version <= AppUpdate.Current) return false;
                if (!_latest.Signed) throw new InvalidOperationException("Dieses Update hat keine gültige Signatur und wird darum nicht installiert.");
                await PrepareLockedAsync();
            }
            _wanted = State == "ready";
            return _wanted;
        }
        finally { _gate.Release(); }
    }

    private bool _wanted;   // vom Nutzer angeklickt: gilt in jedem Modus

    /// <summary>Weg von „Automatisch“: ein schon geladenes Update nicht mehr beim Beenden einsetzen, nur noch auf Klick.
    /// Hin zu „Automatisch“: ein schon gefundenes gleich laden, die nächste Prüfung kommt erst nach Stunden.</summary>
    public async Task ModeChangedAsync()
    {
        if (Mode == "auto" ? State != "available" : _prepared is null && State != "downloading") return;
        // Lädt es gerade noch, erst das Ende abwarten
        await _gate.WaitAsync();
        try
        {
            if (Mode == "auto")
            {
                if (State == "available" && _latest is { Signed: true } && AppUpdate.CanSelfUpdate) await PrepareLockedAsync();
                return;
            }
            if (_wanted || _prepared is not { } file) return;
            _prepared = null;
            try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Info("Update", ex.Message); }
            Set("available");
        }
        finally { _gate.Release(); }
    }

    /// <summary>Beim Beenden: vorbereitete EXE an ihren Platz. Gibt true zurück, wenn getauscht wurde.</summary>
    public bool ApplyOnExit()
    {
        if (_prepared is null || !File.Exists(_prepared) || Environment.ProcessPath is not { } exe) return false;
        try
        {
            AppUpdate.Swap(exe, _prepared);
            _prepared = null;
            if (_latest is not null) AppUpdate.SyncInstalledVersion(exe, _latest.VersionText);
            Log.Info("Update", $"auf {_latest?.VersionText} getauscht");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Update", ex);
            return false;
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        _http.Dispose();
    }
}
