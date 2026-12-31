using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class ShieldAgent
{
    private const float Sighted = 75f, CarSight = 45f, Lingers = 0.8f, Refire = 0.16f, Raises = 0.14f, Reloads = 1.3f, Rests = 3.5f, RifleHarm = 3.5f, Recoil = 0.2f, Levelled = 0.5f, FurthestRound = 1.45f;
    private const float GrenadeHarm = 26f, GrenadeWide = 3.6f, BlastHarm = 16f, BlastWide = 5.5f, Bounds = 10f;
    private const ulong Brief = 13;
    private const float Watches = 9f, Answers = 0.6f, Close = 6.5f, Across = 4.4f, Untouched = 0.6f;

    private readonly List<(Vector3 Place, float Radius)> _threats = [];
    private Arm? _rifle;
    private GameEntry? _home;
    private MoveSet? _moves;
    private BoneAttachment3D? _gun;
    private PoseAim? _sight;
    private float _aims, _aimTime, _refire, _reload, _rests;
    private bool _guarding, _evading;
    private ulong? _grabbing;
    private IMark? _mark;
    private Vector3 _way = Vector3.Forward;

    private protected override PoseAim? Sight => _sight;
    public bool Aiming => _aims > 0f;
    public bool Armed => _gun is { Visible: true };
    public int Shots { get; private set; }
    public int Grenades { get; private set; }
    public int Explosions { get; private set; }
    public int Blasts { get; private set; }
    public bool Guarding => _guarding;
    public int Parries { get; private set; }

    internal void Equip(GameAssets assets, GameEntry home, Skeleton3D rig, MoveSet moves, ShieldEffects effects)
    {
        (_home, _moves, Effects) = (home, moves, effects);
        if (MoveSet.Named(assets, home, 56, ShieldData.Arsenal) is { } table)
            _rifle = Arm.Read(home, table.ReadBytes(1 << 20), assets.Mount.HashNames).FirstOrDefault(a => a.Name.Equals(ShieldData.Rifle, StringComparison.OrdinalIgnoreCase));
        if (_rifle is { Model: { } model } rifle && Joint(rig, rifle.Bone) is >= 0 and var joint)
        {
            _gun = new BoneAttachment3D { Name = "Rifle", BoneName = rig.GetBoneName(joint) };
            _gun.AddChild(assets.Build(model, out _, out _, animate: false));
            rig.AddChild(_gun);
        }
        _back = Joint(rig, "BIP01 SPINE2");
        if (_back >= 0) _bind = rig.GetBoneGlobalRest(_back).AffineInverse();
        rig.AddChild(_sight = new PoseAim(rig.GetParent().GetNode<AnimationPlayer>("AnimationPlayer"), () => _aimTime) { Above = rig.FindBone("spine"), Seamless = true, Legs = 0f });
    }

    private static int Joint(Skeleton3D rig, string name) => rig.FindBone(ClipSignal.BoneName(name)) is >= 0 and var bone ? bone : rig.FindBone(name.ToLowerInvariant());

    private void Lowers()
    {
        (_aims, _mark) = (0f, null);
        _sight?.Follow(null, 0f, 0f);
    }

    private void ArmStep(float dt)
    {
        _aims -= dt;
        _refire -= dt;
        _reload -= dt;
        _rests -= dt;
        _aimTime = MathF.Min(Levelled, _aimTime + dt);
        if ((Stricken || Down || Underwater) && Aiming) Lowers();
    }

    public override void _Input(InputEvent input)
    {
        var read = Binds.Read(input);
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && !Led && read is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            if (input.IsPressed()) Erupts();
            return;
        }
        base._Input(input);
        if (_grabbing is not { } since || read is not (InputEventKey { Pressed: false, PhysicalKeycode: Key.F or Key.Shift } or InputEventJoypadButton { Pressed: false, ButtonIndex: JoyButton.B })) return;
        _grabbing = null;
        if (IsOnFloor() && Engine.GetPhysicsFrames() - since <= Brief) Tap(MoveTree.Grab);
    }

    public void Erupts()
    {
        if (_rests > 0f || Stricken || Down || Underwater || _guarding || CurrentAttack != null || Health.Gone) return;
        _rests = Rests;
        ++Blasts;
        Lowers();
        var at = GlobalPosition + Up * 0.4f;
        Strikes("SHIELD_JETS", BlastHarm, "Enter_Prop_Physics", at, at + Up * 0.8f, BlastWide, true, 11f);
        City?.Life?.Bowls(at, at + Up * 0.6f, BlastWide * 0.7f, Up * 7f, 4f, 10);
        City?.Shake(at, 0f, BlastWide, 45f);
        City?.Life?.ReportDanger(at);
        City?.Life?.Flash(Impacts, ShieldEffects.Bursts, GlobalPosition + Up * 0.2f);
        Sounds?.Play("shield_blast", 0.9f, 2);
        if (Afar == null) Shake(0.08f, 13f, 0.35f);
        Pads.Shake(0.7f, 0.9f, 0.25f);
        Air.Begin(JumpType.FastSwing);
        Velocity = Velocity.Slide(Up) + Up * Bounds;
        (_jets, _aloft, _thrown) = (true, Waits, 0.3f);
        ActionTime = 0f;
    }

    private void Arms(bool both, float dt)
    {
        if (CurrentAttack != null || _guarding || _rifle == null)
        {
            Lowers();
            return;
        }
        if (both && _reload <= 0f) Lobs();
        else if (Controls.Shot != 0 && !both) Fires();
        Points(dt);
    }

    private void Readies()
    {
        if (!Aiming) _refire = MathF.Max(_refire, Raises);
        _aims = Lingers;
    }

    private Vector3 Eye => Middle + Up * 0.4f;
    internal Vector3 Muzzle => _gun is { } gun && gun.IsInsideTree() && _rifle != null ? gun.GlobalTransform * GameSpace.ToGodot(_rifle.Start) : Eye + _way * 0.6f;

    private Vector3? Sighting(Vector3 from) =>
        Ray(Camera.GlobalPosition + Gaze * 5f, Camera.GlobalPosition + Gaze * 140f) is { } seen && (seen.Position - from).Normalized() is var toward && toward.Dot(Gaze) > 0.7f ? toward : null;

    private void Fires()
    {
        Readies();
        if (_refire > 0f || _rifle is not { } gun || _home is not { } home) return;
        _refire = Refire;
        _aimTime = Recoil;
        ++Shots;
        Vector3 from = Muzzle, way = _way;
        if (_mark is { Around: true } mark)
        {
            var gap = mark.Place + Up * 0.15f - from;
            if (gun.Streak is { Speed: > 1f } streak && City?.Life is { } life) gap += life.Drift(mark) * MathF.Min(1f, gap.Length() / streak.Speed);
            if (gap.Normalized().Dot(_way) > 0.5f) way = gap.Normalized();
        }
        else way = Sighting(from) ?? way;
        City?.Life?.HeroFires(gun, home, _gun, from, way, new Blow(RifleHarm, Harm.Shot, way, "Wounded_Upper", "", 0.35f, true) { Binds = Ties }, 0f, _mark);
        Tell(TellsShot, Meets(from, from + way * Farthest) ?? from + way * Farthest);
        Pads.Shake(0.15f, 0.05f, 0.06f);
    }

    private void Lobs()
    {
        if (GetParent() is not { } world) return;
        if (!Aiming)
        {
            Seeks();
            Turned(_way.Slide(Up) is var level && level.LengthSquared() > 1e-3f ? level.Normalized() : Onward);
        }
        _aims = Lingers;
        (_reload, _refire, _aimTime) = (Reloads, 0.35f, Recoil);
        ++Grenades;
        City?.BeginPropAttack();
        var from = Muzzle;
        var goal = _mark is { Around: true } mark ? mark.Place + (City?.Life?.Drift(mark) ?? Vector3.Zero) * (mark.Place.DistanceTo(from) / ShieldGrenade.Swift)
            : Ray(Camera.GlobalPosition + Gaze * 5f, Camera.GlobalPosition + Gaze * 90f)?.Position ?? from + _way * 60f;
        world.AddChild(new ShieldGrenade(this, from, goal));
        Tell(TellsGrenade, goal);
        Sounds?.Play("shield_grenade", 1f, 2);
        Pads.Shake(0.5f, 0.4f, 0.14f);
    }

    private void Seeks()
    {
        _mark = City?.Life?.InSight(Eye, Gaze, Sighted, _mark is { Around: true } ? _mark : null) ?? City?.Life?.Vehicle(Eye, Gaze, CarSight);
        var way = _mark is { } mark ? mark.Place + Up * 0.15f - Eye : Gaze;
        if (!way.IsZeroApprox()) _way = way.Normalized();
    }

    private void Points(float dt)
    {
        if (_sight == null) return;
        if (!Aiming)
        {
            if (_mark != null) Lowers();
            _sight.Follow(null, 0f, 0f);
            return;
        }
        Seeks();
        var level = _way.Slide(Up);
        level = level.LengthSquared() < 1e-3f ? Onward : level.Normalized();
        if (IsOnFloor() && Pushed == Vector3.Zero && Velocity.Slide(Up).Length() < 1f) Facing = Turn(Onward, level, Up, dt, 16f, 0.9998f);
        if ((_moves?.Aimed(ShieldData.Shoots) ?? _moves?.Aimed(ShieldData.Shoots.ToLowerInvariant())) is not { } aim) return;
        static float Share(float sine, float least, float span, out float covered)
        {
            float share = span > 0f ? Math.Clamp((sine - least) / span, 0f, 1f) : 0.5f;
            covered = span > 0f ? MathF.Asin(Math.Clamp(least + share * span, -1f, 1f)) : 0f;
            return share;
        }
        float round = Math.Clamp(Onward.SignedAngleTo(level, Up), -FurthestRound, FurthestRound), high = MathF.Asin(Math.Clamp(_way.Y, -1f, 1f));
        float across = Share(-MathF.Sin(round), aim.Leftmost, aim.Sweep, out float right), up = Share(MathF.Sin(high), aim.Lowest, aim.Rise, out float raised);
        _sight.Follow(aim, across, up);
        var rig = Rig.Basis.Orthonormalized();
        var lean = _jets ? Visual.Basis.Orthonormalized().Inverse() * Basis.LookingAt(Onward, Up) : Basis.Identity;
        _sight.Further = (rig.Inverse() * lean * new Basis(Up, round + right) * new Basis(Vector3.Right, high - raised) * rig).Orthonormalized();
    }

    internal Vector3? Meets(Vector3 from, Vector3 to)
    {
        var solid = Bars(from, to)?.Position;
        return City?.Life?.Along(from, to, 0.25f) is { } him && (solid is not { } wall || him.DistanceSquaredTo(from) < wall.DistanceSquaredTo(from)) ? him : solid;
    }

    internal Hit? Bars(Vector3 from, Vector3 to) => Ray(from, to, Afar != null ? BoxWorld.Solid | BoxWorld.Fixture : 0);
    private float Loud(Vector3 at) => Math.Clamp(1.2f - at.DistanceTo(Middle) / 80f, 0.15f, 1f);

    internal void Explodes(Vector3 at)
    {
        ++Explosions;
        City?.Life?.Flash(Impacts, ShieldEffects.Booms, at);
        City?.Life?.Blasts(at, GrenadeWide, GrenadeHarm);
        City?.Life?.ReportDanger(at);
        Sounds?.Play("shield_boom", Loud(at), 3);
        if (at.DistanceTo(Middle) < 16f && Afar == null) Shake(0.08f, 12f, 0.35f);
        Pads.Shake(0.5f, 0.7f, 0.2f);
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
        _guarding = _grabbing is { } since && Engine.GetPhysicsFrames() - since > Brief / 2 && IsOnFloor() && CurrentAttack == null;
        if (!_guarding) return;
        var way = direction.IsZeroApprox() && Nearest(Watches) is { } enemy ? (enemy - Middle).Slide(Up) : direction;
        if (!way.IsZeroApprox() && Action != ShieldData.Parries) Facing = Turn(Facing, way.Normalized(), Up, dt, 12f, 0.999f);
    }

    private protected override bool Catches(in Blow blow, bool lands)
    {
        if (!_guarding || blow.Paired || blow.Kind != Harm.Directed || blow.Dodge == "") return false;
        var way = blow.Way.Slide(Up);
        way = way.IsZeroApprox() ? Vector3.Zero : way.Normalized();
        if (way.Dot(Facing) > 0.4f) return false;
        if (!lands) return true;
        if (way != Vector3.Zero) Facing = -way;
        PlayOnce(ShieldData.Parries);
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
        string name = off > 135f ? ShieldData.FlipsBack : off > 38f ? angle > 0f ? ShieldData.RollsLeft : ShieldData.RollsRight : gap.Length() < Across ? ShieldData.FlipsOver : "";
        if (name == "" || Repertoire.FirstOrDefault(a => a.Name == name) is not { } dodge || City?.Life?.Seek(Middle, gap.Normalized(), false).Mark is not { Alive: true } mark) return false;
        Facing = gap.Normalized();
        return Begin(dodge, mark, direction);
    }

    private protected override void Starts(Attack attack)
    {
        base.Starts(attack);
        if (_jets) Quits();
        (_guarding, _evading) = (false, attack.Damage <= 0f);
        Lowers();
    }

    private protected override void Runs(Attack attack, float before, float now, bool landed)
    {
        _evading = attack.Damage <= 0f && now < Untouched;
        if (landed && attack.Style == Style.Heavy) Pads.Shake(0.4f, 0.6f, 0.12f);
    }

    private protected override void Ends(Attack attack) => _evading = false;

    private protected override bool Takes(Attack attack, IMark mark, float amount)
    {
        if (City?.Life?.Beaten(mark) == true) return true;
        if (ShieldData.Force(attack.Name) is not { } force) return false;
        var push = Onward * force.X + Up * force.Y;
        mark.Struck(new Blow(amount, Harm.Directed, push.Slide(Up).Normalized(), "Enter_Prop_Physics", "", attack.Radius, true, attack) { Count = Combat.Blow.Next(), Binds = Ties, Push = GameSpace.ToGodot(push) });
        return true;
    }
}
