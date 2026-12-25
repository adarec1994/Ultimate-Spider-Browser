using Godot;

namespace SpiderBrowser.Combat;

internal sealed partial class Brawler
{
    private const int Lasts = 3;
    private int _loose;
    private Vector3 _along;

    public Vector3? Wall { get; private set; }
    public bool Laden { get; set; }

    public Basis Attitude => Wall is { } up ? new Basis(up.Cross(_along), up, _along) : new Basis(new Vector3(Forward.Z, 0f, -Forward.X), Vector3.Up, Forward);

    public float Height => Held;

    public bool Weightless { get; set; }

    public void Cling(Vector3 position, Vector3 wall, Vector3 way)
    {
        Float(position);
        Wall = wall;
        way = way.Slide(wall);
        if (!way.IsZeroApprox()) _along = way.Normalized();
        if (Level(_along) is var level && level.LengthSquared() > 0.01f) Forward = level.Normalized();
    }

    public void Float(Vector3 position)
    {
        if (Airborne || Stance == Stance.Leaping)
        {
            (Airborne, _plunges, _leapt, _goal, _acts) = (false, false, false, null, null);
            Stance = Stance.Idle;
        }
        _speed = Vector3.Zero;
        Position = position;
        (_loose, Wall) = (Lasts, null);
    }

    public void Stay()
    {
        if (_loose > 0) _loose = Lasts;
    }

    public bool Rides => Stance == Stance.Striking && Move is { Way: 0x210 };

    private bool Clings()
    {
        if (_loose == 0) return false;
        if (--_loose == 0 || Stance != Stance.Idle && !Rides)
        {
            (_loose, Wall) = (0, null);
            _feet = Position.Y - Held;
            _hop = 0f;
            return false;
        }
        return true;
    }
}
