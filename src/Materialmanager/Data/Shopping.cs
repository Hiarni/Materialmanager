namespace Materialmanager.Data;

/// <summary>Einkaufsliste und leere Spulen: eintragen, bestellen, gekauft in den Bestand übernehmen.</summary>
public sealed class Shopping
{
    private static readonly string[] Priorities = ["high", "normal", "low"];
    private static readonly string[] States = ["open", "ordered", "bought"];
    private static readonly string[] Kinds = ["plastic", "cardboard", "other"];
    private readonly Store _store;

    public Shopping(Store store) => _store = store;

    // ---------------------------------------------------------------- Einkaufsliste

    public ShoppingItem Save(ShoppingItem input) => _store.Write(d => SaveIn(d, input));

    public static ShoppingItem SaveIn(AppData d, ShoppingItem input)
    {
        Normalize(input);
        var existing = d.Shopping.FirstOrDefault(x => x.Id == input.Id);
        if (existing != null)
        {
            input.CreatedAt = existing.CreatedAt;
            input.OrderedAt = input.Status == "open" ? null : existing.OrderedAt ?? (input.Status == "ordered" ? Now.Iso() : null);
            input.BoughtAt = input.Status == "bought" ? existing.BoughtAt ?? Now.Iso() : null;
            d.Shopping[d.Shopping.IndexOf(existing)] = input;
            return input;
        }
        // Dasselbe Filament steht schon offen auf der Liste: Menge erhöhen statt einen zweiten Eintrag
        // Nichts von der neuen Eingabe geht verloren: leere Felder füllen, Notizen anhängen, die höhere Wichtigkeit gilt
        if (input.Status == "open" && d.Shopping.FirstOrDefault(x => x.Status == "open" && Same(x, input)) is { } twin)
        {
            twin.Quantity = Math.Clamp(twin.Quantity + input.Quantity, 1, 99);
            twin.Price ??= input.Price;
            if (twin.ShopUrl.Length == 0) twin.ShopUrl = input.ShopUrl;
            if (twin.Shop.Length == 0) twin.Shop = input.Shop;
            if (twin.Article.Length == 0) twin.Article = input.Article;
            if (input.Notes.Length > 0 && !twin.Notes.Contains(input.Notes, StringComparison.OrdinalIgnoreCase))
                twin.Notes = twin.Notes.Length == 0 ? input.Notes : twin.Notes + "\n" + input.Notes;
            if (Array.IndexOf(Priorities, input.Priority) < Array.IndexOf(Priorities, twin.Priority)) twin.Priority = input.Priority;
            twin.FromSpoolId ??= input.FromSpoolId;
            return twin;
        }
        input.CreatedAt = Now.Iso();
        input.OrderedAt = input.Status == "ordered" ? Now.Iso() : null;
        input.BoughtAt = input.Status == "bought" ? Now.Iso() : null;
        d.Shopping.Add(input);
        return input;
    }

    /// <summary>Gleiches Filament: Marke, Sorte, Variante, alle Farben, Art (Spule/Refill), Gewicht und Durchmesser.</summary>
    public static bool Same(ShoppingItem a, ShoppingItem b) =>
        Eq(a.Brand, b.Brand) && Eq(a.Material, b.Material) && Eq(a.Variant, b.Variant) && Eq(a.ColorName, b.ColorName)
        && a.Mount == b.Mount && Math.Abs(a.NetWeight - b.NetWeight) < 0.5 && Math.Abs(a.Diameter - b.Diameter) < 0.01
        && a.Colors.SequenceEqual(b.Colors, StringComparer.OrdinalIgnoreCase);

