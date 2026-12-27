using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

public partial class Wolverine
{
    private enum Hold { None, Reaches, Holds, Slams, Knees, Whirls, Hurls }

    private const float Stretch = 4.6f, Closely = 2.6f, Nearby = 1.35f, Snatches = 0.2f, Steady = 0.25f, Slammed = 1.05f, Kneed = 0.4f, Whirling = 0.42f, Lets = 0.4f, Short = 0.6f;
    private const string Choices = "\"Q\" SLAM     \"E\" KNEE     \"F\" THROW";
    private Hold _hold;
    private IPrey? _prey, _sought;
    private float _time, _held;
    private bool _acted;
    private Transform3D _was;
    private Vector3 _aim;

    public bool Gripping => _hold != Hold.None;
    public bool HoldsSomeone => _prey != null;
    public string Deeds => _hold.ToString();
    private bool Rooted => _hold != Hold.None;

    private static Vector3 Place(IPrey prey) => ((IMark)prey).Place;
    private Vector3 Toward(Vector3 place) => (place - Middle).Slide(Up) is var gap && gap.LengthSquared() > 0.01f ? gap.Normalized() : Onward;
    private float Apart(IPrey prey) => (Place(prey) - Middle).Slide(Up).Length();

    private IPrey? Within(float reach, Vector3 way)
    {
        if (City?.Life is not { } life) return null;
        bool Fits(IPrey? prey) => prey is { Graspable: true } && Apart(prey) < reach && MathF.Abs(Place(prey).Y - Middle.Y) < 1.6f && Toward(Place(prey)).Dot(way) > 0.2f && Ray(Middle, Place(prey) + Up * 0.2f, BoxWorld.Solid) == null;
        var prey = life.Seek(Middle, way, false) is var (mark, zone) && zone <= CityLife.Targeted ? mark as IPrey : null;
        return Fits(prey) ? prey : null;
    }

    private void Reaches()
    {
        if (Gripping || _dive != Dive.None || Stricken || Down || !Allows("grab") || !IsOnFloor() || Wall != Vector3.Zero) return;
        var way = Pushed is var push && push != Vector3.Zero ? push.Normalized() : Onward;
        var prey = Within(Stretch, way) ?? (push == Vector3.Zero ? Within(Stretch, Gaze) : null);
        Desist();
        (_hold, _time, _acted, _sought, _guarding, _fast) = (Hold.Reaches, 0f, false, prey, false, false);
        Facing = prey != null ? Toward(Place(prey)) : way;
        PlayOnce(WolverineData.Grabbing);
        Sounds?.Say("exert_a", "1", "0");
    }

