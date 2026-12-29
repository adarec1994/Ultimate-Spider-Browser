using Godot;
using System;

namespace SpiderBrowser.Player;

public partial class WebZip : RefCounted
{
    private static readonly Vector3 Up = Vector3.Up;
    private static readonly float[] Bows = [0f, 0.4f, 0.85f, 1.35f, 2f];
    public Vector3 Contact { get; private set; }
    public Vector3 Normal { get; private set; }
    public Vector3 Launch { get; private set; }
    public Vector3 Momentum { get; private set; }
    public Vector3 Departure { get; private set; }
    public Vector3 Direction { get; private set; }
    public Vector3 FlightVelocity { get; private set; }
    public float Duration { get; private set; }
    public float Elapsed { get; private set; }
    public float Travel { get; private set; }
    public float Clearance { get; private set; }
    public float ReleaseTime { get; private set; }
    public bool Crawling { get; private set; }
    public bool RoofExit { get; private set; }
    public bool Grounded { get; private set; }
    public bool JumpQueued { get; set; }
    public string State { get; private set; } = "";
    private Vector3 _rootOffset = Up * 0.81f, _start, _goal;
    private float _shotTime, _castGravity;

    internal static Vector3 ActorAim(SpiderMan body) =>
        body.Facing.Slide(body.Wall != Vector3.Zero ? body.Wall : Up).Normalized();

    private static Vector3? TangentOffset(SpiderMan body, Vector3 center, Vector3 axis)
    {
        var half = axis * 0.5f;
        var pos = body.Ray(center, center + half);
        var neg = body.Ray(center, center - half);
        if (pos == null && neg == null)
        {
            pos = body.Ray(center - axis * 0.15f, center + half);
            neg = body.Ray(center + axis * 0.15f, center - half);
        }
        if (pos != null && neg != null) return null;
        if (pos is { } right) return right.Position - half - center;
        if (neg is { } left) return left.Position + half - center;
        return Vector3.Zero;
    }

    private Hit? Usable(SpiderMan body, Hit? candidate)
    {
        if (candidate is not { } hit || hit.Position.Y < -10000f) return null;
        var n = hit.Normal;
        if (n.IsZeroApprox() || (Crawling && !body.Holds(hit.Position, n))) return null;
        if (!Crawling && n.Y <= 0.732421875f && body.City?.IsWater(hit.Position) == true) return null;
        var tangent = n.Cross(MathF.Abs(n.Y) > 0.99f ? Vector3.Right : Up).Normalized();
        var center = hit.Position + n * 0.025f;
        if (TangentOffset(body, center, tangent) is not { } across) return null;
        if (TangentOffset(body, center, tangent.Cross(n)) is not { } along) return null;
        var shift = across + along;
        if (shift.IsZeroApprox()) return hit;
        var point = center + shift;
        return body.Ray(point, point - n * 0.1f) == null ? null : hit with { Position = hit.Position + shift };
    }

    private bool Select(SpiderMan body, Hit? candidate)
    {
        if (Usable(body, candidate) is not { } hit) return false;
        Contact = hit.Position;
        Normal = hit.Normal;
        return true;
    }

    private bool Search(SpiderMan body, Vector3 aim, float reach)
    {
        var end = _start + aim * MathF.Min(reach, 100f);
        if (body.Ray(_start, end) is { } direct) return Select(body, direct);
        var side = Up.Cross(aim).Normalized();
        var down = side.Cross(aim).Normalized();
        bool Probe(Vector3 from, Vector3 to) => Select(body, body.Ray(from, from.MoveToward(to, 100f)));
        if (Probe(_start, end + down) || Probe(_start, end - down) || Probe(_start, end + side) || Probe(_start, end - side))
            return true;
        if (Grounded) return Probe(_start + Up, end + down * 2f) || Probe(_start + Up, end + down * 3f);
        bool Tilted(string key, float fallback)
        {
            float angle = Mathf.DegToRad(body.Tuning.Get(key, fallback));
            return Probe(_start, end + (aim * MathF.Cos(angle) + down * MathF.Sin(angle)) * reach);
        }
        return Tilted("web_zip_angle1", 15f) || Tilted("web_zip_angle2", 30f);
    }

