using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System.IO;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    internal string Champion(bool mate)
    {
        var (name, role) = mate ? (MateTitle, Partner is { Alive: true } ally ? ally.Role : HeroRole.Gwen) : (OwnTitle, Role);
        return $"{(name.Length > 0 ? $"{name} ({role.Title})" : role.Title)} WINS!".ToUpperInvariant();
    }

    internal void Crown(bool mate)
    {
        Hud?.Crown(Champion(mate));
        if (!Visiting) Out?.Add(News.Crown, to => to.Write(!mate));
    }

    internal void Report(int run, int gate) => Out?.Add(News.Gate, to =>
    {
        to.Write((byte)run);
        to.Write((byte)gate);
    });

    private void Reported(BinaryReader from)
    {
        int run = from.ReadByte(), gate = from.ReadByte();
        if (Story is { Duelling: true }) Story.MatePassed(run, gate);
        else Tokens?.MatePassed(run, gate);
    }
}
