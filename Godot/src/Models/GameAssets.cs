using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Godot;
using SpiderBrowser.Archive;

namespace SpiderBrowser.Models;

internal sealed class GameAssets
{
    public PcmShader Materials { get; } = new();
    private readonly GameMount _mount;
    internal GameMount Mount => _mount;
    internal bool ExpandDxt1 { get; init; }
    private bool _city;
    internal GameAssets ForCity(CityWorld.SkyType sky)
    {
        var city = new GameAssets(_mount) { _city = true };
        city.Materials.Sky = sky;
        return city;
    }
    internal IEnumerable<GameEntry> Resources => _mount.Resources;
    private readonly CharacterAnimations _animations;
    private readonly Dictionary<(uint, uint), GameEntry> _resources = new();
    private readonly Dictionary<string, WeakReference<Texture2D>> _textures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WeakReference<ArrayMesh>> _meshes = new(StringComparer.OrdinalIgnoreCase);

    static GameAssets()
    {
        NativeLibrary.SetDllImportResolver(typeof(GameAssets).Assembly, (name, assembly, _) =>
        {
            if (name is not ("SpiderNal" or "SpiderWorld")) return IntPtr.Zero;
            string dir = Path.GetDirectoryName(assembly.Location)
                ?? ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug");
            return NativeLibrary.Load(Path.Combine(dir, name + ".dll"));
        });
    }

    public GameAssets(GameMount mount)
    {
        _mount = mount;
        _animations = new(this, mount);
        foreach (GameEntry entry in mount.Resources)
            _resources.TryAdd((entry.Type, entry.Hash), entry);
    }

    public bool TryGet(string path, out GameEntry entry) => _mount.TryGet(path, out entry);

    public GameEntry? Find(GameEntry source, uint type, uint hash)
    {
        if (!_resources.TryGetValue((type, hash), out var any)) return null;
        if (_mount.TryGet(source.Path[..source.Path.LastIndexOf('/')], out var pack))
            foreach (var candidate in pack.Children)
                if (candidate.Hash == hash && candidate.Type == type)
                    return candidate;
        return any;
    }

    internal static uint Hash(string key)
    {
        uint hash = 0;
        foreach (char c in key)
            hash = unchecked(hash * 33 + (uint)(c is >= 'A' and <= 'Z' ? c + 32 : c));
        return hash;
    }

    internal Texture2D?[]? Film(GameEntry model, string name)
    {
        string key = Path.GetFileNameWithoutExtension(name.Replace('\\', '/'));
        return Find(model, 8, Hash(key)) is { } list ? Film(model, list) : null;
    }

    internal Texture2D?[] Film(GameEntry model, GameEntry list)
    {
        var film = new List<Texture2D?>();
        foreach (string line in Encoding.ASCII.GetString(list.ReadPrefix(16384)).Split('\n'))
        {
            var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            int count = words.Length < 2 ? 1 : int.TryParse(words[1], out int said) ? Math.Max(0, said) : 0;
            if (film.Count + count > 1024) break;
            var picture = count > 0 ? ResolveTexture(model, words[0]) : null;
            for (int i = 0; i < count; ++i) film.Add(picture);
        }
        return [.. film];
    }

