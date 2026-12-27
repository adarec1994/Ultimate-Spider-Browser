using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Scenes;

internal sealed class SceneFigure
{
    private readonly SymbioteChain?[] _chains = [];
    private readonly Node3D[][] _pieces = [];
    private readonly bool _stiff;
    private readonly int _root;

    private readonly Node3D? _body;
    public Node3D? Body => GodotObject.IsInstanceValid(_body) ? _body : null;
    private Skeleton3D? Bones => Body as Skeleton3D;
    public int[] Logical { get; }
    public int[] Parents { get; }
    public float[] Bind { get; }
    public byte[]? Rig { get; }
    public Transform3D From { get; set; } = Transform3D.Identity;

    private SceneFigure(Skeleton3D bones, int[] logical, Transform3D[] bind, byte[] rig)
    {
        (_body, Logical, Rig) = (bones, logical, rig);
        Parents = [.. Enumerable.Range(0, bind.Length).Select(bones.GetBoneParent)];
        Bind = new float[bind.Length * 16];
        for (int i = 0; i < bind.Length; ++i)
        {
            for (int column = 0; column < 4; ++column)
                for (int row = 0; row < 3; ++row) Bind[i * 16 + column * 4 + row] = bind[i][column][row];
            Bind[i * 16 + 15] = 1f;
        }
        _root = Math.Max(0, Array.IndexOf(Parents, -1));
        _chains = [.. SymbioteChain.Names.Select(n => bones.GetNodeOrNull<SymbioteChain>(n))];
    }

    private SceneFigure(Node3D? body, (int Bone, Node3D[] Pieces)[] pieces)
    {
        _body = body;
        Logical = [0, .. pieces.Select(p => p.Bone)];
        Parents = [.. Logical.Select(_ => -1)];
        _pieces = [[], .. pieces.Select(p => p.Pieces)];
        Bind = new float[Logical.Length * 16];
        for (int i = 0; i < Bind.Length; i += 16) (Bind[i], Bind[i + 5], Bind[i + 10], Bind[i + 15]) = (1f, 1f, 1f, 1f);
    }

    private SceneFigure(IEnumerable<int> bones, Skeleton3D frame) : this(frame, [.. bones.Select(b => (b, Array.Empty<Node3D>()))]) => _stiff = true;

    public static SceneFigure Spot() => new(null, []);

    public static SceneFigure? Of(GameAssets assets, GameEntry mesh, Node3D? live = null)
    {
        var pieces = Traffic.CarModel.Pieces(assets, mesh);
        if (pieces.Count == 0) return live == null ? null : Parted(live);
        var body = live ?? assets.Whole(mesh);
        return new SceneFigure(body, [.. pieces.Select(p => (p.Id - 1, body.GetNodeOrNull<Node3D>(p.Name) is { } piece ? new[] { piece } : []))]);
    }

    public static SceneFigure? Parted(Node3D live)
    {
        var parts = live.GetChildren().OfType<Node3D>().Where(c => c.HasMeta(GameAssets.BoneKey)).GroupBy(c => c.GetMeta(GameAssets.BoneKey).AsInt32()).OrderBy(g => g.Key).ToArray();
        return parts.Length < 2 ? null : new SceneFigure(live, [.. parts.Select(g => (g.Key, g.ToArray()))]);
    }

