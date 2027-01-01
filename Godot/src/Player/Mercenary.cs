using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

public partial class Mercenary : Gunner
{
    private const float BoltHarm = 7f, RoundHarm = 3.4f, PelletHarm = 3.2f, ShellHarm = 24f, ShellWide = 4.6f, Overdrive = 5f, Hurls = 7f, Wide = 0.075f;
    private const int Pellets = 8;
    private static readonly float[] Pauses = [0.095f, 0.8f, 0.75f, 0.2f], Rests = [14f, 4f, 6f, 3f];
    private float _heat, _drive, _rest;
    private bool _even;

    internal MercGun Gun { get; set; }
    public string Carried => Gun.ToString();
    public bool Driven => _drive > 0f;
    public bool Rested => _rest <= 0f;
    public int Explosions { get; private set; }
    public int Specials { get; private set; }

    private protected override (string Owner, string Name) Weapon => (MercData.Arms[(int)Gun].Owner, MercData.Arms[(int)Gun].Weapon);
    private protected override string Shoots => MercData.Arms[(int)Gun].Shoots;
    private protected override bool Carries => true;
    internal override bool Feared => City?.Story is { Hunts: true };
    private protected override bool Keeps => Gun == MercGun.Machine;
    private protected override float Pause => Pauses[(int)Gun] * (_drive > 0f ? 0.62f : 1f);
    private protected override float Loose => Gun switch { MercGun.Machine => 0.0045f, MercGun.Shotgun => 0.05f, MercGun.Launcher => 0.035f, _ => 0.01f };

