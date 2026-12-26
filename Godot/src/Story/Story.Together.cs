using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Online;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const float Leap = 3f, Apart = 12f, Beside = 4f, GatherAfter = 0.35f, Strays = 1.5f, OtherRoom = 14f;
    private Vector3 _stood;
    private bool _shown;

    private bool Severed(Vector3 mate)
    {
        var here = _hero.Place;
        float apart = here.DistanceTo(mate);
        return apart > Apart || apart > Beside && Blocked(here + Vector3.Up * 0.5f, mate + Vector3.Up * 0.5f);
    }

    private bool Misplaced(Vector3 mate)
    {
        bool inside = _city.Encloses(GameSpace.ToGodot(_hero.Place));
        if (inside != _city.Encloses(GameSpace.ToGodot(mate)) || inside && _hero.Place.DistanceTo(mate) > OtherRoom) return true;
        return Walled && Allowed(_hero.Place) && !Allowed(mate);
    }

    private void KeepTogether(float step)
    {
        if (!_hero.Valid) return;
        var here = _hero.Place;
        bool leapt = here.DistanceTo(_stood) > Leap, playing = !MayLookDown;
        bool gathers = _missions.Active && (leapt || _shown && !playing);
        (_stood, _shown) = (here, playing);
        bool free = !_missions.Active || Racing;
        foreach (var mate in _mates)
        {
            if (gathers) mate.Gather = GatherAfter;
            if (free || !mate.Valid || mate.Mate!.Down)
            {
                (mate.Gather, mate.Strayed) = (-1f, 0f);
                continue;
            }
            if (playing) continue;
            var place = mate.Place;
            mate.Strayed = Misplaced(place) ? mate.Strayed + step : 0f;
            bool due = mate.Gather >= 0f && (mate.Gather -= step) < 0f && Severed(place);
            if (!due && mate.Strayed < Strays) continue;
            mate.Strayed = -Strays;
            _city.Out?.AddTo(mate.Number, News.Bring, to => Wire.Point(to, GameSpace.ToGodot(_hero.Place)));
        }
    }
}
