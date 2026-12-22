namespace Materialmanager.Util;

/// <summary>Fortschritt sofort und in Reihenfolge melden. <see cref="Progress{T}"/> ohne Fenster-Thread schickt jede
/// Meldung einzeln in den Hintergrund: die Anzeige springt dann zurück oder endet unter 100 %.</summary>
public sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    private readonly object _gate = new();
    public void Report(T value) { lock (_gate) report(value); }
}