    public static GameEntry? Mesh(GameAssets assets, GameEntry entity, byte[] data)
    {
        if (!assets.Mount.TryGet(entity.Path[..entity.Path.LastIndexOf('/')], out var pack)) return null;
        if (pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == entity.Hash) is { } own) return own;
        var meshes = pack.Children.Where(e => e.Type == 21).ToLookup(e => e.Hash);
        for (int at = (data.Length & ~3) - 4; at >= 0; at -= 4)
            if (meshes[BitConverter.ToUInt32(data, at)].FirstOrDefault() is { } mesh) return mesh;
        return null;
    }

    public static SceneFigure? Of(GameAssets assets, GameEntry entity, int seed)
    {
        byte[] data = entity.ReadBytes(1 << 20);
        return Mesh(assets, entity, data) is { } mesh && assets.Mount.TryGet(mesh.Path[..mesh.Path.LastIndexOf('/')], out var pack) ? Of(assets, pack, mesh, data, 0, seed) : null;
    }

    public static SceneFigure? Of(GameAssets assets, GameEntry pack, GameEntry mesh, byte[]? entity, uint costume, int seed)
    {
        if (assets.Find(mesh, 2, mesh.Hash) is not { } skeleton) return null;
        var wardrobe = entity == null ? null : Wardrobe.Read(entity, assets.Mount.HashNames);
        var random = new Random(seed);
        var outfit = wardrobe?.Named(costume) ?? wardrobe?.Outfits[random.Next(wardrobe.Outfits.Count)];
        if (assets.Puppet(mesh, outfit?.Parts, out var logical, out var bind) is not { } bones) return null;
        Wardrobe.Dress(bones.GetNode<MeshInstance3D>("Geometry"), Wardrobe.AllPictures(assets, pack, mesh), outfit, Wardrobe.Number(random));
        return new SceneFigure(bones, logical, bind, skeleton.ReadBytes(16 << 20));
    }

    public static SceneFigure? Over(GameAssets assets, GameEntry mesh, Skeleton3D live)
    {
        if (assets.Find(mesh, 2, mesh.Hash) is not { } skeleton) return null;
        var bind = new PcmReader(mesh, assets).BindPoses;
        if (bind.Length == 0 && Traffic.CarModel.Places(assets, mesh) is var places && places.Count == live.GetBoneCount()) return new SceneFigure(places.Select(p => p.Bone), live);
        if (bind.Length != live.GetBoneCount()) return null;
        CharacterRig.Create(assets, mesh, bind, out var logical, out _).Free();
        return new SceneFigure(live, logical, bind, skeleton.ReadBytes(16 << 20));
    }

    private static (Vector3 Place, Quaternion Turn) Bone(BodyKeys keys, int bone, in Between at)
    {
        var values = keys.Keys;
        int a = (bone * keys.Samples + at.From) * 7, b = (bone * keys.Samples + at.To) * 7;
        Vector3 V(int i) => new(values[i], values[i + 1], values[i + 2]);
        Quaternion Q(int i) => new(values[i + 3], values[i + 4], values[i + 5], values[i + 6]);
        return (GameSpace.ToGodot(V(a).Lerp(V(b), at.Way)), GameSpace.ToGodot(Q(a).Slerp(Q(b), at.Way)));
    }

    public (Vector3 Place, Vector3 Ahead) Stand(BodyKeys keys, float share)
    {
        var (place, turn) = Bone(keys, _root, new Between(keys.Frames, share));
        var rest = _stiff ? Quaternion.Identity : Bones?.GetBoneRest(_root).Basis.GetRotationQuaternion() ?? Quaternion.Identity;
        var ahead = new Basis(turn * rest.Inverse()) * Vector3.Forward;
        return (GameSpace.ToGodot(From * place), GameSpace.ToGodot(From.Basis * ahead));
    }

    public void Pose(BodyKeys keys, float share)
    {
        if (Body == null) return;
        var at = new Between(keys.Frames, share);
        var (middle, facing) = Bone(keys, _root, at);
        if (_stiff && Bones is { } frame)
        {
            var whole = new Transform3D(new Basis(facing.Normalized()), middle);
            frame.GlobalTransform = From * whole;
            for (int i = 1; i < Logical.Length; ++i)
            {
                var (place, turn) = Bone(keys, i, at);
                var own = whole.AffineInverse() * new Transform3D(new Basis(turn.Normalized()), place);
                frame.SetBonePosePosition(i - 1, own.Origin);
                frame.SetBonePoseRotation(i - 1, own.Basis.GetRotationQuaternion());
            }
            return;
        }
        if (Bones is not { } bones)
        {
            Body.GlobalTransform = From * new Transform3D(new Basis(facing.Normalized()), middle);
            for (int i = 1; i < _pieces.Length; ++i)
                if (_pieces[i].Length > 0)
                {
                    var (place, turn) = Bone(keys, i, at);
                    foreach (var piece in _pieces[i]) piece.GlobalTransform = From * new Transform3D(new Basis(turn.Normalized()), place);
                }
            return;
        }
        bones.GlobalTransform = From * new Transform3D(Basis.Identity, middle);
        for (int bone = 0; bone < Parents.Length; ++bone)
        {
            var (place, turn) = Bone(keys, bone, at);
            bones.SetBonePosePosition(bone, Parents[bone] < 0 ? place - middle : place);
            bones.SetBonePoseRotation(bone, turn);
        }
        if (keys.Curves is not { } curves) return;
        for (int chain = 0; chain < _chains.Length; ++chain)
        {
            if (_chains[chain] is not { } tentacle || (keys.Chains & 1 << chain) == 0) continue;
            Vector3 C(int slot)
            {
                int from = (chain * SymbioteChain.Properties.Length + slot) * keys.Samples * 3;
                Vector3 P(int f) => new(curves[from + 3 * f], curves[from + 3 * f + 1], curves[from + 3 * f + 2]);
                return P(at.From).Lerp(P(at.To), at.Way);
            }
            Vector3 Point(int slot) => GameSpace.ToGodot(C(slot)) - middle;
            tentacle.Profile = C(0);
            (tentacle.Point1, tentacle.Point2, tentacle.Point3) = (Point(1), Point(2), Point(3));
            (tentacle.Point4, tentacle.Point5, tentacle.Point6) = (Point(4), Point(5), Point(6));
        }
    }
}
