using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using McCentral.Core;

namespace McCentral.UI;

public class ConsoleView : DockPanel
{
    const int MaxLines = 3000;
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

    readonly AvaloniaList<string> lines = [];
    readonly List<string> pending = [];
    readonly List<string> sent = [];
    int cursor;

    public ConsoleView(ServerProcess process)
    {
        var list = new ListBox
        {
            ItemsSource = lines,
            Background = Brush.Parse("#111113"),
            BorderBrush = Brush.Parse("#0C0C0D"),
            BorderThickness = new Thickness(2),
            ItemTemplate = new FuncDataTemplate<string>((line, _) => Render(line), false),
        };
        list.Classes.Add("console");
        Kit.Named(list, "Salida de la consola");

        var input = Kit.Named(new TextBox { PlaceholderText = "Escribe un comando", FontFamily = Mono, Margin = new Thickness(0, 0, 8, 0) }, "Comando");
        void Send()
        {
            var command = input.Text?.Trim();
            if (string.IsNullOrEmpty(command)) return;
            process.Send(command.TrimStart('/'));
            sent.Add(command);
            cursor = sent.Count;
            input.Text = "";
        }
        input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Send();
            else if (e.Key is Key.Up or Key.Down && sent.Count > 0)
            {
                cursor = Math.Clamp(cursor + (e.Key == Key.Up ? -1 : 1), 0, sent.Count);
                input.Text = cursor == sent.Count ? "" : sent[cursor];
                input.CaretIndex = input.Text.Length;
                e.Handled = true;
            }
        };
        var bar = Kit.Split(input, Kit.IconButton(Icons.Send, "Enviar", Send, "primary"));
        bar.Margin = new Thickness(0, 8, 0, 0);
        SetDock(bar, Dock.Bottom);
        Children.Add(bar);
        Children.Add(list);

        // Lines arrive on worker threads and in bursts, so they are added in batches.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            string[] batch;
            lock (pending)
            {
                if (pending.Count == 0) return;
                batch = pending.ToArray();
                pending.Clear();
            }
            var scroll = list.Scroll as ScrollViewer;
            var atBottom = scroll is null || scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 40;
            lines.AddRange(batch);
            if (lines.Count > MaxLines) lines.RemoveRange(0, lines.Count - MaxLines);
            if (atBottom) list.ScrollIntoView(lines.Count - 1);
        };

        void Queue(string line) { lock (pending) pending.Add(line); }
        AttachedToVisualTree += (_, _) =>
        {
            lines.Clear();
            lock (pending) pending.Clear();
            process.Line += Queue;
            lines.AddRange(process.History());
            Dispatcher.UIThread.Post(() => { if (lines.Count > 0) list.ScrollIntoView(lines.Count - 1); }, DispatcherPriority.Background);
            timer.Start();
            input.Focus();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            process.Line -= Queue;
            timer.Stop();
        };
    }

    static Control Render(string? line)
    {
        var block = new SelectableTextBlock { FontFamily = Mono, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        foreach (var span in Ansi.Parse(line ?? ""))
        {
            var run = new Run(span.Text);
            if (span.Color is { } color) run.Foreground = new SolidColorBrush(color);
            if (span.Bold) run.FontWeight = FontWeight.Bold;
            block.Inlines!.Add(run);
        }
        return block;
    }
}
