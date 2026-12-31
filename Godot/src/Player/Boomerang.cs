using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class Boomerang : SpiderMan
{
    internal const string Flung = "wounded_physics", Tumbles = "Boomerang_Tumbles";
    private const float Rushing = 32f, Setoff = 14f, Thrusts = 26f, Steers = 85f, Drifts = 12f, Lifts = 12f, Quickens = 45f, Skims = 0.9f, Highest = 430f, Level = 0.12f, Flat = 0.07f, Steepest = 1.2f, Leaned = 0.95f, Brisk = 9f, Easy = 2.4f, RunStride = 5.4f, WalkStride = 1.31f;
    private const float Plunging = 16f, Settling = 8f, Softly = 0.33f, Waits = 0.28f, Calm = 5f, Mending = 4f;
    private bool _rises, _fast, _jets, _brakes, _was, _spent;
    private float _pace, _roll, _tilt, _clock, _mended, _aloft;

    internal BoomerangEffects? Effects { get; private set; }
    public bool Fast => _fast;
    public bool Jets => _jets;
    public float Speed => Velocity.Length();

    protected override bool Braces => false;
    protected override bool JumpsTwice => false;
    protected override bool Lunges => true;
    protected override bool WebHeld => false;
    internal override bool MayUse => false;
    internal override bool KeepsHealth => true;
    internal override bool Feared => true;
    private protected override bool Clings => false;
    private protected override float Ties => 0.1f;
    private protected override float Framed => _fast ? 1.05f : 0.75f;
    private protected override bool Hurries(Attack next) => next.Damage <= 0f;
    protected override bool Evades => _evading;
    protected override bool Unmoved => base.Unmoved || _act != Act.None;
    protected private override Gait? Manner => _fast ? Gait.Swing : _jets ? Gait.Jump : null;

    private bool Rises => _rises || !Deaf && (Binds.Down(Key.Space) || Binds.Down(JoyButton.A));
    private Vector3 Onward => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    private Vector3 Gaze => -Camera.GlobalBasis.Z;
    internal Vector3 Heart => Middle;

    public void HoldRise(bool held) => _rises = held;

    public override void _Ready()
    {
        base._Ready();
        (RunSpeed, WalkSpeed) = (Brisk, Easy);
    }

    public override void ClearInput()
    {
        base.ClearInput();
        (_rises, _grabbing, _pressing) = (false, null, -1f);
    }

    private protected override void Renew()
    {
        Forgets();
        (_stock, _reload, _rests, _power) = (Most, 0f, 0f, Fullest);
        base.Renew();
    }

    protected override void Interrupted()
    {
        base.Interrupted();
        Forgets();
    }

    private void Forgets()
    {
        Drops();
        (_fast, _jets, _brakes, _pace, _roll, _tilt, _guarding, _evading) = (false, false, false, 0f, 0f, 0f, false, false);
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
    protected override void HardLanding(float drop) { }
    protected override string FallPose() => _brakes ? BoomerangData.Hovers : "JumpToFly";

    private protected override float Tempo(string state) => state switch
    {
        "RUN" => Math.Clamp(Velocity.Slide(Up).Length() / RunStride, 0.6f, 1.75f),
        "Walk" => Math.Clamp(Velocity.Slide(Up).Length() / WalkStride, 0.6f, 1.9f),
        _ => 1f
    };

    protected override void Land(float impact, Vector2 move)
    {
        _jets = _fast = false;
        if (impact < -3f) LandSound();
        bool still = move.IsZeroApprox();
        if (impact < -4f) PlayOnce(still ? "StdJumpLandToIdl" : "StdJumpLandToRun", still && impact < -Plunging ? float.PositiveInfinity : Softly);
    }

    protected override void Jump(Vector3 direction)
    {
        if (!IsOnFloor() && Coyote <= 0f)
        {
            JumpBuffer = 0f;
            _aloft = MathF.Max(_aloft, Waits);
            return;
        }
        if (!direction.IsZeroApprox() && IsOnFloor() && !_jets && Dodge(direction))
        {
            JumpBuffer = 0f;
            return;
        }
        _aloft = 0f;
        base.Jump(direction);
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        bool both = Controls.Zip;
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
        if (Controls.Swing == 0) _spent = false;
        if (both) _spent = !_fast;
        Arms(both, dt);
        KeepGuard(direction, dt);
    }

    private float? Over(float reach)
    {
        var feet = GlobalPosition;
        if (City?.IsWater(feet + Vector3.Down * reach + Up * RootOffset.Y) == true) return 0f;
        return Ray(feet + Up * 0.4f, feet + Vector3.Down * reach) is { } ground ? feet.Y - ground.Position.Y : null;
    }

    private Vector3 Heading(Vector3 direction)
    {
        float pitch = MathF.Asin(Math.Clamp(Gaze.Y, -1f, 1f)) + Level, yaw = Yaw;
        pitch = MathF.Abs(pitch) < Flat ? 0f : pitch - MathF.CopySign(Flat, pitch);
        if (!direction.IsZeroApprox()) yaw += Math.Clamp(Vector3.Forward.Rotated(Up, Yaw).SignedAngleTo(direction.Normalized(), Up), -1.1f, 1.1f);
        return new Vector3(-MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        bool floor = IsOnFloor();
        _aloft = floor ? 0f : _aloft + dt;
        (_was, _brakes) = (_brakes, false);
        if (_guarding && floor)
        {
            Velocity = Velocity.Slide(Up).MoveToward(Vector3.Zero, 40f * dt) - Up * 0.7f;
            return;
        }
        bool wants = Controls.Swing != 0 && !_spent && !_guarding, lifts = Rises && !floor && _aloft >= Waits;
        if (!wants && !lifts)
        {
            if (_jets) Quits();
            if (!floor && Velocity.Y < (_was ? -Settling : -Plunging) && Over(MathF.Max(2.5f, -Velocity.Y * 0.4f)) != null)
            {
                _brakes = true;
                Velocity = Velocity.Slide(Up) + Up * Mathf.MoveToward(Velocity.Y, -Settling, 95f * dt);
            }
            base.GroundAirStep(direction, speed, dt);
            return;
        }
        if (!_jets || wants && !_fast)
        {
            _pace = MathF.Max(Setoff, Velocity.Length());
            Sounds?.Play("boomerang_boost", 0.8f, 2);
            Pads.Shake(0.3f, 0.2f, 0.15f);
            ActionTime = 0f;
        }
        (_jets, _fast) = (true, wants);
        Vector3 want;
        float gain;
        if (_fast)
        {
            _pace = Mathf.MoveToward(_pace, Rushing, Thrusts * dt);
            want = Heading(direction) * _pace + (lifts ? Up * Lifts : Vector3.Zero);
            gain = Steers;
        }
        else (want, gain) = (direction * Drifts + Up * Lifts, Quickens);
        if (GlobalPosition.Y > Highest) want.Y = MathF.Min(want.Y, 0f);
        if (_fast && Over(7f) is { } gap && (gap < Skims || want.Y < 0f)) want.Y = MathF.Max(want.Y, (Skims - gap) * 6f);
        Velocity = Velocity.MoveToward(want, gain * dt);
        if (floor && Velocity.Y < 1.5f) Velocity = Velocity with { Y = 1.5f };
        Turns(direction, dt);
    }

    private void Quits()
    {
        (_jets, _fast) = (false, false);
        Air.Begin(JumpType.FastSwing);
    }

    private void Turns(Vector3 direction, float dt)
    {
        var before = Onward;
        if (_fast)
        {
            var flat = Velocity.Slide(Up);
            if (flat.LengthSquared() > 9f) Facing = Turn(before, flat.Normalized(), Up, dt, 10f, 0.99995f);
        }
        else if (!direction.IsZeroApprox()) Facing = Turn(before, direction.Normalized(), Up, dt, 9f, 0.9999f);
        float spun = before.SignedAngleTo(Onward, Up) / MathF.Max(dt, 1e-4f);
        _roll = Mathf.Lerp(_roll, _fast ? Math.Clamp(spun * 0.38f, -0.8f, 0.8f) : 0f, 1f - MathF.Exp(-6f * dt));
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (_guarding && IsOnFloor())
        {
            if (Action is not (BoomerangData.Guards or BoomerangData.Parries) || ActionTime <= 0.000001f)
            {
                PlayOnce(BoomerangData.Guards);
                ActionTime = float.PositiveInfinity;
            }
        }
        else if (Action == BoomerangData.Guards && ActionTime > 0f) ActionTime = 0f;
        if (!_jets || Stricken || Down)
        {
            base.Animate(dt, move, walk);
            return;
        }
        float ahead = Velocity.Dot(Onward), climbs = MathF.Atan2(Velocity.Y, MathF.Max(0.1f, Velocity.Slide(Up).Length()));
        float want = _fast ? Math.Clamp(climbs, -Steepest, Steepest) - Leaned * Math.Clamp(ahead / Rushing, 0f, 1f) : -0.3f * Math.Clamp(ahead / Drifts, -0.6f, 1f);
        _tilt = Mathf.Lerp(_tilt, want, 1f - MathF.Exp(-7f * dt));
        Visual.Position = Visual.Position.Lerp(RootOffset, 1f - MathF.Exp(-20f * dt));
        Motion.Step(_fast ? BoomerangData.Soars : BoomerangData.Hovers, dt);
        var stance = Basis.LookingAt(Onward, Up) * new Basis(Vector3.Right, _tilt) * new Basis(Vector3.Back, _roll);
        Visual.Basis = Visual.Basis.Orthonormalized().Slerp(stance, 1f - MathF.Exp(-14f * dt)).Orthonormalized();
    }

    private void Hums()
    {
        if (Afar != null || Down || Sounds == null || !_jets && !_brakes) return;
        Sounds.Hold("boomerang_jets", _fast ? 0.5f : 0.4f, Mathf.Lerp(0.9f, 1.15f, Math.Clamp(Speed / Rushing, 0f, 1f)));
    }

    private void Mends(float dt)
    {
        if (Down || Health.Gone || Health.Points >= Health.Most || Unhurt < Calm) _mended = 0f;
        else if ((_mended += Mending * dt) >= 1f)
        {
            Health.Add(MathF.Floor(_mended));
            _mended %= 1f;
        }
    }

    private const string Moveset = "\"SPACE\" JUMP, HOLD TO RISE     \"C\" ROCKET BOOTS     \"V\" BOOMERANG     \"C\" + \"V\" EXPLOSIVE     \"Q\" SLASH     \"E\" KICK     \"F\" THROW, BLOCK     \"G\" CIRCLE, SHIELD";
    private static bool s_shown;

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        ArmStep(dt);
        base._PhysicsProcess(delta);
        Glimmers();
        if (Frozen || RaceLocked) return;
        Hums();
        Mends(dt);
        if (s_shown || _clock < 1.5f || City is not { Hud: { } hud } city || city.ActiveHero != this) return;
        s_shown = true;
        hud.Say(Moveset, 10f, own: true);
    }
}
