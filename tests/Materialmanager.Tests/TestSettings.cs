// Einige Tests stellen die Sprache um (Tr ist programmweit): nicht gleichzeitig laufen lassen
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

internal static class TestSetup
{
    /// <summary>Vor allem anderen: Tests arbeiten in einem eigenen Ordner, nie mit den echten Daten.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Init()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mm-tests-" + Environment.ProcessId);
        AppContext.SetData("Materialmanager.DataDir", dir);
        // Lieber gar kein Testlauf als einer, der den echten Bestand überschreibt (galt bis 2026-12-28 für „-c Release“)
        var used = typeof(Materialmanager.Data.Store).Assembly.GetType("Materialmanager.AppPaths")?.GetField("Data")?.GetValue(null) as string;
        if (used?.StartsWith(dir, StringComparison.OrdinalIgnoreCase) != true) throw new InvalidOperationException("Tests hätten den echten Datenordner benutzt: " + used);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(dir, true); } catch { } };
    }
}
