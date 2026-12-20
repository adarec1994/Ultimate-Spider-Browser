using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace SpiderBrowser.Models;

[Tool]
public partial class CityWorld : Node3D
{
    public enum SkyType { Day, Sunset, Night, Rainy }
    public enum LodMode { Automatic, FullDetail, Distant }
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

    internal static readonly Vector4 CoastMap = new(1600, -1900, -3500, 4400);
    public float WaterLevel { get; private set; } = -3f;
    private Image? _coast;

    public bool HasOceanAt(Vector3 position)
    {
        if (_coast == null || !GetNode<Node3D>("Water").IsVisibleInTree()) return false;
        float u = (position.X - CoastMap.X) / CoastMap.Z;
        float v = (-position.Z - CoastMap.Y) / CoastMap.W;
        if (u < 0 || v < 0 || u > 1 || v > 1) return false;

        int width = _coast.GetWidth(), height = _coast.GetHeight();
        float x = Mathf.Clamp(u * width - 0.5f, 0f, width - 1f);
        float y = Mathf.Clamp(v * height - 0.5f, 0f, height - 1f);
        for (int j = (int)y; j <= Mathf.CeilToInt(y); ++j)
            for (int i = (int)x; i <= Mathf.CeilToInt(x); ++i)
                if (_coast.GetPixel(i, j).A > 0) return true;
        return false;
    }

    [Export] public bool BuildCollision
    {
        get => _collision;
        set { if (_collision != value) { _collision = value; Reload(); } }
    }
    [Export] public SkyType Sky { get; set; }
    [Export] public RainMode Rain { get; set; }
    [Export] public LodMode Detail { get => _detail; set { if (_detail != value) { _detail = value; Reload(); } } }
    [Export(PropertyHint.Range, "0,2,1")] public int DistrictVersion
    {
        get => _version;
        set { if (_version != value) { _version = value; Reload(); } }
    }

    public bool Loaded { get; private set; }
    public float LoadProgress { get; private set; }
    public string LoadError { get; private set; } = "";
    private IEnumerator<float>? _steps;
    private readonly List<Node3D> _layers = [];
    private GameAssets? _runtime;
    private Texture2D[] _waves = [];
    private ShaderMaterial? _sea;
    private double _clock;
    private int _frame;
    private bool _restart;
    private int _meshes, _surfaces;
    private Node3D? _physics;
    private ShaderMaterial _street = null!;
    private ShaderMaterial _upper = null!;
    internal void UseMount(GameMount mount) => _runtime = new GameAssets(mount);

    private static void Status(string stage) => GD.Print($"[NYC] {stage}");

    private void FailLoading(string message)
    {
        LoadError = message;
        Status(message);
        if (Engine.IsEditorHint() || _runtime != null) return;
        var label = new Label { Position = new Vector2(24, 20), Text = message };
        label.AddThemeConstantOverride("outline_size", 5);
        AddChild(label);
    }

