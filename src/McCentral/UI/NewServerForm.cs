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
        var ram = new Slider { Minimum = 1, Maximum = TotalRamGb(), Value = 2, TickFrequency = 1, IsSnapToTickEnabled = true };
        var ramLabel = Kit.Text("2 GB");
        ramLabel.MinWidth = 48;
        ramLabel.TextAlignment = Avalonia.Media.TextAlignment.Right;
        Avalonia.Automation.AutomationProperties.SetName(ram, "RAM en GB");
        ram.ValueChanged += (_, _) => ramLabel.Text = $"{ram.Value} GB";
        var error = Kit.Text("", "muted");
        var confirm = Kit.Button(Icons.Play, "Crear y encender", () =>
            create(name.Text!.Trim(), (Software)software.SelectedItem!, ((Choice)version.SelectedItem!).Version.Id, (int)ram.Value * 1024), "primary");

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
            ram.Value = selected == Software.Velocity ? 1 : 2;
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

        var buttons = Kit.Row(8, Kit.Button(null, "Cancelar", cancel), confirm);
        buttons.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        Children.AddRange([
            Kit.Text("Nuevo servidor", "title"),
            Kit.Text("Nombre"), name,
            Kit.Text("Software"), software,
            Kit.Text("Versión"), version, betas,
            Kit.Text("RAM"), Kit.Split(ram, ramLabel),
            error, buttons,
        ]);
        AttachedToVisualTree += (_, _) => name.Focus();
        Load();
    }

    // Windows reports slightly less than the installed size, hence the rounding.
    static int TotalRamGb() => Math.Max(2, (int)Math.Round(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (double)(1L << 30)));
}
