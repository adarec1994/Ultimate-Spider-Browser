using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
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
    internal readonly ConcurrentDictionary<(GameEntry Model, GameEntry? Entity, int Count), CharacterRig.Layout> Rigs = new();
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
    }

    public bool TryGet(string path, out GameEntry entry) => _mount.TryGet(path, out entry);

    public GameEntry? Find(uint type, uint hash) => _mount.Resource(type, hash);

    internal CharacterAnimations NewAnimationReader() => _animations.Fork();

    internal CharacterAnimations.Pending? PrepareHero(string name)
    {
        if (!TryGet($"game://packs/pc/{name}.PCPACK", out var pack)) return null;
        var hash = Hash(name);
        var model = pack.Children.FirstOrDefault(entry => entry.Type == 21 && entry.Hash == hash);
        return model == null ? null : new CharacterAnimations.Pending(_animations, model);
    }

    public GameEntry? Find(GameEntry source, uint type, uint hash)
    {
        if (source.Kind == GameKind.Resource && source.Reader?.Find(type, hash) is { } local) return local;
        return _mount.Resource(type, hash);
    }

    internal static uint Hash(string key)
    {
        uint hash = 0;
        foreach (char c in key)
            hash = unchecked(hash * 33 + (uint)(c is >= 'A' and <= 'Z' ? c + 32 : c));
        return hash;
    }

    internal Texture2D?[]? Film(GameEntry model, string name, bool defer = false)
    {
        string key = Path.GetFileNameWithoutExtension(name.Replace('\\', '/'));
        return Find(model, 8, Hash(key)) is { } list ? Film(model, list, defer) : null;
    }

    internal Texture2D?[] Film(GameEntry model, GameEntry list, bool defer = false)
    {
        var key = (model.Kind == GameKind.Resource ? model.Reader : null, list, defer);
        if (_preparing != null && _preparing.Films.TryGetValue(key, out var ready)) return ready;
        var film = new List<Texture2D?>();
        foreach (string line in Encoding.ASCII.GetString(list.ReadPrefix(16384)).Split('\n'))
        {
            var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            int count = words.Length < 2 ? 1 : int.TryParse(words[1], out int said) ? Math.Max(0, said) : 0;
            if (film.Count + count > 1024) break;
            var picture = count > 0 ? ResolveTexture(model, words[0], defer: defer) : null;
            for (int i = 0; i < count; ++i) film.Add(picture);
        }
        var frames = film.ToArray();
        if (_preparing != null) _preparing.Films.Add(key, frames);
        return frames;
    }

    public Texture2D? ResolveTexture(GameEntry model, string name, bool timed = false, bool defer = false)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        string key = Path.GetFileNameWithoutExtension(name.Replace('\\', '/'));
        if (Find(model, 8, Hash(key)) is { } ifl)
        {
            if (_preparing == null || !_preparing.Names.TryGetValue(ifl, out var frames))
            {
                frames = Encoding.ASCII.GetString(ifl.ReadPrefix(4096))
                    .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                _preparing?.Names.Add(ifl, frames);
            }
            int slot = _city && timed ? Materials.SkyIndex : 0;
            if (frames.Length != 0) key = Path.GetFileNameWithoutExtension(frames[slot < frames.Length ? slot : 0]);
        }
        var entry = Find(model, 6, Hash(key)) ?? Find(model, 6, Hash(key + ".dds"));
        return entry == null ? null : Texture(entry, defer);
    }

    public Texture2D? Texture(GameEntry entry) => Texture(entry, false);

    private CityImages? _preparing;

    internal sealed class CityImages : IDisposable
    {
        private sealed class SameData : IEqualityComparer<ReadOnlyMemory<byte>>
        {
            public bool Equals(ReadOnlyMemory<byte> a, ReadOnlyMemory<byte> b) => a.Span.SequenceEqual(b.Span);

            public int GetHashCode(ReadOnlyMemory<byte> data)
            {
                var hash = new HashCode();
                hash.AddBytes(data.Span);
                return hash.ToHashCode();
            }
        }

        internal readonly Dictionary<GameEntry, Lazy<Image?>> Pictures;
        internal readonly Dictionary<GameEntry, string[]> Names = [];
        internal readonly Dictionary<(GameEntry.PackReader? Pack, GameEntry List, bool Deferred), Texture2D?[]> Films = [];

        private readonly Dictionary<ReadOnlyMemory<byte>, Lazy<Image?>> _unique = new(new SameData());
        private readonly GameAssets _assets;
        private readonly Task _work;
        private volatile bool _stop;

        internal CityImages(GameAssets assets, List<GameEntry> entries)
        {
            _assets = assets;
            Pictures = new(entries.Count);
            assets._preparing = this;
            long available = Math.Min(64L << 20, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 128);
            foreach (var entry in entries)
            {
                if (entry.Size > available || entry.Size > 1 << 20) continue;
                available -= entry.Size;
                Pictures.Add(entry, new Lazy<Image?>(() => Shared(entry)));
            }
            entries.Clear();
            var pending = Pictures.Values.ToArray();
            _work = Task.Run(() =>
            {
                foreach (var image in pending)
                {
                    if (_stop) return;
                    _ = image.Value;
                }
            });
        }

        private Image? Shared(GameEntry entry)
        {
            var bytes = DdsImage.Source(entry);
            Lazy<Image?> pixels;
            lock (_unique)
                if (!_unique.TryGetValue(bytes, out pixels!))
                    _unique.Add(bytes, pixels = new(() => _assets.Pixels(bytes)));
            return pixels.Value;
        }

        public void Dispose()
        {
            if (_stop) return;
            _stop = true;
            _work.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
            foreach (var image in _unique.Values)
                if (image.IsValueCreated) image.Value?.Dispose();
            _unique.Clear();
            _assets._preparing = null;
        }
    }

    private Image? Pixels(ReadOnlyMemory<byte> data)
    {
        var image = DdsImage.Read(data);
        if (image == null) return null;
        if (ExpandDxt1 && image.GetFormat() == Image.Format.Dxt1) image.Decompress();
        if (_city && (!image.IsCompressed() || image.Decompress() == Error.Ok)) image.GenerateMipmaps();
        return image;
    }

    private Texture2D? Texture(GameEntry entry, bool defer)
    {
        if (_textures.TryGetValue(entry.Path, out var weak) && weak.TryGetTarget(out var found) &&
            GodotObject.IsInstanceValid(found)) return found;
        var atlas = _city ? Materials.Atlas : null;
        if (atlas?.Waiting(entry.Path) is { } staged)
        {
            if (!defer)
            {
                atlas.Upload(staged);
                _textures[entry.Path] = new(staged);
            }
            return staged;
        }
        var ready = _preparing?.Pictures.GetValueOrDefault(entry);
        using var direct = ready == null ? Pixels(DdsImage.Source(entry)) : null;
        var image = ready != null ? ready.Value : direct;
        if (image == null) return null;
        bool store = atlas is { Open: true } && image.HasMipmaps();
        defer &= store;
        var texture = defer ? new ImageTexture() : ImageTexture.CreateFromImage(image);
        if (store) atlas!.Store(entry.Path, texture, image, defer);
        texture.ResourceName = entry.Name;
        if (!defer) _textures[entry.Path] = new(texture);
        return texture;
    }

    internal (string Name, Animation Clip, byte[] Container)? Borrow(GameEntry model, uint clip) => _animations.Borrow(model, clip);
    internal byte[]? Holder(uint clip, string rig) => _animations.Holder(clip, Hash(rig));

    internal (AnimationLibrary Clips, Skeleton3D Frame)? School(GameEntry model)
    {
        var pcm = new PcmReader(model, this);
        var frame = CharacterRig.Create(this, model, pcm.BindPoses, out var logical, out _);
        if (_animations.Load(model, frame, logical, pcm.BindPoses, true) is { } clips) return (clips, frame);
        frame.Free();
        return null;
    }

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

    internal ArrayMesh Shape(GameEntry entry, int[] parts) => Shape(null, entry, parts);

    internal ArrayMesh Shape(PcmReader? pcm, GameEntry entry, int[]? parts)
    {
        string key = parts == null ? entry.Path : $"{entry.Path}#{string.Join(',', parts.Order())}";
        if (_meshes.TryGetValue(key, out var weak) && weak.TryGetTarget(out var known) && GodotObject.IsInstanceValid(known)) return known;
        var mesh = (pcm ?? new PcmReader(entry, this, shown: parts)).ReadMesh();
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
        skeleton.AddChild(new FigureLight());
        if (chains) SymbioteChain.Attach(skeleton, 31, entry, this);
        return skeleton;
    }

    public Node3D Build(GameEntry entry, out Aabb bounds, out AnimationLibrary? library, bool animate = true, bool shared = false, string? extraClips = null, int[]? parts = null, AnimationLibrary? prepared = null, PcmReader? source = null)
    {
        library = null;
        var pcm = new PcmReader(entry, this, shown: parts, source: source);
        var mesh = Shape(pcm, entry, parts);
        bounds = mesh.GetAabb();
        var model = new MeshInstance3D { Name = "Geometry", Mesh = mesh };
        FilmReel.Attach(model, pcm.BindPoses.Length == 0);
        if (pcm.BindPoses.Length == 0) return model;
        var skeleton = CharacterRig.Create(this, entry, pcm.BindPoses, out var logical, out bool hasChains);
        skeleton.AddChild(model);
        model.Skeleton = new NodePath("..");
        model.Skin = skeleton.CreateSkinFromRestTransforms();
        skeleton.AddChild(new FigureLight());
        if (animate || hasChains)
        {
            try { library = prepared ?? _animations.Load(entry, skeleton, logical, pcm.BindPoses, shared, extraClips); }
            catch (Exception e) { GD.PushWarning($"Animations for {entry.Path}: {e.Message}"); }
        }
        if (library != null && library.HasMeta(SymbioteChain.MaskKey))
            SymbioteChain.Attach(skeleton, library.GetMeta(SymbioteChain.MaskKey).AsInt32(), entry, this);
        return skeleton;
    }
}
