using System.IO.Compression;
using System.Text.Json;

namespace McCentral.Core;

public enum AddonSource { Modrinth, Spigot, Manual, GitHub, BuiltByBit }

public record Hit(AddonSource Source, string Id, string Title, string Description, long Downloads, string? IconUrl, string PageUrl, bool Downloadable, bool Declared = true);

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

    /// <summary>
    /// Versions a jar may declare and still count for this server. A plugin built for 26.4 also covers its
    /// hotfix 26.4.1 (year-based numbering only: 1.21.8 is not 1.21). Mods stay on the exact version.
    /// </summary>
    public static string[] GameVersions(Software software, string version) =>
        !UsesMods(software) && version.Split('.') is [var year, var drop, _] && int.TryParse(year, out var y) && y >= 25
            ? [version, $"{year}.{drop}"]
            : [version];

    static string Json(IEnumerable<string> values) => "[" + string.Join(",", values.Select(v => $"\"{v}\"")) + "]";

    public static string SearchUrl(Software software, string version, string query)
    {
        List<string> facets = [Json(Loaders(software).Select(l => $"categories:{l}"))];
        // Mods only load on their exact version. Plugins usually keep working on newer ones, so they are not hidden.
        if (UsesMods(software))
        {
            facets.Add(Json([$"versions:{version}"]));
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
                Text(h, "icon_url"), $"https://modrinth.com/project/{Text(h, "slug")}", true,
                server.Software == Software.Velocity || h.GetProperty("versions").EnumerateArray().Any(v => GameVersions(server.Software, server.Version).Contains(v.GetString())))).ToList();
        }

        var path = query.Length == 0 ? "resources" : $"search/resources/{Uri.EscapeDataString(query)}";
        var url = $"{Spiget}/{path}?size=30&sort=-downloads&fields=name,tag,downloads,external,premium,testedVersions,icon";
        try
        {
            var results = await Downloads.Json(url);
            return results.EnumerateArray().Select(r =>
            {
                var id = r.GetProperty("id").GetInt32().ToString();
                var tested = r.TryGetProperty("testedVersions", out var t) ? t.EnumerateArray().Select(v => v.GetString()).ToList() : [];
                var description = Text(r, "tag") + (tested.Count > 0 ? $"  ·  Probado hasta {tested[^1]}" : "");
                var icon = r.TryGetProperty("icon", out var i) && Text(i, "data").Length > 0 ? "data:" + Text(i, "data") : null;
                return new Hit(source, id, Text(r, "name"), description, r.GetProperty("downloads").GetInt64(), icon,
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
        if (server.Software != Software.Velocity) url += $"&game_versions={Uri.EscapeDataString(Json(GameVersions(server.Software, server.Version)))}";
        var versions = (await Downloads.Json(url)).EnumerateArray().ToList();
        if (versions.Count == 0 && server.Software == Software.Paper)
            versions = NewestGameFirst((await Downloads.Json(url.Split("&game_versions=")[0])).EnumerateArray()).ToList();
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

    /// <summary>
    /// Orders by the newest game version each file declares: the latest upload can be a build for 1.8 only.
    /// </summary>
    public static IEnumerable<JsonElement> NewestGameFirst(IEnumerable<JsonElement> versions) => versions.OrderByDescending(
        v => v.GetProperty("game_versions").EnumerateArray().Select(g => g.GetString()!).Max(Catalog.VersionOrder) ?? "",
        Catalog.VersionOrder);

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
        AddonSource source = AddonSource.Manual, string id = "", string versionId = "", bool dev = false)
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
        // A rebuilt jar keeps the link it had.
        var previous = source == AddonSource.Manual ? server.Addons.FirstOrDefault(a => a.File == name && a.Source == source) : null;
        var project = previous?.ProjectDir is { Length: > 0 } linked ? linked : dev ? FindProject(path) : "";
        server.Addons.RemoveAll(a => a.File == name);
        server.Addons.Add(new Addon
        {
            File = name, Source = source, Id = id, VersionId = versionId,
            Dev = dev || previous?.Dev == true, ProjectDir = project,
        });
        store.Save();
        return name;
    }

    public const string DevGroup = "Desarrollo";

    /// <summary>Source folder a built jar came from: the nearest Gradle root or repository, else the outermost Maven one.</summary>
    public static string FindProject(string jar)
    {
        var fallback = "";
        for (var dir = new FileInfo(Path.GetFullPath(jar)).Directory; dir is not null; dir = dir.Parent)
        {
            bool Has(string name) => Path.Exists(Path.Combine(dir.FullName, name));
            if (Has("settings.gradle.kts") || Has("settings.gradle") || Has(".git")) return dir.FullName;
            if (Has("pom.xml") || Has("build.gradle.kts") || Has("build.gradle")) fallback = dir.FullName;
        }
        return fallback;
    }

    /// <summary>Marks an installed jar as your own and links its source folder; an empty folder undoes it.</summary>
    public static void Link(Store store, Server server, string file, string folder)
    {
        if (!Installed(store, server).Contains(file)) throw new InvalidOperationException($"No está instalado: {file}");
        if (folder.Length > 0 && !Directory.Exists(folder)) throw new InvalidOperationException($"No existe la carpeta {folder}");
        var addon = server.Addons.FirstOrDefault(a => a.File == file);
        if (addon is null) server.Addons.Add(addon = new Addon { File = file, Source = AddonSource.Manual });
        addon.Dev = folder.Length > 0;
        addon.ProjectDir = folder.Length > 0 ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) : "";
        store.Save();
    }

    /// <summary>What an installed jar can be listed first by: development, its workspace, its project and its source.</summary>
    public static List<string> Groups(Addon? addon)
    {
        List<string> groups = [];
        if (addon?.Dev == true) groups.Add(DevGroup);
        if (addon?.ProjectDir is { Length: > 0 } dir)
        {
            if (Path.GetFileName(Path.GetDirectoryName(dir)) is { Length: > 0 } workspace) groups.Add(workspace);
            groups.Add(Path.GetFileName(dir));
        }
        groups.Add((addon?.Source ?? AddonSource.Manual).ToString());
        return groups;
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

    /// <summary>Bytes of an icon given as a URL or, as Spiget sends them, "data:" plus base64.</summary>
    public static async Task<byte[]> Image(string source) => source.StartsWith("data:")
        ? Convert.FromBase64String(source[5..])
        : await Downloads.Http.GetByteArrayAsync(source);

    /// <summary>Logo of an installed jar, cached on disk. Unknown jars are looked up on Modrinth by hash.</summary>
    public static async Task<byte[]?> Icon(Store store, Server server, string file)
    {
        var path = Path.Combine(Folder(store, server), file);
        var addon = server.Addons.FirstOrDefault(a => a.File == file);
        string hash = "", id = addon?.Id ?? "";
        if (id.Length == 0)
        {
            await using var stream = File.OpenRead(path);
            hash = Convert.ToHexString(await System.Security.Cryptography.SHA1.HashDataAsync(stream)).ToLowerInvariant();
        }
        var cache = Path.Combine(store.Root, "icons", id.Length > 0 ? $"{addon!.Source}-{id}" : hash);
        if (File.Exists(cache)) return await File.ReadAllBytesAsync(cache);

        string url;
        if (id.Length > 0 && addon!.Source == AddonSource.Spigot)
        {
            var resource = await Downloads.Json($"{Spiget}/resources/{id}?fields=icon");
            var data = resource.TryGetProperty("icon", out var i) ? Text(i, "data") : "";
            url = data.Length > 0 ? "data:" + data : "";
        }
        else
        {
            if (id.Length == 0) id = Text(await Downloads.Json($"{Modrinth}/version_file/{hash}?algorithm=sha1"), "project_id");
            url = Text(await Downloads.Json($"{Modrinth}/project/{id}"), "icon_url");
        }
        if (url.Length == 0) return null;

        var bytes = await Image(url);
        Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        await File.WriteAllBytesAsync(cache, bytes);
        return bytes;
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

    /// <summary>The jar whose name is, or contains, what was asked; with nothing asked there must be only one.</summary>
    public static (string Name, string Url) PickJar(IReadOnlyList<(string Name, string Url)> jars, string wanted)
    {
        var found = jars.Where(j => j.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0) found = jars.Where(j => j.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 1) return found[0];
        throw new InvalidOperationException(jars.Count == 0 ? "Ese release no tiene archivos .jar"
            : $"Indica cuál en 'file': {string.Join(", ", jars.Select(j => j.Name))}");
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
