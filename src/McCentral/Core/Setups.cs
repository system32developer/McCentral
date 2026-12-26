namespace McCentral.Core;

/// <summary>Reads and applies the editable part of a server, shared by the config tab and presets.</summary>
public static class Setups
{
    public static readonly Dictionary<string, string> DefaultProperties = new()
    {
        ["gamemode"] = "survival", ["difficulty"] = "easy", ["level-type"] = "minecraft:normal", ["level-seed"] = "",
        ["online-mode"] = "true", ["white-list"] = "false", ["max-players"] = "20", ["motd"] = "A Minecraft Server",
    };

    static string PropertiesFile(Store store, Server s) => Path.Combine(store.ServerDir(s), "server.properties");
    static string OpsFile(Store store, Server s) => Path.Combine(store.ServerDir(s), "ops.json");
    static string WhitelistFile(Store store, Server s) => Path.Combine(store.ServerDir(s), "whitelist.json");
    public static string AddonFolder(Software software) => software is Software.Fabric or Software.NeoForge ? "mods" : "plugins";

    public static Setup Read(Store store, Server server)
    {
        var file = PropertiesFile(store, server);
        var current = File.Exists(file) ? Config.ReadProperties(File.ReadAllLines(file)) : [];
        return new Setup
        {
            RamMb = server.RamMb,
            Properties = DefaultProperties.ToDictionary(p => p.Key, p => current.GetValueOrDefault(p.Key, p.Value)),
            Ops = Config.ReadNames(OpsFile(store, server)).Union(server.PendingOps, StringComparer.OrdinalIgnoreCase).ToList(),
            Whitelist = Config.ReadNames(WhitelistFile(store, server)).Union(server.PendingWhitelist, StringComparer.OrdinalIgnoreCase).ToList(),
        };
    }

    /// <summary>Saves a setup. Name changes are sent live when the server runs, otherwise on its next start.</summary>
    public static void Apply(Store store, Server server, Setup setup, ServerProcess? process)
    {
        var before = Read(store, server);
        server.RamMb = setup.RamMb;
        if (server.Software != Software.Velocity)
        {
            var values = setup.Properties.ToDictionary();
            values["server-port"] = server.Port.ToString();
            var file = PropertiesFile(store, server);
            var lines = File.Exists(file) ? File.ReadAllLines(file) : [];
            Directory.CreateDirectory(store.ServerDir(server));
            File.WriteAllLines(file, Config.SetProperties(lines, values));

            Sync(server, process, before.Ops, setup.Ops, server.PendingOps, "op", "deop", OpsFile(store, server));
            Sync(server, process, before.Whitelist, setup.Whitelist, server.PendingWhitelist, "whitelist add", "whitelist remove", WhitelistFile(store, server));
        }
        store.Save();
    }

    static void Sync(Server server, ServerProcess? process, List<string> before, List<string> after, List<string> pending,
        string add, string remove, string file)
    {
        var running = process?.State == ServerState.Running;
        foreach (var name in after.Except(before, StringComparer.OrdinalIgnoreCase).Where(Config.IsPlayerName))
        {
            if (running) process!.Send($"{add} {name}");
            else pending.Add(name);
        }
        foreach (var name in before.Except(after, StringComparer.OrdinalIgnoreCase))
        {
            pending.RemoveAll(p => p.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (running) process!.Send($"{remove} {name}");
            else Config.RemoveName(file, name);
        }
    }

    public static Preset SaveAsPreset(Store store, Server server, string name)
    {
        var setup = Read(store, server);
        var preset = new Preset
        {
            Name = name.Trim(), Software = server.Software, Folder = Guid.NewGuid().ToString("N"),
            RamMb = setup.RamMb, Properties = setup.Properties, Ops = setup.Ops, Whitelist = setup.Whitelist,
        };
        var source = Path.Combine(store.ServerDir(server), AddonFolder(server.Software));
        if (Directory.Exists(source)) Copy(source, Path.Combine(store.Root, "presets", preset.Folder));
        store.Data.Presets.Add(preset);
        store.Save();
        return preset;
    }

    public static void ApplyPreset(Store store, Server server, Preset preset)
    {
        var jars = Path.Combine(store.Root, "presets", preset.Folder);
        // Plugins and mods are only portable between servers of the same software.
        if (preset.Software == server.Software && Directory.Exists(jars))
            Copy(jars, Path.Combine(store.ServerDir(server), AddonFolder(server.Software)));
        var ram = server.RamMb;
        Apply(store, server, new Setup
        {
            RamMb = ram, Properties = preset.Properties, Ops = preset.Ops, Whitelist = preset.Whitelist,
        }, null);
    }

    static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var jar in Directory.EnumerateFiles(from, "*.jar"))
            File.Copy(jar, Path.Combine(to, Path.GetFileName(jar)), true);
    }

    /// <summary>Marks the server for a fresh download of another version. Worlds are not touched.</summary>
    public static void ChangeVersion(Store store, Server server, string version)
    {
        var neoForge = Path.Combine(store.ServerDir(server), "libraries", "net", "neoforged");
        // Old argument files would otherwise be picked up again.
        if (server.Software == Software.NeoForge && Directory.Exists(neoForge)) Directory.Delete(neoForge, true);
        server.Version = version;
        server.Installed = false;
        server.JavaMajor = 0;
        store.Save();
    }
}
