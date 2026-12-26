using System.Text.Json.Serialization;

namespace McCentral.Core;

public enum Software { Paper, Fabric, NeoForge, Velocity }

public class Server
{
    public string Name { get; set; } = "";
    public string Folder { get; set; } = "";
    public Software Software { get; set; }
    public string Version { get; set; } = "";
    public int RamMb { get; set; } = 2048;
    public int Port { get; set; }
    public int JavaMajor { get; set; }
    public bool Installed { get; set; }
    public bool Removed { get; set; }
    public bool AutoStart { get; set; }
    public List<string> PendingOps { get; set; } = [];
    public List<string> PendingWhitelist { get; set; } = [];
    public List<Addon> Addons { get; set; } = [];
    public string WatchPath { get; set; } = "";
    public bool WatchRestart { get; set; }
    /// <summary>Open the ports on the router while running.</summary>
    public bool Expose { get; set; }
}

/// <summary>Where an installed jar came from, to offer updates.</summary>
public class Addon
{
    public string File { get; set; } = "";
    public AddonSource Source { get; set; }
    public string Id { get; set; } = "";
    public string VersionId { get; set; } = "";
    /// <summary>A plugin or mod of your own, optionally linked to its source folder.</summary>
    public bool Dev { get; set; }
    public string ProjectDir { get; set; } = "";
}

public class Setup
{
    public int RamMb { get; set; } = 2048;
    public Dictionary<string, string> Properties { get; set; } = [];
    public List<string> Ops { get; set; } = [];
    public List<string> Whitelist { get; set; } = [];
}

public class Preset : Setup
{
    public string Name { get; set; } = "";
    public string Folder { get; set; } = "";
    public Software Software { get; set; }
    public bool Removed { get; set; }
}

public class Settings
{
    public bool CloseToTray { get; set; } = true;
    public bool StartMinimized { get; set; }
    /// <summary>Which installed plugins are listed first.</summary>
    public string AddonsFirst { get; set; } = Core.Addons.DevGroup;
}

public class Project
{
    public string Name { get; set; } = "";
    public string Folder { get; set; } = "";
    public bool Removed { get; set; }
    public List<Server> Servers { get; set; } = [];
}

public class AppData
{
    public List<Project> Projects { get; set; } = [];
    public List<Preset> Presets { get; set; } = [];
    public Settings Settings { get; set; } = new();
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppData))]
public partial class DataJson : JsonSerializerContext;
