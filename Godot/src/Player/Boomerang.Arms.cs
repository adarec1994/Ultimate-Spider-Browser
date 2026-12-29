using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Boomerang
{
    private enum Act { None, Throws, Hurls, Circles, Wards }

    private const int Most = 3;
    private const float Fullest = 4f, Sighted = 60f, CarSight = 55f, Farthest = 34f, Pressed = 0.26f, Refire = 0.3f, Reloads = 1.5f, Rests = 2.2f, WardOften = 0.25f, WardWide = 0.8f;
    private const float BladeHarm = 9f, BackHarm = 6f, BurstHarm = 24f, BurstWide = 3.6f, CircleHarm = 13f, WardHarm = 3f;
    private const ulong Brief = 13;
    private const float Watches = 9f, Answers = 0.6f, Close = 6.5f, Across = 4.4f, Untouched = 0.6f;

    private static readonly Dictionary<Act, (string Clip, float Frees, float Lasts)> Doing = new()
    {
        [Act.Throws] = (BoomerangData.Throws, 0.16f, 0.5f), [Act.Hurls] = (BoomerangData.Hurls, 0.24f, 0.6f), [Act.Circles] = (BoomerangData.Circles, 0.27f, 0.65f)
    };
    private static readonly Dictionary<string, AimedClip> s_aims = [];

    private readonly List<(Vector3 Place, float Radius)> _threats = [];
    private readonly BoneAttachment3D?[] _held = new BoneAttachment3D?[2];
    private readonly List<WardingBlade> _wards = [];
    private PoseAim? _sight;
    private Act _act;
    private int _stock = Most, _side = 1;
    private float _actTime, _refire, _reload, _rests, _power = Fullest, _pressing = -1f, _tick, _cheers, _spins, _heard;
    private bool _freed, _guarding, _evading, _wheels;
    private ulong? _grabbing;
    private IMark? _mark;
    private Vector3 _goal;

    private protected override PoseAim? Sight => _sight;
    public string Acting => _act.ToString();
    public int Stock => _stock;
    public int Throws { get; private set; }
    public int Caught { get; private set; }
    public int Explosions { get; private set; }
    public bool Warding => _wards.Count > 0;
    public bool Guarding => _guarding;
    public int Parries { get; private set; }
    internal float Spinning => _spins;
    internal Vector3 Palm => _held[0] is { } hand && hand.IsInsideTree() ? hand.GlobalPosition : Middle + Up * 0.3f + Onward * 0.4f;

    internal void Equip(Skeleton3D rig, BoomerangEffects effects)
    {
        Effects = effects;
        string[] hands = ["BIP01_R_PROP_HAND", "BIP01_L_PROP_HAND"];
        for (int i = 0; i < hands.Length; ++i)
        {
            if (Joint(rig, hands[i]) is not (>= 0 and var joint)) continue;
            rig.AddChild(_held[i] = new BoneAttachment3D { Name = i == 0 ? "BladeRight" : "BladeLeft", BoneName = rig.GetBoneName(joint) });
            if (effects.Blade() is not { } blade) continue;
            blade.Scale = Vector3.One * BoomerangEffects.Handy;
            _held[i]!.AddChild(blade);
        }
        for (int i = 0; i < 2; ++i) _feet[i] = Joint(rig, i == 0 ? "BIP01 L FOOT" : "BIP01 R FOOT");
        rig.AddChild(_sight = new PoseAim(rig.GetParent().GetNode<AnimationPlayer>("AnimationPlayer"), () => _actTime) { Above = rig.FindBone("spine"), Seamless = true, Legs = 0f });
    }

    private static int Joint(Skeleton3D rig, string name) => rig.FindBone(ClipSignal.BoneName(name)) is >= 0 and var bone ? bone : rig.FindBone(name.ToLowerInvariant());

    private void Cheers(string group, float often)
    {
        if (_cheers > 0f || GD.Randf() > often) return;
        _cheers = 7f;
        Sounds?.Say(group, "2", "1");
    }

    private void Does(Act act)
    {
        (_act, _actTime, _freed) = (act, 0f, false);
        if (act != Act.Wards) Tell(act switch { Act.Throws => TellsThrow, Act.Hurls => TellsHurl, _ => TellsCircle }, Middle);
    }

    private void Drops()
    {
        (_act, _pressing, _mark) = (Act.None, -1f, null);
        _sight?.Follow(null, 0f, 0f);
        Wards(false);
    }

    private void ArmStep(float dt)
    {
        _actTime += dt;
        _refire -= dt;
        _reload -= dt;
        _rests -= dt;
        _cheers -= dt;
        _spins += dt;
        if (!Warding) _power = MathF.Min(Fullest, _power + 0.8f * dt);
        if ((Stricken || Down || Underwater) && (_act != Act.None || Warding)) Drops();
    }

    public override void _Input(InputEvent input)
    {
        var read = Binds.Read(input);
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && !Led && read is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            HoldTrick(input.IsPressed());
            return;
        }
        base._Input(input);
        if (_grabbing is not { } since || read is not (InputEventKey { Pressed: false, PhysicalKeycode: Key.F or Key.Shift } or InputEventJoypadButton { Pressed: false, ButtonIndex: JoyButton.B })) return;
        _grabbing = null;
        if (Engine.GetPhysicsFrames() - since <= Brief) Tap(MoveTree.Grab);
    }

    public void HoldTrick(bool held)
    {
        if (held)
        {
            if (!Stricken && !Down) _pressing = 0f;
            return;
        }
        if (_pressing is >= 0f and < Pressed && _act == Act.None && _rests <= 0f && CurrentAttack == null) Does(Act.Circles);
        _pressing = -1f;
    }

    private bool TrickHeld => !Deaf && (Binds.Down(Key.G) || Binds.Down(JoyButton.LeftShoulder));

    private void Arms(bool both, float dt)
    {
        bool free = _act == Act.None && CurrentAttack == null && !_guarding;
        if (_pressing >= 0f && free && (_pressing += dt) > Pressed && _power > 0.6f)
        {
            _pressing = -1f;
            Does(Act.Wards);
            _tick = 0f;
            Wards(true);
            Sounds?.Play("boomerang_throw", 1f, 2);
        }
        if (_act == Act.Wards)
        {
            Warded(dt);
            return;
        }
        if (free && both && _reload <= 0f) Aims(Act.Hurls);
        else if (free && !both && Controls.Shot != 0 && _refire <= 0f && _stock > 0) Aims(Act.Throws);
        if (!Doing.TryGetValue(_act, out var doing))
        {
            _sight?.Follow(null, 0f, 0f);
            return;
        }
        if (CurrentAttack != null)
        {
            if (!_freed) Frees();
            Drops();
            return;
        }
        if (!_freed && _actTime >= doing.Frees) Frees();
        Points(doing.Clip, dt);
        if (_actTime < doing.Lasts && !(_freed && _refire <= 0f && Controls.Shot != 0 && _act == Act.Throws && _stock > 0)) return;
        _act = Act.None;
    }

    private void Aims(Act act)
    {
        Does(act);
        Seeks();
        _refire = Refire + Doing[act].Frees;
        if (act == Act.Hurls) _reload = Reloads;
    }

    private void Seeks()
    {
        var eye = Middle + Up * 0.4f;
        _mark = City?.Life?.InSight(eye, Gaze, Sighted, _mark is { Around: true } ? _mark : null);
        _wheels = false;
        if (_mark == null && City?.Life?.Vehicle(eye, Gaze, CarSight) is { } car) (_mark, _wheels) = (car, true);
        _goal = _mark is { } mark ? mark.Place + Up * 0.15f : Sighting(eye) ?? eye + (Gaze with { Y = Math.Clamp(Gaze.Y + 0.1f, -0.4f, 0.9f) }).Normalized() * Farthest;
    }

    private Vector3? Sighting(Vector3 from) =>
        Ray(Camera.GlobalPosition + Gaze * 5f, Camera.GlobalPosition + Gaze * (Farthest + 14f)) is { } seen && (seen.Position - from).Normalized().Dot(Gaze) > 0.6f ? seen.Position + seen.Normal * 0.1f : null;

    private void Points(string clip, float dt)
    {
        if (_sight == null) return;
        var way = (_goal - Middle).Slide(Up);
        way = _act == Act.Circles || way.LengthSquared() < 0.04f ? Onward : way.Normalized();
        bool still = IsOnFloor() && Pushed == Vector3.Zero && Velocity.Slide(Up).Length() < 1f;
        if (still) Facing = Turn(Onward, way, Up, dt, 16f, 0.9998f);
        if (!s_aims.TryGetValue(clip, out var aim)) s_aims[clip] = aim = new AimedClip(BoomerangData.Clip(clip), BoomerangData.Clip(clip), BoomerangData.Clip(clip), BoomerangData.Clip(clip), 0f, 0f, 0f, 0f);
        _sight.Follow(aim, 0f, 0f);
        _sight.Legs = Mathf.MoveToward(_sight.Legs, still ? 1f : 0f, dt / 0.12f);
        float round = Math.Clamp(Onward.SignedAngleTo(way, Up), -1.5f, 1.5f), high = _act == Act.Circles ? 0f : MathF.Asin(Math.Clamp((_goal - Middle).Normalized().Y, -0.8f, 0.8f)) * 0.7f;
        var rig = Rig.Basis.Orthonormalized();
        var lean = _jets ? Visual.Basis.Orthonormalized().Inverse() * Basis.LookingAt(Onward, Up) : Basis.Identity;
        _sight.Further = (rig.Inverse() * lean * new Basis(Up, round) * new Basis(Vector3.Right, high) * rig).Orthonormalized();
    }

    private void Frees()
    {
        _freed = true;
        if (GetParent() is not { } world) return;
        Anew();
        Sounds?.Play("boomerang_throw", 1f, 3);
        Pads.Shake(0.2f, 0.1f, 0.08f);
        if (_act == Act.Circles)
        {
            _rests = Rests;
            world.AddChild(new CirclingBlade(this, MathF.Atan2(Onward.X, Onward.Z)));
            Tell(TellsRound, Middle);
            Cheers("boomerang_boasts", 0.35f);
            return;
        }
        if (_mark is { Around: true } mark) _goal = mark.Place + Up * 0.15f + (City?.Life?.Drift(mark) ?? Vector3.Zero) * 0.3f;
        bool bursts = _act == Act.Hurls;
        _side = -_side;
        if (!bursts)
        {
            --_stock;
            ++Throws;
        }
        world.AddChild(new ThrownBlade(this, Palm, _goal, _mark, _side, bursts, _wheels));
        Tell(bursts ? TellsBurst : _side > 0 ? TellsRight : TellsLeft, _goal);
        Cheers("boomerang_boasts", bursts ? 0.35f : 0.12f);
    }

    internal void Regains(bool bursts)
    {
        if (!bursts) _stock = Math.Min(Most, _stock + 1);
    }

    internal void Catches(Vector3 at)
    {
        ++Caught;
        Sounds?.Play("boomerang_catch", 0.45f, 2);
    }

    internal void Rounded() => Sounds?.Play("boomerang_catch", 0.45f, 2);
    internal void Anew() => City?.BeginPropAttack();
    internal Hit? Bars(Vector3 from, Vector3 to) => Ray(from, to, Afar != null ? BoxWorld.Solid | BoxWorld.Fixture : 0);
    internal bool Touches(Vector3 from, Vector3 to) => City?.Life?.Along(from, to, 0.35f) != null;
    private float Loud(Vector3 at) => Math.Clamp(1.1f - at.DistanceTo(Middle) / 70f, 0.15f, 1f);

    internal int Cuts(Vector3 from, Vector3 to, bool back)
    {
        int hits = back ? Strikes("BOOMERANG_BACK", BackHarm, "Knock_Down_Blow", from, to, 0.6f, false, 5f) : Strikes("BOOMERANG_BLADE", BladeHarm, "Wounded_Big_Left", from, to, 0.6f, false);
        if (hits > 0) Bites(to);
        return hits;
    }

    private void Bites(Vector3 at)
    {
        Sounds?.Play("boomerang_hit", Loud(at), 3);
        City?.Life?.ReportDanger(at);
        Pads.Shake(0.25f, 0.2f, 0.08f);
    }

    internal void Clanks(Vector3 at)
    {
        City?.Life?.Blasts(at, 0.3f, BladeHarm * 0.7f);
        City?.Life?.Flash(Impacts, Models.Impacts.Blocked, at);
        Sounds?.Play("boomerang_wall", Loud(at) * 0.8f, 3);
    }

    internal void Bursts(Vector3 at)
    {
        ++Explosions;
        City?.Life?.Flash(Impacts, BoomerangEffects.Booms, at);
        City?.Life?.Blasts(at, BurstWide, BurstHarm);
        City?.Life?.ReportDanger(at);
        Sounds?.Play("boomerang_boom", MathF.Min(1f, Loud(at) * 1.2f), 3);
        if (at.DistanceTo(Middle) < 16f && Afar == null) Shake(0.08f, 12f, 0.35f);
        Pads.Shake(0.5f, 0.7f, 0.2f);
    }

    internal Vector3? Another(Vector3 at, float range)
    {
        _threats.Clear();
        City?.Life?.Threats(at, range, _threats);
        Vector3? best = null;
        float least = range;
        foreach (var (place, _) in _threats)
            if (place.DistanceTo(at) is > 1.6f and var far && far < least && Ray(at, place) == null) (best, least) = (place + Up * 0.15f, far);
        return best;
    }

    internal void Mows(Vector3 from, Vector3 to, Vector3 aside)
    {
        if (Strikes("BOOMERANG_ROUND", CircleHarm, "Enter_Prop_Physics", from, to, 0.95f, false, 9f) > 0) Bites(to);
        City?.Life?.Bowls(from, to, 0.6f, aside * 4f + Up * 3f, 2f, 5);
    }

    private void Warded(float dt)
    {
        _power -= dt;
        Sounds?.Hold("whoosh", 0.35f, 1.3f);
        if ((_tick -= dt) <= 0f)
        {
            _tick = WardOften;
            bool first = true;
            foreach (var ward in _wards)
            {
                var aside = (ward.GlobalPosition - Middle).Slide(Up);
                if (Strikes("BOOMERANG_WARD", WardHarm, "Wounded_Big_Left", Middle + aside * 0.6f, Middle + aside * 1.25f, WardWide, first) > 0) Bites(ward.GlobalPosition);
                first = false;
            }
            Tell(TellsWard, Middle);
        }
        if (TrickHeld && _power > 0f && CurrentAttack == null) return;
        Drops();
        Sounds?.Play("boomerang_catch", 0.5f, 2);
    }

    private void Wards(bool on)
    {
        if (on == Warding) return;
        foreach (var old in _wards) if (IsInstanceValid(old)) old.QueueFree();
        _wards.Clear();
        if (!on)
        {
            Tell(TellsPlain, Middle);
            return;
        }
        if (GetParent() is not { } world) return;
        for (int i = 0; i < Most; ++i)
        {
            var ward = new WardingBlade(this, i, Most);
            _wards.Add(ward);
            world.AddChild(ward);
        }
    }

    private Vector3? Nearest(float range)
    {
        _threats.Clear();
        City?.Life?.Threats(Middle, range, _threats);
        return _threats.Count == 0 ? null : _threats.MinBy(t => t.Place.DistanceSquaredTo(Middle)).Place;
    }

    protected override void PressGrab()
    {
        if (Allows("grab")) _grabbing = Engine.GetPhysicsFrames();
    }

    private void KeepGuard(Vector3 direction, float dt)
    {
        _guarding = _grabbing is { } since && Engine.GetPhysicsFrames() - since > Brief / 2 && IsOnFloor() && _act == Act.None && CurrentAttack == null;
        if (!_guarding) return;
        var way = direction.IsZeroApprox() && Nearest(Watches) is { } enemy ? (enemy - Middle).Slide(Up) : direction;
        if (!way.IsZeroApprox() && Action != BoomerangData.Parries) Facing = Turn(Facing, way.Normalized(), Up, dt, 12f, 0.999f);
    }

    private protected override bool Catches(in Blow blow, bool lands)
    {
        bool shot = blow.Kind == Harm.Shot;
        if (Warding && shot)
        {
            if (lands) Sparks(Middle - (blow.Way.IsZeroApprox() ? Onward : blow.Way.Normalized()) * WardingBlade.Wide);
            return true;
        }
        if (!_guarding || blow.Paired || blow.Kind != Harm.Directed || blow.Dodge == "") return false;
        var way = blow.Way.Slide(Up);
        way = way.IsZeroApprox() ? Vector3.Zero : way.Normalized();
        if (way.Dot(Facing) > 0.4f) return false;
        if (!lands) return true;
        if (way != Vector3.Zero) Facing = -way;
        PlayOnce(BoomerangData.Parries);
        Motion.Snap(Action);
        ActionTime = Answers;
        Sparks(GlobalPosition + Up * 1.2f + Onward * 0.55f);
        return true;
    }

    private void Sparks(Vector3 at)
    {
        ++Parries;
        Sounds?.Play("punch_blocked", 0.9f, 3);
        Pads.Shake(0.3f, 0.2f, 0.1f);
        City?.Life?.Flash(Impacts, Models.Impacts.Blocked, at);
    }

    private protected override string Otherwise(string category) =>
        category.StartsWith("Wounded_", StringComparison.OrdinalIgnoreCase) && !category.Contains("Upercut", StringComparison.OrdinalIgnoreCase) ? "wounded_front" :
        category.Equals("Enter_Prop_Physics", StringComparison.OrdinalIgnoreCase) ? Tumbles : Flung;

    private bool Dodge(Vector3 direction)
    {
        if (!Allows("dodge") || Nearest(Close) is not { } enemy) return false;
        var gap = (enemy - Middle).Slide(Up);
        if (gap.IsZeroApprox()) return false;
        float angle = Mathf.RadToDeg(gap.SignedAngleTo(direction, Up)), off = MathF.Abs(angle);
        string name = off > 135f ? BoomerangData.FlipsBack : off > 38f ? angle > 0f ? BoomerangData.RollsLeft : BoomerangData.RollsRight : gap.Length() < Across ? BoomerangData.FlipsOver : "";
        if (name == "" || Repertoire.FirstOrDefault(a => a.Name == name) is not { } dodge || City?.Life?.Seek(Middle, gap.Normalized(), false).Mark is not { Alive: true } mark) return false;
        Facing = gap.Normalized();
        return Begin(dodge, mark, direction);
    }

    private protected override void Starts(Attack attack)
    {
        base.Starts(attack);
        if (_jets) Quits();
        (_guarding, _evading) = (false, attack.Damage <= 0f);
        if (attack.Damage > 0f) Cheers("boomerang_boasts", 0.08f);
    }

    private protected override void Runs(Attack attack, float before, float now, bool landed)
    {
        _evading = attack.Damage <= 0f && now < Untouched;
        if (landed && attack.Style == Style.Heavy)
        {
            Pads.Shake(0.4f, 0.6f, 0.12f);
            Cheers("boomerang_cheers", 0.15f);
        }
    }

    private protected override void Ends(Attack attack) => _evading = false;

    private protected override bool Takes(Attack attack, IMark mark, float amount)
    {
        if (City?.Life?.Beaten(mark) == true) return true;
        if (BoomerangData.Force(attack.Name) is not { } force) return false;
        var push = Onward * force.X + Up * force.Y;
        mark.Struck(new Blow(amount, Harm.Directed, push.Slide(Up).Normalized(), "Enter_Prop_Physics", "", attack.Radius, true, attack) { Count = Combat.Blow.Next(), Binds = Ties, Push = GameSpace.ToGodot(push) });
        return true;
    }
}
