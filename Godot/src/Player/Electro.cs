using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class Electro : SpiderMan
{
    private const float Glides = 13f, Creeps = 5f, Lifts = 11f, Rushing = 36f, Freed = 1.22f, Quickens = 38f, Brakes = 32f, Thrusts = 30f, Steers = 95f, Setoff = 16f;
    private const float Low = 0.5f, Skims = 1.1f, Resting = 2.2f, Highest = 430f, Level = 0.1f, Flat = 0.07f, Steepest = 1.2f, Leaned = 0.95f;
    private const float Calm = 5f, Mending = 5f;
    private bool _rises, _sinks, _fast, _lands;
    private float _pace, _roll, _tilt, _clock, _mended, _hovers;

    internal ElectroEffects? Effects { get; private set; }
    public bool Fast => _fast;
    public float Speed => Velocity.Length();

    protected override bool Braces => false;
    protected override bool JumpsTwice => false;
    protected override bool WebHeld => false;
    internal override bool MayUse => false;
    internal override bool KeepsHealth => true;
    internal override bool Feared => true;
    private protected override bool Clings => false;
    private protected override bool Floats => !Down && !Health.Gone && (!Classic || _fast || _hovers2);
    private protected override float Framed => _fast ? 1.2f : 0.95f;
    private protected override float Ties => 0.1f;
    protected override bool Evades => Classic ? _deed == Deed.Dash && _part != "dash_out" || _deed == Deed.Dodge && _partTime < Untouched : _act is Act.Vanishes or Act.Appears || _act == Act.Dodges && _since < Untouched;
    protected override bool Unmoved => Classic ? _deed is not (Deed.None or Deed.Stream or Deed.Dodge or Deed.Lands or Deed.Combo) : _act is not (Act.None or Act.Bolts or Act.Dodges);
    private protected override string? Otherwise(string category) => ElectroData.Reeling;
    protected private override Gait? Manner => _fast ? Gait.Swing : IsOnFloor() ? null : Gait.Jump;

    private bool Rises => _rises || !Deaf && (Binds.Down(Key.Space) || Binds.Down(JoyButton.A));
    private bool Sinks => _sinks || !Deaf && (Binds.Down(Key.F) || Binds.Down(Key.Shift) || Binds.Down(JoyButton.B));
    private Vector3 Onward => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    private Vector3 Gaze => -Camera.GlobalBasis.Z;
    private float Top => Rushing * (_bare ? Freed : 1f);

    public void HoldRise(bool held) => _rises = held;
    public void HoldSink(bool held) => _sinks = held;

    public override void ClearInput()
    {
        base.ClearInput();
        (_rises, _sinks, _bursting, _feeding) = (false, false, -1f, -1f);
    }

    private protected override void Renew()
    {
        Forgets();
        Wears(false);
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
        if (Classic) Ends();
        (_hovers2, _leapt) = (false, false);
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

    protected override string FallPose() => Classic ? Named("fall") : _bare ? ElectroData.BareHovers : ElectroData.Hovers;
    protected override void PressGrab() { }
    protected override void TryWall(Vector3 direction) { }
    protected override void HardLanding(float drop) { }

    protected override void Land(float impact, Vector2 move)
    {
        if (Classic) ClassicLand(impact);
        else if (impact < -4f) LandSound();
    }

    protected override void Jump(Vector3 direction)
    {
        JumpBuffer = 0f;
        if (Classic)
        {
            ClassicJump(direction);
            return;
        }
        if (!direction.IsZeroApprox() && !_fast && Dodge(direction)) return;
        if (!IsOnFloor() || Busy) return;
        Velocity = Velocity.Slide(Up) + Up * 6f;
        Sounds?.Play("BURST", 0.6f, 2);
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        bool both = Controls.Zip;
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
        if (Classic) ClassicPowers(both, dt);
        else Powers(both, dt);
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
        if (Classic ? ClassicWalks(direction, speed, dt) : Leads(dt)) return;
        bool wants = Controls.Swing != 0 && !Busy;
        float lift = (Rises ? 1f : 0f) - (Sinks ? 1f : 0f);
        if (wants && !_fast)
        {
            _pace = MathF.Max(Setoff, Velocity.Length());
            if (!Classic) Sounds?.Play("BURST", 1f, 2);
            Pads.Shake(0.3f, 0.2f, 0.15f);
        }
        else if (!wants && _fast && Velocity.Length() > Glides + 6f) Sounds?.Play("BRAKE", 0.8f, 2);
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
            want = direction * (speed <= WalkSpeed ? Creeps : Glides * (_bare ? Freed : 1f)) + Up * (lift * Lifts);
            gain = want.LengthSquared() > Velocity.LengthSquared() ? Quickens : Brakes;
        }
        if (GlobalPosition.Y > Highest) want.Y = MathF.Min(want.Y, 0f);
        float? over = Over(_fast ? 3f : 2.4f);
        bool still = direction.IsZeroApprox() && !_fast && lift <= 0f;
        _lands = still && !_bare && !Busy && !Firing && over is < Resting;
        if (IsOnFloor() && still && !_bare)
        {
            Velocity = Up * -0.7f;
            return;
        }
        if (_lands) want.Y = -2.6f;
        else if (over is { } gap)
        {
            float least = _fast ? Skims : Low;
            if (gap < least && (!still || Busy || _bare)) want.Y = MathF.Max(want.Y, (least - gap) * 9f);
            else if (want.Y < 0f && (!still || _bare)) want.Y = MathF.Max(want.Y, (least - gap) * 6f);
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
        _roll = Mathf.Lerp(_roll, _fast && !Firing ? Math.Clamp(spun * 0.35f, -0.7f, 0.7f) : 0f, 1f - MathF.Exp(-6f * dt));
    }

    private string Cruises(float dt)
    {
        float ahead = Velocity.Dot(Onward), aside = Velocity.Dot(Onward.Cross(Up)), flat = Velocity.Slide(Up).Length(), climbs = MathF.Atan2(Velocity.Y, MathF.Max(0.1f, flat));
        float want = _fast && ahead > Setoff - 4f ? Math.Clamp(climbs, -Steepest, Steepest) - Leaned * Math.Clamp(ahead / Rushing, 0f, 1f) : -Math.Clamp(ahead / Glides, -0.6f, 1f) * 0.12f;
        _tilt = Mathf.Lerp(_tilt, want, 1f - MathF.Exp(-6f * dt));
        if (IsOnFloor() && flat < 1f && !_bare) return "idle";
        if (flat < 2f) return _bare ? ElectroData.BareHovers : ElectroData.Hovers;
        if (!_fast && MathF.Abs(aside) > MathF.Abs(ahead)) return aside > 0f ? _bare ? ElectroData.BareRight : ElectroData.Right : _bare ? ElectroData.BareLeft : ElectroData.Left;
        return ahead > 0f ? _bare ? ElectroData.BareAhead : ElectroData.Ahead : _bare ? ElectroData.BareBack : ElectroData.Back;
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (Stricken || Down)
        {
            base.Animate(dt, move, walk);
            return;
        }
        if (Classic)
        {
            ClassicAnimate(dt);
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
        if (Classic || Afar != null || Down || Sounds == null || IsOnFloor() && Velocity.Length() < 1f || _act is Act.Jolts or Act.Drains) return;
        float share = Math.Clamp((Velocity.Length() - 2f) / 18f, 0f, 1f);
        if (share > 0.4f) Sounds.Hold(_bare ? "electro_disk_bare" : "electro_disk", 0.45f * Mathf.Lerp(0.3f, 1f, share), Mathf.Lerp(0.9f, 1.08f, share));
        else Sounds.Hold("electro_hover", 0.3f, Mathf.Lerp(1f, 1.15f, share));
    }

    private void Mends(float dt)
    {
        if (_bare || Down || Health.Gone || Health.Points >= Health.Most || Unhurt < Calm) return;
        Gains(Mending * dt);
    }

    private void Gains(float points)
    {
        if ((_mended += points) < 1f) return;
        Health.Add(MathF.Floor(_mended));
        _mended %= 1f;
    }

    private const string Moveset = "\"SPACE\" UP     \"F\" DOWN     \"C\" FLY     \"V\" LIGHTNING     \"Q\" SHOCK     \"E\" BURST     \"C\" + \"V\" TELEPORT     \"G\" SUIT, DRAIN";
    private static bool s_shown;

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        ActStep(dt);
        base._PhysicsProcess(delta);
        Glimmers();
        if (Frozen || RaceLocked) return;
        if (Classic) ClassicWorks(dt);
        else Works(dt);
        Hums();
        Mends(dt);
        if (Classic)
        {
            ClassicSays(dt);
            return;
        }
        if (s_shown || _clock < 1.5f || City is not { Hud: { } hud } city || city.ActiveHero != this) return;
        s_shown = true;
        hud.Say(Moveset, 10f, own: true);
    }
}
