using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace McCentral.UI;

/// <summary>Small factory helpers so views stay readable in plain C#.</summary>
public static class Kit
{
    public static Control Icon(string data, double size = 16, string color = "#e8e9eb") => new Viewbox
    {
        Width = size, Height = size,
        Child = new Canvas
        {
            Width = 24, Height = 24,
            Children =
            {
                new Avalonia.Controls.Shapes.Path
                {
                    Data = Geometry.Parse(data), Stroke = Brush.Parse(color), StrokeThickness = 2,
                    StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
                },
            },
        },
    };

    /// <summary>A brand logo (filled shape, its own color).</summary>
    public static Control Brand(string data, string color, double size = 16) => new Viewbox
    {
        Width = size, Height = size,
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
        if (style is not null) button.Classes.Add(style);
        button.Click += (_, _) => click();
        return button;
    }

    public static Button IconButton(string icon, string tip, Action click, string? style = null)
    {
        var button = Button(icon, null, click, style);
        ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, tip);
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
        Avalonia.Automation.AutomationProperties.SetName(slider, "RAM en GB");
        var touched = false;
        var value = mb;
        void Show() => label.Text = $"{value / 1024.0:0.#} GB";
        slider.Value = mb / 1024.0;
        slider.ValueChanged += (_, _) => { if (touched) return; value = (int)Math.Round(slider.Value) * 1024; Show(); };
        Show();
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

    public static Control Dot(string color) => new Ellipse { Width = 10, Height = 10, Fill = Brush.Parse(color), Margin = new Thickness(0, 0, 4, 0) };
}