    private Vector3 Closes(float dt)
    {
        if (_acted || _sought is not { Graspable: true } prey) return Vector3.Zero;
        float left = Apart(prey) - Nearby;
        return left <= 0f ? Vector3.Zero : Toward(Place(prey)) * MathF.Min(20f, left / MathF.Max(dt, Snatches - _time));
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
                    (_hold, _time) = (Hold.Holds, 0f);
                    PlayOnce(WolverineData.Holding);
                    ActionTime = float.PositiveInfinity;
                    City?.Hud?.Say(Choices, 3f);
                }
                else if (_acted && _prey == null && (ActionTime <= 0.02f || _time > 0.3f && Pushed != Vector3.Zero)) LetsGo();
                break;
            case Hold.Holds:
                if (Pushed is var push && push != Vector3.Zero) Facing = Turn(Onward, push.Normalized(), Up, dt, 5f, 0.9999f);
                if (_prey is not { Spurns: > 0f } live || _held <= 0.6f) break;
                float cost = live.Spurns;
                _prey = null;
                live.Burst(HeldAt());
                LetsGo();
                Suffer(new Blow(cost, Harm.Directed, -Facing, "Electro_Eject"));
                break;
            case Hold.Slams when !_acted && _time >= Slammed:
                _acted = true;
                var spot = Floor(GlobalPosition - Onward * 1.6f);
                Bites(30f);
                Strikes("WOLVERINE_SLAM", 10f * Wrath, "Knock_Down_Blow", spot + Up * 0.4f, spot + Up * 0.8f, 1.8f);
                ((VenomEffects)Web).Crush(this, spot, false);
                Sounds?.Play("bodyfall", 1f);
                Pads.Shake(0.6f, 1f, 0.2f);
                Frees(-Onward * 1.5f + Up * 2f, 4f);
                break;
            case Hold.Knees when !_acted && _time >= Kneed:
                _acted = true;
                Bites(16f);
                Sounds?.Play("impact", 1f);
                Pads.Shake(0.5f, 0.8f, 0.15f);
                Frees(Onward * 2f + Up * 9.5f, 6f);
                break;
            case Hold.Whirls:
                Facing = Facing.Slide(Up).Normalized().Rotated(Up, (Mathf.Tau - Short) / Whirling * dt).Normalized();
                if (_time < Whirling) break;
                Facing = _aim.Rotated(Up, -Short);
                (_hold, _time, _acted) = (Hold.Hurls, 0f, false);
                PlayOnce(WolverineData.Hurling);
                Sounds?.Say("exert_big", "1", "0");
                break;
            case Hold.Hurls when !_acted && _time >= Lets:
                _acted = true;
                var goal = City?.Life?.Seek(Middle, _aim, false) is ({ Around: true } mark, <= CityLife.Targeted) && mark != _prey as IMark ? mark.Place + Up * 0.2f : Middle + _aim * 16f + Up * 0.5f;
                var way = goal - (_prey is { } thrown ? Place(thrown) : Middle);
                float time = MathF.Max(0.15f, way.Length() / 19f);
                Frees(way / time + Up * (0.5f * 9.8f * time), 14f);
                Sounds?.Play("slash_l", 1f);
                Pads.Shake(0.4f, 0.7f, 0.15f);
                break;
        }
        if (_hold is Hold.Slams or Hold.Knees or Hold.Hurls && _acted && (ActionTime <= 0.05f || _time > 0.3f + (_hold == Hold.Slams ? Slammed : _hold == Hold.Knees ? 0.75f : Lets) && Pushed != Vector3.Zero)) LetsGo();
    }

    private void Snatch()
    {
        _acted = true;
        if (_sought is { Graspable: true } found && Apart(found) < Closely)
        {
            var caught = City?.Life?.Grasp(found) ?? found;
            (_prey, _sought, _held) = (caught, null, 0f);
            _was = new Transform3D(Basis.LookingAt(-Onward, Up), Place(caught));
            caught.Seize(caught.Real is Walker ? "runscream" : "feed_loop", _was);
            City?.Life?.Cry(caught, "thug_hit");
            Sounds?.Play("impact", 1f);
            Pads.Shake(0.3f, 0.5f, 0.12f);
            return;
        }
        _sought = null;
    }

    private bool Acts(Hold hold, string state)
    {
        if (_hold != Hold.Holds || _prey == null) return false;
        if (Pushed is var push && push != Vector3.Zero) Facing = push.Normalized();
        (_hold, _time, _acted, _was) = (hold, 0f, false, _prey.Held ?? HeldAt());
        if (state != "") PlayOnce(state);
        City?.BeginPropAttack();
        return true;
    }

    private void Slam()
    {
        if (Acts(Hold.Slams, WolverineData.Slamming)) Sounds?.Say("exert_big", "1", "0");
    }

    private void Knees()
    {
        if (Acts(Hold.Knees, WolverineData.Kneeing)) Sounds?.Say("exert_b", "1", "0");
    }

    private void Hurls()
    {
        var way = Pushed is var push && push != Vector3.Zero ? push.Normalized() : Gaze;
        if (Acts(Hold.Whirls, "")) _aim = way.Slide(Up).Normalized();
        if (_hold == Hold.Whirls) Facing = _aim;
    }

    private void Bites(float harm)
    {
        if (_prey is not { } prey) return;
        City?.Life?.Cry(prey, "thug_hit");
        City?.Life?.HitGround(GameSpace.ToGodot(Place(prey)));
        prey.Bite(harm * Wrath);
    }

    private void Frees(Vector3 speed, float harm)
    {
        if (_prey is not { } prey) return;
        _prey = null;
        if (!prey.Active || !prey.Fed) return;
        var at = prey.Held ?? HeldAt();
        if (prey.Real is Walker)
        {
            var flat = speed.Slide(Up);
            prey.Fling(new Transform3D(Basis.LookingAt(flat.IsZeroApprox() ? Onward : flat.Normalized(), Up), at.Origin));
            City?.Life?.Cry(prey, "spat");
            return;
        }
        prey.Discard();
        if (prey.Active && !prey.Fed) ((IMark)prey).Struck(new Blow(harm * Wrath, Harm.Directed, speed, "Enter_Prop_Physics", ByHero: true) { Count = Combat.Blow.Next(), Push = GameSpace.ToGodot(speed) });
    }

    private Vector3 Floor(Vector3 at) => Ray(at + Up * 1.5f, at + Vector3.Down * 3f) is { } ground ? ground.Position : at;

    private Vector3 Palms => ((Tip("BIP01 L HAND") ?? Middle) + (Tip("BIP01 R HAND") ?? Middle)) * 0.5f;

    private Transform3D HeldAt()
    {
        var palms = Palms;
        var ahead = Toward(palms);
        if ((palms - Middle).Slide(Up).Length() < 0.35f) ahead = Onward;
        var hips = palms + ahead * 0.16f - Up * 0.38f;
        hips.Y = MathF.Max(hips.Y, GlobalPosition.Y + 0.95f);
        return new Transform3D(Basis.LookingAt(-ahead, Up), hips);
    }

    private static readonly (float Time, float Ahead, float High, float Tilt)[] Tossed =
        [(0f, 1.25f, 1.12f, 0f), (0.35f, 1.2f, 1.16f, 0f), (0.62f, 1.05f, 1.35f, 25f), (0.82f, 0.55f, 1.85f, 75f), (0.95f, -0.45f, 1.95f, 150f), (1.05f, -1.75f, 0.32f, 262f), (9f, -1.75f, 0.32f, 262f)];

    private Transform3D OverShoulder()
    {
        int i = 0;
        while (i < Tossed.Length - 2 && _time >= Tossed[i + 1].Time) ++i;
        var (from, to) = (Tossed[i], Tossed[i + 1]);
        float share = Math.Clamp((_time - from.Time) / (to.Time - from.Time), 0f, 1f), tilt = Mathf.DegToRad(Mathf.Lerp(from.Tilt, to.Tilt, share));
        var side = Onward.Cross(Up);
        var basis = Basis.LookingAt(-Onward, Up).Rotated(side, tilt);
        return new Transform3D(basis, GlobalPosition + Onward * Mathf.Lerp(from.Ahead, to.Ahead, share) + Up * Mathf.Lerp(from.High, to.High, share));
    }

    private void Carries(float dt)
    {
        if (_prey is not { } prey) return;
        if (!prey.Active || !prey.Fed)
        {
            LetsGo();
            return;
        }
        var at = _hold == Hold.Slams ? OverShoulder() : HeldAt();
        if (_hold == Hold.Knees) at.Origin = new Vector3(at.Origin.X, GlobalPosition.Y + 1.02f, at.Origin.Z);
        float eases = _hold is Hold.Slams or Hold.Knees ? _time : _held;
        prey.Carry(eases < 0.18f ? _was.InterpolateWith(at, eases / 0.18f) : at);
    }

    private void LetsGo()
    {
        if (_prey is { Active: true, Fed: true } prey) prey.Discard();
        bool acts = Rooted;
        (_prey, _sought, _hold) = (null, null, Hold.None);
        if (acts) ActionTime = 0f;
    }
}
