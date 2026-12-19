using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace SpiderBrowser.Models;

// The authored scene owns the camera and layer controls only. Children made
// here have no scene owner and are rebuilt from the live mount on each load.
[Tool]
public partial class CityWorld : Node3D
{
    public enum SkyType { Day, Sunset, Night, Rainy }
    public enum LodMode { Automatic, FullDetail, Distant }
    private SkyType _sky;
    private LodMode _detail;
    private int _version;
    private bool _collision = true;
    private float _scale = 4f;

    [Export(PropertyHint.Range, "1,8,0.25")]
    public float DetailScale
    {
        get => _scale;
        set
        {
            float scale = Mathf.Clamp(value, 1f, 8f);
            if (_scale != scale) { _scale = scale; Reload(); }
        }
    }
    private float PropRange => 400f * Mathf.Sqrt(DetailScale);

    public float WaterLevel { get; private set; } = -3f;

    [Export] public bool BuildCollision
    {
        get => _collision;
        set { if (_collision != value) { _collision = value; Reload(); } }
    }
    [Export] public SkyType Sky { get => _sky; set { if (_sky != value) { _sky = value; Reload(); } } }
    [Export] public LodMode Detail { get => _detail; set { if (_detail != value) { _detail = value; Reload(); } } }
    [Export(PropertyHint.Range, "0,2,1")] public int DistrictVersion
    {
        get => _version;
        set { if (_version != value) { _version = value; Reload(); } }
    }

    public bool Loaded { get; private set; }
    private IEnumerator<int>? _steps;
    private readonly List<Node3D> _layers = [];
    private GameAssets? _runtime;
    private Texture2D[] _waves = [];
    private ShaderMaterial? _sea;
    private double _clock;
    private int _frame;
    private bool _restart;
    private int _meshes, _surfaces;
    private Node3D? _physics;
    private Material _street = null!;
    private ShaderMaterial _upper = null!;
    private Label? _loading;

    private void Status(string stage)
    {
        GD.Print($"[NYC] {stage}");
        if (Engine.IsEditorHint()) return;
        if (!IsInstanceValid(_loading))
        {
            _loading = new Label { Position = new Vector2(24, 20) };
            _loading.AddThemeConstantOverride("outline_size", 5);
            AddChild(_loading);
        }
        _loading!.Text = stage;
    }

    public override void _EnterTree()
    {
        if (Engine.IsEditorHint()) GameModel.Changed += Reload;
        else
        {
            // F6 runs in a separate process, without the editor plugin.
            var args = OS.GetCmdlineUserArgs();
            int option = Array.IndexOf(args, "--usm-dir");
            using var cfg = new ConfigFile();
            cfg.Load("res://.godot/editor/project_metadata.cfg");
            string path = option >= 0 && option+1 < args.Length ? args[option+1]
                : cfg.GetValue("usm_mount", "game_directory", "").AsString();
            if (path.Length == 0) GD.PushWarning("[NYC] Select the game in the editor or pass -- --usm-dir <path>.");
            else
            {
                try { _runtime = new GameAssets(GameMount.Scan(path)); }
                catch (Exception e) { GD.PushError($"[NYC] {e.Message}"); }
            }
        }
        Reload();
    }

    public override void _ExitTree()
    {
        GameModel.Changed -= Reload;
        _steps?.Dispose();
        _steps = null;
        _runtime = null;
    }

    private void Reload()
    {
        Loaded = false;
        _restart = true;
    }

    private Node3D Layer(string name)
    {
        var layer = new Node3D { Name = "Mounted", Visible = false };
        GetNode<Node3D>(name).AddChild(layer, true);
        _layers.Add(layer);
        return layer;
    }

