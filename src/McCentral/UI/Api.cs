using System.Text.Json.Nodes;
using McCentral.Core;

namespace McCentral.UI;

/// <summary>What the Claude connector can do. Runs on the UI thread; permanent deletion is not offered.</summary>
public class Api(MainWindow window)
{
    Store Store => window.Store;

    public async Task<string> Handle(string tool, JsonObject args)
    {
        string Text(string name) => (string?)args[name] ?? "";
        int Number(string name, int fallback) => int.TryParse(args[name]?.ToString(), out var n) ? n : fallback;
        bool Flag(string name) => args[name]?.ToString().ToLowerInvariant() == "true";

        if (tool == "list_servers") return ListServers();
        if (tool == "create_server")
            return await Create(Text("project"), Text("server"), Text("software"), Text("version"), Number("ramGb", 2));

        var server = Find(Text("project"), Text("server"));
        var process = window.ProcessOf(server);
        switch (tool)
        {
            case "start_server":
                _ = process.Start();
                return await WaitReady(process);
            case "stop_server":
                await process.Stop();
                return $"{server.Name}: {process.State}";
            case "restart_server":
                _ = process.Restart();
                await Task.Delay(500);
                return await WaitReady(process);
            case "read_console":
                return Tail(process, Math.Clamp(Number("lines", 100), 1, 1000));
            case "send_command":
                if (process.State != ServerState.Running) throw new InvalidOperationException($"{server.Name} no está encendido.");
                var printed = new List<string>();
                void Collect(string line) { lock (printed) printed.Add(Plain(line)); }
                process.Line += Collect;
                process.Send(Text("command").TrimStart('/'));
                await Task.Delay(1500);
                process.Line -= Collect;
                lock (printed) return printed.Count > 0 ? string.Join('\n', printed) : "(sin respuesta en la consola)";
            case "install_jar":
                return await Install(process, Flag("restart"), () => Task.FromResult(Addons.AddFile(Store, server, Text("path"), dev: true)));
            case "search_addons":
                var hits = await Addons.Search(Source(server, Text("source")), server, Text("query"));
                return hits.Count == 0 ? "Sin resultados" : string.Join('\n', hits.Take(15).Select(h =>
                    $"{h.Id} | {h.Title} | {h.Downloads} downloads{(h.Downloadable ? "" : " | not downloadable: " + h.PageUrl)}{(h.Declared ? "" : " | does not declare " + server.Version)}\n  {h.Description}"));
            case "install_addon":
                return await Install(process, Flag("restart"), () => Download(server, Text("source"), Text("id"), Text("file")));
            case "list_addons":
                var files = Addons.Installed(Store, server);
                return files.Count > 0 ? string.Join('\n', files.Select(f => server.Addons.FirstOrDefault(a => a.File == f) is { Dev: true } a
                    ? $"{f} | {Addons.DevGroup} | {a.ProjectDir}" : f)) : "No hay ninguno instalado.";
            case "link_project":
                Addons.Link(Store, server, Text("file"), Text("path"));
                window.NotifyAddons();
                return Text("path").Length > 0 ? $"{Text("file")} vinculado a {Text("path")}" : $"{Text("file")} ya no es de desarrollo.";
            case "watch_build":
                server.WatchPath = Text("path");
                server.WatchRestart = Flag("restart");
                Store.Save();
                return server.WatchPath.Length > 0 ? $"Vigilando {server.WatchPath}" : "Vigilancia desactivada.";
            default:
                throw new InvalidOperationException($"Herramienta desconocida: {tool}");
        }
    }

    /// <summary>Adds jars, stopping the server around it when a restart was asked for.</summary>
    async Task<string> Install(ServerProcess process, bool restart, Func<Task<string>> add)
    {
        var running = process.State != ServerState.Stopped;
        if (restart && running)
        {
            await process.Stop();
            while (process.State != ServerState.Stopped) await Task.Delay(100);
        }
        string added;
        try { added = await add(); window.NotifyAddons(); }
        catch
        {
            if (restart && running) _ = process.Start(); // Nothing changed: leave it as it was.
            throw;
        }
        if (!restart) return $"Instalado: {added}. Reinicia el servidor para cargarlo.";
        _ = process.Start();
        return $"Instalado: {added}.\n{await WaitReady(process)}";
    }

