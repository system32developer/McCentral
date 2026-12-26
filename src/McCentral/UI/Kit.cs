using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using McCentral.Core;

namespace McCentral.UI;

/// <summary>Small factory helpers so views stay readable in plain C#.</summary>
public static class Kit
{
    public static Control Icon(string data, double size = 16, string color = "#FFFFFF") => new Viewbox
    {
        Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
        Child = new Canvas
        {
            Width = 24, Height = 24,
            Children =
            {
                new Avalonia.Controls.Shapes.Path
                {
                    Data = Geometry.Parse(data), Stroke = Brush.Parse(color), StrokeThickness = 2,
                    StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
                    // Play and stop are solid: an empty square reads as a missing glyph.
                    Fill = data == Icons.Play || data == Icons.Stop ? Brush.Parse(color) : null,
                },
            },
        },
    };

    /// <summary>A brand logo (filled shape, its own color).</summary>
    public static Control Brand(string data, string color, double size = 16) => new Viewbox
    {
        Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
        Child = new Canvas
        {
            Width = 24, Height = 24,
            Children = { new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(data), Fill = Brush.Parse(color) } },
        },
    };

    public static Image Logo(double size) => new()
    {
        Width = size, Height = size,
        Source = new Bitmap(AssetLoader.Open(new Uri("avares://McCentral/Assets/logo.png"))),
    };

    public static TextBlock Text(string text, string? style = null)
    {
        var block = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (style is not null) block.Classes.Add(style);
        return block;
    }

    public static Button Button(string? icon, string? text, Action click, string? style = null)
    {
        var content = Row(8);
        if (icon is not null) content.Children.Add(Icon(icon));
        if (text is not null) content.Children.Add(Text(text));
        var button = new Button { Content = content, VerticalAlignment = VerticalAlignment.Center };
        // The content is a panel, so screen readers need the name spelled out.
        if (text is not null) AutomationProperties.SetName(button, text);
        if (style is not null) button.Classes.Add(style);
        button.Click += (_, _) => click();
        return button;
    }

    public static Button IconButton(string icon, string tip, Action click, string? style = null)
    {
        var button = Button(icon, null, click, style);
        ToolTip.SetTip(button, tip);
        AutomationProperties.SetName(button, tip);
        return button;
    }

    public static StackPanel Row(double spacing = 8, params Control[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.AddRange(children);
        return panel;
    }

    public static StackPanel Column(double spacing = 8, params Control[] children)
    {
        var panel = new StackPanel { Spacing = spacing };
        panel.Children.AddRange(children);
        return panel;
    }

    /// <summary>Slider in whole gigabytes; the value is read and written in megabytes.</summary>
    public static (Control View, Func<int> GetMb, Action<int> SetMb) RamSlider(int mb)
    {
        // Windows reports slightly less than the installed size, hence the rounding.
        var total = Math.Max(2, (int)Math.Round(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (double)(1L << 30)));
        var slider = new Slider { Minimum = 1, Maximum = total, TickFrequency = 1, IsSnapToTickEnabled = true };
        var label = Text("");
        label.MinWidth = 48;
        label.TextAlignment = TextAlignment.Right;
        AutomationProperties.SetName(slider, "Memoria RAM en GB");
        var touched = false;
        var value = mb;
        void Show() => label.Text = $"{value / 1024.0:0.#} GB";
        slider.Value = mb / 1024.0;
        slider.ValueChanged += (_, _) => { if (touched) return; value = (int)Math.Round(slider.Value) * 1024; Show(); };
        Show();
        label.Margin = new Thickness(10, 0, 0, 0);
        return (Split(slider, label), () => value, next =>
        {
            touched = true;
            value = next;
            slider.Value = next / 1024.0;
            touched = false;
            Show();
        });
    }

    /// <summary>Left content stretches, right content keeps its size.</summary>
    public static DockPanel Split(Control left, Control right)
    {
        var panel = new DockPanel();
        DockPanel.SetDock(right, Dock.Right);
        panel.Children.Add(right);
        panel.Children.Add(left);
        return panel;
    }

    /// <summary>Server icon in the state's color; anything but stopped also gets a badge, so color is not the only cue.</summary>
    public static Control Dot(ServerState state)
    {
        var color = state switch { ServerState.Running => "#55C66A", ServerState.Stopped => "#BDBDC4", _ => "#F0B232" };
        var icon = new Panel { Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center, Children = { Icon(Icons.Server, 16, color) } };
        if (state != ServerState.Stopped)
            icon.Children.Add(new Ellipse
            {
                Width = 8, Height = 8, Fill = Brush.Parse(color), Stroke = Brush.Parse("#1C1C1E"), StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            });
        return icon;
    }

    /// <summary>A status line that screen readers announce when it changes.</summary>
    public static TextBlock Status()
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap };
        block.Classes.Add("muted");
        AutomationProperties.SetLiveSetting(block, AutomationLiveSetting.Polite);
        return block;
    }

    public static T Named<T>(T control, string name) where T : Control
    {
        AutomationProperties.SetName(control, name);
        return control;
    }

    /// <summary>One settings row: label on the left, control on the right.</summary>
    public static Control Setting(string label, Control control, double width = 260)
    {
        AutomationProperties.SetName(control, label);
        control.Width = width;
        control.VerticalAlignment = VerticalAlignment.Center;
        var row = Split(Text(label), control);
        row.MinHeight = 52;
        row.Margin = new Thickness(14, 0);
        return row;
    }

    /// <summary>A sunken box holding rows separated by a line.</summary>
    public static Border Group(params Control[] rows)
    {
        var column = new StackPanel();
        foreach (var row in rows)
        {
            if (column.Children.Count > 0) column.Children.Add(new Border { Height = 1, Background = Brush.Parse("#3A3A40") });
            column.Children.Add(row);
        }
        var box = new Border { Child = column };
        box.Classes.Add("group");
        return box;
    }
}
