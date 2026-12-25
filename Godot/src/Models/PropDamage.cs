using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private PropDamage? _damage;

    public void BeginPropAttack()
    {
        _damage?.BeginAttack();
        Life?.BeginAttack();
    }

    internal void RamProps(Vector3 from, Vector3 to, float radius, float damage)
    {
        _damage?.BeginAttack();
        _damage?.Strike(from, from, to, radius, damage);
    }

    internal Vector3? InWay(Vector3 from, Vector3 goal, Vector3 ahead) => _damage?.InWay(from, goal, ahead);

    internal void Crash(Transform3D pose, Vector3 size, object car, Vector3 speed, float damage, HashSet<object> done) =>
        _damage?.Press(pose, size, car, speed, damage, done);

    internal void Smash(Vector3 origin, Vector3 from, Vector3 to, float radius, float damage, HashSet<object> struck) =>
        _damage?.Strike(origin, from, to, radius, damage, struck);

    internal bool Smash(Vector3 origin, Vector3 from, Vector3 to, float radius, float damage) =>
        Loaded && _playing && _damage?.Strike(origin, from, to, radius, damage) == true;

    internal void Shake(Vector3 at, float inner, float radius, float damage) => _damage?.Shake(at, inner, radius, damage);

    internal bool Fallen(Vector3 foot) => _damage?.Fallen(foot) == true;

    public bool StrikeProps(Vector3 origin, Vector3 from, Vector3 to, float radius, float damage) => Strike(origin, from, to, radius, damage);

    internal bool Strike(Vector3 origin, Vector3 from, Vector3 to, float radius, float damage)
    {
        if (!Loaded || !_playing) return false;
        bool broke = _damage?.Strike(origin, from, to, radius, damage) == true;
        return (Life?.Strike(from, to, radius, damage) == true) | broke;
    }
}

internal sealed partial class PropDamage
{
    private sealed class Prop(string name, Transform3D pose, WorldIndex.Look? look, WorldIndex.DamageSource source)
    {
        public readonly string Name = name;
        public readonly Transform3D Pose = pose;
        public readonly WorldIndex.Look? Look = look;
        public readonly List<StaticBody3D> Bodies = [];
        public readonly List<Slot> Views = [];
        public ArrayMesh? Mesh;
        public float Health = source.Health;
        public readonly float Modifier = source.Modifier;
        public readonly uint Debris = source.Debris;
        public readonly uint Sound = source.Sound;
        public readonly WorldIndex.DamageSource Source = source;
        public bool Ours => Source.Id < 0 && Ward == null && (Source.Flags & Wrecks) == 0;
        public Ward? Ward;
    }

    internal sealed class Ward
    {
        private readonly PropDamage _owner;
        private readonly Prop _prop;
        private readonly Node3D _node;

        public Ward(PropDamage owner, object prop, Node3D node) => (_owner, _prop, _node) = (owner, (Prop)prop, node);
        public float Points { get => MathF.Max(0f, _prop.Health); set => _prop.Health = value; }
        public float Most => _prop.Source.Health;
        public uint Script => _prop.Source.Script;
        public Action<string>? Told { get; set; }
        public Action<object, Vector3>? Rammed { get; set; }
        internal Node3D Node => _node;
        internal GameEntry? Wreck { get; init; }
        internal bool Own { get; init; }
        internal void Forget()
        {
            foreach (var body in _prop.Bodies) _owner._bodies.Remove(body.GetInstanceId());
            _prop.Bodies.Clear();
        }
        public void Suffer(float damage, Vector3 way) => _owner.Wound(_prop, damage, _node.GlobalPosition, way);
        public void Renew()
        {
            (Told, Rammed) = (null, null);
            _prop.Health = Most;
            _owner._fallen.Remove(_prop.Pose.Origin);
        }
    }

    internal static void Show(Node3D thing, bool on)
    {
        thing.Visible = on;
        foreach (var node in thing.FindChildren("*", nameof(StaticBody3D), true, false))
        {
            if (node is not StaticBody3D body) continue;
            if (!on && !body.HasMeta("solid")) body.SetMeta("solid", body.CollisionLayer);
            if (on && !body.HasMeta("solid")) continue;
            body.CollisionLayer = on ? body.GetMeta("solid").AsUInt32() : 0;
            if (on) body.RemoveMeta("solid");
        }
    }