    private Vector3 WallPoint(float t) => _start.Lerp(_goal, t) + Departure * (4f * t * (1f - t) * Clearance);

    private bool ClearPath(SpiderMan body)
    {
        int steps = Clearance == 0f ? 1 : 12;
        var from = _start;
        for (int i = 1; i <= steps; i++)
        {
            var next = WallPoint((float)i / steps);
            if (!body.Passes(from, next)) return false;
            from = next;
        }
        return true;
    }

    private bool WallTarget(SpiderMan body, Vector3 end, bool atRoof = false)
    {
        var probe = body.Ray(end + Departure, end - Departure * 2f);
        if (probe == null || probe.Value.Normal.Dot(Departure) < 0.75f) return false;
        if (Usable(body, probe) is not { } hit
            || (hit.Position - _start).Dot(Direction) < (atRoof ? 0.75f : 4f)) return false;
        _goal = hit.Position + hit.Normal * body.WallPlant;
        foreach (float bow in Bows)
        {
            Clearance = bow;
            if (!ClearPath(body)) continue;
            Contact = hit.Position;
            Normal = hit.Normal;
            RoofExit = atRoof;
            return true;
        }
        return false;
    }

    private bool AlongWall(SpiderMan body, Vector3 aim)
    {
        float reach = body.Tuning.Get("web_zip_from_crawl_max_length", 20f);
        Departure = body.Wall.Normalized();
        Direction = aim.Slide(Departure).Normalized();
        if (Direction.IsZeroApprox() || (Direction.Y < -0.2f && body.IsOnFloor()))
            Direction = Up.Slide(Departure).Normalized();
        if (WallTarget(body, _start + Direction * reach)) return true;
        var inside = _start - Departure;
        var edge = body.Ray(inside + Direction * reach, inside);
        if (Direction.Y > 0.8f && edge is { } top && top.Normal.Y > 0.73f && top.Position.Y > _start.Y + 1.5f
            && WallTarget(body, _start + Direction * ((top.Position.Y - _start.Y - 0.62f) / Direction.Y), true))
            return true;
        if (body.Ray(_start, _start + Direction * reach) is { } obstacle)
        {
            var behind = obstacle.Position + obstacle.Normal;
            if (_start.DistanceSquaredTo(behind) > 4f && WallTarget(body, behind)) return true;
        }
        if (edge is not { } lip) return false;
        float distance = (lip.Position - _start).Dot(Direction) - 0.5f;
        return distance >= 4f && WallTarget(body, _start + Direction * distance);
    }

    internal Basis WallFrame()
    {
        var first = Basis.LookingAt(Direction, Departure);
        var last = Basis.LookingAt(Direction.Slide(Normal).Normalized(), Normal);
        return first.Slerp(last, Travel / Duration).Orthonormalized();
    }

    internal bool Pull { get; private set; }
    internal string FlightState => Grounded ? "IdleZipLineToFly" : Pull ? "JumpFly" : "JumpToFly";

    internal float Cast => Math.Clamp((Elapsed - _shotTime) / MathF.Max(ReleaseTime - _shotTime, 0.01f), 0f, 1f);

    internal bool StrandActive =>
        Elapsed + 0.00001f >= _shotTime && (Crawling || Elapsed + 0.00001f < ReleaseTime);

