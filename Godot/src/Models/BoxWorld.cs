using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

public sealed partial class BoxWorld : Node3D
{
    public const uint Solid = 1, Camera = 32, SeeThrough = 64, Smooth = 128;
    public const uint Fixture = 4, Made = 256;

    private const int Off = 0x101, Thin = 0x8, Prop = 0x10, Unseen = 0x20, Slippery = 0x40, Clear = 0x400;
    private const float Size16 = 0.001068132f, Axis16 = 1f / 32767f;
    private static readonly string[] Terrain =
        ["DEFAULT", "GLASS", "METAL", "CONCRETE", "WOOD", "WATER", "EARTH"];

    private readonly Dictionary<Vector3, Rid> _sizes = [];
    private readonly Dictionary<ulong, List<uint>> _sides = [];
    private readonly Dictionary<string, Aabb> _districts = [];
    internal readonly record struct Box(Vector3 Centre, Basis Axes, Vector3 Half, bool Blocks = false);
    private readonly Dictionary<string, List<Box>> _boxes = [];
    private readonly Dictionary<string, List<StaticBody3D>> _owned = [];
    private readonly HashSet<string> _away = [], _changing = [];

    private readonly record struct Thing(string District, Transform3D Pose, Vector3 Half, uint Layer, uint Sides, bool Post);
    private readonly List<Thing> _props = [];
    private readonly List<Box> _nearby = [];
    private readonly Dictionary<string, Vicinity> _vicinities = [];

    private sealed class Vicinity
    {
        private readonly List<Box> _candidates = [];
        private int _count = -1;
        private Vector3 _center;
        private float _padding;

        public void Gather(List<Box> boxes, Vector3 at, float padding, List<Box> near)
        {
            const float Reach = 10f;
            if (_count != boxes.Count || padding > _padding || at.DistanceSquaredTo(_center) > Reach * Reach)
            {
                (_count, _center, _padding) = (boxes.Count, at, padding);
                _candidates.Clear();
                foreach (var box in boxes)
                    if (box.Centre.DistanceTo(at) <= box.Half.Length() + padding + Reach + 0.01f) _candidates.Add(box);
            }
            foreach (var box in _candidates)
                if (box.Centre.DistanceTo(at) <= box.Half.Length() + padding) near.Add(box);
        }
    }

    public int Count { get; private set; }

    public bool Has(string district) => _districts.ContainsKey(district);
    private readonly HashSet<string> _bare = [];
    internal bool Lacks(string? district) => district != null && _bare.Contains(district);

    public bool Covers(Vector3 at)
    {
        foreach (var area in _districts.Values)
            if (at.X >= area.Position.X - 1f && at.X <= area.End.X + 1f && at.Z >= area.Position.Z - 1f && at.Z <= area.End.Z + 1f) return true;
        return false;
    }

    internal sealed class Floors
    {
        private const float Slack = 0.3f;
        private readonly record struct Candidate(Aabb Area, List<Box> Boxes, int Index);
        private readonly Dictionary<Vector2I, List<Candidate>> _cells = [];
        private readonly List<Candidate> _large = [];

        internal Floors(BoxWorld world)
        {
            foreach (var (district, area) in world._districts)
            {
                var boxes = world._boxes[district];
                for (int i = 0; i < boxes.Count; ++i)
                {
                    var box = boxes[i];
                    var item = new Candidate(area, boxes, i);
                    var half = box.Half + Vector3.One * (Slack + 0.001f);
                    var size = box.Axes.X.Abs() * half.X + box.Axes.Y.Abs() * half.Y + box.Axes.Z.Abs() * half.Z;
                    if (size.X > 96f || size.Z > 96f || !size.IsFinite() || !box.Centre.IsFinite())
                    {
                        _large.Add(item);
                        continue;
                    }
                    var low = Cell(box.Centre - size);
                    var high = Cell(box.Centre + size);
                    for (int z = low.Y; z <= high.Y; ++z)
                        for (int x = low.X; x <= high.X; ++x)
                        {
                            var cell = new Vector2I(x, z);
                            if (!_cells.TryGetValue(cell, out var list)) _cells[cell] = list = [];
                            list.Add(item);
                        }
                }
            }
        }

