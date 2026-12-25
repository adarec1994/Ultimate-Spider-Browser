using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class Swing : RefCounted
{
    internal const uint AnchorMask = 1;
    private const float Near = 9.01f, Far = 75.01f, AngleForward = 0.6983062f, AngleSide = 0.87283915f;
    private const float MinLength = 5f, Gravity = 9.8f * 5f;
    private static readonly Vector3 Up = Vector3.Up;
    private static readonly float[] Drags = [0.042f, 0.035f, 0.03f, 0.026f];
    private static readonly float[] Bearings = [0f, -0.23f, 0.23f, -0.48f, 0.48f, -0.77f, 0.77f, -1.08f, 1.08f, -1.4f, 1.4f];
    private static readonly float[] Elevations = [0f, -0.19f, 0.19f, -0.38f, 0.38f, -0.56f, 0.57f, -0.76f];

    public Vector3 Contact { get; set; }
    public Vector3 Normal { get; set; } = Vector3.Up;
    public Vector3 Pivot { get; set; }
    public float Length { get; set; }
    public float ClearanceLength { get; set; }
    public float Elapsed { get; set; }
    public float Cooldown { get; set; }
    public bool Reeling { get; private set; }
    public int SpeedLevel { get; set; }
    private readonly List<(Vector3 Way, float Time)> _travel = [];
    private Tuning _tuning = new();
    private bool _takingSlack = true;
    private float _slack, _reelTime;

    private static Vector3 Target(Vector3 origin, Vector3 direction, Vector3 cameraForward)
    {
        float angle = MathF.Acos(Math.Clamp(MathF.Abs(direction.Dot(cameraForward)), 0f, 1f));
        float side = 1f - MathF.Pow(1f - angle / (MathF.PI * 0.5f), 2f);
        float reach = Mathf.Lerp(55f, 35f, side);
        float elevation = Mathf.Lerp(AngleForward, AngleSide, side);
        float height = origin.Y + 2f;
        if (height + reach * (MathF.Sin(elevation) - 1f) < 1.5f)
        {
            reach = Math.Clamp((height - 1.5f) * 0.7f / (1f - MathF.Sin(elevation)), 35f, 55f);
            if (height + reach * (MathF.Sin(elevation) - 1f) < 1.5f)
                elevation = Math.Clamp(MathF.Asin(Math.Clamp((1.5f - height + reach) / reach, -1f, 1f)), AngleForward, AngleSide);
        }
        return (direction * MathF.Cos(elevation) + Up * MathF.Sin(elevation)) * reach;
    }

    internal bool Cast(SpiderMan body, Vector3 origin, Vector3 direction, Vector3 cameraForward)
    {
        var aim = Target(origin, direction, cameraForward);
        float floor = body.Ray(origin, origin - Up * 15f)?.Position.Y ?? origin.Y - 15f;
        float allowance = body.IsOnFloor() ? 15f : 10f;
        float drop = Pick(body, origin, aim, floor, allowance, body.City?.WebSurfaces(origin, origin + aim, AnchorMask) ?? []);
        if (drop <= 0f && body.City?.Boxes?.Covers(origin + aim) != true)
            drop = Pick(body, origin, aim, floor, allowance, RayContacts(body, origin, aim, direction));
        if (drop <= 0f) return false;
        _tuning = body.Tuning;
        _takingSlack = true;
        _slack = -1f;
        Reeling = false;
        _reelTime = Elapsed = 0f;
        _travel.Clear();
        float span = origin.DistanceTo(Pivot);
        ClearanceLength = MathF.Min(span, drop - 3f);
        Length = MathF.Max(span - 0.5f, Mathf.Lerp(span, ClearanceLength, 0.25f));
        return true;
    }

    private static Vector3[] RayContacts(SpiderMan body, Vector3 origin, Vector3 aim, Vector3 direction)
    {
        var surfaces = new List<Vector3>();
        float start = MathF.Asin(aim.Normalized().Y);
        foreach (float bearing in Bearings)
        {
            var flat = direction.Rotated(Up, bearing);
            foreach (float offset in Elevations)
            {
                float elevation = start + offset;
                if (elevation is < 0.07f or > 1.48f) continue;
                var ray = flat * MathF.Cos(elevation) + Up * MathF.Sin(elevation);
                if (body.Ray(origin, origin + ray * Far, AnchorMask) is not { } hit) continue;
                surfaces.Add(hit.Position);
                surfaces.Add(hit.Normal);
            }
        }
        return surfaces.ToArray();
    }

    public float Pick(SpiderMan body, Vector3 origin, Vector3 aim, float floor, float allowance, Vector3[] surfaces)
    {
        var forward = aim.Normalized();
        float best = float.PositiveInfinity, bestDrop = 0f;
        for (int i = 0; i + 1 < surfaces.Length; i += 2)
        {
            if (i >= 40 && (i & 2) != 0) continue;
            Vector3 point = surfaces[i], surface = surfaces[i + 1];
            var diff = point - origin - aim;
            float score = diff.LengthSquared() * (2f - forward.Dot(diff.Normalized()));
            if (score >= best) continue;
            var candidate = point;
            if (MathF.Abs(surface.Y) < 0.5f) candidate += surface * 5f;
            var arm = candidate - origin;
            float radius = arm.Length();
            if (radius <= Near || radius >= Far || candidate.Y <= floor + 1f + Near) continue;
            if (arm.Dot(forward) <= radius * MathF.Cos(30f)) continue;
            var low = new Vector3(candidate.X, floor + 1f, candidate.Z);
            float drop = candidate.Y - (body.Ray(candidate + surface * 0.2f, low + surface * 0.2f)?.Position.Y ?? low.Y);
            if (drop < Near || radius - drop > allowance || !Sees(body, origin, candidate.MoveToward(origin, 0.01f))) continue;
            Normal = surface;
            Contact = point;
            Pivot = candidate;
            best = score;
            bestDrop = drop;
        }
        return bestDrop;
    }

    private static bool Sees(SpiderMan body, Vector3 origin, Vector3 point)
    {
        float rise = point.Y - origin.Y;
        var level = rise > 2f ? origin.Lerp(point, 2f / rise) : origin;
        return (rise <= 2f || body.Ray(origin + Up * 2f, level, AnchorMask) == null) && body.Ray(level, point, AnchorMask) == null;
    }

    internal void Wrap(Vector3 point, float gap)
    {
        Pivot = Contact = point;
        Length = gap;
    }

    internal static Vector3 Resist(Vector3 v, float excess, float amount, float horizontal, float vertical, float dt)
    {
        float speed = v.Length();
        if (excess < 0.01f || speed <= 0.001f) return v;
        float weight = v.Slide(Up).Length() * excess / (speed * speed);
        return v.MoveToward(Vector3.Zero, excess * excess * amount * Mathf.Lerp(vertical, horizontal, weight) * dt);
    }

    internal Vector3 Drag(Vector3 v, float dt) => Resist(v,
        v.Length() - _tuning.Get($"physics_swing_drag_min_speed_{SpeedLevel}", 7f - SpeedLevel),
        _tuning.Get($"physics_swing_drag_{SpeedLevel}", Drags[SpeedLevel]), _tuning.Get("physics_swing_drag_horz_scale", 1f),
        v.Y > 0f ? _tuning.Get("physics_swing_drag_up_scale", 0.8f) : _tuning.Get("physics_swing_drag_down_scale", 1.1f), dt);

    private void AdjustLength(SpiderMan body, Vector3 origin, float span, bool climb, float dt)
    {
        float left = span;
        if (_slack < 0f) _slack = span;
        if (_takingSlack && ClearanceLength + 0.01f > _slack) _takingSlack = false;
        if (_takingSlack)
        {
            float wanted = ClearanceLength * _tuning.Get("swing_ground_avoidance_height_multiplier", 1f);
            float height = body.Ray(origin, origin - Up * 15f) is { } hit ? origin.Y - hit.Position.Y : wanted;
            float near = height <= 0f ? 1f : height < wanted ? 1f - height / wanted : 0f;
            float taken = near * Math.Clamp(_slack - ClearanceLength, 0.1f, 20f) * 4.5f * dt;
            Length -= taken;
            left -= taken;
            if (_slack > taken) _slack -= taken;
        }
        else if (_slack <= 0f) Pivot = Pivot.Lerp(Contact, 0.8f * dt);
        else if (MathF.Abs((origin - Pivot).Y) > span * 0.85f && _slack * 1.2f > span) _slack = 0f;
        if (span + 0.1f < _slack) Length = _slack = (_slack + span) * 0.5f;
        Reeling = climb && Length > MinLength;
        _reelTime = climb ? _reelTime + dt : 0f;
        if (Reeling)
        {
            float pulled = (_reelTime < _tuning.Get("reel_buttons_delay") ? 11f : 10f) * dt;
            Length -= pulled;
            if (_slack > 0f) _slack -= pulled;
        }
        if (left < MinLength) Length = MinLength;
    }

    internal Vector3 Advance(SpiderMan body, Vector3 origin, Vector3 v, Vector3 move, bool boost, bool climb, float dt, out Vector3 lag)
    {
        Elapsed += dt;
        lag = Vector3.Zero;
        float span = (origin - Pivot).Length();
        if (span < 0.01f) return v;
        AdjustLength(body, origin, span, climb, dt);
        var arm = origin - Pivot;
        var down = arm.Normalized();
        var frame = body.SwingMotion.Frame;
        Vector3 up = frame.Y, heading = -frame.Z;
        var drive = move.Normalized();
        if (move.LengthSquared() <= 0.01f) drive = _takingSlack ? Vector3.Zero : heading * Mathf.Lerp(0.6f, 0f, Math.Clamp(Elapsed / 2f, 0f, 1f));
        var forces = Vector3.Down * (Gravity * dt);
        if (drive.LengthSquared() > 0.01f)
        {
            var tilt = up.Slide(Up);
            float gain = 1f + 0.5f * drive.Dot(tilt.LengthSquared() * Length * Length >= 0.0001f ? tilt.Normalized() : up);
            float leverage = Mathf.Lerp(1f, 3.5f, Math.Clamp((ClearanceLength - 15f) / 45f, 0f, 1f));
            float thrust = v.Length() >= 15f ? 20f : 20f * MathF.Max(0f, up.Y);
            forces += (drive * (gain * leverage * thrust * dt)).Slide(up);
        }
        float angle = MathF.Acos(Math.Clamp(-down.Y, -1f, 1f));
        float low = Mathf.DegToRad(_tuning.Get("boost_min_angle", -90f));
        float high = Mathf.DegToRad(_tuning.Get("boost_max_angle", 90f));
        if (angle > high) Cooldown = 0f;
        var push = AverageTravel(v, heading, dt);
        if (angle <= high && boost && Cooldown <= 0f)
        {
            float taper = Math.Clamp((angle - low) / MathF.Max(0.001f, high - low), 0f, 1f);
            forces += push * (_tuning.Get("boost_force", 50f) * (1f - taper * taper));
            Cooldown = _tuning.Get("boost_cooldown", 1f);
        }
        lag = forces * 0.5f;
        float give = (1f - MathF.Abs(down.Y)) * _tuning.Get("swing_entry_smoothing", 0.5f) * 50f * dt;
        return Constrain(arm, v + lag, Length, give, dt) + lag;
    }

    private Vector3 AverageTravel(Vector3 v, Vector3 fallback, float dt)
    {
        _travel.Insert(0, (v.Normalized(), dt));
        var total = Vector3.Zero;
        float left = 0.3f;
        for (int i = 0; i < _travel.Count; i++)
        {
            float part = MathF.Min(left, _travel[i].Time);
            total += _travel[i].Way * part;
            left -= part;
            if (left > 0.000001f) continue;
            _travel.RemoveRange(i + 1, _travel.Count - i - 1);
            break;
        }
        return total.LengthSquared() > 0.000001f ? total.Normalized() : fallback;
    }

    public Vector3 Constrain(Vector3 arm, Vector3 v, float limit, float give, float dt)
    {
        var next = arm + v * dt;
        float reach = next.Length();
        if (reach <= limit) return v;
        return (next * ((limit + (reach - limit) * Math.Clamp(give, 0f, 1f)) / reach) - arm) / dt;
    }

    internal Vector3 JumpVelocity(Vector3 v)
    {
        float speed = v.Length();
        v.Y = MathF.Max(0f, v.Y * _tuning.Get("jump_from_swing_y_bias", 1f));
        v = v.Normalized() * speed * _tuning.Get("jump_from_swing_vel_mul", 1f);
        float flat = v.Slide(Up).Length();
        if (flat > 35f) v *= 35f / flat;
        float threshold = _tuning.Get("web_swing_jump_nerf_threshhold", 0.4f);
        if (Elapsed < threshold) v *= MathF.Pow(Elapsed / threshold, 2f);
        return v;
    }
}