    private sealed class Slot(GeometryInstance3D? node, Slot[] batch, int index, Transform3D pose, Action? gone = null)
    {
        private int _index = index;
        private readonly Transform3D _pose = pose;
        public void Remove()
        {
            if (node == null) { gone?.Invoke(); return; }
            if (node is not MultiMeshInstance3D group) { node.Visible = false; return; }
            var mm = group.Multimesh;
            int last = (mm.VisibleInstanceCount < 0 ? mm.InstanceCount : mm.VisibleInstanceCount) - 1;
            if (last != _index)
            {
                var moved = batch[last];
                mm.SetInstanceTransform(_index, moved._pose);
                moved._index = _index;
                batch[_index] = moved;
            }
            mm.VisibleInstanceCount = last;
        }
    }

    private readonly Dictionary<(string Model, Transform3D Pose, WorldIndex.Look? Look), Prop> _placements = [];
    private readonly Dictionary<ulong, Prop> _bodies = [];
    private readonly Dictionary<uint, GameEntry> _debris = [];
    private readonly Dictionary<string, GameEntry> _variants = new(StringComparer.OrdinalIgnoreCase);
    private readonly Node3D _root;
    private readonly GameAssets _assets;
    private readonly Func<float> _volume;
    private readonly CapsuleShape3D _sweep = new();
    private readonly Dictionary<ConcavePolygonShape3D, Aabb> _bounds = [];
    private readonly HashSet<object> _hit = [];
    private readonly HashSet<string> _models = [];
    public int Count { get; }

    public void BeginAttack() => _hit.Clear();

    private readonly List<Vector3> _fallen = [];
    public bool Fallen(Vector3 foot) => _fallen.Exists(p => p.DistanceSquaredTo(foot) < 1f);

    public PropDamage(Node3D root, GameAssets assets,
        WorldIndex world, Func<float> volume)
    {
        _root = root;
        _assets = assets;
        _volume = volume;
        var actors = new Dictionary<int, Prop>();
        var debrisKeys = new HashSet<uint>();
        foreach (var (key, source) in world.Damage)
        {
            if (!actors.TryGetValue(source.Id, out var prop))
                actors[source.Id] = prop = new Prop(key.Model, key.Pose, key.Look, source);
            if (source.Debris != 0) debrisKeys.Add(source.Debris);
            _placements.Add(key, prop);
            _models.Add(key.Model);
        }
        var overlays = new Dictionary<(string, Vector3, WorldIndex.Look?), Prop>();
        foreach (var (key, prop) in _placements)
        {
            string shared = key.Model[(key.Model.LastIndexOf('_') + 1)..];
            if (shared is "STREETLAMPA" or "TRAFFICLIGHTA" or "HYDRANTA")
                overlays[(shared, key.Pose.Origin, key.Look)] = prop;
        }
        int count = actors.Count;
        foreach (var ((pcm, _, _, visible, _, look), poses) in world.Props)
        {
            if (!visible) continue;
            string model = Path.GetFileNameWithoutExtension(pcm.Entry.Name);
            if (StreetProfile(model) is not { } profile) continue;
            _models.Add(model);
            if (profile.Debris != 0) debrisKeys.Add(profile.Debris);
            foreach (var pose in poses)
            {
                var key = (model, pose, look);
                if (_placements.ContainsKey(key)) continue;
                if (!overlays.TryGetValue((model, pose.Origin, look), out var prop))
                {
                    prop = new Prop(model, pose, look, profile);
                    count++;
                }
                _placements.Add(key, prop);
            }
        }
        Count = count;
        foreach (var entry in assets.Resources)
        {
            if (entry.Type != 21) continue;
            string name = Path.GetFileNameWithoutExtension(entry.Name);
            int split = name.LastIndexOf('_');
            if (split > 0 && name[split..] is "_BROKEN" or "_BUST" or "_DMG")
                _variants.TryAdd(name[..split], entry);
            if (debrisKeys.Contains(entry.Hash)) _debris.TryAdd(entry.Hash, entry);
            if (name == "FX_HYDRANT_VERTICAL") _water = entry;
        }
    }

