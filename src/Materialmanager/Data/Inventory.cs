namespace Materialmanager.Data;

/// <summary>Spulenbestand: Anlegen, Ändern, Verbrauch buchen, Wiegen.</summary>
public sealed class Inventory
{
    private readonly Store _store;

    public Inventory(Store store) => _store = store;

    /// <param name="baseRemaining">Restmenge, die der Bearbeiten-Dialog beim Öffnen hatte. Hat der Nutzer sie nicht
    /// geändert, bleibt die aktuelle Restmenge stehen, damit inzwischen gebuchter Verbrauch nicht verloren geht.</param>
    public Spool Save(Spool input, double? baseRemaining = null, Spool? opened = null, bool useEmpty = false, bool weighed = false, bool weightTyped = false) =>
        _store.Write(d => SaveIn(d, input, baseRemaining, opened, useEmpty, weighed, weightTyped));

    public static Spool SaveIn(AppData d, Spool input, double? baseRemaining = null, Spool? opened = null, bool useEmpty = false, bool weighed = false, bool weightTyped = false)
    {
        var existing = d.Spools.FirstOrDefault(s => s.Id == input.Id);
        if (existing != null && baseRemaining is double b && Math.Abs(input.Remaining - b) < 0.05)
        {
            // Gewogen gilt die Waage, auch wenn zufällig dieselbe Zahl herauskommt
            if (!weighed) input.Remaining = existing.Remaining;
            input.LastUsedAt = existing.LastUsedAt;
        }
        if (existing != null && opened != null)
        {
            KeepAppChanges(input, opened, existing);
            // Am Handy mit anderem Leergewicht gewogen, während der Editor offen war (im Editor gewogen gilt dessen Gewicht)
            if (!weighed && input.SpoolWeight == opened.SpoolWeight) input.SpoolWeight = existing.SpoolWeight;
        }
        Normalize(input, existing?.Remaining ?? 0);
        input.UpdatedAt = Now.Iso();
        // Schon leer angelegt (z. B. aus einer Liste eingelesen): nicht als knappe Spule im Bestand führen
        if (existing == null && input.Status == "active" && input.Remaining <= 0.5) input.Status = "empty";
        if (existing == null)
            return AddNewIn(d, input, useEmpty && TakeEmptyFor(d, input) ? "Angelegt, auf eine leere Mehrwegspule gesetzt" : null, weightTyped: weightTyped);
        var idx = d.Spools.IndexOf(existing);
        input.CreatedAt = existing.CreatedAt;
        input.Number = existing.Number;
        // Trocknungen und Verlauf schreibt nur das Programm; die Oberfläche kann einen älteren Stand schicken
        input.Dryings = existing.Dryings;
        input.Log = existing.Log;
        input.KeptIn = existing.KeptIn;
        input.CheckedAt = existing.CheckedAt;
        // Auf welcher Mehrwegspule ein Refill sitzt, weiß nur das Programm (leer gezählt, während der Editor offen war)
        if (input.Mount == "refill") input.EmptyFrom = existing.EmptyFrom;
        if (!string.Equals(existing.Location, input.Location, StringComparison.Ordinal)) AddLog(input, LocationText(input.Location));
        // Gewogen zählt auch ohne Unterschied: ein noch offener Druck ist darin schon enthalten (BookIn sucht den Eintrag)
        var changed = Math.Abs(existing.Remaining - input.Remaining) > 0.05;
        if (weighed || changed)
        {
            d.Usage.Add(new UsageEntry { SpoolId = input.Id, Grams = Math.Round(existing.Remaining - input.Remaining, 1), Kind = weighed ? "weigh" : "manual", Note = weighed ? $"Gewogen: {input.Remaining + input.SpoolWeight:0} g brutto" : "Restmenge geändert" });
            if (changed) input.LastUsedAt = Now.Iso();
        }
        if (existing.Status != input.Status) AddLog(input, StatusText(input.Status));
        AutoStatus(d, input, count: false);
        d.Spools[idx] = input;
        if (input.Status != existing.Status && input.Status == "active") Shopping.UnkeepIn(d, input);
        // Doch kein Refill: die dafür abgezogene Mehrwegspule ist wieder da (archiviert: beim Aufheben schon zurückgezählt)
        if (existing.Status != "archived" && existing.EmptyFrom is { } from && input.EmptyFrom == null && d.EmptySpools.FirstOrDefault(e => e.Id == from) is { } back)
        {
            back.Count++;
            back.UpdatedAt = Now.Iso();
        }
        // Nachträglich als Refill eingetragen: wie beim Anlegen eine leere Mehrwegspule nehmen
        else if (existing.Mount != "refill" && input.Status != "archived" && d.Settings.RefillUsesEmpty && TakeEmptyFor(d, input)
            && Math.Abs(existing.SpoolWeight - input.SpoolWeight) < 0.05)
            input.SpoolWeight = d.EmptySpools.First(e => e.Id == input.EmptyFrom).Weight;
        // Erst nach dem Abgleich oben: beim Zählen geht die Mehrwegspule des Refills zurück
        if (existing.Status != "empty" && input.Status == "empty") Shopping.CountEmptyIn(d, input);
        // Nur ein im Editor geändertes Gewicht sagt etwas über die Spulen der Marke
        if (Math.Abs(existing.SpoolWeight - input.SpoolWeight) > 0.05)
            LearnBrandWeight(d, input);
        if (weighed) Stocktakes.WeighedIn(d, input, existing.Remaining);
        SyncBrands(d);
        return input;
    }

