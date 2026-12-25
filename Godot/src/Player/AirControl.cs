using Godot;
using System;

namespace SpiderBrowser.Player;

public enum JumpType
{
    Fall, Run, Double, DoubleIdle, OffWall, WallRelease, WallIdle, WallRun, WallCrawl, ToSwing,
    SlowSwing, FastSwing, ZipGround, ZipAir, GlassHouse, SuperRun, SuperWallIdle, SuperWall, InstantSuperWall, OffPole
}

public partial class AirControl : RefCounted
{
    private static readonly Vector3 Up = Vector3.Up;
    public JumpType Type { get; private set; }
    public float Strength { get; private set; } = 0.4f;
    public float GravityScale { get; private set; }
    private float _ramp, _drag, _since;
    private Vector3 _feedback;
    private bool _launched, _released, _falling;

    internal bool OffWall => Type is >= JumpType.OffWall and <= JumpType.WallCrawl;
    private bool Super => Type is >= JumpType.SuperRun and <= JumpType.InstantSuperWall;
    internal bool Stops => Type is JumpType.Run or JumpType.Double or JumpType.DoubleIdle or JumpType.OffPole || OffWall && Type != JumpType.WallRelease;
    private bool Settled => Type is not (JumpType.OffWall or JumpType.WallIdle or JumpType.WallRun or JumpType.WallCrawl)
        || (_launched && _since > 0.2f);
    internal bool AllowsWallJump => Settled && Type is not (JumpType.ZipGround or JumpType.ZipAir or JumpType.GlassHouse);
    internal bool AllowsDouble => Settled && Type is not (JumpType.Double or JumpType.DoubleIdle or JumpType.GlassHouse);

    internal void Begin(JumpType type = JumpType.Fall)
    {
        Type = type;
        _feedback = Vector3.Zero;
        _drag = _since = GravityScale = 0f;
        _released = _falling = false;
        _launched = !OffWall;
        (Strength, _ramp) = type switch
        {
            JumpType.Fall => (0.4f, 0f),
            >= JumpType.OffWall and <= JumpType.WallCrawl => (0.4f, 0.5f),
            JumpType.ZipGround or JumpType.GlassHouse => (0f, 0f),
            JumpType.ZipAir => (0f, 2f),
            _ => (1f, 0f)
        };
    }

    internal void Launch()
    {
        _launched = true;
        _since = 0f;
    }

    private Vector3 Steer(SpiderMan body, Vector3 flat, Vector3 direction, float dt)
    {
        var tuning = body.Tuning;
        Strength = MathF.Min(1f, Strength + _ramp * dt);
        if (direction.IsZeroApprox())
        {
            flat += _feedback.LimitLength(tuning.Get("jets_decay_limit", 0.5f));
            _feedback *= tuning.Get("jets_decay_coeff", 0.6f);
        }
        else
        {
            var impulse = direction.Normalized() * (35f * Strength * dt);
            _feedback = (_feedback * tuning.Get("jets_force_feedback", 0.6f) - impulse)
                .LimitLength(tuning.Get("jets_force_limit", 2f));
            flat = (flat + impulse).LimitLength(MathF.Max(8f, flat.Length()));
            if (body.IsOnWall())
            {
                var normal = body.GetWallNormal().Slide(Up).Normalized();
                if (flat.Dot(normal) < 0f) flat = flat.Slide(normal);
            }
        }
        if (flat.LengthSquared() > 33f * 33f)
        {
            _drag += (2.3f + 0.25f * _drag) * dt;
            flat = flat.MoveToward(Vector3.Zero, _drag);
        }
        else _drag = 0f;
        return flat;
    }

    internal Vector3 Step(SpiderMan body, Vector3 velocity, Vector3 direction, float dt, out Vector3 lag)
    {
        var tuning = body.Tuning;
        var flat = velocity.Slide(Up);
        float vertical = velocity.Y;
        _since += dt;
        if (Type is >= JumpType.Run and <= JumpType.WallCrawl and not JumpType.WallRelease || Super || Type == JumpType.OffPole)
        {
            bool held = Super ? body.Controls.Swing != 0
                : !SpiderMan.Deaf && (Input.IsPhysicalKeyPressed(Key.Space) || Input.IsJoyButtonPressed(0, JoyButton.A));
            _released |= !held;
            if (_released && vertical > -tuning.Get("jump_mario_peak"))
            {
                vertical -= tuning.Get("jump_mario_power", 45f) * dt;
                flat *= 1f - 0.5f * dt;
            }
        }
        flat = Steer(body, flat, direction, dt);
        if (vertical < 0f && !_falling)
        {
            _falling = true;
            GravityScale = tuning.Get("jump_gravity_peak", 2f);
        }
        GravityScale = _falling
            ? Mathf.MoveToward(GravityScale, tuning.Get("jump_gravity_fall", 3.78f), tuning.Get("jump_gravity_mod_speed", 8.5f) * dt)
            : tuning.Get("jump_gravity_initial", 3f);
        var pull = Up * (-9.8f * GravityScale * dt);
        lag = pull * 0.5f;
        return flat + Up * vertical + pull;
    }

    internal static Vector3 Drag(SpiderMan body, Vector3 v, float dt)
    {
        var tuning = body.Tuning;
        return Swing.Resist(v, v.Length() - tuning.Get("physics_normal_drag_min_speed"), tuning.Get("physics_normal_drag", 0.0013f),
            tuning.Get("physics_normal_drag_horz_scale", 1f),
            v.Y > 0f ? tuning.Get("physics_normal_drag_up_scale", 0.9f) : tuning.Get("physics_normal_drag_down_scale", 0.85f), dt);
    }
}
