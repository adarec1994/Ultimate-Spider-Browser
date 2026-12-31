using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class HumanTorch : SpiderMan
{
    private const float Glides = 14f, Creeps = 5f, Lifts = 12f, Rushing = 44f, Quickens = 38f, Brakes = 32f, Thrusts = 30f, Steers = 95f, Setoff = 16f;
    private const float Low = 0.5f, Skims = 1.1f, Resting = 2.2f, Highest = 430f, Level = 0.1f, Flat = 0.07f, Steepest = 1.2f, Gentle = 0.52f, Steep = 1.05f, Banks = 0.3f;
    private const float Calm = 5f, Mending = 5f;
    private bool _rises, _sinks, _fast, _lands;
    private float _pace, _roll, _tilt, _clock, _mended, _turning, _idles;

    internal TorchEffects? Effects { get; private set; }
    public bool Fast => _fast;
    public float Speed => Velocity.Length();

    protected override bool Braces => false;
    protected override bool JumpsTwice => false;
    protected override bool WebHeld => false;
    internal override bool MayUse => false;
    internal override bool KeepsHealth => true;
    internal override bool Feared => City?.Story is { Hunts: true };
    private protected override bool Clings => false;
    private protected override bool Floats => !Down && !Health.Gone;
    private protected override float Framed => _fast ? 1.2f : 0.95f;
    private protected override float Ties => 0.1f;
    protected override bool Evades => _act == Act.Dodges && _since < Untouched;
    protected override bool Unmoved => _act is Act.Rises or Act.SlamsIn or Act.Slams or Act.Lands or Act.Dives or Act.DashesIn or Act.Dashes or Act.Spins or Act.NovasIn or Act.NovasHeld or Act.Novas;
    private protected override string? Otherwise(string category) => category.Equals("Enter_Prop_Physics", StringComparison.OrdinalIgnoreCase) || category.Equals("Knock_Down_Blow", StringComparison.OrdinalIgnoreCase) ? TorchData.Flung : TorchData.Reeling;
    protected private override Gait? Manner => _fast ? Gait.Swing : IsOnFloor() ? null : Gait.Jump;

    private bool Rises => _rises || !Deaf && (Binds.Down(Key.Space) || Binds.Down(JoyButton.A));
    private bool Sinks => _sinks || !Deaf && (Binds.Down(Key.F) || Binds.Down(Key.Shift) || Binds.Down(JoyButton.B));
    private Vector3 Onward => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    private Vector3 Gaze => -Camera.GlobalBasis.Z;
    private float Top => Rushing;

    public void HoldRise(bool held) => _rises = held;
    public void HoldSink(bool held) => _sinks = held;

    public override void ClearInput()
    {
        base.ClearInput();
        (_rises, _sinks, _guards, _feeding) = (false, false, false, -1f);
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

    private void Forgets()
    {
        Leaves();
        (_fast, _pace, _roll, _tilt) = (false, 0f, 0f, 0f);
    }

    private protected override void ClimbOut(Transform3D mark)
    {
        var ahead = -mark.Basis.Z.Slide(Up).Normalized();
        Revive();
        GlobalPosition = (Quay(mark)?.Ledge ?? mark.Origin) + ahead * 1f + Up * 1f;
        Turned(ahead);
        ResetPhysicsInterpolation();
    }

    protected override string FallPose() => TorchData.Hovers;
    protected override void PressGrab() { }
    protected override void TryWall(Vector3 direction) { }
    protected override void HardLanding(float drop) { }

    protected override void Land(float impact, Vector2 move)
    {
        if (impact < -4f) LandSound();
    }

    protected override void Jump(Vector3 direction)
    {
        JumpBuffer = 0f;
        if (!direction.IsZeroApprox() && !_fast && Dodge(direction)) return;
        if (!IsOnFloor() || Busy) return;
        Enters(Act.Lifts, TorchData.LiftsOff);
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        bool both = Controls.Zip;
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
        Powers(both, dt);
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
        if (Leads(dt)) return;
        bool wants = Controls.Swing != 0 && !Busy;
        float lift = (Rises ? 1f : 0f) - (Sinks ? 1f : 0f);
        if (wants && !_fast)
        {
            _pace = MathF.Max(Setoff, Velocity.Length());
            Sounds?.Play("torch_launch", 1f, 2);
            Pads.Shake(0.3f, 0.2f, 0.15f);
        }
        else if (!wants && _fast && Velocity.Length() > Glides + 6f) Sounds?.Play("torch_swing", 0.8f, 2);
        _fast = wants;
        Vector3 want;
        float gain;
        if (_fast)
        {
            _pace = Mathf.MoveToward(_pace, Top, Thrusts * dt);
            want = Heading(direction) * _pace + Up * (lift * Lifts);
            gain = Steers;
        }
        else
        {
            want = direction * (speed <= WalkSpeed ? Creeps : Glides) + Up * (lift * Lifts);
            gain = want.LengthSquared() > Velocity.LengthSquared() ? Quickens : Brakes;
        }
        if (GlobalPosition.Y > Highest) want.Y = MathF.Min(want.Y, 0f);
        float? over = Over(_fast ? 3f : 2.4f);
        bool still = direction.IsZeroApprox() && !_fast && lift <= 0f;
        _lands = still && !Busy && !Firing && over is < Resting;
        if (IsOnFloor() && still && !Busy)
        {
            Velocity = Up * -0.7f;
            return;
        }
        if (_lands) want.Y = -2.6f;
        else if (over is { } gap)
        {
            float least = _fast ? Skims : Low;
            if (gap < least && (!still || Busy)) want.Y = MathF.Max(want.Y, (least - gap) * 9f);
            else if (want.Y < 0f && !still) want.Y = MathF.Max(want.Y, (least - gap) * 6f);
        }
        Velocity = Velocity.MoveToward(want, gain * dt);
        if (IsOnFloor() && Velocity.Y is > -0.1f and < 0.6f) Velocity = Velocity with { Y = 0.6f };
        Turns(direction, dt);
    }

    private void Turns(Vector3 direction, float dt)
    {
        var before = Onward;
        if (Firing) Facing = Turn(before, _way.Slide(Up) is var level && level.LengthSquared() > 1e-3f ? level.Normalized() : before, Up, dt, 18f, 0.9998f);
        else if (_fast)
        {
            var flat = Velocity.Slide(Up);
            if (flat.LengthSquared() > 9f) Facing = Turn(before, flat.Normalized(), Up, dt, 10f, 0.99995f);
        }
        else if (!direction.IsZeroApprox()) Facing = Turn(before, direction.Normalized(), Up, dt, 9f, 0.9999f);
        float spun = before.SignedAngleTo(Onward, Up) / MathF.Max(dt, 1e-4f);
        _turning = Mathf.Lerp(_turning, _fast && !Firing ? spun : 0f, 1f - MathF.Exp(-6f * dt));
        _roll = Mathf.Lerp(_roll, _fast && !Firing ? Math.Clamp(spun * 0.18f, -0.4f, 0.4f) : 0f, 1f - MathF.Exp(-6f * dt));
    }

    private string Cruises(float dt)
    {
        float ahead = Velocity.Dot(Onward), flat = Velocity.Slide(Up).Length(), climbs = MathF.Atan2(Velocity.Y, MathF.Max(0.1f, flat));
        bool rushes = _fast && Velocity.Length() > Setoff - 4f;
        string state = TorchData.Hovers;
        float posed = 0f;
        if (rushes)
        {
            climbs = Math.Clamp(climbs, -Steepest, Steepest);
            string was = Motion.Selected;
            float slack(string name) => was == name ? 0.09f : 0f;
            (state, posed) = climbs > (Gentle + Steep) / 2f - slack(TorchData.ClimbsSteep) ? (TorchData.ClimbsSteep, Steep) : climbs > Gentle / 2f - slack(TorchData.Climbs) ? (TorchData.Climbs, Gentle)
                : climbs < -(Gentle + Steep) / 2f + slack(TorchData.PlungesSteep) ? (TorchData.PlungesSteep, -Steep) : climbs < -Gentle / 2f + slack(TorchData.Plunges) ? (TorchData.Plunges, -Gentle)
                : _turning > 1f - 4f * slack(TorchData.BanksLeft) ? (TorchData.BanksLeft, 0f) : _turning < -1f + 4f * slack(TorchData.BanksRight) ? (TorchData.BanksRight, 0f) : (TorchData.Flies, 0f);
        }
        float want = rushes ? climbs - posed : -Math.Clamp(ahead / Glides, -0.7f, 1f) * 0.32f;
        _tilt = Mathf.Lerp(_tilt, want, 1f - MathF.Exp(-7f * dt));
        return !rushes && IsOnFloor() && flat < 1f ? "idle" : state;
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (Stricken || Down)
        {
            base.Animate(dt, move, walk);
            return;
        }
        string state = Cruises(dt);
        float tilt = _tilt;
        if (Pose() is { } posed) (state, tilt, _tilt) = (posed, Inclined, Inclined);
        Visual.Position = Visual.Position.Lerp(RootOffset, 1f - MathF.Exp(-20f * dt));
        Motion.Step(state, dt);
        var stance = Basis.LookingAt(Onward, Up) * new Basis(Vector3.Right, tilt) * new Basis(Vector3.Back, _roll);
        Visual.Basis = Visual.Basis.Orthonormalized().Slerp(stance, 1f - MathF.Exp(-16f * dt)).Orthonormalized();
    }

    private void Hums()
    {
        if (Afar != null || Down || Sounds == null || Busy) return;
        if (_fast) Sounds.Hold("FLIGHT", 0.8f, Mathf.Lerp(0.9f, 1.12f, Math.Clamp(Speed / Rushing, 0f, 1f)));
        else Sounds.Hold("HOVER", IsOnFloor() ? 0.35f : 0.6f, 1f);
    }

    private void Mends(float dt)
    {
        if (Down || Health.Gone || Health.Points >= Health.Most || Unhurt < Calm) return;
        Gains(Mending * dt);
    }

    private void Gains(float points)
    {
        if ((_mended += points) < 1f) return;
        Health.Add(MathF.Floor(_mended));
        _mended %= 1f;
    }

    private const string Moveset = "\"SPACE\" UP     \"F\" DOWN, BLOCK     \"C\" FLY     \"V\" FIREBALL, HOLD FOR FLAMES     \"C\" + \"V\" FIRE DASH     \"Q\" STRIKE     \"E\" FIRE BURST, SLAM     \"G\" FIRE SPIN, HOLD FOR NOVA";
    private static bool s_shown;

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        ActStep(dt);
        base._PhysicsProcess(delta);
        Glimmers();
        if (Frozen || RaceLocked) return;
        Works(dt);
        Hums();
        Mends(dt);
        if (s_shown || _clock < 1.5f || City is not { Hud: { } hud } city || city.ActiveHero != this) return;
        s_shown = true;
        hud.Say(Moveset, 10f, own: true);
    }
}
