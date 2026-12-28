using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

public partial class Rhino
{
    private enum Hold { None, Reaches, Holds, Smashes, Hurls, Grinds, Rests }

    private const float Stretch = 7f, Closely = 4.1f, Nearby = 2.3f, Snatches = 0.245f, Steady = 0.85f, Slammed = 0.65f, Flung = 0.62f, Trodden = 0.573f, Dangles = 0.55f;
    private protected virtual string Choices => "\"Q\" SMASH     \"E\" STOMP     \"F\" THROW";
    private Hold _hold;
    private IPrey? _prey, _sought;
    private float _time, _held;
    private bool _acted;
    private Vector3 _hips, _hipsWere;
    private Transform3D _was;

    public bool Gripping => _hold != Hold.None;
    public bool HoldsSomeone => _prey != null;
    public string Deeds => _hold.ToString();
    private bool Rooted => _hold is not (Hold.None or Hold.Holds);

    private static Vector3 Place(IPrey prey) => ((IMark)prey).Place;
    private Vector3 Toward(Vector3 place) => (place - Middle).Slide(Up) is var gap && gap.LengthSquared() > 0.01f ? gap.Normalized() : Onward;
    private float Apart(IPrey prey) => (Place(prey) - Middle).Slide(Up).Length();

    private IPrey? Within(float reach)
    {
        var way = Pushed is var push && push != Vector3.Zero ? push.Normalized() : Onward;
        return Within(reach, way) ?? (push == Vector3.Zero ? Within(reach, Gaze) : null);
    }

    private IPrey? Within(float reach, Vector3 way)
    {
        if (City?.Life is not { } life) return null;
        bool Fits(IPrey? prey) => prey is { Graspable: true } && Apart(prey) < reach && MathF.Abs(Place(prey).Y - Middle.Y) < 3f && Toward(Place(prey)).Dot(way) > 0.2f && Ray(Middle, Place(prey) + Up * 0.2f, BoxWorld.Solid) == null;
        var prey = life.Seek(Middle, way, false) is var (mark, zone) && zone <= CityLife.Targeted ? mark as IPrey : null;
        if (!Fits(prey)) prey = life.Passer(Middle, way) is var (passer, near) && near <= CityLife.Targeted ? passer as IPrey : null;
        return Fits(prey) ? prey : null;
    }

    protected override bool PicksUp()
    {
        if (Gripping || _rush is not (Rush.None or Rush.Charges or Rush.Skids) || Within(4.2f) != null) return false;
        var (rush, speed) = (_rush, _speed);
        if (rush != Rush.None && _speed > Again) return false;
        _rush = Rush.None;
        if (base.PicksUp()) return true;
        (_rush, _speed) = (rush, speed);
        return false;
    }

    private protected override ILoad? Liftable(Vector3 spot, Vector3 ahead) =>
        base.Liftable(spot, ahead) ?? base.Liftable(spot, Pushed is var push && push != Vector3.Zero ? push.Normalized() : Gaze);

    protected override void PressGrab()
    {
        if (_hold == Hold.Holds) Hurl();
        else if (!Gripping && !Heaving && !Stricken && !Down && Allows("grab") && IsOnFloor() && _rush is not (Rush.Crashes or Rush.Soars or Rush.Dives or Rush.Winds)) Reaches();
    }

    private void Reaches()
    {
        Halts();
        var prey = Within(Stretch);
        Desist();
        (_hold, _time, _acted, _sought) = (Hold.Reaches, 0f, false, prey);
        Facing = prey != null ? Toward(Place(prey)) : Pushed is var push && push != Vector3.Zero ? push.Normalized() : Onward;
        PlayOnce(RhinoData.Grabbing);
        Sounds?.Play("ArmRaise_Swipe", 1f);
    }

    private Vector3 Closes(float dt)
    {
        if (_acted || _sought is not { Graspable: true } prey) return Vector3.Zero;
        float left = Apart(prey) - Nearby;
        return left <= 0f ? Vector3.Zero : Toward(Place(prey)) * MathF.Min(24f, left / MathF.Max(dt, Snatches - _time));
    }

