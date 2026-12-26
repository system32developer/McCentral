namespace McCentral.Core;

public static class Network
{
    /// <summary>Connects every Paper server of the project behind its Velocity proxy.</summary>
    public static async Task Link(Store store, Project project, Func<Server, ServerProcess> process, IProgress<string> status)
    {
        var proxy = project.Servers.First(s => !s.Removed && s.Software == Software.Velocity);
        var backends = project.Servers.Where(s => !s.Removed && s.Software == Software.Paper).ToList();
        if (backends.Append(proxy).Any(s => process(s).State != ServerState.Stopped))
            throw new InvalidOperationException("Apaga todos los servidores del proyecto antes de conectar la red.");

        var toml = Path.Combine(store.ServerDir(proxy), "velocity.toml");
        var secretFile = Path.Combine(store.ServerDir(proxy), "forwarding.secret");
        string Global(Server s) => Path.Combine(store.ServerDir(s), "config", "paper-global.yml");

        // The config files only exist after a first start.
        var missing = backends.Where(s => !File.Exists(Global(s))).ToList();
        if (!File.Exists(toml) || !File.Exists(secretFile)) missing.Add(proxy);
        foreach (var server in missing)
        {
            status.Report($"Preparando {server.Name}...");
            var running = process(server);
            await running.Start();
            while (running.State is ServerState.Preparing or ServerState.Starting) await Task.Delay(200);
            if (running.State != ServerState.Running)
                throw new InvalidOperationException($"{server.Name} no llegó a encender. Revisa su consola.");
            await running.Stop();
            while (running.State != ServerState.Stopped) await Task.Delay(100);
        }

        status.Report("Conectando la red...");
        var secret = File.ReadAllText(secretFile).Trim();
        var names = new HashSet<string>();
        var entries = backends.Select(s =>
        {
            var name = new string(s.Name.ToLowerInvariant().Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').ToArray());
            if (name.Length == 0 || name == "try") name = "server";
            var unique = name;
            for (var i = 2; !names.Add(unique); i++) unique = $"{name}{i}";
            return (unique, s.Port);
        }).ToList();
        File.WriteAllText(toml, Config.LinkVelocity(File.ReadAllText(toml), entries));

        foreach (var server in backends)
        {
            File.WriteAllText(Global(server), Config.LinkPaper(File.ReadAllText(Global(server)), secret));
            var properties = Path.Combine(store.ServerDir(server), "server.properties");
            File.WriteAllLines(properties, Config.SetProperties(File.ReadAllLines(properties),
                new Dictionary<string, string> { ["online-mode"] = "false" }));
        }
    }
}
