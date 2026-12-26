using System.IO.Compression;
using System.Text.Json;

namespace McCentral.Core;

public enum AddonSource { Modrinth, Spigot, Manual }

public record Hit(AddonSource Source, string Id, string Title, string Description, long Downloads, string? IconUrl, string PageUrl, bool Downloadable);

public record RemoteFile(string Url, string FileName, string VersionId, string? Sha1, List<string> Dependencies);

/// <summary>Plugins (Paper, Velocity) and mods (Fabric, NeoForge) of one server.</summary>
public static class Addons
{
    const string Modrinth = "https://api.modrinth.com/v2";
    const string Spiget = "https://api.spiget.org/v2";

    public static bool UsesMods(Software software) => software is Software.Fabric or Software.NeoForge;
    public static string Folder(Store store, Server server) => Path.Combine(store.ServerDir(server), Setups.AddonFolder(server.Software));

    static string[] Loaders(Software software) => software switch
    {
        Software.Paper => ["paper", "spigot", "bukkit"],
        Software.Velocity => ["velocity"],
        Software.Fabric => ["fabric"],
        _ => ["neoforge"],
    };

    static string Json(IEnumerable<string> values) => "[" + string.Join(",", values.Select(v => $"\"{v}\"")) + "]";

    public static string SearchUrl(Software software, string version, string query)
    {
        List<string> facets = [Json(Loaders(software).Select(l => $"categories:{l}"))];
        // Proxy plugins are not tied to a game version.
        if (software != Software.Velocity) facets.Add(Json([$"versions:{version}"]));
        if (UsesMods(software))
        {
            facets.Add(Json(["project_type:mod"]));
            facets.Add(Json(["server_side:required", "server_side:optional"]));
        }
        return $"{Modrinth}/search?limit=30&query={Uri.EscapeDataString(query)}&facets={Uri.EscapeDataString($"[{string.Join(",", facets)}]")}";
    }

    public static async Task<List<Hit>> Search(AddonSource source, Server server, string query)
    {
        if (source == AddonSource.Modrinth)
        {
            var json = await Downloads.Json(SearchUrl(server.Software, server.Version, query));
            return json.GetProperty("hits").EnumerateArray().Select(h => new Hit(source,
                Text(h, "project_id"), Text(h, "title"), Text(h, "description"), h.GetProperty("downloads").GetInt64(),
                Text(h, "icon_url"), $"https://modrinth.com/project/{Text(h, "slug")}", true)).ToList();
        }

        var path = query.Length == 0 ? "resources" : $"search/resources/{Uri.EscapeDataString(query)}";
        var url = $"{Spiget}/{path}?size=30&sort=-downloads&fields=name,tag,downloads,external,premium,testedVersions";
        try
        {
            var results = await Downloads.Json(url);
            return results.EnumerateArray().Select(r =>
            {
                var id = r.GetProperty("id").GetInt32().ToString();
                var tested = r.TryGetProperty("testedVersions", out var t) ? t.EnumerateArray().Select(v => v.GetString()).ToList() : [];
                var description = Text(r, "tag") + (tested.Count > 0 ? $"  ·  Probado hasta {tested[^1]}" : "");
                return new Hit(source, id, Text(r, "name"), description, r.GetProperty("downloads").GetInt64(), null,
                    $"https://www.spigotmc.org/resources/{id}", !Flag(r, "external") && !Flag(r, "premium"));
            }).ToList();
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound) { return []; }
    }

    static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
    static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>Newest file of a project for this server, preferring releases.</summary>
    public static async Task<RemoteFile> Latest(AddonSource source, string id, Server server)
    {
        if (source == AddonSource.Spigot)
        {
            var latest = await Downloads.Json($"{Spiget}/resources/{id}/versions/latest");
            return new RemoteFile($"{Spiget}/resources/{id}/download", $"spigot-{id}.jar", latest.GetProperty("id").GetInt32().ToString(), null, []);
        }

        var url = $"{Modrinth}/project/{id}/version?loaders={Uri.EscapeDataString(Json(Loaders(server.Software)))}";
        if (server.Software != Software.Velocity) url += $"&game_versions={Uri.EscapeDataString(Json([server.Version]))}";
        var versions = (await Downloads.Json(url)).EnumerateArray().ToList();
        if (versions.Count == 0) throw new InvalidOperationException($"No hay una versión para {server.Software} {server.Version}.");
        var best = versions.FirstOrDefault(v => Text(v, "version_type") == "release");
        if (best.ValueKind == JsonValueKind.Undefined) best = versions[0];

        var files = best.GetProperty("files").EnumerateArray().ToList();
        var file = files.FirstOrDefault(f => Flag(f, "primary"));
        if (file.ValueKind == JsonValueKind.Undefined) file = files[0];
        var dependencies = best.GetProperty("dependencies").EnumerateArray()
            .Where(d => Text(d, "dependency_type") == "required" && Text(d, "project_id").Length > 0)
            .Select(d => Text(d, "project_id")).ToList();
        return new RemoteFile(Text(file, "url"), Text(file, "filename"), Text(best, "id"), Text(file.GetProperty("hashes"), "sha1"), dependencies);
    }

