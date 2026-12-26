using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Xml.Linq;

namespace McCentral.Core;

/// <summary>Asks the home router to open ports (UPnP Internet Gateway Device).</summary>
public class Upnp(Uri control, string service, IPAddress local)
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    /// <summary>The router's port service, or null when UPnP is off or missing.</summary>
    public static async Task<Upnp?> Find()
    {
        // Ask from every adapter that has a gateway: left to Windows, the search can leave through a VPN.
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .Select(n => n.GetIPProperties())
            .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
            .SelectMany(p => p.UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork);
        return (await Task.WhenAll(addresses.Select(Search))).FirstOrDefault(found => found is not null);
    }

    static async Task<Upnp?> Search(IPAddress local)
    {
        using var udp = new UdpClient(new IPEndPoint(local, 0));
        var search = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\n" +
            "ST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\n\r\n");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            await udp.SendAsync(search, new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900), timeout.Token);
            while (true)
            {
                var reply = await udp.ReceiveAsync(timeout.Token);
                var location = Encoding.ASCII.GetString(reply.Buffer).Split("\r\n")
                    .FirstOrDefault(l => l.StartsWith("location:", StringComparison.OrdinalIgnoreCase))?[9..].Trim();
                // Only the answering device itself may say where its description is.
                if (!Uri.TryCreate(location, UriKind.Absolute, out var url) || url.Scheme != "http" || url.Host != reply.RemoteEndPoint.Address.ToString()) continue;
                if (PortService(await Http.GetStringAsync(url, timeout.Token), url) is not { } found) continue;
                return new Upnp(found.Control, found.Service, local);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or HttpRequestException or System.Xml.XmlException) { return null; }
    }

    public static (Uri Control, string Service)? PortService(string description, Uri from)
    {
        foreach (var service in XDocument.Parse(description).Descendants().Where(e => e.Name.LocalName == "service"))
        {
            string Value(string name) => service.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() ?? "";
            var type = Value("serviceType");
            if (!type.Contains(":WANIPConnection:") && !type.Contains(":WANPPPConnection:")) continue;
            var control = new Uri(from, Value("controlURL"));
            if (control.Host == from.Host) return (control, type);
        }
        return null;
    }

    public Task Open(int port, string protocol) => Call("AddPortMapping",
        ("NewRemoteHost", ""), ("NewExternalPort", $"{port}"), ("NewProtocol", protocol), ("NewInternalPort", $"{port}"),
        ("NewInternalClient", local.ToString()), ("NewEnabled", "1"), ("NewPortMappingDescription", "McCentral"),
        // shortcut: no expiry, since many routers refuse one; a mapping outlives a crash until the next stop.
        ("NewLeaseDuration", "0"));

    public Task Close(int port, string protocol) => Call("DeletePortMapping",
        ("NewRemoteHost", ""), ("NewExternalPort", $"{port}"), ("NewProtocol", protocol));

    public async Task<IPAddress?> ExternalAddress()
    {
        var reply = await Call("GetExternalIPAddress");
        var text = XDocument.Parse(reply).Descendants().FirstOrDefault(e => e.Name.LocalName == "NewExternalIPAddress")?.Value;
        return IPAddress.TryParse(text, out var address) ? address : null;
    }

    /// <summary>False for addresses that cannot be reached from the internet, as behind carrier NAT.</summary>
    public static bool IsPublic(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b.Length == 4 && b[0] is not (0 or 10 or 127) && !(b[0] == 192 && b[1] == 168) && !(b[0] == 172 && b[1] is >= 16 and <= 31)
            && !(b[0] == 100 && b[1] is >= 64 and <= 127) && !(b[0] == 169 && b[1] == 254);
    }

    async Task<string> Call(string action, params (string Name, string Value)[] args)
    {
        var body = "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" " +
            $"s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:{action} xmlns:u=\"{service}\">" +
            string.Concat(args.Select(a => $"<{a.Name}>{SecurityElement.Escape(a.Value)}</{a.Name}>")) +
            $"</u:{action}></s:Body></s:Envelope>";
        using var request = new HttpRequestMessage(HttpMethod.Post, control) { Content = new StringContent(body, Encoding.UTF8, "text/xml") };
        request.Headers.TryAddWithoutValidation("SOAPAction", $"\"{service}#{action}\"");
        using var response = await Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new IOException($"El router rechazó la petición ({(int)response.StatusCode}).");
        return text;
    }
}
