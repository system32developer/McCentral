using Avalonia.Threading;
using McCentral.Core;

namespace McCentral.UI;

/// <summary>Copies rebuilt jars into the servers that watch them.</summary>
public class DevWatcher(MainWindow window)
{
    // What was last seen per server: the jar is only copied once it stops changing.
    readonly Dictionary<Server, (string Stamp, bool Done)> seen = [];
    bool busy;

    public void Start() => DispatcherTimer.Run(() => { _ = Check(); return true; }, TimeSpan.FromSeconds(2));

    async Task Check()
    {
        if (busy) return;
        busy = true;
        try
        {
            foreach (var server in window.Store.Data.Projects.Where(p => !p.Removed).SelectMany(p => p.Servers).ToList())
            {
                if (server.Removed || server.WatchPath.Length == 0 || DevTools.NewestJar(server.WatchPath) is not { } jar) continue;
                var stamp = $"{server.WatchPath}|{jar.FullName}|{jar.Length}|{jar.LastWriteTimeUtc.Ticks}";
                if (!seen.TryGetValue(server, out var last) || !last.Stamp.StartsWith(server.WatchPath + "|"))
                    seen[server] = (stamp, true); // First look: whatever already exists is not a new build.
                else if (last.Stamp != stamp) seen[server] = (stamp, false);
                else if (!last.Done)
                {
                    seen[server] = (stamp, true);
                    await Install(server, jar.FullName);
                }
            }
        }
        finally { busy = false; }
    }

    async Task Install(Server server, string jar)
    {
        var process = window.ProcessOf(server);
        var restart = server.WatchRestart && process.State is ServerState.Starting or ServerState.Running;
        try
        {
            if (restart) await process.Stop();
            while (restart && process.State != ServerState.Stopped) await Task.Delay(100);
            var name = Addons.AddFile(window.Store, server, jar, dev: true);
            window.NotifyAddons();
            process.Note(process.State == ServerState.Stopped ? $"McCentral: {name} actualizado." : $"McCentral: {name} actualizado, reinicia para cargarlo.");
        }
        catch (Exception e) { process.Note($"McCentral: no se pudo copiar {Path.GetFileName(jar)}: {e.Message}"); }
        if (restart) await process.Start();
    }
}
