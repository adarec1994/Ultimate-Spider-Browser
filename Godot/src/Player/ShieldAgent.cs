using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class ShieldAgent : SpiderMan
{
    internal const string Flung = "wounded_physics", Tumbles = "ShieldAgent_Tumbles";
    private const float Rushing = 34f, Setoff = 14f, Thrusts = 26f, Steers = 85f, Drifts = 13f, Lifts = 11f, Quickens = 38f, Rides = 0.7f, Skims = 0.9f, Highest = 430f, Level = 0.12f, Flat = 0.07f, Steepest = 1.2f, Leaned = 0.95f, Brisk = 9f, Easy = 2.4f, RunStride = 5.4f, WalkStride = 1.31f;
    private const float Plunging = 16f, Settling = 8f, Descends = 9f, Softly = 0.33f, Waits = 0.28f, Calm = 5f, Mending = 4f;
    private bool _rises, _sinks, _fast, _jets, _brakes, _was, _spent;
    private float _pace, _roll, _tilt, _clock, _mended, _aloft, _thrown;
    private bool _calls;

    internal ShieldEffects? Effects { get; private set; }
    public bool Fast => _fast;
    public bool Jets => _jets;
    public float Speed => Velocity.Length();

    protected override bool Braces => false;
    protected override bool JumpsTwice => false;
    protected override bool Lunges => true;
    protected override bool WebHeld => false;
    internal override bool MayUse => false;
    internal override bool KeepsHealth => true;
    internal override bool Feared => City?.Story is { Hunts: true };
    private protected override bool Clings => false;
    private protected override float Ties => 0.1f;
    private protected override float Framed => _fast ? 1.05f : 0.75f;
    private protected override bool Hurries(Attack next) => next.Damage <= 0f;
    protected override bool Evades => _evading;
    protected private override Gait? Manner => _fast ? Gait.Swing : _jets ? Gait.Jump : null;

    private bool Rises => _rises || !Deaf && (Binds.Down(Key.Space) || Binds.Down(JoyButton.A));
    private bool Sinks => _sinks || !Deaf && (Binds.Down(Key.F) || Binds.Down(Key.Shift) || Binds.Down(JoyButton.B));
    private Vector3 Onward => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    private Vector3 Gaze => -Camera.GlobalBasis.Z;
    internal Vector3 Heart => Middle;

    public void HoldRise(bool held) => _rises = held;
    public void HoldSink(bool held) => _sinks = held;

    public override void _Ready()
    {
        base._Ready();
        (RunSpeed, WalkSpeed) = (Brisk, Easy);
    }

    public override void ClearInput()
    {
        base.ClearInput();
        (_rises, _sinks, _grabbing) = (false, false, null);
    }

    private protected override void Renew()
    {
        Forgets();
        (_reload, _rests) = (0f, 0f);
        base.Renew();
    }

    protected override void Interrupted()
    {
        base.Interrupted();
        Forgets();
    }

    private void Forgets()
    {
        Lowers();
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
    protected override string FallPose() => _brakes ? ShieldData.Hovers : "JumpToFly";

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
            _calls = true;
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
        bool wants = Controls.Swing != 0 && !_spent && !_guarding, lifts = Rises && !floor && _aloft >= Waits, sinks = Sinks && !floor;
        bool stays = _thrown > 0f || !floor && CurrentAttack == null && (_jets || _calls || Aiming);
        _calls = false;
        if (!wants && !lifts && !stays)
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
            Sounds?.Play("shield_boost", 0.8f, 2);
            Pads.Shake(0.3f, 0.2f, 0.15f);
            ActionTime = 0f;
        }
        (_jets, _fast) = (true, wants);
        float lift = (lifts ? 1f : 0f) - (sinks ? 1f : 0f);
        Vector3 want;
        float gain;
        if (_fast)
        {
            _pace = Mathf.MoveToward(_pace, Rushing, Thrusts * dt);
            want = Heading(direction) * _pace + Up * (lift * Lifts);
            gain = Steers;
        }
        else (want, gain) = (direction * Drifts + Up * (lift > 0f ? Lifts : lift * Descends), Quickens);
        if (_thrown > 0f) (want.Y, _thrown) = (Bounds, _thrown - dt);
        if (GlobalPosition.Y > Highest) want.Y = MathF.Min(want.Y, 0f);
        if (_fast && Over(7f) is { } gap && (gap < Skims || want.Y < 0f)) want.Y = MathF.Max(want.Y, (Skims - gap) * 6f);
        if (!_fast && lift == 0f && Over(3f) is { } low && low < Rides) want.Y = (Rides - low) * 6f;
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
        else if (Aiming) Facing = Turn(before, _way.Slide(Up) is var level && level.LengthSquared() > 1e-3f ? level.Normalized() : before, Up, dt, 14f, 0.9998f);
        else if (!direction.IsZeroApprox()) Facing = Turn(before, direction.Normalized(), Up, dt, 9f, 0.9999f);
        float spun = before.SignedAngleTo(Onward, Up) / MathF.Max(dt, 1e-4f);
        _roll = Mathf.Lerp(_roll, _fast ? Math.Clamp(spun * 0.38f, -0.8f, 0.8f) : 0f, 1f - MathF.Exp(-6f * dt));
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (_guarding && IsOnFloor())
        {
            if (Action is not (ShieldData.Guards or ShieldData.Parries) || ActionTime <= 0.000001f)
            {
                PlayOnce(ShieldData.Guards);
                ActionTime = float.PositiveInfinity;
            }
        }
        else if (Action == ShieldData.Guards && ActionTime > 0f) ActionTime = 0f;
        if (!_jets || Stricken || Down)
        {
            base.Animate(dt, move, walk);
            return;
        }
        float ahead = Velocity.Dot(Onward), climbs = MathF.Atan2(Velocity.Y, MathF.Max(0.1f, Velocity.Slide(Up).Length()));
        float want = _fast ? Math.Clamp(climbs, -Steepest, Steepest) - Leaned * Math.Clamp(ahead / Rushing, 0f, 1f) : -0.3f * Math.Clamp(ahead / Drifts, -0.6f, 1f);
        _tilt = Mathf.Lerp(_tilt, want, 1f - MathF.Exp(-7f * dt));
        Visual.Position = Visual.Position.Lerp(RootOffset, 1f - MathF.Exp(-20f * dt));
        Motion.Step(ShieldData.Hovers, dt);
        var stance = Basis.LookingAt(Onward, Up) * new Basis(Vector3.Right, _tilt) * new Basis(Vector3.Back, _roll);
        Visual.Basis = Visual.Basis.Orthonormalized().Slerp(stance, 1f - MathF.Exp(-14f * dt)).Orthonormalized();
    }

    private void Hums()
    {
        if (Afar != null || Down || Sounds == null || !_jets && !_brakes) return;
        Sounds.Hold("shield_jets", _fast ? 0.5f : 0.4f, Mathf.Lerp(0.9f, 1.15f, Math.Clamp(Speed / Rushing, 0f, 1f)));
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

    private const string Moveset = "\"SPACE\" JUMP, HOLD TO RISE     \"F\" DOWN, BLOCK, KICK AWAY     \"C\" JETPACK     \"V\" RIFLE     \"C\" + \"V\" GRENADE     \"Q\" STRIKE     \"E\" KICK     \"G\" JET BLAST";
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