    private static WorldIndex.DamageSource? StreetProfile(string model)
    {
        string name = model.Length > 3 && model[2] == '_' ? model[3..] : model;
        static WorldIndex.DamageSource Profile(float hp, string sound, string? debris = null) =>
            new(-1, hp, 1, debris == null ? 0 : GameAssets.Hash(debris), GameAssets.Hash(sound), debris == null ? 0 : Wrecks, 0, new Debris.Burst(Vector3.Zero, 4f, 5f));

        const string wood = "BR_WOOD_MED_1", metal = "BR_METALIC_MED_1", heavy = "BR_METALIC_LRG_1";
        return name switch
        {
            "STREETLAMPA" or "STREETLAMPB" => Profile(10, heavy, "STREETLAMPA_PHYS"),
            "TRAFFICLIGHTA" => Profile(10, heavy, "TRAFFICLIGHTA_PHYS"),
            "LAMPA" or "LAMPB" or "LAMPC" or "LAMPD" or "LAMPE" or "ROOFLAMPA" => Profile(10, metal),
            "HYDRANTA" or "HYDRANTB" or "SIGN_NOPARK" or "SIGN_STOP" or "SIGN_SPEEDLIMIT" => Profile(5, metal),
            "TRASHCANA" or "TRASHCANB" or "TRASHCANC" or "TRASHCAND" or "TRASHBAGA" or "TRASHBAG"
                or "BARRIERA" or "BARRIERB" or "BARRIERC" or "STANCHIONA" => Profile(5, metal),
            "MAILBOXA" or "PAYPHONEA" or "NEWSSTANDA" or "NEWSSTANDB" or "NEWSSTANDC"
                or "RFVENTA" or "RFVENTB" or "RFVENTC" or "RFVENTD" or "RFVENTF"
                or "RFANTENNAA" or "RFANTENNAB" or "RFANTENNAC" => Profile(10, metal),
            "DUMPSTERA" or "DUMPSTERB" or "BUSSTOPA" => Profile(15, heavy),
            "CHAIRA" or "CHAIRB" or "TABLEA" or "TABLEB" or "BOXA" or "BOXB" or "CRATE"
                or "PALETTE" or "PALETTEB" or "UMBRELLAA" or "NEWSPAPERSA" => Profile(5, wood),
            "BENCHA" or "BENCHB" or "BENCHC" or "FRUITSTANDA" or "FRUITSTANDB"
                or "FRUITSTANDC" or "FRUITSTANDD" or "BOOKSTANDA" => Profile(10, wood),
            "TREEA" or "TREEA_XMAS" or "TREEF" or "TREEG" => Profile(10, wood),
            "TREEB" or "TREEC" or "TREED" or "TREEE" or "TREEH" => Profile(20, wood),
            _ => null
        };
    }

    public void AddHitShapes(Node3D root, string name, ArrayMesh mesh, List<Transform3D> poses,
        ConcavePolygonShape3D? collision, WorldIndex.Look? look)
    {
        if (!_models.Contains(name)) return;
        bool thick = collision == null;
        if (collision != null && _bounds.TryGetValue(collision, out var box))
        {
            int axes = 0;
            for (int i = 0; i < 3; i++) if (box.Size[i] > 0.02f) axes++;
            thick = axes >= 2;
        }
        ConcavePolygonShape3D? shape = null;
        foreach (var pose in poses)
        {
            if (!_placements.TryGetValue((name, pose, look), out var prop)) continue;
            if (thick && prop.Bodies.Count > 0) continue;
            shape ??= mesh.CreateTrimeshShape();
            if (shape == null) return;
            shape.BackfaceCollision = true;
            var body = new StaticBody3D { Transform = pose, CollisionLayer = 8, CollisionMask = 0 };
            body.AddChild(new CollisionShape3D { Shape = shape });
            root.AddChild(body);
            Register(name, pose, body, shape, look);
        }
    }