        private static Vector2I Cell(Vector3 at) => new(Mathf.FloorToInt(at.X / 32f), Mathf.FloorToInt(at.Z / 32f));

        private static bool Supports(List<Candidate> nearby, Vector3 at)
        {
            foreach (var (area, boxes, index) in nearby)
            {
                if (at.X < area.Position.X - 1f || at.X > area.End.X + 1f || at.Z < area.Position.Z - 1f || at.Z > area.End.Z + 1f) continue;
                var box = boxes[index];
                var way = (box.Axes.Transposed() * (at - box.Centre)).Abs();
                if (way.X < box.Half.X + Slack && way.Y < box.Half.Y + Slack && way.Z < box.Half.Z + Slack) return true;
            }
            return false;
        }

        internal bool Carries(Transform3D pose, Aabb floor)
        {
            for (int i = 0; i < 5; ++i)
            {
                var side = i == 4 ? Vector2.One * 0.5f : new Vector2((i & 1) == 0 ? 0.1f : 0.9f, i < 2 ? 0.1f : 0.9f);
                var at = pose * (floor.Position + floor.Size * new Vector3(side.X, 0.5f, side.Y));
                if (_cells.TryGetValue(Cell(at), out var list) && Supports(list, at)) continue;
                if (!Supports(_large, at)) return false;
            }
            return true;
        }
    }

    private static int Root(byte[] data)
    {
        for (int at = 0; at + 0x70 < data.Length; at += 0x40)
        {
            if (BitConverter.ToSingle(data, at + 12) != 1f || BitConverter.ToSingle(data, at + 28) != 1f || (data[at + 0x38] & 0x7F) != 5) continue;
            int used = BitConverter.ToInt32(data, at + 0x5C), size = BitConverter.ToInt32(data, at + 0x60);
            if (used > 0 && used <= size && size <= data.Length - at) return at;
        }
        return -1;
    }

    internal void Add(string district, byte[] scene, bool changing = false)
    {
        int root = Root(scene);
        if (root < 0)
        {
            _bare.Add(district);
            return;
        }
        if (changing) _changing.Add(district);
        Vector3 Point(int at) => new(BitConverter.ToSingle(scene, at), BitConverter.ToSingle(scene, at + 4), BitConverter.ToSingle(scene, at + 8));
        Vector3 Half(int at) => new Vector3(BitConverter.ToUInt16(scene, at), BitConverter.ToUInt16(scene, at + 2), BitConverter.ToUInt16(scene, at + 4)) * Size16;
        Vector3 Axis(int at) => new Vector3(BitConverter.ToInt16(scene, at), BitConverter.ToInt16(scene, at + 2), BitConverter.ToInt16(scene, at + 4)) * Axis16;
        var bodies = new Dictionary<uint, StaticBody3D>();
        _vicinities.Remove(district);
        var boxes = _boxes[district] = [];
        int end = root + BitConverter.ToInt32(scene, root + 0x5C);
        for (int at = root + 0x70, step; at < end; at += step)
        {
            var axes = Basis.Identity;
            Vector3 half;
            switch (scene[at] & 0x7F)
            {
                case 4: half = Half(at + 22); step = 28; break;
                case 5: half = Point(at + 24); step = 36; break;
                case 6:
                    axes = new Basis(Axis(at + 22), Axis(at + 28), Axis(at + 34));
                    half = Half(at + 40);
                    step = 48;
                    break;
                case 7 or 8:
                    axes = new Basis(Point(at + 24), Point(at + 36), Point(at + 48));
                    half = Point(at + 60);
                    step = 72;
                    break;
                default: throw new System.IO.InvalidDataException($"Unknown box in {district}.");
            }
            int flags = BitConverter.ToUInt16(scene, at + 20);
            if ((flags & Off) != 0) continue;
            uint layer = Solid;
            if ((flags & Unseen) == 0) layer |= (flags & Clear) != 0 ? SeeThrough : Camera;
            if ((flags & Slippery) != 0) layer |= Smooth;
            axes = new Basis(Mirror(axes.X), Mirror(axes.Y), Mirror(axes.Z));
            uint z = scene[at + 3];
            if (axes.Determinant() < 0f)
            {
                axes = new Basis(axes.X, axes.Y, -axes.Z);
                z = z >> 4 | z << 4 & 0xF0;
            }
            var pose = new Transform3D(axes.Orthonormalized(), Mirror(Point(at + 4)));
            uint sides = scene[at + 1] | (uint)scene[at + 2] << 8 | z << 16;
            Count++;
            if ((flags & (Prop | Clear)) != 0 && half.LengthSquared() < 16f)
            {
                _props.Add(new Thing(district, pose, half, layer, sides, (flags & Prop) != 0));
                continue;
            }
            if (!bodies.TryGetValue(layer, out var body)) body = bodies[layer] = Body($"{district}_{layer}", layer);
            Put(body, pose, half, sides);
            boxes.Add(new Box(pose.Origin, pose.Basis, half, (flags & Thin) == 0 && CityOcclusion.Blocks(half)));
        }
        var centre = Mirror(Point(root + 0x38 + 4));
        var extent = Point(root + 0x38 + 24);
        _districts[district] = new Aabb(centre - extent, extent * 2f);
        _owned[district] = [.. bodies.Values];
        foreach (var body in bodies.Values) AddChild(body);
    }

