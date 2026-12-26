using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System.IO;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    internal string Champion(int number)
    {
        var (name, role) = number == Seat ? (OwnTitle, Role) : AllyOf(number) is { } ally ? (ally.Name, ally.Role) : ("", HeroRole.Spider);
        return $"{(name.Length > 0 ? $"{name} ({role.Title})" : role.Title)} WINS!".ToUpperInvariant();
    }

    internal void Crown(int winner)
    {
        Hud?.Crown(Champion(winner));
        if (!Visiting) Out?.Add(News.Crown, to => to.Write((ushort)winner));
    }

    internal void Report(int run, int gate) => Out?.Add(News.Gate, to =>
    {
        to.Write((byte)run);
        to.Write((byte)gate);
    });

    private void Reported(int who, BinaryReader from)
    {
        int run = from.ReadByte(), gate = from.ReadByte();
        if (Story is { Duelling: true }) Story.MatePassed(who, run, gate);
        else Tokens?.MatePassed(who, run, gate);
    }
}