    public Texture2D? ResolveTexture(GameEntry model, string name, bool timed = false)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        string key = Path.GetFileNameWithoutExtension(name.Replace('\\', '/'));
        if (Find(model, 8, Hash(key)) is { } ifl)
        {
            var frames = Encoding.ASCII.GetString(ifl.ReadPrefix(4096))
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            int slot = _city && timed ? Materials.SkyIndex : 0;
            if (frames.Length != 0) key = Path.GetFileNameWithoutExtension(frames[slot < frames.Length ? slot : 0]);
        }
        var entry = Find(model, 6, Hash(key)) ?? Find(model, 6, Hash(key + ".dds"));
        return entry == null ? null : Texture(entry);
    }

    public Texture2D? Texture(GameEntry entry)
    {
        if (_textures.TryGetValue(entry.Path, out var weak) && weak.TryGetTarget(out var found) &&
            GodotObject.IsInstanceValid(found)) return found;
        using var image = DdsImage.Read(entry);
        if (image == null) return null;
        if (ExpandDxt1 && image.GetFormat() == Image.Format.Dxt1) image.Decompress();
        if (_city && (!image.IsCompressed() || image.Decompress() == Error.Ok))
            image.GenerateMipmaps();
        var texture = ImageTexture.CreateFromImage(image);
        if (_city) texture.SetMeta(CityAtlas.Key, entry.Path);
        if (_city && image.HasMipmaps())
        {
            image.Resize(1, 1, Image.Interpolation.Trilinear);
            texture.SetMeta("_average", image.GetPixel(0, 0));
        }
        texture.ResourceName = entry.Name;
        _textures[entry.Path] = new(texture);
        return texture;
    }

    internal (string Name, Animation Clip, byte[] Container)? Borrow(GameEntry model, uint clip) => _animations.Borrow(model, clip);
    internal byte[]? Holder(uint clip, string rig) => _animations.Holder(clip, Hash(rig));

    public Node3D Whole(GameEntry entry)
    {
        var pieces = Traffic.CarModel.Pieces(this, entry);
        if (pieces.Count == 0) return Build(entry, out _);
        var whole = new Node3D();
        foreach (var (name, id, mesh, pose) in pieces)
        {
            var piece = new MeshInstance3D { Name = name, Mesh = mesh, Transform = pose };
            piece.SetMeta(BoneKey, id - 1);
            whole.AddChild(piece);
        }
        return whole;
    }

    internal static readonly StringName BoneKey = "_usm_bone", ModelKey = "_usm_model";

    public Node3D Build(GameEntry entry, out Aabb bounds)
    {
        var content = Build(entry, out bounds, out var library, false);
        if (library == null || !library.HasMeta(SymbioteChain.MaskKey)) return content;
        var preview = new Node3D();
        preview.AddChild(content);
        var player = new AnimationPlayer();
        player.AddAnimationLibrary("", library);
        preview.AddChild(player);
        preview.Ready += () => SymbioteChain.PoseIdle(player);
        return preview;
    }

    internal Skeleton3D? Frame(GameEntry entry, out Aabb bounds, out AnimationLibrary? library)
    {
        (bounds, library) = (default, null);
        if (!entry.Name.StartsWith("VCL_", StringComparison.OrdinalIgnoreCase) || Find(entry, 2, entry.Hash) == null) return null;
        var places = Traffic.CarModel.Places(this, entry);
        if (places.Count == 0) return null;
        var frame = new Skeleton3D { Name = "Skeleton3D" };
        foreach (var (name, _, pose) in places)
        {
            frame.AddBone(name.ToLowerInvariant());
            frame.SetBoneRest(frame.GetBoneCount() - 1, pose);
        }
        frame.ResetBonePoses();
        foreach (var (name, _, mesh, pose) in Traffic.CarModel.Pieces(this, entry))
        {
            var held = new BoneAttachment3D { Name = name, BoneName = name.ToLowerInvariant() };
            held.AddChild(new MeshInstance3D { Name = "Geometry", Mesh = mesh });
            frame.AddChild(held);
            bounds = bounds.Size == Vector3.Zero ? pose * mesh.GetAabb() : bounds.Merge(pose * mesh.GetAabb());
        }
        try { library = _animations.Load(entry, frame, [.. places.Select(p => p.Bone)], [.. places.Select(p => GameSpace.ToGodot(p.Pose))], false); }
        catch (Exception e) { GD.PushWarning($"Animations for {entry.Path}: {e.Message}"); }
        return frame;
    }

    private ArrayMesh Shape(PcmReader pcm, GameEntry entry, int[]? parts) => Shape(entry, parts, () => pcm);

    internal ArrayMesh Shape(GameEntry entry, int[] parts) => Shape(entry, parts, () => new PcmReader(entry, this, shown: parts));

    private ArrayMesh Shape(GameEntry entry, int[]? parts, Func<PcmReader> read)
    {
        string key = parts == null ? entry.Path : $"{entry.Path}#{string.Join(',', parts)}";
        if (_meshes.TryGetValue(key, out var weak) && weak.TryGetTarget(out var known) && GodotObject.IsInstanceValid(known)) return known;
        var mesh = read().ReadMesh();
        _meshes[key] = new(mesh);
        return mesh;
    }

    internal Skeleton3D? Puppet(GameEntry entry, int[]? parts, out int[] logical, out Transform3D[] bind)
    {
        var pcm = new PcmReader(entry, this, shown: parts);
        (logical, bind) = ([], pcm.BindPoses);
        if (bind.Length == 0) return null;
        var skeleton = CharacterRig.Create(this, entry, bind, out logical, out bool chains);
        var model = new MeshInstance3D { Name = "Geometry", Mesh = Shape(pcm, entry, parts) };
        skeleton.AddChild(model);
        model.Skeleton = new NodePath("..");
        model.Skin = skeleton.CreateSkinFromRestTransforms();
        if (chains) SymbioteChain.Attach(skeleton, 31, entry.Name, Materials);
        return skeleton;
    }

    public Node3D Build(GameEntry entry, out Aabb bounds, out AnimationLibrary? library, bool animate = true, bool shared = false, string? extraClips = null, int[]? parts = null)
    {
        library = null;
        var pcm = new PcmReader(entry, this, shown: parts);
        var mesh = Shape(pcm, entry, parts);
        bounds = mesh.GetAabb();
        var model = new MeshInstance3D { Name = "Geometry", Mesh = mesh };
        FilmReel.Attach(model, pcm.BindPoses.Length == 0);
        if (pcm.BindPoses.Length == 0) return model;
        var skeleton = CharacterRig.Create(this, entry, pcm.BindPoses, out var logical, out bool hasChains);
        skeleton.AddChild(model);
        model.Skeleton = new NodePath("..");
        model.Skin = skeleton.CreateSkinFromRestTransforms();
        if (animate || hasChains)
        {
            try { library = _animations.Load(entry, skeleton, logical, pcm.BindPoses, shared, extraClips); }
            catch (Exception e) { GD.PushWarning($"Animations for {entry.Path}: {e.Message}"); }
        }
        if (library != null && library.HasMeta(SymbioteChain.MaskKey))
            SymbioteChain.Attach(skeleton, library.GetMeta(SymbioteChain.MaskKey).AsInt32(), entry.Name, Materials);
        return skeleton;
    }
}
