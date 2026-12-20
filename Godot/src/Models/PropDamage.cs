using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private PropDamage? _damage;

    public void BeginPropAttack() => _damage?.BeginAttack();

    public void StrikeProps(Vector3 origin, Vector3 from, Vector3 to, float radius, float damage)
    {
        if (Loaded && _playing) _damage?.Strike(origin, from, to, radius, damage);
    }
}

internal sealed partial class PropDamage
{
    private sealed class Prop(string name, Transform3D pose, WorldIndex.DamageSource source)
    {
        public readonly string Name = name;
        public readonly Transform3D Pose = pose;
        public readonly List<StaticBody3D> Bodies = [];
        public readonly List<Slot> Views = [];
        public ArrayMesh? Mesh;
        public float Health = source.Health;
        public readonly float Modifier = source.Modifier;
        public readonly uint Debris = source.Debris;
        public readonly uint Sound = source.Sound;
    }

    private sealed class Slot(GeometryInstance3D node, Slot[] batch, int index, Transform3D pose)
    {
        private int _index = index;
        private readonly Transform3D _pose = pose;
        public void Remove()
        {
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

    private readonly Dictionary<(string Model, Transform3D Pose), Prop> _placements = [];
    private readonly Dictionary<ulong, Prop> _bodies = [];
    private readonly Dictionary<uint, GameEntry> _debris = [];
    private readonly Dictionary<string, GameEntry> _variants = new(StringComparer.OrdinalIgnoreCase);
    private readonly Node3D _root;
    private readonly GameAssets _assets;
    private readonly Func<float> _volume;
    private readonly CapsuleShape3D _sweep = new();
    private readonly Dictionary<ConcavePolygonShape3D, Aabb> _bounds = [];
    private readonly HashSet<Prop> _hit = [];
    private readonly HashSet<string> _models = [];
    public int Count { get; }

    public void BeginAttack() => _hit.Clear();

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
                actors[source.Id] = prop = new Prop(key.Model, key.Pose, source);
            if (source.Debris != 0) debrisKeys.Add(source.Debris);
            _placements.Add(key, prop);
            _models.Add(key.Model);
        }
        var overlays = new Dictionary<(string, Vector3), Prop>();
        foreach (var (key, prop) in _placements)
        {
            string shared = key.Model[(key.Model.LastIndexOf('_') + 1)..];
            if (shared is "STREETLAMPA" or "TRAFFICLIGHTA" or "HYDRANTA")
                overlays[(shared, key.Pose.Origin)] = prop;
        }
        int count = actors.Count;
        foreach (var ((pcm, _, _, visible), poses) in world.Props)
        {
            if (!visible) continue;
            string model = Path.GetFileNameWithoutExtension(pcm.Entry.Name);
            if (StreetProfile(model) is not { } profile) continue;
            _models.Add(model);
            if (profile.Debris != 0) debrisKeys.Add(profile.Debris);
            foreach (var pose in poses)
            {
                var key = (model, pose);
                if (_placements.ContainsKey(key)) continue;
                if (!overlays.TryGetValue((model, pose.Origin), out var prop))
                {
                    prop = new Prop(model, pose, profile);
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
            new(-1, hp, 1, debris == null ? 0 : GameAssets.Hash(debris), GameAssets.Hash(sound));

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
        ConcavePolygonShape3D? collision)
    {
        if (!_models.Contains(name)) return;
        if (collision != null && _bounds.TryGetValue(collision, out var box))
        {
            int axes = 0;
            for (int i = 0; i < 3; i++) if (box.Size[i] > 0.02f) axes++;
            if (axes >= 2) return;
        }
        ConcavePolygonShape3D? shape = null;
        foreach (var pose in poses)
        {
            if (!_placements.TryGetValue((name, pose), out var prop)) continue;
            if (collision == null && prop.Bodies.Count > 0) continue;
            shape ??= mesh.CreateTrimeshShape();
            if (shape == null) return;
            shape.BackfaceCollision = true;
            var body = new StaticBody3D { Transform = pose, CollisionLayer = 8, CollisionMask = 0 };
            body.AddChild(new CollisionShape3D { Shape = shape });
            root.AddChild(body);
            Register(name, pose, body, shape);
        }
    }

    public void Register(string name, Transform3D pose, StaticBody3D body, ConcavePolygonShape3D shape)
    {
        if (!_placements.TryGetValue((name, pose), out var prop)) return;
        body.CollisionLayer |= 8;
        body.SetMeta("breakable", name);
        body.SetMeta("prop_health", prop.Health);
        prop.Bodies.Add(body);
        _bodies.Add(body.GetInstanceId(), prop);
        if (!_bounds.ContainsKey(shape))
        {
            var points = shape.GetFaces();
            var bounds = new Aabb(points[0], Vector3.Zero);
            foreach (var p in points) bounds = bounds.Expand(p);
            _bounds[shape] = bounds;
        }
    }

    public void Register(string name, GeometryInstance3D node, ArrayMesh mesh, Transform3D[] poses, bool near)
    {
        if (!_models.Contains(name)) return;
        if (!Array.Exists(poses, pose => _placements.ContainsKey((name, pose)))) return;
        var batch = new Slot[poses.Length];
        for (int i = 0; i < poses.Length; ++i)
        {
            batch[i] = new(node, batch, i, poses[i]);
            if (!_placements.TryGetValue((name, poses[i]), out var prop)) continue;
            prop.Views.Add(batch[i]);
            if (near && (prop.Mesh == null || mesh.GetAabb().Size.LengthSquared() > prop.Mesh.GetAabb().Size.LengthSquared()))
                prop.Mesh = mesh;
        }
    }

    public void Strike(Vector3 origin, Vector3 from, Vector3 to, float radius, float damage)
    {
        if (damage <= 0 || radius <= 0) return;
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
                || !_bodies.TryGetValue(body.GetInstanceId(), out var prop) || _hit.Contains(prop)) continue;
            var xf = body.GlobalTransform;
            var bounds = _bounds[(ConcavePolygonShape3D)body.GetChild<CollisionShape3D>(0).Shape];
            var point = xf * (xf.AffineInverse() * to).Clamp(bounds.Position, bounds.End);
            using var ray = PhysicsRayQueryParameters3D.Create(origin, point, 5);
            var blocker = space.IntersectRay(ray);
            if (blocker.Count > 0 && blocker["collider"].AsGodotObject() is StaticBody3D other
                && !prop.Bodies.Contains(other)) continue;
            _hit.Add(prop);
            prop.Health -= MathF.Max(1, damage * prop.Modifier + 0.5f);
            if (prop.Health <= 0) Break(prop, point, point - origin);
            else
            {
                foreach (var part in prop.Bodies) part.SetMeta("prop_health", prop.Health);
                Burst(point, origin - point, false);
                Sound(point, "VENOM", "VEN_Wall_Debri_2", 0.35f);
            }
        }
    }

    private void Break(Prop prop, Vector3 point, Vector3 impulse)
    {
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
        var pose = _root.GlobalTransform * prop.Pose;
        var force = impulse.Slide(Vector3.Up).Normalized();
        SpawnRemains(prop, pose, force);
        Burst(point, force, true);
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
