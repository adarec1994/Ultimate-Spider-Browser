using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

public partial class Octopus
{
    private const float Patience = 8f, Weight = 2f;
    private IPrey? _prey, _sought;
    private ILoad? _load, _wanted;
    private Transform3D _was, _carried;
    private float _held, _flung = 1f;
    private int _smashed;

    public bool Holding => _prey != null || _load != null;
    public bool HoldsCar => _load != null;

    private static Vector3 Place(IPrey prey) => ((IMark)prey).Place;
    private static Vector3 Of(Vector3 at) => GameSpace.ToGodot(at);

    private void Snatches()
    {
        if (Occupied || Holding || City?.Life is not { } life) return;
        if (_deed == Deed.Laser) Ends();
        float tall = _tall ? Lofty : 0f;
        var way = Gaze.Slide(Up).Normalized() is var look && !look.IsZeroApprox() ? look : Onward;
        bool Fits(IPrey? prey) => prey is { Graspable: true } && Place(prey).DistanceTo(Middle) < GrabFar + tall && Ray(Middle + Up * 0.6f, Place(prey) + Up * 0.3f, BoxWorld.Solid) == null;
        var person = life.InSight(Middle + Up * 0.4f, Gaze, GrabFar + tall, null) as IPrey;
        if (!Fits(person)) person = life.Seek(Middle, way, false) is var (mark, zone) && zone <= CityLife.Targeted ? mark as IPrey : null;
        if (!Fits(person)) person = life.Passer(Middle, way) is var (passer, near) && near <= CityLife.Targeted ? passer as IPrey : null;
        if (!Fits(person)) person = null;
        var car = life.Liftable(Middle, way, CarFar + tall);
        if (person != null && car != null && Of(car.Middle).DistanceTo(Middle) + 2f < Place(person).DistanceTo(Middle)) person = null;
        (_sought, _wanted, _smashed) = (person, person == null ? car : null, 0);
        Begins(Deed.Grab, "reach");
        if (_sought is { } him) Squares(Place(him) - Middle);
        else if (_wanted is { } it) Squares(Of(it.Middle) - Middle);
        else Squares(way);
        Sounds?.Play("ock_arm", 1f, 2);
        Sounds?.Play("ock_rush", 0.7f, 1);
        Sounds?.Play("ock_reaches", 0.8f, 1);
    }

    private Transform3D HeldAt()
    {
        var ahead = Onward;
        float sway = 0.06f * MathF.Sin(2.6f * _clock);
        if (_load is { } load)
        {
            var spot = Middle + Up * (3.1f + load.Half.Y + sway) + ahead * (_tall ? 3f : 1.2f);
            return new Transform3D(Basis.LookingAt(ahead.Cross(Up), Up), spot);
        }
        return new Transform3D(Basis.LookingAt(-ahead, (Up + ahead * 0.15f).Normalized()), Middle + ahead * 2.9f + Up * (1.15f + sway));
    }

    private void Grabbing(float dt)
    {
        _held += dt;
        if (Holding && !Alive())
        {
            Frees();
            Ends();
            return;
        }
        switch (_part)
        {
            case "reach":
                if (_sought is { } him && !_struck) Facing = Turn(Onward, (Place(him) - Middle).Slide(Up) is var gap && gap.LengthSquared() > 0.01f ? gap.Normalized() : Onward, Up, dt, 16f, 0.9999f);
                if (!_struck && _partTime >= Hits(0)) Clasps();
                if (!PartDone) return;
                if (Holding) Shifts("holds");
                else Ends();
                break;
            case "holds":
                if (_held > Patience) Hurls();
                break;
            case "throws":
                if (!_struck && _partTime >= 0.24f) Lets();
                if (PartDone || _struck && _partTime > 0.45f && Moved) Ends();
                break;
            case "pounds":
                if (!_struck && _partTime >= 0.3f) Crushes();
                if (_partTime < 0.62f) return;
                if (Holding) Shifts("holds");
                else if (PartDone || Moved) Ends();
                break;
        }
    }

    private bool Alive() => _prey is { } prey ? prey.Active && prey.Fed : _load is { Usable: true };

