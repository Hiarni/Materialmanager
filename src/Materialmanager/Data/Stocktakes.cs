namespace Materialmanager.Data;

/// <summary>Laufende Inventur: Spulen eines Ortes (oder alle) der Reihe nach abhaken oder wiegen, am PC und am Handy zugleich.</summary>
public sealed class Stocktake
{
    public string StartedAt { get; set; } = Now.Iso();
    /// <summary>Leer = der ganze Bestand.</summary>
    public string Location { get; set; } = "";
    public List<StocktakeItem> Items { get; set; } = [];
}

/// <summary>Eine gefundene Spule. Before/After: Rest in Gramm vor und nach dem Wiegen.</summary>
public sealed class StocktakeItem
{
    public string SpoolId { get; set; } = "";
    public string At { get; set; } = Now.Iso();
    public bool Weighed { get; set; }
    public double Before { get; set; }
    public double After { get; set; }
    /// <summary>Lag laut Bestand woanders und wurde hierher umgetragen.</summary>
    public string? From { get; set; }
    public string? CheckedBefore { get; set; }
    /// <summary>Lag im Archiv und kam durch den Haken zurück in den Bestand.</summary>
    public bool WasArchived { get; set; }
    public bool WasKept { get; set; }
}

public static class Stocktakes
{
    public static Stocktake StartIn(AppData d, string location)
    {
        if (d.Stocktake != null) throw new InvalidOperationException("Es läuft schon eine Inventur.");
        return d.Stocktake = new Stocktake { Location = location.Trim() };
    }

    /// <summary>Spule gefunden, mit <paramref name="gross"/> zugleich gewogen.</summary>
    public static StocktakeItem CheckIn(AppData d, string spoolId, double? gross, double? tare)
    {
        var st = d.Stocktake ?? throw new InvalidOperationException("Es läuft keine Inventur.");
        var s = d.Spools.FirstOrDefault(x => x.Id == spoolId) ?? throw new InvalidOperationException("Diese Spule gibt es nicht mehr.");
        var item = st.Items.FirstOrDefault(x => x.SpoolId == spoolId);
        if (item == null) st.Items.Add(item = new StocktakeItem { SpoolId = spoolId, Before = s.Remaining, CheckedBefore = s.CheckedAt });
        if (gross != null)
        {
            // Zweimal gewogen: verglichen wird mit dem Stand vor der Inventur
            if (!item.Weighed) item.Before = s.Remaining;
            Inventory.WeighIn(d, spoolId, gross.Value, tare);
            item.Weighed = true;
        }
        item.After = s.Remaining;
        item.At = Now.Iso();
        // Aus dem Archiv aufgetaucht: sie ist ja da
        if (s.Status == "archived")
        {
            item.WasArchived = true;
            item.WasKept = s.KeptIn != null;
            Inventory.SetStatusIn(d, [s.Id], "active");
        }
        // Eine Spule im Drucker bleibt dort eingetragen
        if (st.Location.Length > 0 && !Same(s.Location, st.Location) && !d.SlotLinks.Any(l => l.SpoolId == s.Id))
        {
            item.From ??= s.Location;
            Inventory.SetLocationIn(d, [s.Id], st.Location);
        }
        s.CheckedAt = item.At;
        return item;
    }

    /// <summary>Wiegen außerhalb der Inventur-Ansicht, am PC wie am Handy: hakt nur ab, was an diesen Ort gehört, und trägt nichts um.</summary>
    public static Spool WeighIn(AppData d, string spoolId, double gross, double? tare)
    {
        if (Expected(d, d.Spools.FirstOrDefault(x => x.Id == spoolId))) CheckIn(d, spoolId, gross, tare);
        else Inventory.WeighIn(d, spoolId, gross, tare);
        return d.Spools.First(x => x.Id == spoolId);
    }

    /// <summary>Im Spulen-Editor gewogen und schon gespeichert: ebenfalls gefunden. Ort und Status bleiben, wie sie dort stehen.</summary>
    public static void WeighedIn(AppData d, Spool s, double before)
    {
        if (s.Status == "archived" || !Expected(d, s)) return;
        var item = d.Stocktake!.Items.FirstOrDefault(x => x.SpoolId == s.Id);
        if (item == null) d.Stocktake.Items.Add(item = new StocktakeItem { SpoolId = s.Id, CheckedBefore = s.CheckedAt });
        if (!item.Weighed) item.Before = before;
        (item.Weighed, item.After, item.At) = (true, s.Remaining, Now.Iso());
        s.CheckedAt = item.At;
    }

    private static bool Expected(AppData d, Spool? s) =>
        s != null && d.Stocktake is { } st && (st.Location.Length == 0 || Same(s.Location, st.Location) || st.Items.Any(i => i.SpoolId == s.Id));

    /// <summary>Haken zurück. Eine gewogene Restmenge bleibt, sie ist gemessen.</summary>
    public static void UncheckIn(AppData d, string spoolId)
    {
        if (d.Stocktake?.Items.FirstOrDefault(x => x.SpoolId == spoolId) is not { } item) return;
        d.Stocktake.Items.Remove(item);
        if (d.Spools.FirstOrDefault(x => x.Id == spoolId) is not { } s) return;
        s.CheckedAt = item.CheckedBefore;
        if (item.From != null && Same(s.Location, d.Stocktake.Location)) Inventory.SetLocationIn(d, [s.Id], item.From);
        if (!item.WasArchived) return;
        // Falsche Nummer getippt: zurück ins Archiv, und die leere Spule zählt nicht doppelt
        if (s.Status == "empty" && !item.WasKept) Shopping.UnkeepIn(d, s);
        Inventory.SetStatusIn(d, [s.Id], "archived");
    }

    /// <param name="archive">Nicht gefundene Spulen, die ins Archiv sollen.</param>
    public static void FinishIn(AppData d, IReadOnlyCollection<string> archive)
    {
        if (d.Stocktake is not { } st) return;
        var gone = archive.Where(id => st.Items.All(i => i.SpoolId != id)).ToList();
        foreach (var s in d.Spools.Where(x => gone.Contains(x.Id))) Inventory.AddLog(s, "Bei der Inventur nicht gefunden");
        Inventory.SetStatusIn(d, gone, "archived");
        d.Stocktake = null;
    }

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
