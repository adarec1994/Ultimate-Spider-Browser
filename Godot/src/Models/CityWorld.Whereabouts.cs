using SpiderBrowser.Story;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    internal string Whereabouts => _hero is not { } hero || !hero.IsInsideTree() ? "" : _neighborhoods?.At(GameSpace.ToGodot(hero.GlobalPosition)) switch
    {
        Neighborhood.Queens => "Queens", Neighborhood.Uptown => "Uptown", Neighborhood.Midtown => "Midtown", Neighborhood.Downtown => "Downtown", _ => ""
    };
}