    internal void Show(string district, bool shown)
    {
        if (shown ? !_away.Remove(district) : !_away.Add(district)) return;
        foreach (var body in _owned.GetValueOrDefault(district) ?? []) body.ProcessMode = shown ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
    }

    private StaticBody3D Body(string name, uint layer)
    {
        var body = new StaticBody3D { Name = name, CollisionLayer = layer, CollisionMask = 0 };
        _sides[body.GetInstanceId()] = [];
        return body;
    }

    private void Put(StaticBody3D body, Transform3D pose, Vector3 half, uint sides)
    {
        if (!_sizes.TryGetValue(half, out var shape))
        {
            shape = _sizes[half] = PhysicsServer3D.BoxShapeCreate();
            PhysicsServer3D.ShapeSetData(shape, half);
        }
        PhysicsServer3D.BodyAddShape(body.GetRid(), shape, pose);
        _sides[body.GetInstanceId()].Add(sides);
    }

    internal IEnumerable<int> HandOut(Func<string, Transform3D, Vector3, bool, (Node Home, Action<StaticBody3D> Own)?> take)
    {
        var shapes = new Dictionary<Vector3, BoxShape3D>();
        var rest = new Dictionary<(string, uint), StaticBody3D>();
        int done = 0;
        foreach (var (district, pose, half, layer, sides, post) in _props)
        {
            if (++done % 512 == 0) yield return done;
            if (take(district, pose, half, post) is { } target)
            {
                var single = Body("Prop", layer);
                single.Transform = pose;
                target.Own(single);
                if (!shapes.TryGetValue(half, out var shape)) shape = shapes[half] = new BoxShape3D { Size = half * 2f };
                single.AddChild(new CollisionShape3D { Shape = shape });
                _sides[single.GetInstanceId()].Add(sides);
                target.Home.AddChild(single);
                continue;
            }
            string own = _changing.Contains(district) ? district + "_" : "";
            if (!rest.TryGetValue((own, layer), out var body))
            {
                body = rest[(own, layer)] = Body($"{own}Things_{layer}", layer);
                if (own != "") _owned[district].Add(body);
                AddChild(body);
            }
            Put(body, pose, half, sides);
            _boxes[district].Add(new Box(pose.Origin, pose.Basis, half));
        }
        _props.Clear();
    }

    internal Vector3? Escape(Vector3 at, float radius, float half)
    {
        const float Clear = 0.02f;
        static bool Holds(in Box box, Vector3 place)
        {
            var offset = place - box.Centre;
            return MathF.Abs(box.Axes.X.Dot(offset)) < box.Half.X && MathF.Abs(box.Axes.Y.Dot(offset)) < box.Half.Y && MathF.Abs(box.Axes.Z.Dot(offset)) < box.Half.Z;
        }
        var near = _nearby;
        near.Clear();
        foreach (var (district, area) in _districts)
        {
            if (!area.Grow(1f).HasPoint(at) || _away.Contains(district)) continue;
            if (!_vicinities.TryGetValue(district, out var vicinity)) _vicinities[district] = vicinity = new();
            vicinity.Gather(_boxes[district], at, 2f * half, near);
        }
        Vector3? best = null;
        float least = float.MaxValue;
        foreach (var box in near)
        {
            if (!Holds(box, at)) continue;
            for (int i = 0; i < 6; ++i)
            {
                var axis = (i & 1) == 0 ? box.Axes[i >> 1] : -box.Axes[i >> 1];
                if (axis.Y < -0.5f) continue;
                float way = box.Half[i >> 1] - (at - box.Centre).Dot(axis) + Mathf.Lerp(radius, half, MathF.Abs(axis.Y)) + Clear;
                if (!(way < least)) continue;
                var spot = at + axis * way;
                bool blocked = false;
                foreach (var other in near)
                    if (Holds(other, spot)) { blocked = true; break; }
                if (!blocked) (best, least) = (spot, way);
            }
        }
        return best;
    }

