using System.Text.Json;

namespace McCentral.Core;

public class Store
{
    public string Root { get; }
    public AppData Data { get; }
    string DataFile => Path.Combine(Root, "data.json");

    public static string DefaultRoot => Environment.GetEnvironmentVariable("MCCENTRAL_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "McCentral");

    public Store(string root)
    {
        Root = Path.GetFullPath(root);
        Directory.CreateDirectory(Root);
        Data = File.Exists(DataFile)
            ? JsonSerializer.Deserialize(File.ReadAllText(DataFile), DataJson.Default.AppData)!
            : new AppData();
    }

    readonly object saveLock = new();

    public void Save()
    {
        lock (saveLock) Write();
    }

    void Write()
    {
        // Write aside and swap so a crash never leaves a truncated data.json.
        var temp = DataFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(Data, DataJson.Default.AppData));
        File.Move(temp, DataFile, true);
    }

    public string ProjectDir(Project p) => Path.Combine(Root, "projects", p.Folder);
    public string ServerDir(Server s) => Path.Combine(Root, "projects", s.Folder);

    public Project AddProject(string name)
    {
        var project = new Project { Name = name.Trim(), Folder = FreeFolder("", name) };
        Directory.CreateDirectory(ProjectDir(project));
        Data.Projects.Add(project);
        Save();
        return project;
    }

    public Server AddServer(Project project, string name, Software software, string version, int ramMb)
    {
        var server = new Server
        {
            Name = name.Trim(), Folder = FreeFolder(project.Folder, name),
            Software = software, Version = version, RamMb = ramMb,
        };
        Directory.CreateDirectory(ServerDir(server));
        project.Servers.Add(server);
        Save();
        return server;
    }

    public void SetRemoved(Server server, bool removed) { server.Removed = removed; Save(); }
    public void SetRemoved(Project project, bool removed) { project.Removed = removed; Save(); }

    public void DeletePermanently(Project project, Server server)
    {
        DeleteFolder(ServerDir(server));
        project.Servers.Remove(server);
        Save();
    }

    public void DeletePermanently(Project project)
    {
        DeleteFolder(ProjectDir(project));
        Data.Projects.Remove(project);
        Save();
    }

    void DeleteFolder(string dir)
    {
        var full = Path.GetFullPath(dir);
        var projects = Path.Combine(Root, "projects") + Path.DirectorySeparatorChar;
        if (!full.StartsWith(projects, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Carpeta fuera de McCentral: {full}");
        if (Directory.Exists(full)) Directory.Delete(full, true);
    }

    string FreeFolder(string parent, string name)
    {
        var safe = new string(name.Trim().Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray()).Trim('-');
        string[] reserved = ["con", "prn", "aux", "nul", "com1", "com2", "com3", "com4", "lpt1", "lpt2", "lpt3"];
        if (safe.Length == 0 || reserved.Contains(safe.ToLowerInvariant())) safe += "srv";

        for (var i = 1; ; i++)
        {
            var folder = Path.Combine(parent, i == 1 ? safe : $"{safe}-{i}");
            if (!Directory.Exists(Path.Combine(Root, "projects", folder))) return folder;
        }
    }
}
