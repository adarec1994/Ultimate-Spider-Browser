using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class Goblin : Rhino
{
    private const float Winds = 0.62f, Launch = 27f, Far = 17f, Homely = 5f, Sighted = 80f, CarSight = 50f, LaserFar = 120f, Holds = 0.4f, Second = 1.72f, Quick = 1f, Big = 1.6f, Harm = 17f, Wide = 3.4f, Sideways = 0.42f;
    private const string RightHand = "BIP01 R HAND", LeftHand = "BIP01 L HAND";

    private bool _blazes, _leaps, _wants, _second;
    private float _hum;
    private IMark? _mark;

    internal GoblinEffects? Fires => Effects as GoblinEffects;
    public int Fireballs { get; private set; }
    public bool Blazing => _blazes;
    private protected override string Moveset => "\"C\" RUSH     \"Q\" FISTS     \"E\" POUND     \"F\" GRAB     \"V\" FIREBALL     \"C\" + \"V\" FIRE JUMP     \"G\" FLAMES";
    private protected override string Choices => "\"Q\" SMASH     \"E\" POUND     \"F\" THROW";
    internal override float Breadth => 1.7f;
    internal override float Slimness => 1.15f;
    private protected override float Framed => 1.95f;
    private protected override float Closest => 1.4f;
    private protected override float Stomps => _rush == Rush.Charges ? 2f : Velocity.Slide(Up).Length() > 7f ? 1.5f : 1f;
    private protected override float Bellows => 0.86f;
    private protected override Vector3 Palm => Tip("BIP01_R_PROP_HAND") ?? Middle;

    public override void _Ready()
    {
        base._Ready();
        RunSpeed = 14f;
        WalkSpeed = 4f;
    }

    private protected override Transform3D Grasps()
    {
        var palm = Palm;
        var ahead = Onward;
        return GameSpace.ToGodot(new Transform3D(new Basis(ahead.Cross(Up), Up, -ahead), palm));
    }

    private protected override void Unleashes(Vector3 direction)
    {
        if (!direction.IsZeroApprox()) Facing = direction.Normalized();
        _leaps = !direction.IsZeroApprox();
        Enters(Rush.Winds, GoblinData.Winding, true);
        Ignites(true);
        Clutches(3);
        Sounds?.Say("exert_charge", "2", "1");
        Sounds?.Play("goblin_recharge", 0.7f);
    }

    private void Vaults()
    {
        var push = Pushed;
        if (push != Vector3.Zero) Facing = push.Normalized();
        float speed = push != Vector3.Zero ? Far : _leaps ? 0.7f * Far : Homely;
        Clutches(0);
        Enters(Rush.Soars, GoblinData.Blazing);
        (_blazes, _speed, _top) = (true, speed, GlobalPosition.Y);
        Coyote = 0f;
        Air.Begin(JumpType.Run);
        Velocity = Onward * speed + Up * Launch;
        Quake(GlobalPosition + Up * 0.05f, 3f, 12f, "GOBLIN_LAUNCH");
        Sounds?.Play("goblin_firejump", 1f);
        Sounds?.Say("exert_jump", "2", "1");
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        if (_rush == Rush.Winds)
        {
            Velocity = Velocity.Slide(Up).MoveToward(Vector3.Zero, 60f * dt) + (IsOnFloor() ? -Up * 0.7f : Up * (Velocity.Y - 30f * dt));
            if (_since < Winds) return;
            if (IsOnFloor() || _since < Winds + 0.2f) Vaults();
            else Halts();
            return;
        }
        base.GroundAirStep(direction, speed, dt);
        if (_rush == Rush.Soars && Action == GoblinData.Blazing && ActionTime <= 0.02f)
        {
            PlayOnce(GoblinData.Hanging);
            ActionTime = float.PositiveInfinity;
        }
    }

    protected override void Land(float impact, Vector2 move)
    {
        bool dives = _rush == Rush.Dives;
        if (_blazes && _rush is Rush.Soars or Rush.Dives)
        {
            float far = 1f + Dropped;
            _blazes = false;
            Enters(Rush.Slams, RhinoData.Slamming);
            Motion.Snap(Action);
            Scorches(Reached(0.6f), 6.5f * far, 30f * far);
            return;
        }
        base.Land(impact, move);
        if (dives) Scorches(Reached(1.4f), 4.2f + 2f * Dropped, 12f, false);
    }

    private void Scorches(Vector3 at, float wide, float harm, bool anew = true)
    {
        Quake(at, wide, harm, "GOBLIN_FLAMES", anew);
        City?.Life?.Blasts(at + Up * 0.4f, wide * 0.7f, harm * 0.6f);
        if (anew) Flash(GoblinEffects.Stomps, at);
        Sounds?.Play("goblin_firestomp", 1f);
        if (GD.Randf() < 0.4f) Sounds?.Say("goblin_words", "2", "1");
    }

    private protected override void Slides(float dt)
    {
        if (_rush is not (Rush.Skids or Rush.Lands))
        {
            base.Slides(dt);
            return;
        }
        var step = Onward * _speed * MathF.Max(0f, 1f - _since / Sideways);
        Velocity = IsOnFloor() ? step - Up * 0.7f : step + Up * (Velocity.Y - 9.8f * 3f * dt);
    }

    private protected override void Hits(Attack attack)
    {
        Vector3 ahead = Onward, right = ahead.Cross(Up);
        switch (attack.Name)
        {
            case RhinoData.Backhand:
                Sends(LeftHand, right * 9f + ahead * 8f + Up * 5f, 1.1f, attack);
                Sweeps("GOBLIN_SLAP", attack.Damage, 1.7f, 9f);
                Sounds?.Play("goblin_slap", 1f);
                Rumble(false);
                break;
            case RhinoData.BackhandLeft:
                Sends(RightHand, ahead * 13f + Up * 5f, 1.1f, attack);
                Sweeps("GOBLIN_PUNCH", attack.Damage, 1.6f, 11f);
                Rumble(false);
                break;
            case RhinoData.Dash:
                Sends(RightHand, ahead * 16f + Up * 6f, 1.4f, attack);
                Rumble(true);
                break;
            case RhinoData.Uppercut:
                Sends(RightHand, ahead * 6f + Up * 14f, 1.5f, attack);
                Sweeps("GOBLIN_RISE", attack.Damage, 2f, 12f);
                Rumble(true);
                break;
            case RhinoData.Headbutt:
                Sounds?.Play("goblin_stomp", 1f);
                Quake(Reached(2f), 3.8f, attack.Damage, "GOBLIN_POUND", false);
                break;
            case RhinoData.Stomp: Scorches(Reached(2f), 5.4f, attack.Damage, false); break;
            case RhinoData.Bash:
                Sends(RightHand, ahead * 20f + Up * 6f, 1.6f, attack);
                Strikes("GOBLIN_BASH", attack.Damage, "Enter_Prop_Physics", Middle + ahead, Middle + ahead * 3f, 1.8f, false, 18f);
                Rumble(true);
                break;
            case RhinoData.Ram:
                Sends(RightHand, ahead * 13f + Up * 13f, 1.8f, attack);
                Strikes("GOBLIN_RAM", attack.Damage, "Enter_Prop_Physics", Middle + ahead, Middle + ahead * 2.8f, 1.9f, false, 15f);
                Rumble(true);
                break;
            case RhinoData.Shockwave: Hurls(RightHand, Quick); break;
            case GoblinData.Volley: Hurls(RightHand, Big); break;
        }
    }

    private void Sweeps(string name, float harm, float wide, float flings) =>
        Strikes(name, 0.6f * harm, "Wounded_Big_Right", Middle + Onward, Middle + Onward * 2.6f, wide, false, flings);

    private void Sends(string limb, Vector3 speed, float wide, Attack attack)
    {
        var at = Tip(limb) ?? Middle + Onward * 2f;
        if (City?.Life?.Bowls(Middle.Lerp(at, 0.5f), at, wide, speed, 2.5f, (int)(0.5f * attack.Damage)) > 0) Sounds?.Play("hit_car", 1f);
    }

    private protected override void Starts(Attack attack)
    {
        base.Starts(attack);
        (_second, _wants) = (false, false);
        if (attack.Name is RhinoData.Shockwave or GoblinData.Volley)
        {
            _mark = Sees();
            Clutches(attack.Name == GoblinData.Volley ? 3 : 1);
            Sounds?.Say("exert_charge", "2", "1");
        }
        else if (attack.Name == RhinoData.Roar)
        {
            Clutches(3);
            Ignites(true);
            Sounds?.Play("goblin_recharge", 0.8f);
        }
    }

    private protected override void Ends(Attack attack)
    {
        base.Ends(attack);
        Clutches(0);
    }

    private protected override void Runs(Attack attack, float before, float now, bool landed)
    {
        base.Runs(attack, before, now, landed);
        if (attack.Name is not (RhinoData.Shockwave or GoblinData.Volley)) return;
        if (attack.Name == RhinoData.Shockwave && before < Holds && now >= Holds && Controls.Shot != 0)
        {
            _wants = true;
            return;
        }
        if (!_second || attack.Name == GoblinData.Volley && now < Second)
        {
            if (_mark is not { Around: true }) _mark = Sees();
            if ((_mark is { } mark ? mark.Place - Middle : Gaze).Slide(Up) is var way && way.LengthSquared() > 0.01f) Swings(way.Normalized(), 7f * (now - before));
        }
        if (attack.Name == GoblinData.Volley && !_second && now >= Second)
        {
            _second = true;
            Hurls(LeftHand, Big);
        }
    }

    private IMark? Sees()
    {
        var eye = -Camera.GlobalBasis.Z;
        var from = Middle + Up * 0.6f;
        return City?.Life?.InSight(from, eye, Sighted, _mark) ?? City?.Life?.Vehicle(from, eye, CarSight);
    }

    private void Hurls(string limb, float strong)
    {
        if (GetParent() is not { } world) return;
        Clutches(strong > Quick && limb == RightHand ? 2 : 0);
        Fireballs++;
        var eye = -Camera.GlobalBasis.Z;
        var from = (Tip(limb) ?? Middle + Up) + Onward * 0.8f;
        var goal = _mark is { Around: true } mark ? mark.Place + ((City?.Life?.Drift(mark) ?? Vector3.Zero).Slide(Up) * (mark.Place.DistanceTo(from) / 34f)).LimitLength(4f) :
            Ray(Camera.GlobalPosition + eye * 6f, Camera.GlobalPosition + eye * LaserFar) is { } seen && (seen.Position - from).Normalized().Dot(eye) > 0.7f ? seen.Position : from + eye * LaserFar;
        world.AddChild(new GoblinFire(this, from, goal - from, strong, _mark));
        TellFire(from, goal, strong);
        if (limb == RightHand && GD.Randf() < 0.4f) Sounds?.Say("goblin_words", "2", "1");
        Sounds?.Play("goblin_fireball", 1f);
        Pads.Shake(0.5f, 0.4f, 0.15f);
    }

    internal Vector3? Meets(Vector3 from, Vector3 to, float spare)
    {
        var solid = Ray(from, to)?.Position;
        var body = City?.Life?.Along(from, to, spare);
        return body is { } him && (solid is not { } wall || him.DistanceSquaredTo(from) < wall.DistanceSquaredTo(from)) ? him : solid;
    }

    internal void Explodes(Vector3 at, float strong)
    {
        Flash(GoblinEffects.Blasts, at);
        if (strong > Quick) Flash(GoblinEffects.Stomps, at);
        City?.Life?.Blasts(at, Wide * (0.6f + 0.4f * strong), Harm * strong);
        City?.Life?.ReportDanger(at);
        Sounds?.Play("goblin_boom", Math.Clamp(1.25f - at.DistanceTo(Middle) / 90f, 0.15f, 1f));
        if (at.DistanceTo(Middle) < 18f && Afar == null) Shake(0.08f, 12f, 0.35f);
    }

    private protected override void Bellow()
    {
        Clutches(0);
        Scorches(GlobalPosition + Up * 0.05f, 8f, 16f);
        Rumble(true);
        Sounds?.Say("goblin_roar", "3", "1");
        City?.Life?.ReportDanger(GlobalPosition + Onward * 12f);
    }

    private protected override void Forgets()
    {
        base.Forgets();
        (_blazes, _wants, _mark) = (false, false, null);
        Clutches(0);
        Ignites(false);
    }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        float dt = (float)delta;
        if (Stricken || Down || Underwater || _rush is not (Rush.Soars or Rush.Dives) && IsOnFloor()) _blazes = false;
        if (_wants)
        {
            _wants = false;
            Desist();
            Begin(GoblinData.Volleying, _mark, Vector3.Zero);
        }
        if (Stricken || Down || CurrentAttack == null && _rush != Rush.Winds) Clutches(0);
        Ignites(_blazes || _rush is Rush.Charges or Rush.Winds || CurrentAttack?.Name is RhinoData.Roar or RhinoData.Bash or RhinoData.Ram);
        Burns(dt);
    }
}
