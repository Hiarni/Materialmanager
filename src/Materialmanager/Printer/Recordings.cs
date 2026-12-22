using Materialmanager.Data;

namespace Materialmanager.Printer;

public static class Recordings
{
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
            foreach (var v in done.Where(v => !drop.Contains(v) && !newest.Contains(v)))
            {
                if (total <= limit) break;
                drop.Add(v);
                total -= v.Size;
            }
        }
        return drop;
    }
}
