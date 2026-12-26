using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using McCentral.UI;

namespace McCentral;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override async void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;

        // Opened by the Claude connector: stay in the tray and do not update mid-request.
        var background = desktop.Args?.Contains("--background") == true;
        var splash = new SplashWindow();
        if (!background)
        {
            splash.Show();
            await splash.Update(); // Restarts the app when there is a new release.
        }

        MainWindow window;
        try { window = new MainWindow(); }
        catch (Exception e)
        {
            splash.Fail($"No se pudieron leer tus datos: {e.Message}");
            return;
        }
        desktop.MainWindow = window;
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            try { File.AppendAllText(Path.Combine(window.Store.Root, "errors.log"), $"{DateTime.Now:s} {e.Exception}\n\n"); }
            catch (IOException) { }
            window.Message($"Algo falló: {e.Exception.Message}");
        };
        var hidden = background || desktop.Args?.Contains("--startup") == true && window.Store.Data.Settings.StartMinimized;
        if (!hidden) window.Show();
        splash.Close();
        window.StartAutoServers();
        new DevWatcher(window).Start();
        var api = new Api(window);
        _ = Core.Mcp.Serve((tool, args) => Dispatcher.UIThread.InvokeAsync(() => api.Handle(tool, args)));

        void Show()
        {
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Maximized;
            window.Activate();
        }

        var open = new NativeMenuItem("Abrir");
        open.Click += (_, _) => Show();
        var exit = new NativeMenuItem("Salir");
        exit.Click += (_, _) =>
        {
            exit.IsEnabled = false;
            window.Quit();
        };
        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://McCentral/Assets/icon.ico"))),
            ToolTipText = "McCentral",
            Menu = [open, exit],
        };
        tray.Clicked += (_, _) => Show();
        TrayIcon.SetIcons(this, [tray]);

        ThreadPool.RegisterWaitForSingleObject(Program.ShowRequest,
            (_, _) => Dispatcher.UIThread.Post(Show), null, Timeout.Infinite, false);
    }
}
