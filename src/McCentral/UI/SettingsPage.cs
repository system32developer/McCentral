using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using McCentral.Core;

namespace McCentral.UI;

public class SettingsPage : DockPanel
{
    readonly MainWindow window;
    readonly Store store;
    readonly ContentControl body = new() { Margin = new Thickness(24, 0, 0, 0) };
    readonly List<Button> tabs = [];

    public SettingsPage(MainWindow window)
    {
        this.window = window;
        store = window.Store;
        var menu = Kit.Column(4);
        menu.Width = 190;
        foreach (var (icon, name, build) in new (string, string, Func<Control>)[]
        {
            (Icons.Settings, "General", General), (Icons.Java, "Java", JavaSection), (Icons.Preset, "Presets", Presets),
            (Icons.Claude, "Claude", Claude), (Icons.Update, "Actualizaciones", Updates), (Icons.Trash, "Eliminados", Removed),
        })
        {
            Button tab = null!;
            tab = Kit.Button(icon, name, () => Show(tab, name, build), "flat");
            tab.HorizontalContentAlignment = HorizontalAlignment.Left;
            tab.HorizontalAlignment = HorizontalAlignment.Stretch;
            tab.Tag = (name, build);
            tabs.Add(tab);
            menu.Children.Add(tab);
        }
        var title = Kit.Text("Ajustes", "title");
        title.Margin = new Thickness(0, 0, 0, 16);
        SetDock(title, Dock.Top);
        SetDock(menu, Dock.Left);
        Children.AddRange([title, menu, body]);
        Show(tabs[0], "General", General);
    }

    void Show(Button tab, string name, Func<Control> build)
    {
        foreach (var other in tabs) other.Classes.Remove("selected");
        tab.Classes.Add("selected");
        var content = build();
        content.MaxWidth = 640;
        content.HorizontalAlignment = HorizontalAlignment.Left;
        content.VerticalAlignment = VerticalAlignment.Top;
        body.Content = new ScrollViewer { Content = content };
    }

    void Reload()
    {
        var selected = tabs.First(t => t.Classes.Contains("selected"));
        var (name, build) = ((string, Func<Control>))selected.Tag!;
        Show(selected, name, build);
    }

    static Border Card(string text, params Control[] actions)
    {
        var card = new Border { Child = Kit.Split(Kit.Text(text), Kit.Row(6, actions)), MinWidth = 520 };
        card.Classes.Add("card");
        return card;
    }

    Control General()
    {
        var settings = store.Data.Settings;
        Control Toggle(string text, bool value, Action<bool> set)
        {
            var box = new CheckBox { IsChecked = value };
            box.IsCheckedChanged += (_, _) => { set(box.IsChecked == true); store.Save(); };
            var row = Kit.Setting(text, box, 52);
            row.MinWidth = 520;
            return row;
        }
        return Kit.Column(10, Kit.Group(
            Toggle("Iniciar al encender la PC", Startup.Enabled, v => Startup.Enabled = v),
            Toggle("Iniciar minimizado en la bandeja", settings.StartMinimized, v => settings.StartMinimized = v),
            Toggle("Al cerrar la ventana, seguir en la bandeja", settings.CloseToTray, v => settings.CloseToTray = v)),
            Kit.Button(Icons.Folder, "Abrir carpeta de datos", () => MainWindow.Explore(store.Root)));
    }

