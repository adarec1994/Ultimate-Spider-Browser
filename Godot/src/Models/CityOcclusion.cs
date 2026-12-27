using Godot;
using System;
using System.Collections.Generic;
using System.Runtime.Intrinsics;

namespace SpiderBrowser.Models;

internal sealed class CityOcclusion(BoxWorld boxes)
{
    internal const uint Unseen = 1 << 22, UnseenOutside = 1 << 23;
    private const float Reach = 100f, Behind = 20f, Narrow = 0.8f, LeastArea = 16f, LeastShare = 0.01875f, LeastSize = 20f, Touching = 0.01f;
    private const int MostQuads = 399, Kept = 11, Tried = 3, LeastHidden = 1;

    private readonly record struct Quad(Vector3 A, Vector3 B, Vector3 C, Vector3 D);

    private readonly struct SidePlanes
    {
        private readonly Vector128<float> _x, _y, _z, _d, _width, _height, _depth;

        public SidePlanes(Plane a, Plane b, Plane c, Plane d)
        {
            _x = Vector128.Create(a.Normal.X, b.Normal.X, c.Normal.X, d.Normal.X);
            _y = Vector128.Create(a.Normal.Y, b.Normal.Y, c.Normal.Y, d.Normal.Y);
            _z = Vector128.Create(a.Normal.Z, b.Normal.Z, c.Normal.Z, d.Normal.Z);
            _d = Vector128.Create(a.D, b.D, c.D, d.D);
            _width = Vector128.Abs(_x);
            _height = Vector128.Abs(_y);
            _depth = Vector128.Abs(_z);
        }

        private Vector128<float> Distances(Vector3 centre) => _x * centre.X + _y * centre.Y + _z * centre.Z - _d;
        private Vector128<float> Extents(Vector3 half) => _width * half.X + _height * half.Y + _depth * half.Z;

        public bool Outside(Vector3 centre, float radius) => Vector128.GreaterThanAny(Distances(centre), Vector128.Create(radius));
        public bool Outside(Vector3 centre, Vector3 half) => Vector128.GreaterThanAny(Distances(centre), Extents(half));
        public bool Contains(Vector3 centre, Vector3 half) => !Vector128.GreaterThanAny(Distances(centre) + Extents(half), Vector128<float>.Zero);
    }

    private sealed class Occluder
    {
        public Quad Shape;
        public int Hidden;
        private SidePlanes _sides;
        private Plane _face;
        private Vector3 _extent;

        public void Aim(Vector3 eye)
        {
            var (a, b, c, d) = Shape;
            _sides = new(Away(eye, a, b, c), Away(eye, b, c, d), Away(eye, c, d, a), Away(eye, d, a, b));
            var face = new Plane((b - a).Cross(c - a).Normalized(), a);
            _face = face.DistanceTo(eye) < 0f ? -face : face;
            _extent = _face.Normal.Abs();
        }

        private static Plane Away(Vector3 eye, Vector3 from, Vector3 to, Vector3 within)
        {
            var side = new Plane((from - eye).Cross(to - eye).Normalized(), eye);
            return side.DistanceTo(within) > 0f ? -side : side;
        }

        public bool Hides(Vector3 centre, float radius) =>
            !_sides.Outside(centre, -radius) && _face.DistanceTo(centre) + radius <= 0f;

        public bool Hides(Vector3 centre, Vector3 half) =>
            _sides.Contains(centre, half) && _face.DistanceTo(centre) + half.Dot(_extent) <= 0f;
    }

    internal sealed class Follower(Node3D root, float height, float radius)
    {
        public Node3D Root { get; } = root;
        public ulong Id { get; } = root.GetInstanceId();
        public Vector3 Centre => Root.GlobalPosition + Vector3.Up * height;
        public float Radius { get; } = radius;
        public bool Hidden { get; set; }
        public bool Seen { get; set; } = true;
        internal readonly List<(VisualInstance3D Part, uint Layers)> Veiled = [];
    }

