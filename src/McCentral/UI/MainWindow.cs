using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using McCentral.Core;

namespace McCentral.UI;

public class MainWindow : Window
{
    readonly Store store = new(Store.DefaultRoot);
    readonly Dictionary<Server, ServerProcess> processes = [];
    readonly StackPanel sidebar = new() { Spacing = 4, Margin = new Thickness(10) };
    readonly ContentControl page = new() { Margin = new Thickness(20) };
    readonly Border overlay = new() { Background = Brush.Parse("#b0000000"), IsVisible = false };

    Project? project;
    Server? server;
    ConsoleView? console;
    DockPanel? serverPage;
    bool refreshPending;

    public MainWindow()
    {
        Title = "McCentral";
        Width = 1100;
        Height = 700;
        MinWidth = 800;
        MinHeight = 500;
        WindowState = WindowState.Maximized;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://McCentral/Assets/icon.ico")));

        var side = new Border
        {
            Width = 240, Background = Brush.Parse("#1e1f22"),
            Child = new ScrollViewer { Content = sidebar },
        };
        DockPanel.SetDock(side, Dock.Left);
        Content = new Panel { Children = { new DockPanel { Children = { side, page } }, overlay } };

        project = store.Data.Projects.FirstOrDefault(p => !p.Removed);
        Refresh();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Closing only hides; the tray menu quits. Windows shutdown still goes through.
        if (e.CloseReason == WindowCloseReason.WindowClosing && !e.IsProgrammatic)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    public Task StopAll() => Task.WhenAll(processes.Values.Select(p => p.Stop()));

    ServerProcess Process(Server s)
    {
        if (processes.TryGetValue(s, out var existing)) return existing;
        var process = new ServerProcess(store, s);
        process.Changed += QueueRefresh;
        return processes[s] = process;
    }

    bool IsBusy(Server s) => Process(s).State != ServerState.Stopped;

    void QueueRefresh()
    {
        if (refreshPending) return;
        refreshPending = true;
        // Download progress fires many times a second; redraw at most five.
        Dispatcher.UIThread.Post(() => DispatcherTimer.RunOnce(() =>
        {
            refreshPending = false;
            Refresh();
        }, TimeSpan.FromMilliseconds(200)));
    }

    void Refresh()
    {
        DrawSidebar();
        page.Content = server is not null ? ServerPage(server) : project is not null ? ProjectPage(project) : EmptyPage();
    }

    void DrawSidebar()
    {
        sidebar.Children.Clear();
        var brand = Kit.Row(10, Kit.Logo(28), Kit.Text("McCentral", "title"));
        brand.Margin = new Thickness(6, 4, 0, 12);
        sidebar.Children.Add(brand);

        foreach (var p in store.Data.Projects.Where(p => !p.Removed))
        {
            var button = SideButton(Icons.Project, p.Name, () => Open(p, null));
            if (p == project) button.Classes.Add("selected");
            sidebar.Children.Add(button);
        }
        sidebar.Children.Add(SideButton(Icons.Plus, "Nuevo proyecto", NewProject));

        var removed = store.Data.Projects.Where(p => p.Removed).ToList();
        if (removed.Count == 0) return;
        var list = Kit.Column(4);
        foreach (var p in removed)
            list.Children.Add(Kit.Split(Kit.Text(p.Name), Kit.Row(2,
                Kit.IconButton(Icons.Restore, "Restaurar", () => { store.SetRemoved(p, false); Open(p, null); }, "flat"),
                Kit.IconButton(Icons.Trash, "Eliminar permanentemente", () => Confirm(
                    $"Se borrarán el proyecto {p.Name}, sus servidores y sus mundos. No se puede deshacer.", "Eliminar",
                    () => { store.DeletePermanently(p); Refresh(); }), "flat"))));
        sidebar.Children.Add(new Expander { Header = $"Quitados ({removed.Count})", Content = list, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 16, 0, 0) });
    }

    static Button SideButton(string icon, string text, Action click)
    {
        var button = Kit.Button(icon, text, click, "flat");
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        return button;
    }

    void Open(Project? p, Server? s)
    {
        project = p;
        server = s;
        console = s is null ? null : new ConsoleView(Process(s));
        serverPage = null;
        Refresh();
    }

