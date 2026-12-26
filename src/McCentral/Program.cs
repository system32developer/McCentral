using Avalonia;
using Velopack;

namespace McCentral;

static class Program
{
    public static EventWaitHandle ShowRequest = null!;

    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().Run();

        if (args is ["mcp"]) { Core.Mcp.Run().GetAwaiter().GetResult(); return; }

        // A second launch only brings the running window back; two instances would overwrite data.json.
        // One instance per data folder; kernel object names cannot contain backslashes.
        var key = "McCentral.Show:" + Core.Store.DefaultRoot.Replace('\\', '/').ToLowerInvariant();
        ShowRequest = new EventWaitHandle(false, EventResetMode.AutoReset, key, out var first);
        if (!first) { ShowRequest.Set(); return; }

        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont()
            .StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }
}