    private sealed class Fixed(GeometryInstance3D node, Vector3 centre, Vector3 half)
    {
        public readonly Vector3 Centre = centre, Half = half;
        public readonly float Radius = half.Length(), Horizontal = Extent(half);
        private readonly bool _casts = node.CastShadow == GeometryInstance3D.ShadowCastingSetting.On;
        private readonly uint _layers = node.Layers;
        private readonly float _begin = MathF.Max(0, node.VisibilityRangeBegin - node.VisibilityRangeBeginMargin - Travel);
        private readonly float _end = node.VisibilityRangeEnd > 0 ? node.VisibilityRangeEnd + node.VisibilityRangeEndMargin + Travel : float.PositiveInfinity;
        private bool _hidden;

        public bool InRange(Vector3 eye)
        {
            float d = Centre.DistanceSquaredTo(eye);
            return d >= _begin * _begin && d <= _end * _end;
        }

        public void Hide(bool hidden)
        {
            if (hidden == _hidden) return;
            _hidden = hidden;
            if (!GodotObject.IsInstanceValid(node)) return;
            if (_casts) node.CastShadow = hidden ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly : GeometryInstance3D.ShadowCastingSetting.On;
            else node.Layers = hidden ? (_layers & CityWorld.Outside) != 0 ? UnseenOutside : Unseen : _layers;
        }
    }

    private const float Travel = 24f;
    private Vector3 _scanned = Vector3.Inf;
    private readonly List<Quad> _quads = [];
    private readonly List<Occluder> _occluders = [], _spare = [];
    private readonly List<BoxWorld.Box> _near = [];
    private readonly List<Fixed> _fixed = [], _inRange = [];
    private readonly List<Follower> _followers = [];
    private readonly Dictionary<ulong, Follower> _followed = [];
    private readonly Plane[] _sides = new Plane[6];
    private SidePlanes _frustum;
    private readonly List<(Vector3 Center, Vector3 Half)> _water = [], _shore = [];
    private readonly List<Occluder> _walls = [];
    private int _turn;

    public int Occluders => _occluders.Count;
    public int Hidden { get; private set; }

    internal void Coast(Image mask, Aabb bounds)
    {
        if (mask.GetFormat() != Image.Format.Rgba8) return;
        var data = mask.GetData();
        var map = CityWorld.CoastMap;
        int width = mask.GetWidth(), height = mask.GetHeight();
        float dx = map.Z / width, dz = -map.W / height;
        int step = Math.Max(1, width / 48);
        for (int y = 0; y < height; y += step)
            for (int x = 0; x < width; x += step)
            {
                int right = Math.Min(x + step, width), bottom = Math.Min(y + step, height);
                int x0 = right, x1 = x, y0 = bottom, y1 = y;
                for (int j = y; j < bottom; ++j)
                    for (int i = x; i < right; ++i)
                    {
                        if (data[(j * width + i) * 4 + 3] == 0) continue;
                        x0 = Math.Min(i, x0);
                        y0 = Math.Min(j, y0);
                        x1 = Math.Max(i + 1, x1);
                        y1 = Math.Max(j + 1, y1);
                    }
                if (x0 >= x1) continue;
                var center = new Vector3(map.X + dx * (x0 + x1) * 0.5f, bounds.GetCenter().Y, -map.Y + dz * (y0 + y1) * 0.5f);
                var half = new Vector3(MathF.Abs(dx) * (x1 - x0 + 1.1f), bounds.Size.Y + 0.1f, MathF.Abs(dz) * (y1 - y0 + 1.1f)) * 0.5f;
                _water.Add((center, half));
            }
    }

    internal sealed class Front(Node3D root, List<WorldBatch.Panel> walls, float distance)
    {
        public readonly Node3D Root = root;
        public readonly List<WorldBatch.Panel> Walls = walls;
        public readonly Rect2 Area = Nearby(walls).Grow(distance);
        public readonly float RangeSquared = distance * distance;

        private static Rect2 Nearby(List<WorldBatch.Panel> walls)
        {
            var bounds = new Rect2(walls[0].A, Vector2.Zero);
            foreach (var wall in walls) bounds = bounds.Expand(wall.A).Expand(wall.B);
            return bounds;
        }
    }

    private const float ReflectionRange = 955f;
    private const int Sectors = 1024;
    private const float Angles = Sectors / MathF.Tau;

