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

    static readonly Dictionary<string, string> OptionNames = new()
    {
        ["survival"] = "Supervivencia", ["creative"] = "Creativo", ["adventure"] = "Aventura", ["spectator"] = "Espectador",
        ["peaceful"] = "Pacífico", ["easy"] = "Fácil", ["normal"] = "Normal", ["hard"] = "Difícil",
        ["minecraft:normal"] = "Normal", ["minecraft:flat"] = "Plano", ["minecraft:large_biomes"] = "Biomas grandes", ["minecraft:amplified"] = "Amplificado",
    };

    /// <summary>Shows a Spanish name while server.properties keeps the game's value.</summary>
    record Option(string Value)
    {
        public override string ToString() => OptionNames.GetValueOrDefault(Value, Value);
    }

    readonly Func<int> ramMb;
    readonly List<(string Key, Func<string> Value)> properties = [];
    readonly List<string> ops;
    readonly List<string> whitelist;

    public SetupFields(Setup setup, bool gameServer, params Control[] extraRows)
    {
        Spacing = 8;
        ops = [.. setup.Ops];
        whitelist = [.. setup.Whitelist];

        var ram = Kit.RamSlider(setup.RamMb);
        ramMb = ram.GetMb;
        Children.AddRange([Kit.Text("Rendimiento", "heading"), Kit.Group([Kit.Setting("Memoria RAM", ram.View), .. extraRows])]);
        if (!gameServer) return;
        var rows = new List<Control>();

        foreach (var (key, label, options) in Fields)
        {
            var current = setup.Properties.GetValueOrDefault(key, Setups.DefaultProperties[key]);
            if (options is ["true", "false"])
            {
                var box = new CheckBox { IsChecked = current == "true" };
                properties.Add((key, () => box.IsChecked == true ? "true" : "false"));
                rows.Add(Kit.Setting(label, box, 52));
                continue;
            }

            if (options.Length > 0)
            {
                // Older servers use other names (flat, default); keep whatever they have.
                var combo = new ComboBox { ItemsSource = options.Union([current]).Select(v => new Option(v)).ToList(), SelectedItem = new Option(current), HorizontalAlignment = HorizontalAlignment.Stretch };
                properties.Add((key, () => ((Option)combo.SelectedItem!).Value));
                rows.Add(Kit.Setting(label, combo));
            }
            else
            {
                var box = new TextBox { Text = current };
                properties.Add((key, () => box.Text ?? ""));
                rows.Add(Kit.Setting(label, box));
            }
        }
        Children.AddRange([Kit.Text("Juego", "heading"), Kit.Group([.. rows])]);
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
        var input = Kit.Named(new TextBox { PlaceholderText = "Nombre del jugador y Enter" }, $"Añadir a {title}");
        void Draw()
        {
            chips.Children.Clear();
            foreach (var name in names.ToList())
            {
                var chip = Kit.Button(Icons.Close, name, () => { names.Remove(name); Draw(); });
                ToolTip.SetTip(chip, $"Quitar {name}");
                Kit.Named(chip, $"Quitar {name}");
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
        return Kit.Column(6, Kit.Text(title, "heading"), input, chips);
    }
}