    Control JavaSection()
    {
        var root = Path.Combine(store.Root, "java");
        var list = Kit.Column(8);
        var installed = Directory.Exists(root) ? Directory.GetDirectories(root).Where(d => int.TryParse(Path.GetFileName(d), out _)).ToList() : [];
        foreach (var dir in installed)
            list.Children.Add(Card($"Java {Path.GetFileName(dir)}", Kit.IconButton(Icons.Trash, "Eliminar permanentemente", () =>
            {
                if (window.AnyRunning) { window.Message("Apaga los servidores antes de eliminar un Java."); return; }
                window.Confirm($"Se borrará Java {Path.GetFileName(dir)}. Se descargará otra vez si un servidor lo necesita.", "Eliminar", () =>
                {
                    try { Directory.Delete(dir, true); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { window.Message($"No se pudo eliminar: {e.Message}"); }
                    Reload();
                });
            }, "danger")));
        if (installed.Count == 0) list.Children.Add(Kit.Text("Se descarga solo al encender un servidor", "muted"));
        return list;
    }

    Control Presets()
    {
        var list = Kit.Column(8);
        var add = Kit.Button(Icons.Plus, "Nuevo preset", () => window.Ask("Nuevo preset", "Base survival", name =>
        {
            var preset = new Preset { Name = name, Folder = Guid.NewGuid().ToString("N"), Properties = Setups.DefaultProperties.ToDictionary() };
            store.Data.Presets.Add(preset);
            store.Save();
            Edit(preset);
        }), "primary");
        list.Children.Add(add);
        foreach (var preset in store.Data.Presets.Where(p => !p.Removed))
            list.Children.Add(Card(preset.Name,
                Kit.Button(Icons.Config, "Editar", () => Edit(preset)),
                Kit.IconButton(Icons.Trash, "Eliminar", () => window.Confirm($"Se borrará el preset {preset.Name}. No se puede deshacer.", "Eliminar", () =>
                {
                    DeletePreset(preset);
                    Reload();
                }))));
        return list;
    }

    void DeletePreset(Preset preset)
    {
        var folder = Path.Combine(store.Root, "presets", preset.Folder);
        try
        {
            if (preset.Folder.Length > 0 && Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            window.Message($"No se pudo eliminar, hay archivos en uso: {e.Message}");
            return;
        }
        store.Data.Presets.Remove(preset);
        store.Save();
    }

    void Edit(Preset preset)
    {
        var name = Kit.Named(new TextBox { Text = preset.Name }, "Nombre");
        var fields = new SetupFields(preset, true);
        var save = Kit.Button(Icons.Save, "Guardar", () =>
        {
            var value = fields.Value();
            if (!string.IsNullOrWhiteSpace(name.Text)) preset.Name = name.Text.Trim();
            (preset.RamMb, preset.Properties, preset.Ops, preset.Whitelist) = (value.RamMb, value.Properties, value.Ops, value.Whitelist);
            store.Save();
            Reload();
        }, "primary");
        var column = Kit.Column(8, Kit.Text("Nombre"), name, fields, Kit.Row(8, Kit.Button(Icons.Back, "Volver", Reload), save));
        column.MaxWidth = 520;
        column.HorizontalAlignment = HorizontalAlignment.Left;
        body.Content = new ScrollViewer { Content = column };
    }

    Control Claude()
    {
        var status = Kit.Status();
        Button connect = null!;
        connect = Kit.Button(Icons.Claude, "Conectar con Claude Code", async () =>
        {
            connect.IsEnabled = false;
            status.Text = "Conectando...";
            try { status.Text = await Mcp.Register(); }
            catch (Exception e) { status.Text = e.Message; }
            connect.IsEnabled = true;
        }, "primary");
        return Kit.Column(8, connect, status,
            Kit.Text("Comando manual", "muted"),
            Kit.Named(new TextBox { Text = $"claude mcp add --scope user mccentral -- \"{Environment.ProcessPath}\" mcp", IsReadOnly = true, MinWidth = 520, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, "Comando manual"));
    }

    Control Updates()
    {
        var status = Kit.Status();
        Button check = null!;
        check = Kit.Button(Icons.Update, "Buscar actualizaciones", async () =>
        {
            check.IsEnabled = false;
            try
            {
                var updated = await Updater.Update(text => Dispatcher.UIThread.Post(() => status.Text = text), window.StopAll);
                if (!updated) status.Text = "Tienes la última versión";
            }
            catch (Exception e) { status.Text = $"No se pudo actualizar: {e.Message}"; }
            check.IsEnabled = true;
        }, "primary");
        return Kit.Column(8, Kit.Text($"McCentral {Updater.Version}"), check, status);
    }

    Control Removed()
    {
        var list = Kit.Column(8);
        void Row(string text, Action restore, string warning, Action delete) => list.Children.Add(Card(text,
            Kit.Button(Icons.Restore, "Restaurar", () => { restore(); Reload(); window.DrawSidebar(); }),
            Kit.Button(Icons.Trash, "Eliminar permanentemente", () => window.Confirm(warning, "Eliminar", () =>
            {
                try { delete(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { window.Message($"No se pudo eliminar, hay archivos en uso: {e.Message}"); }
                Reload();
                window.DrawSidebar();
            }), "danger")));

        foreach (var project in store.Data.Projects.ToList())
        {
            if (project.Removed)
                Row($"Proyecto {project.Name}", () => store.SetRemoved(project, false),
                    $"Se borrarán el proyecto {project.Name}, sus servidores y sus mundos. No se puede deshacer.",
                    () => store.DeletePermanently(project));
            else
                foreach (var server in project.Servers.Where(s => s.Removed).ToList())
                    Row($"{project.Name} / {server.Name}", () => store.SetRemoved(server, false),
                        $"Se borrará {server.Name} con su mundo y sus archivos. No se puede deshacer.",
                        () => store.DeletePermanently(project, server));
        }
        foreach (var preset in store.Data.Presets.Where(p => p.Removed).ToList())
            Row($"Preset {preset.Name}", () => { preset.Removed = false; store.Save(); },
                $"Se borrará el preset {preset.Name}. No se puede deshacer.", () => DeletePreset(preset));
        if (list.Children.Count == 0) list.Children.Add(Kit.Text("No hay nada eliminado", "muted"));
        return list;
    }
}
