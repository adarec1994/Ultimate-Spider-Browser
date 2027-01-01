using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Gangster : Gunner
{
    private const float HatchetHarm = 12f, HatchetSwift = 32f, RoundHarm = 3f, BoomHarm = 22f, BoomWide = 4f, SlamHarm = 20f, SlamWide = 4.4f, SlamAt = 0.56f, DashHarm = 14f, DashSwift = 27f, DashLasts = 0.34f, Throwing = 34f;
    private static readonly float[] Pauses = [0.55f, 0.09f, 1.1f], Rests = [3.5f, 5f, 3f];
    private static readonly (float Frees, float Lasts)[] Throws = [(0.27f, 0.5f), (0f, 0f), (0.32f, 0.58f)];
    private static readonly AimedClip?[] s_aims = new AimedClip?[3];

    private readonly List<BoneAttachment3D> _melee = [];
    private readonly List<Node> _trails = [];
    private GameAssets? _assets;
    private RhinoEffects? _quakes;
    private float _heat, _rest, _slam = -1f, _dash;
    private bool _throws, _freed, _fan, _even;
    private Vector3 _dashWay;
    private IMark? _quarry;

    internal GangPost Post { get; set; }
    public string Rank => Post.ToString();
    public bool Rested => _rest <= 0f;
    public bool Dashing => _dash > 0f;
    public int Specials { get; private set; }
    public int Explosions { get; private set; }
    public int Hatchets { get; private set; }
    public int Cutting { get; private set; }

    private GangData.Hand Own => GangData.Hands[(int)Post];
    private bool Hurler => Post != GangPost.Lieutenant;
    private protected override (string Owner, string Name) Weapon => Own.Shot;
    private protected override string Shoots => Own.Shoots;
    private protected override bool Keeps => true;
    private protected override float Pause => Pauses[(int)Post];
    private protected override float Loose => Hurler ? 0f : 0.0045f;
    private protected override float Held => Hurler ? 1f : base.Held;
    private protected override float Sprint => Own.Runs;
    private protected override float Stroll => Own.Walks;
    private protected override (float Run, float Walk, float Strafe) Strides => Own.Strides;
    internal override bool Feared => City?.Story is { Hunts: true };
    protected override bool Evades => base.Evades || _dash > 0f;

    private protected override string Moveset
    {
        get
        {
            string shot = Post switch { GangPost.Thug => "HATCHET", GangPost.Boss => "GRENADE", _ => "SHOOT" }, extra = Post switch { GangPost.Thug => "THREE HATCHETS", GangPost.Boss => "BLADE DASH", _ => "GROUND SLAM" };
            return (Pads.InUse ? $"\"V\" AIM     \"C\" {shot}" : $"\"C\" AIM     \"V\" {shot}") + $"     \"Q\" STRIKE     \"E\" KICK     \"F\" THROW, BLOCK     \"G\" {extra}";
        }
    }

    internal override void Equip(GameAssets assets, GameEntry home, Skeleton3D rig, MoveSet moves, ShieldEffects effects, GameEntry gang)
    {
        _assets = assets;
        base.Equip(assets, home, rig, moves, effects, gang);
        _melee.AddRange(GangData.Carry(assets, home, Post, rig));
        if (Post == GangPost.Lieutenant && assets.TryGet($"game://packs/pc/{HeroRole.Rhino.Pack}.PCPACK", out var rhino)) _quakes = new RhinoEffects(assets, rhino);
    }

    internal override void Clothe(GameAssets assets, HeroCostume suit)
    {
        if (_home is not { } home || home.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(Own.Model)) is not { } model || GangData.Dressed(assets, home, suit) is not { } outfit) return;
        Wardrobe.Wear(assets, model, GetNode<MeshInstance3D>("Visual/Skeleton3D/Geometry"), Wardrobe.AllPictures(assets, home, model), outfit, suit.Cut);
        Worn = suit.Title;
    }

    public string Worn { get; private set; } = "";

    public override void _Input(InputEvent input)
    {
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && Binds.Read(input) is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            if (input.IsPressed()) Special();
            return;
        }
        base._Input(input);
    }

    private void Stops()
    {
        (_throws, _freed, _fan, _slam, _dash, _quarry) = (false, false, false, -1f, 0f, null);
        Trails(false);
    }

    protected override void Interrupted()
    {
        base.Interrupted();
        Stops();
    }

    private protected override void Renew()
    {
        Stops();
        (_heat, _rest) = (0f, 0f);
        base.Renew();
    }

    private protected override void Starts(Attack attack)
    {
        Stops();
        base.Starts(attack);
    }

    private protected override string Evasion(float angle, float off, float gap) => !Hurler ? base.Evasion(angle, off, gap) :
        off > 135f ? GangData.FlipsBack : off > 38f ? angle > 0f ? GunnerData.RollsLeft : GunnerData.RollsRight : gap < 4.4f ? GangData.FlipsOver : "";

    private protected override void Shoot(Arm gun, GameEntry home, Vector3 from, Vector3 way, IMark? mark)
    {
        if (Hurler)
        {
            Winds(mark, false);
            return;
        }
        way = Strays(way, Mathf.Lerp(0.005f, 0.045f, _heat) * (Sighting ? 0.7f : 1.2f));
        _heat = MathF.Min(1f, _heat + 0.08f);
        City?.Life?.HeroFires(gun, home, _gun, from, way, new Blow(RoundHarm, Harm.Shot, way, "Wounded_Upper", "", 0.3f, true) { Binds = Ties }, 0f, null);
        if (_even = !_even) Tell(TellsShot, Meets(from, from + way * Farthest) ?? from + way * Farthest);
        Pads.Shake(0.25f, 0.1f, 0.05f);
        if (Random.Shared.Next(90) == 0) Sounds?.Say("boast", "2", "1");
    }

    private static Vector3 Strays(Vector3 way, float by)
    {
        var side = way.Cross(MathF.Abs(way.Y) > 0.98f ? Vector3.Right : Up).Normalized();
        float round = Random.Shared.NextSingle() * MathF.Tau, off = MathF.Sqrt(Random.Shared.NextSingle()) * by;
        return (way + (side * MathF.Cos(round) + side.Cross(way) * MathF.Sin(round)) * off).Normalized();
    }

    private void Winds(IMark? mark, bool fan)
    {
        (_throws, _freed, _fan, _quarry, _aimTime) = (true, false, fan, mark, 0f);
        _aims = MathF.Max(_aims, Lingers);
        Tell(TellsWinds, Middle);
    }

    private void Frees()
    {
        _freed = true;
        if (GetParent() is not { } world) return;
        var from = Muzzle;
        var goal = _quarry is { Around: true } mark ? mark.Place + Up * 0.15f + (City?.Life?.Drift(mark) ?? Vector3.Zero) * MathF.Min(0.6f, mark.Place.DistanceTo(from) / HatchetSwift) : Meets(from, Target(from)) ?? Target(from);
        if ((goal - from).Length() > Throwing) goal = from + (goal - from).Normalized() * Throwing;
        Sounds?.Play("THROW", 1f, 3);
        Pads.Shake(0.25f, 0.2f, 0.08f);
        if (Post == GangPost.Boss)
        {
            world.AddChild(new MercGrenade(this, from, goal));
            Tell(TellsLob, goal);
            return;
        }
        City?.BeginPropAttack();
        for (int i = _fan ? -1 : 0; i <= (_fan ? 1 : 0); ++i)
        {
            ++Hatchets;
            var to = from + (goal - from).Rotated(Up, i * 0.2f);
            world.AddChild(new ThrownHatchet(this, from, to));
            Tell(TellsHatchet, to);
        }
        if (Random.Shared.Next(12) == 0) Sounds?.Say("boast", "2", "1");
    }

    private protected override void Points(float dt)
    {
        if (!Hurler)
        {
            base.Points(dt);
            return;
        }
        if (_sight == null) return;
        if (!Aiming && !_throws)
        {
            if (_mark != null) Lowers();
            _sight.Follow(null, 0f, 0f);
            return;
        }
        if (_sights) _way = (Target(Eyes) - Eyes).Normalized();
        else if (!_throws) Seeks();
        else if (_quarry is { Around: true } mark) _way = (mark.Place + Up * 0.15f - Eyes).Normalized();
        var level = _way.Slide(Up);
        level = level.LengthSquared() < 1e-3f ? Onward : level.Normalized();
        if (IsOnFloor()) Facing = Turn(Onward, level, Up, dt, 18f, 0.9998f);
        if (!_throws)
        {
            _sight.Follow(null, 0f, 0f);
            return;
        }
        string clip = Own.Entity.ToLowerInvariant() + "_own_" + GangData.Hurls;
        _sight.Follow(s_aims[(int)Post] ??= new AimedClip(clip, clip, clip, clip, 0f, 0f, 0f, 0f), 0f, 0f);
        bool still = IsOnFloor() && Velocity.Slide(Up).Length() < 1f;
        _sight.Legs = Mathf.MoveToward(_sight.Legs, still ? 1f : 0f, dt / 0.12f);
        float round = Math.Clamp(Onward.SignedAngleTo(level, Up), -1.2f, 1.2f), high = MathF.Asin(Math.Clamp(_way.Y, -0.8f, 0.8f)) * 0.7f;
        var rig = Rig.Basis.Orthonormalized();
        _sight.Further = (rig.Inverse() * new Basis(Up, round) * new Basis(Vector3.Right, high) * rig).Orthonormalized();
    }

    private protected override void Shown()
    {
        bool strikes = CurrentAttack is { Damage: > 0f } || _guarding, shows = Hurler ? _throws && !_freed : !strikes && _slam < 0f && (Afar == null ? Aiming : _told > 0f);
        if (_gun != null) _gun.Visible = shows;
        for (int i = 0; i < _melee.Count; ++i) _melee[i].Visible = Post == GangPost.Thug || i > 0 || !shows;
    }

    internal override Node3D? Shell()
    {
        if (_assets is not { } assets || _home is not { } home) return base.Shell();
        var shell = new Node3D();
        if (_pistol?.Model is { } model) shell.AddChild(assets.Build(model, out _, out _, animate: false));
        if (GameEffect.Create(assets, home.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash("FX_GG_FIREBALL")), quiet: true) is { } fire)
        {
            fire.Kept = true;
            shell.AddChild(fire);
        }
        return shell;
    }

    internal Node3D? Hatchet() => _pistol?.Model is { } model && _assets is { } assets ? assets.Build(model, out _, out _, animate: false) : null;

    internal float Loud(Vector3 at) => Math.Clamp(1.25f - at.DistanceTo(City?.ActiveHero?.GlobalPosition ?? Middle) / 90f, 0.15f, 1f);

    internal override void Explodes(Vector3 at)
    {
        ++Explosions;
        Effects?.Show(GetParent(), ShieldEffects.Booms, at);
        Tell(TellsBoom, at);
        City?.Life?.Blasts(at, BoomWide, BoomHarm);
        City?.Life?.ReportDanger(at);
        Sounds?.Play("EXPLODE", Loud(at), 3);
        if (at.DistanceTo(Middle) < 16f) Shake(0.07f, 12f, 0.3f);
        Pads.Shake(0.5f, 0.7f, 0.2f);
    }

    internal override void Bounces(Vector3 at) => Sounds?.Play("BOUNCE", Loud(at), 2);

    internal bool Chops(Vector3 from, Vector3 to)
    {
        if (Strikes("GANG_HATCHET", HatchetHarm, "Wounded_Big_Left", from, to, 0.45f, false) <= 0) return false;
        ++Cutting;
        Sounds?.Play("EXPLODE", Loud(to), 3);
        City?.Life?.ReportDanger(to);
        Pads.Shake(0.25f, 0.2f, 0.08f);
        return true;
    }

    internal void Sticks(Vector3 at, bool ghost)
    {
        Sounds?.Play("EXPLODE", Loud(at) * 0.8f, 3);
        if (ghost) return;
        City?.Life?.Blasts(at, 0.3f, HatchetHarm * 0.6f);
        City?.Life?.Flash(Impacts, Models.Impacts.Blocked, at);
    }

    public void Special()
    {
        if (_rest > 0f || Stricken || Down || _guarding || CurrentAttack != null || _holds > 0f || _throws || _pistol == null) return;
        if (Post == GangPost.Lieutenant && !IsOnFloor()) return;
        _rest = Rests[(int)Post];
        ++Specials;
        switch (Post)
        {
            case GangPost.Thug:
                if (!Aiming) Seeks();
                _refire = MathF.Max(_refire, 0.7f);
                Winds(Sighting ? Aimed() : _mark is { Around: true } ? _mark : null, true);
                break;
            case GangPost.Lieutenant:
                Lowers();
                (_slam, _holds) = (0f, 1.05f);
                PlayOnce(GangData.Slams);
                Sounds?.Say("rush_attack", "2", "1");
                break;
            default:
                var way = Pushed is var push && push != Vector3.Zero ? push.Slide(Up).Normalized() : Onward;
                if (Nearest(9f) is { } foe && (foe - Middle).Slide(Up) is var gap && !gap.IsZeroApprox() && gap.Normalized().Dot(way) > 0.6f) way = gap.Normalized();
                Lowers();
                (_dash, _dashWay, Facing) = (DashLasts, way, way);
                PlayOnce(GangData.Dashes);
                ActionTime = DashLasts;
                City?.BeginPropAttack();
                Sounds?.Play("whoosh", 1f, 2);
                Pads.Shake(0.4f, 0.3f, 0.2f);
                Trails(true);
                Tell(TellsDash, Middle);
                break;
        }
    }

    private void Trails(bool on)
    {
        foreach (var old in _trails) if (IsInstanceValid(old)) old.QueueFree();
        _trails.Clear();
        if (!on) return;
        foreach (var blade in _melee)
        {
            var tip = new Node3D { Position = new Vector3(0f, 0f, 0.45f) };
            blade.AddChild(tip);
            tip.AddChild(new BladeTrail(tip, 0.3f));
            _trails.Add(tip);
        }
    }

    private void Slams()
    {
        var spot = GlobalPosition + Onward * 1.2f;
        var at = Ground(spot)?.Position ?? spot;
        Strikes("GANG_SLAM", SlamHarm, "Enter_Prop_Physics", at + Up * 0.3f, at + Up * 1.1f, SlamWide, true, 9f);
        City?.Shake(at, 0f, SlamWide * 1.2f, 1.5f * SlamHarm);
        City?.Life?.Bowls(at + Up * 0.5f, at + Up * 0.5f, SlamWide * 0.7f, Up * 5f, 3f, 0);
        City?.Life?.ReportDanger(at);
        Quakes(at);
        Tell(TellsSlam, at);
        Shake(0.07f, 16f, 0.35f);
        Pads.Shake(0.7f, 1f, 0.3f);
    }

    private Hit? Ground(Vector3 at) => Ray(at + Up * 1.2f, at + Vector3.Down * 2.5f, BoxWorld.Solid);

    private void Quakes(Vector3 at)
    {
        if (GetParent() is not { } world) return;
        _quakes?.Show(world, RhinoEffects.Pounds, at, Ground);
        _quakes?.Show(world, RhinoEffects.Rings + 3, at, Ground);
        Sounds?.Play("rhi_groundslam", Loud(at), 2);
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        if (_dash <= 0f)
        {
            base.GroundAirStep(direction, speed, dt);
            return;
        }
        var before = Middle;
        float drop = IsOnFloor() ? -0.7f : MathF.Max(Velocity.Y, 0f) * 0.5f;
        Velocity = _dashWay * DashSwift + Up * drop;
        if (Strikes("GANG_DASH", DashHarm, "Enter_Prop_Physics", before - _dashWay * 0.3f, before + _dashWay * (0.9f + DashSwift * dt), 0.95f, false, 7f) > 0) ++Cutting;
        if ((_dash -= dt) > 0f) return;
        Velocity = _dashWay * Sprint + Up * drop;
        ActionTime = 0f;
        Trails(false);
    }

    private protected override void Apart(float dt)
    {
        _heat = MathF.Max(0f, _heat - 0.5f * dt);
        _rest -= dt;
        if (Stricken || Down || Underwater)
        {
            if (_throws || _slam >= 0f || _dash > 0f) Stops();
            return;
        }
        if (_throws)
        {
            var (frees, lasts) = Throws[(int)Post];
            if (!_freed && _aimTime >= frees) Frees();
            if (_aimTime >= lasts) _throws = false;
        }
        if (_slam < 0f) return;
        float was = _slam;
        _slam += dt;
        if (was < SlamAt && _slam >= SlamAt) Slams();
        if (_slam > 1.05f) _slam = -1f;
    }
}

