using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using McCentral.Core;

namespace McCentral.UI;

/// <summary>Editor for the RAM, properties, ops and whitelist of a server or a preset.</summary>
public class SetupFields : StackPanel
{
    static readonly (string Key, string Label, string[] Options)[] Fields =
    [
        ("gamemode", "Modo de juego", ["survival", "creative", "adventure", "spectator"]),
        ("difficulty", "Dificultad", ["peaceful", "easy", "normal", "hard"]),
        ("level-type", "Tipo de mundo", ["minecraft:normal", "minecraft:flat", "minecraft:large_biomes", "minecraft:amplified"]),
        ("level-seed", "Semilla", []),
        ("max-players", "Jugadores máximos", []),
        ("motd", "Descripción (MOTD)", []),
        ("online-mode", "Solo cuentas premium", ["true", "false"]),
        ("white-list", "Whitelist activada", ["true", "false"]),
    ];

    readonly Func<int> ramMb;
    readonly List<(string Key, Func<string> Value)> properties = [];
    readonly List<string> ops;
    readonly List<string> whitelist;

    public SetupFields(Setup setup, bool gameServer)
    {
        Spacing = 8;
        ops = [.. setup.Ops];
        whitelist = [.. setup.Whitelist];

        var ram = Kit.RamSlider(setup.RamMb);
        ramMb = ram.GetMb;
        Children.AddRange([Kit.Text("RAM"), ram.View]);
        if (!gameServer) return;

        foreach (var (key, label, options) in Fields)
        {
            var current = setup.Properties.GetValueOrDefault(key, Setups.DefaultProperties[key]);
            if (options is ["true", "false"])
            {
                var box = new CheckBox { Content = label, IsChecked = current == "true" };
                properties.Add((key, () => box.IsChecked == true ? "true" : "false"));
                Children.Add(box);
                continue;
            }

            Children.Add(Kit.Text(label));
            if (options.Length > 0)
            {
                // Older servers use other names (flat, default); keep whatever they have.
                var combo = new ComboBox { ItemsSource = options.Union([current]).ToList(), SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch };
                properties.Add((key, () => (string)combo.SelectedItem!));
                Children.Add(combo);
            }
            else
            {
                var box = new TextBox { Text = current };
                properties.Add((key, () => box.Text ?? ""));
                Children.Add(box);
            }
        }
        Children.Add(Names("Operadores", ops));
        Children.Add(Names("Whitelist", whitelist));
    }

    public Setup Value() => new()
    {
        RamMb = ramMb(),
        Properties = properties.ToDictionary(p => p.Key, p => p.Value()),
        Ops = [.. ops],
        Whitelist = [.. whitelist],
    };

    static Control Names(string title, List<string> names)
    {
        var chips = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        var input = new TextBox { PlaceholderText = "Nombre del jugador y Enter" };
        void Draw()
        {
            chips.Children.Clear();
            foreach (var name in names.ToList())
            {
                var chip = Kit.Button(Icons.Close, name, () => { names.Remove(name); Draw(); });
                ToolTip.SetTip(chip, $"Quitar {name}");
                chips.Children.Add(chip);
            }
        }
        input.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            var name = input.Text?.Trim() ?? "";
            if (!Config.IsPlayerName(name) || names.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
            names.Add(name);
            input.Text = "";
            Draw();
        };
        Draw();
        return Kit.Column(6, Kit.Text(title), input, chips);
    }
}
