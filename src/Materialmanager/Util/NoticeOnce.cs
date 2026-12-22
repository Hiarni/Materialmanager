namespace Materialmanager.Util;

/// <summary>
/// Meldet etwas einmal je Weg (Hinweis von Windows, Handy). In der Ruhezeit bleibt es offen und kommt beim nächsten Aufruf danach.
/// </summary>
public sealed class NoticeOnce
{
    private readonly HashSet<string> _shown = [], _pushed = [];

    /// <summary>Gilt schon als gemeldet (z. B. Spulen, die beim Start bereits knapp waren), außer was noch zurückgehalten war.</summary>
    public void Seed(IEnumerable<string> keys, IEnumerable<string>? held = null, IEnumerable<string>? heldPush = null)
    {
        var all = keys.ToList();
        lock (_shown)
        {
            _shown.Clear();
            _shown.UnionWith(all.Except(held ?? []));
            _pushed.Clear();
            _pushed.UnionWith(all.Except(heldPush ?? []));
        }
    }

    /// <summary>Was davon noch nicht gemeldet ist.</summary>
    public (List<string> Show, List<string> Push) Held(IEnumerable<string> current)
    {
        var now = current.ToList();
        lock (_shown) return (now.Where(x => !_shown.Contains(x)).ToList(), now.Where(x => !_pushed.Contains(x)).ToList());
    }

    /// <summary>Was ist neu zu melden? <paramref name="current"/> ist alles, was gerade gilt: was nicht mehr dabei ist, darf später erneut kommen.</summary>
    public (List<string> Show, List<string> Push) Take(IEnumerable<string> current, bool quiet, bool pushQuiet)
    {
        var now = current.ToList();
        // Mehrere Zeitgeber rufen das gleichzeitig auf
        lock (_shown) return (New(_shown, now, quiet), New(_pushed, now, pushQuiet));
    }

    private static List<string> New(HashSet<string> done, List<string> now, bool quiet)
    {
        done.IntersectWith(now);
        return quiet ? [] : now.Where(done.Add).ToList();
    }
}
