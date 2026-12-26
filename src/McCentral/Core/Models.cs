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
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppData))]
public partial class DataJson : JsonSerializerContext;
