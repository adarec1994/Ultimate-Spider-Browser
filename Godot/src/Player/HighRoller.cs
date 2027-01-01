using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class HighRoller : Gunner
{
    private const float SlugHarm = 7f, RoundHarm = 3f, BoltHarm = 11f, BlastHarm = 32f, BlastWide = 2.4f, ShellHarm = 23f, ShellWide = 4f, ZapHarm = 7f, ZapFar = 10f, Winding = 0.34f, Recoils = 1.15f, Zapping = 0.95f, Thrown = 45f;
    private const int ZapCount = 4;
    private static readonly float[] Pauses = [0.26f, 0.085f, 0.4f], Rests = [3.5f, 2.2f, 4f];

    private BoneAttachment3D? _taser;
    private Arm? _spark, _bolt;
    private ElectroEffects? _volts;
    private float _heat, _rest, _wind = -1f, _zap = -1f;
    private int _zaps;
    private bool _even;
    private IMark? _victim;

    internal GangPost Post { get; set; }
    public string Rank => Post.ToString();
    public string Worn { get; private set; } = "";
    public bool Rested => _rest <= 0f;
    public int Specials { get; private set; }
    public int Explosions { get; private set; }
    public int Blasts { get; private set; }
    public int Sparks { get; private set; }

    private RollerData.Brat Own => RollerData.Brats[(int)Post];
    private protected override (string Owner, string Name) Weapon => Own.Shot;
    private protected override string Shoots => _wind >= 0f ? "gbs_aimedgunshoot" : Own.Shoots;
    private protected override bool Carries => Post != GangPost.Thug;
    private protected override bool Keeps => Post != GangPost.Thug;
    private protected override float Pause => Pauses[(int)Post];
    private protected override float Loose => Post switch { GangPost.Thug => 0.012f, GangPost.Lieutenant => 0.0045f, _ => 0.008f };
    private protected override float Held => _wind >= 0f ? Recoils : base.Held;
    private protected override float Sprint => Own.Runs;
    private protected override float Stroll => Own.Walks;
    private protected override (float Run, float Walk, float Strafe) Strides => (5.4f, 1.31f, 2.3f);
    internal override bool Feared => City?.Story is { Hunts: true };

    private protected override string Moveset
    {
        get
        {
            string extra = Post switch { GangPost.Thug => "TASER", GangPost.Lieutenant => "GRENADE", _ => "ENERGY BLAST" };
            return (Pads.InUse ? "\"V\" AIM     \"C\" SHOOT" : "\"C\" AIM     \"V\" SHOOT") + $"     \"Q\" STRIKE     \"E\" KICK     \"F\" THROW, BLOCK     \"G\" {extra}";
        }
    }

    internal override void Equip(GameAssets assets, GameEntry home, Skeleton3D rig, MoveSet moves, ShieldEffects effects, GameEntry gang)
    {
        base.Equip(assets, home, rig, moves, effects, gang);
        if (Post == GangPost.Thug && (_spark = Fetch(assets, home, Own.Shown.Owner, Own.Shown.Weapon)) is { } spark) _taser = Hang(assets, rig, "Taser", spark);
        if (_spark != null && assets.TryGet($"game://packs/pc/{ElectroData.BarePack}.PCPACK", out var power)) _volts = new ElectroEffects(assets, power, power);
        if (Post == GangPost.Boss) _bolt = Fetch(assets, home, Own.Shot.Owner, "rich_energyblast");
    }

    internal override void Clothe(GameAssets assets, HeroCostume suit)
    {
        if (_home is not { } home || home.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(Own.Model)) is not { } model || GangData.Dressed(assets, home, suit) is not { } outfit) return;
        Wardrobe.Wear(assets, model, GetNode<MeshInstance3D>("Visual/Skeleton3D/Geometry"), Wardrobe.AllPictures(assets, home, model), outfit, suit.Cut);
        Worn = suit.Title;
    }

    public override void _Input(InputEvent input)
    {
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && Binds.Read(input) is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            if (input.IsPressed()) Special();
            return;
        }
        base._Input(input);
    }

    private void Stops() => (_wind, _zap, _zaps, _victim) = (-1f, -1f, 0, null);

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

    private protected override void Shown()
    {
        base.Shown();
        if (_taser == null || _gun == null) return;
        if (_zap >= 0f) _gun.Visible = false;
        _taser.Visible = !_gun.Visible;
    }

    private static Vector3 Strays(Vector3 way, float by)
    {
        var side = way.Cross(MathF.Abs(way.Y) > 0.98f ? Vector3.Right : Up).Normalized();
        float round = Random.Shared.NextSingle() * MathF.Tau, off = MathF.Sqrt(Random.Shared.NextSingle()) * by;
        return (way + (side * MathF.Cos(round) + side.Cross(way) * MathF.Sin(round)) * off).Normalized();
    }

    private void Round(Arm gun, GameEntry home, Node3D? holder, Vector3 from, Vector3 way, float harm, IMark? mark, string reaction = "Wounded_Upper", float blast = 0f, float? far = null) =>
        City?.Life?.HeroFires(gun, home, holder, from, way, new Blow(harm, blast > 0f ? Harm.Blast : Harm.Shot, way, reaction, "", 0.3f, true) { Binds = Ties }, blast, mark, far);

    private protected override void Shoot(Arm gun, GameEntry home, Vector3 from, Vector3 way, IMark? mark)
    {
        switch (Post)
        {
            case GangPost.Lieutenant:
                way = Strays(way, Mathf.Lerp(0.004f, 0.04f, _heat) * (Sighting ? 0.7f : 1.2f));
                _heat = MathF.Min(1f, _heat + 0.07f);
                Round(gun, home, _gun, from, way, RoundHarm, null);
                if (_even = !_even) Tell(TellsShot, Ends(from, way));
                Pads.Shake(0.3f, 0.1f, 0.06f);
                break;
            case GangPost.Boss:
                Round(_bolt ?? gun, home, _gun, from, way, BoltHarm, mark);
                Tell(TellsShot, Ends(from, way));
                Pads.Shake(0.3f, 0.3f, 0.08f);
                break;
            default:
                Round(gun, home, _gun, from, way, SlugHarm, mark);
                Tell(TellsShot, Ends(from, way));
                Pads.Shake(0.25f, 0.15f, 0.07f);
                break;
        }
        if (Random.Shared.Next(Post == GangPost.Lieutenant ? 90 : 14) == 0) Sounds?.Say("boast", "2", "1");
    }

    private Vector3 Ends(Vector3 from, Vector3 way) => Meets(from, from + way * Farthest) ?? from + way * Farthest;

    private Vector3 Nozzle => _taser is { } taser ? taser.GlobalPosition : Middle;

    public void Special()
    {
        if (_rest > 0f || Stricken || Down || _guarding || CurrentAttack != null || _holds > 0f || _wind >= 0f || _zap >= 0f || _pistol == null) return;
        if (Post == GangPost.Thug && !IsOnFloor()) return;
        _rest = Rests[(int)Post];
        ++Specials;
        if (Post == GangPost.Thug)
        {
            if (!Aiming) Seeks();
            _victim = Sighting ? Aimed() : _mark is { Around: true } ? _mark : null;
            if (_victim is { } far && far.Place.DistanceTo(Middle) > ZapFar) _victim = null;
            Lowers();
            if (_victim is { } foe && (foe.Place - Middle).Slide(Up) is var gap && !gap.IsZeroApprox()) Facing = gap.Normalized();
            (_zap, _zaps, _holds) = (0f, 0, Zapping);
            PlayOnce(RollerData.Zaps);
            return;
        }
        if (!Aiming) Seeks();
        _aimTime = 0f;
        if (Post == GangPost.Lieutenant)
        {
            _aims = MathF.Max(_aims, Lingers);
            _refire = MathF.Max(_refire, 0.35f);
            Lobs();
            return;
        }
        _aims = MathF.Max(_aims, MathF.Max(Lingers, Recoils + 0.1f));
        _refire = MathF.Max(_refire, Recoils);
        _wind = 0f;
        Tell(TellsWinds, Middle);
    }

    private (Vector3 From, Vector3 Way, IMark? Mark) Line()
    {
        var from = Muzzle;
        var mark = Sighting ? Aimed() : _mark is { Around: true } ? _mark : null;
        return (from, ((mark != null ? mark.Place + Up * 0.15f : Target(from)) - from).Normalized(), mark);
    }

    private void Lobs()
    {
        if (GetParent() is not { } world) return;
        var (from, way, mark) = Line();
        var goal = mark != null ? mark.Place : Meets(from, from + way * Thrown) ?? from + way * Thrown;
        world.AddChild(new MercGrenade(this, from, goal));
        Sounds?.Play("roller_launch", 1f, 3);
        Tell(TellsLob, goal);
        Pads.Shake(0.4f, 0.5f, 0.1f);
    }

    private void Discharges()
    {
        if (_home is not { } home || _pistol is not { } cannon) return;
        var (from, way, mark) = Line();
        ++Blasts;
        Round(cannon, home, _gun, from, way, BlastHarm, mark, "Enter_Prop_Physics", BlastWide);
        Tell(TellsBlast, Ends(from, way));
        Velocity -= way.Slide(Up) * 3f;
        Shake(0.05f, 14f, 0.25f);
        Pads.Shake(0.8f, 1f, 0.25f);
    }

    private void Sparkles()
    {
        if (_home is not { } home || _spark is not { } spark) return;
        ++_zaps;
        ++Sparks;
        var from = Nozzle;
        var way = _victim is { Around: true } foe && (foe.Place - from).Length() < ZapFar + 2f ? (foe.Place + Up * 0.15f - from).Normalized() : Onward;
        float far = MathF.Min(ZapFar, from.DistanceTo(Ends(from, way)));
        City?.Life?.HeroFires(spark, home, _taser, from, way, new Blow(0f, Harm.Shot, way), 0f, null, far);
        if (City?.Life?.InLine(from - way * 0.4f, way, ZapFar, 0.5f) is { } hit && Bars(from, hit.Place) == null)
            hit.Struck(new Blow(ZapHarm, Harm.Directed, way, _zaps < ZapCount ? "Wounded_Upper" : "Knock_Down_Blow", "", 0.4f, true) { Count = Combat.Blow.Next(), Binds = Ties });
        Arcs(from + way * far);
        Tell(TellsZap, from + way * far);
        Pads.Shake(0.5f, 0.2f, 0.08f);
    }

    private void Arcs(Vector3 at)
    {
        if (_volts is { } volts && GetParent() is { } world) world.AddChild(new ElectroArc(volts, true, () => Nozzle, () => at, 0.15f, 0.35f));
    }

    internal float Loud(Vector3 at) => Math.Clamp(1.25f - at.DistanceTo(City?.ActiveHero?.GlobalPosition ?? Middle) / 90f, 0.15f, 1f);

    internal override void Explodes(Vector3 at)
    {
        ++Explosions;
        Effects?.Show(GetParent(), ShieldEffects.Booms, at);
        Tell(TellsBoom, at);
        City?.Life?.Blasts(at, ShellWide, ShellHarm);
        City?.Life?.ReportDanger(at);
        Sounds?.Play("roller_boom", Loud(at), 3);
        if (at.DistanceTo(Middle) < 16f) Shake(0.07f, 12f, 0.3f);
        Pads.Shake(0.5f, 0.7f, 0.2f);
    }

    internal override void Bounces(Vector3 at) => Sounds?.Play("roller_bounce", Loud(at), 2);

    private protected override void Apart(float dt)
    {
        _heat = MathF.Max(0f, _heat - 0.5f * dt);
        _rest -= dt;
        if (Stricken || Down || Underwater)
        {
            Stops();
            return;
        }
        if (_wind >= 0f)
        {
            float was = _wind;
            _wind += dt;
            if (was < Winding && _wind >= Winding) Discharges();
            if (_wind >= Recoils) _wind = -1f;
        }
        if (_zap < 0f) return;
        _zap += dt;
        if (_zaps < ZapCount && _zap >= 0.14f + 0.16f * _zaps) Sparkles();
        if (_zap >= Zapping) _zap = -1f;
    }
}
