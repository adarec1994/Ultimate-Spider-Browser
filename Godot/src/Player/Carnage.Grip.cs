using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

public partial class Carnage
{
    private enum Hold { None, Casts, Hauls, Holds, Pounds, Hurls, Slams, Drains, Spits, Rests }

    private const float Closely = 5.4f, Farthest = 15f, HooksNear = 0.17f, HooksFar = 0.35f, Lifts = 1.35f, Out = 1.95f, Freed = 0.62f;
    private const float Rises = 0.13f, Lands = 0.267f, Again = 0.42f, Swings = 0.333f, FirstSlam = 1.2f, LastSlam = 2.38f, SlamEnds = 2.6f;
    private const float Sinks = 0.3f, Sips = 1f / 3f, Sip = 7f, Husk = 1f, Lungs = 0.17f;
    private const int MostPounds = 3;
    private const string Choices = "\"Q\" POUND     \"E\" SLAM     \"F\" THROW     \"G\" DEVOUR";
    private Hold _hold;
    private IPrey? _prey, _sought;
    private float _time, _haul, _held;
    private bool _acted, _far, _devours;
    private int _pounds, _bitten;
    private Transform3D _was;
    private RootPath? _choreography;

    public bool Gripping => _hold != Hold.None;
    public bool HoldsSomeone => _prey != null;
    public string Deeds => _hold.ToString();
    private bool Rooted => _hold is Hold.Casts or Hold.Hauls or Hold.Pounds or Hold.Hurls or Hold.Slams or Hold.Drains or Hold.Spits or Hold.Rests;

    protected override void PressGrab()
    {
        if (_hold == Hold.Holds) Hurl();
        else Casts();
    }