    private static bool Eq(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    public void Delete(List<string> ids) => _store.Write(d => d.Shopping.RemoveAll(x => ids.Contains(x.Id)));

    public void SetStatus(List<string> ids, string status)
    {
        if (!States.Contains(status)) throw new InvalidOperationException("Unbekannter Zustand.");
        _store.Write(d =>
        {
            foreach (var x in d.Shopping.Where(x => ids.Contains(x.Id)))
            {
                x.Status = status;
                x.OrderedAt = status == "open" ? null : x.OrderedAt ?? Now.Iso();
                x.BoughtAt = status == "bought" ? x.BoughtAt ?? Now.Iso() : null;
            }
        });
    }

    /// <summary>Neuer Eintrag nach dem Vorbild einer Spule aus dem Bestand (Nachkaufen).</summary>
    public static ShoppingItem FromSpool(Spool s) => new()
    {
        Brand = s.Brand, Material = s.Material, Variant = s.Variant, ColorName = s.ColorName, Colors = [.. s.Colors],
        Mount = s.Mount, NetWeight = s.NetWeight, Diameter = s.Diameter, Price = s.Price, Shop = s.Shop, ShopUrl = s.ShopUrl,
        FromSpoolId = s.Id,
    };

    public ShoppingItem AddFromSpool(string spoolId, int quantity) => _store.Write(d =>
    {
        var s = d.Spools.FirstOrDefault(x => x.Id == spoolId) ?? throw new InvalidOperationException("Diese Spule gibt es nicht mehr.");
        var item = FromSpool(s);
        item.Quantity = Math.Clamp(quantity, 1, 99);
        return SaveIn(d, item);
    });

    /// <summary>Gekauft: so viele Spulen wie bestellt in den Bestand. Refills nehmen, wenn gewünscht, je eine leere
    /// Mehrwegspule (deren Gewicht gilt dann als Spulengewicht).</summary>
    public List<Spool> Buy(string id, string location, bool useEmpty, double? catalogWeight = null) => _store.Write(d => BuyIn(d, id, location, useEmpty, catalogWeight));

    /// <param name="catalogWeight">Leergewicht der Marke laut Filament-Liste, wenn es eines gibt.</param>
    public static List<Spool> BuyIn(AppData d, string id, string location, bool useEmpty, double? catalogWeight = null)
    {
        var item = d.Shopping.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("Diesen Eintrag gibt es nicht mehr.");
        if (item.Status == "bought") throw new InvalidOperationException("Dieser Eintrag ist schon in den Bestand übernommen.");
        // Vorbild nur, wenn es noch dasselbe Filament ist (im Eintrag kann inzwischen ein anderes gewählt sein)
        var model = item.FromSpoolId != null ? d.Spools.FirstOrDefault(x => x.Id == item.FromSpoolId && Eq(x.Brand, item.Brand) && Eq(x.Material, item.Material)) : null;
        var made = new List<Spool>();
        for (var i = 0; i < item.Quantity; i++)
        {
            var s = new Spool
            {
                Brand = item.Brand, Material = item.Material, Variant = item.Variant, ColorName = item.ColorName, Colors = [.. item.Colors],
                Mount = item.Mount, NetWeight = item.NetWeight, Remaining = item.NetWeight, Diameter = item.Diameter, Price = item.Price,
                Shop = item.Shop, ShopUrl = item.ShopUrl, PurchaseDate = DateTime.Now.ToString("yyyy-MM-dd"),
                Location = location.Trim(),
                SpoolWeight = d.Settings.BrandSpoolWeights.FirstOrDefault(kv => Eq(kv.Key, item.Brand)) is { Value: > 0 } learned ? learned.Value
                    : item.Mount == "spool" && catalogWeight is > 0 and < 5000 ? catalogWeight.Value : d.Settings.DefaultSpoolWeight,
            };
            // Nachkauf: Temperaturen, Dichte, Flussrate und Spulengewicht wie bei der alten Spule
            if (model != null)
            {
                // Ein Refill saß auf einer fremden Mehrwegspule: ihr Gewicht gilt nicht für die Spule mit Spulenkörper (und umgekehrt)
                if (model.Mount == item.Mount) s.SpoolWeight = model.SpoolWeight;
                s.NozzleMin = model.NozzleMin; s.NozzleMax = model.NozzleMax;
                s.BedTemp = model.BedTemp; s.Density = model.Density; s.FlowRatio = model.FlowRatio;
                // Die alte Spule steckt meist im AMS, die neue liegt verpackt im Regal
                if (s.Location.Length == 0 && !string.Equals(model.Location, "AMS", StringComparison.OrdinalIgnoreCase)) s.Location = model.Location;
            }
            var note = "Angelegt aus der Einkaufsliste";
            if (s.Mount == "refill" && useEmpty && TakeEmpty(d, s.Brand) is { } empty)
            {
                s.SpoolWeight = empty.Weight;
                s.EmptyFrom = empty.Id;
                note = "Angelegt aus der Einkaufsliste, auf eine leere Mehrwegspule gesetzt";
            }
            Inventory.NormalizeSpool(s);
            // Das Leergewicht hat hier niemand gemessen oder eingetippt: nicht als Gewicht der Marke merken
            made.Add(Inventory.AddNewIn(d, s, note, learnWeight: false));
        }
        item.Status = "bought";
        item.OrderedAt ??= Now.Iso();
        item.BoughtAt = Now.Iso();
        if (!d.Settings.ShoppingKeepBought) d.Shopping.Remove(item);
        return made;
    }

    /// <summary>Eine leere Mehrwegspule für ein Refill nehmen: gleiche Marke zuerst, sonst eine von Bambu Lab oder eine ohne Marke.
    /// Leere Spulen anderer Marken zählen für deren eigene Refills.</summary>
    public static EmptySpool? TakeEmpty(AppData d, string brand)
    {
        var pick = d.EmptySpools.FirstOrDefault(e => e.Reusable && e.Count > 0 && Eq(e.Brand, brand))
                   ?? d.EmptySpools.FirstOrDefault(e => e.Reusable && e.Count > 0 && FitsAll(e));
        if (pick == null) return null;
        pick.Count--;
        pick.UpdatedAt = Now.Iso();
        return pick;
    }

    private static bool FitsAll(EmptySpool e) => string.IsNullOrWhiteSpace(e.Brand) || IsBambu(e.Brand);
    private static bool IsBambu(string brand) => brand.Contains("bambu", StringComparison.OrdinalIgnoreCase);

    private static void Normalize(ShoppingItem x)
    {
        x.Brand = x.Brand.Trim(); x.Material = x.Material.Trim(); x.Variant = x.Variant.Trim(); x.ColorName = x.ColorName.Trim();
        x.Shop = x.Shop.Trim(); x.Article = x.Article.Trim(); x.Notes = x.Notes.Trim();
        x.Colors = x.Colors.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim().ToUpperInvariant()).Take(6).ToList();
        if (x.Colors.Count == 0) x.Colors.Add("#FFFFFF");
        if (x.Mount is not ("spool" or "refill")) x.Mount = "spool";
        if (!Priorities.Contains(x.Priority)) x.Priority = "normal";
        if (!States.Contains(x.Status)) x.Status = "open";
        x.Quantity = Math.Clamp(x.Quantity, 1, 99);
        if (x.NetWeight <= 0 || x.NetWeight > 50_000) x.NetWeight = 1000;
        if (x.Diameter is not (> 0 and < 10)) x.Diameter = 1.75;
        if (x.Price is < 0 or > 100_000) x.Price = null;
        x.ShopUrl = SafeUrl(x.ShopUrl);
    }