    /// <summary>Was das Programm geändert hat, während der Editor offen war (ins AMS gesteckt, leer gebucht, K-Wert gelernt),
    /// bleibt stehen, solange man das Feld im Editor nicht selbst geändert hat.</summary>
    public static void KeepAppChanges(Spool input, Spool opened, Spool existing)
    {
        if (input.Location == opened.Location) input.Location = existing.Location;
        if (input.OpenedAt == opened.OpenedAt) input.OpenedAt = existing.OpenedAt;
        if (input.DriedAt == opened.DriedAt) input.DriedAt = existing.DriedAt;
        if (input.Status == opened.Status) input.Status = existing.Status;
        static string Key(PaEntry e) => e.PrinterId + "|" + e.Nozzle + "|" + e.Extruder;
        var touched = opened.Pa.Select(Key).Concat(input.Pa.Select(Key)).ToHashSet();
        var same = opened.Pa.Count == input.Pa.Count && opened.Pa.Zip(input.Pa).All(x => Key(x.First) == Key(x.Second) && x.First.K == x.Second.K);
        if (same) input.Pa = existing.Pa;
        // Im Editor geändert: die eigene Liste, dazu neu gelernte Werte für andere Drucker oder Düsen
        else input.Pa.AddRange(existing.Pa.Where(e => !touched.Contains(Key(e))));
    }

    /// <summary>Ein neues, volles Refill kommt auf eine leere Mehrwegspule: die fehlt dann bei den leeren Spulen. Ein angebrochenes
    /// sitzt schon auf einer, die dort nicht mitgezählt ist.</summary>
    public static bool TakeEmptyFor(AppData d, Spool s)
    {
        if (s.Mount != "refill" || s.EmptyFrom != null || s.Remaining < s.NetWeight) return false;
        if (Shopping.TakeEmpty(d, s.Brand) is not { } empty) return false;
        s.EmptyFrom = empty.Id;
        return true;
    }

    private static void LearnBrandWeight(AppData d, Spool s)
    {
        // Ein Refill sitzt auf einer fremden Mehrwegspule: deren Gewicht sagt nichts über die Spulen der Marke
        if (s.Mount != "refill" && !string.IsNullOrWhiteSpace(s.Brand) && s.SpoolWeight > 0 && !d.Settings.BrandSpoolWeights.ContainsKey(s.Brand))
            d.Settings.BrandSpoolWeights[s.Brand.Trim()] = s.SpoolWeight;
    }