    async Task<string> Download(Server server, string source, string id, string file)
    {
        if (id.Length == 0) throw new InvalidOperationException("Falta id.");
        var before = Addons.Installed(Store, server);
        switch (source.ToLowerInvariant())
        {
            case "github":
                var jar = Addons.PickJar(await Addons.GitHubJars(id), file);
                await Addons.Download(Store, server, jar.Url, jar.Name, AddonSource.GitHub);
                break;
            case "url":
                if (!Uri.TryCreate(id, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
                    throw new InvalidOperationException("id debe ser la dirección de un archivo .jar");
                await Addons.Download(Store, server, url.AbsoluteUri, Uri.UnescapeDataString(Path.GetFileName(url.LocalPath)));
                break;
            default:
                await Addons.Install(Store, server, Source(server, source), id);
                break;
        }
        var added = Addons.Installed(Store, server).Except(before).ToList();
        return added.Count > 0 ? string.Join(", ", added) : "el mismo archivo, actualizado";
    }

    static AddonSource Source(Server server, string name) => name.ToLowerInvariant() switch
    {
        "" or "modrinth" => AddonSource.Modrinth,
        "spigot" or "spigotmc" when server.Software == Software.Paper => AddonSource.Spigot,
        "spigot" or "spigotmc" => throw new InvalidOperationException("SpigotMC solo sirve para servidores Paper."),
        _ => throw new InvalidOperationException("source debe ser Modrinth, Spigot, GitHub o Url."),
    };

    string ListServers()
    {
        var lines = new List<string>();
        foreach (var project in Store.Data.Projects.Where(p => !p.Removed))
        {
            lines.Add($"Project {project.Name}");
            lines.AddRange(project.Servers.Where(s => !s.Removed).Select(s =>
                $"  {s.Name}: {s.Software} {s.Version}, port {s.Port}, {window.ProcessOf(s).State}, folder {Store.ServerDir(s)}"));
        }
        return lines.Count > 0 ? string.Join('\n', lines) : "No hay proyectos.";
    }

    Server Find(string project, string server) =>
        Store.Data.Projects.FirstOrDefault(p => !p.Removed && p.Name.Equals(project, StringComparison.OrdinalIgnoreCase))
            ?.Servers.FirstOrDefault(s => !s.Removed && s.Name.Equals(server, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException($"No existe el servidor {server} en el proyecto {project}. Usa list_servers.");

    async Task<string> Create(string projectName, string name, string softwareName, string version, int ramGb)
    {
        if (string.IsNullOrWhiteSpace(projectName) || string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Faltan el proyecto o el nombre.");
        if (!Enum.TryParse<Software>(softwareName, true, out var software) || !Enum.IsDefined(software))
            throw new InvalidOperationException("software debe ser Paper, Fabric, NeoForge o Velocity.");

        var versions = await Catalog.Versions(software);
        if (version.Length == 0) version = (versions.FirstOrDefault(v => v.Stable) ?? versions[0]).Id;
        else if (versions.All(v => v.Id != version)) throw new InvalidOperationException($"{software} no tiene la versión {version}.");

        var project = Store.Data.Projects.FirstOrDefault(p => !p.Removed && p.Name.Equals(projectName, StringComparison.OrdinalIgnoreCase))
            ?? Store.AddProject(projectName);
        if (project.Servers.Any(s => !s.Removed && s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Ya existe {name} en {project.Name}.");

        var port = Installer.FreePort(Store.Data.Projects.SelectMany(p => p.Servers), software);
        var server = Store.AddServer(project, name, software, version, Math.Clamp(ramGb, 1, 256) * 1024);
        server.Port = port;
        Store.Save();
        window.DrawSidebar();
        window.Refresh();
        return $"Creado {server.Name} ({software} {version}) en el puerto {port}. Carpeta: {Store.ServerDir(server)}. Usa start_server.";
    }

    static string Plain(string line) => string.Concat(Ansi.Parse(line).Select(s => s.Text));

    static string Tail(ServerProcess process, int count) => string.Join('\n', process.History().TakeLast(count).Select(Plain));

    static async Task<string> WaitReady(ServerProcess process)
    {
        var deadline = DateTime.UtcNow.AddMinutes(10);
        while (process.State is ServerState.Preparing or ServerState.Starting && DateTime.UtcNow < deadline) await Task.Delay(300);
        var text = $"Estado: {process.State}\n{Tail(process, 40)}";
        return process.State == ServerState.Running ? text : throw new InvalidOperationException(text);
    }
}
