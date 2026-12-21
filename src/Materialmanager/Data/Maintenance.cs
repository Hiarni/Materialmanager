namespace Materialmanager.Data;

/// <summary>Fälligkeit von Pflegeaufgaben nach Druckstunden (aus dem Verlauf) oder Tagen.</summary>
public static class Maintenance
{
    public static double PrinterHours(AppData d, string printerId) =>
        d.Jobs.Where(j => j.PrinterId == printerId && j.DurationSec is > 0).Sum(j => j.DurationSec!.Value) / 3600.0;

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

    public static object View(AppData d) => d.Maintenance.Select(t =>
    {
        var s = Evaluate(d, t);
        return new { t.Id, t.PrinterId, t.Name, t.EveryHours, t.EveryDays, t.DoneAt, s.HoursSince, s.DaysSince, s.Ratio, s.Due };
    }).ToList();
}
