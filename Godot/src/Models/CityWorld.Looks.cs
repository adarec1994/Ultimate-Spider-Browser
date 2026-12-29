using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private readonly Dictionary<WorldIndex.Look, Dictionary<Node3D, Node3D>> _homes = [];
    private readonly Dictionary<string, int> _shown = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(PcmReader Pcm, int Part, WorldIndex.Look? Look), List<GeometryInstance3D>> _drawn = [];
    private readonly Dictionary<(PcmReader Pcm, int Part, WorldIndex.Look? Look, Transform3D Pose), StaticBody3D?> _stands = [];
    private readonly Dictionary<(uint Name, WorldIndex.Look? Look), Node3D> _taken = [];
    private readonly Dictionary<Node3D, PropDamage.Ward> _wards = [];
    private readonly Dictionary<Node3D, (Transform3D Pose, bool Shown)> _first = [];
    private readonly HashSet<Node3D> _lost = [];
    internal PropDamage.Ward? WardOf(Node3D node) => _wards.GetValueOrDefault(node);
    internal PropDamage.Ward? Guard(string name, Node3D node, StaticBody3D? body, WorldIndex.DamageSource source, GameEntry? wreck) => _damage?.Guard(name, node, body, source, wreck);
    private Dictionary<uint, List<WorldIndex.Piece>>? _named;
    private List<(uint Name, Transform3D Pose, WorldIndex.Look? Look)>? _marks;
    private Node3D? _loose;

    private void ForgetLooks()
    {
        _homes.Clear();
        _shown.Clear();
        _drawn.Clear();
        _stands.Clear();
        _taken.Clear();
        _wards.Clear();
        _first.Clear();
        _lost.Clear();
        (_named, _marks, _loose) = (null, null, null);
        ForgetWater();
        ForgetBaked();
    }

    private Node3D Under(Node3D root, WorldIndex.Look? look)
    {
        if (look == null) return root;
        if (!_homes.TryGetValue(look, out var homes)) _homes[look] = homes = [];
        if (homes.TryGetValue(root, out var home)) return home;
        homes[root] = home = new Node3D { Name = NameOf(look) };
        if (look.Variant != _shown.GetValueOrDefault(look.District)) (home.Visible, home.ProcessMode) = (false, ProcessModeEnum.Disabled);
        root.AddChild(home);
        return home;
    }

    internal int Look(string district) => _shown.GetValueOrDefault(district);

    private static string NameOf(WorldIndex.Look look) => look.Variant == 0 ? look.District : $"{look.District}_V{look.Variant}";

    public void SetLook(string district, int variant)
    {
        if (_shown.GetValueOrDefault(district) == variant || !_homes.Keys.Any(l => l.Variant == variant && l.District.Equals(district, StringComparison.OrdinalIgnoreCase))) return;
        _shown[district] = variant;
        ++_turnovers;
        if (!Visiting) Out?.Add(Online.News.Look, to =>
        {
            to.Write(district);
            to.Write((byte)variant);
        });
        foreach (var (look, homes) in _homes)
        {
            if (!look.District.Equals(district, StringComparison.OrdinalIgnoreCase)) continue;
            bool on = look.Variant == variant;
            foreach (var home in homes.Values) (home.Visible, home.ProcessMode) = (on, on ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled);
            Boxes?.Show(NameOf(look), on);
        }
    }

    internal bool Here(Node3D thing) => thing.GetParent() is not Node3D { ProcessMode: ProcessModeEnum.Disabled };

    private void KeepNames(WorldIndex world, Node3D[] roots)
    {
        if (!TellsStory) return;
        (_named, _marks) = (world.Named, world.Marks);
        _loose = Layer("Entities");
        foreach (var look in _homes.Keys) if (look.Variant > 0) Boxes?.Show(NameOf(look), false);
        foreach (var pieces in world.Named.Values)
            foreach (var piece in pieces)
            {
                piece.Pcm.Preserve();
                _stands[(piece.Pcm, piece.Part, piece.Look, piece.Pose)] = null;
                _drawn[(piece.Pcm, piece.Part, piece.Look)] = [];
            }
    }

    private void Drawn((PcmReader Pcm, int Part) piece, WorldIndex.Look? look, GeometryInstance3D node)
    {
        if (_drawn.TryGetValue((piece.Pcm, piece.Part, look), out var nodes)) nodes.Add(node);
    }

    private void Stands((PcmReader Pcm, int Part) piece, WorldIndex.Look? look, Transform3D pose, StaticBody3D body)
    {
        if (_stands.ContainsKey((piece.Pcm, piece.Part, look, pose))) _stands[(piece.Pcm, piece.Part, look, pose)] = body;
    }

    internal Node3D? Take(string name)
    {
        if (_named == null || _loose == null || !_named.TryGetValue(GameAssets.Hash(name), out var all)) return null;
        var pieces = all.Where(p => Now(p.Look)).ToArray();
        if (pieces.Length == 0) return null;
        var key = (GameAssets.Hash(name), pieces[0].Look);
        if (_taken.TryGetValue(key, out var taken) && IsInstanceValid(taken)) return _lost.Contains(taken) ? null : taken;
        var pose = pieces[0].Pose;
        var node = new Node3D { Name = name, Transform = pose, Visible = pieces.Any(p => p.Visible) };
        Under(_loose, pieces[0].Look).AddChild(node);
        _first[node] = (pose, node.Visible);
        int bone = 0;
        foreach (var piece in pieces.Where(p => p.Pose == pose))
        {
            ++bone;
            string model = System.IO.Path.GetFileNameWithoutExtension(piece.Pcm.Entry.Name);
            var lods = piece.Pcm.Levels(piece.Part).ToArray();
            for (int i = 0; i < lods.Length; ++i)
            {
                float begin = lods[i].Begin * DetailScale, end = i + 1 < lods.Length ? lods[i + 1].Begin * DetailScale : PropRange;
                if (begin >= PropRange) break;
                var batch = new WorldBatch((int)Detail);
                piece.Pcm.Emit(batch, lods[i].Part, 3, new Vector2(begin, Mathf.Min(end, PropRange)));
                foreach (var mesh in batch.Finish(model))
                {
                    var view = new MeshInstance3D { Name = model, Mesh = mesh, Transform = piece.Mount };
                    if (lods.Length > 1 && Detail != LodMode.FullDetail) (view.VisibilityRangeBegin, view.VisibilityRangeEnd) = (begin, end);
                    view.SetMeta(GameAssets.BoneKey, piece.Member > 0 ? piece.Member - 1 : bone);
                    node.SetMeta(GameAssets.ModelKey, model);
                    node.AddChild(view, true);
                }
                if (Detail == LodMode.FullDetail) break;
            }
            bool alone = false;
            if (_damage?.Hand(model, piece.Pose, piece.Look, node, out alone) is { } ward) _wards[node] = ward;
            if (!alone) Vacate(piece);
            if (_stands.GetValueOrDefault((piece.Pcm, piece.Part, piece.Look, piece.Pose)) is { } body && IsInstanceValid(body) && !body.IsQueuedForDeletion())
                body.Reparent(node);
        }
        return _taken[key] = node;
    }

    internal bool Lose(Node3D thing)
    {
        if (!_first.ContainsKey(thing)) return false;
        if (_lost.Add(thing)) PropDamage.Show(thing, false);
        return true;
    }

    internal void Renew(Node3D thing)
    {
        if (!IsInstanceValid(thing) || !_first.TryGetValue(thing, out var first)) return;
        _lost.Remove(thing);
        PropDamage.Show(thing, true);
        (thing.Transform, thing.Visible) = (first.Pose, first.Shown);
        WardOf(thing)?.Renew();
    }

    internal (Transform3D Pose, Aabb Box)? Standing(string name)
    {
        if (_named == null || !_named.TryGetValue(GameAssets.Hash(name), out var all)) return null;
        var pieces = all.Where(p => Now(p.Look)).ToArray();
        if (pieces.Length == 0) return null;
        var batch = new WorldBatch((int)Detail);
        foreach (var piece in pieces.Where(p => p.Pose == pieces[0].Pose)) piece.Pcm.Emit(batch, piece.Part, 3, new Vector2(0f, PropRange), piece.Mount);
        var boxes = batch.Finish(name).Select(m => m.GetAabb()).ToArray();
        return boxes.Length > 0 ? (pieces[0].Pose, boxes.Aggregate((a, b) => a.Merge(b))) : null;
    }

    internal Node3D? Mark(string name)
    {
        uint hash = GameAssets.Hash(name);
        return _marks?.FirstOrDefault(m => m.Name == hash && Now(m.Look)) is { Name: not 0 } mark ? Marked(name, mark.Pose) : null;
    }

    internal IEnumerable<(uint Name, Transform3D Pose)> MarksAround(Vector3 at, float radius) =>
        _marks?.Where(m => m.Pose.Origin.DistanceSquaredTo(at) <= radius * radius && Now(m.Look)).Select(m => (m.Name, m.Pose)) ?? [];

    private Node3D? Marked(string name, Transform3D pose)
    {
        if (_loose == null) return null;
        var node = new Node3D { Name = name, Transform = pose };
        _loose.AddChild(node, true);
        return node;
    }

    private bool Now(WorldIndex.Look? look) => look == null || _shown.GetValueOrDefault(look.District) == look.Variant;

    private void Vacate(WorldIndex.Piece piece)
    {
        foreach (var (pose, thing) in _bakedOf.GetValueOrDefault((piece.Pcm, piece.Part, piece.Look)) ?? [])
            if (pose.IsEqualApprox(piece.Pose)) _cityAssets?.Materials.Atlas.Hide(thing);
        foreach (var view in _drawn.GetValueOrDefault((piece.Pcm, piece.Part, piece.Look)) ?? [])
        {
            if (!IsInstanceValid(view)) continue;
            if (view is MultiMeshInstance3D { Multimesh: { } many })
            {
                for (int i = 0; i < many.InstanceCount; ++i)
                    if (many.GetInstanceTransform(i).IsEqualApprox(piece.Pose)) many.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.Zero), piece.Pose.Origin));
            }
            else if (view.Transform.IsEqualApprox(piece.Pose)) view.Visible = false;
        }
    }
}
