using Velopack;
using Velopack.Sources;

namespace McCentral.Core;

public static class Updater
{
    static readonly UpdateManager Manager = new(new GithubSource("https://github.com/system32developer/McCentral", null, false));

    public static string Version => Manager.CurrentVersion?.ToString() ?? typeof(Updater).Assembly.GetName().Version!.ToString(3);

    /// <summary>Downloads a newer release and restarts into it. Returns false when already up to date.</summary>
    public static async Task<bool> Update(Action<string> status, Func<Task>? beforeRestart = null)
    {
        if (!Manager.IsInstalled) return false;
        status("Buscando actualizaciones...");
        var update = await Manager.CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(8));
        if (update is null) return false;
        await Manager.DownloadUpdatesAsync(update, p => status($"Actualizando... {p}%"));
        if (beforeRestart is not null) await beforeRestart();
        Manager.ApplyUpdatesAndRestart(update);
        return true;
    }
}
