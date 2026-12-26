using Avalonia.Controls;
using McCentral.Core;

namespace McCentral.UI;

public class NewServerForm : StackPanel
{
    record Choice(GameVersion Version)
    {
        public override string ToString() => Version.Stable ? Version.Id : $"{Version.Id} (beta)";
    }

    List<GameVersion> versions = [];
    int request;

    public NewServerForm(List<Preset> presets, Action<string, Software, string, int, Preset?> create, Action cancel)
    {
        Spacing = 10;
        Width = 420;

        var name = new TextBox { PlaceholderText = "Lobby" };
        var software = new ComboBox { ItemsSource = Enum.GetValues<Software>(), SelectedIndex = 0, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        var version = new ComboBox { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, MaxDropDownHeight = 320 };
        var betas = new CheckBox { Content = "Mostrar betas" };
        var (ram, ramMb, setRam) = Kit.RamSlider(2048);
        var preset = new ComboBox { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, SelectedIndex = 0,
            ItemsSource = presets.Select(p => p.Name).Prepend("Sin preset").ToList() };
        Preset? Chosen() => preset.SelectedIndex > 0 ? presets[preset.SelectedIndex - 1] : null;
        preset.SelectionChanged += (_, _) => { if (Chosen() is { } p) setRam(p.RamMb); };
        var error = Kit.Status();
        var confirm = Kit.Button(Icons.Play, "Crear y encender", () =>
            create(name.Text!.Trim(), (Software)software.SelectedItem!, ((Choice)version.SelectedItem!).Version.Id, ramMb(), Chosen()), "primary");

        void Validate() => confirm.IsEnabled = !string.IsNullOrWhiteSpace(name.Text) && version.SelectedItem is not null;

        void Fill()
        {
            var shown = versions.Where(v => v.Stable || betas.IsChecked == true).Select(v => new Choice(v)).ToList();
            version.ItemsSource = shown;
            version.SelectedItem = shown.FirstOrDefault(c => c.Version.Stable) ?? shown.FirstOrDefault();
            Validate();
        }

        async void Load()
        {
            var current = ++request;
            var selected = (Software)software.SelectedItem!;
            setRam(selected == Software.Velocity ? 512 : 2048);
            versions = [];
            Fill();
            error.Text = "Cargando versiones...";
            try
            {
                var loaded = await Catalog.Versions(selected);
                if (current != request) return;
                versions = loaded;
                // Velocity's current line may only have SNAPSHOT names.
                if (loaded.All(v => !v.Stable)) betas.IsChecked = true;
                Fill();
                error.Text = "";
            }
            catch (Exception e)
            {
                if (current == request) error.Text = $"No se pudieron cargar las versiones: {e.Message}";
            }
        }

        software.SelectionChanged += (_, _) => Load();
        betas.IsCheckedChanged += (_, _) => Fill();
        name.TextChanged += (_, _) => Validate();
        version.SelectionChanged += (_, _) => Validate();

        var presetRow = Kit.Column(10, Kit.Text("Preset"), preset);
        presetRow.IsVisible = presets.Count > 0;
        Kit.Named(name, "Nombre");
        Kit.Named(software, "Software");
        Kit.Named(version, "Versión");
        Kit.Named(preset, "Preset");
        var buttons = Kit.Row(8, Kit.Button(null, "Cancelar", cancel), confirm);
        buttons.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        Children.AddRange([
            Kit.Text("Nuevo servidor", "title"),
            Kit.Text("Nombre"), name,
            Kit.Text("Software"), software,
            Kit.Text("Versión"), version, betas,
            Kit.Text("RAM"), ram,
            presetRow, error, buttons,
        ]);
        AttachedToVisualTree += (_, _) => name.Focus();
        Load();
    }
}
