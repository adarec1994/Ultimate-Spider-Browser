using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class Beetle : SpiderMan
{
    private const float Glides = 13f, Creeps = 5f, Lifts = 11f, Rushing = 40f, Bladed = 46f, Quickens = 34f, Brakes = 30f, Thrusts = 26f, Steers = 85f, Setoff = 16f;
    private const float Low = 0.55f, Skims = 1.3f, Resting = 2.2f, Highest = 430f, Level = 0.1f, Flat = 0.07f, Steepest = 1.25f;
    private const float Calm = 5f, Mending = 6f;
    private bool _rises, _sinks, _fast, _flying, _lands;
    private float _pace, _roll, _tilt, _clock, _mended, _accelerates, _was, _burst;
    private string _shift = "";

    internal BeetleEffects? Effects { get; private set; }
    public bool Fast => _fast;
    public float Speed => Velocity.Length();

    protected override bool Braces => false;
    protected override bool JumpsTwice => false;
    protected override bool WebHeld => false;
    internal override bool MayUse => false;
    internal override bool KeepsHealth => true;
    internal override bool Feared => true;
    private protected override bool Clings => false;
    private protected override bool Floats => !Down && !Health.Gone;
    private protected override float Framed => _fast ? 1.25f : 0.95f;
    private protected override float Ties => 0.1f;
    protected override bool Evades => _act == Act.Dodges && _since < Untouched;
    protected override bool Unmoved => _act is Act.Blades or Act.Bursts or Act.Gathers or Act.Sweeps or Act.Draws or Act.Fists;
    private protected override string? Otherwise(string category) => BeetleData.Reeling;
    protected private override Gait? Manner => _fast ? Gait.Swing : IsOnFloor() ? null : Gait.Jump;

    private bool Rises => _rises || !Deaf && (Binds.Down(Key.Space) || Binds.Down(JoyButton.A));
    private bool Sinks => _sinks || !Deaf && (Binds.Down(Key.F) || Binds.Down(Key.Shift) || Binds.Down(JoyButton.B));
    private Vector3 Onward => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    private Vector3 Gaze => -Camera.GlobalBasis.Z;

    public void HoldRise(bool held) => _rises = held;
    public void HoldSink(bool held) => _sinks = held;

    public override void ClearInput()
    {
        base.ClearInput();
        (_rises, _sinks, _throwing, _charging) = (false, false, -1f, -1f);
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
        (_fast, _flying, _pace, _roll, _tilt, _shift) = (false, false, 0f, 0f, 0f, "");
    }

    private protected override void ClimbOut(Transform3D mark)
    {
        var ahead = -mark.Basis.Z.Slide(Up).Normalized();
        Revive();
        GlobalPosition = (Quay(mark)?.Ledge ?? mark.Origin) + ahead * 1f + Up * 1f;
        Turned(ahead);
        ResetPhysicsInterpolation();
    }

    protected override string FallPose() => BeetleData.Hovers;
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
        Shifts(BeetleData.TakesOff);
        Velocity = Velocity.Slide(Up) + Up * 6f;
        Sounds?.Play("BURST", 0.7f, 2);
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        bool both = Controls.Zip;
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
        Arms(direction, both, dt);
    }

    private float? Over(float reach)
    {
        var feet = GlobalPosition;
        if (City?.IsWater(feet + Vector3.Down * reach + Up * RootOffset.Y) == true) return 0f;
        return Ray(feet + Up * 0.4f, feet + Vector3.Down * reach) is { } ground ? feet.Y - ground.Position.Y : null;
    }

    private Vector3 Heading(Vector3 direction)
    {
        var gaze = Gaze;
        float pitch = MathF.Asin(Math.Clamp(gaze.Y, -1f, 1f)) + Level;
        pitch = MathF.Abs(pitch) < Flat ? 0f : pitch - MathF.CopySign(Flat, pitch);
        float yaw = Yaw;
        if (!direction.IsZeroApprox())
        {
            float aside = Vector3.Forward.Rotated(Up, Yaw).SignedAngleTo(direction.Normalized(), Up);
            yaw += Math.Clamp(aside, -1.1f, 1.1f);
        }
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
            Sounds?.Play("BURST", 1f, 2);
            Pads.Shake(0.3f, 0.2f, 0.15f);
        }
        else if (!wants && _fast && Velocity.Length() > Glides + 6f) Sounds?.Play("BRAKE", 0.8f, 2);
        _fast = wants;
        Vector3 want;
        float gain;
        if (_fast)
        {
            _pace = Mathf.MoveToward(_pace, _act == Act.Blades ? Bladed : Rushing, Thrusts * (_act == Act.Blades ? 2f : 1f) * dt);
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
        _lands = still && !Busy && !Aiming && over is < Resting;
        if (IsOnFloor() && still)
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
        if (_fast)
        {
            var flat = Velocity.Slide(Up);
            if (flat.LengthSquared() > 9f) Facing = Turn(before, flat.Normalized(), Up, dt, 9f, 0.99995f);
        }
        else if (Aiming) Facing = Turn(before, _way.Slide(Up) is var level && level.LengthSquared() > 1e-3f ? level.Normalized() : before, Up, dt, 14f, 0.9998f);
        else if (!direction.IsZeroApprox()) Facing = Turn(before, direction.Normalized(), Up, dt, 9f, 0.9999f);
        float spun = before.SignedAngleTo(Onward, Up) / MathF.Max(dt, 1e-4f);
        _roll = Mathf.Lerp(_roll, _fast ? Math.Clamp(spun * 0.4f, -0.85f, 0.85f) : 0f, 1f - MathF.Exp(-6f * dt));
    }

    private void Shifts(string state)
    {
        if (_shift != state) PlayOnce(state);
        _shift = state;
    }

    private string Cruises(float dt)
    {
        var flat = Velocity.Slide(Up);
        bool flies = _fast && !Aiming && Velocity.Length() > Setoff - 2f;
        if (flies != _flying)
        {
            _flying = flies;
            Shifts(flies ? BeetleData.Tips : BeetleData.Rears);
        }
        if (_shift != "")
        {
            if (Action == _shift && ActionTime > 0.001f) return _shift;
            string next = _shift == BeetleData.Tips && _flying ? BeetleData.Leans : _shift == BeetleData.Rears && !_flying ? BeetleData.Settles : "";
            _shift = "";
            if (next != "")
            {
                Shifts(next);
                return next;
            }
        }
        float climbs = MathF.Atan2(Velocity.Y, MathF.Max(0.1f, flat.Length()));
        if (!_flying)
        {
            _tilt = Mathf.Lerp(_tilt, _fast ? -0.5f : -Math.Clamp(Velocity.Dot(Onward) / Glides, -0.6f, 1f) * 0.22f, 1f - MathF.Exp(-6f * dt));
            return IsOnFloor() && flat.LengthSquared() < 1f ? "idle" : BeetleData.Hovers;
        }
        const float Slight = 0.14f, Steep = 0.39f;
        float shown = climbs > Steep ? 0.52f : climbs > Slight ? 0.26f : climbs < -Steep ? -0.52f : climbs < -Slight ? -0.26f : 0f;
        _tilt = Mathf.Lerp(_tilt, Math.Clamp(climbs, -Steepest, Steepest) - shown, 1f - MathF.Exp(-7f * dt));
        return _act == Act.Blades ? BeetleData.Charges : climbs > Steep ? BeetleData.Soars : climbs > Slight ? BeetleData.Climbs : climbs < -Steep ? BeetleData.Dives : climbs < -Slight ? BeetleData.Drops
            : _roll > 0.3f ? BeetleData.BanksLeft : _roll < -0.3f ? BeetleData.BanksRight : BeetleData.Flies;
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (Stricken || Down)
        {
            _shift = "";
            base.Animate(dt, move, walk);
            return;
        }
        string state = Pose() is { } posed ? posed : Cruises(dt);
        float tilt = _tilt;
        if (Pose() != null) (tilt, _tilt) = (Inclined, Inclined);
        Visual.Position = Visual.Position.Lerp(RootOffset, 1f - MathF.Exp(-20f * dt));
        Motion.Step(state, dt);
        var stance = Basis.LookingAt(Onward, Up) * new Basis(Vector3.Right, tilt) * new Basis(Vector3.Back, _roll);
        Visual.Basis = Visual.Basis.Orthonormalized().Slerp(stance, 1f - MathF.Exp(-16f * dt)).Orthonormalized();
    }

    private void Hums(float dt)
    {
        if (Afar != null || Down || Sounds == null) return;
        const float Slow = 2f, Swift = 20f;
        float speed = Velocity.Length(), share = Math.Clamp((speed - Slow) / (Swift - Slow), 0f, 1f);
        _accelerates = Mathf.Lerp(_accelerates, Math.Clamp((speed - _was) / MathF.Max(dt, 1e-4f), -5f, 5f), MathF.Min(1f, dt / 0.25f));
        _was = speed;
        _burst -= dt;
        if (IsOnFloor() && speed < 1f) return;
        if (share > 0.5f && Sounds.HasSamples("FLIGHT")) Sounds.Hold("FLIGHT", 0.45f * Mathf.Lerp(0.25f, 1f, share), Mathf.Lerp(0.9f, 1.05f, share));
        else Sounds.Hold("HOVER", 0.35f * Mathf.Lerp(1f, 0.6f, share), Mathf.Lerp(1f, 1.2f, share));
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

    internal override void Shows(uint what, Vector3 at)
    {
        if (what is >= Tells and < Told)
        {
            Learns(what, at);
            return;
        }
        if (what is BeetleEffects.Booms or BeetleEffects.Smokes) Lays(what == BeetleEffects.Smokes, at);
        if (GetParent() is { } world) Effects?.Show(world, what, at);
    }

    internal void Flash(uint what, Vector3 at) => City?.Life?.Flash(Impacts, what, at);

    private const string Moveset = "\"SPACE\" UP     \"F\" DOWN     \"C\" FLY     \"Q\" FISTS     \"E\" MINE, SMOKE     \"V\" LASER     \"C\" + \"V\" MISSILE     \"G\" BEAM, SHOCKWAVE";
    private static bool s_shown;

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        ActStep(dt);
        base._PhysicsProcess(delta);
        if (Frozen || RaceLocked) return;
        Works(dt);
        Hums(dt);
        Mends(dt);
        if (s_shown || _clock < 1.5f || City is not { Hud: { } hud } city || city.ActiveHero != this) return;
        s_shown = true;
        hud.Say(Moveset, 10f, own: true);
    }
}