    public override void _EnterTree()
    {
        if (Engine.IsEditorHint()) GameModel.Changed += Reload;
        else if (_runtime == null)
        {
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

    public override void _Ready()
    {
        if (!Engine.IsEditorHint() && GetTree().CurrentScene == this && _runtime != null)
            Frontend.MainMenu.AttachToCity(this, _runtime.Mount);
    }

    public override void _ExitTree()
    {
        GameModel.Changed -= Reload;
        _steps?.Dispose();
        _steps = null;
        _coast?.Dispose();
        _coast = null;
        _rain = null;
        _runtime = null;
        _cityAssets = null;
        _damage = null;
        _ocean = null;
    }

    internal void NewCity()
    {
        FreshTokens = true;
        Reload();
    }

    private void Reload()
    {
        Loaded = false;
        LoadProgress = 0;
        LoadError = "";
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
                if (_hero != null)
                {
                    SetPlayerMode(false);
                    _hero.QueueFree();
                    _hero = null;
                }
                foreach (var layer in _layers)
                {
                    if (!IsInstanceValid(layer)) continue;
                    layer.Free();
                }
                _layers.Clear();
                Tokens = null;
                _damage = null;
                _coast?.Dispose();
                _coast = null;
                _audioStarted = false;
                _rain = null;
                _sea = null;
                _cityAssets = null;
                _ocean = null;
                _textureFrame = -1;
                _waves = [];
                _meshes = _surfaces = 0;
                var assets = _runtime ?? GameModel.Assets;
                if (assets != null) _steps = LoadCity(assets).GetEnumerator();
                else FailLoading("Choose the Ultimate Spider-Man folder in the FileSystem dock to load NYC.");
                if (!Engine.IsEditorHint()) return;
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
                        LoadProgress = 1;
                        Loaded = true;
                        break;
                    }
                    LoadProgress = _steps.Current;
                } while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < (Engine.IsEditorHint() ? 48 : 25));
            }
            _clock += delta;
            UpdateWeather(delta);
            if (_sea != null && _waves.Length > 0)
            {
                int frame = (int)(Math.Round(_clock * 30) % _waves.Length);
                if (frame != _frame) _sea.SetShaderParameter("diffuse", _waves[frame]);
                _frame = frame;
            }
        }
        catch (Exception e)
        {
            _steps?.Dispose();
            _steps = null;
            FailLoading("NYC could not finish loading. See Output for details.");
            GD.PushError($"[NYC] {e}");
        }
    }

    private IEnumerable<float> LoadCity(GameAssets assets)
    {
        var sw = Stopwatch.StartNew();
        assets = assets.ForCity(Sky);
        _cityAssets = assets;
        assets.Materials.DetailScale = DetailScale;
        assets.Materials.LoadLights(assets);
        _street = assets.Materials.Create("streets", "streets", "smsimple", null, null, true);
        _upper = (ShaderMaterial)_street.Duplicate();
        _upper.SetShaderParameter("layer", 1);
        Status("Indexing NYC packs…");
        var world = new WorldIndex();
        foreach (float fraction in world.Scan(assets, DistrictVersion)) yield return 0.15f * fraction;
        int detail = (int)Detail;
        string sky = "SKY_" + assets.Materials.Sky.ToString().ToUpperInvariant();
        BuildSkies(world, assets);
        var sea = Layer("Water");
        _ocean = world.Shared["OCEANMESH"];
        AddGeometry(sea, _ocean, "Ocean", 0);
        _sea = sea.GetChild<MeshInstance3D>(0).Mesh.SurfaceGetMaterial(0) as ShaderMaterial;
        if (_sea != null && _sea.HasMeta("water_level"))
            WaterLevel = _sea.GetMeta("water_level").AsSingle();
        if (_sea != null && _sea.GetShaderParameter("coast").AsGodotObject() is Texture2D mask)
            _coast = mask.GetImage();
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
        Status("Loading streets, buildings and interiors…");
        yield return 0.20f;
        int finished = 0, geometry = world.Regions.Count + world.Interiors.Count;

        _physics = BuildCollision ? Layer("Collision") : null;
        var city = Layer("Districts");
        var inside = Layer("Interiors");
        foreach (var (district, pcm) in world.Regions)
        {
            AddGeometry(city, pcm, district, -1);
            yield return 0.20f + 0.60f * ++finished / geometry;
        }
        foreach (var (district, pcm) in world.Interiors)
        {
            AddGeometry(inside, pcm, district, 0);
            yield return 0.20f + 0.60f * ++finished / geometry;
        }

        Status("Placing city objects…");
        world.Resolve();
        if (_physics != null && PlayAsSpiderMan && !Engine.IsEditorHint())
        {
            var effects = new Node3D { Name = "Destruction" };
            AddChild(effects);
            _layers.Add(effects);
            _damage = new PropDamage(effects, assets, world, () => _effectsGain);
        }
        Node3D[] roots = [Layer("Entities"), Layer("Conglomerates"), Layer("Props")];
        int levels = 0, hidden = 0, authored = 0, generated = 0;
        var collisionShapes = new Dictionary<GameEntry, ConcavePolygonShape3D?>();
        finished = 0;
        foreach (var ((pcm, part, kind, visible), poses) in world.Props)
        {
            ++finished;
            string model = System.IO.Path.GetFileNameWithoutExtension(pcm.Entry.Name);
            var collision = _physics == null ? null : PropCollision(assets, pcm, part, collisionShapes);
            if (_physics != null && collision != null)
                authored += PlaceCollision(_physics, collision, poses, visible ? model : null);
            if (!visible)
            {
                hidden += poses.Count;
                continue;
            }
            var lods = pcm.Levels(part).ToArray();
            levels += lods.Length-1;
            for (int i=0; i<lods.Length; ++i)
            {
                float begin = lods[i].Begin * DetailScale;
                float end = i+1 < lods.Length ? lods[i+1].Begin * DetailScale : PropRange;
                if (begin >= PropRange) break;
                var batch = new WorldBatch(detail);
                pcm.Emit(batch, lods[i].Part, 3, new Vector2(begin, Mathf.Min(end, PropRange)));
                if (_physics != null && collision == null && i == 0)
                {
                    collision = batch.PropShape(model);
                    if (collision != null)
                        generated += PlaceCollision(_physics, collision, poses, model);
                }
                foreach (var mesh in batch.Finish(model))
                {
                    Count(mesh);
                    AddInstances(roots[kind], mesh, model, poses, begin, end);
                    if (_physics != null && i == 0)
                        _damage?.AddHitShapes(_physics, model, mesh, poses, collision);
                }
                if (Detail == LodMode.FullDetail) break;
            }
            yield return 0.80f + 0.15f * finished / world.Props.Count;
        }
        yield return 0.95f;
        int tokens = AddTokens(Layer("Tokens"), assets, world);
        GD.Print($"[NYC] {tokens} tokens, {authored} COLL and {generated} mesh colliders, {hidden} hidden placements, {_damage?.Count ?? 0} damageable props.");
        yield return 0.97f;
        BuildPlayer();
        BuildCityAudio(assets.Mount);
        yield return 0.99f;
        assets.Materials.FinishCity(_street, _upper);
        var c = world.Counts;
        GD.Print($"[NYC] Ready in {sw.Elapsed.TotalSeconds:F1}s. {world.Regions.Count} districts, {world.Interiors.Count} interiors, " +
            $"{c[0]} entities, {c[1]} members, {c[2]} props, {levels} prop LODs, {_meshes} batches, {_surfaces} surfaces.");
    }

    private void AddInstances(Node3D root, ArrayMesh mesh, string model, List<Transform3D> poses,
        float begin = 0, float end = 140)
    {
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
            _damage?.Register(model, node, mesh, locations, begin <= 0);
        }
    }

    private void Count(ArrayMesh mesh) { ++_meshes; _surfaces += mesh.GetSurfaceCount(); }

    private void AddGeometry(Node3D root, PcmReader pcm, string name, int layer)
    {
        var batch = new WorldBatch((int)Detail);
        foreach (int part in pcm.WorldParts) pcm.Emit(batch, part, layer);
        if (layer == -1) batch.ResolveGrass();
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
                var shape = mesh.CreateTrimeshShape();
                shape.BackfaceCollision = true;
                body.SetMeta("usm_surface_mesh", mesh);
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