    private void Own(Prop prop, string name, StaticBody3D body)
    {
        body.CollisionLayer |= 8;
        body.SetMeta("breakable", name);
        body.SetMeta("prop_health", prop.Health);
        prop.Bodies.Add(body);
        _bodies.Add(body.GetInstanceId(), prop);
    }

    public void Adopt(BoxWorld boxes, Func<string, WorldIndex.Look?> lookOf, Func<WorldIndex.Look?, Node3D> home)
    {
        const float cell = 4f;
        var near = _placements.ToLookup(p => ((int)MathF.Floor(p.Key.Pose.Origin.X / cell), (int)MathF.Floor(p.Key.Pose.Origin.Z / cell)));
        boxes.HandOut((district, pose, half, post, body) =>
        {
            var look = lookOf(district);
            float best = post ? 0.6f : 0.4f;
            KeyValuePair<(string Model, Transform3D Pose, WorldIndex.Look? Look), Prop>? owner = null;
            int x = (int)MathF.Floor(pose.Origin.X / cell), z = (int)MathF.Floor(pose.Origin.Z / cell);
            float tall = MathF.Abs(pose.Basis.X.Y) * half.X + MathF.Abs(pose.Basis.Y.Y) * half.Y + MathF.Abs(pose.Basis.Z.Y) * half.Z;
            for (int i = -1; i <= 1; ++i)
                for (int j = -1; j <= 1; ++j)
                    foreach (var thing in near[(x + i, z + j)])
                    {
                        if (thing.Key.Look != look) continue;
                        var away = thing.Key.Pose.Origin - pose.Origin;
                        if (MathF.Abs(away.Y) > tall + 8f) continue;
                        float gap = away.Slide(Vector3.Up).Length();
                        if (post)
                        {
                            away.Y = Math.Clamp(away.Y, -tall, tall);
                            var local = pose.Basis.Transposed() * away;
                            gap = local.DistanceTo(local.Clamp(-half, half));
                        }
                        if (gap >= best) continue;
                        best = gap;
                        owner = thing;
                    }
            if (owner is not { } found) return null;
            Own(found.Value, found.Key.Model, body);
            return home(look);
        });
    }

    public void Register(string name, Transform3D pose, StaticBody3D body, ConcavePolygonShape3D shape, WorldIndex.Look? look)
    {
        if (!_placements.TryGetValue((name, pose, look), out var prop)) return;
        Own(prop, name, body);
        Measure(shape);
    }

    public void Register(string name, GeometryInstance3D node, ArrayMesh mesh, Transform3D[] poses, bool near, WorldIndex.Look? look)
    {
        if (!_models.Contains(name)) return;
        if (!Array.Exists(poses, pose => _placements.ContainsKey((name, pose, look)))) return;
        var batch = new Slot[poses.Length];
        for (int i = 0; i < poses.Length; ++i)
        {
            batch[i] = new(node, batch, i, poses[i]);
            if (!_placements.TryGetValue((name, poses[i], look), out var prop)) continue;
            prop.Views.Add(batch[i]);
            if (near && (prop.Mesh == null || mesh.GetAabb().Size.LengthSquared() > prop.Mesh.GetAabb().Size.LengthSquared()))
                prop.Mesh = mesh;
        }
    }

    public void Register(string name, Transform3D pose, ArrayMesh mesh, bool near, WorldIndex.Look? look, Action gone)
    {
        if (!_placements.TryGetValue((name, pose, look), out var prop)) return;
        prop.Views.Add(new Slot(null, [], 0, pose, gone));
        if (near && (prop.Mesh == null || mesh.GetAabb().Size.LengthSquared() > prop.Mesh.GetAabb().Size.LengthSquared())) prop.Mesh = mesh;
    }

    public Ward? Hand(string name, Transform3D pose, WorldIndex.Look? look, Node3D to, out bool drawn)
    {
        drawn = false;
        if (!_placements.TryGetValue((name, pose, look), out var prop)) return null;
        drawn = prop.Views.Count > 0;
        foreach (var view in prop.Views) view.Remove();
        prop.Views.Clear();
        foreach (var body in prop.Bodies) body.Reparent(to);
        return prop.Ward = new Ward(this, prop, to);
    }