    private struct Sector
    {
        public float Near, Above, Below, Water;

        public readonly bool Covers(float near, float above, float below, bool water) =>
            water ? Water <= near : Near <= near && Above >= above && Below >= below;
    }

    internal List<Front> Fronts = [];
    private readonly Sector[] _limits = new Sector[Sectors];
    private bool _mapped;
    private Vector3 _eye;

    private void Survey(Camera3D camera, Vector3 eye, bool culls)
    {
        _mapped = false;
        if (!culls || Fronts.Count == 0 || (camera.CullMask & CityWorld.Outside) == 0 || eye.Y > 225f ||
            camera.Projection != Camera3D.ProjectionType.Perspective) return;
        _eye = eye;
        var here = new Vector2(eye.X, eye.Z);
        var back = camera.GlobalBasis.Z;
        var facing = MathF.Abs(back.Y) < 0.7f ? new Vector2(-back.X, -back.Z) : Vector2.Zero;
        _mapped = true;
        float height = _water.Count == 0 ? float.PositiveInfinity : eye.Y - _water[0].Center.Y + _water[0].Half.Y;
        float surface = _water.Count == 0 ? 0f : MathF.Max(0f, eye.Y - _water[0].Center.Y - _water[0].Half.Y);
        float clip = MathF.Max(0.5f, camera.Near * 6f);
        Array.Fill(_limits, new Sector { Near = float.PositiveInfinity, Water = float.PositiveInfinity });
        foreach (var block in Fronts)
        {
            if (!block.Area.HasPoint(here) || !block.Root.IsVisibleInTree()) continue;
            foreach (var wall in block.Walls)
            {
                if (wall.Bottom >= eye.Y) continue;
                var a = wall.A - here;
                var b = wall.B - here;
                float far = MathF.Max(a.LengthSquared(), b.LengthSquared());
                if (far > block.RangeSquared || facing.Dot(a) < -2f && facing.Dot(b) < -2f) continue;
                float side = a.Cross(b);
                float width = a.DistanceSquaredTo(b);
                if (wall.Cull && side >= 0f || side * side <= clip * clip * width) continue;
                if (wall.Top <= eye.Y)
                {
                    float drop = (eye.Y - wall.Top) * ReflectionRange;
                    if (surface <= 0f || side * side * surface * surface <= drop * drop * width) continue;
                }
                if (here.DistanceSquaredTo(wall.Origin) >= wall.ReachSquared) continue;
                float range = 1f + MathF.Sqrt(far) * 1.02f;
                float above = (wall.Top - eye.Y) / range;
                float below = (eye.Y - wall.Bottom) / range;
                float water = height > 0 ? MathF.Max(range, height / below) : float.PositiveInfinity;
                float left = MathF.Atan2(a.Y, a.X) * Angles;
                float right = MathF.Atan2(b.Y, b.X) * Angles;
                if (MathF.Abs(left - right) > Sectors / 2)
                {
                    if (left < right) left += Sectors;
                    else right += Sectors;
                }
                float margin = 0.012f * Angles / MathF.Sqrt(MathF.Min(a.LengthSquared(), b.LengthSquared()));
                int start = Mathf.CeilToInt(MathF.Min(left, right) + margin);
                int end = Mathf.FloorToInt(MathF.Max(left, right) - margin);
                for (int i = start; i < end; ++i)
                {
                    ref var sector = ref _limits[i & (Sectors - 1)];
                    sector.Water = MathF.Min(sector.Water, water);
                    if (above <= 0f || sector.Near < range) continue;
                    sector.Near = range;
                    sector.Above = above;
                    sector.Below = below;
                }
            }
        }
    }

    private static float Extent(Vector3 half) => MathF.Sqrt(half.X * half.X + half.Z * half.Z) + 0.25f;