    private protected override string Moveset
    {
        get
        {
            string extra = Gun switch { MercGun.Machine => "OVERDRIVE", MercGun.Shotgun => "BOTH BARRELS", MercGun.Launcher => "THREE GRENADES", _ => "CHARGED SHOT" };
            return (Pads.InUse ? "\"V\" AIM     \"C\" SHOOT" : "\"C\" AIM     \"V\" SHOOT") + $"     \"Q\" STRIKE     \"E\" KICK     \"F\" BLOCK     \"G\" {extra}";
        }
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

    private static Vector3 Strays(Vector3 way, float by)
    {
        var side = way.Cross(MathF.Abs(way.Y) > 0.98f ? Vector3.Right : Up).Normalized();
        float round = Random.Shared.NextSingle() * MathF.Tau, off = MathF.Sqrt(Random.Shared.NextSingle()) * by;
        return (way + (side * MathF.Cos(round) + side.Cross(way) * MathF.Sin(round)) * off).Normalized();
    }

    private void Round(Arm gun, GameEntry home, Vector3 from, Vector3 way, float harm, IMark? mark, string reaction = "Wounded_Upper", float blast = 0f, bool quiet = false) =>
        City?.Life?.HeroFires(gun, home, _gun, from, way, new Blow(harm, blast > 0f ? Harm.Blast : Harm.Shot, way, reaction, "", 0.3f, true) { Binds = Ties }, blast, mark, quiet: quiet);

    private protected override void Shoot(Arm gun, GameEntry home, Vector3 from, Vector3 way, IMark? mark)
    {
        switch (Gun)
        {
            case MercGun.Machine:
                way = Strays(way, Mathf.Lerp(0.004f, 0.04f, _heat) * (_drive > 0f ? 0.35f : 1f) * (Sighting ? 0.7f : 1.2f));
                _heat = MathF.Min(1f, _heat + 0.07f);
                Round(gun, home, from, way, _drive > 0f ? RoundHarm * 1.4f : RoundHarm, null);
                if (_even = !_even) Tell(TellsShot, Ends(from, way));
                Pads.Shake(0.3f, 0.1f, 0.06f);
                break;
            case MercGun.Shotgun: Scatters(gun, home, from, way, Pellets, PelletHarm); break;
            case MercGun.Launcher: Lobs(from, Goal(from, way, mark)); break;
            default:
                Round(gun, home, from, way, BoltHarm, mark);
                Tell(TellsShot, Ends(from, way));
                Pads.Shake(0.25f, 0.15f, 0.07f);
                break;
        }
        if (Random.Shared.Next(Gun == MercGun.Machine ? 90 : 14) == 0) Sounds?.Say("boast", "2", "1");
    }

    private void Scatters(Arm gun, GameEntry home, Vector3 from, Vector3 way, int count, float harm)
    {
        for (int i = 0; i < count; ++i) Round(gun, home, from, i == 0 ? way : Strays(way, Wide), harm, null, quiet: i > 0);
        Tell(TellsShot, Ends(from, way));
        var flat = way.Slide(Up).Normalized();
        if (City?.Life?.InLine(from - way * 0.5f, way, Hurls, 0.5f) is { } close && Bars(from, close.Place) == null)
        {
            var push = flat * 8f + Up * 4f;
            close.Struck(new Blow(6f, Harm.Directed, flat, "Enter_Prop_Physics", "", 0.5f, true) { Count = Blow.Next(), Binds = Ties, Push = GameSpace.ToGodot(push) });
        }
        Pads.Shake(0.7f, 0.8f, 0.14f);
        if (Afar == null) Shake(0.03f, 14f, 0.15f);
    }

    private Vector3 Ends(Vector3 from, Vector3 way) => Meets(from, from + way * Farthest) ?? from + way * Farthest;

    private Vector3 Goal(Vector3 from, Vector3 way, IMark? mark) => mark != null ? mark.Place : Meets(from, from + way * 45f) ?? from + way * 45f;

    private void Lobs(Vector3 from, Vector3 goal)
    {
        if (GetParent() is not { } world) return;
        world.AddChild(new MercGrenade(this, from, goal));
        Sounds?.Play("merc_launch", 1f, 3);
        Tell(TellsLob, goal);
        Pads.Shake(0.4f, 0.5f, 0.1f);
    }

    internal float Loud(Vector3 at) => Math.Clamp(1.25f - at.DistanceTo(City?.ActiveHero?.GlobalPosition ?? Middle) / 90f, 0.15f, 1f);

    internal override void Explodes(Vector3 at)
    {
        ++Explosions;
        Effects?.Show(GetParent(), ShieldEffects.Booms, at);
        Tell(TellsBoom, at);
        City?.Life?.Blasts(at, ShellWide, ShellHarm);
        City?.Life?.ReportDanger(at);
        Sounds?.Play("merc_boom", Loud(at), 3);
        if (at.DistanceTo(Middle) < 16f) Shake(0.07f, 12f, 0.3f);
        Pads.Shake(0.5f, 0.7f, 0.2f);
    }

    internal override void Bounces(Vector3 at) => Sounds?.Play("merc_bounce", Loud(at), 2);

    public void Special()
    {
        if (_rest > 0f || Stricken || Down || _guarding || CurrentAttack != null || _home is not { } home || _pistol is not { } gun) return;
        if (!Aiming) Seeks();
        _aims = MathF.Max(_aims, Lingers);
        (_rest, _aimTime) = (Rests[(int)Gun], 0f);
        _refire = MathF.Max(_refire, 0.35f);
        ++Specials;
        var from = Muzzle;
        var mark = Sighting ? Aimed() : _mark is { Around: true } ? _mark : null;
        var way = ((mark != null ? mark.Place + Up * 0.15f : Target(from)) - from).Normalized();
        switch (Gun)
        {
            case MercGun.Machine:
                (_drive, _heat, _refire) = (Overdrive, 0f, 0f);
                Sounds?.Say("rush_attack", "2", "1");
                break;
            case MercGun.Shotgun:
                Scatters(gun, home, from, way, Pellets * 2, PelletHarm * 1.3f);
                City?.Life?.Blasts(from + way * 2.6f, 3f, 14f);
                Velocity -= way.Slide(Up) * 5f;
                break;
            case MercGun.Launcher:
                var goal = Goal(from, way, mark);
                for (int i = -1; i <= 1; ++i) Lobs(from, from + (goal - from).Rotated(Up, i * 0.17f));
                break;
            default:
                Round(gun, home, from, way, 26f, mark, "Enter_Prop_Physics", 1f);
                Tell(TellsHeavy, Ends(from, way));
                Pads.Shake(0.7f, 0.8f, 0.2f);
                break;
        }
    }

    private protected override void Apart(float dt)
    {
        _heat = MathF.Max(0f, _heat - 0.5f * dt);
        _drive -= dt;
        _rest -= dt;
    }

    private protected override void Renew()
    {
        (_heat, _drive, _rest) = (0f, 0f, 0f);
        base.Renew();
    }
}