    private void Clasps()
    {
        _struck = true;
        _held = 0f;
        if (_sought is { Graspable: true } found && Place(found).DistanceTo(Middle) < GrabFar + 3f + (_tall ? Lofty : 0f))
        {
            _was = new Transform3D(Basis.LookingAt(-Onward, Up), Place(found));
            _prey = City?.Life?.Grasp(found) ?? found;
            _prey.Seize(_prey.Real is Walker ? "runscream" : "feed_loop", _was);
            City?.Life?.Cry(_prey, "thug_hit");
            if (_prey.Real is Walker) City?.Life?.Jolt();
            Shines(One("hit", 2), _was.Origin, 0.35f);
        }
        else if (_wanted is { Usable: true } car)
        {
            _load = car;
            _was = GameSpace.ToGodot(car.Pose);
            car.Claim();
            City?.Life?.Heaves(car, false);
            City?.Life?.ReportDanger(Of(car.Middle));
            Shines("sparks", Of(car.Middle), 0.6f);
            Sounds?.Play("ock_iron", 1f, 1);
        }
        else
        {
            var at = Claw(UpperRight);
            Cuts(at, 1.6f, 8f, "Wounded_Big_Front", 4f, "OCTOPUS_SNATCH");
        }
        _carried = _was;
        (_sought, _wanted) = (null, null);
        Sounds?.Play("ock_hit", 0.9f, 2);
        Pads.Shake(0.4f, 0.6f, 0.15f);
    }

    private void Hurls()
    {
        Points(60f);
        Squares(_way);
        Shifts("throws");
        _struck = false;
        Sounds?.Play("ock_arm", 1f, 2);
        Sounds?.Play("ock_strong", 1f, 1);
        City?.BeginPropAttack();
    }

    private void Smashes()
    {
        Shifts("pounds");
        _struck = false;
        _was = _carried;
        ++_smashed;
        Sounds?.Play("ock_arm", 1f, 2);
    }

    private void Lets()
    {
        _struck = true;
        _flung = 0f;
        var from = _carried.Origin;
        var goal = _mark is { Around: true } mark ? mark.Place + Up * 0.3f : Ray(Camera.GlobalPosition + Gaze * 6f, Camera.GlobalPosition + Gaze * 70f) is { } seen ? seen.Position : from + Gaze * 45f + Up * 2f;
        var way = goal - from;
        if (_load is { } load)
        {
            float far = way.Length(), time = MathF.Max(0.2f, far / Mathf.Lerp(18f, 36f, Math.Clamp((far - 8f) / 20f, 0f, 1f)));
            var speed = way / time + Up * (0.5f * 9.8f * Weight * time);
            _load = null;
            load.Throw(GameSpace.ToGodot(speed), new Vector3(GD.Randf() - 0.5f, GD.Randf() - 0.5f, GD.Randf() - 0.5f) * 2f, Weight, null);
            City?.Life?.Heaves(load, true);
        }
        else if (_prey != null)
        {
            float time = MathF.Max(0.15f, way.Length() / 26f);
            var speed = way / time + Up * (0.5f * 9.8f * time);
            Parts(new Blow(26f, Harm.Directed, speed, "Enter_Prop_Physics", ByHero: true) { Push = GameSpace.ToGodot(speed) }, Onward);
        }
        Sounds?.Play("ock_swing", 1f, 2);
        Pads.Shake(0.6f, 0.7f, 0.2f);
    }

    private void Crushes()
    {
        _struck = true;
        var spot = Floor_(Middle + Onward * 3f);
        bool over = _prey is not { } prey || !prey.Bite(18f) || _smashed >= 3;
        if (_prey is { } hurt) City?.Life?.Cry(hurt, "thug_hit");
        Stomps_(spot, 2.6f, 12f, _smashed >= 3);
        if (over) Parts(new Blow(6f, Harm.Directed, Onward * 4f, "Knock_Down_Blow", ByHero: true), Onward);
    }

    private void Parts(in Blow blow, Vector3 way)
    {
        if (_prey is not { } prey) return;
        _prey = null;
        if (!prey.Active || !prey.Fed) return;
        var at = prey.Held ?? _carried;
        if (prey.Real is Walker)
        {
            prey.Fling(new Transform3D(Basis.LookingAt(way.Slide(Up).Normalized(), Up), at.Origin));
            City?.Life?.Cry(prey, "spat");
            return;
        }
        prey.Discard();
        if (prey.Active && !prey.Fed) ((IMark)prey).Struck(blow);
    }

