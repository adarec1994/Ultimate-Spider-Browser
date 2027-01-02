using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class Octopus : SpiderMan
{
    private const float Strides = 11f, Sprints = 19f, Spring = 13.5f, Falls = 27f, Deepest = 52f;
    private const float Climbs = 12f, Scrambles = 18f, Hugs = 1.45f, Lofty = 3.4f, TallStrides = 11f, TallSprints = 17f;
    private const float HookFar = 55f, HookNear = 9f, Pulls = 62f, Swiftest = 37f, Calm = 5f, Mending = 5f;
    private bool _tall, _leapt, _struck;
    private float _clock, _aloft, _height, _mended, _hooked, _unhooked = 1f, _tilt, _roll, _still, _offWall = 1f, _shut;
    private Vector3 _normal, _hook, _lookUp = Vector3.Up, _heads = Vector3.Forward;
    private int _hookArm, _hops;
    private bool _hooks;

    public bool Tall => _tall;
    public bool Climbing => _normal != Vector3.Zero;
    public bool Swinging => _hooks;
    public float Speed => Velocity.Length();

    protected override bool Braces => false;
    protected override bool JumpsTwice => false;
    protected override bool WebHeld => false;
    internal override bool MayUse => false;
    internal override bool KeepsHealth => true;
    internal override bool Feared => true;
    private protected override bool Clings => false;
    private protected override bool Floats => !Down && !Health.Gone && (_tall || Climbing || _hooks || _deed == Deed.Slam);
    private protected override float Framed => _tall ? 2f : Climbing || _hooks ? 1.35f : 1.2f;
    private protected override float Ties => 0.1f;
    protected override bool Evades => _deed == Deed.Dodge && _partTime < 0.5f || _deed is Deed.Slam or Deed.Spin;
    protected override bool Unmoved => _tall || _deed is not (Deed.None or Deed.Combo or Deed.Laser or Deed.Dodge or Deed.Lands or Deed.Guard);
    private protected override string? Otherwise(string category) => OctopusData.Reeling;
    protected private override Gait? Manner => _hooks ? Gait.Swing : Climbing || _tall ? Gait.Foot : IsOnFloor() ? null : Gait.Jump;

    private Vector3 Onward => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    private Vector3 Gaze => -Camera.GlobalBasis.Z;
    private bool Rises => !Deaf && (Binds.Down(Key.Space) || Binds.Down(JoyButton.A));
    private bool Sinks => !Deaf && (Binds.Down(Key.F) || Binds.Down(Key.Shift) || Binds.Down(JoyButton.B));
    private bool Rushes => Controls.Swing != 0;

    public override void ClearInput()
    {
        base.ClearInput();
        (_heavy, _asks, _asked, _aims) = (false, -1f, false, -1f);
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
        Ends();
        Frees();
        (_tall, _leapt, _normal, _hooks) = (false, false, Vector3.Zero, false);
        (_tilt, _roll, _height) = (0f, 0f, 0f);
    }

    private protected override void ClimbOut(Transform3D mark)
    {
        var ahead = -mark.Basis.Z.Slide(Up).Normalized();
        Revive();
        GlobalPosition = (Quay(mark)?.Ledge ?? mark.Origin) + ahead * 1f + Up * 1f;
        Turned(ahead);
        ResetPhysicsInterpolation();
    }

    private static string Named(string part) => OctopusData.State + part;
    protected override string FallPose() => Named("fall");
    protected override void PressGrab() { }
    protected override void TryWall(Vector3 direction) { }
    protected override void HardLanding(float drop) { }

    protected override void Land(float impact, Vector2 move)
    {
        (_leapt, _hooks) = (false, false);
        if (impact > -5f || Occupied || _tall) return;
        bool hard = impact < -24f;
        Dusts(Floor(Middle), hard ? 1.8f : 1f, hard);
        Sounds?.Play("ock_land", hard ? 1f : 0.7f, 2);
        if (Pushed != Vector3.Zero && !hard) return;
        Begins(Deed.Lands, hard ? "landbig" : "land");
    }

    protected override void Jump(Vector3 direction)
    {
        JumpBuffer = 0f;
        if (Climbing)
        {
            Velocity = _normal * 11f + Up * 11f;
            Facing = _normal.Slide(Up).Normalized();
            (_normal, _offWall, _leapt, _aloft) = (Vector3.Zero, 0f, true, 0.001f);
            Leaps(1f);
            return;
        }
        if (_tall || Occupied) return;
        if (!direction.IsZeroApprox() && !Rushes && Dodges(direction)) return;
        if (!IsOnFloor()) return;
        if (_deed == Deed.Lands) _deed = Deed.None;
        Velocity = Velocity.Slide(Up) + Up * Spring;
        (_leapt, _aloft) = (true, 0.001f);
        Dusts(Floor(Middle), 1.1f, false);
        Leaps(0.8f);
    }

    private void Leaps(float loud)
    {
        ++_hops;
        Sounds?.Play("ock_jump", loud, 2);
        if ((_hops & 1) == 0) Sounds?.Play("ock_leaps", 0.6f, 1);
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        bool both = Controls.Zip;
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
        Powers(both, dt);
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        _offWall += dt;
        _unhooked += dt;
        bool floor = IsOnFloor() && Velocity.Y <= 0.1f;
        _aloft = floor ? 0f : _aloft + dt;
        if (floor) _leapt = false;
        if (Climbing && !Occupied)
        {
            Clambers(direction, dt);
            return;
        }
        if (_tall)
        {
            Towers(direction, dt);
            return;
        }
        if (Leads(dt)) return;
        if (_hooks)
        {
            Hauls(direction, dt);
            return;
        }
        if (Rushes && _offWall > 0.35f && !Occupied && Faces(direction.IsZeroApprox() ? Onward : direction.Normalized()) is { } wall)
        {
            Takes(wall);
            return;
        }
        if (Rushes && !floor && _aloft > 0.14f && _unhooked > 0.22f && !Occupied && Hook(direction)) return;
        _roll = Mathf.Lerp(_roll, 0f, 1f - MathF.Exp(-8f * dt));
        if (!direction.IsZeroApprox() && _deed is not Deed.Laser) Facing = Turn(Onward, direction.Normalized(), Up, dt, floor ? 12f : 7f, 0.9999f);
        float pace = direction.IsZeroApprox() ? 0f : (speed <= WalkSpeed && !Rushes ? 2.8f : Rushes ? Sprints : Strides) * (Holding ? 0.7f : 1f) * (_deed == Deed.Laser ? 0.35f : 1f);
        if (floor)
        {
            var way = _deed == Deed.Laser ? direction : Onward;
            Velocity = Velocity.Slide(Up).MoveToward(direction.IsZeroApprox() ? Vector3.Zero : way * pace, (pace > 0f ? 62f : 70f) * dt) - Up * 0.7f;
            return;
        }
        var flat = Velocity.Slide(Up);
        float top = MathF.Max(Strides * 1.1f, MathF.Min(flat.Length(), Swiftest));
        flat = flat.MoveToward(direction * top, 20f * dt);
        float weight = _leapt && Rises && Velocity.Y > 0f && _aloft < 0.5f ? 0.55f : Sinks ? 2.2f : 1f;
        Velocity = flat + Up * MathF.Max(-Deepest, Velocity.Y - Falls * weight * dt);
    }

    private Hit? Faces(Vector3 way) => Ray(Middle + Up * 0.5f, Middle + Up * 0.5f + way * 2.1f, BoxWorld.Solid) is { } wall && MathF.Abs(wall.Normal.Y) < 0.35f && wall.Normal.Dot(way) < -0.45f && Ray(Middle + Up * 3.2f, Middle + Up * 3.2f + way * 2.4f, BoxWorld.Solid) != null ? wall : null;

    private void Takes(Hit wall)
    {
        (_normal, _hooks, _leapt) = (wall.Normal, false, false);
        _heads = Up.Slide(_normal).Normalized();
        Velocity = _heads * Climbs * 0.6f;
        Sounds?.Play("ock_step", 1f, 3);
        Sounds?.Play("ock_iron", 0.8f, 1);
    }

    private void Clambers(Vector3 direction, float dt)
    {
        Vector3 up = Up.Slide(_normal).Normalized(), side = up.Cross(_normal).Normalized();
        if (Sinks)
        {
            (_normal, _offWall) = (Vector3.Zero, 0f);
            return;
        }
        var push = Movement();
        float rise = push.Length() < 0.02f ? 0f : -push.Y, along = push.Length() < 0.02f ? 0f : push.X * (Camera.GlobalBasis.X.Dot(side) < 0f ? -1f : 1f);
        var want = (up * rise + side * along).LimitLength(1f) * (Rushes ? Scrambles : Climbs);
        if (want.LengthSquared() > 1f) _heads = _heads.Lerp(want.Normalized(), 1f - MathF.Exp(-9f * dt)).Slide(_normal).Normalized();
        var flow = Velocity.Slide(_normal).MoveToward(want, 90f * dt);
        var from = Middle + _normal * 0.4f;
        if (!want.IsZeroApprox())
        {
            var way = want.Normalized();
            if (Ray(from, from + way * 1.9f, BoxWorld.Solid) is { } bar)
            {
                if (MathF.Abs(bar.Normal.Y) < 0.35f)
                {
                    _normal = bar.Normal;
                    _heads = Up.Slide(_normal).Normalized();
                }
                else if (way.Y < -0.3f)
                {
                    (_normal, _offWall) = (Vector3.Zero, 0f);
                    return;
                }
                else flow = flow.Slide(bar.Normal);
            }
        }
        if (Ray(from, from - _normal * 3.4f, BoxWorld.Solid) is { } wall && wall.Normal.Dot(_normal) > 0.5f)
        {
            _normal = _normal.Lerp(wall.Normal, 1f - MathF.Exp(-14f * dt)).Normalized();
            float gap = (Middle - wall.Position).Dot(_normal);
            Velocity = flow.Slide(_normal) + _normal * Math.Clamp((Hugs - gap) * 11f, -14f, 14f);
            Facing = (-_normal).Slide(Up).Normalized();
            return;
        }
        if (rise > 0.3f || Velocity.Dot(up) > 3f)
        {
            Velocity = Up * 10.5f - _normal.Slide(Up).Normalized() * 8f;
            Facing = (-_normal).Slide(Up).Normalized();
            (_normal, _offWall, _leapt, _aloft) = (Vector3.Zero, -0.1f, true, 0.001f);
            Leaps(0.7f);
            return;
        }
        if (MathF.Abs(along) > 0.3f)
        {
            var way = side * MathF.Sign(along);
            var corner = Middle + way * 1.2f - _normal * (Hugs + 1.1f);
            if (Ray(corner, corner - way * 3f, BoxWorld.Solid) is { } turn && MathF.Abs(turn.Normal.Y) < 0.35f)
            {
                _normal = turn.Normal;
                _heads = way.Slide(_normal).IsZeroApprox() ? Up.Slide(_normal).Normalized() : way.Slide(_normal).Normalized();
                GlobalPosition += (turn.Position + _normal * Hugs - Middle).LimitLength(1.6f);
                return;
            }
        }
        (_normal, _offWall) = (Vector3.Zero, 0f);
    }

    private bool Hook(Vector3 direction)
    {
        var ahead = direction.IsZeroApprox() ? Gaze.Slide(Up).Normalized() : direction.Normalized();
        if (ahead.IsZeroApprox()) ahead = Onward;
        float best = 0f;
        Vector3 found = default;
        foreach (float turn in s_turns)
            foreach (float lift in s_lifts)
            {
                var way = ahead.Rotated(Up, turn);
                way = (way * MathF.Cos(lift) + Up * MathF.Sin(lift)).Normalized();
                if (Ray(Middle, Middle + way * HookFar, BoxWorld.Solid) is not { } met) continue;
                float far = met.Position.DistanceTo(Middle), high = met.Position.Y - Middle.Y;
                if (far < HookNear || high < 2f) continue;
                float worth = way.Dot(ahead) * 1.6f + MathF.Min(high, 22f) * 0.02f - MathF.Abs(far - 26f) * 0.018f + 1f;
                if (worth > best) (best, found) = (worth, met.Position + met.Normal * 0.15f);
            }
        if (best <= 0f) return false;
        _hookArm = _hookArm == UpperRight ? UpperLeft : UpperRight;
        (_hook, _hooks, _hooked, _unhooked) = (found, true, 0f, 0f);
        _deed = Deed.None;
        Sounds?.Play("ock_arm", 0.9f, 2);
        Sounds?.Play("ock_rush", 0.6f, 1);
        Tell(TellsHook + (uint)_hookArm, _hook);
        return true;
    }

    private static readonly float[] s_turns = [0f, 0.35f, -0.35f, 0.75f, -0.75f, 1.15f, -1.15f], s_lifts = [0.2f, 0.45f, 0.7f, 0.95f];

    private void Hauls(Vector3 direction, float dt)
    {
        _hooked += dt;
        var gap = _hook - Middle;
        float far = gap.Length();
        var way = gap / MathF.Max(0.1f, far);
        bool drawn = _hooked > 0.12f;
        if (drawn) Velocity += (way * Pulls + Up * 6f + direction * 14f) * dt;
        Velocity = (Velocity + Vector3.Down * Falls * 0.35f * dt).LimitLength(Swiftest);
        if (Velocity.Slide(Up) is var flat && flat.LengthSquared() > 4f) Facing = Turn(Onward, flat.Normalized(), Up, dt, 9f, 0.9999f);
        if (Faces(Onward) is { } wall && Rushes && _hooked > 0.15f)
        {
            Takes(wall);
            return;
        }
        if (Rushes && far > 6.5f && _hooked < 1.5f && !(_hooked > 0.3f && Velocity.Dot(way) < 1f) && !(IsOnFloor() && _hooked > 0.3f)) return;
        Velocity = Velocity.LimitLength(Swiftest * 0.9f) with { Y = MathF.Max(Velocity.Y, 8.5f) };
        (_hooks, _unhooked, _leapt, _aloft) = (false, 0f, true, 0.15f);
        Tell(TellsLets, Middle);
    }

    private void Towers(Vector3 direction, float dt)
    {
        if (_deed is not (Deed.None or Deed.Laser or Deed.Grab)) direction = Vector3.Zero;
        if (Ray(Middle + Up * 0.5f, Middle - Up * 11f, BoxWorld.Solid) is not { } ground)
        {
            Sags();
            return;
        }
        float high = _deed == Deed.Rise ? Lofty * Eased(_partTime / PartLasts) : _deed == Deed.Sink ? Lofty * (1f - Eased(_partTime / PartLasts)) : Lofty;
        _height = Mathf.Lerp(_height, ground.Position.Y + high, 1f - MathF.Exp(-(_deed is Deed.Rise or Deed.Sink ? 30f : 7f) * dt));
        if (_deed is Deed.None or Deed.Grab && !direction.IsZeroApprox()) Facing = direction.IsZeroApprox() ? Facing : Turn(Onward, direction.Normalized(), Up, dt, 5f, 0.9999f);
        var flat = Velocity.Slide(Up).MoveToward(direction * (Rushes ? TallSprints : TallStrides), 34f * dt);
        Velocity = flat + Up * Math.Clamp((_height - GlobalPosition.Y) * 12f, -22f, 16f);
    }

    private static float Eased(float u) => (u = Math.Clamp(u, 0f, 1f)) * u * (3f - 2f * u);

    private void Sags()
    {
        Ends();
        (_tall, _leapt) = (false, false);
    }

    private string Poses(float dt)
    {
        if (_deed != Deed.None && _deed != Deed.Lands || _deed == Deed.Lands && IsOnFloor()) return Named(_part);
        if (_tall) return Named("tall");
        if (Climbing) return Named("climb");
        if (_hooks) return Named("hangs");
        float pace = Velocity.Slide(Up).Length();
        _still = pace < 0.4f && IsOnFloor() && !_heavy ? _still + dt : 0f;
        if (!IsOnFloor() && (_aloft > 0.1f || _leapt)) return Named(_leapt && _aloft < 0.6f && Velocity.Y > -4f ? "jump" : "fall");
        if (pace > 0.5f) return Named(pace > 4.5f ? "run" : "walk");
        if (_still > 12f)
        {
            if (_still - 12f < Motion.Duration(Named("fidget")) - 0.05f) return Named("fidget");
            _still = 0f;
        }
        return Named("idle");
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (Stricken || Down)
        {
            base.Animate(dt, move, walk);
            Bends(dt);
            return;
        }
        string state = Poses(dt);
        float pace = Velocity.Slide(Climbing ? _normal : Up).Length();
        float quick = state == Named("run") ? Math.Clamp(pace / 8.19f, 0.6f, 2.1f) : state == Named("walk") ? Math.Clamp(pace / 2.47f, 0.6f, 1.8f) : state == Named("climb") ? Math.Clamp(pace / 9f, 0f, 1.6f) : 1f;
        float want = _hooks ? Math.Clamp(-Velocity.Dot(Onward) / 60f, -0.6f, 0.3f) : _tall ? -Math.Clamp(Velocity.Dot(Onward) / 40f, -0.3f, 0.4f) : _deed == Deed.None && Rushes && IsOnFloor() ? -0.16f * Math.Clamp(pace / Sprints, 0f, 1f) : 0f;
        _tilt = Mathf.Lerp(_tilt, want, 1f - MathF.Exp(-7f * dt));
        Visual.Position = Visual.Position.Lerp(RootOffset, 1f - MathF.Exp(-20f * dt));
        Motion.Step(state, dt, quick);
        foreach (var heard in Motion.Times(state, "steps")) if (Motion.Position >= heard && Motion.Position - dt * quick < heard) Sounds?.Play("ock_step", state == Named("run") ? 0.9f : 0.6f, 3);
        if (pace > 3f && (_shut -= dt) <= 0f)
        {
            _shut = 0.45f + GD.Randf() * 0.35f;
            Sounds?.Play("ock_hum", 0.5f, 2);
        }
        var stance = Climbing ? Basis.LookingAt(_heads, _normal) : Basis.LookingAt(Onward, Up) * new Basis(Vector3.Right, _tilt) * new Basis(Vector3.Back, _roll);
        Visual.Basis = Visual.Basis.Orthonormalized().Slerp(stance, 1f - MathF.Exp(-(Climbing ? 11f : 18f) * dt)).Orthonormalized();
        Stands(dt);
        Bends(dt);
    }

    private void Stands(float dt)
    {
        string state = Motion.Selected;
        bool grips = state == Named("climb") || Climbing, towers = state == Named("tall") || state == Named("tall_up") || state == Named("tall_down");
        if (towers) Walks(dt, Up, Visual.GlobalBasis.Z.Slide(Up).Normalized() * -1f, Lofty + 1.3f, 1f, true);
        else if (grips) Walks(dt, Visual.GlobalBasis.Y.Normalized(), -Visual.GlobalBasis.Z.Normalized(), Hugs, 0.72f, true);
        if (_hooks || _hookLeft > 0f)
        {
            _hookLeft -= dt;
            Reaches(_hookArm, _hook, _hook - Middle, 1f, 0.5f);
        }
        Holds(dt);
    }

    private float _hookLeft;

    private void Mends(float dt)
    {
        if (Down || Health.Gone || Health.Points >= Health.Most || Unhurt < Calm || (_mended += Mending * dt) < 1f) return;
        Health.Add(MathF.Floor(_mended));
        _mended %= 1f;
    }

    private static readonly string[] Moves =
    [
        "\"SPACE\" JUMP     \"C\" SPRINT, CLIMB WALLS, IN THE AIR: PULL YOURSELF TO BUILDINGS     \"Q\" COMBO     \"E\" HEAVY, HOLD TO SPIN",
        "\"V\" GRAB, AGAIN TO THROW, \"Q\" TO SMASH     HOLD \"V\" CLAW LASERS     \"F\" GUARD     \"G\" SWEEP, HOLD: LONG ARMS"
    ];
    private static int s_told;
    private float _hint;

    private void Explains(float dt)
    {
        if (s_told >= Moves.Length || _clock < 1.5f || (_hint -= dt) > 0f || City is not { Hud: { } hud } city || city.ActiveHero != this) return;
        hud.Say(Moves[s_told++], 9f, own: true);
        _hint = 9.5f;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        if ((Stricken || Down || Underwater) && (_deed != Deed.None || _tall || Climbing || _hooks || Holding)) Forgets();
        base._PhysicsProcess(delta);
        if (Frozen || RaceLocked) return;
        Works(dt);
        Mends(dt);
        Explains(dt);
    }
}