    private bool Screened(Vector3 center, Vector3 half, float radius, bool water)
    {
        var way = center - _eye;
        float d = MathF.Sqrt(way.X * way.X + way.Z * way.Z);
        float near = d - radius;
        if (near <= 1f) return false;
        float angle = MathF.Atan2(way.Z, way.X) * Angles;
        float above = (way.Y + half.Y + 0.2f) / near;
        float below = (half.Y - way.Y + 0.2f) / near;
        ref var middle = ref _limits[Mathf.FloorToInt(angle) & (Sectors - 1)];
        if (!middle.Covers(near, above, below, water)) return false;
        float spread = MathF.Asin(radius / d) * Angles;
        int last = Mathf.FloorToInt(angle + spread);
        for (int i = Mathf.FloorToInt(angle - spread); i <= last; ++i)
        {
            ref var sector = ref _limits[i & (Sectors - 1)];
            if (!sector.Covers(near, above, below, water)) return false;
        }
        return true;
    }

    private Vector3 _coastEye = Vector3.Inf;
    private int _aimed;

    internal bool Reflections(Vector3 eye)
    {
        if (_water.Count == 0) return true;
        if (eye.DistanceSquaredTo(_coastEye) >= Travel * Travel)
        {
            _coastEye = eye;
            _shore.Clear();
            foreach (var area in _water)
            {
                var near = ((area.Center - eye).Abs() - area.Half).Max(Vector3.Zero);
                if (near.LengthSquared() <= (ReflectionRange + Travel) * (ReflectionRange + Travel)) _shore.Add(area);
            }
        }
        _aimed = 0;
        for (int i = 0; i < _shore.Count; ++i)
        {
            var (center, half) = _shore[i];
            if (!Exposed(eye, center, half, 0)) continue;
            if (i > 0) (_shore[0], _shore[i]) = (_shore[i], _shore[0]);
            return true;
        }
        return false;
    }

    private bool Exposed(Vector3 eye, Vector3 center, Vector3 half, int level)
    {
        var near = ((center - eye).Abs() - half).Max(Vector3.Zero);
        if (near.LengthSquared() >= ReflectionRange * ReflectionRange) return false;
        if (_frustum.Outside(center, half)) return false;
        if (_sides[0].DistanceTo(center) > half.Dot(_sides[0].Normal.Abs()) ||
            _sides[1].DistanceTo(center) > half.Dot(_sides[1].Normal.Abs())) return false;
        if (_mapped && Screened(center, half, Extent(half), true)) return false;
        foreach (var wall in _occluders)
            if (wall.Hides(center, half)) return false;
        for (int i = 0; i < _quads.Count; ++i)
        {
            if (i == _aimed)
            {
                if (i == _walls.Count) _walls.Add(new Occluder());
                _walls[i].Shape = _quads[i];
                _walls[i].Aim(eye);
                ++_aimed;
            }
            if (_walls[i].Hides(center, half)) return false;
        }
        if (level >= 4) return true;
        half.X *= 0.5f;
        half.Z *= 0.5f;
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                if (Exposed(eye, center + new Vector3(x * half.X, 0, z * half.Z), half, level + 1)) return true;
        return false;
    }

    public void Add(Node root)
    {
        if (root is GeometryInstance3D { IgnoreOcclusionCulling: false, CastShadow: not GeometryInstance3D.ShadowCastingSetting.ShadowsOnly } node)
        {
            var box = node.GlobalTransform * (node.CustomAabb.HasVolume() ? node.CustomAabb : node.GetAabb());
            _fixed.Add(new Fixed(node, box.GetCenter(), 0.5f * box.Size));
        }
        for (int i = 0, count = root.GetChildCount(); i < count; ++i) Add(root.GetChild(i));
    }

    public Follower Follow(Node3D root, float height, float radius)
    {
        var follower = new Follower(root, height, radius);
        _followers.Add(follower);
        _followed[root.GetInstanceId()] = follower;
        return follower;
    }

    public bool Unwatched(Node3D root) => _followed.TryGetValue(root.GetInstanceId(), out var one) && !one.Seen;

