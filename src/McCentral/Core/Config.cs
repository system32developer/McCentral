using System.Text.Json;
using System.Text.RegularExpressions;

namespace McCentral.Core;

/// <summary>Pure text edits of the files Minecraft and Velocity own, keeping everything else as it was.</summary>
public static partial class Config
{
    public static Dictionary<string, string> ReadProperties(IEnumerable<string> lines) => lines
        .Where(l => !l.StartsWith('#') && l.Contains('='))
        .Select(l => l.Split('=', 2))
        .GroupBy(p => p[0].Trim())
        .ToDictionary(g => g.Key, g => Unescape(g.Last()[1]));

    public static List<string> SetProperties(IEnumerable<string> lines, IReadOnlyDictionary<string, string> values)
    {
        var left = values.ToDictionary();
        var result = lines.Select(line =>
        {
            var key = line.Split('=', 2)[0].Trim();
            return !line.StartsWith('#') && left.Remove(key, out var value) ? $"{key}={Escape(value)}" : line;
        }).ToList();
        result.AddRange(left.Select(p => $"{p.Key}={Escape(p.Value)}"));
        return result;
    }

    static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n");
    static string Unescape(string value) => Regex.Replace(value, @"\\(.)", m => m.Groups[1].Value == "n" ? "\n" : m.Groups[1].Value);

    // A running server keeps some of its files open, so they are read and written sharing access.
    public static string[] ReadLines(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line) lines.Add(line);
        return [.. lines];
    }

    public static void WriteLines(string file, IEnumerable<string> lines)
    {
        using var stream = new FileStream(file, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        stream.SetLength(0);
        using var writer = new StreamWriter(stream);
        foreach (var line in lines) writer.WriteLine(line);
    }

    public static bool IsPlayerName(string name) => PlayerName().IsMatch(name);

    /// <summary>Returns the player and whether they joined, or null for any other line.</summary>
    public static (string Name, bool Joined)? PlayerEvent(string line)
    {
        var text = string.Concat(Ansi.Parse(line).Select(s => s.Text));
        var match = JoinLeave().Match(text);
        if (match.Success) return (match.Groups[1].Value, match.Groups[2].Value == "joined");
        match = ProxyJoinLeave().Match(text);
        return match.Success ? (match.Groups[1].Value, match.Groups[2].Value == "connected") : null;
    }

    [GeneratedRegex(@"^\.?\w{1,16}$")]
    private static partial Regex PlayerName();

    // Anchored right after the log prefix so chat messages cannot fake it.
    [GeneratedRegex(@"^\[[^\]]*(?:INFO\]|\] \[Server thread/INFO\](?: \[[^\]]*\])?): (?:System chat: )?(\.?\w{1,16}) (joined|left) the game$")]
    private static partial Regex JoinLeave();

    [GeneratedRegex(@"^\[[^\]]*INFO\]: \[connected player\] (\.?\w{1,16}) \([^)]*\) has (connected|disconnected)")]
    private static partial Regex ProxyJoinLeave();

    /// <summary>Names in ops.json or whitelist.json.</summary>
    public static List<string> ReadNames(string file)
    {
        if (!File.Exists(file)) return [];
        try
        {
            using var doc = JsonDocument.Parse(string.Join('\n', ReadLines(file)));
            return doc.RootElement.EnumerateArray().Select(e => e.GetProperty("name").GetString()!).ToList();
        }
        catch (JsonException) { return []; }
    }

    public static void RemoveName(string file, string name)
    {
        if (!File.Exists(file)) return;
        var array = System.Text.Json.Nodes.JsonNode.Parse(string.Join('\n', ReadLines(file)))!.AsArray();
        foreach (var entry in array.Where(e => string.Equals((string?)e?["name"], name, StringComparison.OrdinalIgnoreCase)).ToList())
            array.Remove(entry);
        WriteLines(file, [array.ToJsonString()]);
    }

    /// <summary>Points velocity.toml at the given backends with modern forwarding.</summary>
    public static string LinkVelocity(string toml, IReadOnlyList<(string Name, int Port)> servers)
    {
        var result = new List<string>();
        var skipping = false;
        var written = false;

        void WriteServers()
        {
            result.Add("[servers]");
            result.AddRange(servers.Select(s => $"{s.Name} = \"127.0.0.1:{s.Port}\""));
            var order = servers.OrderByDescending(s => s.Name.Contains("lobby")).Select(s => $"\"{s.Name}\"");
            result.Add($"try = [{string.Join(", ", order)}]");
            result.Add("");
            written = true;
        }

        foreach (var line in toml.Replace("\r", "").Split('\n'))
        {
            if (line.StartsWith('['))
            {
                skipping = line.Trim() is "[servers]" or "[forced-hosts]";
                if (line.Trim() == "[servers]") WriteServers();
                // The sample forced hosts point at servers that no longer exist.
                if (line.Trim() == "[forced-hosts]") result.AddRange(["[forced-hosts]", ""]);
            }
            if (skipping) continue;
            result.Add(line.StartsWith("player-info-forwarding-mode") ? "player-info-forwarding-mode = \"modern\"" : line);
        }
        if (!written) WriteServers();
        return string.Join('\n', result);
    }

    /// <summary>Enables proxies.velocity in paper-global.yml.</summary>
    public static string LinkPaper(string yaml, string secret)
    {
        var lines = yaml.Replace("\r", "").Split('\n');
        bool inProxies = false, inVelocity = false;
        var changed = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length > 0 && !char.IsWhiteSpace(line[0])) (inProxies, inVelocity) = (line.StartsWith("proxies:"), false);
            else if (inProxies && line.StartsWith("  ") && !line.StartsWith("   ")) inVelocity = line.Trim() == "velocity:";
            else if (inVelocity && line.TrimStart().StartsWith("enabled:")) { lines[i] = "    enabled: true"; changed++; }
            else if (inVelocity && line.TrimStart().StartsWith("secret:")) { lines[i] = $"    secret: '{secret.Replace("'", "''")}'"; changed++; }
        }
        if (changed != 2) throw new InvalidOperationException("paper-global.yml no tiene la sección proxies.velocity.");
        return string.Join('\n', lines);
    }
}