    private void Grips(float dt)
    {
        if (_hold == Hold.None) return;
        if (Stricken || Down || Underwater || _prey is { } lost && (!lost.Active || !lost.Fed))
        {
            LetsGo();
            return;
        }
        _time += dt;
        if (_prey != null) _held += dt;
        switch (_hold)
        {
            case Hold.Reaches:
                if (!_acted && _sought is { } sought) Facing = Toward(Place(sought));
                if (!_acted && _time >= Snatches) Snatch();
                if (_prey != null && _time >= Steady)
                {
                    (_hold, _time, ActionTime) = (Hold.Holds, 0f, 0f);
                    City?.Hud?.Say(Choices, 3f);
                }
                else if (_acted && _prey == null && (ActionTime <= 0.05f || _time > 0.6f && Pushed != Vector3.Zero)) LetsGo();
                break;
            case Hold.Holds:
                if (_prey is { Spurns: > 0f } live && _held > 1.2f)
                {
                    float cost = live.Spurns;
                    _prey = null;
                    live.Burst(HeldAt(0f));
                    LetsGo();
                    Suffer(new Blow(cost, Harm.Directed, -Facing, "Electro_Eject"));
                }
                break;
            case Hold.Smashes when !_acted && _time >= Slammed:
                _acted = true;
                var spot = Reached(3.4f);
                Quake(spot, 3.2f, 16f, "RHINO_SMASH");
                Bites(45f);
                Frees(Onward * 3f + Up * 5f, 4f);
                break;
            case Hold.Hurls when !_acted && _time >= Flung: Lets(); break;
            case Hold.Grinds when !_acted && _time >= Trodden:
                _acted = true;
                Quake(Reached(1f), 3f, 12f, "RHINO_GRIND");
                Bites(55f);
                Frees(Onward * 1.5f + Up * 2f, 4f);
                break;
        }
        if (_hold is Hold.Smashes or Hold.Hurls or Hold.Grinds && _acted && (ActionTime <= 0.05f || _time > Slammed + 0.45f && Pushed != Vector3.Zero)) LetsGo();
    }

    private void Snatch()
    {
        _acted = true;
        if (_sought is { Graspable: true } found && Apart(found) < Closely)
        {
            var caught = City?.Life?.Grasp(found) ?? found;
            (_prey, _sought, _held) = (caught, null, 0f);
            _was = new Transform3D(Basis.LookingAt(-Onward, Up), Place(caught));
            _hips = _hipsWere = Place(caught);
            caught.Seize(caught.Real is Walker ? "runscream" : "feed_loop", _was);
            City?.Life?.Cry(caught, "thug_hit");
            Sounds?.Play("impact", 1f);
            if (GD.Randf() < 0.4f) Sounds?.Say("laugh", "2", "1");
            Pads.Shake(0.4f, 0.6f, 0.15f);
            return;
        }
        _sought = null;
        Strikes("RHINO_SWEEP", 12f, "Wounded_Big_Mid", Middle + Onward, Middle + Onward * 2.6f, 1.5f, true, 7f);
        City?.Life?.Bowls(Middle + Onward, Middle + Onward * 2.4f, 0.8f, Onward * 9f + Up * 5f, 2f, 6);
    }

    private void Acts(Hold hold, string state)
    {
        if (_hold != Hold.Holds || _prey == null) return;
        if (Pushed is var push && push != Vector3.Zero) Facing = push.Normalized();
        (_hold, _time, _acted, _was) = (hold, 0f, false, _prey.Held ?? HeldAt(0f));
        PlayOnce(state);
        City?.BeginPropAttack();
    }

    private void Smash() => Acts(Hold.Smashes, RhinoData.Smashing);
    private void Grind() => Acts(Hold.Grinds, RhinoData.Grinding);

    private void Hurl()
    {
        Acts(Hold.Hurls, RhinoData.Hurling);
        if (_hold == Hold.Hurls && Pushed == Vector3.Zero && (-Camera.GlobalBasis.Z).Slide(Up) is var way && way.LengthSquared() > 0.001f) Facing = way.Normalized();
    }

    private void Lets()
    {
        _acted = true;
        var ahead = Onward;
        var from = _hips;
        var goal = City?.Life?.Seek(Middle, ahead, false) is ({ Around: true } mark, <= CityLife.Targeted) && mark != _prey as IMark ? mark.Place + Up * 0.3f : from + ahead * 24f + Up;
        var way = goal - from;
        float time = MathF.Max(0.15f, way.Length() / 27f);
        if (GD.Randf() < 0.4f) Sounds?.Say("attack_smash", "2", "1");
        Frees(way / time + Up * (0.5f * 9.8f * time), 30f);
    }

    private void Bites(float harm)
    {
        if (_prey is not { } prey) return;
        City?.Life?.Cry(prey, "thug_hit");
        City?.Life?.HitGround(GameSpace.ToGodot(Place(prey)));
        prey.Bite(harm);
    }

