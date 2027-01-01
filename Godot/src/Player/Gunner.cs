using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public abstract partial class Gunner : SpiderMan
{
    internal const string Flung = "wounded_physics", Tumbles = "Gunner_Tumbles";
    private protected const float Brisk = 7.2f, Easy = 2.2f, Steady = 3.1f, RunStride = 4.6f, WalkStride = 1.3f, StrafeStride = 1.7f, Plunging = 14f, Softly = 0.33f, Calm = 6f, Mending = 4f, SafeDrop = 9f;
    private protected float _clock, _mended, _holds;

    internal float Stature = 1f;
    internal NodePath Hips = "";
    internal GunnerData.Fight? Fight { get; set; }
    internal ShieldEffects? Effects { get; private set; }

    protected override bool Braces => false;
    protected override bool JumpsTwice => false;
    protected override bool Lunges => true;
    protected override bool WebHeld => false;
    internal override bool MayUse => false;
    internal override bool KeepsHealth => true;
    private protected override bool Clings => false;
    private protected override float Ties => 0.1f;
    private protected override bool Hurries(Attack next) => next.Damage <= 0f;
    protected override bool Evades => _evading;

    private protected Vector3 Onward => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    private protected Vector3 Gaze => -Camera.GlobalBasis.Z;
    internal Vector3 Heart => Middle;

    public override void _Ready()
    {
        base._Ready();
        (RunSpeed, WalkSpeed) = (Sprint, Stroll);
        if (Afar == null) AddChild(_reticle = new Reticle());
    }

    public override void ClearInput()
    {
        base.ClearInput();
        (_grabbing, _sights) = (null, false);
    }

    private protected override void Renew()
    {
        Forgets();
        base.Renew();
    }

    protected override void Interrupted()
    {
        base.Interrupted();
        Forgets();
    }

    private protected void Forgets()
    {
        Lowers();
        (_guarding, _evading, _holds) = (false, false, 0f);
    }

    private protected override void ClimbOut(Transform3D mark)
    {
        var ahead = -mark.Basis.Z.Slide(Up).Normalized();
        Revive();
        GlobalPosition = (Quay(mark)?.Ledge ?? mark.Origin) + ahead * 0.95f + Up * 0.02f;
        Turned(ahead);
        ResetPhysicsInterpolation();
    }

    protected override void TryWall(Vector3 direction) { }

    protected override void HardLanding(float drop)
    {
        if (drop >= SafeDrop) Suffer(new Blow(MathF.Min(70f, (drop - SafeDrop) * 2.5f), Harm.Plain, Vector3.Zero));
    }

    protected override string FallPose() => "JumpToFly";

    private protected override string Poses(string state)
    {
        if (state is not ("RUN" or "Walk") || !Aiming || !IsOnFloor()) return state;
        var flat = Velocity.Slide(Up);
        if (flat.Length() < 0.3f) return state;
        float turn = -Onward.SignedAngleTo(flat.Normalized(), Up);
        return GunnerData.Strafes + GunnerData.Ways[Mathf.PosMod(Mathf.RoundToInt(turn / (MathF.PI / 4f)), 8)];
    }

    private protected override float Tempo(string state) => state switch
    {
        "RUN" => Math.Clamp(Velocity.Slide(Up).Length() / Strides.Run, 0.6f, 1.75f),
        "Walk" => Math.Clamp(Velocity.Slide(Up).Length() / Strides.Walk, 0.6f, 1.9f),
        _ when state.StartsWith(GunnerData.Strafes, StringComparison.Ordinal) => Math.Clamp(Velocity.Slide(Up).Length() / Strides.Strafe, 0.6f, 1.9f),
        _ => 1f
    };

    protected override void Land(float impact, Vector2 move)
    {
        if (impact < -3f) LandSound();
        bool still = move.IsZeroApprox();
        if (impact < -4f) PlayOnce(still ? "StdJumpLandToIdl" : "StdJumpLandToRun", still && impact < -Plunging ? float.PositiveInfinity : Softly);
    }

    protected override void Jump(Vector3 direction)
    {
        if (!direction.IsZeroApprox() && IsOnFloor() && Dodge(direction))
        {
            JumpBuffer = 0f;
            return;
        }
        if (_holds > 0f)
        {
            JumpBuffer = 0f;
            return;
        }
        base.Jump(direction);
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
        Arms(dt);
        KeepGuard(direction, dt);
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        _holds -= dt;
        if ((_guarding || _holds > 0f) && IsOnFloor())
        {
            Velocity = Velocity.Slide(Up).MoveToward(Vector3.Zero, 40f * dt) - Up * 0.7f;
            return;
        }
        if (Aiming && IsOnFloor() && JumpBuffer <= 0f)
        {
            var goal = direction.IsZeroApprox() ? Vector3.Zero : direction * MathF.Min(speed, Steady);
            Velocity = Velocity.Slide(Up).MoveToward(goal, 22f * dt) - Up * 0.7f;
            return;
        }
        base.GroundAirStep(direction, speed, dt);
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (_guarding && IsOnFloor())
        {
            if (Action is not (GunnerData.Guards or GunnerData.Parries) || ActionTime <= 0.000001f)
            {
                PlayOnce(GunnerData.Guards);
                ActionTime = float.PositiveInfinity;
            }
        }
        else if (Action == GunnerData.Guards && ActionTime > 0f) ActionTime = 0f;
        base.Animate(dt, move, walk);
    }

    private protected void Mends(float dt)
    {
        if (Down || Health.Gone || Health.Points >= Health.Most || Unhurt < Calm) _mended = 0f;
        else if ((_mended += Mending * dt) >= 1f)
        {
            Health.Add(MathF.Floor(_mended));
            _mended %= 1f;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        ArmStep(dt);
        base._PhysicsProcess(delta);
        Apart(dt);
        if (Frozen || RaceLocked) return;
        Mends(dt);
        if (_clock < 1.5f || City is not { Hud: { } hud } city || city.ActiveHero != this || !s_shown.Add(Name)) return;
        hud.Say(Moveset, 10f, own: true);
    }

    private protected static readonly System.Collections.Generic.HashSet<string> s_shown = [];
    private protected virtual float Sprint => Brisk;
    private protected virtual float Stroll => Easy;
    private protected virtual (float Run, float Walk, float Strafe) Strides => (RunStride, WalkStride, StrafeStride);
    private protected abstract string Moveset { get; }
    internal virtual Node3D? Shell() => Effects?.Grenade();
    internal virtual void Explodes(Vector3 at) { }
    internal virtual void Bounces(Vector3 at) { }
    private protected virtual void Apart(float dt) { }
}
