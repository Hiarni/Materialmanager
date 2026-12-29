namespace Materialmanager.Data;

/// <summary>Fälligkeit von Pflegeaufgaben nach Druckstunden (aus dem Verlauf) oder Tagen.</summary>
public static class Maintenance
{
    public static double PrinterHours(AppData d, string printerId) =>
        d.Jobs.Where(j => j.PrinterId == printerId && j.DurationSec is > 0).Sum(j => j.DurationSec!.Value) / 3600.0
        + (d.Printers.FirstOrDefault(p => p.Id == printerId)?.TrimmedHours ?? 0);

    /// <summary>Verlauf auf <paramref name="max"/> Drucke kürzen, ohne Stunden zu verlieren: die der gelöschten Drucke
    /// wandern zum Drucker (Wartung) und zu eingebauten Düsen, die sie mitgemacht haben (Düsenstunden).</summary>
    public static void TrimJobs(AppData d, int max)
    {
        var drop = d.Jobs.Count - max;
        if (drop <= 0) return;
        foreach (var j in d.Jobs.Take(drop)) KeepHours(d, j);
        d.Jobs.RemoveRange(0, drop);
    }

    /// <summary>Einen Druck aus dem Verlauf löschen. Hat ihn das Programm am Drucker gesehen, bleiben seine Stunden für Wartung
    /// und Düsen; ein von Hand erfasster (vielleicht falscher) nimmt sie mit.</summary>
    public static void DeleteJob(AppData d, string id)
    {
        if (d.Jobs.FirstOrDefault(j => j.Id == id) is not { } job) return;
        if (job.StartedByApp || job.SeenAt != null || job.EndSeenAt != null || job.Percent != null) KeepHours(d, job);
        d.Jobs.Remove(job);
    }

    private static void KeepHours(AppData d, PrintJob j)
    {
        if (j.PrinterId is null || j.DurationSec is not > 0) return;
        var h = j.DurationSec.Value / 3600.0;
        if (d.Printers.FirstOrDefault(p => p.Id == j.PrinterId) is { } pc) pc.TrimmedHours += h;
        DateTime.TryParse(j.StartedAt, out var started);
        foreach (var n in d.Nozzles.Where(n => n.State == "installed" && n.PrinterId == j.PrinterId
                     && DateTime.TryParse(n.InstalledAt, out var since) && started >= since))
            n.Hours = Math.Round(n.Hours + h, 2);
    }

    public sealed record State(MaintTask Task, double HoursSince, int DaysSince, double Ratio, bool Due);

    public static State Evaluate(AppData d, MaintTask t, DateTime? now = null)
    {
        var hours = Math.Max(0, PrinterHours(d, t.PrinterId) - t.DoneHours);
        var days = DateTime.TryParse(t.DoneAt, out var done) ? Math.Max(0, (int)((now ?? DateTime.Now) - done).TotalDays) : 0;
        double ratio = 0;
        if (t.EveryHours is > 0) ratio = Math.Max(ratio, hours / t.EveryHours.Value);
        if (t.EveryDays is > 0) ratio = Math.Max(ratio, days / (double)t.EveryDays.Value);
        return new State(t, Math.Round(hours, 1), days, Math.Round(ratio, 3), ratio >= 1);
    }

    /// <summary>Aufgabe erledigt: von vorn zählen und im Wartungsverlauf festhalten.</summary>
    public static void Done(AppData d, string id, string? note = null)
    {
        var m = d.Maintenance.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("Diese Aufgabe gibt es nicht mehr.");
        var e = new MaintDone { Hours = PrinterHours(d, m.PrinterId), Note = note?.Trim() ?? "", PrevAt = m.DoneAt, PrevHours = m.DoneHours };
        m.Log.Add(e);
        if (m.Log.Count > 200) m.Log.RemoveRange(0, m.Log.Count - 200);
        (m.DoneAt, m.DoneHours) = (e.At, e.Hours);
        m.Notified = m.Pushed = false;
    }

    /// <summary>Stunden eines nachgetragenen Drucks: was erst nach ihm erledigt wurde, zählt sie nicht mit.</summary>
    public static void AddEarlierHours(AppData d, string printerId, DateTime end, double hours)
    {
        foreach (var m in d.Maintenance.Where(x => x.PrinterId == printerId))
        {
            if (After(m.DoneAt)) m.DoneHours += hours;
            foreach (var e in m.Log)
            {
                if (After(e.At)) e.Hours += hours;
                if (After(e.PrevAt)) e.PrevHours += hours;
            }
        }
        bool After(string? at) => DateTime.TryParse(at, out var t) && t >= end;
    }

    /// <summary>Notiz zu einem Eintrag; leer = keine.</summary>
    public static void Note(AppData d, string id, string entry, string? note)
    {
        if (d.Maintenance.FirstOrDefault(x => x.Id == id)?.Log.FirstOrDefault(x => x.Id == entry) is { } e) e.Note = note?.Trim() ?? "";
    }

    /// <summary>Eintrag löschen. War es der neueste, gilt wieder der Stand davor: sonst zählte ein versehentliches „Erledigt“ weiter.</summary>
    public static void Undo(AppData d, string id, string entry)
    {
        if (d.Maintenance.FirstOrDefault(x => x.Id == id) is not { } m || m.Log.FindIndex(x => x.Id == entry) is not (>= 0 and var i)) return;
        var e = m.Log[i];
        if (i == m.Log.Count - 1) (m.DoneAt, m.DoneHours) = (e.PrevAt, e.PrevHours);
        // Der nächste Eintrag zählte ab diesem: jetzt ab dem davor
        else (m.Log[i + 1].PrevAt, m.Log[i + 1].PrevHours) = (e.PrevAt, e.PrevHours);
        m.Log.RemoveAt(i);
        var due = Evaluate(d, m).Due;
        (m.Notified, m.Pushed) = (due && m.Notified, due && m.Pushed);
    }

    public static object View(AppData d) => d.Maintenance.Select(t =>
    {
        var s = Evaluate(d, t);
        return new { t.Id, t.PrinterId, t.Name, t.EveryHours, t.EveryDays, t.DoneAt, s.HoursSince, s.DaysSince, s.Ratio, s.Due, Log = t.Log.Select(x => new { x.Id, x.At, Hours = Math.Round(x.Hours), x.Note }).ToList() };
    }).ToList();
}
