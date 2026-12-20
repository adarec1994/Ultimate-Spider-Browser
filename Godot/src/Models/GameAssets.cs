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
        if (_mount.TryGet(source.Path[..source.Path.LastIndexOf('/')], out var pack))
            foreach (var candidate in pack.Children)
                if (candidate.Hash == hash && candidate.Type == type)
                    return candidate;
        return _resources.GetValueOrDefault((type, hash));
    }

    internal static uint Hash(string key)
    {
        uint hash = 0;
        foreach (char c in key)
            hash = unchecked(hash * 33 + (uint)(c is >= 'A' and <= 'Z' ? c + 32 : c));
        return hash;
    }

    internal Texture2D?[]? TimeOfDayTextures(GameEntry model, string name)
    {
        string key = Path.GetFileNameWithoutExtension(name.Replace('\\', '/'));
        if (Find(model, 8, Hash(key)) is not { } list) return null;
        var frames = Encoding.ASCII.GetString(list.ReadPrefix(4096))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (frames.Length < 4) return null;
        return Array.ConvertAll(frames, frame => ResolveTexture(model, frame));
    }

    public Texture2D? ResolveTexture(GameEntry model, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        string key = Path.GetFileNameWithoutExtension(name.Replace('\\', '/'));
        if (Find(model, 8, Hash(key)) is { } ifl)
        {
            var frames = Encoding.ASCII.GetString(ifl.ReadPrefix(4096))
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            int slot = _city && key.Contains("_tod", StringComparison.OrdinalIgnoreCase) ? Materials.SkyIndex : 0;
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
        if (_city && image.HasMipmaps())
        {
            image.Resize(1, 1, Image.Interpolation.Trilinear);
            texture.SetMeta("_average", image.GetPixel(0, 0));
        }
        texture.ResourceName = entry.Name;
        _textures[entry.Path] = new(texture);
        return texture;
    }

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

    public Node3D Build(GameEntry entry, out Aabb bounds, out AnimationLibrary? library, bool animate = true, bool shared = false)
    {
        library = null;
        var pcm = new PcmReader(entry, this);
        if (!_meshes.TryGetValue(entry.Path, out var weak) || !weak.TryGetTarget(out var mesh) ||
            !GodotObject.IsInstanceValid(mesh))
        {
            mesh = pcm.ReadMesh();
            _meshes[entry.Path] = new(mesh);
        }
        bounds = mesh.GetAabb();
        var model = new MeshInstance3D { Name = "Geometry", Mesh = mesh };
        if (pcm.BindPoses.Length == 0) return model;
        var skeleton = CharacterRig.Create(this, entry, pcm.BindPoses, out var logical, out bool hasChains);
        skeleton.AddChild(model);
        model.Skeleton = new NodePath("..");
        model.Skin = skeleton.CreateSkinFromRestTransforms();
        if (animate || hasChains)
        {
            try { library = _animations.Load(entry, skeleton, logical, pcm.BindPoses, shared); }
            catch (Exception e) { GD.PushWarning($"Animations for {entry.Path}: {e.Message}"); }
        }
        if (library != null && library.HasMeta(SymbioteChain.MaskKey))
            SymbioteChain.Attach(skeleton, library, entry.Name, Materials);
        return skeleton;
    }
}
