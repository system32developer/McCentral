using System.IO.Compression;

namespace McCentral.Core;

public static class Java
{
    static string Dir(string root, int major) => Path.Combine(root, "java", major.ToString());

    static string? Find(string dir) => Directory.Exists(dir)
        ? Directory.EnumerateFiles(dir, "java.exe", SearchOption.AllDirectories).FirstOrDefault()
        : null;

    /// <summary>Returns java.exe for the given major version, downloading Temurin if needed.</summary>
    public static async Task<string> Ensure(string root, int major, IProgress<string> status)
    {
        var dir = Dir(root, major);
        if (Find(dir) is { } existing) return existing;

        status.Report($"Descargando Java {major}...");
        var zip = Path.Combine(root, "java", $"{major}.zip");
        var temp = dir + ".tmp";
        var progress = new Progress<double>(p => status.Report($"Descargando Java {major}... {p:P0}"));
        try
        {
            await Downloads.File(Url(major, "jre"), zip, null, progress);
        }
        catch (HttpRequestException)
        {
            // Some majors (16, for one) have no JRE build.
            await Downloads.File(Url(major, "jdk"), zip, null, progress);
        }

        status.Report($"Instalando Java {major}...");
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        await Task.Run(() => ZipFile.ExtractToDirectory(zip, temp));
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.Move(temp, dir);
        File.Delete(zip);
        return Find(dir) ?? throw new IOException($"Java {major} no contiene java.exe.");
    }

    static string Url(int major, string image) =>
        $"https://api.adoptium.net/v3/binary/latest/{major}/ga/windows/x64/{image}/hotspot/normal/eclipse";
}