    private void Frees()
    {
        if (_prey is { Active: true, Fed: true } prey) prey.Discard();
        if (_load is { Usable: true } load) load.Drop();
        (_prey, _load, _sought, _wanted) = (null, null, null, null);
    }

    private void Holds(float dt)
    {
        _flung += dt;
        if (Afar != null)
        {
            if ((_farHolds -= dt) > 0f) Reaches(UpperRight, _farHeld, _farHeld - Middle, 1f, 0.7f);
            return;
        }
        if (_deed == Deed.Laser) Braces_();
        if (_deed == Deed.Grab && _part == "reach" && !_struck)
        {
            var goal = _sought is { } him ? Place(him) : _wanted is { } car ? Of(car.Middle) + Up * car.Half.Y * 0.6f : Middle + Onward * 9f;
            float share = Math.Clamp(_partTime / MathF.Max(0.05f, Hits(0)), 0f, 1f);
            var at = (Middle + Onward * 1.5f + Up * 1.4f).Lerp(goal, share * share);
            Reaches(UpperRight, at, goal - Middle, 1f, 0.2f);
            if (_wanted is { } wide) Reaches(UpperLeft, at - Onward.Cross(Up) * MathF.Min(1.6f, wide.Half.X), goal - Middle, 1f, 0.2f);
            return;
        }
        if (!Holding) return;
        var (old, side) = (_carried, Onward.Cross(Up));
        var want = HeldAt();
        if (_part == "pounds" && _prey != null)
        {
            var low = new Transform3D(Basis.LookingAt(Up, Onward), Floor_(Middle + Onward * 3f) + Up * 0.3f);
            var high = new Transform3D(want.Basis, Middle + Onward * 1.6f + Up * 3.8f);
            want = _partTime < 0.16f ? _was.InterpolateWith(high, Eased(_partTime / 0.16f)) : _partTime < 0.3f ? high.InterpolateWith(low, (_partTime - 0.16f) / 0.14f) : low.InterpolateWith(want, Eased((_partTime - 0.36f) / 0.26f));
            _carried = want;
        }
        else if (_part == "throws" && !_struck)
        {
            float back = MathF.Sin(Math.Clamp(_partTime / 0.24f, 0f, 1f) * MathF.PI * 0.75f);
            want.Origin += (Up * 0.8f - Onward * 1.9f) * back;
            _carried = _carried.InterpolateWith(want, 1f - MathF.Exp(-20f * dt));
        }
        else _carried = _carried.Orthonormalized().InterpolateWith(want, 1f - MathF.Exp(-(_load != null ? 6f : 11f) * dt));
        if (_load is { } load)
        {
            if (!load.Usable)
            {
                Frees();
                return;
            }
            load.Carry(GameSpace.ToGodot(_carried));
            var middle = Of(load.Middle);
            float across = MathF.Min(1.5f, MathF.Max(load.Half.X, load.Half.Z) * 0.6f);
            Reaches(UpperRight, middle + side * across - Up * load.Half.Y * 0.5f, Up * 0.6f - side * 0.5f + Onward * 0.2f, 1f, 0.55f);
            Reaches(UpperLeft, middle - side * across - Up * load.Half.Y * 0.5f, Up * 0.6f + side * 0.5f + Onward * 0.2f, 1f, 0.55f);
        }
        else if (_prey is { } prey)
        {
            prey.Carry(_carried);
            Reaches(UpperRight, _carried.Origin + Onward * 0.1f, _carried.Origin - (Middle + Up * 1.5f - Onward * 0.5f), 1f, 0.8f);
        }
        if (Engine.GetPhysicsFrames() % 6 == 0) Tell(TellsHolds, _carried.Origin);
    }

    private void Braces_()
    {
        var side = Onward.Cross(Up);
        Vector3 right = Middle + side * 1.3f + Up * 1.25f + Onward * 1.1f, left = Middle - side * 1.3f + Up * 1.25f + Onward * 1.1f;
        Reaches(UpperRight, right, _goal - right, 1f, 0.15f);
        Reaches(UpperLeft, left, _goal - left, 1f, 0.15f);
    }
}
