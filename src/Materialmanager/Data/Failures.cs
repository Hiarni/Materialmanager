namespace Materialmanager.Data;

/// <summary>Fehldrucke: Bewertung und Grund eines Drucks.</summary>
public static class Failures
{
    public static void RateIn(AppData d, string id, string? rating)
    {
        if (rating is not (null or "good" or "bad")) throw new InvalidOperationException("Unbekannte Bewertung.");
        if (d.Jobs.FirstOrDefault(x => x.Id == id) is not { } j) return;
        j.Rating = rating;
        // Doch kein Ausschuss: der Grund gehört nicht mehr dazu
        if (rating != "bad" && j.Result == "finished") j.FailReason = null;
    }

    /// <summary>Grund festhalten. Ein fertiger Druck mit Grund ist Ausschuss; ein selbst abgebrochener zählt damit als Fehldruck.</summary>
    public static void ReasonIn(AppData d, string id, string? reason)
    {
        if (d.Jobs.FirstOrDefault(x => x.Id == id) is not { } j || j.Result == "running") return;
        reason = string.Concat((reason ?? "").Where(c => !char.IsControl(c))).Trim();
        if (reason.Length > 60) reason = reason[..60].Trim();
        j.FailReason = reason.Length > 0 ? reason : null;
        if (j.FailReason != null && j.Result == "finished") j.Rating = "bad";
    }

    /// <summary>Düsen, die gerade im Drucker stecken: später lässt sich sagen, mit welcher es schiefging.</summary>
    /// <param name="at">Nur die, die damals schon drin waren.</param>
    public static List<string> NozzlesIn(AppData d, string printerId, DateTime? at = null) =>
        d.Nozzles.Where(n => n.State == "installed" && n.PrinterId == printerId && !(DateTime.TryParse(n.InstalledAt, out var since) && since > at)).Select(n => n.Id).ToList();
}
