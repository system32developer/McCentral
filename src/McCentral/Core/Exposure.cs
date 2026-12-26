namespace McCentral.Core;

/// <summary>Opens a running server's ports on the router and closes them again.</summary>
public class Exposure(Store store, Server server, Action<string> note)
{
    readonly SemaphoreSlim gate = new(1, 1);
    Upnp? router;
    List<(int Port, string Protocol)> opened = [];

    /// <summary>The game port, plus the Simple Voice Chat port when that plugin or mod is installed.</summary>
    public static List<(int Port, string Protocol)> Ports(Server server, string folder)
    {
        var ports = new List<(int, string)> { (server.Port, "TCP") };
        foreach (var file in new[] { "plugins/voicechat/voicechat-server.properties", "config/voicechat/voicechat-server.properties" })
        {
            var path = Path.Combine(folder, file);
            if (!File.Exists(path)) continue;
            var line = Config.ReadLines(path).FirstOrDefault(l => l.StartsWith("port=", StringComparison.Ordinal));
            if (int.TryParse(line?[5..], out var voice)) ports.Add((voice == -1 ? server.Port : voice, "UDP"));
        }
        return ports;
    }

    /// <summary>Without account checks anyone could join as any player, operators included.</summary>
    public static bool IsOffline(Software software, string folder)
    {
        var path = Path.Combine(folder, software == Software.Velocity ? "velocity.toml" : "server.properties");
        return File.Exists(path) && Config.ReadLines(path).Any(l => l.Replace(" ", "").Equals("online-mode=false", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Makes the router match what is wanted now.</summary>
    public async Task Set(bool open)
    {
        await gate.WaitAsync();
        try
        {
            foreach (var (port, protocol) in opened) await router!.Close(port, protocol);
            opened = [];
            if (!open) return;

            var folder = store.ServerDir(server);
            if (IsOffline(server.Software, folder))
            {
                note("No se abre al exterior: online-mode está desactivado y cualquiera podría entrar con tu nombre.");
                return;
            }
            router = await Upnp.Find();
            if (router is null)
            {
                note("No se abrió al exterior: el router no responde a UPnP. Actívalo en la configuración del router.");
                return;
            }
            foreach (var (port, protocol) in Ports(server, folder))
            {
                await router.Open(port, protocol);
                opened.Add((port, protocol));
            }
            var address = await router.ExternalAddress();
            note(address is not null && Upnp.IsPublic(address)
                ? $"Abierto al exterior. Tus amigos entran con {address}:{server.Port}"
                : "Puertos abiertos en el router, pero tu proveedor no te da una IP pública (CGNAT): desde fuera no podrán entrar.");
        }
        catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or System.Xml.XmlException)
        {
            note($"No se pudo cambiar los puertos del router: {e.Message}");
        }
        finally { gate.Release(); }
    }
}
