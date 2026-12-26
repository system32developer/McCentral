using Avalonia.Controls;
using Avalonia.Layout;
using Velopack;
using Velopack.Sources;

namespace McCentral.UI;

/// <summary>Small Discord-like start window that applies updates before the app opens.</summary>
public class SplashWindow : Window
{
    readonly TextBlock status = new() { HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = Avalonia.Media.TextAlignment.Center, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public SplashWindow()
    {
        Title = "McCentral";
        Width = 300;
        Height = 350;
        CanResize = false;
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://McCentral/Assets/icon.ico")));
        var column = Kit.Column(24, Kit.Logo(110), status);
        column.VerticalAlignment = VerticalAlignment.Center;
        column.Margin = new Avalonia.Thickness(20);
        Content = column;
    }

    public async Task Update()
    {
        status.Text = "Iniciando...";
        var minimum = Task.Delay(900);
        try
        {
            var manager = new UpdateManager(new GithubSource("https://github.com/system32developer/McCentral", null, false));
            if (manager.IsInstalled)
            {
                status.Text = "Buscando actualizaciones...";
                var update = await manager.CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(8));
                if (update is not null)
                {
                    await manager.DownloadUpdatesAsync(update, p =>
                        Avalonia.Threading.Dispatcher.UIThread.Post(() => status.Text = $"Actualizando... {p}%"));
                    manager.ApplyUpdatesAndRestart(update);
                }
                status.Text = "Iniciando...";
            }
        }
        catch (Exception e)
        {
            // Offline or GitHub unavailable: open the installed version.
            System.Diagnostics.Trace.WriteLine(e);
        }
        await minimum;
    }

    public void Fail(string message)
    {
        status.Text = message;
        var close = Kit.Button(null, "Cerrar", () => Environment.Exit(1));
        close.HorizontalAlignment = HorizontalAlignment.Center;
        ((StackPanel)Content!).Children.Add(close);
    }
}
