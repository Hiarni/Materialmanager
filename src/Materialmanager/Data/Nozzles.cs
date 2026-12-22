namespace Materialmanager.Data;

/// <summary>Düsen und Hotends: anlegen, einbauen, ausbauen, ausmustern.</summary>
public sealed class Nozzles
{
    private static readonly string[] States = ["new", "used", "installed", "retired"];
    private readonly Store _store;

    public Nozzles(Store store) => _store = store;

    /// <summary>Speichert eine Düse. Neue Düsen können mehrfach angelegt werden (gleiche Ersatzteile).
    /// Einbau, Druckstunden und Verlauf ändert nur <see cref="Install"/> und <see cref="Remove"/>.</summary>
    public List<Nozzle> Save(Nozzle input, int count = 1)
    {
        Normalize(input);
        return _store.Write(d =>
        {
            var existing = d.Nozzles.FirstOrDefault(n => n.Id == input.Id);
            if (existing != null)
            {
                input.Number = existing.Number;
                input.CreatedAt = existing.CreatedAt;
                input.Log = existing.Log;
                input.Hours = existing.Hours;
                input.PrinterId = existing.PrinterId;
                input.InstalledAt = existing.InstalledAt;
                // Eingebaut bleibt eingebaut, bis ausgebaut wird; sonst darf der Zustand frei wechseln
                if (existing.State == "installed" || input.State == "installed") input.State = existing.State;
                if (input.State != existing.State) input.Log.Add(new SpoolEvent { Text = StateText(input.State) });
                input.UpdatedAt = Now.Iso();
                d.Nozzles[d.Nozzles.IndexOf(existing)] = input;
                return new List<Nozzle> { input };
            }
            if (input.State == "installed") input.State = "new";
            var made = new List<Nozzle>();
            for (int i = 0; i < Math.Clamp(count, 1, 50); i++)
            {
                var n = i == 0 ? input : Clone(input);
                n.Number = d.NextNozzleNumber++;
                n.PrinterId = null;
                n.InstalledAt = null;
                n.CreatedAt = n.UpdatedAt = Now.Iso();
                n.Log = [new SpoolEvent { Text = "Angelegt" + (n.State == "used" ? " (gebraucht)" : "") }];
                d.Nozzles.Add(n);
                made.Add(n);
            }
            return made;
        });
    }

    /// <summary>Baut eine Düse in einen Drucker ein. Steckt an derselben Stelle schon eine, wird diese als gebraucht ausgebaut.</summary>
    public Nozzle Install(string id, string printerId, string position) => _store.Write(d => InstallIn(d, id, printerId, position));

    public static Nozzle InstallIn(AppData d, string id, string printerId, string position)
    {
        position = position.Trim();
        {
            var n = d.Nozzles.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("Diese Düse gibt es nicht mehr.");
            var printer = d.Printers.FirstOrDefault(p => p.Id == printerId) ?? throw new InvalidOperationException("Diesen Drucker gibt es nicht mehr.");
            if (n.State == "installed") TakeOut(d, n, "used");
            foreach (var other in d.Nozzles.Where(x => x != n && x.State == "installed" && x.PrinterId == printerId
                         && x.Position.Equals(position, StringComparison.OrdinalIgnoreCase)).ToList())
                TakeOut(d, other, "used", $"Ausgebaut, ersetzt durch #{n.Number}");
            n.State = "installed";
            n.PrinterId = printerId;
            n.Position = position;
            n.InstalledAt = Now.Iso();
            n.UpdatedAt = Now.Iso();
            n.Log.Add(new SpoolEvent { Text = $"Eingebaut in {printer.Name}" + (position.Length > 0 ? $" ({position})" : "") });
            return n;
        }
    }

    /// <summary>Baut eine Düse aus. Die Stunden seit dem Einbau werden aufaddiert.</summary>
    public Nozzle Remove(string id, string state) => _store.Write(d => RemoveIn(d, id, state));

    public static Nozzle RemoveIn(AppData d, string id, string state)
    {
        {
            var n = d.Nozzles.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("Diese Düse gibt es nicht mehr.");
            if (state is not ("new" or "used" or "retired")) state = "used";
            if (n.State == "installed") TakeOut(d, n, state);
            else if (n.State != state)
            {
                n.State = state;
                n.Log.Add(new SpoolEvent { Text = StateText(state) });
            }
            n.UpdatedAt = Now.Iso();
            return n;
        }
    }

    public void Delete(IEnumerable<string> ids)
    {
        var set = ids.ToHashSet();
        _store.Write(d => d.Nozzles.RemoveAll(n => set.Contains(n.Id)));
    }

    /// <summary>Druckstunden des Druckers seit dem Einbau. Bei mehreren Düsen im selben Drucker zählt jeder Druck für alle.</summary>
    public static double HoursSinceInstall(AppData d, Nozzle n)
    {
        if (n.State != "installed" || n.PrinterId is null || !DateTime.TryParse(n.InstalledAt, out var since)) return 0;
        return d.Jobs.Where(j => j.PrinterId == n.PrinterId && j.DurationSec is > 0 && DateTime.TryParse(j.StartedAt, out var s) && s >= since)
            .Sum(j => j.DurationSec!.Value) / 3600.0;
    }

    private static void TakeOut(AppData d, Nozzle n, string state, string? text = null)
    {
        n.Hours = Math.Round(n.Hours + HoursSinceInstall(d, n), 2);
        var printer = d.Printers.FirstOrDefault(p => p.Id == n.PrinterId)?.Name;
        n.State = state;
        n.PrinterId = null;
        n.InstalledAt = null;
        n.UpdatedAt = Now.Iso();
        n.Log.Add(new SpoolEvent
        {
            Text = text ?? ("Ausgebaut" + (printer != null ? $" aus {printer}" : "") + (state == "retired" ? ", ausgemustert" : state == "new" ? ", wie neu" : "")),
        });
    }

    private static string StateText(string state) => state switch
    {
        "new" => "Als neu markiert",
        "used" => "Als gebraucht markiert",
        "retired" => "Ausgemustert",
        _ => "Zustand geändert",
    };

    private static void Normalize(Nozzle n)
    {
        n.Kind = n.Kind == "nozzle" ? "nozzle" : "hotend";
        if (!States.Contains(n.State)) n.State = "new";
        if (n.Diameter is <= 0 or > 3) n.Diameter = 0.4;
        n.Diameter = Math.Round(n.Diameter, 2);
        n.Brand = n.Brand.Trim();
        n.Material = n.Material.Trim();
        n.Flow = n.Flow.Trim();
        n.Fits = n.Fits.Trim();
        n.Position = n.Position.Trim();
        n.Location = n.Location.Trim();
        if (n.Price is < 0) n.Price = null;
    }

    private static Nozzle Clone(Nozzle n) => new()
    {
        Kind = n.Kind, Brand = n.Brand, Diameter = n.Diameter, Material = n.Material, Flow = n.Flow, Fits = n.Fits,
        State = n.State, Price = n.Price, PurchaseDate = n.PurchaseDate, ShopUrl = n.ShopUrl, Location = n.Location, Notes = n.Notes,
    };
}
