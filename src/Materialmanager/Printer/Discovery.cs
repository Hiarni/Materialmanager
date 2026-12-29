using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace Materialmanager.Printer;

/// <summary>Drucker, der sich im Netzwerk gemeldet hat.</summary>
public sealed record FoundPrinter(string Ip, string Serial, string Name);

/// <summary>Sucht Bambu-Lab-Drucker im Heimnetz: Sie melden sich alle paar Sekunden von selbst (SSDP, Port 1990 und 2021)
/// und antworten auf eine Anfrage. Der Zugangscode ist nie dabei.</summary>
public static class BambuDiscovery
{
    private static readonly IPAddress Group = IPAddress.Parse("239.255.255.250");
    private static readonly int[] Ports = [1990, 2021];
    private const string Service = "urn:bambulab-com:device:3dprinter:1";
    private static readonly Regex SerialForm = new("^[0-9A-Z]{10,20}$");

    /// <summary>Meldung lesen. Sie kommt ungeprüft aus dem Netz: nur Bekanntes übernehmen, sonst null.</summary>
    public static FoundPrinter? Parse(string text, IPAddress from)
    {
        if (text.Length > 4096 || !text.Contains("bambulab-com:device:3dprinter", StringComparison.OrdinalIgnoreCase)) return null;
        // Die eigene Anfrage hört man mit
        if (text.StartsWith("M-SEARCH", StringComparison.OrdinalIgnoreCase)) return null;
        var head = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Split('\n'))
            if (line.IndexOf(':') is > 0 and var i) head.TryAdd(line[..i].Trim(), line[(i + 1)..].Trim());
        var serial = head.GetValueOrDefault("USN", "").ToUpperInvariant();
        if (!SerialForm.IsMatch(serial)) return null;
        // Über ein weiterleitendes Gerät (anderes Teilnetz) steht die richtige Adresse nur in der Meldung
        var ip = IPAddress.TryParse(head.GetValueOrDefault("Location", ""), out var told) && Private(told) ? told : from;
        if (!Private(ip)) return null;
        var name = new string(head.GetValueOrDefault("DevName.bambu.com", "").Where(c => !char.IsControl(c)).Take(60).ToArray()).Trim();
        return new(ip.ToString(), serial, name);
    }

    /// <summary>Adresse aus dem Heimnetz?</summary>
    public static bool Private(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;
    }

    /// <param name="only">Nur dieses Gerät fragen statt aller im Heimnetz (Test).</param>
    public static async Task<List<FoundPrinter>> Search(TimeSpan time, IPAddress? only = null, CancellationToken ct = default)
    {
        // Meldet sich dieselbe Nummer unter zwei Adressen, ist vielleicht eine gefälscht: beide zeigen
        var found = new Dictionary<(string Serial, string Ip), FoundPrinter>();
        var sockets = new List<UdpClient>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(time);
        try
        {
            var own = only != null ? [only] : NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.SupportsMulticast && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).Where(Private).ToList();
            foreach (var port in Ports)
            {
                var u = new UdpClient(AddressFamily.InterNetwork);
                try
                {
                    // Bambu Studio hört auf denselben Anschluss
                    u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    u.Client.Bind(new IPEndPoint(IPAddress.Any, port));
                    foreach (var ip in own)
                        try { u.JoinMulticastGroup(Group, ip); } catch (SocketException) { }
                    sockets.Add(u);
                }
                catch (SocketException ex) { u.Dispose(); Log.Info("Druckersuche", $"Port {port}: {ex.Message}"); }
            }
            var asks = new List<UdpClient>();
            foreach (var ip in own)
                try
                {
                    var u = new UdpClient(new IPEndPoint(ip, 0));
                    // Sonst wählt Windows die Karte, und die Frage geht vielleicht ins VPN
                    u.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ip.GetAddressBytes());
                    asks.Add(u); sockets.Add(u);
                }
                catch (SocketException) { }
            if (sockets.Count == 0) throw new InvalidOperationException("Keine Verbindung zum Heimnetz gefunden.");
            var listen = sockets.Select(u => Listen(u, found, stop.Token)).ToList();
            // Dreimal fragen: ein einzelnes Paket geht im WLAN leicht verloren
            for (var i = 0; i < 3 && !stop.IsCancellationRequested; i++)
            {
                foreach (var u in asks)
                    foreach (var port in Ports)
                    {
                        var ask = Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: {Group}:{port}\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: {Service}\r\n\r\n");
                        try { await u.SendAsync(ask, new IPEndPoint(only ?? Group, port), stop.Token); }
                        catch (Exception ex) when (ex is SocketException or OperationCanceledException) { }
                    }
                try { await Task.Delay(1500, stop.Token); } catch (OperationCanceledException) { }
            }
            await Task.WhenAll(listen);
        }
        finally { foreach (var u in sockets) u.Dispose(); }
        ct.ThrowIfCancellationRequested();
        return found.Values.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(f => f.Serial).ThenBy(f => f.Ip).ToList();
    }

    private static async Task Listen(UdpClient u, Dictionary<(string Serial, string Ip), FoundPrinter> found, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
            try
            {
                var r = await u.ReceiveAsync(ct);
                // Mehr als 50 Drucker hat niemand: eine Flut erfundener Meldungen füllt sonst die Liste
                if (Parse(Encoding.UTF8.GetString(r.Buffer), r.RemoteEndPoint.Address) is { } f)
                    lock (found) if (found.Count < 50) found[(f.Serial, f.Ip)] = f;
            }
            catch (OperationCanceledException) { return; }
            // „Port nicht erreichbar“ auf die eigene Anfrage: weiter zuhören
            catch (SocketException) { try { await Task.Delay(50, ct); } catch (OperationCanceledException) { return; } }
    }
}
