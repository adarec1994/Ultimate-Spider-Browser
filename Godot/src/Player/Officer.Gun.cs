using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Officer
{
    private const float Sighted = 70f, CarSight = 50f, Lingers = 0.9f, Refire = 0.3f, Raises = 0.16f, PistolHarm = 7f, Levelled = 0.5f, FurthestRound = 1.45f, Farthest = 130f;
    private const ulong Brief = 13;
    private const float Watches = 9f, Answers = 0.6f, Close = 6.5f, Untouched = 0.6f, CuffReach = 2.6f;
    private const float Beside = 0.62f, Above = 0.62f, Behind = 1.75f, Turns = 2.6f, Nods = 1.7f, Highest = 1.1f, Lowest = -1.05f, Keen = 0.45f;
    private const int OnPad = 4;

    private readonly List<(Vector3 Place, float Radius)> _threats = [];
    private Arm? _pistol;
    private GameEntry? _home;
    private MoveSet? _moves;
    private BoneAttachment3D? _gun, _stick;
    private PoseAim? _sight;
    private Reticle? _reticle;
    private float _aims, _aimTime, _refire, _pitch, _turn, _seen;
    private bool _guarding, _evading, _sights, _fires, _held;
    private ulong? _grabbing;
    private IMark? _mark;
    private Vector3 _way = Vector3.Forward;

    private protected override PoseAim? Sight => _sight;
    public bool Sighting => _sights;
    public new bool Aiming => _aims > 0f || _sights;
    public bool Armed => _gun is { Visible: true };
    public int Shots { get; private set; }
    public int Collared { get; private set; }
    public bool Guarding => _guarding;
    public int Parries { get; private set; }

    internal void Equip(GameAssets assets, GameEntry home, Skeleton3D rig, MoveSet moves, ShieldEffects effects, GameEntry gang)
    {
        (_home, _moves, Effects) = (home, moves, effects);
        if (MoveSet.Named(assets, home, 56, OfficerData.Name) is { } table)
            _pistol = Arm.Read(home, table.ReadBytes(1 << 20), assets.Mount.HashNames).FirstOrDefault(a => a.Name.Equals("cop_pistol", StringComparison.OrdinalIgnoreCase));
        if (_pistol is { } pistol) _gun = Hang("Pistol", pistol);
        if (MoveSet.Named(assets, gang, 56, "GANG_FTB_BASE") is { } other &&
            Arm.Read(gang, other.ReadBytes(1 << 20), assets.Mount.HashNames).FirstOrDefault(a => a.Name.Equals("fou_tonfa", StringComparison.OrdinalIgnoreCase)) is { } tonfa) _stick = Hang("Nightstick", tonfa);
        rig.AddChild(_sight = new PoseAim(rig.GetParent().GetNode<AnimationPlayer>("AnimationPlayer"), () => _aimTime) { Above = rig.FindBone("spine"), Seamless = true, Legs = 0f });

        BoneAttachment3D? Hang(string name, Arm arm)
        {
            if (arm.Model is not { } model || Joint(rig, arm.Bone) is not (>= 0 and var joint)) return null;
            var held = new BoneAttachment3D { Name = name, BoneName = rig.GetBoneName(joint), Visible = false };
            held.AddChild(assets.Build(model, out _, out _, animate: false));
            rig.AddChild(held);
            return held;
        }
    }

    private static int Joint(Skeleton3D rig, string name) => rig.FindBone(ClipSignal.BoneName(name)) is >= 0 and var bone ? bone : rig.FindBone(name.ToLowerInvariant());

    private void Lowers()
    {
        (_aims, _mark, _sights) = (0f, null, false);
        _sight?.Follow(null, 0f, 0f);
    }

    private void ArmStep(float dt)
    {
        _aims -= dt;
        _refire -= dt;
        _aimTime = MathF.Min(Levelled, _aimTime + dt);
        if ((Stricken || Down || Underwater) && Aiming) Lowers();
        Shown();
    }

    private void Shown()
    {
        bool strikes = CurrentAttack is { Damage: > 0f } || _guarding;
        if (_gun != null) _gun.Visible = Afar == null ? Aiming && !strikes : _told > 0f && !strikes;
        if (_stick != null) _stick.Visible = strikes;
    }

    public override void _Input(InputEvent input)
    {
        var read = Binds.Read(input);
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && read is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            if (input.IsPressed()) CarKey();
            return;
        }
        if (!Driving && !Deaf && !Frozen && !RaceLocked && !Frontend.ChatBox.Writes && read is InputEventJoypadButton { ButtonIndex: JoyButton.Y, Pressed: true } && ByCar)
        {
            CarKey();
            return;
        }
        if (Driving && !Deaf && !Frontend.ChatBox.Writes && read is InputEventKey or InputEventJoypadButton && Dashboard(read)) return;
        base._Input(input);
        if (_grabbing is not { } since || read is not (InputEventKey { Pressed: false, PhysicalKeycode: Key.F or Key.Shift } or InputEventJoypadButton { Pressed: false, ButtonIndex: JoyButton.B })) return;
        _grabbing = null;
        if (IsOnFloor() && Engine.GetPhysicsFrames() - since <= Brief) Tap(MoveTree.Grab);
    }

    private bool WantsSights => (Controls.Swing & ~OnPad) != 0 || (Controls.Shot & OnPad) != 0;
    private bool WantsFire => (Controls.Shot & ~OnPad) != 0 || (Controls.Swing & OnPad) != 0;

    private void Arms(float dt)
    {
        bool fire = WantsFire, pulled = fire && !_held;
        _held = fire;
        if (CurrentAttack != null || _guarding || _pistol == null || _holds > 0f)
        {
            Lowers();
            return;
        }
        bool sights = WantsSights || _forced;
        if (sights && !_sights) TakesAim();
        _sights = sights;
        if (pulled || fire && _sights && _refire <= 0f || _fires) Fires();
        Points(dt);
    }

    private void TakesAim()
    {
        (_turn, _pitch, _seen) = (Yaw, Math.Clamp(Pitch * 0.25f, Lowest, Highest), 0f);
        if (!Aiming) _refire = MathF.Max(_refire, Raises);
        if (City?.Life?.InSight(Eyes, Gaze, Sighted) is not { } mark) return;
        var way = (mark.Place + Up * 0.25f - Eyes).Normalized();
        if (way.Dot(Gaze) < (Pads.InUse ? 0.9f : 0.985f)) return;
        (_turn, _pitch) = (MathF.Atan2(-way.X, -way.Z), Math.Clamp(MathF.Asin(way.Y), Lowest, Highest));
    }

    private protected override Transform3D? Views(float dt)
    {
        if (Driving) return CarView(dt);
        _seen = Mathf.MoveToward(_seen, _sights ? 1f : 0f, dt / 0.18f);
        _reticle?.Show(_sights && City?.ActiveHero == this, _sights && Aimed() != null);
        if (!_sights && _seen <= 0f) return null;
        if (_sights)
        {
            float keen = Aimed() != null && Pads.InUse ? Keen : 1f;
            _turn -= Looked.X * Turns * keen * dt;
            _pitch = Math.Clamp(_pitch - Looked.Y * Nods * keen * dt, Lowest, Highest);
        }
        var turned = Basis.FromEuler(new Vector3(_pitch, _turn, 0f));
        var neck = Middle + Up * Above;
        var side = neck + turned.X * Beside;
        if (Ray(neck, side + turned.X * 0.2f, BoxWorld.Solid) is { } near) side = near.Position - turned.X * 0.2f;
        var from = side + turned.Z * Behind;
        if (Ray(side, from + turned.Z * 0.2f, BoxWorld.Solid) is { } wall) from = wall.Position - turned.Z * 0.2f;
        return new Transform3D(turned, from);
    }

    private protected override float Blends => Driving ? _sightly : _seen;

    private Vector3 Eyes => Middle + Up * 0.45f;
    internal Vector3 Muzzle => _gun is { } gun && gun.IsInsideTree() && _pistol != null ? gun.GlobalTransform * GameSpace.ToGodot(_pistol.Start) : Eyes + _way * 0.6f;

    private IMark? Aimed() => City?.Life?.InLine(Camera.GlobalPosition + Gaze * Behind, Gaze, Sighted, 0.45f);

    private Vector3 Target(Vector3 from)
    {
        var eye = Camera.GlobalPosition + Gaze * (_sights ? Behind : 5f);
        var spot = Ray(eye, eye + Gaze * Farthest, BoxWorld.Solid | BoxWorld.Fixture)?.Position ?? eye + Gaze * Farthest;
        return (spot - from).Dot(Gaze) > 0.5f ? spot : from + Gaze * 20f;
    }

    public void Fire() => _fires = true;
    public void Sights(bool on) => (_forced, _sights) = (on, on);
    private bool _forced;

    private void Fires()
    {
        if (!Aiming)
        {
            _refire = MathF.Max(_refire, Raises);
            Seeks();
        }
        _aims = MathF.Max(_aims, Lingers);
        _fires = true;
        if (_refire > 0f || _pistol is not { } gun || _home is not { } home) return;
        _fires = false;
        _refire = Refire;
        _aimTime = 0f;
        ++Shots;
        var mark = _sights ? Aimed() : _mark is { Around: true } ? _mark : null;
        Vector3 from = Muzzle, way;
        if (mark != null)
        {
            var gap = (_sights ? Nearby(mark) : mark.Place + Up * 0.15f) - from;
            if (gun.Streak is { Speed: > 1f } streak && City?.Life is { } life) gap += life.Drift(mark) * MathF.Min(1f, gap.Length() / streak.Speed);
            way = gap.Normalized();
        }
        else way = (Target(from) - from).Normalized();
        City?.Life?.HeroFires(gun, home, _gun, from, way, new Blow(PistolHarm, Harm.Shot, way, "Wounded_Upper", "", 0.3f, true) { Binds = Ties }, 0f, mark);
        Tell(TellsShot, Meets(from, from + way * Farthest) ?? from + way * Farthest);
        if (_sights) _pitch = Math.Clamp(_pitch + 0.012f, Lowest, Highest);
        Pads.Shake(0.25f, 0.15f, 0.07f);
        if (Random.Shared.Next(9) == 0) Sounds?.Say("officer_shoots", "2", "1");
    }

    private Vector3 Nearby(IMark mark)
    {
        var eye = Camera.GlobalPosition;
        var at = mark.Place;
        var near = eye + Gaze * MathF.Max(1f, (at - eye).Dot(Gaze));
        return at + (near - at).LimitLength(0.35f);
    }

    private void Seeks()
    {
        _mark = City?.Life?.InSight(Eyes, Gaze, Sighted, _mark is { Around: true } ? _mark : null) ?? City?.Life?.Vehicle(Eyes, Gaze, CarSight);
        var way = _mark is { } mark ? mark.Place + Up * 0.15f - Eyes : Gaze;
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
        if (_sights) _way = (Target(Eyes) - Eyes).Normalized();
        else Seeks();
        var level = _way.Slide(Up);
        level = level.LengthSquared() < 1e-3f ? Onward : level.Normalized();
        if (IsOnFloor()) Facing = Turn(Onward, level, Up, dt, 18f, 0.9998f);
        if ((_moves?.Aimed(OfficerData.Shoots) ?? _moves?.Aimed(OfficerData.Shoots.ToLowerInvariant())) is not { } aim) return;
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
        _sight.Further = (rig.Inverse() * new Basis(Up, round + right) * new Basis(Vector3.Right, high - raised) * rig).Orthonormalized();
    }

    internal Vector3? Meets(Vector3 from, Vector3 to)
    {
        var solid = Bars(from, to)?.Position;
        return City?.Life?.Along(from, to, 0.25f) is { } him && (solid is not { } wall || him.DistanceSquaredTo(from) < wall.DistanceSquaredTo(from)) ? him : solid;
    }

    internal Hit? Bars(Vector3 from, Vector3 to) => Ray(from, to, Afar != null ? BoxWorld.Solid | BoxWorld.Fixture : 0);

    private bool Collars()
    {
        if (!IsOnFloor() || _holds > 0f || CurrentAttack != null || City?.Life?.Collars(Middle, CuffReach) is not { } caught) return false;
        Lowers();
        _guarding = false;
        ++Collared;
        Tell(TellsCuffs, caught.Place);
        var ahead = -caught.Ahead.Slide(Up).Normalized();
        var spot = caught.Place - ahead * Brawler.ArrestGap;
        GlobalPosition = new Vector3(spot.X, GlobalPosition.Y, spot.Z);
        Turned(ahead);
        Velocity = Vector3.Zero;
        PlayOnce(OfficerData.Arrests);
        _holds = Motion.Duration(OfficerData.Arrests);
        Sounds?.Say("officer_arrests", "2", "1");
        return true;
    }

    private Vector3? Nearest(float range)
    {
        _threats.Clear();
        City?.Life?.Threats(Middle, range, _threats);
        return _threats.Count == 0 ? null : _threats.MinBy(t => t.Place.DistanceSquaredTo(Middle)).Place;
    }

    protected override void PressGrab()
    {
        if (Collars() || _holds > 0f) return;
        if (Allows("grab")) _grabbing = Engine.GetPhysicsFrames();
    }

    private void KeepGuard(Vector3 direction, float dt)
    {
        _guarding = _grabbing is { } since && Engine.GetPhysicsFrames() - since > Brief / 2 && IsOnFloor() && CurrentAttack == null;
        if (!_guarding) return;
        var way = direction.IsZeroApprox() && Nearest(Watches) is { } enemy ? (enemy - Middle).Slide(Up) : direction;
        if (!way.IsZeroApprox() && Action != OfficerData.Parries) Facing = Turn(Facing, way.Normalized(), Up, dt, 12f, 0.999f);
    }

    private protected override bool Catches(in Blow blow, bool lands)
    {
        if (Driving)
        {
            if (lands) _car?.Hurt(blow.Amount * 1.5f);
            return true;
        }
        if (!_guarding || blow.Paired || blow.Kind != Harm.Directed || blow.Dodge == "") return false;
        var way = blow.Way.Slide(Up);
        way = way.IsZeroApprox() ? Vector3.Zero : way.Normalized();
        if (way.Dot(Facing) > 0.4f) return false;
        if (!lands) return true;
        if (way != Vector3.Zero) Facing = -way;
        PlayOnce(OfficerData.Parries);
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
        string name = off is > 38f and < 142f ? angle > 0f ? OfficerData.RollsLeft : OfficerData.RollsRight : "";
        if (name == "" || Repertoire.FirstOrDefault(a => a.Name == name) is not { } dodge || City?.Life?.Seek(Middle, gap.Normalized(), false).Mark is not { Alive: true } mark) return false;
        Facing = gap.Normalized();
        return Begin(dodge, mark, direction);
    }

    private protected override void Starts(Attack attack)
    {
        base.Starts(attack);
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
        if (OfficerData.Force(attack.Name) is not { } force) return false;
        var push = Onward * force.X + Up * force.Y;
        mark.Struck(new Blow(amount, Harm.Directed, push.Slide(Up).Normalized(), "Enter_Prop_Physics", "", attack.Radius, true, attack) { Count = Combat.Blow.Next(), Binds = Ties, Push = GameSpace.ToGodot(push) });
        return true;
    }
}
