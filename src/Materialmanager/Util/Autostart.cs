using Microsoft.Win32;

namespace Materialmanager.Util;

/// <summary>Start mit Windows über den Run-Schlüssel des Benutzers (keine Adminrechte nötig).</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Materialmanager";
    // Abschalten im Task-Manager (Autostart) landet hier, nicht im Run-Schlüssel
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public const string Flag = "--autostart";

    public static bool IsOn()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            if (k?.GetValue(Name) is not string) return false;
            // Erstes Byte ungerade = im Task-Manager deaktiviert
            using var a = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return a?.GetValue(Name) is not byte[] { Length: > 0 } b || (b[0] & 1) == 0;
        }
        catch { return false; }
    }

    /// <summary>Bei jedem Start: zeigt der Eintrag auf eine EXE, die es nicht mehr gibt (verschoben, neu heruntergeladen), startet
    /// Windows nichts. Dann auf die laufende umstellen; das Abschalten im Task-Manager bleibt.</summary>
    public static void RefreshPath()
    {
        if (Environment.ProcessPath is not { Length: > 0 } exe) return;
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (FixedEntry(k?.GetValue(Name) as string, exe, File.Exists) is { } entry) k!.SetValue(Name, entry);
    }

    /// <summary>Neuer Eintrag, wenn der alte ins Leere zeigt, sonst null. Ohne Eintrag wird keiner angelegt.</summary>
    public static string? FixedEntry(string? entry, string exe, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(entry)) return null;
        var old = entry.StartsWith('"') ? entry[1..].Split('"')[0] : entry.Split(" --")[0].Trim();
        return exists(old) ? null : $"\"{exe}\" {Flag}";
    }

    /// <summary>Setzt oder entfernt den Eintrag. Beim Einschalten zeigt er immer auf die gerade laufende EXE,
    /// damit eine verschobene EXE (z. B. vom Desktop in einen Ordner) weiter startet.</summary>
    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on && Environment.ProcessPath is { Length: > 0 } exe) k.SetValue(Name, $"\"{exe}\" {Flag}");
        else k.DeleteValue(Name, false);
        // Einschalten in der App gilt auch, wenn es im Task-Manager einmal deaktiviert wurde
        try { using var a = Registry.CurrentUser.OpenSubKey(ApprovedKey, true); a?.DeleteValue(Name, false); } catch { }
    }
}
