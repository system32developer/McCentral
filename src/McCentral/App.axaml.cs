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

        var splash = new SplashWindow();
        splash.Show();
        await splash.Update(); // Restarts the app when there is a new release.

        MainWindow window;
        try { window = new MainWindow(); }
        catch (Exception e)
        {
            splash.Fail($"No se pudieron leer tus datos: {e.Message}");
            return;
        }
        desktop.MainWindow = window;
        window.Show();
        splash.Close();

        void Show()
        {
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Maximized;
            window.Activate();
        }

        var open = new NativeMenuItem("Abrir");
        open.Click += (_, _) => Show();
        var exit = new NativeMenuItem("Salir");
        exit.Click += async (_, _) =>
        {
            exit.IsEnabled = false;
            await window.StopAll();
            desktop.Shutdown();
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