    public override void _Input(InputEvent input)
    {
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && !Led && Binds.Read(input) is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.LeftShoulder })
        {
            PressFeed();
            return;
        }
        base._Input(input);
    }

    private void PressFeed()
    {
        if (_hold == Hold.Holds) Devour();
        else if (_hold is Hold.Casts or Hold.Hauls) _devours = true;
    }

    public override void HoldFeed(bool held)
    {
        base.HoldFeed(held);
        if (held) PressFeed();
    }

    private static Vector3 Place(IPrey prey) => ((IMark)prey).Place;

    private bool Reaches(IPrey? prey) => prey is { Graspable: true } && Place(prey).DistanceTo(Middle) < Farthest && Ray(Middle, Place(prey) + Up * 0.2f, BoxWorld.Solid) == null;

    private void Casts()
    {
        if (Gripping || Heaving || _dive != Dive.None || Stricken || Down || !Allows("grab") || !IsOnFloor() || Wall != Vector3.Zero || Line != WebLine.None || City?.Life is not { } life || Prefers(Pushed)) return;
        var way = Pushed is var push && push != Vector3.Zero ? push.Normalized() : Level;
        var prey = life.Seek(Middle, way, false) is var (mark, zone) && zone <= CityLife.Targeted ? mark as IPrey : null;
        if (!Reaches(prey)) prey = life.Passer(Middle, way) is var (passer, near) && near <= CityLife.Targeted ? passer as IPrey : null;
        if (!Reaches(prey)) prey = null;
        Desist();
        (_hold, _time, _acted, _pounds, _sought, _devours) = (Hold.Casts, 0f, false, 0, prey, false);
        _far = prey != null && (Place(prey) - Middle).Slide(Up).Length() > Closely;
        Facing = prey != null ? Toward(Place(prey)) : way.Slide(Up).Normalized();
        PlayOnce(_far ? Yanks : Snares);
    }

    private Vector3 Toward(Vector3 place) => (place - Middle).Slide(Up) is var gap && gap.LengthSquared() > 0.01f ? gap.Normalized() : Level;

    private Transform3D HeldAt()
    {
        var ahead = Level;
        var side = ahead.Cross(Up);
        float reach = Out;
        var from = Middle + Up * 0.5f;
        if (Ray(from, from + ahead * (Out + 0.5f), BoxWorld.Solid) is { } wall) reach = MathF.Max(0.9f, from.DistanceTo(wall.Position) - 0.5f);
        var tall = (Up + ahead * (0.16f + 0.07f * MathF.Sin(2.3f * _clock)) + side * (0.08f * MathF.Sin(1.7f * _clock + 1f))).Normalized();
        return new Transform3D(Basis.LookingAt((-ahead).Slide(tall).Normalized(), tall), GlobalPosition + ahead * reach + Up * (RootOffset.Y + Lifts - 0.35f + 0.06f * MathF.Sin(3.1f * _clock)));
    }

    private void Grips(float dt)
    {
        if (_hold == Hold.None) return;
        if (Stricken || Down || Underwater || _prey is { } lost && (!lost.Active || !lost.Fed))
        {
            Drops();
            return;
        }
        _time += dt;
        if (_prey != null) _held += dt;
        switch (_hold)
        {
            case Hold.Casts: Reach(); break;
            case Hold.Hauls when _time >= _haul:
                (_hold, _time) = (Hold.Holds, 0f);
                if (_devours) Devour();
                else City?.Hud?.Say(Choices, 3f);
                break;
            case Hold.Holds:
                if (_prey is { Spurns: > 0f } live && _held > 0.6f)
                {
                    float cost = live.Spurns;
                    _prey = null;
                    live.Burst(HeldAt());
                    Drops();
                    Suffer(new Blow(cost, Harm.Directed, -Facing, "Electro_Eject"));
                }
                else if (!IsOnFloor() && Wall != Vector3.Zero) Drops();
                break;
            case Hold.Pounds: Pounding(); break;
            case Hold.Hurls: Hurling(); break;
            case Hold.Slams: Slamming(); break;
            case Hold.Drains: Draining(); break;
            case Hold.Spits: Spitting(); break;
            case Hold.Rests when _time >= Freed || ActionTime <= 0.05f:
                (_hold, ActionTime) = (Hold.None, 0f);
                break;
        }
    }

    private void Reach()
    {
        float hooks = _far ? HooksFar : HooksNear;
        if (!_acted && _sought is { } sought) Facing = Turn(Level, Toward(Place(sought)), Up, 1f / 60f, 16f, 0.9999f);
        if (!_acted && _time >= hooks)
        {
            _acted = true;
            if (Reaches(_sought) && _sought is { } found)
            {
                Seizes(City?.Life?.Grasp(found) ?? found);
                return;
            }
            _sought = null;
            var tip = Middle + Level * Closely;
            Strikes("CARNAGE_SNARE", 5f * CarnageData.Fiercer, "Wounded_Big_Mid", Middle, tip, 0.5f);
        }
        if (_acted && _prey == null && ActionTime <= 0.05f) Drops();
    }

    private void Seizes(IPrey caught)
    {
        (_prey, _sought, _held, _time) = (caught, null, 0f, 0f);
        _hold = Hold.Hauls;
        _was = new Transform3D(Basis.LookingAt(-Level, Up), Place(caught));
        _haul = 0.22f + 0.028f * Place(caught).DistanceTo(Middle);
        caught.Seize(caught.Real is Walker ? "runscream" : "feed_loop", _was);
        City?.Life?.Cry(caught, "thug_hit");
        if (caught.Real is Walker) City?.Life?.Jolt();
        Sounds?.Play("tent_long", 1f);
        Sounds?.Play("impact", 1f);
        Pads.Shake(0.4f, 0.6f, 0.15f);
    }

    private void Pound()
    {
        if (_hold != Hold.Holds || _prey == null) return;
        Turned();
        (_hold, _time, _acted, _was) = (Hold.Pounds, 0f, false, _prey.Held ?? HeldAt());
        ++_pounds;
        PlayOnce(Pounds);
    }

    private void Turned()
    {
        if (Pushed is var push && push != Vector3.Zero) Facing = push.Normalized();
    }

    private void Pounding()
    {
        if (!_acted && _time >= Lands)
        {
            _acted = true;
            var spot = Floor(GlobalPosition + Level * 2.1f);
            bool last = Bites((_pounds >= MostPounds ? 16f : 10f) * CarnageData.Fiercer) || _pounds >= MostPounds;
            ((VenomEffects)Web).Crush(this, spot);
            Strikes("CARNAGE_POUND", 10f * CarnageData.Fiercer, "Knock_Down_Blow", spot + Up * 0.4f, spot + Up * 0.8f, 2f);
            Sounds?.Play("vn_jumpland_big", 1f);
            Sounds?.Foley("ATTACK_IMPACT", "DEFAULT", 1f);
            Pads.Shake(0.5f, 0.9f, 0.2f);
            if (last) Frees(new Blow(4f * CarnageData.Fiercer, Harm.Directed, Level, "Knock_Down_Blow", ByHero: true), Level);
        }
        if (_prey == null)
        {
            if (_time >= Freed) (_hold, _time) = (Hold.Rests, 0f);
        }
        else if (_time >= Lands + Again + 0.2f) (_hold, _time, ActionTime) = (Hold.Holds, 0f, 0f);
    }

    private bool Bites(float harm)
    {
        if (_prey is not { } prey) return true;
        City?.Life?.Cry(prey, "thug_hit");
        City?.Life?.HitGround(GameSpace.ToGodot(Place(prey)));
        return !prey.Bite(harm);
    }

    private Vector3 Floor(Vector3 at) => Ray(at + Up * 1.2f, at + Vector3.Down * 3f, BoxWorld.Solid) is { } ground ? ground.Position : at with { Y = GlobalPosition.Y };

    private void Hurl()
    {
        if (_hold != Hold.Holds || _prey == null) return;
        (_hold, _time, _acted, _was) = (Hold.Hurls, 0f, false, _prey.Held ?? HeldAt());
        Facing = Aimed();
        PlayOnce(Hurls);
        City?.BeginPropAttack();
    }

    private Vector3 Aimed() => Pushed is var push && push != Vector3.Zero ? push.Normalized() : (-Camera.GlobalBasis.Z).Slide(Up) is var way && way.LengthSquared() > 0.001f ? way.Normalized() : Level;

    private void Hurling()
    {
        if (_acted || _time < Swings) return;
        _acted = true;
        var ahead = Level;
        var from = (_prey?.Held ?? HeldAt()).Origin;
        var foe = City?.Life?.Seek(Middle, ahead, false) is ({ Around: true } mark, <= CityLife.Targeted) ? mark.Place + Up * 0.3f : from + ahead * 16f + Up * 1.5f;
        var way = foe - from;
        float time = MathF.Max(0.15f, way.Length() / 22f);
        var speed = way / time + Up * (0.5f * 9.8f * time);
        Sounds?.Play("tent_long", 1f);
        Frees(new Blow(24f * CarnageData.Fiercer, Harm.Directed, speed, "Enter_Prop_Physics", ByHero: true) { Push = GameSpace.ToGodot(speed) }, ahead);
        (_hold, _time) = (Hold.Rests, 0f);
    }

    private void Slam()
    {
        if (_hold != Hold.Holds || _prey == null || _choreography == null) return;
        Turned();
        (_hold, _time, _acted, _was) = (Hold.Slams, 0f, false, _prey.Held ?? HeldAt());
        _stage = StageOf();
        _slammed = 0;
        PlayOnce(Slams);
        City?.BeginPropAttack();
    }

    private Transform3D _stage;
    private int _slammed;

    private Transform3D StageOf()
    {
        const float Apart = 4f, Stature = 0.833f;
        var ahead = Level;
        return GameSpace.ToGodot(new Transform3D(Basis.LookingAt(-ahead, Up), GlobalPosition + ahead * Apart + Up * Stature)).Orthonormalized();
    }

    private Transform3D Choreographed(float time)
    {
        var at = GameSpace.ToGodot(_stage * _choreography!.Frame(SlamFrom + time)).Orthonormalized();
        if (at.Origin.Y < GlobalPosition.Y + 0.25f) at.Origin.Y = GlobalPosition.Y + 0.25f;
        return at;
    }

    private void Slamming()
    {
        float now = SlamFrom + _time;
        int due = now >= LastSlam ? 2 : now >= FirstSlam ? 1 : 0;
        if (due > _slammed && _prey != null)
        {
            _slammed = due;
            var spot = Floor(Choreographed(_time).Origin);
            ((VenomEffects)Web).Crush(this, spot);
            Bites((due == 2 ? 26f : 14f) * CarnageData.Fiercer);
            Strikes("CARNAGE_SLAM", (due == 2 ? 20f : 14f) * CarnageData.Fiercer, "Enter_Prop_Physics", spot + Up * 0.4f, spot + Up * 0.9f, 3f);
            City?.Shake(spot, 1.5f, 3f, 20f);
            Sounds?.Play("vn_jumpland_big", 1f);
            Pads.Shake(0.7f, 1f, 0.25f);
            City?.Jolt();
            if (due == 2) Frees(new Blow(6f * CarnageData.Fiercer, Harm.Directed, -Level, "Knock_Down_Blow", ByHero: true), -Level);
        }
        else if (_prey != null && _time > 0.25f)
        {
            var at = Choreographed(_time).Origin;
            Strikes("CARNAGE_SLAM", 10f * CarnageData.Fiercer, "Knock_Down_Blow", at, at + Up * 0.2f, 0.9f, false);
        }
        if (now >= SlamEnds && _prey == null) (_hold, _time) = (Hold.Rests, 0f);
    }

    private void Devour()
    {
        if (_hold != Hold.Holds || _prey is not { Active: true, Fed: true } prey) return;
        Turned();
        (_hold, _time, _bitten, _devours, _was) = (Hold.Drains, 0f, 0, false, prey.Held ?? HeldAt());
        PlayOnce(Feasts);
        ActionTime = float.PositiveInfinity;
        Sounds?.Play("venom_feed_start", 1f);
        Sounds?.Say("taunt", "2", "1");
        City?.Life?.Cry(prey, "feed");
        if (prey.Real is Walker) prey.Seize("feed_loop", _was);
        Ate();
    }

    private void Draining()
    {
        if (_prey is not { } prey) return;
        if (_time >= Sinks + _bitten * Sips)
        {
            ++_bitten;
            float left = prey.Points, sip = MathF.Min(Sip, left - Husk);
            if (sip > 0f) prey.Bite(sip);
            Health.Add(Sip);
            Told?.Invoke("VENOM_RECENTLY_FED");
            Sounds?.Play("venom_feed_loop", 1f);
            City?.Life?.Cry(prey, "thug_hit");
            Pads.Shake(0.35f, 0.5f, 0.12f);
            if (WebHeld && left - sip > Husk + 0.01f) return;
            Spit();
        }
        else if (!WebHeld && _bitten > 0) Spit();
    }

    private void Spit()
    {
        (_hold, _time, _acted, _was) = (Hold.Spits, 0f, false, _prey?.Held ?? FeastAt());
        PlayOnce(Spits);
        Sounds?.Play("venom_feed_spit", 1f);
    }

    private void Spitting()
    {
        if (!_acted && _time >= Lungs)
        {
            _acted = true;
            Sounds?.Say("exert_long", "2", "1");
            var speed = Level * 9f + Up * 4f;
            Frees(new Blow(Sip, Harm.Directed, speed, "Enter_Prop_Physics", ByHero: true) { Push = GameSpace.ToGodot(speed) }, Level);
        }
        if (_time >= Freed) (_hold, _time) = (Hold.Rests, 0f);
    }

    private Transform3D FeastAt() => new(Basis.LookingAt(-Level, (Up - Level * (0.1f + 0.05f * MathF.Sin(9f * _clock))).Normalized()), GlobalPosition + Level * 1.05f + Up * (1.3f + 0.03f * MathF.Sin(13f * _clock)));

    private void Frees(in Blow blow, Vector3 way)
    {
        if (_prey is not { } prey) return;
        _prey = null;
        if (!prey.Active || !prey.Fed) return;
        var at = prey.Held ?? HeldAt();
        if (prey.Real is Walker)
        {
            prey.Fling(new Transform3D(Basis.LookingAt(way.Slide(Up).Normalized(), Up), at.Origin));
            City?.Life?.Cry(prey, "spat");
            return;
        }
        prey.Discard();
        if (prey.Active && !prey.Fed) ((IMark)prey).Struck(blow);
    }

    private void Carries(float dt)
    {
        if (_prey is not { } prey) return;
        if (!prey.Active || !prey.Fed)
        {
            Drops();
            return;
        }
        prey.Carry(_hold switch
        {
            Hold.Hauls => Hauled(Math.Clamp(_time / _haul, 0f, 1f)),
            Hold.Pounds => Pounded(),
            Hold.Hurls => Swung(Math.Clamp(_time / Swings, 0f, 1f)),
            Hold.Drains or Hold.Spits => _was.InterpolateWith(FeastAt(), Math.Clamp(_time / Sinks, _hold == Hold.Spits ? 1f : 0f, 1f)),
            Hold.Slams => _was.InterpolateWith(Choreographed(_time), Math.Clamp(_time / 0.22f, 0f, 1f)),
            _ => prey.Held is { } last ? last.InterpolateWith(HeldAt(), 1f - MathF.Exp(-16f * dt)) : HeldAt()
        });
    }

    private Transform3D Hauled(float share)
    {
        var goal = HeldAt();
        share = share * share * (3f - 2f * share);
        var at = _was.InterpolateWith(goal, share);
        at.Origin += Up * (0.14f * _was.Origin.DistanceTo(goal.Origin) * MathF.Sin(share * Mathf.Pi));
        return at;
    }

    private Transform3D Pounded()
    {
        var ahead = Level;
        var down = Floor(GlobalPosition + ahead * 2.1f) + Up * 0.3f;
        var low = new Transform3D(Basis.LookingAt(Up, ahead), down);
        if (_time < Rises)
        {
            float up = _time / Rises;
            return _was.InterpolateWith(new Transform3D(Basis.LookingAt(-ahead, (Up - ahead * 0.6f).Normalized()), GlobalPosition + ahead * 0.9f + Up * 3.3f), up * (2f - up));
        }
        if (_time < Lands)
        {
            float fall = (_time - Rises) / (Lands - Rises);
            return new Transform3D(Basis.LookingAt(-ahead, (Up - ahead * 0.6f).Normalized()), GlobalPosition + ahead * 0.9f + Up * 3.3f).InterpolateWith(low, fall * fall);
        }
        return low.InterpolateWith(HeldAt(), Math.Clamp((_time - Lands - 0.2f) / Again, 0f, 1f));
    }

    private Transform3D Swung(float share)
    {
        var ahead = Level;
        var side = ahead.Cross(Up);
        Vector3 a = _was.Origin, b = GlobalPosition + side * 2.2f + Up * 2.4f, c = GlobalPosition + side * 0.9f - ahead * 1.9f + Up * 2.7f, d = GlobalPosition + ahead * 1.6f + Up * 2.2f;
        share = share * share * (1.6f - 0.6f * share);
        float left = 1f - share;
        var at = left * left * left * a + 3f * left * left * share * b + 3f * left * share * share * c + share * share * share * d;
        var outward = (at - (GlobalPosition + Up * 1.4f)).Normalized();
        var front = MathF.Abs(outward.Dot(Up)) > 0.95f ? ahead : Up;
        return new Transform3D(Basis.LookingAt(front.Slide(outward).Normalized(), -outward), at);
    }

    private void Drops()
    {
        if (_prey is { Active: true, Fed: true } prey) prey.Discard();
        bool acts = _hold is not (Hold.None or Hold.Holds);
        (_prey, _sought, _hold) = (null, null, Hold.None);
        if (acts && Action.StartsWith("Carnage_", StringComparison.Ordinal) | Action == Slams) ActionTime = 0f;
    }

    private const float Above = 1.75f, Release = 0.55f, Hoists = 0.62f, Snatches = 0.4f, Flings = 0.2f, Tips = 0.3f;
    private Vector3 _reach;

    private protected override Transform3D Grasps()
    {
        if (Heaved is not var (load, state, time, mark, at)) return base.Grasps();
        var shoulder = at.Origin + Up * 0.35f;
        bool grips = state.StartsWith("Prep", StringComparison.Ordinal);
        if (grips) _reach = at.Basis.Inverse() * (load.Middle - shoulder);
        float rises = grips ? 0f : Math.Clamp(time / (mark > 1f ? Hoists : Snatches), 0f, 1f), flies = grips ? 0f : Math.Clamp((time - mark + Flings) / Flings, 0f, 1f);
        rises = rises * rises * (3f - 2f * rises);
        float from = MathF.Atan2(_reach.Y, _reach.Z), angle = Mathf.Lerp(Mathf.Lerp(from, Above, rises), Release, flies * flies);
        float far = Mathf.Lerp(new Vector2(_reach.Y, _reach.Z).Length(), load.Half.Y + 1.35f, rises);
        var middle = new Vector3(_reach.X * (1f - rises), MathF.Sin(angle) * far, MathF.Cos(angle) * far);
        return new Transform3D(at.Basis * new Basis(Vector3.Right, (from - angle) * Tips), shoulder + at.Basis * middle);
    }
}