    Control EmptyPage()
    {
        var button = Kit.Button(Icons.Plus, "Nuevo proyecto", NewProject, "primary");
        button.HorizontalAlignment = HorizontalAlignment.Center;
        var column = Kit.Column(16, Kit.Logo(96), button);
        column.VerticalAlignment = VerticalAlignment.Center;
        return column;
    }

    Control ProjectPage(Project p)
    {
        var servers = p.Servers.Where(s => !s.Removed).ToList();
        var header = Kit.Split(Kit.Text(p.Name, "title"), Kit.Row(8,
            Kit.Button(Icons.Plus, "Servidor", () => NewServer(p), "primary"),
            Kit.Button(Icons.Play, "Encender todos", () => { foreach (var s in servers) _ = Process(s).Start(); }),
            Kit.Button(Icons.Stop, "Apagar todos", () => { foreach (var s in servers) _ = Process(s).Stop(); }),
            Kit.IconButton(Icons.Folder, "Abrir carpeta", () => Explore(store.ProjectDir(p))),
            Kit.IconButton(Icons.Remove, "Quitar proyecto", () =>
            {
                if (p.Servers.Any(IsBusy)) { Message("Apaga los servidores antes de quitar el proyecto."); return; }
                store.SetRemoved(p, true);
                Open(store.Data.Projects.FirstOrDefault(x => !x.Removed), null);
            })));

        var list = Kit.Column(8);
        foreach (var s in servers) list.Children.Add(ServerRow(p, s));

        var removed = p.Servers.Where(s => s.Removed).ToList();
        if (removed.Count > 0)
        {
            var hidden = Kit.Column(4);
            foreach (var s in removed)
                hidden.Children.Add(Kit.Split(Kit.Text(s.Name), Kit.Row(4,
                    Kit.Button(Icons.Restore, "Restaurar", () => { store.SetRemoved(s, false); Refresh(); }),
                    Kit.Button(Icons.Trash, "Eliminar permanentemente", () => DeleteServer(p, s), "danger"))));
            list.Children.Add(new Expander { Header = $"Quitados ({removed.Count})", Content = hidden, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 16, 0, 0) });
        }

