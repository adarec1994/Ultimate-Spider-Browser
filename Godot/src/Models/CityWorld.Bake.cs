using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const float Close = 80f;
    private const int MostRepeated = 2048, MostWaiting = 5_000_000, Landmark = 14;

    private readonly record struct Level(WorldBatch Batch, float Begin, float End, float Size);
    private sealed record PreparedProp(WorldIndex.Prop Key, List<Transform3D> Poses, ConcavePolygonShape3D? Collision, int Lods, List<Level> Levels, List<Transform3D> Missing);

    private Task<PreparedProp> PrepareProp(GameAssets assets, KeyValuePair<WorldIndex.Prop, List<Transform3D>> item,
        Dictionary<GameEntry, ConcavePolygonShape3D?> shapes, CityPreparation.Pending<BoxWorld.Floors>? floors)
    {
        var (key, poses) = item;
        var pcm = key.Pcm;
        var collision = _physics == null ? null : PropCollision(assets, pcm, key.Part, key.Mount, shapes);
        if (!key.Visible) return Task.FromResult(new PreparedProp(key, poses, collision, 0, [], []));
        var boxes = collision == null ? Boxes : null;
        var areas = _neighborhoods;
        var lods = pcm.Levels(key.Part).ToArray();
        var plan = new PcmReader.Plan(pcm);
        int detail = (int)Detail;
        float scale = DetailScale, limit = Mathf.Min(PropRange, ReachOf(key.Reach));
        int count = 0;
        while (count < lods.Length)
        {
            if (count != 0 && lods[count].Begin * scale >= limit) break;
            plan.Include(lods[count++].Part);
            if (Detail == LodMode.FullDetail) break;
        }
        return Task.Run(() =>
        {
            var levels = new List<Level>(count);
            var missing = new List<Transform3D>();
            for (int i = 0; i < count; ++i)
            {
                float begin = lods[i].Begin * scale;
                float end = Mathf.Min(limit, i + 1 < lods.Length ? lods[i + 1].Begin * scale : limit);
                var batch = new WorldBatch(detail);
                plan.Add(batch, lods[i].Part, 3, new Vector2(begin, end), key.Mount);
                var floor = batch.Extent(out float size);
                bool paves = floor.Size is { Y: < 0.1f, X: > 15f, Z: > 15f } or { Y: < 0.25f, X: > 4.001f, Z: > 4.001f };
                bool lot = key.Reach >= Landmark && i == lods.Length - 1 && floor.Size is { X: > 20f, Y: < 40f, Z: > 20f } &&
                    poses.TrueForAll(p => (p * floor).Position.Y < 8f) && batch.Level(floor.Position.Y + 7f) > 0.25f * floor.Size.X * floor.Size.Z;
                if (paves || lot)
                {
                    (end, batch) = (Everywhere, new WorldBatch(detail));
                    plan.Add(batch, lods[i].Part, 3, new Vector2(begin, end), key.Mount);
                }
                if (i == 0 && boxes != null)
                {
                    var ground = paves ? floors?.Complete() : null;
                    foreach (var pose in poses)
                        if (!boxes.Covers(pose.Origin) || boxes.Lacks(areas?.NameAt(GameSpace.ToGodot(pose.Origin))) || ground?.Carries(pose, floor) == false)
                            missing.Add(pose);
                }
                levels.Add(new Level(batch, begin, end, size));
            }
            return new PreparedProp(key, poses, collision, lods.Length - 1, levels, missing);
        });
    }

    private readonly record struct Lot(Node3D Root, Vector2I Cell, float Size, bool Shaded, bool Blended, int Near, int Far);

    private sealed class Heap
    {
        public float Begin = float.MaxValue, End;
        public readonly List<Part> Parts = [];

        public Part For(CityAtlas.Look look)
        {
            foreach (var part in Parts)
                if (part.Look == look) return part;
            var added = new Part(look);
            Parts.Add(added);
            return added;
        }
    }

    private sealed class Part(CityAtlas.Look look)
    {
        public readonly CityAtlas.Look Look = look;
        public Godot.Collections.Array Arrays = null!;
        public readonly List<(WorldBatch.Surface Source, Transform3D Pose, int Thing)> Copies = [];
        public int Points, Indices;

        public void Assemble(WorldBatch.Surface surface)
        {
            surface.Clear();
            surface.Reserve(Points, Indices);
            foreach (var (source, pose, thing) in Copies) Pile(surface, source, pose, thing);
            Arrays = surface.Pack();
            Copies.Clear();
        }
    }

    private readonly Dictionary<Lot, Heap> _heaps = [];
    private readonly Dictionary<(PcmReader Pcm, int Part, WorldIndex.Look? Look), List<(Transform3D Pose, int Thing)>> _bakedOf = [];
    private int _waiting, _bakedThings, _bakedMeshes, _single;
    private long _bakedPoints;

    private void AddProps(Node3D root, Node3D together, WorldBatch batch, ArrayMesh? mesh, string model, List<Transform3D> poses, float begin, float end, float size,
        WorldIndex.Look? look, (PcmReader Pcm, int Part) piece, bool last = false, bool stays = false)
    {
        if (last && end < Everywhere && poses.FindAll(p => CityLod.Closes(model, p.Origin)) is { Count: > 0 } closing)
        {
            AddProps(root, together, batch, mesh, model, closing, begin, Everywhere, size, look, piece, stays: true);
            poses = poses.FindAll(p => !CityLod.Closes(model, p.Origin));
            if (poses.Count == 0) return;
        }
        float range = end >= Everywhere ? end : RangeOf(size);
        if (begin >= range) return;
        bool bakes = Detail == LodMode.Automatic;
        var ready = bakes ? batch.Ready(false) : [];
        var veils = bakes ? batch.Ready(true) : [];
        int points = ready.Sum(r => r.Surface.Points.Count) + veils.Sum(r => r.Surface.Points.Count);
        if (points == 0)
        {
            AddInstances(root, mesh!, model, poses, begin, end, look, piece);
            return;
        }
        float cell = Mathf.Min(end, range) >= 600f ? 520f : 260f;
        List<Transform3D> few = poses, many = [];
        if (!stays && poses.Count > 1 && poses.Count * (long)points > MostRepeated)
        {
            few = [];
            foreach (var group in poses.GroupBy(p => CellOf(p.Origin, cell)))
            {
                int count = group.Count();
                (count == 1 || count * (long)points <= MostRepeated ? few : many).AddRange(group);
            }
        }
        if (many.Count > 0)
        {
            if (mesh == null)
            {
                mesh = batch.Finish(model, merge: !batch.DirectCutouts).Single();
                Count(mesh);
            }
            AddInstances(root, mesh, model, many, begin, end, look, piece, partition: batch.DirectCutouts ? 48f : 0f);
        }
        if (few.Count == 0) return;

        float until = end >= Everywhere ? end : Mathf.Min(Mathf.Min(end, PropRange), range + 0.5f * size);
        bool shaded = begin < _shadowRange + 2f * size;
        var atlas = _cityAssets!.Materials.Atlas;
        var damage = mesh != null && _damage?.HasModel(model) == true ? _damage : null;
        List<(Transform3D, int)>? named = null;
        if (_drawn.ContainsKey((piece.Pcm, piece.Part, look)) && !_bakedOf.TryGetValue((piece.Pcm, piece.Part, look), out named))
            _bakedOf[(piece.Pcm, piece.Part, look)] = named = [];
        foreach (var pose in few)
        {
            if (ready.Count > 0) Put(pose, ready, false, begin);
            if (veils.Count > 0) Put(pose, veils, true, Mathf.Max(begin, Close));
        }
        _waiting += points * few.Count;
        if (veils.Count != 0 && begin < Close && batch.Veil(model, new Vector2(begin, Mathf.Min(Close, until))) is { } veil)
            AddInstances(root, veil, model, few, begin, Mathf.Min(Close, end), look, piece, size);
        if (batch.Rest(model) is not { } rest) return;
        _single += few.Count * rest.GetSurfaceCount();
        AddInstances(root, rest, model, few, begin, end, look, piece, size);

        void Put(Transform3D pose, List<(CityAtlas.Look, WorldBatch.Surface)> surfaces, bool blended, float from)
        {
            if (from >= until) return;
            int thing = atlas.AddThing(pose.Origin, from, until);
            ++_bakedThings;
            float side = blended ? 260f : cell;
            var lot = new Lot(together, CellOf(pose.Origin, side), side, shaded && !blended, blended, Step(from), Step(until));
            if (!_heaps.TryGetValue(lot, out var heap)) _heaps[lot] = heap = new();
            (heap.Begin, heap.End) = (Mathf.Min(heap.Begin, from), Mathf.Max(heap.End, until));
            var local = pose;
            local.Origin -= MiddleOf(lot);
            foreach (var (wear, surface) in surfaces)
            {
                var part = heap.For(wear);
                part.Points += surface.Points.Count;
                part.Indices += surface.Indices.Count;
                part.Copies.Add((surface, local, thing));
            }
            named?.Add((pose, thing));
            if (damage != null)
            {
                int id = thing;
                damage.Register(model, pose, mesh!, begin <= 0, look, () => atlas.Hide(id));
            }
        }
    }

    private float RangeOf(float size) => Mathf.Lerp(SmallRange, PropRange, Mathf.SmoothStep(10f, 42f, size));
    private static Vector2I CellOf(Vector3 at, float cell) => new(Mathf.FloorToInt(at.X / cell), Mathf.FloorToInt(at.Z / cell));
    private static Vector3 MiddleOf(Lot lot) => new((lot.Cell.X + 0.5f) * lot.Size, 0f, (lot.Cell.Y + 0.5f) * lot.Size);
    private static int Step(float distance) => distance <= 300f ? 0 : distance <= 1000f ? 1 : distance < Everywhere ? 2 : 3;

    private static void Pile(WorldBatch.Surface all, WorldBatch.Surface surface, Transform3D pose, int thing)
    {
        int offset = all.Points.Count;
        bool mirrored = pose.Basis.Determinant() < 0f;
        var turn = pose.Basis.Inverse().Transposed();
        var points = CollectionsMarshal.AsSpan(surface.Points);
        var normals = CollectionsMarshal.AsSpan(surface.Normals);
        var centers = CollectionsMarshal.AsSpan(surface.Centers);
        var positions = WorldBatch.Surface.Extend(all.Points, points.Length);
        var directions = WorldBatch.Surface.Extend(all.Normals, normals.Length);
        var tags = WorldBatch.Surface.Extend(all.Centers, centers.Length);
        for (int i = 0; i < points.Length; ++i)
        {
            positions[i] = pose * points[i];
            directions[i] = (turn * normals[i]).Normalized();
            tags[i] = new Vector2(centers[i].X, thing);
        }
        all.Uv.AddRange(surface.Uv);
        all.Colors.AddRange(surface.Colors);
        if (!mirrored)
        {
            all.Connect(surface.Indices, offset);
            return;
        }
        var from = CollectionsMarshal.AsSpan(surface.Indices);
        var indices = WorldBatch.Surface.Extend(all.Indices, from.Length);
        for (int i = 0; i < from.Length; i += 3)
        {
            indices[i] = offset + from[i];
            indices[i + 1] = offset + from[i + 2];
            indices[i + 2] = offset + from[i + 1];
        }
    }

    private IEnumerable<float> BakeProps(float progress)
    {
        var atlas = _cityAssets!.Materials.Atlas;
        var buffers = new ConcurrentQueue<WorldBatch.Surface>();
        foreach (var (lot, heap) in _heaps.InOrder(pair => Task.Run(() =>
        {
            if (!buffers.TryDequeue(out var surface)) surface = new();
            foreach (var part in pair.Value.Parts) part.Assemble(surface);
            buffers.Enqueue(surface);
            return pair;
        }), 4))
        {
            var mesh = new ArrayMesh { ResourceName = "Props" };
            foreach (var part in heap.Parts)
            {
                using (part.Arrays) mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, part.Arrays);
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, atlas.Worn(part.Look, CityAtlas.Baked, 0, default));
                _bakedPoints += part.Points;
            }
            var node = new MeshInstance3D { Name = "Props", Mesh = mesh, Position = MiddleOf(lot) };
            if (!lot.Shaded) node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            const float Spare = 20f;
            float radius = mesh.GetAabb().Size.Length() * 0.5f + Spare;
            node.VisibilityRangeBegin = Mathf.Max(0f, heap.Begin - radius);
            node.VisibilityRangeEnd = heap.End + radius;
            lot.Root.AddChild(node);
            Count(mesh);
            ++_bakedMeshes;
            heap.Parts.Clear();
            yield return progress;
        }
        _heaps.Clear();
        _waiting = 0;
    }

    private void ForgetBaked()
    {
        _heaps.Clear();
        _bakedOf.Clear();
        (_waiting, _bakedThings, _bakedMeshes, _single, _bakedPoints) = (0, 0, 0, 0, 0);
    }
}
