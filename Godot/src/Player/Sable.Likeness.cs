using Godot;
using SpiderBrowser.Combat;
using System;

namespace SpiderBrowser.Player;

public partial class Sable
{
    private const uint Tells = 470, TellsEmpty = 470, TellsPistol = 471, TellsBlaster = 472, TellsShot = 473, TellsCharge = 474, TellsScatter = 475, TellsBlast = 476;
    private const int Strengths = 8;
    private const float Reminds = 1.5f, Forgets = 4f, Farthest = 120f, LongestCharge = 8f;

    private int _held = -1, _heard;
    private float _reminds, _forgets, _gathered;

    public int Heard => _heard;
    public int Holding => Array.FindIndex(_guns, g => g is { Visible: true });
    public bool Gathering => _gathers != null;

    private void Tell(uint what, Vector3 at)
    {
        if (Afar == null) City?.Life?.Flash(Impacts, what, at);
    }

    private void TellHeld(float dt)
    {
        int now = Holding;
        _reminds -= dt;
        if (now == _held && (now < 0 || _reminds > 0f)) return;
        (_held, _reminds) = (now, Reminds);
        Tell(now < 0 ? TellsEmpty : now == Pistol ? TellsPistol : TellsBlaster, Middle);
    }

    private void TellShot(int gun, Vector3 from, Vector3 way, float blast)
    {
        var far = from + way * Farthest;
        var end = City?.Life?.Along(from, far, 0.2f) is { } body ? body : Ray(from, far)?.Position ?? far;
        if (Ray(from, end) is { } wall) end = wall.Position;
        Tell(gun == Pistol ? TellsShot : TellsBlast + (uint)Math.Clamp((int)MathF.Round((blast - WeakReach) / (StrongReach - WeakReach) * (Strengths - 1)), 0, Strengths - 1), end);
    }

    internal override void Shows(uint what, Vector3 at)
    {
        if (what is < Tells or >= TellsBlast + Strengths)
        {
            base.Shows(what, at);
            return;
        }
        if (Afar == null) return;
        switch (what)
        {
            case TellsEmpty or TellsPistol or TellsBlaster:
                Holds((int)what - (int)TellsPistol);
                break;
            case TellsCharge:
                _gathered = 0f;
                Gather();
                break;
            case TellsScatter: Scatter(); break;
            case TellsShot: Hears(Pistol, at, 0f); break;
            default:
                Scatter();
                Hears(Blaster, at, Mathf.Lerp(WeakReach, StrongReach, (what - TellsBlast) / (Strengths - 1f)));
                break;
        }
    }

    private void Holds(int gun)
    {
        _forgets = Forgets;
        for (int i = 0; i < _guns.Length; ++i)
            if (_guns[i] is { } held) held.Visible = i == gun;
    }

    private void Hears(int gun, Vector3 at, float blast)
    {
        if (gun >= _arms.Length || _home is not { } home) return;
        _heard++;
        Holds(gun);
        var from = Muzzle(gun);
        var way = at - from;
        if (!way.IsZeroApprox()) City?.Life?.HeroFires(_arms[gun], home, _guns[gun], from, way.Normalized(), new Blow(0f, Harm.Shot, way.Normalized()), blast, null, way.Length() + 2f);
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        if (_forgets > 0f && (_forgets -= dt) <= 0f) Holds(-1);
        if (_gathers != null && (_gathered += dt) > LongestCharge) Scatter();
    }
}