        header.Margin = new Thickness(0, 0, 0, 16);
        DockPanel.SetDock(header, Dock.Top);
        return new DockPanel { Children = { header, new ScrollViewer { Content = list } } };
    }

    Control ServerRow(Project p, Server s)
    {
        var process = Process(s);
        var name = Kit.Column(2, Kit.Text(s.Name), Kit.Text(Describe(s, process), "muted"));
        name.VerticalAlignment = VerticalAlignment.Center;
        var actions = Controls(s);
        actions.Children.Add(Kit.IconButton(Icons.Folder, "Abrir archivos", () => Explore(store.ServerDir(s))));
        actions.Children.Add(Kit.IconButton(Icons.Remove, "Quitar del proyecto", () => RemoveServer(s)));
        actions.Children.Add(Kit.IconButton(Icons.Trash, "Eliminar permanentemente", () => DeleteServer(p, s), "danger"));

        var card = new Border { Child = Kit.Split(Kit.Row(10, Kit.Dot(StateColor(process.State)), name), actions), Cursor = new Cursor(StandardCursorType.Hand) };
        card.Classes.Add("card");
        card.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left) Open(p, s); };

        // The card is clickable for the mouse; this button gives keyboard users the same action.
        actions.Children.Insert(0, Kit.IconButton(Icons.Terminal, "Consola", () => Open(p, s)));
        return card;
    }

    /// <summary>Only the header is rebuilt on state changes, so the console keeps focus and scroll.</summary>
    Control ServerPage(Server s)
    {
        var process = Process(s);
        var actions = Controls(s);
        actions.Children.Add(Kit.Button(Icons.Folder, "Archivos", () => Explore(store.ServerDir(s))));
        var header = Kit.Split(Kit.Row(10,
            Kit.IconButton(Icons.Back, "Volver", () => Open(project, null), "flat"),
            Kit.Dot(StateColor(process.State)),
            Kit.Text(s.Name, "title"),
            Kit.Text(Describe(s, process), "muted")), actions);
        header.Margin = new Thickness(0, 0, 0, 16);
        DockPanel.SetDock(header, Dock.Top);

        if (serverPage is null) serverPage = new DockPanel { Children = { header, console! } };
        else serverPage.Children[0] = header;
        return serverPage;
    }

    StackPanel Controls(Server s)
    {
        var process = Process(s);
        if (process.State == ServerState.Stopped)
            return Kit.Row(6, Kit.IconButton(Icons.Play, "Encender", () => _ = process.Start(), "primary"));

        var stop = Kit.IconButton(Icons.Stop, "Apagar", () => _ = process.Stop(), "danger");
        var restart = Kit.IconButton(Icons.Restart, "Reiniciar", () => _ = process.Restart());
        stop.IsEnabled = restart.IsEnabled = process.State is ServerState.Starting or ServerState.Running;
        return Kit.Row(6, stop, restart);
    }

    static string StateColor(ServerState state) => state switch
    {
        ServerState.Running => "#3ba55d",
        ServerState.Stopped => "#6b6e76",
        _ => "#f0b232",
    };

    static string Describe(Server s, ServerProcess process)
    {
        var state = process.State switch
        {
            ServerState.Preparing => process.Status,
            ServerState.Starting => "Encendiendo...",
            ServerState.Running => "Encendido",
            ServerState.Stopping => "Apagando...",
            _ => process.Status.Length > 0 ? process.Status : "Apagado",
        };
        return $"{s.Software} {s.Version}  ·  puerto {s.Port}  ·  {s.RamMb / 1024.0:0.#} GB  ·  {state}";
    }

    void NewProject()
    {
        var name = new TextBox { PlaceholderText = "MistiRP" };
        void Create()
        {
            if (string.IsNullOrWhiteSpace(name.Text)) return;
            overlay.IsVisible = false;
            Open(store.AddProject(name.Text), null);
        }
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) Create(); };
        var buttons = Kit.Row(8, Kit.Button(null, "Cancelar", () => overlay.IsVisible = false), Kit.Button(Icons.Plus, "Crear", Create, "primary"));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var form = Kit.Column(12, Kit.Text("Nuevo proyecto", "title"), name, buttons);
        form.Width = 360;
        Dialog(form);
        Dispatcher.UIThread.Post(() => name.Focus(), DispatcherPriority.Background);
    }

    void NewServer(Project p) => Dialog(new NewServerForm(
        (name, software, version, ram) =>
        {
            overlay.IsVisible = false;
            var port = Installer.FreePort(store.Data.Projects.SelectMany(x => x.Servers), software);
            var created = store.AddServer(p, name, software, version, ram);
            created.Port = port;
            store.Save();
            Open(p, created);
            _ = Process(created).Start();
        },
        () => overlay.IsVisible = false));

    void RemoveServer(Server s)
    {
        if (IsBusy(s)) { Message("Apaga el servidor antes de quitarlo."); return; }
        store.SetRemoved(s, true);
        Refresh();
    }

    void DeleteServer(Project p, Server s)
    {
        if (IsBusy(s)) { Message("Apaga el servidor antes de eliminarlo."); return; }
        Confirm($"Se borrará {s.Name} con su mundo y sus archivos. No se puede deshacer.", "Eliminar", () =>
        {
            try
            {
                store.DeletePermanently(p, s);
                processes.Remove(s);
                Refresh();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Message($"No se pudo eliminar, hay archivos en uso: {e.Message}");
            }
        });
    }

    void Confirm(string text, string action, Action yes)
    {
        var buttons = Kit.Row(8,
            Kit.Button(null, "Cancelar", () => overlay.IsVisible = false),
            Kit.Button(Icons.Trash, action, () => { overlay.IsVisible = false; yes(); }, "danger"));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        Dialog(Kit.Column(16, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Width = 360 }, buttons));
    }

    void Message(string text)
    {
        var ok = Kit.Button(null, "Entendido", () => overlay.IsVisible = false);
        ok.HorizontalAlignment = HorizontalAlignment.Right;
        Dialog(Kit.Column(16, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Width = 360 }, ok));
    }

    void Dialog(Control content)
    {
        var card = new Border { Child = content, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        card.Classes.Add("card");
        card.Padding = new Thickness(20);
        overlay.Child = card;
        overlay.IsVisible = true;
    }

    static void Explore(string dir)
    {
        Directory.CreateDirectory(dir);
        System.Diagnostics.Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
    }
}