    public Ward Guard(string name, Node3D node, StaticBody3D? body, WorldIndex.DamageSource source, GameEntry? wreck)
    {
        var prop = new Prop(name, node.GlobalTransform, null, source);
        if (body != null)
        {
            Own(prop, name, body);
            if (body.GetChild<CollisionShape3D>(0).Shape is ConcavePolygonShape3D shape) Measure(shape);
        }
        return prop.Ward = new Ward(this, prop, node) { Wreck = wreck, Own = true };
    }

    private void Measure(ConcavePolygonShape3D shape)
    {
        if (_bounds.ContainsKey(shape)) return;
        var points = shape.GetFaces();
        var bounds = new Aabb(points[0], Vector3.Zero);
        foreach (var p in points) bounds = bounds.Expand(p);
        _bounds[shape] = bounds;
    }

    public bool Strike(Vector3 origin, Vector3 from, Vector3 to, float radius, float damage, HashSet<object>? done = null)
    {
        if (damage <= 0 || radius <= 0) return false;
        done ??= _hit;
        bool struck = false;
        var delta = to - from;
        var height = delta.Length();
        var axis = height > 0.0001f ? new Basis(new Quaternion(Vector3.Up, delta / height)) : Basis.Identity;
        _sweep.Radius = radius;
        _sweep.Height = 2 * radius + height;
        using var query = new PhysicsShapeQueryParameters3D
        {
            Shape = _sweep, Transform = new(axis, from.Lerp(to, 0.5f)), CollisionMask = 8
        };
        var space = _root.GetWorld3D().DirectSpaceState;
        foreach (var hit in space.IntersectShape(query, 32))
        {
            if (hit["collider"].AsGodotObject() is not StaticBody3D body
                || !_bodies.TryGetValue(body.GetInstanceId(), out var prop) || done.Contains(prop)) continue;
            var xf = body.GlobalTransform;
            var bounds = body.GetChild<CollisionShape3D>(0).Shape is BoxShape3D box ? new Aabb(box.Size * -0.5f, box.Size)
                : _bounds[(ConcavePolygonShape3D)body.GetChild<CollisionShape3D>(0).Shape];
            var point = xf * (xf.AffineInverse() * to).Clamp(bounds.Position, bounds.End);
            using var ray = PhysicsRayQueryParameters3D.Create(origin, point, 5);
            var blocker = space.IntersectRay(ray);
            if (blocker.Count > 0 && blocker["collider"].AsGodotObject() is StaticBody3D other
                && !prop.Bodies.Contains(other)) continue;
            done.Add(prop);
            struck = true;
            Wound(prop, damage, point, point - origin);
        }
        return struck;
    }

    public void Shake(Vector3 at, float inner, float radius, float damage)
    {
        const int Most = 64;
        if (damage <= 0f || radius <= 0f) return;
        using var ball = new SphereShape3D { Radius = radius };
        using var query = new PhysicsShapeQueryParameters3D { Shape = ball, Transform = new(Basis.Identity, at), CollisionMask = 8 };
        var done = new HashSet<Prop>();
        foreach (var hit in _root.GetWorld3D().DirectSpaceState.IntersectShape(query, Most))
        {
            if (hit["collider"].AsGodotObject() is not StaticBody3D body || !_bodies.TryGetValue(body.GetInstanceId(), out var prop) || !done.Add(prop)) continue;
            var place = prop.Ward is { } ward ? ward.Node.GlobalPosition : prop.Pose.Origin;
            float apart = place.DistanceTo(at);
            if (apart >= inner && apart <= radius) Wound(prop, damage, place, place - at);
        }
    }

