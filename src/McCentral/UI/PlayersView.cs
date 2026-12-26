using Avalonia.Controls;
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
                var actions = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
                // Velocity has no player moderation commands of its own.
                if (software != Software.Velocity)
                    foreach (var (label, command) in new[] { ("Dar OP", "op"), ("Quitar OP", "deop"), ("Whitelist", "whitelist add"), ("Expulsar", "kick"), ("Banear", "ban") })
                        actions.Children.Add(Kit.Button(null, label, () => process.Send($"{command} {player}"), command is "ban" ? "danger" : null));
                var card = new Border { Child = Kit.Column(8, Kit.Text(player), actions) };
                card.Classes.Add("card");
                list.Children.Add(card);
            }
        }

        void Changed() => Dispatcher.UIThread.Post(Draw);
        AttachedToVisualTree += (_, _) => { process.Changed += Changed; Draw(); };
        DetachedFromVisualTree += (_, _) => process.Changed -= Changed;
    }
}