    internal bool Begin(SpiderMan body, Vector3 aim, bool takeoff)
    {
        var tuning = body.Tuning;
        if (!tuning.Flag("loco_allow_web_zip", true)) return false;
        Crawling = body.Wall != Vector3.Zero;
        if (!Crawling)
        {
            aim = aim.Slide(Up).Normalized();
            if (aim.IsZeroApprox()) return false;
        }
        _rootOffset = body.RootOffset;
        _start = body.GlobalPosition + _rootOffset;
        Grounded = (body.IsOnFloor() || takeoff) && !Crawling;
        if (!(Crawling ? AlongWall(body, aim) : Search(body, aim, tuning.Get("web_zip_max_length", 40f)))) return false;
        State = Crawling ? "CrawlToZip" : Grounded ? "ZipJumpPull" : "FallZipJump";
        Pull = Grounded || body.Transitions.TryGetValue(State, out var next) && Array.IndexOf(next, "IdleZipLineToFly") >= 0;
        float[] times = body.Motion.ActionTimes(State);
        _shotTime = times.Length > 0 ? times[0] : 0.1f;
        ReleaseTime = times.Length > 1 ? times[^1] : Crawling ? 0.6f : 0.4f;
        if (Crawling && tuning.Flag("has_tentacle_zip") && times.Length == 1)
        {
            ReleaseTime = times[0];
            var shot = Array.Find(body.Motion.Signals(State), s => s.Arg(0).Equals("zip", StringComparison.OrdinalIgnoreCase));
            _shotTime = shot?.Time ?? 0.1f;
        }
        var delta = Contact - _start;
        var flat = delta.Slide(Up);
        if (Crawling)
        {
            float span = delta.Length() / MathF.Max(1f, tuning.Get("web_zip_speed", 30f));
            Duration = MathF.Max(span * span, MathF.Max(0.1f, flat.Length() / 30f));
            Launch = (_goal - _start) / Duration;
        }
        else if (Grounded)
        {
            float height = MathF.Max(0.01f, tuning.Get("jump_zip_ground_height", 2f));
            float gravity = 9.8f * tuning.Get("physics_gravity_normal", 3.75f);
            float rise = MathF.Sqrt(2f * height * gravity);
            Duration = 2f * rise / gravity;
            Launch = aim * (tuning.Get("jump_zip_ground_distance", 20f) / Duration) + Up * rise;
        }
        else
        {
            _castGravity = 9.8f * (body.Air.GravityScale > 0f ? body.Air.GravityScale : tuning.Get("physics_gravity_normal", 3.75f));
            LaunchVelocity(body);
        }
        return true;
    }

    internal Vector3 LaunchVelocity(SpiderMan body)
    {
        if (Grounded || Crawling) return Launch;
        var tuning = body.Tuning;
        var delta = Contact - (body.GlobalPosition + _rootOffset);
        Momentum = body.Velocity.Slide(Up).LimitLength(10f);
        float gravity = 9.8f * tuning.Get("physics_gravity_normal", 3.75f);
        float apex = MathF.Max(delta.Y + tuning.Get("web_zip_arc_height", 4f), 0.5f);
        float rise = MathF.Sqrt(2f * gravity * apex);
        Duration = rise / gravity + MathF.Sqrt(2f * (apex - delta.Y) / gravity);
        Launch = delta.Slide(Up).LimitLength(tuning.Get("web_zip_distance_limit", 30f)) / Duration + Up * rise + Momentum;
        return Launch;
    }

    public bool CanRecast(Vector3 velocity) =>
        !Crawling && Travel > 0f && -velocity.Y > 0.2f * velocity.Slide(Up).Length();

    internal Vector3 Advance(SpiderMan body, Vector3 steering, float dt, out Vector3 lag)
    {
        lag = Vector3.Zero;
        Elapsed += dt;
        float before = Travel;
        if (Elapsed <= ReleaseTime + 0.000001f)
        {
            if (Grounded || Crawling) return Vector3.Zero;
            var velocity = body.Velocity;
            float drop = _castGravity * dt;
            lag = Vector3.Down * (drop * 0.5f);
            return velocity.Slide(Up).LimitLength(30f) + Up * (velocity.Y - drop);
        }
        if (before == 0f) FlightVelocity = LaunchVelocity(body);
        Travel = Math.Clamp(Elapsed - ReleaseTime, 0f, Duration);
        if (Travel <= before) return Vector3.Zero;
        if (Crawling) return (WallPoint(Travel / Duration) - WallPoint(before / Duration)) / dt;
        float flight = Travel - before;
        float previous = FlightVelocity.Y;
        FlightVelocity = body.Air.Step(body, FlightVelocity, steering, flight, out _);
        var average = FlightVelocity;
        average.Y = (previous + FlightVelocity.Y) * 0.5f;
        return average * (flight / dt);
    }
}