    private void Wound(Prop prop, float damage, Vector3 point, Vector3 way)
    {
        bool whole = prop.Health > 0f;
        prop.Health -= MathF.Max(1, damage * prop.Modifier + 0.5f);
        prop.Ward?.Told?.Invoke("DAMAGED");
        if (prop.Health <= 0f)
        {
            if (whole) Break(prop, point, way);
            return;
        }
        foreach (var part in prop.Bodies) part.SetMeta("prop_health", prop.Health);
        if (!prop.Ours) return;
        Burst(point, -way, false);
        Sound(point, "VENOM", "VEN_Wall_Debri_2");
    }

    public void Press(Transform3D pose, Vector3 size, object by, Vector3 speed, float damage, HashSet<object> done)
    {
        const float Close = 0.15f;
        _press.Size = size + 2f * Close * Vector3.One;
        using var query = new PhysicsShapeQueryParameters3D { Shape = _press, Transform = pose, CollisionMask = 8 };
        foreach (var hit in _root.GetWorld3D().DirectSpaceState.IntersectShape(query, 32))
        {
            if (hit["collider"].AsGodotObject() is not StaticBody3D body || !_bodies.TryGetValue(body.GetInstanceId(), out var prop) || !done.Add(prop)) continue;
            var ward = prop.Ward;
            Wound(prop, damage, pose.Origin, speed);
            ward?.Rammed?.Invoke(by, speed);
        }
    }

    private readonly BoxShape3D _press = new();

    public Vector3? InWay(Vector3 from, Vector3 goal, Vector3 ahead)
    {
        const float Around = 3f, Ahead = 0.6f, Soon = 1.5f, Beside = 0.75f;
        var way = (goal - from).Normalized();
        if (way.IsZeroApprox()) return null;
        _sweep.Radius = Around;
        _sweep.Height = 2f * Around;
        using var query = new PhysicsShapeQueryParameters3D { Shape = _sweep, Transform = new(Basis.Identity, from), CollisionMask = 8 };
        foreach (var hit in _root.GetWorld3D().DirectSpaceState.IntersectShape(query, 32))
        {
            if (hit["collider"].AsGodotObject() is not StaticBody3D body || !_bodies.TryGetValue(body.GetInstanceId(), out var prop) || prop.Mesh == null) continue;
            var pose = _root.GlobalTransform * prop.Pose;
            var gap = pose.Origin - from;
            if (gap.Normalized().Dot(ahead) <= Ahead) continue;
            var spot = from + gap.Dot(way) * way;
            if (spot.DistanceTo(from) >= Soon) continue;
            var box = prop.Mesh.GetAabb();
            var local = pose.AffineInverse() * spot;
            if (local.DistanceTo(local.Clamp(box.Position, box.End)) < Beside) return pose.Origin;
        }
        return null;
    }

    private void Break(Prop prop, Vector3 point, Vector3 impulse)
    {
        const uint Stays = 0x40;
        if (prop.Ward is { } ward)
        {
            ward.Told?.Invoke("DESTROYED");
            if (GodotObject.IsInstanceValid(ward.Node) && (prop.Source.Flags & Stays) == 0)
            {
                SpawnRemains(prop, ward.Node.GlobalTransform, impulse.Slide(Vector3.Up).Normalized());
                Show(ward.Node, false);
                _fallen.Add(prop.Pose.Origin);
            }
            BreakSound(prop, point);
            return;
        }
        foreach (var part in prop.Bodies)
        {
            _bodies.Remove(part.GetInstanceId());
            part.CollisionLayer = 0;
            part.CollisionMask = 0;
            part.QueueFree();
        }
        foreach (var view in prop.Views) view.Remove();
        prop.Views.Clear();
        prop.Bodies.Clear();
        _fallen.Add(prop.Pose.Origin);
        var pose = _root.GlobalTransform * prop.Pose;
        var force = impulse.Slide(Vector3.Up).Normalized();
        SpawnRemains(prop, pose, force);
        if (prop.Ours) Burst(point, force, true);
        if (prop.Name.Contains("HYDRANT", StringComparison.OrdinalIgnoreCase) && prop.Mesh != null)
        {
            var b = pose * prop.Mesh.GetAabb();
            var basePoint = b.GetCenter();
            basePoint.Y = b.Position.Y;
            Hydrant(basePoint);
        }
        else BreakSound(prop, point);
    }
}
