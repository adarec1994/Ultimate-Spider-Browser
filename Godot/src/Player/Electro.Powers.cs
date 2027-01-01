using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Electro
{
    private enum Act { None, Bolts, Lunges, Jolts, Gathers, Bursts, Vanishes, Appears, DrainsIn, Drains, DrainsOut, Changes, Dodges }

    private const float Sighted = 75f, CarSight = 50f, BoltFar = 90f, BoltWide = 1.7f, Untouched = 0.6f, Pressed = 0.26f, Wilder = 1.2f;
    private const float JoltRange = 17f, JoltSpeed = 42f, Beside = 1.15f, JoltOften = 0.16f, JoltLasts = 2.2f, JoltHarm = 4f, Leaps = 8f;
    private const float Fullest = 1.5f, Ready = 0.4f, BurstWide = 13f, Jumps = 38f, Recovers = 1.6f, DrainFar = 24f, Drinks = 14f, Sips = 4f, DrainOften = 0.4f;
    private const string RightHand = "BIP01 R HAND", LeftHand = "BIP01 L HAND";

    private readonly List<(Vector3 Place, float Radius)> _threats = [];
    private readonly GameEffect?[] _glows = new GameEffect?[2];
    private GameEffect? _cloud, _trail, _feeds;
    private (int Left, int Right) _palms = (-1, -1);
    private Act _act;
    private string _pose = "";
    private bool _bare, _left, _struck, _again, _ends, _shed;
    private float _since, _bursting = -1f, _feeding = -1f, _charge, _tick, _ready, _refire, _cheers;
    private IMark? _mark, _prey, _source;
    private Vector3 _way = Vector3.Forward, _goal;

    internal (Mesh Mesh, Skin? Skin, Material? Paint)[] Shapes { get; set; } = [];
    public string Acting => _act.ToString();
    public bool Bare => _bare;
    public int Bolts { get; private set; }
    public int Teleports { get; private set; }
    private bool Firing => _act == Act.Bolts;
    private bool Busy => _act is not (Act.None or Act.Bolts);
    private float Inclined => _act is Act.Bolts or Act.Jolts or Act.Lunges or Act.Drains ? Math.Clamp(MathF.Asin(Math.Clamp(_way.Y, -1f, 1f)), -0.9f, 0.8f) * 0.8f : 0f;
    private string? Pose() => _act == Act.None ? null : _pose;
    private float Lasts => Motion.Duration(_pose);
    private float Wild => _bare ? Wilder : 1f;

    private (Mesh Mesh, Skin? Skin, Material? Paint)? _suited;
    private bool _plain;

    internal override void Clothe(GameAssets assets, HeroCostume suit)
    {
        if (Shapes.Length < 2) return;
        _suited ??= Shapes[0];
        _plain = suit == HeroCostume.Electro[1];
        Shapes[0] = _plain ? Shapes[1] : _suited.Value;
        var part = GetNode<MeshInstance3D>("Visual/Skeleton3D/Geometry");
        (part.Mesh, part.Skin, part.MaterialOverride) = Shapes[_bare ? 1 : 0];
        if (Afar == null && City is { Hud: { } hud } city && city.ActiveHero == this) hud.Changes(this);
    }

    public bool Plain => _plain;

    internal void Equip(Skeleton3D rig, ElectroEffects effects)
    {
        Effects = effects;
        _palms = (Joint(rig, LeftHand), Joint(rig, RightHand));
    }

    private static int Joint(Skeleton3D rig, string name) => rig.FindBone(ClipSignal.BoneName(name)) is >= 0 and var bone ? bone : rig.FindBone(name.ToLowerInvariant());

    private Vector3 Hand(bool left) => (left ? _palms.Left : _palms.Right) is >= 0 and var bone ? (Rig.GlobalTransform * Rig.GetBoneGlobalPose(bone)).Origin : Middle + Onward * 0.6f;

    private void Wears(bool bare)
    {
        if (_bare == bare && _shed == bare || Shapes.Length < 2) return;
        _bare = _shed = bare;
        var part = Rig.GetNode<MeshInstance3D>("Geometry");
        (part.Mesh, part.Skin, part.MaterialOverride) = Shapes[bare ? 1 : 0];
        Clouds(false);
        Glow(false);
        Tell(bare ? TellsBare : TellsSuited, Middle);
        if (Afar == null && City is { Hud: { } hud } city && city.ActiveHero == this) hud.Changes(this);
    }

    private void Enters(Act act, string pose)
    {
        (_act, _pose, _since, _struck, _again, _ends) = (act, pose, 0f, false, false, false);
        if (Motion.Selected == pose) Motion.Restart(pose);
    }

    private void Leaves()
    {
        if (_act == Act.Vanishes) Visual.Visible = true;
        (_act, _pose, _bursting, _feeding, _mark, _prey, _source) = (Act.None, "", -1f, -1f, null, null, null);
        Glow(false);
        if (_feeds != null) Tell(TellsFull, Middle);
        Starves();
    }

    private IMark? Aimed(float reach) => City?.Life?.InSight(Middle + Up * 0.4f, Gaze, reach, _mark) ?? City?.Life?.Vehicle(Middle + Up * 0.4f, Gaze, MathF.Min(reach, CarSight));

    private void Points(float reach)
    {
        _mark = Aimed(reach);
        var way = _mark is { } mark ? mark.Place - Middle : Gaze;
        if (!way.IsZeroApprox()) _way = way.Normalized();
    }

    private void Squares()
    {
        if (_way.Slide(Up) is var level && level.LengthSquared() > 1e-3f) Facing = level.Normalized();
    }

    private bool Dodge(Vector3 direction)
    {
        _threats.Clear();
        City?.Life?.Threats(Middle, 9f, _threats);
        if (Busy || _threats.Count == 0) return false;
        var gap = (_threats.MinBy(t => t.Place.DistanceSquaredTo(Middle)).Place - Middle).Slide(Up);
        if (gap.IsZeroApprox()) return false;
        float side = gap.Normalized().Cross(Up).Dot(direction.Normalized());
        if (MathF.Abs(side) < 0.5f) return false;
        Facing = gap.Normalized();
        Enters(Act.Dodges, side > 0f ? ElectroData.DodgesRight : ElectroData.DodgesLeft);
        Sounds?.Play("electro_movement", 0.9f, 2);
        return true;
    }

    protected override void PressAttack(string button)
    {
        if (button == "Kick")
        {
            if (!Busy) _bursting = 0f;
            return;
        }
        if (_act is Act.Lunges or Act.Jolts) _again = true;
        if (Busy) return;
        _prey = Aimed(JoltRange) ?? (City?.Life?.Seek(Middle, Onward, false) is var (mark, zone) && zone <= Traffic.CityLife.Targeted ? mark : null);
        if (_prey != null && _prey.Place.DistanceTo(Middle) > JoltRange) _prey = null;
        _way = _prey is { } prey && (prey.Place - Middle) is var way && !way.IsZeroApprox() ? way.Normalized() : Onward;
        Enters(Act.Lunges, ElectroData.Lunges);
        Glow(true);
        Sounds?.Play("electro_movement", 0.9f, 2);
        Cheers("exert_attack", 0.5f);
    }

    private void Cheers(string group, float often)
    {
        if (_cheers > 0f || GD.Randf() > often) return;
        _cheers = 5f;
        Sounds?.Say(group, "2", "1");
    }

    public override void _Input(InputEvent input)
    {
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && !Led && Binds.Read(input) is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            HoldFeed(input.IsPressed());
            return;
        }
        base._Input(input);
    }

    public void HoldFeed(bool held)
    {
        if (held)
        {
            if (!Busy && !Stricken && !Down) _feeding = 0f;
            return;
        }
        if (_feeding is >= 0f and < Pressed && !Busy)
        {
            Enters(Act.Changes, ElectroData.Changes);
            Glow(true);
            Sounds?.Play("zap_spidey_charge", 0.9f, 1);
        }
        _feeding = -1f;
    }

    private bool KickHeld => !Deaf && (Binds.Down(Key.E) || Binds.Down(Key.Alt) || Binds.Down(JoyButton.Y));
    private bool PunchHeld => !Deaf && (Binds.Down(Key.Q) || Binds.Down(Key.Ctrl) || Binds.Down(JoyButton.X));
    private bool FeedHeld => !Deaf && (Binds.Down(Key.G) || Binds.Down(JoyButton.LeftShoulder));

    private void ActStep(float dt)
    {
        _since += dt;
        _ready -= dt;
        _refire -= dt;
        _cheers -= dt;
        if ((Stricken || Down || Underwater) && _act != Act.None) Leaves();
    }

    private void Powers(bool both, float dt)
    {
        if (_bursting >= 0f && !Busy)
        {
            _bursting = -1f;
            _charge = 0f;
            Enters(Act.Gathers, ElectroData.Gathers);
            Glow(true);
            Sounds?.Play("bubble_charge", 0.9f, 1);
        }
        if (_feeding >= 0f && !Busy && (_feeding += dt) > Pressed) Feeds();
        if (both && _ready <= 0f && !Busy) Vanishes();
        else if (Controls.Shot != 0 && !Busy && !both && (_act != Act.Bolts || _refire <= 0f)) Bolt();
    }

    private void Bolt()
    {
        Points(Sighted);
        _left = !_left;
        Enters(Act.Bolts, _bare ? _left ? ElectroData.RapidLeft : ElectroData.RapidRight : _left ? ElectroData.BoltLeft : ElectroData.BoltRight);
        _refire = _bare ? 0.2f : 0.36f;
    }

    private void Fires()
    {
        Bolts++;
        var from = Hand(_left);
        if (_mark is not { Around: true }) _mark = Aimed(Sighted);
        var goal = _mark is { Around: true } mark ? mark.Place + Up * 0.15f : Sighting(from) ?? from + Gaze * BoltFar;
        var way = (goal - from).Normalized();
        var at = Meets(from, from + way * MathF.Min(BoltFar, from.DistanceTo(goal) + 1.5f), 0.45f) ?? goal;
        Arcs(() => IsInstanceValid(this) ? Hand(_left) : from, () => at, 0.14f, _bare ? 1.1f : 1f);
        Tell(_left ? TellsLeft : TellsRight, at);
        Hurts(at - way * 0.15f, BoltWide, (_bare ? 8.5f : 11f), "electro_hit");
        Sounds?.Play("electro_bolt", 0.7f, 3);
        Pads.Shake(0.3f, 0.15f, 0.08f);
        Cheers(_bare ? "electro_wild" : "attack_taunt", 0.12f);
    }

    private void Hurts(Vector3 at, float wide, float harm, string noise)
    {
        Flash(ElectroEffects.Hits + (_bare ? 1u : 0u), at);
        City?.Life?.Blasts(at, wide, harm);
        City?.Life?.ReportDanger(at);
        Sounds?.Play(noise, Math.Clamp(1.1f - at.DistanceTo(Middle) / 90f, 0.15f, 1f), 3);
    }

    private Vector3? Sighting(Vector3 from) =>
        Ray(Camera.GlobalPosition + Gaze * 5f, Camera.GlobalPosition + Gaze * 130f) is { } seen && (seen.Position - from).Normalized().Dot(Gaze) > 0.6f ? seen.Position : null;

    private Vector3? Meets(Vector3 from, Vector3 to, float spare)
    {
        var solid = Ray(from, to)?.Position;
        var body = City?.Life?.Along(from, to, spare);
        return body is { } him && (solid is not { } wall || him.DistanceSquaredTo(from) < wall.DistanceSquaredTo(from)) ? him : solid;
    }

    private void Arcs(Func<Vector3> from, Func<Vector3> to, float lasts, float strong = 1f)
    {
        if (Effects is { } look && GetParent() is { } world) world.AddChild(new ElectroArc(look, _bare, from, to, lasts, strong));
    }

    private void Zaps()
    {
        var at = _prey is { Around: true } prey ? prey.Place + Up * 0.2f : Middle + Onward * 1.8f;
        Arcs(() => Hand(false), () => at, JoltOften, 0.8f);
        Arcs(() => Hand(true), () => at, JoltOften, 0.8f);
        Tell(TellsZap, at);
        Flash(ElectroEffects.Hits + (_bare ? 1u : 0u), at);
        int hits = Strikes("ELECTRO_JOLT", JoltHarm * Wild, "Wounded_Upper", Middle, at, 0.9f);
        if (hits > 0) Pads.Shake(0.4f, 0.4f, 0.1f);
        City?.Life?.Bowls(Middle, at, 0.6f, Onward * 2f, 1f, 4);
        _threats.Clear();
        City?.Life?.Threats(at, Leaps, _threats);
        int links = 0;
        foreach (var (place, _) in _threats.OrderBy(t => t.Place.DistanceSquaredTo(at)).ToArray())
        {
            if (place.DistanceTo(at) < 0.9f || Ray(at, place) != null) continue;
            var there = place;
            Arcs(() => at, () => there, JoltOften, 0.7f);
            Tell(TellsLink, at);
            Tell(TellsLinked, there);
            Strikes("ELECTRO_LEAP", 0.6f * JoltHarm * Wild, "Wounded_Upper", there, there + Up * 0.1f, 0.6f);
            if (++links >= 3) break;
        }
        Sounds?.Play("electro_zap", 0.7f, 3);
    }

    private void Casts()
    {
        float full = Math.Clamp((_charge - Ready) / (Fullest - Ready), 0f, 1f), wide = Mathf.Lerp(7f, BurstWide, full), harm = Mathf.Lerp(16f, 34f, full) * Wild;
        var at = Middle;
        Glow(false);
        Strikes("ELECTRO_BURST", harm, "Enter_Prop_Physics", at, at + Up * 0.1f, wide, true, 9f + 7f * full);
        City?.Life?.Bowls(at, at + Up * 0.1f, wide * 0.8f, Up * (5f + 5f * full), 4f, (int)(10f + 16f * full));
        City?.Shake(at, 0f, wide, 40f + 60f * full);
        City?.Life?.ReportDanger(at);
        Flash(ElectroEffects.Bursts + (_bare ? 1u : 0u), at);
        _threats.Clear();
        City?.Life?.Threats(at, wide, _threats);
        foreach (var (place, _) in _threats.Take(6))
        {
            var there = place;
            Arcs(() => at, () => there, 0.3f);
        }
        Sounds?.Play("bubble_explo", 1f, 2);
        Sounds?.Play("electro_discharge", 0.8f, 2);
        Cheers(_bare ? "electro_wild" : "attack_taunt", 0.6f);
        if (Afar == null) Shake(0.1f, 15f, 0.45f);
        Pads.Shake(0.8f, 1f, 0.35f);
    }

    private void Vanishes()
    {
        Points(Sighted * 1.2f);
        Vector3 from = Middle, goal;
        if (_mark is { Around: true } mark)
        {
            var back = (from - mark.Place).Slide(Up);
            goal = mark.Place + (back.IsZeroApprox() ? -Onward : back.Normalized()) * 1.9f + Up * 0.5f;
            if (Ray(mark.Place + Up * 0.3f, goal) != null) goal = mark.Place + Up * 2.2f;
        }
        else
        {
            var way = Gaze.Y < 0f && Over(2.4f) != null ? Gaze.Slide(Up).Normalized() : Gaze;
            goal = from + way * Jumps;
            if (Ray(from, goal) is { } wall) goal = wall.Position + wall.Normal * 1.2f;
        }
        if (City?.IsWater(goal) == true) goal.Y = MathF.Max(goal.Y, from.Y);
        _goal = goal;
        Enters(Act.Vanishes, ElectroData.Vanishes);
        Glow(true);
        Sounds?.Play("zap_spidey_charge", 0.7f, 1);
    }

    private void Arrives()
    {
        Teleports++;
        Flash(ElectroEffects.Goes, Middle);
        GlobalPosition += _goal - Middle;
        Velocity = Vector3.Zero;
        ResetPhysicsInterpolation();
        if (_mark is { Around: true } mark && (mark.Place - Middle) is var way && !way.IsZeroApprox()) _way = way.Normalized();
        Squares();
        Visual.Visible = true;
        Tell(TellsComes, Middle);
        Enters(Act.Appears, ElectroData.Appears);
        _ready = Recovers / Wild;
        Flash(ElectroEffects.Comes, Middle);
        Sounds?.Play("BURST", 1f, 2);
        Cheers("electro_laughs", 0.35f);
    }

    private void Feeds()
    {
        _feeding = -1f;
        _source = null;
        float least = DrainFar;
        foreach (float round in new[] { 0f, 0.7f, -0.7f, 1.4f, -1.4f, 2.1f, -2.1f, 3.1f })
            if (City?.Life?.Vehicle(Middle + Up * 0.4f, Onward.Rotated(Up, round), DrainFar) is { } car && car.Place.DistanceTo(Middle) is var far && far < least) (_source, least) = (car, far);
        _way = _source is { } source ? (source.Place - Middle).Normalized() : Onward;
        Squares();
        Enters(Act.DrainsIn, ElectroData.DrainsIn);
        Glow(true);
        Sounds?.Play("zap_spidey_charge", 0.8f, 1);
    }

    private void Drinking(float dt)
    {
        if (_source is { Around: false } or { Alive: false }) _source = null;
        if (_source is { } far && far.Place.DistanceTo(Middle) > DrainFar + 4f) _source = null;
        if (Health.Points < Health.Most) Gains((_source != null ? Drinks : Sips) * dt);
        Sounds?.Hold("electro_hum", 0.8f, 1f);
        if ((_tick -= dt) > 0f) return;
        _tick = DrainOften;
        Tell(TellsDrains, _source?.Place ?? Middle);
        if (_source is not { } source) return;
        Arcs(() => source.Around ? source.Place : Middle, () => Hand(true), DrainOften, 0.9f);
        Arcs(() => source.Around ? source.Place : Middle, () => Hand(false), DrainOften, 0.9f);
        City?.Life?.Blasts(source.Place + Up * 0.4f, 0.3f, 2f);
        Sounds?.Play("electro_static", 0.6f, 2);
    }

    private bool Leads(float dt)
    {
        switch (_act)
        {
            case Act.Dodges:
                float now = MathF.Min(_since, Lasts);
                Velocity = Carry(_pose, MathF.Max(0f, now - dt), now) / dt;
                if (Velocity.Y < 0f && Over(1f) is < 0.4f) Velocity = Velocity.Slide(Up);
                return true;
            case Act.Lunges or Act.Jolts:
                Velocity = Closes(dt);
                return true;
            case Act.Vanishes or Act.Appears:
                Velocity = Vector3.Zero;
                return true;
            case Act.Gathers or Act.Bursts or Act.DrainsIn or Act.Drains or Act.DrainsOut or Act.Changes:
                var want = Pushed * (_act == Act.Gathers ? 5f : 2.5f);
                if (Rises) want += Up * 5f;
                else if (Over(1.2f) is < 0.8f and var low) want += Up * (1f - low) * 5f;
                Velocity = Velocity.MoveToward(want, 45f * dt);
                _roll = Mathf.Lerp(_roll, 0f, 1f - MathF.Exp(-8f * dt));
                return true;
        }
        return false;
    }

    private Vector3 Closes(float dt)
    {
        if (_prey is not { Around: true } prey) return _act == Act.Jolts || _since > 0.2f ? Velocity.MoveToward(Vector3.Zero, 90f * dt) : _way * 14f;
        var gap = prey.Place - Middle;
        var flat = gap.Slide(Up);
        if (!gap.IsZeroApprox()) _way = gap.Normalized();
        if (flat.LengthSquared() > 1e-3f) Facing = Turn(Onward, flat.Normalized(), Up, dt, 25f, 0.9999f);
        var goal = prey.Place - (flat.LengthSquared() > 1e-3f ? flat.Normalized() : Onward) * Beside;
        goal.Y = MathF.Max(goal.Y, prey.Place.Y) + 0.15f;
        var way = goal - Middle;
        float left = _act == Act.Jolts ? 0.12f : MathF.Max(dt, 0.24f - _since);
        return (way / left).LimitLength(_act == Act.Jolts ? 12f : JoltSpeed);
    }

    private void Works(float dt)
    {
        switch (_act)
        {
            case Act.Dodges when _since >= Lasts: Leaves(); break;
            case Act.Bolts:
                if (!_struck && _since >= (_bare ? 0.085f : 0.15f))
                {
                    _struck = true;
                    Fires();
                }
                if (_since < Lasts) break;
                if (!_bare && !_ends && Controls.Shot == 0)
                {
                    bool left = _left;
                    Enters(Act.Bolts, left ? ElectroData.EndsLeft : ElectroData.EndsRight);
                    (_struck, _ends) = (true, true);
                }
                else if (_refire <= 0f || _ends) Leaves();
                break;
            case Act.Lunges:
                bool there = _prey is not { Around: true } prey || prey.Place.DistanceTo(Middle) < Beside + 0.9f;
                if (_since < 0.18f || !there && _since < 0.6f) break;
                Enters(Act.Jolts, ElectroData.Jolts);
                _tick = 0f;
                Sounds?.Play("zap_spidey_fire", 0.8f, 1);
                break;
            case Act.Jolts:
                Sounds?.Hold("electro_hum", 0.9f, 1.1f);
                if ((_tick -= dt) <= 0f)
                {
                    _tick = JoltOften;
                    Zaps();
                }
                if ((PunchHeld || _again && _since < 0.7f) && _since < JoltLasts && _prey is { Around: true, Alive: true } || _since < 0.36f) break;
                Strikes("ELECTRO_JOLT_END", 10f * Wild, "Enter_Prop_Physics", Middle, Middle + Onward * 1.6f, 1.1f, true, 11f);
                Leaves();
                break;
            case Act.Gathers:
                _charge += dt;
                if (_pose == ElectroData.Gathers && _since >= Lasts) _pose = ElectroData.Holds;
                if (_charge < Ready || KickHeld && _charge < 3.5f) break;
                Casts();
                Enters(Act.Bursts, ElectroData.Bursts);
                break;
            case Act.Bursts when _since >= Lasts || _since > 0.45f && (Pushed != Vector3.Zero || Controls.Swing != 0): Leaves(); break;
            case Act.Vanishes when _since >= Lasts - 0.02f: Arrives(); break;
            case Act.Appears:
                if (!_struck && _since >= 0.12f)
                {
                    _struck = true;
                    var at = Middle + Onward * 1.4f;
                    Strikes("ELECTRO_ARRIVES", 20f * Wild, "Enter_Prop_Physics", at, at + Up * 0.1f, 3.8f, true, 10f);
                    City?.Life?.Blasts(at, 2.2f, 12f * Wild);
                    Sounds?.Play("electro_discharge", 0.9f, 2);
                    Pads.Shake(0.7f, 0.7f, 0.2f);
                }
                if (_since >= Lasts || _since > 0.28f && (Pushed != Vector3.Zero || Controls.Swing != 0)) Leaves();
                break;
            case Act.DrainsIn when _since >= Lasts:
                Enters(Act.Drains, ElectroData.Drains);
                _tick = 0f;
                Drinkers();
                Cheers("electro_feeds", 0.7f);
                break;
            case Act.Drains:
                Drinking(dt);
                if (FeedHeld) break;
                Glow(false);
                Starves();
                Tell(TellsFull, Middle);
                Enters(Act.DrainsOut, ElectroData.DrainsOut);
                break;
            case Act.DrainsOut when _since >= Lasts || _since > 0.2f && (Pushed != Vector3.Zero || Controls.Swing != 0): Leaves(); break;
            case Act.Changes:
                if (!_struck && _since >= 0.45f)
                {
                    _struck = true;
                    Wears(!_bare);
                    Flash(ElectroEffects.Sheds + (_bare ? 1u : 0u), Middle);
                    Strikes("ELECTRO_SHEDS", 6f, "Knock_Down_Blow", Middle, Middle + Up * 0.1f, 3.5f, true, 6f);
                    Sounds?.Play("electro_discharge", 1f, 2);
                    Cheers(_bare ? "electro_laughs" : "general_taunt", 1f);
                    Pads.Shake(0.6f, 0.6f, 0.25f);
                }
                if (_since >= Lasts || _struck && _since > 0.6f && (Pushed != Vector3.Zero || Controls.Swing != 0)) Leaves();
                break;
        }
    }
}