    /// <summary>Legt eine neue Spule an (Nummer, Verlauf, Marke lernen). Normalisiert muss sie schon sein.</summary>
    public static Spool AddNewIn(AppData d, Spool input, string? logText = null, bool learnWeight = true, bool weightTyped = false)
    {
        if (input.Number <= 0 || d.Spools.Any(s => s.Number == input.Number)) input.Number = d.NextSpoolNumber++;
        else d.NextSpoolNumber = Math.Max(d.NextSpoolNumber, input.Number + 1);
        input.CreatedAt = input.UpdatedAt = Now.Iso();
        input.Log = [new SpoolEvent { Text = logText ?? "Angelegt" + (input.Location.Length > 0 ? $" ({input.Location})" : "") }];
        d.Spools.Add(input);
        // Der unveränderte Standardwert sagt nichts über die Marke und verdrängte sonst das Gewicht aus der Filament-Liste
        if (learnWeight && (weightTyped || Math.Abs(input.SpoolWeight - d.Settings.DefaultSpoolWeight) > 0.05)) LearnBrandWeight(d, input);
        SyncBrands(d);
        return input;
    }

    public static void NormalizeSpool(Spool s) => Normalize(s);

    /// <summary>Höchster Rest: etwas über dem Nettogewicht, aber nie unter dem schon gespeicherten. Hat jemand mehr gewogen
    /// (Nettogewicht zu klein eingetragen), galt sonst das Gekappte beim nächsten Speichern als Verbrauch.</summary>
    private static double Cap(double netWeight, double before) => Math.Max(netWeight * 1.5, before);

    private static void Normalize(Spool s, double before = 0)
    {
        if (s.Mount is not ("spool" or "refill")) s.Mount = "spool";
        // Nur ein Refill sitzt auf einer Mehrwegspule
        if (s.Mount != "refill") s.EmptyFrom = null;
        // Ein geleertes Datumsfeld kommt als leerer Text: ohne Datum heißt null, sonst setzt das Programm später keines mehr
        ClearEmptyDates(s);
        s.Brand = s.Brand.Trim();
        s.Material = s.Material.Trim();
        s.Variant = s.Variant.Trim();
        s.ColorName = s.ColorName.Trim();
        s.Colors = s.Colors.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim().ToUpperInvariant()).Take(6).ToList();
        if (s.Colors.Count == 0) s.Colors.Add("#FFFFFF");
        if (s.NetWeight <= 0) s.NetWeight = 1000;
        s.Remaining = Math.Round(Math.Clamp(s.Remaining, 0, Cap(s.NetWeight, before)), 1);
        s.Tags = s.Tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void ClearEmptyDates(Spool s)
    {
        if (string.IsNullOrWhiteSpace(s.OpenedAt)) s.OpenedAt = null;
        if (string.IsNullOrWhiteSpace(s.DriedAt)) s.DriedAt = null;
        if (string.IsNullOrWhiteSpace(s.PurchaseDate)) s.PurchaseDate = null;
    }

    /// <summary>Leer oder wieder im Bestand, je nach Restmenge. Wird die Spule leer, zählt sie bei den leeren Spulen mit;
    /// eine zurückgenommene Buchung nimmt das zurück.</summary>
    internal static void AutoStatus(AppData d, Spool s, bool count = true)
    {
        if (s.Status == "archived") return;
        var next = s.Remaining <= 0.5 ? "empty" : "active";
        if (next == s.Status) return;
        AddLog(s, StatusText(next));
        s.Status = next;
        if (!count) return;
        if (next == "empty") Shopping.CountEmptyIn(d, s);
        else Shopping.UnkeepIn(d, s);
    }

    /// <param name="asEntered">Mehrere gleiche Spulen auf einmal anlegen: Rest, Ort und Daten wie eingegeben. Sonst ist die Kopie
    /// eine neue, volle Spule.</param>
    public List<Spool> Duplicate(string id, int count, bool asEntered = false) => _store.Write(d => DuplicateIn(d, id, count, asEntered));

