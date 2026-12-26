using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using McCentral.Core;

namespace McCentral.UI;

/// <summary>One open server: header, tabs and the tab content. Several sit side by side.</summary>
public class ServerPanel : Border
{
    readonly MainWindow window;
    readonly DockPanel layout = new();
    string tab = "Consola";

    public Server Server { get; }

    public ServerPanel(MainWindow window, Server server)
    {
        this.window = window;
        Server = server;
        BorderBrush = Brush.Parse("#404249");
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(12);
        Margin = new Thickness(5);
        layout.Children.Add(new Panel());
        layout.Children.Add(new ConsoleView(window.ProcessOf(server)));
        Child = layout;
        DrawHeader();
    }

    /// <summary>Only the header is rebuilt on state changes, so the tab content keeps focus and scroll.</summary>
    public void DrawHeader()
    {
        var process = window.ProcessOf(Server);
        var actions = window.Controls(Server);
        actions.Children.Add(Kit.IconButton(Icons.Folder, "Abrir archivos", () => MainWindow.Explore(window.Store.ServerDir(Server))));
        actions.Children.Add(window.ClaudeButton(window.Store.ServerDir(Server)));
        actions.Children.Add(Kit.IconButton(Icons.Close, "Cerrar panel", () => window.ClosePanel(this), "flat"));
        var header = Kit.Split(Kit.Row(8, Kit.Dot(MainWindow.StateColor(process.State)), Kit.Text(Server.Name, "title")), actions);
        var details = Kit.Text(MainWindow.Describe(Server, process), "muted");
        ToolTip.SetTip(details, details.Text);

        var tabs = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        var addons = Addons.UsesMods(Server.Software) ? (Icons.Mod, "Mods") : (Icons.Plugin, "Plugins");
        foreach (var (icon, name) in new[] { (Icons.Terminal, "Consola"), (Icons.Users, "Jugadores"), addons, (Icons.Config, "Configuración") })
        {
            var button = Kit.Button(icon, name, () => ShowTab(name), "flat");
            if (name == tab) button.Classes.Add("selected");
            tabs.Children.Add(button);
        }

        var top = Kit.Column(8, header, details, tabs);
        top.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(top, Dock.Top);
        layout.Children[0] = top;
    }

    void ShowTab(string name)
    {
        tab = name;
        layout.Children[1] = name switch
        {
            "Plugins" or "Mods" => new AddonsView(window, Server),
            "Jugadores" => new PlayersView(window.ProcessOf(Server), Server.Software),
            "Configuración" => new ServerConfigView(window, Server),
            _ => new ConsoleView(window.ProcessOf(Server)),
        };
        DrawHeader();
    }
}
