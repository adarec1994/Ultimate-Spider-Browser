using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const float Close = 80f;
    private const int MostRepeated = 4096, MostWaiting = 3_000_000;

    private readonly record struct Lot(Node3D Root, Vector2I Cell, float Size, bool Shaded, bool Blended, int Near, int Far);

    private sealed class Heap
    {
        public float Begin = float.MaxValue, End;
        public readonly List<(CityAtlas.Look Look, WorldBatch.Surface Surface)> Parts = [];
    }

    private readonly Dictionary<Lot, Heap> _heaps = [];
    private readonly Dictionary<(PcmReader Pcm, int Part, WorldIndex.Look? Look), List<(Transform3D Pose, int Thing)>> _bakedOf = [];
    private int _waiting, _bakedThings, _bakedMeshes, _single;
    private long _bakedPoints;

    private void AddProps(Node3D root, Node3D together, WorldBatch batch, ArrayMesh mesh, string model, List<Transform3D> poses, float begin, float end,
        WorldIndex.Look? look, (PcmReader Pcm, int Part) piece)
    {
        float size = mesh.GetAabb().Size.Length(), range = end >= Everywhere ? end : RangeOf(size);
        if (begin >= range) return;
        bool bakes = Detail == LodMode.Automatic;
        var ready = bakes ? batch.Ready(false) : [];
        var veils = bakes ? batch.Ready(true) : [];
        int points = ready.Sum(r => r.Surface.Points.Count) + veils.Sum(r => r.Surface.Points.Count);
        if (points == 0)
        {
            AddInstances(root, mesh, model, poses, begin, end, look, piece);
            return;
        }
        float cell = Mathf.Min(end, range) >= 600f ? 520f : 260f;
        List<Transform3D> few = [], many = [];
        foreach (var group in poses.GroupBy(p => CellOf(p.Origin, cell)))
        {
            var here = group.ToList();
            (here.Count * points <= MostRepeated || here.Count == 1 ? few : many).AddRange(here);
        }
        if (many.Count > 0) AddInstances(root, mesh, model, many, begin, end, look, piece);
        if (few.Count == 0) return;

        float last = end >= Everywhere ? end : Mathf.Min(Mathf.Min(end, PropRange), range + 0.5f * size);
        bool shaded = begin < ShadowRange + 2f * size;
        var atlas = _cityAssets!.Materials.Atlas;
        List<(Transform3D, int)>? named = null;
        if (_drawn.ContainsKey((piece.Pcm, piece.Part, look)) && !_bakedOf.TryGetValue((piece.Pcm, piece.Part, look), out named))
            _bakedOf[(piece.Pcm, piece.Part, look)] = named = [];
        foreach (var pose in few)
        {
            if (ready.Count > 0) Put(pose, ready, false, begin);
            if (veils.Count > 0) Put(pose, veils, true, Mathf.Max(begin, Close));
        }
        _waiting += points * few.Count;
        if (_waiting > MostWaiting) BakeProps();
        if (begin < Close && batch.Veil(model, new Vector2(begin, Mathf.Min(Close, last))) is { } veil)
            AddInstances(root, veil, model, few, begin, Mathf.Min(Close, end), look, piece, size);
        if (batch.Rest(model) is not { } rest) return;
        _single += few.Count * rest.GetSurfaceCount();
        AddInstances(root, rest, model, few, begin, end, look, piece, size);

        void Put(Transform3D pose, List<(CityAtlas.Look, WorldBatch.Surface)> surfaces, bool blended, float from)
        {
            if (from >= last) return;
            int thing = atlas.AddThing(pose.Origin, from, last);
            ++_bakedThings;
            float side = blended ? 260f : cell;
            var lot = new Lot(together, CellOf(pose.Origin, side), side, shaded && !blended, blended, Step(from), Step(last));
            if (!_heaps.TryGetValue(lot, out var heap)) _heaps[lot] = heap = new();
            (heap.Begin, heap.End) = (Mathf.Min(heap.Begin, from), Mathf.Max(heap.End, last));
            var middle = MiddleOf(lot);
            foreach (var (wear, surface) in surfaces) Pile(heap, wear, surface, pose, middle, thing);
            named?.Add((pose, thing));
            _damage?.Register(model, pose, mesh, begin <= 0, look, () => atlas.Hide(thing));
        }
    }

    private float RangeOf(float size) => Mathf.Lerp(SmallRange, PropRange, Mathf.SmoothStep(10f, 42f, size));
    private static Vector2I CellOf(Vector3 at, float cell) => new(Mathf.FloorToInt(at.X / cell), Mathf.FloorToInt(at.Z / cell));
    private static Vector3 MiddleOf(Lot lot) => new((lot.Cell.X + 0.5f) * lot.Size, 0f, (lot.Cell.Y + 0.5f) * lot.Size);
    private static int Step(float distance) => distance <= 300f ? 0 : distance <= 1000f ? 1 : distance < Everywhere ? 2 : 3;

    private static void Pile(Heap heap, CityAtlas.Look wear, WorldBatch.Surface surface, Transform3D pose, Vector3 middle, int thing)
    {
        int at = heap.Parts.FindIndex(p => p.Look == wear);
        if (at < 0)
        {
            at = heap.Parts.Count;
            heap.Parts.Add((wear, new()));
        }
        var all = heap.Parts[at].Surface;
        int offset = all.Points.Count;
        bool mirrored = pose.Basis.Determinant() < 0f;
        var turn = pose.Basis.Inverse().Transposed();
        pose.Origin -= middle;
        foreach (var point in surface.Points) all.Points.Add(pose * point);
        foreach (var normal in surface.Normals) all.Normals.Add((turn * normal).Normalized());
        all.Uv.AddRange(surface.Uv);
        all.Colors.AddRange(surface.Colors);
        foreach (var center in surface.Centers) all.Centers.Add(new Vector2(center.X, thing));
        for (int i = 0; i < surface.Indices.Count; i += 3)
        {
            int a = surface.Indices[i], b = surface.Indices[i + 1], c = surface.Indices[i + 2];
            if (mirrored) (b, c) = (c, b);
            all.Indices.Add(offset + a);
            all.Indices.Add(offset + b);
            all.Indices.Add(offset + c);
        }
    }

    private void BakeProps()
    {
        var atlas = _cityAssets!.Materials.Atlas;
        foreach (var (lot, heap) in _heaps)
        {
            var mesh = new ArrayMesh { ResourceName = "Props" };
            foreach (var (wear, surface) in heap.Parts)
            {
                surface.Into(mesh, atlas.Worn(wear, CityAtlas.Baked, 0, default));
                _bakedPoints += surface.Points.Count;
            }
            var node = new MeshInstance3D { Name = "Props", Mesh = mesh, Position = MiddleOf(lot) };
            if (!lot.Shaded) node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            const float Spare = 20f;
            float radius = mesh.GetAabb().Size.Length() * 0.5f + Spare;
            node.VisibilityRangeBegin = Mathf.Max(0f, heap.Begin - radius);
            node.VisibilityRangeEnd = heap.End + radius;
            lot.Root.AddChild(node, true);
            Count(mesh);
            ++_bakedMeshes;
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
