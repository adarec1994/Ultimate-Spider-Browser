using SpiderBrowser.Models;
using System.Collections.Generic;

namespace SpiderBrowser.Frontend;

public partial class StoryHud
{
    private readonly Dictionary<int, float> _racing = [];

    private void TrackRace()
    {
        if (!_race.On || _city.Visiting || !_story.Hero.Valid) return;
        if (!_city.PartnerShown || _story.Duel is not { } race)
        {
            _racing.Clear();
            return;
        }
        _racing[0] = TokenGame.Along(race, _story.GateOf(0), GameSpace.ToGodot(_story.Hero.Place));
        foreach (var mate in _city.Mates) _racing[mate.Number] = TokenGame.Along(race, _story.GateOf(mate.Number), mate.Body.GlobalPosition + mate.Body.RootOffset);
    }
}
