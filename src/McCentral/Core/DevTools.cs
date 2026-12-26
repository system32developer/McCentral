namespace McCentral.Core;

public static class DevTools
{
    public static string? OnPath(params string[] names) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(dir => names.Select(name => Path.Combine(dir, name)))
            .FirstOrDefault(File.Exists);

    /// <summary>Opens a terminal running Claude Code in a folder.</summary>
    public static void OpenClaude(string folder)
    {
        var claude = OnPath("claude.exe", "claude.cmd") ?? throw new InvalidOperationException("No encontré Claude Code en este PC.");
        Directory.CreateDirectory(folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/k \"\"{claude}\"\"")
        {
            WorkingDirectory = folder, UseShellExecute = true,
        });
    }

    /// <summary>Newest jar matching a path such as C:\code\x\build\libs\*.jar, skipping sources and javadoc.</summary>
    public static FileInfo? NewestJar(string pattern)
    {
        var folder = Path.GetDirectoryName(pattern);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
        return new DirectoryInfo(folder).GetFiles(Path.GetFileName(pattern))
            .Where(f => f.Extension.Equals(".jar", StringComparison.OrdinalIgnoreCase)
                && !f.Name.EndsWith("-sources.jar") && !f.Name.EndsWith("-javadoc.jar"))
            .MaxBy(f => f.LastWriteTimeUtc);
    }
}
