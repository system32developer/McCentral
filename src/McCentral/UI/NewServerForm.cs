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

    public NewServerForm(Action<string, Software, string, int> create, Action cancel)
    {
        Spacing = 10;
        Width = 420;

        var name = new TextBox { PlaceholderText = "Lobby" };
        var software = new ComboBox { ItemsSource = Enum.GetValues<Software>(), SelectedIndex = 0, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        var version = new ComboBox { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, MaxDropDownHeight = 320 };
        var betas = new CheckBox { Content = "Mostrar betas" };
        var ram = new NumericUpDown { Minimum = 512, Maximum = TotalRamMb(), Value = 2048, Increment = 512, FormatString = "0" };
        var eula = new CheckBox { Content = "Acepto el EULA de Minecraft" };
        var eulaLink = new HyperlinkButton { Content = "Leer", NavigateUri = new Uri("https://aka.ms/MinecraftEULA") };
        var eulaRow = Kit.Row(4, eula, eulaLink);
        var error = Kit.Text("", "muted");
        var confirm = Kit.Button(Icons.Play, "Crear y encender", () =>
            create(name.Text!.Trim(), (Software)software.SelectedItem!, ((Choice)version.SelectedItem!).Version.Id, (int)(ram.Value ?? 2048)), "primary");

        void Validate() => confirm.IsEnabled = !string.IsNullOrWhiteSpace(name.Text) && version.SelectedItem is not null
            && (eula.IsChecked == true || !eulaRow.IsVisible);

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
            eulaRow.IsVisible = selected != Software.Velocity;
            ram.Value = selected == Software.Velocity ? 512 : 2048;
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
        eula.IsCheckedChanged += (_, _) => Validate();
        version.SelectionChanged += (_, _) => Validate();

        var buttons = Kit.Row(8, Kit.Button(null, "Cancelar", cancel), confirm);
        buttons.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        Children.AddRange([
            Kit.Text("Nuevo servidor", "title"),
            Kit.Text("Nombre"), name,
            Kit.Text("Software"), software,
            Kit.Text("Versión"), version, betas,
            Kit.Text("RAM (MB)"), ram,
            eulaRow, error, buttons,
        ]);
        AttachedToVisualTree += (_, _) => name.Focus();
        Load();
    }

    static int TotalRamMb() => (int)(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024));
}