    public static List<Spool> DuplicateIn(AppData d, string id, int count, bool asEntered = false)
    {
        {
            var src = d.Spools.First(s => s.Id == id);
            var list = new List<Spool>();
            for (int i = 0; i < Math.Clamp(count, 1, 50); i++)
            {
                var json = System.Text.Json.JsonSerializer.Serialize(src, Store.Json);
                var c = System.Text.Json.JsonSerializer.Deserialize<Spool>(json, Store.Json)!;
                c.Id = Now.Id();
                c.Number = d.NextSpoolNumber++;
                c.RfidUuid = null;
                c.EmptyFrom = null;
                c.KeptIn = null;
                c.CheckedAt = null;
                if (asEntered)
                {
                    // Sitzt die Kopie auf einer anderen Mehrwegspule, gilt deren Gewicht; das der ersten steht im Editor
                    if (src.EmptyFrom != null && TakeEmptyFor(d, c) && c.EmptyFrom != src.EmptyFrom)
                        c.SpoolWeight = d.EmptySpools.First(e => e.Id == c.EmptyFrom).Weight;
                    AddCopy(d, c, src, list);
                    continue;
                }
                c.Remaining = c.NetWeight;
                c.Status = "active";
                // Die Kopie ist eine neue, verpackte Spule: steckt das Original im AMS, liegt sie trotzdem noch im Regal
                if (string.Equals(c.Location, "AMS", StringComparison.OrdinalIgnoreCase)) c.Location = "";
                c.OpenedAt = null;
                c.LastUsedAt = null;
                c.DriedAt = null;
                c.Dryings = [];
                // Ein neues, volles Refill: wie beim Anlegen auf eine leere Mehrwegspule
                if (d.Settings.RefillUsesEmpty && TakeEmptyFor(d, c))
                    c.SpoolWeight = d.EmptySpools.First(e => e.Id == c.EmptyFrom).Weight;
                AddCopy(d, c, src, list);
            }
            return list;
        }
    }

    private static void AddCopy(AppData d, Spool c, Spool src, List<Spool> list)
    {
        c.Log = [new SpoolEvent { Text = $"Angelegt als Kopie von #{src.Number}" }];
        c.CreatedAt = c.UpdatedAt = Now.Iso();
        d.Spools.Add(c);
        list.Add(c);
    }

    public void Delete(IEnumerable<string> ids) => _store.Write(d => DeleteIn(d, ids));

    public static void DeleteIn(AppData d, IEnumerable<string> ids)
    {
        var set = ids.ToHashSet();
        // Irrtümlich angelegtes, noch volles Refill: die dafür abgezogene leere Mehrwegspule ist wieder da
        foreach (var s in d.Spools.Where(s => set.Contains(s.Id) && s.Status != "archived" && s.EmptyFrom != null && s.Remaining >= s.NetWeight))
            if (d.EmptySpools.FirstOrDefault(e => e.Id == s.EmptyFrom) is { } back)
            {
                back.Count++;
                back.UpdatedAt = Now.Iso();
            }
        d.Spools.RemoveAll(s => set.Contains(s.Id));
        d.Usage.RemoveAll(u => set.Contains(u.SpoolId));
        d.SlotLinks.RemoveAll(l => set.Contains(l.SpoolId));
    }

    public void SetStatus(IEnumerable<string> ids, string status) => _store.Write(d => SetStatusIn(d, ids, status));

    public static void SetStatusIn(AppData d, IEnumerable<string> ids, string status)
    {
        var set = ids.ToHashSet();
        foreach (var s in d.Spools.Where(s => set.Contains(s.Id)))
        {
            // Leere Spule zurück in den Bestand: gilt gleich als leer, nicht als aktiv (ein Eintrag im Verlauf)
            var next = status == "active" && s.Remaining <= 0.5 ? "empty" : status;
            if (s.Status != next) AddLog(s, StatusText(next));
            var was = s.Status;
            s.Status = next;
            if (next == "active") Shopping.UnkeepIn(d, s);
            else if (next == "empty" && was != "empty") Shopping.CountEmptyIn(d, s);
            s.UpdatedAt = Now.Iso();
        }
        if (status == "archived") d.SlotLinks.RemoveAll(l => set.Contains(l.SpoolId));
    }

