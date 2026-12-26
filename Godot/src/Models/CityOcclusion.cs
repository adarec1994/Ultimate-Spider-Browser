using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal sealed class CityOcclusion(BoxWorld boxes)
{
    internal const uint Unseen = 1 << 22, UnseenOutside = 1 << 23;
    private const float Reach = 100f, Behind = 20f, Narrow = 0.8f, LeastArea = 16f, LeastShare = 0.01875f, LeastSize = 20f, Touching = 0.01f;
    private const int MostQuads = 399, Kept = 11, Tried = 3, LeastHidden = 1;

    private readonly record struct Quad(Vector3 A, Vector3 B, Vector3 C, Vector3 D);

    private sealed class Occluder
    {
        public Quad Shape;
        public int Hidden;
        private readonly Plane[] _sides = new Plane[5];

        public void Aim(Vector3 eye)
        {
            var (a, b, c, d) = Shape;
            _sides[0] = Away(eye, a, b, c);
            _sides[1] = Away(eye, b, c, d);
            _sides[2] = Away(eye, c, d, a);
            _sides[3] = Away(eye, d, a, b);
            var face = new Plane((b - a).Cross(c - a).Normalized(), a);
            _sides[4] = face.DistanceTo(eye) < 0f ? -face : face;
        }

        private static Plane Away(Vector3 eye, Vector3 from, Vector3 to, Vector3 within)
        {
            var side = new Plane((from - eye).Cross(to - eye).Normalized(), eye);
            return side.DistanceTo(within) > 0f ? -side : side;
        }

        public bool Hides(Vector3 centre, float radius)
        {
            foreach (var side in _sides) if (side.DistanceTo(centre) + radius > 0f) return false;
            return true;
        }

        public bool Hides(Vector3 centre, Vector3 half)
        {
            foreach (var side in _sides)
                if (side.DistanceTo(centre) + half.Dot(side.Normal.Abs()) > 0f) return false;
            return true;
        }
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
        public readonly GeometryInstance3D Node = node;
        public readonly Vector3 Centre = centre, Half = half;
        public readonly float Radius = half.Length();
        public readonly uint Layers = node.Layers;
        public bool Hidden;
    }

    private readonly List<Quad> _quads = [];
    private readonly List<Occluder> _occluders = [], _spare = [];
    private readonly List<BoxWorld.Box> _near = [];
    private readonly List<Fixed> _fixed = [];
    private readonly List<Follower> _followers = [];
    private readonly Dictionary<ulong, Follower> _followed = [];
    private readonly Plane[] _sides = new Plane[6];
    private int _turn;

    public int Occluders => _occluders.Count;
    public int Hidden { get; private set; }

    public void Add(Node root)
    {
        if (root is GeometryInstance3D { IgnoreOcclusionCulling: false, CastShadow: not GeometryInstance3D.ShadowCastingSetting.ShadowsOnly } node)
        {
            var box = node.GlobalTransform * (node.CustomAabb.HasVolume() ? node.CustomAabb : node.GetAabb());
            _fixed.Add(new Fixed(node, box.GetCenter(), 0.5f * box.Size));
        }
        foreach (var child in root.GetChildren()) Add(child);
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
        camera.GetFrustum().CopyTo(_sides, 0);
        var sides = _sides;
        if (culls) Choose(camera);
        else _occluders.Clear();
        var eye = camera.GlobalPosition;
        foreach (var thing in _fixed)
        {
            bool hidden = culls && Within(sides, thing.Centre, thing.Radius) && Covered(thing);
            if (hidden) ++Hidden;
            if (hidden == thing.Hidden) continue;
            thing.Hidden = hidden;
            if (GodotObject.IsInstanceValid(thing.Node)) thing.Node.Layers = hidden ? (thing.Layers & CityWorld.Outside) != 0 ? UnseenOutside : Unseen : thing.Layers;
        }
        foreach (var one in _followers)
        {
            if (!GodotObject.IsInstanceValid(one.Root) || !one.Root.IsInsideTree()) continue;
            if (!one.Root.Visible)
            {
                one.Seen = false;
                continue;
            }
            var centre = one.Centre;
            bool within = Within(sides, centre, one.Radius), hidden = culls && within && Covered(centre, one.Radius);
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
            foreach (var child in node.GetChildren()) Collect(child);
        }
    }

    private static bool Within(Plane[] sides, Vector3 centre, float radius)
    {
        foreach (var side in sides) if (side.DistanceTo(centre) > radius) return false;
        return true;
    }

    private bool Covered(Fixed thing)
    {
        foreach (var one in _occluders)
        {
            if (!one.Hides(thing.Centre, thing.Half)) continue;
            ++one.Hidden;
            return true;
        }
        return false;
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
            var next = new Occluder();
            if (_spare.Count > 0)
            {
                next = _spare[^1];
                _spare.RemoveAt(_spare.Count - 1);
            }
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
