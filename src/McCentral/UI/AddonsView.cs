using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using McCentral.Core;

namespace McCentral.UI;

/// <summary>Plugins tab (mods on Fabric and NeoForge).</summary>
public class AddonsView : DockPanel
{
    readonly MainWindow window;
    readonly Store store;
    readonly Server server;
    readonly ServerProcess process;
    readonly StackPanel results = new() { Spacing = 8, Margin = new Thickness(0, 0, 16, 0) };
    readonly ContentControl toolbar = new();
    readonly TextBlock status = Kit.Status();
    readonly List<Button> tabs = [];
    int request;
    string filter = "";

    public AddonsView(MainWindow window, Server server)
    {
        this.window = window;
        store = window.Store;
        this.server = server;
        process = window.ProcessOf(server);

        var menu = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        var sources = new List<(string Icon, string Name, Action Open)>
        {
            (Icons.Plugin, "Instalados", ShowInstalled),
            (Icons.Network, "Modrinth", () => ShowSearch(AddonSource.Modrinth)),
        };
        // Only Modrinth can filter mods by loader and version, so mod servers get no other search.
        if (server.Software == Software.Paper) sources.Add((Icons.Network, "SpigotMC", () => ShowSearch(AddonSource.Spigot)));
        if (!Addons.UsesMods(server.Software))
        {
            sources.Add((Icons.Link, "GitHub", ShowGitHub));
            sources.Add((Icons.Link, "BuiltByBit", ShowBuiltByBit));
        }
        sources.Add((Icons.File, "URL o archivo", ShowManual));

        foreach (var (icon, name, open) in sources)
        {
            Button tab = null!;
            tab = Kit.Button(null, null, () => Select(tab, open), "tab");
            Kit.Named(tab, name);
            var logo = Logo(name) ?? Kit.Icon(icon);
            tab.Content = Kit.Row(8, logo, Kit.Text(name));
            tabs.Add(tab);
            menu.Children.Add(tab);
        }

        var top = Kit.Column(10, menu, toolbar, status);
        top.Margin = new Thickness(0, 0, 0, 8);
        SetDock(top, Dock.Top);
        Children.AddRange([top, new ScrollViewer { Content = results }]);

        DragDrop.SetAllowDrop(this, true);
        Background = Brushes.Transparent; // A panel without background gets no drop events.
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            foreach (var file in e.DataTransfer.TryGetFiles() ?? [])
                if (file.TryGetLocalPath() is { } path) AddLocal(path);
        });
        // An empty status line takes no room.
        status.IsVisible = false;
        status.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) status.IsVisible = !string.IsNullOrEmpty(status.Text); };
        Select(tabs[0], ShowInstalled);

        void Redraw() { if (tabs[0].Classes.Contains("selected")) ShowInstalled(); }
        AttachedToVisualTree += (_, _) => { window.AddonsChanged += Redraw; Redraw(); };
        DetachedFromVisualTree += (_, _) => window.AddonsChanged -= Redraw;
    }

    static Control? Logo(string source, double size = 16) => source switch
    {
        "Modrinth" => Kit.Brand(Icons.BrandModrinth, "#1bd96a", size),
        "SpigotMC" or "Spigot" => Kit.Brand(Icons.BrandSpigot, "#ed8106", size),
        "GitHub" => Kit.Brand(Icons.BrandGitHub, "#ffffff", size),
        "BuiltByBit" => Kit.Brand(Icons.BrandBuiltByBit, "#3f9be0", size),
        _ => null,
    };

    void Select(Button tab, Action open)
    {
        foreach (var other in tabs) other.Classes.Remove("selected");
        tab.Classes.Add("selected");
        request++;
        results.Children.Clear();
        toolbar.Content = null;
        status.Text = "";
        open();
    }

    static Border Card(Control content)
    {
        var card = new Border { Child = content };
        card.Classes.Add("card");
        return card;
    }

    /// <summary>Runs an install and reports failures in the status line.</summary>
    async Task Run(Func<Task> work, Button? button = null)
    {
        // The disabled button is the progress indicator; only problems are written out.
        if (button is not null) button.IsEnabled = false;
        status.Text = "";
        try
        {
            await work();
        }
        catch (IOException) when (process.State != ServerState.Stopped) { status.Text = "El archivo está en uso. Apaga el servidor e inténtalo otra vez."; }
        catch (Exception e) { status.Text = e.Message; }
        if (button is not null) button.IsEnabled = true;
    }

    /// <summary>A search box that acts 300 ms after the user stops typing.</summary>
    static TextBox Debounced(string placeholder, Action<string> search)
    {
        var box = Kit.Named(new TextBox { PlaceholderText = placeholder }, placeholder);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        timer.Tick += (_, _) => { timer.Stop(); search(box.Text?.Trim() ?? ""); };
        box.TextChanged += (_, _) => { timer.Stop(); timer.Start(); };
        return box;
    }

    void ShowInstalled()
    {
        results.Children.Clear();
        var files = Addons.Installed(store, server);
        if (files.Count == 0) results.Children.Add(Kit.Text(Addons.UsesMods(server.Software) ? "No hay mods instalados" : "No hay plugins instalados", "muted"));
        var folder = Kit.IconButton(Icons.Folder, "Abrir carpeta", () => MainWindow.Explore(Addons.Folder(store, server)));
        // The right margin matches the list's, so the button sits right above the delete buttons.
        var find = Debounced(Addons.UsesMods(server.Software) ? "Buscar en mis mods" : "Buscar en mis plugins", text => { filter = text; Filter(); });
        find.Text = filter;
        var records = files.ToDictionary(f => f, f => server.Addons.FirstOrDefault(a => a.File == f));
        var first = store.Data.Settings.AddonsFirst;
        var choices = records.Values.SelectMany(Addons.Groups).Prepend(Addons.DevGroup).Append(first).Distinct().ToList();
        var order = Kit.Named(new ComboBox { ItemsSource = choices, SelectedItem = first }, "Mostrar primero");
        order.VerticalAlignment = VerticalAlignment.Stretch;
        order.SelectionChanged += (_, _) =>
        {
            if (order.SelectedItem is not string picked || picked == store.Data.Settings.AddonsFirst) return;
            store.Data.Settings.AddonsFirst = picked;
            store.Save();
            Dispatcher.UIThread.Post(ShowInstalled); // Not while the box that raised this is being replaced.
        };
        var right = Kit.Row(8, Kit.Text("Primero", "muted"), order, folder);
        right.Margin = new Thickness(8, 0, 0, 0);
        var bar = Kit.Split(find, right);
        bar.Margin = new Thickness(0, 0, 31, 0);
        toolbar.Content = bar;

        // The chosen group goes first, then whatever else is in development, then the rest.
        string Section(string file) => Addons.Groups(records[file]) is var groups && groups.Contains(first) ? first
            : groups.Contains(Addons.DevGroup) ? Addons.DevGroup : "Otros";
        var sections = files.GroupBy(Section).OrderBy(g => g.Key == first ? 0 : g.Key == Addons.DevGroup ? 1 : 2).ToList();
        var titled = sections.Any(g => g.Key != "Otros");
        StackPanel list = null!;
        foreach (var (title, file) in sections.SelectMany(g => g.Select(f => (g.Key, f))))
        {
            if (list?.Tag as string != title)
            {
                list = new StackPanel { Spacing = 8, Tag = title };
                if (titled) list.Children.Add(Kit.Text(title, "heading"));
                results.Children.Add(list);
            }
            var disabled = file.EndsWith(".disabled");
            var addon = records[file];
            var source = addon?.Source.ToString() ?? "Manual";
            var label = addon?.Dev == true ? $"{source} - {Addons.DevGroup}" : source;
            if (addon?.ProjectDir is { Length: > 0 } linked)
                label += Directory.Exists(linked) ? $"  ·  {Path.GetFileName(linked)}" : "  ·  Carpeta no encontrada";
            var origin = Kit.Row(6, Kit.Text(disabled ? $"{label}  ·  Desactivado" : label, "muted"));
            if (Logo(source, 12) is { } mark) origin.Children.Insert(0, mark);
            var name = Kit.Column(2, Kit.Text(disabled ? file[..^".disabled".Length] : file), origin);
            name.VerticalAlignment = VerticalAlignment.Center;
            var actions = Kit.Row(6);
            if (addon is { Id.Length: > 0 })
            {
                var update = Kit.Button(Icons.Update, "Actualizar", () => { });
                update.IsVisible = false;
                update.Click += async (_, _) =>
                {
                    await Run(() => Addons.Install(store, server, addon.Source, addon.Id), update);
                    ShowInstalled();
                };
                actions.Children.Add(update);
                CheckUpdate(addon, update);
            }
            if (addon?.ProjectDir is { Length: > 0 } dir && Directory.Exists(dir))
            {
                actions.Children.Add(Kit.IconButton(Icons.Folder, "Abrir carpeta del proyecto", () => MainWindow.Explore(dir)));
                actions.Children.Add(window.ClaudeButton(dir));
            }
            if (source == "Manual" || addon?.Dev == true) actions.Children.Add(LinkButton(file, addon));
            actions.Children.Add(Kit.Button(disabled ? Icons.Play : Icons.Disable, disabled ? "Activar" : "Desactivar",
                () => Change(() => Addons.SetEnabled(store, server, file, disabled))));
            var delete = Kit.IconButton(Icons.Trash, "Eliminar permanentemente", () => { }, "danger");
            // Deleting asks twice on the same button instead of opening a dialog per jar.
            var armed = false;
            delete.Click += (_, _) =>
            {
                if (armed) { Change(() => Addons.Delete(store, server, file)); return; }
                armed = true;
                delete.Content = Kit.Text("¿Eliminar?");
                Kit.Named(delete, $"Confirmar: eliminar {file}");
            };
            actions.Children.Add(delete);
            var picture = new Image { Width = 40, Height = 40 };
            var placeholder = Kit.Icon(Addons.UsesMods(server.Software) ? Icons.Mod : Icons.Plugin, 24, "#a5a7ad");
            var frame = new Panel { Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0), Children = { placeholder, picture } };
            LoadInstalledIcon(picture, placeholder, file);
            var row = new DockPanel();
            DockPanel.SetDock(frame, Dock.Left);
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.AddRange([frame, actions, name]);
            var card = Card(row);
            card.Tag = file;
            list.Children.Add(card);
        }
        Filter();
    }

    void Filter()
    {
        foreach (var section in results.Children.OfType<StackPanel>())
        {
            var cards = section.Children.OfType<Border>().ToList();
            foreach (var card in cards) card.IsVisible = ((string)card.Tag!).Contains(filter, StringComparison.OrdinalIgnoreCase);
            section.IsVisible = cards.Any(c => c.IsVisible);
        }
    }

    /// <summary>Links a jar to its source folder, or changes or removes that link.</summary>
    Button LinkButton(string file, Addon? addon)
    {
        if (addon?.Dev != true) return Kit.IconButton(Icons.Link, "Vincular a un proyecto", () => PickProject(file, ""));
        var button = Kit.IconButton(Icons.Link, "Proyecto vinculado", () => { });
        var change = new MenuItem { Header = "Cambiar carpeta" };
        change.Click += (_, _) => PickProject(file, addon.ProjectDir);
        var unlink = new MenuItem { Header = $"Quitar de {Addons.DevGroup}" };
        unlink.Click += (_, _) => Change(() => Addons.Link(store, server, file, ""));
        button.Flyout = new MenuFlyout { Items = { change, unlink } };
        return button;
    }

    async void PickProject(string file, string current)
    {
        var storage = TopLevel.GetTopLevel(this)!.StorageProvider;
        var start = Directory.Exists(current) ? current
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "IdeaProjects");
        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(start),
        });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is { } folder) Change(() => Addons.Link(store, server, file, folder));
    }

    async void LoadInstalledIcon(Image target, Control placeholder, string file)
    {
        try
        {
            if (await Addons.Icon(store, server, file) is not { } bytes) return;
            using var stream = new MemoryStream(bytes);
            target.Source = Bitmap.DecodeToWidth(stream, 80);
            placeholder.IsVisible = false;
        }
        catch (Exception e) { Trace.WriteLine(e); } // Unknown jar or offline: the generic icon stays.
    }

    void Change(Action change)
    {
        try { change(); ShowInstalled(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { status.Text = "El archivo está en uso. Apaga el servidor e inténtalo otra vez."; }
    }

    async void CheckUpdate(Addon addon, Button update)
    {
        try { update.IsVisible = (await Addons.Latest(addon.Source, addon.Id, server)).VersionId != addon.VersionId; }
        catch (Exception e) { Trace.WriteLine(e); } // Offline or removed upstream: no update to offer.
    }

    void ShowSearch(AddonSource source)
    {
        async void Search(string query)
        {
            var current = ++request;
            status.Text = "";
            try
            {
                var hits = await Addons.Search(source, server, query);
                if (current != request) return;
                results.Children.Clear();
                foreach (var hit in hits) results.Children.Add(Result(hit));
                status.Text = hits.Count == 0 ? "Sin resultados" : "";
            }
            catch (Exception e) { if (current == request) status.Text = $"No se pudo buscar: {e.Message}"; }
        }
        var box = Debounced($"Buscar en {(source == AddonSource.Spigot ? "SpigotMC" : "Modrinth")}", Search);
        toolbar.Content = box;
        Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Background);
        Search("");
    }

    Control Result(Hit hit)
    {
        var icon = new Image { Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        if (!string.IsNullOrEmpty(hit.IconUrl)) LoadIcon(icon, hit.IconUrl);
        var description = new TextBlock { Text = hit.Description, TextWrapping = TextWrapping.Wrap, MaxLines = 2 };
        description.Classes.Add("muted");
        var text = Kit.Column(2, Kit.Text(hit.Title), description, Kit.Text($"{hit.Downloads:N0} descargas", "muted"));
        if (!hit.Declared) text.Children.Add(new TextBlock { Text = $"No declara {server.Version}", Foreground = Brush.Parse("#f0b232") });

        var actions = Kit.Row(6, Kit.IconButton(Icons.Link, "Ver página", () => Open(hit.PageUrl)));
        if (hit.Downloadable)
        {
            var installed = server.Addons.Any(a => a.Source == hit.Source && a.Id == hit.Id);
            var install = Kit.Button(Icons.Update, installed ? "Instalado" : "Instalar", () => { }, "primary");
            install.IsEnabled = !installed;
            install.Click += async (_, _) =>
            {
                await Run(() => Addons.Install(store, server, hit.Source, hit.Id), install);
                install.IsEnabled = !server.Addons.Any(a => a.Source == hit.Source && a.Id == hit.Id);
            };
            actions.Children.Add(install);
        }
        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.AddRange([icon, actions, text]);
        return Card(row);
    }

    static async void LoadIcon(Image target, string url)
    {
        try
        {
            var bytes = await Addons.Image(url);
            using var stream = new MemoryStream(bytes);
            target.Source = Bitmap.DecodeToWidth(stream, 80);
        }
        catch (Exception e) { Trace.WriteLine(e); } // A missing icon is not worth reporting.
    }

    void ShowGitHub()
    {
        var box = Debounced("https://github.com/autor/proyecto", async url =>
        {
            var current = ++request;
            results.Children.Clear();
            status.Text = "";
            if (url.Length == 0) return;
            try
            {
                var jars = await Addons.GitHubJars(url);
                if (current != request) return;
                status.Text = jars.Count == 0 ? "Ese release no tiene archivos .jar" : "";
                foreach (var (name, download) in jars)
                {
                    var install = Kit.Button(Icons.Update, "Instalar", () => { }, "primary");
                    install.Click += async (_, _) => await Run(() => Addons.Download(store, server, download, name, AddonSource.GitHub), install);
                    results.Children.Add(Card(Kit.Split(Kit.Text(name), install)));
                }
            }
            catch (Exception e) { if (current == request) status.Text = e.Message; }
        });
        toolbar.Content = box;
    }

    void ShowManual()
    {
        var url = Kit.Named(new TextBox { PlaceholderText = "https://.../archivo.jar" }, "Dirección del archivo .jar");
        var fromUrl = Kit.Button(Icons.Update, "Instalar", () => { }, "primary");
        fromUrl.Click += async (_, _) =>
        {
            if (!Uri.TryCreate(url.Text?.Trim(), UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https"))
            {
                status.Text = "Pega la dirección de un archivo .jar";
                return;
            }
            await Run(() => Addons.Download(store, server, address.AbsoluteUri, Uri.UnescapeDataString(Path.GetFileName(address.LocalPath))), fromUrl);
        };
        var pick = Kit.Button(Icons.File, "Elegir archivo", () => Pick());
        var bar = Kit.Split(url, fromUrl);
        toolbar.Content = Kit.Column(10, bar, pick);
        results.Children.Add(Kit.Text("También puedes arrastrar un .jar aquí", "muted"));
    }

    async void Pick()
    {
        var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Java") { Patterns = ["*.jar"] }],
        });
        foreach (var file in files)
            if (file.TryGetLocalPath() is { } path) AddLocal(path);
    }

    void AddLocal(string path, AddonSource source = AddonSource.Manual)
    {
        try
        {
            Addons.AddFile(store, server, path, source: source);
            status.Text = "";
            if (filter.Length == 0 && tabs[0].Classes.Contains("selected")) ShowInstalled();
        }
        catch (Exception e) { status.Text = e.Message; }
    }

    /// <summary>BuiltByBit only allows downloads from your signed-in browser, so McCentral picks up the file.</summary>
    void ShowBuiltByBit()
    {
        toolbar.Content = Kit.Row(8, Kit.Button(Icons.Link, "Abrir BuiltByBit", () => Open("https://builtbybit.com/account/purchased-resources"), "primary"));
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var current = request;
        var drawn = "";

        void Draw()
        {
            var jars = Directory.Exists(downloads)
                ? new DirectoryInfo(downloads).GetFiles("*.jar").Where(f => f.LastWriteTime > DateTime.Now.AddDays(-1))
                    .OrderByDescending(f => f.LastWriteTime).ToList()
                : [];
            var key = string.Join('|', jars.Select(f => f.Name));
            if (key == drawn && results.Children.Count > 0) return;
            drawn = key;
            results.Children.Clear();
            results.Children.Add(Kit.Text(jars.Count == 0 ? "Aquí aparecerá el .jar que descargues" : "Descargados en las últimas 24 horas", "muted"));
            foreach (var jar in jars)
                results.Children.Add(Card(Kit.Split(Kit.Text(jar.Name), Kit.Button(Icons.Update, "Instalar", () => AddLocal(jar.FullName, AddonSource.BuiltByBit), "primary"))));
        }

        Draw();
        DispatcherTimer.Run(() =>
        {
            // Stops once another source is selected or the tab is closed.
            if (current != request || VisualRoot is null) return false;
            Draw();
            return true;
        }, TimeSpan.FromSeconds(2));
    }

    static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
