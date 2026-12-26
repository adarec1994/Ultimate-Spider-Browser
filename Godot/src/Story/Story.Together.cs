using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Online;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const float Leap = 3f, Apart = 12f, Beside = 4f, GatherAfter = 0.35f, Strays = 1.5f, OtherRoom = 14f;
    private Vector3 _stood;
    private float _gather = -1f, _strayed;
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
        if (_missions.Active && (leapt || _shown && !playing)) _gather = GatherAfter;
        (_stood, _shown) = (here, playing);
        if (_city.Mate == null || _city.MateDown || !_missions.Active || Racing)
        {
            (_gather, _strayed) = (-1f, 0f);
            return;
        }
        if (playing) return;
        var mate = _mate.Place;
        _strayed = Misplaced(mate) ? _strayed + step : 0f;
        bool due = _gather >= 0f && (_gather -= step) < 0f && Severed(mate);
        if (!due && _strayed < Strays) return;
        _strayed = -Strays;
        _city.Out?.Add(News.Bring, to => Wire.Point(to, GameSpace.ToGodot(_hero.Place)));
    }
}
