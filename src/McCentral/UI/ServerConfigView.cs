using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using McCentral.Core;

namespace McCentral.UI;

public class ServerConfigView : ScrollViewer
{
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public ServerConfigView(MainWindow window, Server server)
    {
        var store = window.Store;
        var process = window.ProcessOf(server);
        var fields = new SetupFields(Setups.Read(store, server), server.Software != Software.Velocity);
        var port = new NumericUpDown { Minimum = 1024, Maximum = 65535, Value = server.Port, Increment = 1, FormatString = "0" };
        var autoStart = new CheckBox { Content = "Encender al abrir McCentral", IsChecked = server.AutoStart };
        var saved = Kit.Text("", "muted");

        var save = Kit.Button(Icons.Save, "Guardar", () =>
        {
            var chosen = (int)(port.Value ?? server.Port);
            var other = store.Data.Projects.SelectMany(p => p.Servers).FirstOrDefault(s => s != server && !s.Removed && s.Port == chosen);
            server.Port = chosen;
            server.AutoStart = autoStart.IsChecked == true;
            try { Setups.Apply(store, server, fields.Value(), process); }
            catch (IOException e) { window.Message($"No se pudo guardar: {e.Message}"); return; }
            saved.Text = process.State == ServerState.Stopped ? "Guardado" : "Guardado. Reinicia el servidor para aplicarlo.";
            if (other is not null) window.Message($"Ojo: {other.Name} también usa el puerto {chosen}. No podrán estar encendidos a la vez.");
        }, "primary");

        var preset = Kit.Button(Icons.Preset, "Guardar como preset", () => window.Ask("Nuevo preset", "Base survival", name =>
        {
            Setups.SaveAsPreset(store, server, name);
            saved.Text = "Preset guardado";
        }));

        var version = new ComboBox { ItemsSource = new[] { server.Version }, SelectedItem = server.Version, MinWidth = 180, MaxDropDownHeight = 320 };
        var change = Kit.Button(Icons.Update, "Cambiar versión", () =>
        {
            var target = (string)version.SelectedItem!;
            if (target == server.Version) return;
            if (process.State != ServerState.Stopped) { window.Message("Apaga el servidor antes de cambiar la versión."); return; }
            window.Confirm($"{server.Name} pasará de {server.Version} a {target}. Pasar a una versión anterior puede dañar el mundo y algunos plugins o mods pueden dejar de cargar.", "Cambiar", () =>
            {
                try { Setups.ChangeVersion(store, server, target); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { window.Message($"No se pudo cambiar: {e.Message}"); return; }
                saved.Text = "Se descargará al encender.";
                window.Refresh();
            });
        });

        var watch = new TextBox { Text = server.WatchPath, PlaceholderText = @"C:\proyecto\build\libs\*.jar" };
        var watchRestart = new CheckBox { Content = "Reiniciar al detectar un .jar nuevo", IsChecked = server.WatchRestart };
        void SaveWatch()
        {
            server.WatchPath = watch.Text?.Trim() ?? "";
            server.WatchRestart = watchRestart.IsChecked == true;
            store.Save();
        }
        watch.LostFocus += (_, _) => SaveWatch();
        watchRestart.IsCheckedChanged += (_, _) => SaveWatch();

        var editors = Kit.Row(8);
        foreach (var (label, command) in new[] { ("IntelliJ IDEA", DevTools.OnPath("idea.cmd", "idea64.exe")), ("VS Code", DevTools.OnPath("code.cmd", "code.exe")) })
            if (command is not null)
                editors.Children.Add(Kit.Button(Icons.Link, $"Abrir en {label}", () => System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(command, [store.ServerDir(server)]) { UseShellExecute = false, CreateNoWindow = true })));

        var column = Kit.Column(8,
            Kit.Text("Versión"), Kit.Row(8, version, change),
            Kit.Text("Puerto"), port, fields, autoStart,
            Kit.Row(8, save, preset), saved,
            Kit.Text("Desarrollo", "title"),
            Kit.Text("Copiar el .jar cada vez que se compile"), watch, watchRestart, editors);
        column.MaxWidth = 520;
        column.HorizontalAlignment = HorizontalAlignment.Left;
        column.Margin = new Thickness(0, 0, 16, 16);
        Content = column;
        LoadVersions(version, server);
    }

    static async void LoadVersions(ComboBox box, Server server)
    {
        try
        {
            var versions = await Catalog.Versions(server.Software);
            var ids = versions.Select(v => v.Id).ToList();
            if (!ids.Contains(server.Version)) ids.Insert(0, server.Version);
            box.ItemsSource = ids;
            box.SelectedItem = server.Version;
        }
        catch (Exception e) { System.Diagnostics.Trace.WriteLine(e); } // Offline: only the current version is listed.
    }
}