internal sealed partial class ThrownHatchet(Gangster owner, Vector3 from, Vector3 goal, bool ghost = false) : Node3D
{
    private const float Swift = 32f, Spins = 19f, Falls = 7f, Lasts = 3f, Stays = 5f;
    private Vector3 _speed;
    private float _age, _stuck = -1f;
    private Node3D? _shape;
    private BladeTrail? _trail;

    public override void _Ready()
    {
        TopLevel = true;
        ProcessMode = ProcessModeEnum.Pausable;
        GlobalPosition = from;
        var gap = goal - from;
        float time = MathF.Max(0.02f, gap.Length() / Swift);
        _speed = gap / time + Vector3.Up * (0.5f * Falls * time);
        if (!_speed.IsZeroApprox()) LookAt(from + _speed, MathF.Abs(_speed.Normalized().Y) > 0.98f ? Vector3.Right : Vector3.Up);
        if ((_shape = owner.Hatchet()) is { } shape) AddChild(shape);
        AddChild(_trail = new BladeTrail(this, 0.22f));
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (!IsInstanceValid(owner) || !owner.IsInsideTree() || _stuck < 0f && (_age += dt) > Lasts || _stuck >= 0f && (_stuck += dt) > Stays)
        {
            QueueFree();
            return;
        }
        if (_stuck >= 0f) return;
        _speed += Vector3.Down * (Falls * dt);
        var next = GlobalPosition + _speed * dt;
        var wall = owner.Bars(GlobalPosition, next);
        var end = wall?.Position ?? next;
        if (!ghost && owner.Chops(GlobalPosition, end) || ghost && owner.City?.Life?.Along(GlobalPosition, end, 0.35f) != null)
        {
            QueueFree();
            return;
        }
        if (wall is { } hit)
        {
            GlobalPosition = hit.Position + hit.Normal * 0.08f;
            _stuck = 0f;
            _trail?.QueueFree();
            owner.Sticks(GlobalPosition, ghost);
            return;
        }
        GlobalPosition = next;
        _shape?.RotateObjectLocal(Vector3.Right, -Spins * dt);
    }
}