    public void Update(Camera3D camera, bool culls)
    {
        Hidden = 0;
        var frustum = camera.GetFrustum();
        using ((Godot.Collections.Array)frustum) frustum.CopyTo(_sides, 0);
        _frustum = new(_sides[2], _sides[3], _sides[4], _sides[5]);
        var eye = camera.GlobalPosition;
        Survey(camera, eye, culls);
        if (culls)
        {
            if (eye.DistanceSquaredTo(_scanned) >= Travel * Travel)
            {
                _scanned = eye;
                _inRange.Clear();
                foreach (var thing in _fixed)
                {
                    if (thing.InRange(eye)) _inRange.Add(thing);
                    else thing.Hide(false);
                }
            }
            Choose(camera);
            foreach (var thing in _inRange)
            {
                bool hidden = Within(thing.Centre, thing.Radius) && Covered(thing);
                if (hidden) ++Hidden;
                thing.Hide(hidden);
            }
        }
        else if (_scanned.IsFinite())
        {
            foreach (var thing in _inRange) thing.Hide(false);
            _inRange.Clear();
            _scanned = Vector3.Inf;
            _spare.AddRange(_occluders);
            _occluders.Clear();
        }
        foreach (var one in _followers)
        {
            if (!GodotObject.IsInstanceValid(one.Root) || !one.Root.IsInsideTree()) continue;
            if (!one.Root.Visible)
            {
                if (one.Hidden && !culls)
                {
                    one.Hidden = false;
                    Veil(one, false);
                }
                one.Seen = false;
                continue;
            }
            var centre = one.Centre;
            bool within = Within(centre, one.Radius), hidden = culls && within && Covered(centre, one.Radius);
            if (hidden) ++Hidden;
            one.Seen = within && !hidden || centre.DistanceSquaredTo(eye) < 4f * one.Radius * one.Radius;
            if (hidden == one.Hidden) continue;
            one.Hidden = hidden;
            Veil(one, hidden);
        }
        for (int i = _followers.Count - 1; i >= 0; --i)
        {
            if (GodotObject.IsInstanceValid(_followers[i].Root)) continue;
            _followed.Remove(_followers[i].Id);
            _followers.RemoveAt(i);
        }
    }

    private static void Veil(Follower one, bool hidden)
    {
        if (hidden) Collect(one.Root);
        else
        {
            foreach (var (part, layers) in one.Veiled)
                if (GodotObject.IsInstanceValid(part) && part.Layers == Unseen) part.Layers = layers;
            one.Veiled.Clear();
        }

        void Collect(Node node)
        {
            if (node is GeometryInstance3D part && part.Layers != Unseen)
            {
                one.Veiled.Add((part, part.Layers));
                part.Layers = Unseen;
            }
            int count = node.GetChildCount();
            for (int i = 0; i < count; ++i) Collect(node.GetChild(i));
        }
    }

    private bool Within(Vector3 centre, float radius) =>
        !_frustum.Outside(centre, radius) && _sides[0].DistanceTo(centre) <= radius && _sides[1].DistanceTo(centre) <= radius;

    private bool Covered(Fixed thing)
    {
        foreach (var one in _occluders)
        {
            if (!one.Hides(thing.Centre, thing.Half)) continue;
            ++one.Hidden;
            return true;
        }
        return _mapped && Screened(thing.Centre, thing.Half, thing.Horizontal, false);
    }

    private bool Covered(Vector3 centre, float radius)
    {
        foreach (var one in _occluders)
        {
            if (!one.Hides(centre, radius)) continue;
            one.Hidden += 3;
            return true;
        }
        return false;
    }

    private void Choose(Camera3D camera)
    {
        var eye = camera.GlobalPosition;
        var look = -camera.GlobalBasis.Z;
        Gather(camera, eye, look);

        _occluders.Sort((a, b) => b.Hidden.CompareTo(a.Hidden));
        int kept = _occluders.FindIndex(o => o.Hidden < LeastHidden);
        if (kept < 0) kept = _occluders.Count;
        kept = Math.Min(kept, Kept);
        for (int i = kept; i < _occluders.Count; ++i) _spare.Add(_occluders[i]);
        _occluders.RemoveRange(kept, _occluders.Count - kept);
        for (int left = Math.Min(Tried, _quads.Count); left > 0; --left)
        {
            Occluder next;
            if (_spare.Count > 0)
            {
                next = _spare[^1];
                _spare.RemoveAt(_spare.Count - 1);
            }
            else next = new Occluder();
            next.Shape = _quads[_turn++ % _quads.Count];
            _occluders.Add(next);
        }
        foreach (var one in _occluders)
        {
            one.Hidden = 0;
            one.Aim(eye);
        }
    }

