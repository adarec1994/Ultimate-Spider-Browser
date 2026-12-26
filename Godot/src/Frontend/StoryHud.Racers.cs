using SpiderBrowser.Models;

namespace SpiderBrowser.Frontend;

public partial class StoryHud
{
    private float _mateAt, _ownAt;

    private void TrackRace()
    {
        if (!_race.On || _city.Visiting || !_story.Hero.Valid) return;
        if (_city.Mate is not { } mate || _story.Duel is not var (race, own, theirs))
        {
            (_ownAt, _mateAt) = (_heroAt, 0f);
            return;
        }
        _ownAt = TokenGame.Along(race, own, GameSpace.ToGodot(_story.Hero.Place));
        _mateAt = TokenGame.Along(race, theirs, mate.GlobalPosition + mate.RootOffset);
    }
}
