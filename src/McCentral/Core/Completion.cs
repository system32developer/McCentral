namespace McCentral.Core;

/// <summary>Command and player name completion for the console; the server offers none over its input.</summary>
public static class Completion
{
    // One command shape per entry: words to type, "a|b" for a choice, "@" for a player.
    static readonly string[] Game =
    [
        "ban @", "ban-ip @", "banlist ips|players", "clear @", "defaultgamemode survival|creative|adventure|spectator",
        "deop @", "difficulty peaceful|easy|normal|hard", "effect give|clear @", "enchant @", "experience add|set|query @",
        "gamemode survival|creative|adventure|spectator @", "gamerule keepInventory|doDaylightCycle|doWeatherCycle|doMobSpawning|mobGriefing true|false",
        "give @", "help", "kick @", "kill @", "list", "me", "msg @", "mspt", "op @", "pardon @", "pardon-ip", "plugins",
        "reload confirm", "save-all flush", "save-off", "save-on", "say", "seed", "setworldspawn", "spawnpoint @", "stop",
        "summon", "teleport @ @", "tell @", "time set day|noon|night|midnight", "time add|query", "title @", "tp @ @", "tps",
        "version", "weather clear|rain|thunder", "whitelist add|remove @", "whitelist list|off|on|reload", "worldborder set|add|center|get", "xp add|set|query @",
    ];

    static readonly string[] Proxy = ["glist all", "send @", "server", "shutdown", "velocity plugins|reload|version|dump|info"];

    /// <summary>Full lines that could continue what is typed; empty when there is nothing to add.</summary>
    public static List<string> Suggest(string line, IReadOnlyList<string> players, bool proxy)
    {
        var words = line.TrimStart('/').Split(' ');
        var typed = words[^1];
        var at = words.Length - 1;
        var before = words[..at];
        if (at == 0 && typed.Length == 0) return [];

        var shapes = (proxy ? Proxy : Game).Select(s => s.Split(' ')).ToList();
        var found = shapes
            .Where(s => s.Length > at && before.Select((word, i) => Matches(s[i], word)).All(x => x))
            .SelectMany(s => s[at] == "@" ? players : s[at].Split('|'))
            .ToList();
        // Plugin commands are unknown here, but their arguments are often player names.
        if (at > 0 && !shapes.Any(s => s[0].Equals(before[0], StringComparison.OrdinalIgnoreCase))) found.AddRange(players);

        return found
            .Where(c => c.StartsWith(typed, StringComparison.OrdinalIgnoreCase) && !c.Equals(typed, StringComparison.Ordinal))
            .Distinct()
            .Select(c => string.Join(' ', before.Append(c)))
            .ToList();
    }

    static bool Matches(string token, string word) =>
        token == "@" ? word.Length > 0 : token.Split('|').Contains(word, StringComparer.OrdinalIgnoreCase);
}
