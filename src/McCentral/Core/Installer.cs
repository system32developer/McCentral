using System.Diagnostics;
using System.Net.NetworkInformation;

namespace McCentral.Core;

public static class Installer
{
    /// <summary>Makes the server folder runnable and returns java.exe.</summary>
    public static async Task<string> Prepare(Store store, Server server, IProgress<string> status)
    {
        var dir = store.ServerDir(server);
        Directory.CreateDirectory(dir);

        if (server.JavaMajor == 0)
        {
            status.Report("Consultando versión de Java...");
            server.JavaMajor = await Catalog.JavaMajor(server.Software, server.Version);
            store.Save();
        }
        var java = await Java.Ensure(store.Root, server.JavaMajor, status);
        if (server.Installed) return java;

        status.Report($"Descargando {server.Software} {server.Version}...");
        var (url, sha) = await Catalog.ServerDownload(server.Software, server.Version);
        var progress = new Progress<double>(p => status.Report($"Descargando {server.Software}... {p:P0}"));
        var jar = Path.Combine(dir, server.Software == Software.NeoForge ? "installer.jar" : "server.jar");
        await Downloads.File(url, jar, sha, progress);

        if (server.Software == Software.NeoForge)
        {
            status.Report("Instalando NeoForge...");
            await RunInstaller(java, dir, status);
            File.Delete(jar);
        }

        if (server.Software != Software.Velocity)
        {
            File.WriteAllText(Path.Combine(dir, "eula.txt"), "eula=true\n");
            var properties = Path.Combine(dir, "server.properties");
            if (!File.Exists(properties)) File.WriteAllText(properties, $"server-port={server.Port}\n");
        }
        server.Installed = true;
        store.Save();
        return java;
    }

    static async Task RunInstaller(string java, string dir, IProgress<string> status)
    {
        using var process = Process.Start(new ProcessStartInfo(java, ["-jar", "installer.jar", "--installServer"])
        {
            WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) status.Report(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) status.Report(e.Data); };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        ChildProcesses.Track(process);
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new IOException("El instalador de NeoForge falló. Revisa la consola.");
    }

    public static List<string> Arguments(Store store, Server server)
    {
        // Aikar's guidance: a fixed heap, so Xms equals Xmx.
        List<string> args = [$"-Xms{server.RamMb}M", $"-Xmx{server.RamMb}M", .. GcFlags(server),
            "-Dfile.encoding=UTF-8", "-Dterminal.ansi=true", "-Dnet.kyori.ansi.colorLevel=truecolor"];

        switch (server.Software)
        {
            case Software.NeoForge:
                var argsFile = Directory.EnumerateFiles(Path.Combine(store.ServerDir(server), "libraries"),
                    "win_args.txt", SearchOption.AllDirectories).First();
                args.Add("@" + Path.GetRelativePath(store.ServerDir(server), argsFile));
                args.Add("nogui");
                break;
            case Software.Velocity:
                args.AddRange(["-jar", "server.jar", "--port", server.Port.ToString()]);
                break;
            default:
                args.AddRange(["-jar", "server.jar", "nogui"]);
                break;
        }
        return args;
    }

    /// <summary>Aikar's flags for game servers; PaperMC's proxy flags for Velocity.</summary>
    static string[] GcFlags(Server server)
    {
        if (server.Software == Software.Velocity)
            return ["-XX:+UseG1GC", "-XX:G1HeapRegionSize=4M", "-XX:+UnlockExperimentalVMOptions",
                "-XX:+ParallelRefProcEnabled", "-XX:+AlwaysPreTouch", "-XX:MaxInlineLevel=15"];

        var big = server.RamMb > 12 * 1024;
        return ["-XX:+UseG1GC", "-XX:+ParallelRefProcEnabled", "-XX:MaxGCPauseMillis=200",
            "-XX:+UnlockExperimentalVMOptions", "-XX:+DisableExplicitGC", "-XX:+AlwaysPreTouch",
            $"-XX:G1NewSizePercent={(big ? 40 : 30)}", $"-XX:G1MaxNewSizePercent={(big ? 50 : 40)}",
            $"-XX:G1HeapRegionSize={(big ? 16 : 8)}M", $"-XX:G1ReservePercent={(big ? 15 : 20)}",
            "-XX:G1HeapWastePercent=5", "-XX:G1MixedGCCountTarget=4",
            $"-XX:InitiatingHeapOccupancyPercent={(big ? 20 : 15)}", "-XX:G1MixedGCLiveThresholdPercent=90",
            "-XX:G1RSetUpdatingPauseTimePercent=5", "-XX:SurvivorRatio=32", "-XX:+PerfDisableSharedMem",
            "-XX:MaxTenuringThreshold=1", "-Dusing.aikars.flags=https://mcflags.emc.gs", "-Daikars.new.flags=true"];
    }

    public static int FreePort(IEnumerable<Server> existing, Software software)
    {
        var used = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port)
            .Concat(existing.Select(s => s.Port)).ToHashSet();
        var port = software == Software.Velocity ? 25577 : 25565;
        while (used.Contains(port)) port++;
        return port;
    }
}
