using System.Text.Json;

namespace McCentral.Core;

public record GameVersion(string Id, bool Stable);

public static class Catalog
{
    const string Fill = "https://fill.papermc.io/v3/projects";
    const string Fabric = "https://meta.fabricmc.net/v2/versions";
    const string NeoMaven = "https://maven.neoforged.net";
    const string MojangManifest = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";

    public static readonly Comparer<string> VersionOrder = Comparer<string>.Create((a, b) =>
    {
        static int[] Numbers(string v) => v.Split('-')[0].Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
        int[] x = Numbers(a), y = Numbers(b);
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var diff = (i < x.Length ? x[i] : 0) - (i < y.Length ? y[i] : 0);
            if (diff != 0) return diff;
        }
        // Same numbers: a release outranks its -rc / -beta.
        var suffix = a.Contains('-').CompareTo(b.Contains('-'));
        return suffix != 0 ? -suffix : string.CompareOrdinal(a, b);
    });

    public static string MinecraftOfNeoForge(string neo)
    {
        var p = neo.Split('-')[0].Split('.');
        // Year-based versions (26.x) are MC version + build; older ones drop the leading "1.".
        if (int.Parse(p[0]) >= 25) return p[2] == "0" ? $"{p[0]}.{p[1]}" : $"{p[0]}.{p[1]}.{p[2]}";
        return p[1] == "0" ? $"1.{p[0]}" : $"1.{p[0]}.{p[1]}";
    }

    static async Task<List<string>> NeoForgeBuilds()
    {
        var json = await Downloads.Json($"{NeoMaven}/api/maven/versions/releases/net/neoforged/neoforge");
        return json.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!)
            .Where(v => char.IsDigit(v[0]) && !v.StartsWith('0') && !v.Contains('+')).ToList();
    }

    /// <summary>Newest first.</summary>
    public static async Task<List<GameVersion>> Versions(Software software)
    {
        IEnumerable<GameVersion> versions;
        switch (software)
        {
            case Software.Paper or Software.Velocity:
                var project = await Downloads.Json($"{Fill}/{software.ToString().ToLowerInvariant()}");
                versions = project.GetProperty("versions").EnumerateObject()
                    .SelectMany(group => group.Value.EnumerateArray())
                    .Select(v => v.GetString()!)
                    // Velocity only ships SNAPSHOT-named versions for its current line.
                    .Select(v => new GameVersion(v, !v.Contains('-')));
                break;
            case Software.Fabric:
                var game = await Downloads.Json($"{Fabric}/game");
                versions = game.EnumerateArray().Select(v =>
                    new GameVersion(v.GetProperty("version").GetString()!, v.GetProperty("stable").GetBoolean()));
                // Snapshot names like 25w14a do not sort numerically; keep Fabric's own order.
                return versions.ToList();
            default:
                versions = (await NeoForgeBuilds()).GroupBy(MinecraftOfNeoForge)
                    .Select(g => new GameVersion(g.Key, g.Any(b => !b.Contains('-'))));
                break;
        }
        var sorted = versions.OrderByDescending(v => v.Id, VersionOrder).ToList();
        if (software == Software.Paper) await MarkPaperBetas(sorted);
        return sorted;
    }

    /// <summary>A new Paper version has a release name long before it has a stable build.</summary>
    static async Task MarkPaperBetas(List<GameVersion> versions)
    {
        // shortcut: only the 6 newest releases are checked, older ones are long stable.
        await Task.WhenAll(versions.Where(v => v.Stable).Take(6).ToList().Select(async version =>
        {
            var build = await Downloads.Json($"{Fill}/paper/versions/{version.Id}/builds/latest");
            if (build.GetProperty("channel").GetString() != "STABLE")
                versions[versions.IndexOf(version)] = version with { Stable = false };
        }));
    }

    public static async Task<(string Url, string? Sha256)> ServerDownload(Software software, string version)
    {
        switch (software)
        {
            case Software.Paper or Software.Velocity:
                var build = await Downloads.Json($"{Fill}/{software.ToString().ToLowerInvariant()}/versions/{version}/builds/latest");
                var file = build.GetProperty("downloads").GetProperty("server:default");
                return (file.GetProperty("url").GetString()!, file.GetProperty("checksums").GetProperty("sha256").GetString());
            case Software.Fabric:
                var loader = await FirstStable($"{Fabric}/loader");
                var installer = await FirstStable($"{Fabric}/installer");
                return ($"{Fabric}/loader/{version}/{loader}/{installer}/server/jar", null);
            default:
                var builds = (await NeoForgeBuilds()).Where(b => MinecraftOfNeoForge(b) == version).ToList();
                var best = builds.OrderByDescending(b => !b.Contains('-')).ThenByDescending(b => b, VersionOrder).First();
                return ($"{NeoMaven}/releases/net/neoforged/neoforge/{best}/neoforge-{best}-installer.jar", null);
        }
    }

    static async Task<string> FirstStable(string url) =>
        (await Downloads.Json(url)).EnumerateArray().First(v => v.GetProperty("stable").GetBoolean())
            .GetProperty("version").GetString()!;

    public static async Task<int> JavaMajor(Software software, string version)
    {
        if (software == Software.Velocity)
        {
            var info = await Downloads.Json($"{Fill}/velocity/versions/{version}");
            return info.GetProperty("version").GetProperty("java").GetProperty("version").GetProperty("minimum").GetInt32();
        }
        var manifest = await Downloads.Json(MojangManifest);
        var entry = manifest.GetProperty("versions").EnumerateArray().First(v => v.GetProperty("id").GetString() == version);
        var detail = await Downloads.Json(entry.GetProperty("url").GetString()!);
        // Very old versions predate the javaVersion field and run on Java 8.
        return detail.TryGetProperty("javaVersion", out var java) ? java.GetProperty("majorVersion").GetInt32() : 8;
    }
}