    public override void _Process(double delta)
    {
        try
        {
            if (_restart)
            {
                _restart = false;
                _steps?.Dispose();
                _steps = null;
                foreach (var layer in _layers)
                {
                    if (!IsInstanceValid(layer)) continue;
                    layer.Free();
                }
                _layers.Clear();
                _sea = null;
                _waves = [];
                _meshes = _surfaces = 0;
                var assets = _runtime ?? GameModel.Assets;
                if (assets != null) _steps = LoadCity(assets).GetEnumerator();
                else Status("Choose the Ultimate Spider-Man folder in the FileSystem dock to load NYC.");
            }
            if (_steps != null)
            {
                long start = Stopwatch.GetTimestamp();
                do
                {
                    if (!_steps.MoveNext())
                    {
                        _steps.Dispose();
                        _steps = null;
                        foreach (var layer in _layers) layer.Visible = true;
                        if (IsInstanceValid(_loading)) _loading!.QueueFree();
                        _loading = null;
                        Loaded = true;
                        break;
                    }
                } while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < (Engine.IsEditorHint() ? 48 : 25));
            }
            if (_sea != null && _waves.Length > 0)
            {
                _clock += delta;
                // 76C871 and 77CFED round elapsed seconds at 30 fps.
                int frame = (int)(Math.Round(_clock * 30) % _waves.Length);
                if (frame != _frame) _sea.SetShaderParameter("diffuse", _waves[frame]);
                _frame = frame;
            }
        }
        catch (Exception e)
        {
            _steps?.Dispose();
            _steps = null;
            Status("NYC could not finish loading. See Output for details.");
            GD.PushError($"[NYC] {e}");
        }
    }

    private IEnumerable<int> LoadCity(GameAssets assets)
    {
        var sw = Stopwatch.StartNew();
        assets = assets.ForCity(Sky);
        assets.Materials.DetailScale = DetailScale;
        assets.Materials.LoadLights(assets);
        _street = assets.Materials.Create("streets", "streets", "smsimple", null, null, true);
        _upper = (ShaderMaterial)_street.Duplicate();
        _upper.SetShaderParameter("layer", 1);
        Status("Indexing NYC packs…");
        var world = new WorldIndex();
        foreach (int i in world.Scan(assets, DistrictVersion)) yield return i;
        int detail = (int)Detail;
        string sky = "SKY_" + Sky.ToString().ToUpperInvariant();
        AddGeometry(Layer("Skybox"), world.Shared[sky], sky, 0);
        var sea = Layer("Water");
        AddGeometry(sea, world.Shared["OCEANMESH"], "Ocean", 0);
        _sea = sea.GetChild<MeshInstance3D>(0).Mesh.SurfaceGetMaterial(0) as ShaderMaterial;
        if (_sea != null && _sea.HasMeta("water_level"))
            WaterLevel = _sea.GetMeta("water_level").AsSingle();
        sea.Position = Vector3.Up * WaterLevel;
        _frame = -1;
        var ocean = world.Shared["OCEANMESH"].Entry;
        if (assets.Find(ocean, 8, GameAssets.Hash(_sea?.GetMeta("frames", "ocean_frames").AsString() ?? "ocean_frames")) is { } sequence)
        {
            var frames = System.Text.Encoding.ASCII.GetString(sequence.ReadPrefix(8192));
            _waves = frames.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => assets.ResolveTexture(ocean, s)).OfType<Texture2D>().ToArray();
        }
        var lod = CityLod.Build(Layer("DistantBuildings"), world, assets, detail);
        GD.Print($"[NYC] {sky}, {_waves.Length} ocean frames, {lod.Boxes} boxes, {lod.Landmarks} landmarks");
        if (!Engine.IsEditorHint())
            foreach (var layer in _layers) layer.Visible = true;
        Status("Loading streets, buildings and interiors…");
        yield return 0;

        _physics = BuildCollision ? Layer("Collision") : null;
        var city = Layer("Districts");
        var inside = Layer("Interiors");
        foreach (var (district, pcm) in world.Regions)
        {
            AddGeometry(city, pcm, district, -1);
            yield return 0;
        }
        foreach (var (district, pcm) in world.Interiors)
        {
            AddGeometry(inside, pcm, district, 0);
            yield return 0;
        }

        Status("Placing city objects…");
        world.Resolve();
        Node3D[] roots = [Layer("Entities"), Layer("Conglomerates"), Layer("Props")];
        int levels = 0;
        foreach (var ((pcm, part, kind), poses) in world.Props)
        {
            var lods = pcm.Levels(part).ToArray();
            levels += lods.Length-1;
            for (int i=0; i<lods.Length; ++i)
            {
                float begin = lods[i].Begin * DetailScale;
                float end = i+1 < lods.Length ? lods[i+1].Begin * DetailScale : PropRange;
                if (begin >= PropRange) break;
                var batch = new WorldBatch(detail);
                pcm.Emit(batch, lods[i].Part, 3, new Vector2(begin, Mathf.Min(end, PropRange)));
                string model = System.IO.Path.GetFileNameWithoutExtension(pcm.Entry.Name);
                foreach (var mesh in batch.Finish(model))
                {
                    Count(mesh);
                    AddInstances(roots[kind], mesh, model, poses, begin, end);
                }
                if (Detail == LodMode.FullDetail) break;
            }
            yield return 0;
        }
        if (_physics != null) Status("Building collision shapes…");
        int tokens = AddTokens(Layer("Tokens"), assets, world);
        int colliders = _physics == null ? 0 : AddPropCollision(_physics, assets, world);
        GD.Print($"[NYC] {tokens} tokens, {colliders} prop collision meshes.");
        var c = world.Counts;
        GD.Print($"[NYC] Ready in {sw.Elapsed.TotalSeconds:F1}s. {world.Regions.Count} districts, {world.Interiors.Count} interiors, " +
            $"{c[0]} entities, {c[1]} members, {c[2]} props, {levels} prop LODs, {_meshes} batches, {_surfaces} surfaces.");
    }

    private void AddInstances(Node3D root, ArrayMesh mesh, string model, List<Transform3D> poses,
        float begin = 0, float end = 140)
    {
        // Avoid a city-sized MultiMesh bounding box for common street props.
        // Cull each spatial batch before the per-instance shader selects its LOD.
        // Preserve the original 400-unit coverage for small objects. Reserve
        // the extended range for large props that still occupy screen space.
        float size = mesh.GetAabb().Size.Length();
        float range = Mathf.Lerp(400f, PropRange, Mathf.SmoothStep(10f, 42f, size));
        if (begin >= range) return;
        foreach (var group in poses.GroupBy(p => new Vector2I(Mathf.FloorToInt(p.Origin.X/260),
            Mathf.FloorToInt(p.Origin.Z/260))))
        {
            var locations = group.ToArray();
            GeometryInstance3D node;
            if (locations.Length == 1)
                node = new MeshInstance3D { Mesh = mesh, Transform = locations[0] };
            else
            {
                var instances = new MultiMesh
                {
                    Mesh = mesh, TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    InstanceCount = locations.Length
                };
                for (int i=0; i<locations.Length; ++i) instances.SetInstanceTransform(i, locations[i]);
                node = new MultiMeshInstance3D { Multimesh = instances };
            }
            node.Name = model;
            if (Detail != LodMode.FullDetail)
            {
                float radius = node.GetAabb().Size.Length() * 0.5f;
                node.VisibilityRangeBegin = Mathf.Max(0, begin - radius);
                node.VisibilityRangeEnd = Mathf.Min(end, range) + radius;
            }
            root.AddChild(node);
        }
    }

    private void Count(ArrayMesh mesh) { ++_meshes; _surfaces += mesh.GetSurfaceCount(); }

    private void AddGeometry(Node3D root, PcmReader pcm, string name, int layer)
    {
        var batch = new WorldBatch((int)Detail);
        foreach (int part in pcm.WorldParts) pcm.Emit(batch, part, layer);
        // Waterfalls, ponds and moving signs retain the original material
        // even when the surrounding streets switch to a cheaper surface.
        var meshes = layer == -1
            ? batch.Finish(name, false).Concat(batch.Finish(name, true)).ToArray()
            : batch.Finish(name).ToArray();
        bool streets = layer == -1 && Detail != LodMode.FullDetail && meshes.Length > 0;
        var bounds = meshes.Length == 0 ? new Aabb() : meshes[0].GetAabb();
        foreach (var mesh in meshes) bounds = bounds.Merge(mesh.GetAabb());
        float distance = Mathf.Max(330f, 147f * DetailScale + 120f) + bounds.Size.Length() * 0.5f;
        if (streets && batch.Distant(_street) is { } far)
        {
            root.AddChild(new MeshInstance3D
            {
                Name = name + "_Streets", Mesh = far, CustomAabb = bounds,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeBegin = distance
            });
        }
        else streets = false;
        // At high altitude Godot can cull a district in 3D while the game's
        // horizontal LOD still expects the nearby upper floors.
        if (streets && Detail == LodMode.Automatic && batch.Distant(_upper, true) is { } upper)
        {
            root.AddChild(new MeshInstance3D
            {
                Name = name + "_Towers", Mesh = upper, CustomAabb = bounds,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeBegin = distance
            });
        }
        if (layer == -1 && batch.Shadows() is { } shadows)
        {
            root.AddChild(new MeshInstance3D
            {
                Name = name + "_Shadows", Mesh = shadows,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
            });
        }
        foreach (var mesh in meshes)
        {
            Count(mesh);
            var node = new MeshInstance3D { Name = name, Mesh = mesh };
            if (layer == -1) node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            if (_physics != null && (layer == -1 || root.GetParent().Name == "Interiors"))
            {
                var body = new StaticBody3D { Name = name };
                // A district includes single-sided streets, rooftops and wall panels.
                // Keep collision independent of the current visual LOD.
                var shape = mesh.CreateTrimeshShape();
                shape.BackfaceCollision = true;
                body.AddChild(new CollisionShape3D { Shape = shape });
                _physics.AddChild(body);
            }
            if (streets && !mesh.HasMeta("scrolling"))
            {
                node.CustomAabb = bounds;
                node.VisibilityRangeEnd = distance;
            }
            if (root.GetParent().Name == "Interiors" && Detail != LodMode.FullDetail)
                node.VisibilityRangeEnd = 300f * Mathf.Sqrt(DetailScale) + bounds.Size.Length()*0.5f;
            if (name.StartsWith("SKY_") || name == "Ocean")
            {
                node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                node.IgnoreOcclusionCulling = true;
                node.ExtraCullMargin = 6000;
            }
            root.AddChild(node, true);
        }
    }
}
