using Materialmanager.Data;

namespace Materialmanager.Printer;

public static class Recordings
{
    /// <summary>Unter so viel freiem Platz enden laufende Aufnahmen (eine Stunde RTSP sind grob 1–3 GB).</summary>
    public const long MinFreeBytes = 5L * 1024 * 1024 * 1024;

    /// <summary>Darf die App diese Datei als Aufnahme löschen? Nur Videos mit dem Namensmuster, das StartRecording vergibt
    /// („Name 2026-12-22 14-05[ Teil 2][ (2)].mp4“): ein fremder Pfad aus einer Sicherung oder von Hand in daten.json bleibt.</summary>
    public static bool Deletable(string? path) =>
        Bridge.AppHost.IsMedia(path)
        && System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path!), @" \d{4}-\d{2}-\d{2} \d{2}-\d{2}( Teil \d+)?( \(\d+\))?\.mp4$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Läuft der Druck noch? Meldet sich sein Drucker seit einer Woche nicht mehr (verkauft, abgebaut), bleibt er im
    /// Verlauf „läuft“; seine Aufnahmen dürfen dann trotzdem aufgeräumt werden.</summary>
    public static bool StillRunning(PrintJob j, DateTime now) =>
        j.Result == "running" && (!DateTime.TryParse(j.SeenAt ?? j.StartedAt, out var last) || now - last < TimeSpan.FromDays(7));

    /// <summary>Halbe Zeitraffer-Downloads („X.mp4.&lt;Druck&gt;.part“), die ein beendetes Programm liegen ließ.</summary>
    public static bool StalePart(string name, DateTime lastWrite, DateTime now) =>
        System.Text.RegularExpressions.Regex.IsMatch(name, @"\.(mp4|avi)\.[^.\\/]+\.part$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
        && now - lastWrite > TimeSpan.FromHours(1);

    public enum AfterFailure { NewPart, Rearm, End }

    /// <summary>Was nach einem Abbruch der Kamera kommt. Hat der Teil nichts aufgenommen (Kamera gerade nicht erreichbar),
    /// verbraucht ein sofortiger Neustart nur Teile: eine automatische Aufnahme versucht es dann still alle 2 Minuten.</summary>
    /// <param name="emptyTries">Wie viele leere Teile dieser Druck schon hatte, diesen mitgezählt: nach 5 kommt die Fehlermeldung
    /// (Kamera dauerhaft aus, falscher Zugangscode), statt den ganzen Druck lang alle 2 Minuten neu zu starten.</param>
    public static AfterFailure Next(bool emptyPart, bool manual, bool jobRunning, int part, int emptyTries = 1)
    {
        if (!manual && !jobRunning) return AfterFailure.End;
        if (emptyPart) return manual || emptyTries >= 5 ? AfterFailure.End : AfterFailure.Rearm;
        return part < 5 ? AfterFailure.NewPart : AfterFailure.End;
    }

    /// <summary>Beendete Aufnahmen ohne gespeicherte Größe (Größe 0 oder kein Ende): Größe von der Platte. Nicht lesbare bleiben.</summary>
    public static List<(string Id, long Size)> MissingSizes(IEnumerable<VideoFile> all, HashSet<string> running, Func<string, long?> sizeOf)
    {
        var list = new List<(string, long)>();
        foreach (var v in all.Where(v => !running.Contains(v.Id) && (v.Size == 0 || v.EndedAt == null)))
            if (sizeOf(v.Path) is long n && n > 0) list.Add((v.Id, n));
        return list;
    }

    /// <summary>
    /// Welche Aufnahmen weg sollen: zu alt, dann die ältesten, bis die Summe unter der Grenze liegt. Laufende nie,
    /// und wegen der Größe nie die neueste je Drucker: ein langer Druck allein kann über der Grenze liegen.
    /// </summary>
    public static List<VideoFile> ToDelete(List<VideoFile> all, HashSet<string> running, int keepDays, double maxGb, DateTime now)
    {
        var done = all.Where(v => !running.Contains(v.Id)).OrderBy(v => v.StartedAt, StringComparer.Ordinal).ToList();
        var drop = new List<VideoFile>();
        if (keepDays > 0)
            drop.AddRange(done.Where(v => DateTime.TryParse(v.StartedAt, out var t) && now - t > TimeSpan.FromDays(keepDays)));
        if (maxGb > 0)
        {
            var limit = (long)(maxGb * 1024 * 1024 * 1024);
            var total = all.Where(v => !drop.Contains(v)).Sum(v => v.Size);
            var newest = done.GroupBy(v => v.PrinterId).Select(g => g.Last()).ToHashSet();
            // Alle Teile des neuesten Drucks (Kamera kurz weg, PC schlief): sonst bliebe von einem langen Druck nur das Ende
            var keepJobs = newest.Where(v => v.JobId != null).Select(v => v.JobId).ToHashSet();
            foreach (var v in done.Where(v => !drop.Contains(v) && !newest.Contains(v) && !(v.JobId != null && keepJobs.Contains(v.JobId))))
            {
                if (total <= limit) break;
                drop.Add(v);
                total -= v.Size;
            }
        }
        return drop;
    }
}
