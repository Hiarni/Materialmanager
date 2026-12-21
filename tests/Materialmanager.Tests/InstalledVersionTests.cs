using Materialmanager.Util;
using Microsoft.Win32;
using Xunit;

namespace Materialmanager.Tests;

/// <summary>Nutzt einen eigenen Testschlüssel unter HKCU\Software, nie den echten Eintrag des Setups.</summary>
public sealed class InstalledVersionTests : IDisposable
{
    private readonly string _key = @"Software\Materialmanager.Tests\" + Guid.NewGuid().ToString("N");
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mm-inst-" + Guid.NewGuid().ToString("N")[..6]);

    public InstalledVersionTests()
    {
        Directory.CreateDirectory(_dir);
        using var k = Registry.CurrentUser.CreateSubKey(_key);
        k.SetValue("InstallLocation", _dir + "\\");   // so schreibt es Inno Setup, mit Backslash am Ende
        k.SetValue("DisplayVersion", "0.3.0");
    }

    private string? DisplayVersion()
    {
        using var k = Registry.CurrentUser.OpenSubKey(_key);
        return k?.GetValue("DisplayVersion") as string;
    }

    [Fact]
    public void UpdatesTheSetupEntryForTheInstalledFolder()
    {
        Assert.True(AppUpdate.SyncInstalledVersion(Path.Combine(_dir, "Materialmanager.exe"), "0.4.0", _key));
        Assert.Equal("0.4.0", DisplayVersion());
    }

    [Fact]
    public void LeavesTheEntryAloneForAPortableCopyElsewhere()
    {
        var elsewhere = Path.Combine(Path.GetTempPath(), "anderswo", "Materialmanager.exe");
        Assert.False(AppUpdate.SyncInstalledVersion(elsewhere, "0.4.0", _key));
        Assert.Equal("0.3.0", DisplayVersion());
    }

    [Fact]
    public void DoesNothingWithoutSetupEntry() =>
        Assert.False(AppUpdate.SyncInstalledVersion(Path.Combine(_dir, "Materialmanager.exe"), "0.4.0", _key + "-fehlt"));

    public void Dispose()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Materialmanager.Tests", false); } catch { }
        try { Directory.Delete(_dir, true); } catch { }
    }
}