    private void Frees(Vector3 speed, float harm)
    {
        if (_prey is not { } prey) return;
        _prey = null;
        if (!prey.Active || !prey.Fed) return;
        var at = prey.Held ?? HeldAt(0f);
        if (prey.Real is Walker)
        {
            prey.Fling(new Transform3D(Basis.LookingAt(speed.Slide(Up).Normalized(), Up), at.Origin));
            City?.Life?.Cry(prey, "spat");
            return;
        }
        prey.Discard();
        if (prey.Active && !prey.Fed) ((IMark)prey).Struck(new Blow(harm, Harm.Directed, speed, "Enter_Prop_Physics", ByHero: true) { Count = Combat.Blow.Next(), Push = GameSpace.ToGodot(speed) });
    }

    private protected virtual Vector3 Palm => Tip("BIP01 R PROPHAND") ?? Middle;

    private Transform3D HeldAt(float dt)
    {
        var palm = Palm;
        if (dt > 0f)
        {
            var next = _hips + (_hips - _hipsWere).LimitLength(60f * dt) * 0.93f + Up * (-22f * dt * dt);
            var gap = next - palm;
            _hipsWere = _hips;
            _hips = palm + (gap.IsZeroApprox() ? Vector3.Down : gap.Normalized()) * Dangles;
            if (_hips.Y < GlobalPosition.Y + 0.25f) _hips.Y = GlobalPosition.Y + 0.25f;
        }
        var up = (palm - _hips).Normalized();
        if (up.IsZeroApprox()) up = Up;
        var ahead = (-Onward).Slide(up);
        if (ahead.LengthSquared() < 1e-3f) ahead = Up.Slide(up);
        return new Transform3D(Basis.LookingAt(ahead.Normalized(), up), _hips);
    }

    private void Carries(float dt)
    {
        if (_prey is not { } prey) return;
        if (!prey.Active || !prey.Fed)
        {
            LetsGo();
            return;
        }
        var at = HeldAt(dt);
        if (_hold == Hold.Grinds)
        {
            var lies = new Transform3D(Basis.LookingAt(Up, Onward), Reached(1.1f) + Up * 0.3f);
            at = _was.InterpolateWith(lies, Math.Clamp(_time / 0.25f, 0f, 1f));
        }
        else if (_held < 0.2f) at = _was.InterpolateWith(at, _held / 0.2f);
        prey.Carry(at);
    }

    private void LetsGo()
    {
        if (_prey is { Active: true, Fed: true } prey) prey.Discard();
        bool acts = Rooted;
        (_prey, _sought, _hold) = (null, null, Hold.None);
        if (acts) ActionTime = 0f;
    }

    private protected override float Beside => 0.55f;
    private protected override string Lifting(bool hasty, float bearing) => hasty ? Thrown(bearing, false) : RhinoData.Hoisting;
    private protected override string? Then(string state, float bearing, bool hasty) => state == RhinoData.Hoisting && !hasty ? RhinoData.Lifted : state is RhinoData.Hoisting or RhinoData.Lifted ? Thrown(bearing, true) : null;

    private string Thrown(float bearing, bool high)
    {
        if (GD.Randf() < 0.35f) Sounds?.Say("attack_smash", "2", "1");
        float off = MathF.Abs(bearing);
        if (off <= 45f) return high ? RhinoData.TossingHigh : RhinoData.Tossing;
        if (off > 135f) return RhinoData.TossingBack;
        return MathF.Sign(Motion.Path(RhinoData.TossingLeft)?.Turn ?? 0f) == MathF.Sign(bearing) ? RhinoData.TossingLeft : RhinoData.TossingRight;
    }

    private protected override Transform3D Grasps()
    {
        Vector3 left = Tip("BIP01 L PROPHAND") ?? Middle - Vector3.Right, right = Tip("BIP01 R PROPHAND") ?? Middle + Vector3.Right, middle = (left + right) * 0.5f;
        var shoulders = ((Tip("BIP01 L UPPERARM") ?? Middle) + (Tip("BIP01 R UPPERARM") ?? Middle)) * 0.5f;
        var aside = (right - left).Normalized();
        var ahead = (middle - shoulders).Slide(aside).Normalized();
        return GameSpace.ToGodot(new Transform3D(new Basis(aside, (-ahead).Cross(aside), -ahead), middle).Orthonormalized());
    }
}
