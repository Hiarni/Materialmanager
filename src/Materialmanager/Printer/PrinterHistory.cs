using System.Text.Json.Nodes;
using Materialmanager.Data;
using Materialmanager.Files;
using Materialmanager.Util;

namespace Materialmanager.Printer;

/// <summary>Druck aus dem eigenen Verlauf des Druckers (Moonraker). Zeiten in der Uhr dieses PCs.</summary>
/// <param name="Result">finished | failed | cancelled, leer = läuft noch</param>
/// <param name="EndMark">Ende in der Uhr des Druckers (Unix-Sekunden).</param>
/// <param name="Share">Gedruckter Anteil 0 bis 1, null = unbekannt.</param>
/// <param name="Used">In diesem Lauf gefördertes Filament im Verhältnis zur ganzen Datei, null = unbekannt. Klipper zählt je Lauf ab null.</param>
/// <param name="Measured">Die Mengen sind schon die wirklich geförderten, nicht die der ganzen Datei.</param>
public sealed record PastPrint(string File, string Result, DateTime Start, DateTime End, double EndMark, int DurationSec, double? Share, List<FilamentUse> Uses, bool Measured = false, double? Used = null);

/// <summary>Gleicht den Verlauf eines Druckers mit unserem ab: Was gedruckt wurde, während das Programm nicht lief, kommt nach.</summary>
public static class PrinterHistory
{
    public static List<PastPrint> Read(JsonNode? result, TimeSpan skew)
    {
        var list = new List<PastPrint>();
        foreach (var j in (result?["jobs"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (Js.Str(j["filename"]) is not { Length: > 0 } file || Js.Num(j["start_time"]) is not (> 0 and var start)) continue;
            var status = Js.Str(j["status"]) ?? "";
            var total = Math.Clamp(Js.Num(j["total_duration"]) ?? 0, 0, 60 * 86400);
            // Nach einem Absturz fehlt das Ende: dann gilt die gezählte Dauer
            var end = Math.Max(start, Js.Num(j["end_time"]) is > 0 and var e ? e : start + total);
            var result1 = status switch { "in_progress" => "", "completed" => "finished", "cancelled" => "cancelled", _ => "failed" };
            var mm = Js.Num(j["filament_used"]) ?? 0;
            var meta = j["metadata"];
            var need = Js.Num(meta?["filament_total"]) ?? 0;
            double? share = result1 == "finished" ? 1 : need > 0 ? Math.Clamp(mm / need, 0, 1) : null;
            var uses = MoonrakerPrinter.Usage(meta);
            // Ohne Gewicht (Cura) oder nur mit einer Summe für mehrere Filamente: die Länge, die der Drucker wirklich gefördert hat
            var measured = (uses.Count == 0 || share == null) && mm > 0;
            if (measured) uses = [new FilamentUse { Id = 1, Meters = mm / 1000, Type = FirstType(meta) }];
            list.Add(new(file, result1, At(start), At(end), end, (int)(total > 0 ? total : end - start), share, uses, measured, need > 0 ? mm / need : null));
        }
        return list;

        DateTime At(double unix) => DateTimeOffset.FromUnixTimeMilliseconds((long)(Math.Clamp(unix, 0, 4e9) * 1000)).Add(skew).LocalDateTime;
    }

    private static string FirstType(JsonNode? meta) =>
        (meta?["filament_type"] is JsonArray a ? Js.Str(a.FirstOrDefault()) : Js.Str(meta?["filament_type"]))?.Trim('[', ']').Split(';', ',')[0].Trim(' ', '"') ?? "";

    public static string Name(string file) => file[(file.LastIndexOf('/') + 1)..];

    /// <summary>Welcher unserer Drucke gehört zu welchem Eintrag? Gleicher Name und dieselbe Zeit; jeder Druck nur einmal, außer der
    /// Drucker führt für ihn mehrere (nach einem Stromausfall fortgesetzt).</summary>
    public static Dictionary<PastPrint, PrintJob> Match(IEnumerable<PrintJob> jobs, IReadOnlyCollection<PastPrint> past, DateTime now)
    {
        var pairs = new List<(PastPrint P, PrintJob J, double Fit, bool Same)>();
        var mine = jobs.ToList();
        foreach (var p in past)
            foreach (var j in mine)
            {
                if (!DateTime.TryParse(j.StartedAt, out var from)) continue;
                var same = string.Equals(Library.StripExt(Name(j.Name)), Library.StripExt(Name(p.File)), StringComparison.OrdinalIgnoreCase);
                // „Gedruckt, während die App nicht zusah“: vom Drucker nur das Ende bekannt, bemerkt danach
                if (OnlyEnd(j)) { if (same && from >= p.End.AddMinutes(-5)) pairs.Add((p, j, -1 - (from - p.End).TotalDays, true)); continue; }
                var to = j.Result != "running" && DateTime.TryParse(j.EndedAt, out var e) ? e : now;
                var pEnd = p.Result.Length == 0 ? now : p.End;
                // Nicht fertig: das Ende ist nur die letzte Meldung, bis zum Bemerken kann er noch gelaufen sein
                var noticed = j.Result is "cancelled" or "failed" && DateTime.TryParse(j.EndSeenAt, out var n) && n > to ? n : to;
                double Both(DateTime until) => ((until < pEnd ? until : pEnd) - (from > p.Start ? from : p.Start)).TotalMinutes;
                var both = Both(noticed);
                var shorter = Math.Min((noticed - from).TotalMinutes, (pEnd - p.Start).TotalMinutes);
                var apart = Math.Abs((from - p.Start).TotalMinutes);
                // Derselbe Beginn zählt mehr als eine lange Überschneidung: bei offenem Ende reicht unser Eintrag bis zum Wiedersehen.
                // Ein Drucker druckt nur eins, deshalb genügt der Beginn auch bei anderem Namen (beim Hochladen geändert)
                var fits = same && both > 0 && both >= shorter / 2;
                // Was jetzt läuft, ist der laufende Eintrag, auch wenn unserer noch vom vorigen Lauf derselben Datei stammt
                if (j.Result == "running" && p.Result.Length == 0 && (fits || apart <= (same ? 10 : 3))) pairs.Add((p, j, 4e12, same));
                else if (apart <= (same ? 10 : 3)) pairs.Add((p, j, (same ? 2e12 : 1e12) - apart, same));
                else if (fits) pairs.Add((p, j, Math.Max(0, Both(to)) * 1e5 + both, true));   // sicher Gesehenes zuerst
            }
        var found = new Dictionary<PastPrint, PrintJob>(ReferenceEqualityComparer.Instance);
        var taken = new HashSet<string>();
        foreach (var (p, j, _, _) in pairs.OrderByDescending(x => x.Fit))
            if (!found.ContainsKey(p) && taken.Add(j.Id)) found[p] = j;
        // Fortgesetzt: der zweite Eintrag liegt ganz in unserem Druck, und der erste wurde nicht fertig. Nicht bei offenem Ende oder
        // einem nie laufend gesehenen: die reichen nur bis zum Wiedersehen. Was noch läuft, setzt nur Fehlschläge direkt davor fort
        var ended = past.Where(p => p.Result is "finished" or "cancelled").Select(p => p.Start).DefaultIfEmpty(DateTime.MinValue).Max();
        foreach (var (p, j, _, _) in pairs.Where(x => x.Same && x.J.EndOpen != true && (x.J.Result == "running" ? x.P.Result == "failed" && x.P.Start > ended : x.J.SeenAt != null)).OrderBy(x => x.P.Start))
            if (!found.ContainsKey(p) && !found.Any(f => f.Value == j && f.Key.Result == "finished") && (j.Result == "running" || Within(p, j))) found[p] = j;
        // Ohne dass wir ihn laufen sahen, sagt es das Filament: ein fertiger Lauf, der nur den Rest der Datei förderte, setzt den davor fort
        var runs = past.OrderBy(p => p.Start).ToList();
        for (var i = 1; i < runs.Count; i++)
        {
            if (found.ContainsKey(runs[i]) || Continued(runs, i) is not { Count: > 0 } before) continue;
            if (before.Select(found.GetValueOrDefault).FirstOrDefault(j => j != null) is not { } j || j.Result != "finished" && !Settles(j, runs[i])) continue;
            foreach (var p in before.Append(runs[i])) found.TryAdd(p, j);
        }
        return found;

        bool Within(PastPrint p, PrintJob j)
        {
            var to = j.Result != "running" && DateTime.TryParse(j.EndedAt, out var e) ? e : now;
            return DateTime.TryParse(j.StartedAt, out var from) && p.Start >= from.AddMinutes(-3) && (p.Result.Length == 0 ? now : p.End) <= to.AddMinutes(5);
        }
    }

    /// <summary>Die Läufe direkt vor diesem, die er fortsetzt (neuester zuerst), leer = ein eigener Druck. Von vorn begonnen fördert er
    /// die ganze Datei; mit übersprungenen Teilen auch weniger, dann passt die Summe nicht. Nach einem Stromausfall fehlt die Menge davor.</summary>
    private static List<PastPrint> Continued(List<PastPrint> runs, int i)
    {
        if (runs[i] is not { Result: "finished", Used: > 0 and < 0.9 and var sum }) return [];
        var before = runs.Take(i).Reverse().TakeWhile(p => p.Result == "failed" && p.File == runs[i].File).ToList();
        sum += before.Sum(p => p.Used ?? 0);
        return sum <= 1.1 && (sum >= 0.9 || before.Any(p => p.Used is null or 0)) ? before : [];
    }

    /// <summary>Eintrag, zu dem nur das Ende bekannt ist (siehe PrinterManager.CheckForeign).</summary>
    public static bool OnlyEnd(PrintJob j) =>
        j is { Booked: true, DurationSec: null, SeenAt: null, FileFetched: false, StartedByApp: false, EndSeenAt: not null, Filaments.Count: 0 } && j.StartedAt == j.EndedAt;

    /// <summary>Seit dem letzten Abgleich zu Ende gegangen?</summary>
    public static bool Fresh(PastPrint p, double mark) => p.Result.Length > 0 && p.EndMark > mark;

    /// <summary>Einträge, die seit dem letzten Abgleich zu Ende gingen und etwas gedruckt haben.</summary>
    public static bool Counts(PastPrint p, double mark) =>
        Fresh(p, mark) && (p.Result == "finished" || p.Share > 0 && p.Uses.Count > 0 || p.Share == null && p.DurationSec > 300);

    /// <summary>Kann der Verlauf das Ende dieses Drucks klären? Es ist offen, oder wir haben es nur geraten: nach einer Lücke, oder
    /// beim Aufheizen zuletzt gesehen und danach „bereit“. Was der Nutzer beantwortet, bewertet oder gebucht hat, bleibt.</summary>
    public static bool Settles(PrintJob j, PastPrint p)
    {
        if (j.EndOpen == true) return true;
        if (j.EndOpen == false || j.FromPrinter || j.FailReason != null || j.Rating != null) return false;
        var (ours, theirs) = (j.Result == "finished", p.Result == "finished");
        // Beide „nicht fertig“: der Drucker kennt nur den Anteil genauer
        if (j.EndLate == true) return ours != theirs || !ours && !j.Booked;
        return theirs && !j.Booked && j is { Result: "cancelled", SeenAt: null, EndSeenAt: not null } && j.Percent is null or 0;
    }

    /// <summary>Angaben des Druckers in einen Druck übernehmen (neu oder bisher nur mit seinem Ende bekannt).</summary>
    public static void Fill(PrintJob j, PastPrint p)
    {
        (j.StartedAt, j.EndedAt, j.EndSeenAt) = (Now.Iso(p.Start), Now.Iso(p.End), Now.Iso(p.End));
        (j.DurationSec, j.Result, j.Booked) = (p.DurationSec, p.Result, false);
        j.Percent = p.Result == "finished" ? 100 : p.Share is { } s ? (int)Math.Round(s * 100) : null;
        (j.PercentOfFile, j.FileFetched, j.FromPrinter) = (true, true, true);
        // Ohne Mengen lässt er sich von Hand buchen
        j.UsageUnknown = p.Uses.Count == 0;
        j.Note = Tr.T("Aus dem Verlauf des Druckers nachgetragen.", "Added from the printer's own history.");
    }

    /// <summary>Stelle in unserem Verlauf: vor dem ersten späteren Druck desselben Druckers. Der letzte Eintrag eines Druckers gilt als sein letzter Druck.</summary>
    public static int PlaceFor(List<PrintJob> jobs, string printerId, DateTime start)
    {
        var i = jobs.FindIndex(j => j.PrinterId == printerId && DateTime.TryParse(j.StartedAt, out var s) && s > start);
        return i < 0 ? jobs.Count : i;
    }
}