    public void SetLocation(IEnumerable<string> ids, string location) => _store.Write(d => SetLocationIn(d, ids, location));

    public static void SetLocationIn(AppData d, IEnumerable<string> ids, string location)
    {
        var set = ids.ToHashSet();
        foreach (var s in d.Spools.Where(s => set.Contains(s.Id)))
        {
            if (s.Location != location) AddLog(s, LocationText(location));
            s.Location = location;
            s.UpdatedAt = Now.Iso();
        }
        if (!string.IsNullOrWhiteSpace(location) && !d.Settings.Locations.Contains(location, StringComparer.OrdinalIgnoreCase))
            d.Settings.Locations.Add(location);
    }

    /// <summary>Trocknen festhalten: Datum, Temperatur, Dauer.</summary>
    public Spool Dry(string id, int? temp, double? hours, string note) => _store.Write(d =>
    {
        var s = d.Spools.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("Diese Spule gibt es nicht mehr.");
        var e = new DryEntry { Temp = temp is > 0 and < 200 ? temp : null, Hours = hours is > 0 and < 200 ? hours : null, Note = note.Trim(), Before = s.DriedAt };
        s.Dryings.Add(e);
        if (s.Dryings.Count > 100) s.Dryings.RemoveAt(0);
        s.DriedAt = e.At[..10];
        s.UpdatedAt = Now.Iso();
        return s;
    });

    public void DeleteDrying(string id, string at) => _store.Write(d =>
    {
        var s = d.Spools.FirstOrDefault(x => x.Id == id);
        if (s != null) DeleteDryingIn(s, at);
    });

    public static void DeleteDryingIn(Spool s, string at)
    {
        var i = s.Dryings.FindIndex(x => x.At == at);
        if (i < 0) return;
        var gone = s.Dryings[i];
        s.Dryings.RemoveAt(i);
        // Mittendrin: der nächste Eintrag erbt das Datum von davor
        if (i < s.Dryings.Count) s.Dryings[i].Before = gone.Before;
        // Seither von Hand geändert: das Datum bleibt
        else if (s.DriedAt == gone.At[..10]) s.DriedAt = gone.Before ?? (s.Dryings.Count > 0 ? s.Dryings[^1].At[..10] : null);
    }

    internal static void AddLog(Spool s, string text)
    {
        s.Log.Add(new SpoolEvent { Text = text });
        if (s.Log.Count > 200) s.Log.RemoveAt(0);
    }

    private static string LocationText(string location) => location.Length > 0 ? $"Ort: {location}" : "Ort entfernt";

    private static string StatusText(string status) => status switch
    {
        "empty" => "Als leer markiert",
        "archived" => "Archiviert",
        _ => "Wieder im Bestand",
    };

    /// <summary>Verbrauch buchen (Gramm). Negativ = Menge zurückbuchen.</summary>
    public Spool Consume(string spoolId, double grams, string kind, string note, string? jobId = null) =>
        _store.Write(d => ConsumeIn(d, spoolId, grams, kind, note, jobId));

    /// <summary>Bucht innerhalb eines laufenden Schreibvorgangs.</summary>
    public static Spool ConsumeIn(AppData d, string spoolId, double grams, string kind, string note, string? jobId = null)
    {
        var s = d.Spools.FirstOrDefault(x => x.Id == spoolId) ?? throw new InvalidOperationException("Diese Spule gibt es nicht mehr.");
        var before = s.Remaining;
        s.Remaining = Math.Round(Math.Clamp(s.Remaining - grams, 0, Cap(s.NetWeight, before)), 1);
        s.LastUsedAt = s.UpdatedAt = Now.Iso();
        s.OpenedAt ??= Now.Iso()[..10];
        AutoStatus(d, s);
        d.Usage.Add(new UsageEntry { SpoolId = spoolId, Grams = Math.Round(before - s.Remaining, 1), Kind = kind, Note = note, JobId = jobId });
        return s;
    }

