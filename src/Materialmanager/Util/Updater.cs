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

    /// <summary>Zustand hat sich geändert (für Oberfläche und Infobereich).</summary>
    public event Action? Changed;

    public Updater(Store store)
    {
        _store = store;
        if (Environment.ProcessPath is { } exe) AppUpdate.CleanupOld(exe);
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
    };

    private void Set(string state, string? error = null)
    {
        State = state;
        Error = error;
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
            var progress = new Progress<(long got, long total)>(p => { Progress = p; Changed?.Invoke(); });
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
            return State == "ready";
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
