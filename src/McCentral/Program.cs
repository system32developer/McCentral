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

        // A second launch only brings the running window back; two instances would overwrite data.json.
        ShowRequest = new EventWaitHandle(false, EventResetMode.AutoReset, "McCentral.Show", out var first);
        if (!first) { ShowRequest.Set(); return; }

        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont()
            .StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }
}
