using System.Collections.Concurrent;

namespace Materialmanager.Util;

/// <summary>
/// Langsames Nachsehen (NAS schläft) außerhalb des Aufrufers: angestoßen beim ersten Fragen, das Ergebnis gibt es bei einem späteren.
/// Nach <paramref name="giveUp"/> geht es ohne Ergebnis weiter.
/// </summary>
public sealed class SlowLookup(TimeSpan patience, TimeSpan giveUp)
{
    private readonly ConcurrentDictionary<string, (string What, Task<string?> Look, DateTime At)> _running = new();

    /// <summary>false = läuft noch, später wieder fragen. true = <paramref name="found"/> gilt (null: nichts gefunden oder aufgegeben).</summary>
    public bool Ready(string key, string what, Func<string?> look, DateTime now, out string? found)
    {
        found = null;
        if (!_running.TryGetValue(key, out var r) || r.What != what)
            _running[key] = r = (what, Task.Run(() => { try { return look(); } catch (Exception ex) { Log.Info("Suche", ex.Message); return null; } }), now);
        if (r.Look.Wait(patience)) found = r.Look.Result;
        else if (now - r.At < giveUp) return false;
        _running.TryRemove(key, out _);
        return true;
    }

    /// <summary>Nicht mehr gebraucht: ein liegen gebliebenes Ergebnis gälte sonst beim nächsten Mal als frisch.</summary>
    public void Forget(string key) => _running.TryRemove(key, out _);
}