    /// <summary>Spule mit Spulenkörper gewogen: Restmenge = Brutto – Leergewicht.</summary>
    /// <summary>Restmenge aus dem Gewicht auf der Waage. Tara 0 ist gültig (Waage mit leerer Spule genullt), sagt aber nichts
    /// über das Leergewicht: das bleibt. Ohne Tara gilt das gespeicherte Leergewicht.</summary>
    public static void ApplyWeigh(Spool s, double gross, double? tare)
    {
        if (tare is > 0) s.SpoolWeight = tare.Value;
        s.Remaining = Math.Round(Math.Max(0, gross - (tare is >= 0 ? tare.Value : s.SpoolWeight)), 1);
    }

    public static Spool WeighIn(AppData d, string spoolId, double gross, double? tare)
    {
        var s = d.Spools.FirstOrDefault(x => x.Id == spoolId) ?? throw new InvalidOperationException("Diese Spule gibt es nicht mehr.");
        var before = s.Remaining;
        ApplyWeigh(s, gross, tare);
        s.UpdatedAt = Now.Iso();
        AutoStatus(d, s);
        d.Usage.Add(new UsageEntry { SpoolId = spoolId, Grams = Math.Round(before - s.Remaining, 1), Kind = "weigh", Note = $"Gewogen: {gross:0} g brutto" });
        return s;
    }

    /// <summary>Leer, obwohl noch etwas eingetragen ist: der Rest ist eine Korrektur, kein Verbrauch.</summary>
    public static void EmptyIn(AppData d, string spoolId)
    {
        var s = d.Spools.FirstOrDefault(x => x.Id == spoolId) ?? throw new InvalidOperationException("Diese Spule gibt es nicht mehr.");
        if (s.Remaining > 0) d.Usage.Add(new UsageEntry { SpoolId = spoolId, Grams = Math.Round(s.Remaining, 1), Kind = "weigh", Note = "Als leer markiert" });
        s.Remaining = 0;
        s.UpdatedAt = Now.Iso();
        AutoStatus(d, s);
    }

    public void DeleteUsage(string usageId, bool revert) => _store.Write(d => DeleteUsageIn(d, usageId, revert));

    public static void DeleteUsageIn(AppData d, string usageId, bool revert)
    {
        {
            var at = d.Usage.FindIndex(x => x.Id == usageId);
            if (at < 0) return;
            var u = d.Usage[at];
            if (revert)
            {
                var s = d.Spools.FirstOrDefault(x => x.Id == u.SpoolId);
                // Danach gewogen (oder vom AMS gemessen): der Rest stimmt schon. Nur die Differenz jener Messung ändert sich,
                // denn sie enthielt den Fehler der Buchung (die Liste wird nur angehängt)
                if (d.Usage.FindIndex(at + 1, x => x.SpoolId == u.SpoolId && x.Kind is ("weigh" or "rfid")) is >= 0 and var later)
                    d.Usage[later].Grams = Math.Round(d.Usage[later].Grams + u.Grams, 1);
                else if (s != null)
                {
                    s.Remaining = Math.Round(Math.Clamp(s.Remaining + u.Grams, 0, Cap(s.NetWeight, s.Remaining)), 1);
                    AutoStatus(d, s);
                }
            }
            d.Usage.Remove(u);
            UnbookIfEmpty(d, u);
        }
    }

    /// <summary>Letzte Buchung eines Drucks zurückgenommen: der Druck gilt wieder als nicht gebucht und lässt sich neu buchen.</summary>
    public static void UnbookIfEmpty(AppData d, UsageEntry removed)
    {
        if (removed.Kind != "print" || removed.JobId is not { } jid) return;
        if (d.Usage.Any(x => x.Kind == "print" && x.JobId == jid)) return;
        if (d.Jobs.FirstOrDefault(j => j.Id == jid) is { } job) job.Booked = false;
    }

