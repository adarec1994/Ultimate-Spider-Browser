using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class Shocker : SpiderMan
{
    internal const string Flung = "wounded_physics", Tumbles = "Shocker_Tumbles";
    private const float Leaping = 27f, LiftsOff = 13f, Lifts = 8.5f, Scales = 19f, Sinks = 18f, Swerves = 45f, Often = 0.62f, Quickly = 0.2f, Kicks = 15f, KickOften = 0.5f, Highest = 430f, Level = 0.05f, Leaned = 0.8f, Brisk = 9f, Easy = 2.4f, RunStride = 5.4f, WalkStride = 1.31f;
    private const float Crashing = 15f, Softly = 0.33f, Calm = 5f, Mending = 4f;
    private bool _soars, _spent;
    private float _leapt = 9f, _kicked = 9f, _roll, _tilt, _clock, _mended;

    internal ShockerEffects? Effects { get; private set; }
    public bool Soars => _soars;
    public int Leapt { get; private set; }
    public int Quakes { get; private set; }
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
    private protected override float Framed => _soars ? 1f : 0.75f;
    private protected override bool Hurries(Attack next) => next.Damage <= 0f;
    protected override bool Evades => _evading;
    protected override bool Unmoved => base.Unmoved || _act is Act.Overloads or Act.Gathers or Act.Bursts;
    protected private override Gait? Manner => _soars ? Gait.Swing : null;

    private Vector3 Onward => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    private Vector3 Gaze => -Camera.GlobalBasis.Z;
    internal Vector3 Heart => Middle;

    public override void _Ready()
    {
        base._Ready();
        (RunSpeed, WalkSpeed) = (Brisk, Easy);
    }

    public override void ClearInput()
    {
        base.ClearInput();
        (_grabbing, _pressing) = (null, -1f);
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
        Drops();
        (_soars, _roll, _tilt, _guarding, _evading) = (false, 0f, 0f, false, false);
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
    protected override string FallPose() => "JumpToFly";

    private protected override float Tempo(string state) => state switch
    {
        "RUN" => Math.Clamp(Velocity.Slide(Up).Length() / RunStride, 0.6f, 1.75f),
        "Walk" => Math.Clamp(Velocity.Slide(Up).Length() / WalkStride, 0.6f, 1.9f),
        _ => 1f
    };

    protected override void Land(float impact, Vector2 move)
    {
        _soars = false;
        if (impact < -3f) LandSound();
        bool still = move.IsZeroApprox();
        if (impact < -Crashing) Crashes();
        if (impact < -4f) PlayOnce(still ? "StdJumpLandToIdl" : "StdJumpLandToRun", Softly);
    }

    private void Crashes()
    {
        ++Quakes;
        var at = GlobalPosition + Up * 0.3f;
        Strikes("SHOCKER_QUAKE", 8f, "Enter_Prop_Physics", at, at + Up * 0.4f, 3.4f, true, 8f);
        City?.Shake(at, 0f, 4.5f, 14f);
        City?.Life?.ReportDanger(at);
        City?.Life?.Flash(Impacts, ShockerEffects.Quakes, GlobalPosition);
        Sounds?.Play("shocker_quake", 0.8f, 2);
        if (Afar == null) Shake(0.07f, 13f, 0.3f);
        Pads.Shake(0.6f, 0.8f, 0.2f);
    }

    protected override void Jump(Vector3 direction)
    {
        if (!IsOnFloor() && Coyote <= 0f)
        {
            JumpBuffer = 0f;
            if (_kicked < KickOften || _guarding || Underwater) return;
            _kicked = 0f;
            Air.Begin(JumpType.FastSwing);
            Velocity = Velocity.Slide(Up).LimitLength(Leaping) + direction * 2f + Up * Kicks;
            Puffs(0.7f);
            return;
        }
        if (!direction.IsZeroApprox() && IsOnFloor() && Dodge(direction))
        {
            JumpBuffer = 0f;
            return;
        }
        _kicked = KickOften * 0.5f;
        base.Jump(direction);
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        bool both = Controls.Zip;
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
        if (Controls.Swing == 0) _spent = false;
        if (both) _spent = true;
        Arms(both, dt);
        KeepGuard(direction, dt);
    }

    private Vector3 Heading(Vector3 direction)
    {
        float pitch = MathF.Max(0f, MathF.Asin(Math.Clamp(Gaze.Y, -1f, 1f)) - Level), yaw = Yaw;
        if (!direction.IsZeroApprox()) yaw += Math.Clamp(Vector3.Forward.Rotated(Up, Yaw).SignedAngleTo(direction.Normalized(), Up), -1.1f, 1.1f);
        return new Vector3(-MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        bool floor = IsOnFloor();
        if (_guarding && floor)
        {
            Velocity = Velocity.Slide(Up).MoveToward(Vector3.Zero, 40f * dt) - Up * 0.7f;
            return;
        }
        if (Controls.Swing != 0 && !_spent && !_guarding && _act is Act.None or Act.Fires && CurrentAttack == null && _leapt >= (floor ? Quickly : Often))
        {
            Leaps(direction, floor);
            return;
        }
        if (_soars && !floor && Controls.Swing != 0 && !_spent)
        {
            var flat = Velocity.Slide(Up).MoveToward(Heading(direction).Slide(Up) * Leaping, Swerves * dt);
            Velocity = flat + Up * (Velocity.Y - Sinks * dt);
        }
        else base.GroundAirStep(direction, speed, dt);
        if (_soars) Turns(direction, dt);
    }

    private void Leaps(Vector3 direction, bool floor)
    {
        (_leapt, _kicked, _soars) = (0f, 0f, true);
        ++Leapt;
        ActionTime = 0f;
        var want = Heading(direction) * Leaping + Up * (floor ? LiftsOff : Lifts);
        if (IsOnWall()) want = Heading(direction).Slide(Up) * 5f + Up * Scales;
        if (GlobalPosition.Y > Highest) want.Y = MathF.Min(want.Y, 0f);
        if (floor) want.Y = MathF.Max(want.Y, LiftsOff);
        Air.Begin(JumpType.FastSwing);
        Velocity = want;
        if (floor)
        {
            var at = GlobalPosition + Up * 0.3f;
            Strikes("SHOCKER_LEAP", 4f, "Enter_Prop_Physics", at, at + Up * 0.3f, 2f, true, 6f);
            Sounds?.Say("shocker_exerts", "2", "1");
        }
        Puffs(1f);
    }

    private void Puffs(float strong)
    {
        City?.Life?.Flash(Impacts, ShockerEffects.Puffs, Middle - Up * 0.6f);
        Sounds?.Play("shocker_blast", 0.55f * strong, 2);
        Pads.Shake(0.4f * strong, 0.5f * strong, 0.14f);
    }

    private void Turns(Vector3 direction, float dt)
    {
        var before = Onward;
        var flat = Velocity.Slide(Up);
        if (flat.LengthSquared() > 9f) Facing = Turn(before, flat.Normalized(), Up, dt, 10f, 0.99995f);
        else if (!direction.IsZeroApprox()) Facing = Turn(before, direction.Normalized(), Up, dt, 9f, 0.9999f);
        float spun = before.SignedAngleTo(Onward, Up) / MathF.Max(dt, 1e-4f);
        _roll = Mathf.Lerp(_roll, Math.Clamp(spun * 0.3f, -0.6f, 0.6f), 1f - MathF.Exp(-6f * dt));
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (_guarding && IsOnFloor())
        {
            if (Action is not (ShockerData.Guards or ShockerData.Parries) || ActionTime <= 0.000001f)
            {
                PlayOnce(ShockerData.Guards);
                ActionTime = float.PositiveInfinity;
            }
        }
        else if (Action == ShockerData.Guards && ActionTime > 0f) ActionTime = 0f;
        if (!_soars || Stricken || Down || IsOnFloor() || CurrentAttack != null)
        {
            base.Animate(dt, move, walk);
            return;
        }
        float ahead = Velocity.Dot(Onward), climbs = MathF.Atan2(Velocity.Y, MathF.Max(0.1f, Velocity.Slide(Up).Length()));
        float want = Math.Clamp(climbs, -0.5f, 1.2f) * 0.8f - Leaned * Math.Clamp(ahead / Leaping, 0f, 1f);
        _tilt = Mathf.Lerp(_tilt, want, 1f - MathF.Exp(-7f * dt));
        Visual.Position = Visual.Position.Lerp(RootOffset, 1f - MathF.Exp(-20f * dt));
        Motion.Step(ShockerData.Soars, dt);
        var stance = Basis.LookingAt(Onward, Up) * new Basis(Vector3.Right, _tilt) * new Basis(Vector3.Back, _roll);
        Visual.Basis = Visual.Basis.Orthonormalized().Slerp(stance, 1f - MathF.Exp(-14f * dt)).Orthonormalized();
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

    private const string Moveset = "\"SPACE\" JUMP, AGAIN IN THE AIR     \"C\" SHOCK LEAPS     \"V\" SHOCKWAVE     \"C\" + \"V\" OVERLOAD     \"Q\" PUNCH     \"E\" SMASH     \"F\" PUSH, BLOCK     \"G\" SHOCK RING, HOLD TO CHARGE";
    private static bool s_shown;

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        _leapt += dt;
        _kicked += dt;
        ArmStep(dt);
        base._PhysicsProcess(delta);
        Glimmers();
        if (Frozen || RaceLocked) return;
        Mends(dt);
        if (s_shown || _clock < 1.5f || City is not { Hud: { } hud } city || city.ActiveHero != this) return;
        s_shown = true;
        hud.Say(Moveset, 10f, own: true);
    }
}
