using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using McCentral.Core;

namespace McCentral.UI;

public class PlayersView : ScrollViewer
{
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public PlayersView(ServerProcess process, Software software)
    {
        var list = Kit.Column(8);
        Content = list;
        string? drawn = null;

        void Draw()
        {
            var players = process.Players();
            var key = $"{process.State}|{string.Join(',', players)}";
            if (key == drawn) return;
            drawn = key;
            list.Children.Clear();
            if (players.Length == 0)
            {
                list.Children.Add(Kit.Text(process.State == ServerState.Stopped ? "Servidor apagado" : "No hay jugadores conectados", "muted"));
                return;
            }
            foreach (var player in players)
            {
                var actions = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
                // Velocity has no player moderation commands of its own.
                if (software != Software.Velocity)
                    foreach (var (label, command) in new[] { ("Dar OP", "op"), ("Quitar OP", "deop"), ("Whitelist", "whitelist add"), ("Kickear", "kick"), ("Banear", "ban") })
                        actions.Children.Add(Kit.Named(Kit.Button(null, label, () => process.Send($"{command} {player}"), command is "ban" ? "danger" : null), $"{label}: {player}"));
                var who = Kit.Row(10, Head(player), Kit.Text(player));
                who.Margin = new Thickness(0, 0, 12, 0);
                var row = new DockPanel();
                DockPanel.SetDock(who, Dock.Left);
                row.Children.AddRange([who, actions]);
                var card = new Border { Child = row };
                card.Classes.Add("card");
                list.Children.Add(card);
            }
        }

        void Changed() => Dispatcher.UIThread.Post(Draw);
        AttachedToVisualTree += (_, _) => { process.Changed += Changed; Draw(); };
        DetachedFromVisualTree += (_, _) => process.Changed -= Changed;
    }

    /// <summary>The face of the player's skin; a plain icon until it loads or if there is none.</summary>
    static Control Head(string player)
    {
        var box = new Panel { Width = 36, Height = 36, Children = { Kit.Icon(Icons.Users, 22, "#BDBDC4") } };
        Load();
        return box;

        async void Load()
        {
            try
            {
                if (await Heads.Skin(player) is not { } png) return;
                using var stream = new MemoryStream(png);
                var skin = new Bitmap(stream);
                box.Children.Clear();
                // The face, then the hat layer. Old 64x32 skins fill the hat area with solid color, which the game ignores.
                foreach (var x in skin.PixelSize.Height == 64 ? new[] { 8, 40 } : [8])
                {
                    var layer = new Image { Source = new CroppedBitmap(skin, new PixelRect(x, 8, 8, 8)), Width = 36, Height = 36 };
                    Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(layer, BitmapInterpolationMode.None);
                    box.Children.Add(layer);
                }
            }
            catch (Exception e) { System.Diagnostics.Trace.WriteLine(e); } // Offline: the icon stays.
        }
    }
}
