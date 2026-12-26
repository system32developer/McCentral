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
    public Store Store => store;
    public bool AnyRunning => processes.Values.Any(p => p.State != ServerState.Stopped);
    readonly Dictionary<Server, ServerProcess> processes = [];
    readonly StackPanel sidebar = new() { Spacing = 4, Margin = new Thickness(10) };
    readonly ContentControl page = new() { Margin = new Thickness(15) };
    readonly Border overlay = new() { Background = Brush.Parse("#c0000000"), IsVisible = false };
    readonly DockPanel shell = new();
    IInputElement? returnFocus;

    Project? project;
    SettingsPage? settings;
    readonly List<ServerPanel> panels = [];
    Grid? grid;
    bool showPanels;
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

        var side = new Border { Width = 244, Padding = new Thickness(0), Margin = new Thickness(10, 10, 0, 10), Child = new ScrollViewer { Content = sidebar } };
        side.Classes.Add("card");
        DockPanel.SetDock(side, Dock.Left);
        shell.Children.AddRange([side, page]);
        Content = new Panel { Children = { shell, overlay } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape && overlay.IsVisible) { CloseDialog(); e.Handled = true; } };

        project = store.Data.Projects.FirstOrDefault(p => !p.Removed);
        Refresh();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Closing only hides; the tray menu quits. Windows shutdown still goes through.
        if (e.CloseReason == WindowCloseReason.WindowClosing && !e.IsProgrammatic)
        {
            e.Cancel = true;
            if (store.Data.Settings.CloseToTray) Hide();
            else Quit();
        }
        base.OnClosing(e);
    }

    public Task StopAll() => Task.WhenAll(processes.Values.Select(p => p.Stop()));

    public async void Quit()
    {
        Hide();
        await StopAll();
        (Application.Current!.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    public void StartAutoServers()
    {
        foreach (var s in store.Data.Projects.Where(p => !p.Removed).SelectMany(p => p.Servers).Where(s => s.AutoStart && !s.Removed))
            _ = ProcessOf(s).Start();
    }

    async void LinkNetwork(Project p)
    {
        var status = new TextBlock { Text = "Conectando la red...", Width = 360, TextWrapping = TextWrapping.Wrap };
        Dialog(status);
        try
        {
            var progress = new Progress<string>(text => status.Text = text);
            await Network.Link(store, p, ProcessOf, progress);
            Message("Red conectada. Entra por el puerto del proxy.");
        }
        catch (Exception e) { Message($"No se pudo conectar la red: {e.Message}"); }
    }

    public ServerProcess ProcessOf(Server s)
    {
        if (processes.TryGetValue(s, out var existing)) return existing;
        var process = new ServerProcess(store, s);
        process.Changed += QueueRefresh;
        return processes[s] = process;
    }

    bool IsBusy(Server s) => ProcessOf(s).State != ServerState.Stopped;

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

    public void Refresh()
    {
        foreach (var panel in panels.Where(x => x.Server.Removed).ToList()) Forget(panel.Server);
        DrawSidebar();
        if (settings is not null) page.Content = settings;
        else if (showPanels && panels.Count > 0)
        {
            foreach (var panel in panels) panel.DrawHeader();
            page.Content = grid ??= BuildGrid();
        }
        else page.Content = project is not null ? ProjectPage(project) : EmptyPage();
    }

    Grid BuildGrid()
    {
        var columns = panels.Count switch { 1 => 1, 2 or 4 => 2, _ => 3 };
        var rows = (panels.Count + columns - 1) / columns;
        var result = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions(string.Join(',', Enumerable.Repeat("*", columns))),
            RowDefinitions = new RowDefinitions(string.Join(',', Enumerable.Repeat("*", rows))),
        };
        for (var i = 0; i < panels.Count; i++)
        {
            Grid.SetColumn(panels[i], i % columns);
            Grid.SetRow(panels[i], i / columns);
            result.Children.Add(panels[i]);
        }
        return result;
    }

    /// <summary>A panel can only have one parent, so the grid is emptied before the set changes.</summary>
    void InvalidateGrid()
    {
        grid?.Children.Clear();
        grid = null;
    }

    void OpenPanel(Server s)
    {
        settings = null;
        showPanels = true;
        if (panels.All(x => x.Server != s))
        {
            InvalidateGrid();
            panels.Add(new ServerPanel(this, s));
        }
        Refresh();
    }

    void Forget(Server s)
    {
        InvalidateGrid();
        panels.RemoveAll(x => x.Server == s);
    }

    public void ClosePanel(ServerPanel panel)
    {
        Forget(panel.Server);
        Refresh();
    }

    /// <summary>Sidebar click: adds the server next to the open ones, or closes it if it is already on screen.</summary>
    void TogglePanel(Server s)
    {
        if (settings is null && showPanels && panels.FirstOrDefault(x => x.Server == s) is { } open) ClosePanel(open);
        else OpenPanel(s);
    }

    public void DrawSidebar()
    {
        sidebar.Children.Clear();
        var brand = Kit.Row(10, Kit.Logo(28), Kit.Text("McCentral", "title"));
        brand.Margin = new Thickness(6, 4, 0, 12);
        sidebar.Children.Add(brand);

        foreach (var p in store.Data.Projects.Where(p => !p.Removed))
        {
            var button = SideButton(Icons.Project, p.Name, () => OpenProject(p));
            if (p == project && settings is null && !(showPanels && panels.Count > 0)) button.Classes.Add("selected");
            sidebar.Children.Add(button);

            foreach (var s in p.Servers.Where(s => !s.Removed))
            {
                var state = ProcessOf(s).State;
                var row = new Button
                {
                    Content = Kit.Row(8, Kit.Dot(state), Kit.Text(s.Name)),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(30, 6, 8, 6),
                };
                row.Classes.Add("flat");
                var open = settings is null && showPanels && panels.Any(x => x.Server == s);
                if (open) row.Classes.Add("selected");
                var label = state switch { ServerState.Running => "encendido", ServerState.Stopped => "apagado", _ => "ocupado" };
                Kit.Named(row, $"{s.Name}, {label}{(open ? ", abierto" : "")}");
                ToolTip.SetTip(row, $"{s.Name}: {label}");
                row.Click += (_, _) => TogglePanel(s);
                sidebar.Children.Add(row);
            }
        }
        sidebar.Children.Add(SideButton(Icons.Plus, "Nuevo proyecto", NewProject));

        var gear = SideButton(Icons.Settings, "Ajustes", () => { settings = new SettingsPage(this); Refresh(); });
        gear.Margin = new Thickness(0, 16, 0, 0);
        if (settings is not null) gear.Classes.Add("selected");
        sidebar.Children.Add(gear);
    }

    static Button SideButton(string icon, string text, Action click)
    {
        var button = Kit.Button(icon, text, click, "flat");
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        return button;
    }

    void OpenProject(Project? p)
    {
        settings = null;
        showPanels = false;
        project = p;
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
        var network = Kit.Button(Icons.Network, "Conectar red", () => LinkNetwork(p));
        ToolTip.SetTip(network, "Une los servidores Paper al proxy Velocity");
        network.IsVisible = servers.Any(s => s.Software == Software.Velocity) && servers.Any(s => s.Software == Software.Paper);
        var header = Kit.Split(Kit.Text(p.Name, "title"), Kit.Row(8, network,
            Kit.Button(Icons.Plus, "Servidor", () => NewServer(p), "primary"),
            Kit.Button(Icons.Play, "Encender todos", () => { foreach (var s in servers) _ = ProcessOf(s).Start(); }),
            Kit.Button(Icons.Stop, "Apagar todos", () => { foreach (var s in servers) _ = ProcessOf(s).Stop(); }),
            Kit.IconButton(Icons.Folder, "Abrir carpeta", () => Explore(store.ProjectDir(p))),
            ClaudeButton(store.ProjectDir(p)),
            Kit.IconButton(Icons.Remove, "Quitar proyecto", () =>
            {
                if (p.Servers.Any(IsBusy)) { Message("Apaga los servidores antes de quitar el proyecto."); return; }
                store.SetRemoved(p, true);
                foreach (var s in p.Servers) Forget(s);
                OpenProject(store.Data.Projects.FirstOrDefault(x => !x.Removed));
            })));

        var list = Kit.Column(8);
        foreach (var s in servers) list.Children.Add(ServerRow(p, s));

        header.Margin = new Thickness(0, 0, 0, 16);
        DockPanel.SetDock(header, Dock.Top);
        return new DockPanel { Children = { header, new ScrollViewer { Content = list } } };
    }

    Control ServerRow(Project p, Server s)
    {
        var process = ProcessOf(s);
        var name = Kit.Column(2, Kit.Text(s.Name), Kit.Text(Describe(s, process), "muted"));
        name.VerticalAlignment = VerticalAlignment.Center;
        var actions = Controls(s);
        actions.Children.Add(Kit.IconButton(Icons.Folder, "Abrir archivos", () => Explore(store.ServerDir(s))));
        actions.Children.Add(ClaudeButton(store.ServerDir(s)));
        actions.Children.Add(Kit.IconButton(Icons.Remove, "Quitar del proyecto", () => RemoveServer(s)));
        actions.Children.Add(Kit.IconButton(Icons.Trash, "Eliminar permanentemente", () => DeleteServer(p, s), "danger"));

        var open = new Button
        {
            Content = Kit.Row(10, Kit.Dot(process.State), name),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 8, 0),
        };
        open.Classes.AddRange(["flat", "row"]);
        open.Click += (_, _) => OpenPanel(s);
        Kit.Named(open, $"Abrir {s.Name}, {Describe(s, process)}");
        var card = new Border { Child = Kit.Split(open, actions) };
        card.Classes.AddRange(["card", "server"]);

        return card;
    }

    public StackPanel Controls(Server s)
    {
        var process = ProcessOf(s);
        if (process.State == ServerState.Stopped)
            return Kit.Row(6, Kit.Button(Icons.Play, "Encender", () => _ = process.Start(), "primary"));

        var stop = Kit.Button(Icons.Stop, "Apagar", () => _ = process.Stop(), "danger");
        var restart = Kit.IconButton(Icons.Restart, "Reiniciar", () => _ = process.Restart());
        stop.IsEnabled = restart.IsEnabled = process.State is ServerState.Starting or ServerState.Running;
        return Kit.Row(6, stop, restart);
    }

    public static string Describe(Server s, ServerProcess process)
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

    void NewProject() => Ask("Nuevo proyecto", "MistiRP", name => OpenProject(store.AddProject(name)));

    /// <summary>One-field dialog; Enter accepts.</summary>
    public void Ask(string title, string placeholder, Action<string> accept)
    {
        var name = Kit.Named(new TextBox { PlaceholderText = placeholder }, title);
        void Create()
        {
            if (string.IsNullOrWhiteSpace(name.Text)) return;
            CloseDialog();
            accept(name.Text.Trim());
        }
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) Create(); };
        var buttons = Kit.Row(8, Kit.Button(null, "Cancelar", CloseDialog), Kit.Button(Icons.Plus, "Crear", Create, "primary"));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var form = Kit.Column(12, Kit.Text(title, "title"), name, buttons);
        form.Width = 360;
        Dialog(form, name);
    }

    void NewServer(Project p) => Dialog(new NewServerForm(store.Data.Presets.Where(x => !x.Removed).ToList(),
        (name, software, version, ram, preset) =>
        {
            CloseDialog();
            var port = Installer.FreePort(store.Data.Projects.SelectMany(x => x.Servers), software);
            var created = store.AddServer(p, name, software, version, ram);
            created.Port = port;
            if (preset is not null) Setups.ApplyPreset(store, created, preset);
            store.Save();
            project = p;
            OpenPanel(created);
            _ = ProcessOf(created).Start();
        },
        CloseDialog));

    void RemoveServer(Server s)
    {
        if (IsBusy(s)) { Message("Apaga el servidor antes de quitarlo."); return; }
        store.SetRemoved(s, true);
        Forget(s);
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
                Forget(s);
                processes.Remove(s);
                Refresh();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Message($"No se pudo eliminar, hay archivos en uso: {e.Message}");
            }
        });
    }

    public void Confirm(string text, string action, Action yes)
    {
        var cancel = Kit.Button(null, "Cancelar", CloseDialog);
        var buttons = Kit.Row(8,
            cancel,
            Kit.Button(Icons.Trash, action, () => { CloseDialog(); yes(); }, "danger"));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        Dialog(Kit.Column(16, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Width = 360 }, buttons), cancel);
    }

    public void Message(string text)
    {
        var ok = Kit.Button(null, "Entendido", CloseDialog);
        ok.HorizontalAlignment = HorizontalAlignment.Right;
        Dialog(Kit.Column(16, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Width = 360 }, ok), ok);
    }

    /// <summary>The window behind is disabled while a dialog is open, so Tab cannot leave it.</summary>
    void Dialog(Control content, Control? focus = null)
    {
        if (!overlay.IsVisible) returnFocus = FocusManager?.GetFocusedElement();
        shell.IsEnabled = false;
        if (focus is not null) Dispatcher.UIThread.Post(() => focus.Focus(NavigationMethod.Tab), DispatcherPriority.Background);
        var card = new Border { Child = content, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        card.Classes.Add("card");
        card.Padding = new Thickness(20);
        overlay.Child = card;
        overlay.IsVisible = true;
    }

    void CloseDialog()
    {
        overlay.IsVisible = false;
        overlay.Child = null;
        shell.IsEnabled = true;
        returnFocus?.Focus(NavigationMethod.Tab);
    }

    /// <summary>Installed plugins changed from outside their tab.</summary>
    public event Action? AddonsChanged;
    public void NotifyAddons() => AddonsChanged?.Invoke();

    public Button ClaudeButton(string folder)
    {
        var button = Kit.IconButton(Icons.Folder, "Abrir Claude aquí", () =>
        {
            try { DevTools.OpenClaude(folder); }
            catch (Exception e) { Message(e.Message); }
        });
        button.Content = Kit.Brand(Icons.BrandClaude, "#d97757");
        return button;
    }

    public static void Explore(string dir)
    {
        Directory.CreateDirectory(dir);
        System.Diagnostics.Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
    }
}
