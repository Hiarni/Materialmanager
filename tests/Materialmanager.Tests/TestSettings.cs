// Einige Tests stellen die Sprache um (Tr ist programmweit): nicht gleichzeitig laufen lassen
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

internal static class TestSetup
{
    /// <summary>Vor allem anderen: Tests arbeiten in einem eigenen Ordner, nie mit den echten Daten.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Init()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mm-tests-" + Environment.ProcessId);
        Environment.SetEnvironmentVariable("MM_DATA_DIR", dir);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(dir, true); } catch { } };
    }
}