    internal void Around(Vector3 at, float reach, List<Box> into)
    {
        foreach (var (district, area) in _districts)
        {
            if (_away.Contains(district) || at.X + reach < area.Position.X || at.X - reach > area.End.X || at.Z + reach < area.Position.Z || at.Z - reach > area.End.Z) continue;
            foreach (var box in _boxes[district])
            {
                if (!box.Blocks) continue;
                float far = reach + box.Half.Length(), x = box.Centre.X - at.X, z = box.Centre.Z - at.Z;
                if (x * x + z * z < far * far) into.Add(box);
            }
        }
    }

    internal bool Built(PhysicsBody3D body) => _sides.ContainsKey(body.GetInstanceId());

    private static Vector3 Mirror(Vector3 v) => v with { Z = -v.Z };

    internal string? Surface(GodotObject? body, int shape, Vector3 normal)
    {
        if (body is not StaticBody3D box || !_sides.TryGetValue(box.GetInstanceId(), out var sides) || shape < 0 || shape >= sides.Count) return null;
        var local = PhysicsServer3D.BodyGetShapeTransform(box.GetRid(), shape).Basis.Transposed() * (box.GlobalBasis.Transposed() * normal);
        var axis = local.Abs().MaxAxisIndex();
        int at = 8 * (int)axis + (local[(int)axis] > 0f ? 4 : 0);
        uint kind = sides[shape] >> at & 0xF;
        return kind < Terrain.Length ? Terrain[kind] : Terrain[0];
    }

    internal void Faces(Vector3 target, float reach, Vector3 eye, float bottom, List<(Vector3 Point, Vector3 Normal)> into)
    {
        foreach (var (district, area) in _districts)
        {
            if (_away.Contains(district)) continue;
            if (target.X + reach < area.Position.X || target.X - reach > area.End.X || target.Z + reach < area.Position.Z || target.Z - reach > area.End.Z) continue;
            foreach (var (centre, axes, half, _) in _boxes[district])
            {
                var way = target - centre;
                if (way.LengthSquared() > (reach + half.X + half.Y + half.Z) * (reach + half.X + half.Y + half.Z)) continue;
                var local = new Vector3(way.Dot(axes.X), way.Dot(axes.Y), way.Dot(axes.Z));
                var near = local.Clamp(-half, half);
                if (near.DistanceSquaredTo(local) > reach * reach) continue;
                float top = centre.Y + MathF.Abs(axes.X.Y) * half.X + MathF.Abs(axes.Y.Y) * half.Y + MathF.Abs(axes.Z.Y) * half.Z;
                if (top < bottom) continue;
                var from = eye - centre;
                for (int i = 0; i < 3; ++i)
                {
                    var axis = i == 0 ? axes.X : i == 1 ? axes.Y : axes.Z;
                    float side = from.Dot(axis);
                    if (MathF.Abs(side) <= half[i]) continue;
                    var spot = near;
                    spot[i] = MathF.CopySign(half[i], side);
                    into.Add((centre + axes * spot, side < 0f ? -axis : axis));
                }
            }
        }
    }

    public override void _ExitTree()
    {
        foreach (var child in GetChildren())
            if (child is StaticBody3D body && body.GetChildCount() == 0) PhysicsServer3D.BodyClearShapes(body.GetRid());
        foreach (var shape in _sizes.Values) PhysicsServer3D.FreeRid(shape);
        _sizes.Clear();
    }
}
