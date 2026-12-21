using Microsoft.Win32;

namespace Materialmanager.Util;

/// <summary>Start mit Windows über den Run-Schlüssel des Benutzers (keine Adminrechte nötig).</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Materialmanager";
    public const string Flag = "--autostart";

    public static bool IsOn()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(Name) is string;
        }
        catch { return false; }
    }

    /// <summary>Setzt oder entfernt den Eintrag. Beim Einschalten zeigt er immer auf die gerade laufende EXE,
    /// damit eine verschobene EXE (z. B. vom Desktop in einen Ordner) weiter startet.</summary>
    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on && Environment.ProcessPath is { Length: > 0 } exe) k.SetValue(Name, $"\"{exe}\" {Flag}");
        else k.DeleteValue(Name, false);
    }
}