    /// <summary>Nur http(s): ein Link wird per Klick geöffnet, „file:“ oder „ms-…“ dürfen da nicht hinein.</summary>
    public static string SafeUrl(string url)
    {
        url = url.Trim();
        if (url.Length == 0) return "";
        if (!url.Contains("://")) url = "https://" + url;
        return Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) ? u.AbsoluteUri : "";
    }

    // ---------------------------------------------------------------- Leere Spulen

    public EmptySpool SaveEmpty(EmptySpool input, int? openedCount = null) => _store.Write(d => SaveEmptyIn(d, input, openedCount));

    /// <param name="openedCount">Anzahl beim Öffnen des Fensters. Unverändert: behalten, was das Programm inzwischen gezählt hat.</param>
    public static EmptySpool SaveEmptyIn(AppData d, EmptySpool input, int? openedCount = null)
    {
        input.Name = input.Name.Trim(); input.Brand = input.Brand.Trim(); input.Location = input.Location.Trim(); input.Notes = input.Notes.Trim();
        if (!Kinds.Contains(input.Kind)) input.Kind = "plastic";
        input.Count = Math.Clamp(input.Count, 0, 9999);
        if (input.Weight is < 0 or > 5000) input.Weight = 250;
        input.UpdatedAt = Now.Iso();
        var existing = d.EmptySpools.FirstOrDefault(x => x.Id == input.Id);
        if (existing != null && input.Count == openedCount) input.Count = existing.Count;
        if (existing != null) d.EmptySpools[d.EmptySpools.IndexOf(existing)] = input;
        else d.EmptySpools.Add(input);
        return input;
    }

    public void DeleteEmpty(List<string> ids) => _store.Write(d => d.EmptySpools.RemoveAll(x => ids.Contains(x.Id)));

    public EmptySpool AdjustEmpty(string id, int delta) => _store.Write(d =>
    {
        var e = d.EmptySpools.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("Diesen Eintrag gibt es nicht mehr.");
        e.Count = Math.Clamp(e.Count + delta, 0, 9999);
        e.UpdatedAt = Now.Iso();
        return e;
    });

    /// <summary>Eine leer gedruckte Spule aufheben: zählt bei den leeren Spulen ihrer Marke und ihres Gewichts mit.</summary>
    public EmptySpool KeepEmptyFrom(string spoolId) => _store.Write(d => KeepEmptyIn(d, spoolId));

    public static EmptySpool KeepEmptyIn(AppData d, string spoolId)
    {
        var s = d.Spools.FirstOrDefault(x => x.Id == spoolId) ?? throw new InvalidOperationException("Diese Spule gibt es nicht mehr.");
        // Schon aufgehoben oder archiviert (Doppelklick): nicht noch einmal zählen
        if (s.Status == "archived") throw new InvalidOperationException("Diese Spule ist schon archiviert.");
        // Beim Leerwerden schon mitgezählt: nur noch archivieren
        var e = d.EmptySpools.FirstOrDefault(x => x.Id == s.KeptIn) ?? AddEmptyOf(d, s);
        // Die Spule ist verbraucht: aus dem Bestand ins Archiv, und aus dem AMS-Fach (sonst bucht der nächste Druck auf sie)
        s.Status = "archived";
        s.UpdatedAt = Now.Iso();
        d.SlotLinks.RemoveAll(l => l.SpoolId == s.Id);
        Inventory.AddLog(s, "Archiviert, leere Spule aufgehoben");
        return e;
    }

    /// <summary>Eine Spule ist leer geworden: zählt von selbst mit, einmal je Spule.</summary>
    public static void CountEmptyIn(AppData d, Spool s)
    {
        if (d.Settings.CountEmptySpools && s.KeptIn == null) AddEmptyOf(d, s);
    }

    private static EmptySpool AddEmptyOf(AppData d, Spool s)
    {
        // Zuerst die Mehrwegspule, von der das Refill kam
        var e = (s.EmptyFrom != null ? d.EmptySpools.FirstOrDefault(x => x.Id == s.EmptyFrom) : null) ?? EntryFor(d, s.Brand, s.SpoolWeight);
        e.Count = Math.Min(e.Count + 1, 9999);
        e.UpdatedAt = Now.Iso();
        s.EmptyFrom = null;   // zurückgezählt, eine spätere Änderung an der Spule darf es nicht noch einmal tun
        s.KeptIn = e.Id;
        return e;
    }

    /// <summary>Der Eintrag für leere Spulen einer Marke: gleiches Gewicht zuerst, sonst das nächstliegende. Ein paar Gramm
    /// Unterschied vom Wiegen machen keine neue Sorte auf. Als „passt nicht für Refills“ eingetragene gelten beim
    /// automatischen Zählen auch (eine Pappspule bleibt eine), mit <paramref name="forRefill"/> nicht.</summary>
    private static EmptySpool EntryFor(AppData d, string brand, double weight, bool forRefill = false)
    {
        weight = Math.Round(weight);
        var e = d.EmptySpools.Where(x => Eq(x.Brand, brand) && Math.Abs(x.Weight - weight) <= 15 && (x.Reusable || !forRefill))
            .OrderBy(x => Math.Abs(x.Weight - weight)).ThenByDescending(x => x.Reusable).FirstOrDefault();
        if (e != null) return e;
        e = new EmptySpool
        {
            Brand = brand.Trim(), Weight = weight, Count = 0, Reusable = true,
            // Feste Namen übersetzt die Oberfläche, der Markenname kommt gleich in der eingestellten Sprache
            Name = IsBambu(brand) ? "Bambu Lab Mehrwegspule" : brand.Trim().Length > 0 ? Util.Tr.T($"{brand.Trim()} Spule", $"{brand.Trim()} spool") : "Leere Spule",
        };
        d.EmptySpools.Add(e);
        return e;
    }

    /// <summary>Von Hand gezählt für eine Marke, die noch keinen Eintrag hat.</summary>
    public EmptySpool AddEmptyBrand(string brand, double weight) => _store.Write(d => AddEmptyBrandIn(d, brand, weight));

    public static EmptySpool AddEmptyBrandIn(AppData d, string brand, double weight)
    {
        var e = EntryFor(d, brand, weight is > 0 and <= 5000 ? weight : 250, forRefill: true);
        e.Count = Math.Min(e.Count + 1, 9999);
        e.UpdatedAt = Now.Iso();
        return e;
    }

    /// <summary>Wieder etwas auf der Spule oder zurück aus dem Archiv: ihre leere Spule ist wieder in Gebrauch, nicht mehr übrig.</summary>
    public static void UnkeepIn(AppData d, Spool s)
    {
        if (s.KeptIn is not { } id) return;
        s.KeptIn = null;
        if (d.EmptySpools.FirstOrDefault(x => x.Id == id) is not { } e) return;
        e.Count = Math.Max(0, e.Count - 1);
        e.UpdatedAt = Now.Iso();
        if (s.Mount == "refill") s.EmptyFrom = id;
    }
}
