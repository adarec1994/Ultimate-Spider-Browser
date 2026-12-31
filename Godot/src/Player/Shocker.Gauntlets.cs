using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Shocker
{
    private enum Act { None, Fires, Overloads, Gathers, Bursts }

    private const float Sighted = 55f, CarSight = 50f, Farthest = 42f, Pressed = 0.26f, Refire = 0.4f, Reloads = 1.6f, Rests = 0.9f, Fullest = 1.6f;
    private const float WaveHarm = 8f, BigHarm = 14f, BoomHarm = 24f, BoomWide = 4.4f, Pointblank = 7f;
    private const ulong Brief = 13;
    private const float Watches = 9f, Answers = 0.6f, Close = 6.5f, Across = 4.4f, Untouched = 0.6f, Turns1 = 1.45f;

    private static readonly Dictionary<Act, (float Frees, float Lasts)> Doing = new()
    {
        [Act.Fires] = (0.07f, 0.5f), [Act.Overloads] = (0.45f, 1f), [Act.Bursts] = (0.2f, 0.6f)
    };

    private readonly List<(Vector3 Place, float Radius)> _threats = [];
    private readonly GameEffect?[] _glows = new GameEffect?[2];
    private readonly int[] _palms = [-1, -1];
    private (AimedClip Fires, AimedClip Overloads) _aims;
    private static readonly Dictionary<string, AimedClip> s_plain = [];
    private PoseAim? _sight;
    private Act _act;
    private float _actTime, _refire, _reload, _rests, _pressing = -1f, _charge, _cheers;
    private bool _freed, _guarding, _evading, _wheels;
    private ulong? _grabbing;
    private IMark? _mark;
    private Vector3 _goal;

    private protected override PoseAim? Sight => _sight;
    public string Acting => _act.ToString();
    public int Waves { get; private set; }
    public int Explosions { get; private set; }
    public int Rings { get; private set; }
    public bool Guarding => _guarding;
    public bool Glowing => _glows[0] != null || _glows[1] != null;
    public int Parries { get; private set; }
    private Vector3 Palm(int hand) => _palms[hand] is >= 0 and var bone ? (Rig.GlobalTransform * Rig.GetBoneGlobalPose(bone)).Origin : Middle + Up * 0.4f + Onward * 0.6f;
    internal Vector3 Palms => (Palm(0) + Palm(1)) * 0.5f;

    internal void Equip(Skeleton3D rig, ShockerEffects effects, (AimedClip Fires, AimedClip Overloads) aims)
    {
        (Effects, _aims) = (effects, aims);
        for (int i = 0; i < 2; ++i) _palms[i] = Joint(rig, i == 0 ? "BIP01 L HAND" : "BIP01 R HAND");
        rig.AddChild(_sight = new PoseAim(rig.GetParent().GetNode<AnimationPlayer>("AnimationPlayer"), Shown) { Above = rig.FindBone("spine"), Seamless = true, Legs = 0f });
    }

    private float Shown() => _act == Act.Gathers ? _actTime % 0.5f : _actTime;

    private static int Joint(Skeleton3D rig, string name) => rig.FindBone(ClipSignal.BoneName(name)) is >= 0 and var bone ? bone : rig.FindBone(name.ToLowerInvariant());

    private void Cheers(string group, float often)
    {
        if (_cheers > 0f || GD.Randf() > often) return;
        _cheers = group == "shocker_threat" ? 25f : 4f;
        Sounds?.Say(group, "2", "1");
    }

    private void Does(Act act)
    {
        (_act, _actTime, _freed) = (act, 0f, false);
        Tell(act switch { Act.Fires => TellsFires, Act.Overloads => TellsOverloads, Act.Gathers => TellsGathers, _ => TellsBursts }, Middle);
        Glow(act is Act.Overloads or Act.Gathers);
    }

    private void Drops()
    {
        if (_act != Act.None) Tell(TellsDrops, Middle);
        (_act, _pressing, _mark) = (Act.None, -1f, null);
        _sight?.Follow(null, 0f, 0f);
        Glow(false);
    }

    private void ArmStep(float dt)
    {
        _actTime += dt;
        _refire -= dt;
        _reload -= dt;
        _rests -= dt;
        _cheers -= dt;
        if ((Stricken || Down || Underwater) && _act != Act.None) Drops();
    }

    public override void _Input(InputEvent input)
    {
        var read = Binds.Read(input);
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && !Led && read is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            HoldRing(input.IsPressed());
            return;
        }
        base._Input(input);
        if (_grabbing is not { } since || read is not (InputEventKey { Pressed: false, PhysicalKeycode: Key.F or Key.Shift } or InputEventJoypadButton { Pressed: false, ButtonIndex: JoyButton.B })) return;
        _grabbing = null;
        if (Engine.GetPhysicsFrames() - since <= Brief) Tap(MoveTree.Grab);
    }

    public void HoldRing(bool held)
    {
        if (held)
        {
            if (!Stricken && !Down) _pressing = 0f;
            return;
        }
        if (_pressing is >= 0f and < Pressed && _act == Act.None && _rests <= 0f && CurrentAttack == null) Rounds(0f);
        _pressing = -1f;
    }

    private bool RingHeld => !Deaf && (Binds.Down(Key.G) || Binds.Down(JoyButton.LeftShoulder));

    private void Rounds(float charge)
    {
        _charge = charge;
        Does(Act.Bursts);
    }

    private void Arms(bool both, float dt)
    {
        bool free = _act == Act.None && CurrentAttack == null && !_guarding;
        if (_pressing >= 0f && free && (_pressing += dt) > Pressed && _rests <= 0f)
        {
            _pressing = -1f;
            _charge = 0f;
            Does(Act.Gathers);
            Sounds?.Play("shocker_charge", 0.8f, 1);
        }
        if (free && both && _reload <= 0f)
        {
            Aims(Act.Overloads);
            _reload = Reloads;
            Sounds?.Play("shocker_charge", 0.8f, 1);
        }
        else if (free && !both && Controls.Shot != 0 && _refire <= 0f) Aims(Act.Fires);
        if (_act == Act.None)
        {
            _sight?.Follow(null, 0f, 0f);
            return;
        }
        if (CurrentAttack != null)
        {
            Drops();
            return;
        }
        if (_act == Act.Gathers)
        {
            _charge = MathF.Min(Fullest, _charge + dt);
            Sounds?.Hold("shocker_hum", 0.5f + 0.3f * _charge / Fullest, 0.9f + 0.5f * _charge / Fullest);
            Pads.Shake(0.1f + 0.2f * _charge / Fullest, 0f, 0.05f);
            Points(dt);
            if (!RingHeld) Rounds(_charge);
            return;
        }
        var doing = Doing[_act];
        if (!_freed && _actTime >= doing.Frees) Frees();
        Points(dt);
        if (_actTime < doing.Lasts && !(_freed && _refire <= 0f && Controls.Shot != 0 && _act == Act.Fires)) return;
        _act = Act.None;
        Glow(false);
    }

    private void Aims(Act act)
    {
        Does(act);
        Seeks();
        _refire = Refire;
    }

    private void Seeks()
    {
        var eye = Middle + Up * 0.4f;
        _mark = City?.Life?.InSight(eye, Gaze, Sighted, _mark is { Around: true } ? _mark : null);
        _wheels = false;
        if (_mark == null && City?.Life?.Vehicle(eye, Gaze, CarSight) is { } car) (_mark, _wheels) = (car, true);
        _goal = _mark is { } mark ? mark.Place + Up * 0.15f : Sighting(eye) ?? eye + (Gaze with { Y = Math.Clamp(Gaze.Y + 0.08f, -0.6f, 0.95f) }).Normalized() * Farthest;
    }

    private Vector3? Sighting(Vector3 from) =>
        Ray(Camera.GlobalPosition + Gaze * 5f, Camera.GlobalPosition + Gaze * (Farthest + 14f)) is { } seen && (seen.Position - from).Normalized().Dot(Gaze) > 0.6f ? seen.Position : null;

    private static AimedClip Plain(string state) => s_plain.TryGetValue(state, out var known) ? known : s_plain[state] = new AimedClip(ShockerData.Clip(state), ShockerData.Clip(state), ShockerData.Clip(state), ShockerData.Clip(state), 0f, 0f, 0f, 0f);

    private void Points(float dt)
    {
        if (_sight == null) return;
        bool shoots = _act is Act.Fires or Act.Overloads, still = IsOnFloor() && Pushed == Vector3.Zero && Velocity.Slide(Up).Length() < 1f;
        var eye = Middle + Up * 0.45f;
        if (shoots && _mark is { Around: true } mark) _goal = mark.Place + Up * 0.15f;
        var way = shoots && !(_goal - eye).IsZeroApprox() ? (_goal - eye).Normalized() : Onward;
        var level = way.Slide(Up) is var flat && flat.LengthSquared() > 0.02f ? flat.Normalized() : Onward;
        if (still && shoots) Facing = Turn(Onward, level, Up, dt, 18f, 0.9998f);
        var aim = _act switch { Act.Fires => _aims.Fires, Act.Overloads => _aims.Overloads, Act.Gathers => Plain(ShockerData.Gathers), _ => Plain(ShockerData.Bursts) };
        float Share(float sine, float least, float span, out float covered)
        {
            float share = span > 0f ? Math.Clamp((sine - least) / span, 0f, 1f) : 0.5f;
            covered = span > 0f ? MathF.Asin(Math.Clamp(least + share * span, -1f, 1f)) : 0f;
            return share;
        }
        float round = Math.Clamp(Onward.SignedAngleTo(level, Up), -Turns1, Turns1), high = MathF.Asin(Math.Clamp(way.Y, -1f, 1f));
        float across = Share(-MathF.Sin(round), aim.Leftmost, aim.Sweep, out float right), up = Share(MathF.Sin(high), aim.Lowest, aim.Rise, out float raised);
        _sight.Follow(aim, across, up);
        _sight.Legs = Mathf.MoveToward(_sight.Legs, still ? 1f : 0f, dt / 0.12f);
        var rig = Rig.Basis.Orthonormalized();
        var lean = _soars && !IsOnFloor() ? Visual.Basis.Orthonormalized().Inverse() * Basis.LookingAt(Onward, Up) : Basis.Identity;
        _sight.Further = (rig.Inverse() * lean * new Basis(Up, round + right) * new Basis(Vector3.Right, high - raised) * rig).Orthonormalized();
    }

    private void Frees()
    {
        _freed = true;
        if (GetParent() is not { } world) return;
        if (_act == Act.Bursts)
        {
            Rounded();
            return;
        }
        bool big = _act == Act.Overloads;
        Glow(false);
        var from = Palms;
        if (_mark is { Around: true } mark) _goal = mark.Place + Up * 0.15f + (City?.Life?.Drift(mark) ?? Vector3.Zero) * MathF.Min(0.6f, mark.Place.DistanceTo(from) / ShockWave.Swift);
        ++Waves;
        world.AddChild(new ShockWave(this, from, _goal, big, _wheels));
        Tell(big ? TellsBig : TellsWave, _goal);
        Sounds?.Play("shocker_blast", big ? 1f : 0.8f, 3);
        if (big) Sounds?.Play("shocker_boom", 0.5f, 2);
        Pads.Shake(big ? 0.8f : 0.3f, big ? 0.9f : 0.25f, big ? 0.25f : 0.1f);
        if (big && Afar == null) Shake(0.05f, 14f, 0.25f);
        if (!IsOnFloor()) Velocity -= (_goal - from).Normalized() * (big ? 9f : 2f);
        if (big) Cheers("shocker_threat", 0.3f);
        else Cheers("shocker_exerts", 0.1f);
    }

    private void Rounded()
    {
        ++Rings;
        _rests = Rests;
        float full = Math.Clamp(_charge / Fullest, 0f, 1f), wide = Mathf.Lerp(5f, 12f, full), harm = Mathf.Lerp(11f, 30f, full);
        bool big = full > 0.45f;
        var at = Middle;
        Strikes("SHOCKER_RING", harm, "Enter_Prop_Physics", at, at + Up * 0.1f, wide, true, 9f + 7f * full);
        City?.Life?.Bowls(at, at + Up * 0.1f, wide * 0.85f, Up * (3f + 6f * full), 4f, (int)(8f + 18f * full));
        City?.Shake(at, 0f, wide, 30f + 70f * full);
        City?.Life?.ReportDanger(at);
        City?.Life?.Flash(Impacts, big ? ShockerEffects.Large : ShockerEffects.Small, at);
        Sounds?.Play("shocker_quake", 0.6f + 0.4f * full, 2);
        Sounds?.Play(big ? "shocker_boom" : "shocker_blast", 0.9f, 2);
        if (Afar == null) Shake(0.05f + 0.06f * full, 14f, 0.3f + 0.2f * full);
        Pads.Shake(0.6f, 0.6f + 0.4f * full, 0.3f);
        if (big) Cheers("shocker_threat", 0.4f);
    }

    internal void Anew() => City?.BeginPropAttack();
    internal Hit? Bars(Vector3 from, Vector3 to) => Ray(from, to, Afar != null ? BoxWorld.Solid | BoxWorld.Fixture : 0);
    internal bool Touches(Vector3 from, Vector3 to, float spare) => City?.Life?.Along(from, to, spare) != null;
    private float Loud(Vector3 at) => Math.Clamp(1.1f - at.DistanceTo(Middle) / 80f, 0.15f, 1f);

    internal int Sweeps(Vector3 from, Vector3 to, float wide, bool big, float gone)
    {
        int hits = big ? Strikes("SHOCKER_BIG_WAVE", BigHarm, "Enter_Prop_Physics", from, to, wide, false, 13f) :
            gone < Pointblank ? Strikes("SHOCKER_NEAR_WAVE", WaveHarm, "Enter_Prop_Physics", from, to, wide, false, 11f) : Strikes("SHOCKER_WAVE", WaveHarm, "Wounded_Upper_Big", from, to, wide, false);
        if (hits <= 0) return 0;
        City?.Life?.Flash(Impacts, ShockerEffects.Hits, to);
        City?.Life?.ReportDanger(to);
        Pads.Shake(0.25f, 0.3f, 0.08f);
        return hits;
    }

    internal void Ebbs(Vector3 at, bool big)
    {
        if (big)
        {
            ++Explosions;
            City?.Life?.Flash(Impacts, ShockerEffects.Booms, at);
            City?.Life?.Blasts(at, BoomWide, BoomHarm);
            City?.Life?.ReportDanger(at);
            Sounds?.Play("shocker_boom", Loud(at), 3);
            Pads.Shake(0.5f, 0.7f, 0.2f);
            return;
        }
        City?.Life?.Flash(Impacts, ShockerEffects.Hits, at);
        City?.Life?.Blasts(at, 0.7f, WaveHarm);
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
        if (!way.IsZeroApprox() && Action != ShockerData.Parries) Facing = Turn(Facing, way.Normalized(), Up, dt, 12f, 0.999f);
    }

    private protected override bool Catches(in Blow blow, bool lands)
    {
        if (!_guarding || blow.Paired || blow.Kind is not (Harm.Directed or Harm.Shot) || blow.Kind == Harm.Directed && blow.Dodge == "") return false;
        var way = blow.Way.Slide(Up);
        way = way.IsZeroApprox() ? Vector3.Zero : way.Normalized();
        if (way.Dot(Facing) > 0.4f) return false;
        if (!lands) return true;
        if (way != Vector3.Zero) Facing = -way;
        if (blow.Kind == Harm.Directed)
        {
            PlayOnce(ShockerData.Parries);
            Motion.Snap(Action);
            ActionTime = Answers;
        }
        ++Parries;
        Sounds?.Play("punch_blocked", 0.9f, 3);
        Pads.Shake(0.3f, 0.2f, 0.1f);
        City?.Life?.Flash(Impacts, Models.Impacts.Blocked, GlobalPosition + Up * 1.2f + Onward * 0.55f);
        return true;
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
        string name = off > 135f ? ShockerData.FlipsBack : off > 38f ? angle > 0f ? ShockerData.RollsLeft : ShockerData.RollsRight : gap.Length() < Across ? ShockerData.FlipsOver : "";
        if (name == "" || Repertoire.FirstOrDefault(a => a.Name == name) is not { } dodge || City?.Life?.Seek(Middle, gap.Normalized(), false).Mark is not { Alive: true } mark) return false;
        Facing = gap.Normalized();
        return Begin(dodge, mark, direction);
    }

    private protected override void Starts(Attack attack)
    {
        base.Starts(attack);
        _soars = false;
        (_guarding, _evading) = (false, attack.Damage <= 0f);
        if (attack.Name == ShockerData.Shoves) Sounds?.Play("shocker_blast", 0.9f, 3);
        else if (attack.Damage > 0f) Cheers("shocker_exerts", 0.15f);
    }

    private protected override void Runs(Attack attack, float before, float now, bool landed)
    {
        _evading = attack.Damage <= 0f && now < Untouched;
        if (attack.Name == ShockerData.Shoves && before < 0.09f && now >= 0.09f) Tell(TellsShove, Middle + Onward * 3f);
        if (!landed || attack.Style != Style.Heavy) return;
        City?.Life?.Flash(Impacts, ShockerEffects.Hits, Middle + Onward * 0.95f + Up * 0.25f);
        if (attack.Name != ShockerData.Shoves) Sounds?.Play("shocker_blast", 0.6f, 3);
        Pads.Shake(0.5f, 0.8f, 0.15f);
    }

    private protected override void Ends(Attack attack) => _evading = false;

    private protected override bool Takes(Attack attack, IMark mark, float amount)
    {
        if (City?.Life?.Beaten(mark) == true) return true;
        if (ShockerData.Force(attack.Name) is not { } force) return false;
        var push = Onward * force.X + Up * force.Y;
        mark.Struck(new Blow(amount, Harm.Directed, push.Slide(Up).Normalized(), "Enter_Prop_Physics", "", attack.Radius, true, attack) { Count = Combat.Blow.Next(), Binds = Ties, Push = GameSpace.ToGodot(push) });
        return true;
    }
}