    /// <summary>Installs a project and, on Modrinth, the dependencies it requires.</summary>
    public static async Task Install(Store store, Server server, AddonSource source, string id)
    {
        var seen = new HashSet<string>();
        var queue = new Queue<string>([id]);
        while (queue.TryDequeue(out var project))
        {
            if (!seen.Add(project)) continue;
            // Dependencies already installed are left as they are.
            if (project != id && server.Addons.Any(a => a.Id == project)) continue;
            var file = await Latest(source, project, server);
            await Download(store, server, file.Url, file.FileName, source, project, file.VersionId, file.Sha1);
            foreach (var dependency in file.Dependencies) queue.Enqueue(dependency);
        }
    }

    public static async Task Download(Store store, Server server, string url, string fileName,
        AddonSource source = AddonSource.Manual, string id = "", string versionId = "", string? sha1 = null)
    {
        var temp = Path.Combine(store.Root, "downloads", Guid.NewGuid().ToString("N") + ".jar");
        try
        {
            await Downloads.File(url, temp);
            if (sha1 is { Length: > 0 })
            {
                await using var stream = File.OpenRead(temp);
                var hash = Convert.ToHexString(await System.Security.Cryptography.SHA1.HashDataAsync(stream));
                if (!hash.Equals(sha1, StringComparison.OrdinalIgnoreCase)) throw new IOException("El archivo descargado no coincide con su hash.");
            }
            AddFile(store, server, temp, fileName, source, id, versionId);
        }
        finally { File.Delete(temp); }
    }

    /// <summary>Copies a jar into the server after checking it is the right kind for it.</summary>
    public static string AddFile(Store store, Server server, string path, string? fileName = null,
        AddonSource source = AddonSource.Manual, string id = "", string versionId = "")
    {
        Validate(path, server.Software);
        var name = Path.GetFileName(fileName ?? path);
        if (!name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) name += ".jar";
        var folder = Folder(store, server);
        Directory.CreateDirectory(folder);
        File.Copy(path, Path.Combine(folder, name), true);

        // An update usually has a new file name; drop the one it replaces.
        foreach (var old in server.Addons.Where(a => id.Length > 0 && a.Id == id && a.Source == source && a.File != name).ToList())
        {
            File.Delete(Path.Combine(folder, old.File));
            server.Addons.Remove(old);
        }
        server.Addons.RemoveAll(a => a.File == name);
        server.Addons.Add(new Addon { File = name, Source = source, Id = id, VersionId = versionId });
        store.Save();
        return name;
    }

    public static void Validate(string jar, Software software)
    {
        string[] markers = software switch
        {
            Software.Paper => ["plugin.yml", "paper-plugin.yml"],
            Software.Velocity => ["velocity-plugin.json"],
            Software.Fabric => ["fabric.mod.json"],
            _ => ["META-INF/neoforge.mods.toml", "META-INF/mods.toml"],
        };
        try
        {
            using var zip = ZipFile.OpenRead(jar);
            if (markers.Any(m => zip.GetEntry(m) is not null)) return;
        }
        catch (InvalidDataException) { throw new InvalidOperationException("El archivo no es un .jar válido."); }
        var kind = UsesMods(software) ? "un mod" : "un plugin";
        throw new InvalidOperationException($"Ese .jar no es {kind} de {software}.");
    }

    public static List<string> Installed(Store store, Server server)
    {
        var folder = Folder(store, server);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f))
            .Where(f => f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>A disabled jar stays on disk but the server does not load it.</summary>
    public static void SetEnabled(Store store, Server server, string file, bool enabled)
    {
        var folder = Folder(store, server);
        var target = enabled ? file[..^".disabled".Length] : file + ".disabled";
        File.Move(Path.Combine(folder, file), Path.Combine(folder, target), true);
        foreach (var addon in server.Addons.Where(a => a.File == file)) addon.File = target;
        store.Save();
    }

    public static void Delete(Store store, Server server, string file)
    {
        File.Delete(Path.Combine(Folder(store, server), Path.GetFileName(file)));
        server.Addons.RemoveAll(a => a.File == file);
        store.Save();
    }

    /// <summary>Jar assets of the latest release (or the tagged one) of a GitHub repository URL.</summary>
    public static async Task<List<(string Name, string Url)>> GitHubJars(string repositoryUrl)
    {
        var (repo, tag) = ParseGitHub(repositoryUrl);
        var release = await Downloads.Json($"https://api.github.com/repos/{repo}/releases/{(tag is null ? "latest" : $"tags/{tag}")}");
        return release.GetProperty("assets").EnumerateArray()
            .Select(a => (Name: Text(a, "name"), Url: Text(a, "browser_download_url")))
            .Where(a => a.Name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public static (string Repo, string? Tag) ParseGitHub(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Host is not ("github.com" or "www.github.com"))
            throw new InvalidOperationException("Pega la dirección de un repositorio de GitHub.");
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) throw new InvalidOperationException("Falta el nombre del repositorio.");
        var tag = parts is [_, _, "releases", "tag", var t] ? t : null;
        return ($"{parts[0]}/{parts[1].Replace(".git", "")}", tag);
    }
}