    private void Gather(Camera3D camera, Vector3 eye, Vector3 look)
    {
        _quads.Clear();
        _near.Clear();
        boxes.Around(eye, Reach, _near);
        var flat = new Vector3(look.X, 0f, look.Z);
        var ahead = flat.Length() > 1e-3f ? flat.Normalized() : Vector3.Forward;
        var corner = camera.ProjectLocalRayNormal(Vector2.Zero);
        float up = MathF.Abs(corner.Y / corner.Z), side = MathF.Abs(corner.X / corner.Z);
        float pitch = MathF.Asin(Mathf.Clamp(MathF.Abs(look.Y), 0f, 1f));
        float nearest = MathF.Max(MathF.Cos(MathF.Min(MathF.Atan(up) + pitch, 0.5f * MathF.PI)) * MathF.Sqrt(1f + up * up), 0.05f);
        float angle = Narrow * MathF.Atan(side / nearest);
        var from = eye - look * Behind;
        var (sine, cosine) = MathF.SinCos(MathF.Min(angle, 0.49f * MathF.PI));
        var right = new Vector3(-ahead.Z, 0f, ahead.X);
        foreach (var box in _near)
        {
            var way = box.Centre - from;
            float forward = way.Dot(ahead), across = MathF.Abs(way.Dot(right)), radius = box.Half.Length();
            if ((box.Axes.Transposed() * (box.Centre - eye)).Abs() is var apart && apart.X < box.Half.X && apart.Y < box.Half.Y && apart.Z < box.Half.Z) continue;
            if (across * cosine - forward * sine > radius) continue;
            Quads(box, eye, look);
            if (_quads.Count >= MostQuads) break;
        }
    }

    private void Quads(in BoxWorld.Box box, Vector3 eye, Vector3 look)
    {
        var (centre, half) = (box.Centre, box.Half);
        var axes = box.Axes;
        var rise = new Vector3(MathF.Abs(axes.X.Y) * half.X, MathF.Abs(axes.Y.Y) * half.Y, MathF.Abs(axes.Z.Y) * half.Z);
        int tall = rise.X > rise.Y && rise.X > rise.Z ? 0 : rise.Z > rise.Y ? 2 : 1;
        var (x, y, z) = tall switch
        {
            0 => (axes.Y * half.Y, axes.X * half.X, axes.Z * half.Z),
            2 => (axes.X * half.X, axes.Z * half.Z, axes.Y * half.Y),
            _ => (axes.X * half.X, axes.Y * half.Y, axes.Z * half.Z)
        };
        float hx = x.Length(), hy = y.Length(), hz = z.Length(), vx = x.Dot(look), vy = y.Dot(look), vz = z.Dot(look);
        float middle = (box.Centre - eye).Dot(look), depth = MathF.Abs(vy) + middle;
        float first = MathF.Abs(hz * vx / hx - hx * vz / hz) * hy, second = MathF.Abs(hz * vx / hx + hx * vz / hz) * hy, level = MathF.Abs(vy) / hy * hx * hz;
        bool one = Large(first, MathF.Abs(vx + vz) + depth), two = Large(second, MathF.Abs(vx - vz) + depth), flat = Large(level, MathF.Abs(vx) + MathF.Abs(vz) + middle);
        if (one || flat) Lay(x + z, y);
        if (two || flat) Lay(x - z, y);
        if (one || two || flat) Lay(x, z);

        void Lay(Vector3 along, Vector3 over)
        {
            if (_quads.Count < MostQuads) _quads.Add(new Quad(centre + along + over, centre - along + over, centre - along - over, centre + along - over));
        }
    }

    private static bool Large(float area, float depth) => area >= LeastArea && depth > Touching && area >= depth * depth * LeastShare;

    internal static bool Blocks(Vector3 half) => half.LengthSquared() >= LeastSize && MathF.Min(half.X, MathF.Min(half.Y, half.Z)) > 0f;
}