    // ------------------------------------------------------------ Marken

    /// <summary>Jede Marke, die an einer Spule steht, gibt es auch in der Markenliste.</summary>
    public static bool SyncBrands(AppData d)
    {
        var added = false;
        foreach (var name in d.Spools.Select(s => s.Brand.Trim()).Where(b => b.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (d.Brands.Any(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            d.Brands.Add(new BrandInfo { Name = name });
            added = true;
        }
        return added;
    }

    /// <summary>Legt eine Marke an oder ändert sie. Beim Umbenennen bekommen alle Spulen den neuen Namen.</summary>
    public BrandInfo SaveBrand(string? oldName, BrandInfo input)
    {
        input.Name = input.Name.Trim();
        if (input.Name.Length == 0) throw new InvalidOperationException("Die Marke braucht einen Namen.");
        input.Sorts = input.Sorts
            .Select(x => new BrandSort { Material = x.Material.Trim(), Variant = x.Variant.Trim() })
            .Where(x => x.Material.Length > 0)
            .DistinctBy(x => (x.Material.ToUpperInvariant(), x.Variant.ToUpperInvariant()))
            .ToList();
        return _store.Write(d => SaveBrandIn(d, oldName, input));
    }

    public static BrandInfo SaveBrandIn(AppData d, string? oldName, BrandInfo input)
    {
        {
            // Marken, die bisher nur an Spulen stehen (alte Sicherung, Spule aus dem AMS), erst übernehmen
            SyncBrands(d);
            var old = string.IsNullOrWhiteSpace(oldName) ? null : d.Brands.FirstOrDefault(b => b.Name.Equals(oldName.Trim(), StringComparison.OrdinalIgnoreCase));
            var clash = d.Brands.FirstOrDefault(b => b.Name.Equals(input.Name, StringComparison.OrdinalIgnoreCase));
            if (clash != null && clash != old) throw new InvalidOperationException($"Die Marke „{clash.Name}“ gibt es schon.");
            if (old != null && !old.Name.Equals(input.Name, StringComparison.Ordinal))
            {
                foreach (var s in d.Spools.Where(s => s.Brand.Trim().Equals(old.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    s.Brand = input.Name;
                    s.UpdatedAt = Now.Iso();
                }
                foreach (var x in d.Shopping.Where(x => x.Brand.Trim().Equals(old.Name, StringComparison.OrdinalIgnoreCase))) x.Brand = input.Name;
                foreach (var e in d.EmptySpools.Where(e => e.Brand.Trim().Equals(old.Name, StringComparison.OrdinalIgnoreCase))) e.Brand = input.Name;
                if (d.Settings.BrandSpoolWeights.Remove(old.Name, out var w)) d.Settings.BrandSpoolWeights[input.Name] = w;
            }
            if (old != null) d.Brands[d.Brands.IndexOf(old)] = input;
            else d.Brands.Add(input);
            return input;
        }
    }

    /// <summary>Stern setzen oder entfernen. Eine Marke, die bisher nur an Spulen steht, wird dabei angelegt.</summary>
    public BrandInfo SetFavorite(string name, bool favorite) => _store.Write(d =>
    {
        SyncBrands(d);
        name = name.Trim();
        var b = d.Brands.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Diese Marke gibt es nicht mehr.");
        b.Favorite = favorite;
        return b;
    });

    public void DeleteBrand(string name) =>
        _store.Write(d =>
        {
            var n = d.Spools.Count(s => s.Brand.Trim().Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (n > 0) throw new InvalidOperationException($"Zu dieser Marke gehören noch {n} {(n == 1 ? "Spule" : "Spulen")}. Erst diese löschen oder einer anderen Marke zuordnen.");
            d.Brands.RemoveAll(b => b.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        });
}
