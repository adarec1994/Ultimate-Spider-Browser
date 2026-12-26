using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SpiderBrowser.Traffic;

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
    private const float SmallRange = 800f;
    private float PropRange => SmallRange * Mathf.Sqrt(DetailScale);
    private float ShadowRange => GetNodeOrNull<DirectionalLight3D>("Sun")?.DirectionalShadowMaxDistance ?? 145f;
    internal const float TokenRange = 280f;
    private const float Everywhere = 100000f;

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

    private readonly List<Aabb> _rooms = [];
    public bool Encloses(Vector3 position) => _rooms.Exists(r => r.HasPoint(position));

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
    internal BoxWorld? Boxes { get; private set; }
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
            string path = GameFolder.Find();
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
        ForgetSky();
        _rain = null;
        _runtime = null;
        _cityAssets = null;
        _damage = null;
        Life = null;
        Story = null;
        _ocean = null;
        ForgetLooks();
        ForgetOcclusion();
        GC.Collect();
        GC.WaitForPendingFinalizers();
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
                _rooms.Clear();
                _shut.Clear();
                _views.Clear();
                Tokens = null;
                Boxes = null;
                _damage = null;
                Life = null;
                Story = null;
                ForgetLooks();
                ForgetOcclusion();
                _coast?.Dispose();
                _coast = null;
                _audioStarted = false;
                ForgetSky();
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
            _cityAssets?.Materials.Atlas.Refresh();
            _clock += delta;
            UpdateWeather(delta);
            if (_sea != null && _waves.Length > 0)
            {
                int frame = (int)(Math.Round(_clock * 30) % _waves.Length);
                if (frame != _frame)
                {
                    _sea.SetShaderParameter("diffuse", _waves[frame]);
                    _oldWater?.SetShaderParameter("diffuse", _waves[frame]);
                }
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
        foreach (float fraction in world.Scan(assets, DistrictVersion, TellsStory)) yield return 0.15f * fraction;
        int detail = (int)Detail;
        string sky = "SKY_" + assets.Materials.Sky.ToString().ToUpperInvariant();
        BuildSkies(world, assets);
        var sea = Layer("Water");
        _ocean = world.Shared["OCEANMESH"];
        AddGeometry(sea, _ocean, "Ocean", 0);
        _sea = sea.GetChild<MeshInstance3D>(0).Mesh.SurfaceGetMaterial(0) as ShaderMaterial;
        ReflectSea();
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
        var distance = Layer("DistantBuildings");
        var lod = CityLod.Build(distance, world, assets, detail);
        GD.Print($"[NYC] {sky}, {_waves.Length} ocean frames, {lod.Boxes} boxes, {lod.Landmarks} landmarks");
        Status("Loading streets, buildings and interiors…");
        yield return 0.20f;
        int finished = 0, geometry = world.Regions.Count + world.Interiors.Count;

        _neighborhoods ??= Neighborhoods.Load(assets);
        _physics = BuildCollision ? Layer("Collision") : null;
        var scenes = world.Scenes.Select(s => s.ReadBytes(32 * 1024 * 1024)).ToArray();
        if (_physics != null)
        {
            Boxes = new BoxWorld { Name = "Boxes" };
            foreach (var (district, scene) in world.SceneOwners.Zip(scenes)) Boxes.Add(district, scene, world.LookOf(district) != null);
            _physics.AddChild(Boxes);
        }
        var city = Layer("Districts");
        var inside = Layer("Interiors");
        var patches = new CityPatches();
        foreach (var (district, pcm) in world.Regions)
        {
            var look = world.LookOf(district);
            string stem = look?.District ?? district;
            if (Boxes?.Has(district) == true && patches.Floors(stem) is { Length: > 0 } floors)
            {
                var ground = new StaticBody3D { Name = district + "_Patches", CollisionLayer = BoxWorld.Solid | BoxWorld.Camera };
                ground.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = floors, BackfaceCollision = true } });
                Under(_physics!, look).AddChild(ground);
            }
            AddGeometry(city, pcm, district, -1, batch => patches.Append(batch, stem, pcm, world), look);
            pcm.Forget();
            yield return 0.20f + 0.60f * ++finished / geometry;
        }
        foreach (var (district, pcm) in world.Interiors)
        {
            AddGeometry(inside, pcm, district, 0, look: world.LookOf(district));
            pcm.Forget();
            yield return 0.20f + 0.60f * ++finished / geometry;
        }

        Status("Placing city objects…");
        world.Resolve();
        if (_physics != null && PlayAsSpiderMan && !Engine.IsEditorHint())
        {
            var effects = new Node3D { Name = "Destruction" };
            AddChild(effects);
            _layers.Add(effects);
            _damage = new PropDamage(effects, assets, world, () => _effectsGain) { Littered = (pieces, model) => Story?.Litter(pieces, model) };
            _damage.Adopt(Boxes!, world.LookOf, look => Under(_physics, look));
        }
        byte[][] first = [.. scenes.Zip(world.FirstLooks).Where(s => s.Second).Select(s => s.First)];
        var lamps = new SignalLamps(assets, first);
        Node3D[] roots = [Layer("Entities"), Layer("Conglomerates"), Layer("Props")];
        var things = new Node3D { Name = "Things" };
        inside.AddChild(things);
        int levels = 0, hidden = 0, authored = 0, generated = 0;
        var collisionShapes = new Dictionary<GameEntry, ConcavePolygonShape3D?>();
        finished = 0;
        KeepNames(world, roots);
        KnowWater(world, assets);
        foreach (var ((pcm, part, kind, visible, mount, look, reach, room), poses) in world.Props)
        {
            ++finished;
            string model = System.IO.Path.GetFileNameWithoutExtension(pcm.Entry.Name);
            var collision = _physics == null ? null : PropCollision(assets, pcm, part, mount, collisionShapes);
            var solid = _physics == null ? null : Under(_physics, look);
            if (solid != null && collision != null)
                authored += PlaceCollision(solid, collision, poses, visible ? model : null, world.CameraLayer(pcm.MeshHash(part)), look, (pcm, part));
            if (!visible)
            {
                hidden += poses.Count;
                continue;
            }
            var lods = pcm.Levels(part).ToArray();
            levels += lods.Length-1;
            Node3D home = Under(room ? things : roots[kind], look), together = Under(room ? things : roots[2], look);
            float limit = Mathf.Min(PropRange, ReachOf(reach));
            for (int i=0; i<lods.Length; ++i)
            {
                float begin = lods[i].Begin * DetailScale;
                float end = Mathf.Min(limit, i+1 < lods.Length ? lods[i+1].Begin * DetailScale : limit);
                if (begin >= limit && i > 0) break;
                var batch = new WorldBatch(detail);
                pcm.Emit(batch, lods[i].Part, 3, new Vector2(begin, Mathf.Min(end, PropRange)), mount);
                bool paves = batch.Paves;
                if (paves)
                {
                    (end, batch) = (Everywhere, new WorldBatch(detail));
                    pcm.Emit(batch, lods[i].Part, 3, new Vector2(begin, end), mount);
                }
                if (solid != null && collision == null && i == 0)
                {
                    collision = batch.PropShape(model);
                    if (collision != null)
                    {
                        var floor = paves ? batch.Extent() : default;
                        generated += PlaceCollision(solid, collision, poses.Where(p => Boxes?.Covers(p.Origin) != true || Boxes.Lacks(_neighborhoods?.NameAt(GameSpace.ToGodot(p.Origin))) || paves && !Boxes.Carries(p, floor)).ToList(), model, 0, look);
                    }
                }
                foreach (var mesh in batch.Finish(model, merge: true))
                {
                    Count(mesh);
                    if (SignalLamps.IsBulb(model, mesh))
                        foreach (var (bulb, places) in lamps.Split(pcm.Entry, mesh, poses))
                            AddInstances(home, bulb, model, places, begin, end, look);
                    else AddProps(home, together, batch, mesh, model, poses, begin, end, look, (pcm, part));
                    if (solid != null && i == 0)
                        _damage?.AddHitShapes(solid, model, mesh, poses, collision, look);
                }
                if (Detail == LodMode.FullDetail) break;
            }
            yield return 0.80f + 0.15f * finished / world.Props.Count;
        }
        BakeProps();
        foreach (var pcm in world.Props.Keys.Select(k => k.Pcm).Distinct()) pcm.Forget();
        yield return 0.95f;
        int tokens = AddTokens(Layer("Tokens"), assets, world);
        GD.Print($"[NYC] {tokens} tokens, {Boxes?.Count ?? 0} boxes, {authored} COLL and {generated} mesh colliders, {hidden} hidden placements, {_damage?.Count ?? 0} damageable props.");
        yield return 0.97f;
        BuildPlayer();
        BuildCityAudio(assets.Mount);
        if (!Engine.IsEditorHint())
        {
            var shore = Waterfront.Create(this, assets, world);
            AddChild(shore);
            _layers.Add(shore);
        }
        foreach (var root in (Node3D[])[city, sea, distance, .. roots]) Outdoors(root);
        BuildOcclusion([city, inside, .. roots]);
        BuildLife(assets, world, first, lamps);
        BuildStory(assets);
        yield return 0.99f;
        assets.Materials.FinishCity(_street, _upper);
        GC.Collect();
        GD.Print($"[NYC] {assets.Materials.Atlas.Pictures} pictures in {assets.Materials.Atlas.Sheets} arrays, {assets.Materials.Atlas.Materials} shared materials.");
        GD.Print($"[NYC] {_bakedThings} things in {_bakedMeshes} meshes of {_bakedPoints / 1e6:F1} million points, {_single} surfaces of their own.");
        var c = world.Counts;
        GD.Print($"[NYC] Ready in {sw.Elapsed.TotalSeconds:F1}s. {world.Regions.Count} districts, {world.Interiors.Count} interiors, " +
            $"{c[0]} entities, {c[1]} members, {c[2]} props, {levels} prop LODs, {_meshes} batches, {_surfaces} surfaces.");
    }

    private void AddInstances(Node3D root, ArrayMesh mesh, string model, List<Transform3D> poses,
        float begin = 0, float end = TokenRange, WorldIndex.Look? look = null, (PcmReader Pcm, int Part)? piece = null, float? whole = null)
    {
        float size = whole ?? mesh.GetAabb().Size.Length();
        float range = end >= Everywhere ? end : RangeOf(size);
        if (begin >= range) return;
        bool unshaded = Detail == LodMode.Automatic && begin >= ShadowRange + 2f * size;
        float cell = end <= Close ? 65f : Mathf.Min(end, range) >= 600f && !Blended(mesh) ? 520f : 260f;
        foreach (var group in poses.GroupBy(p => new Vector2I(Mathf.FloorToInt(p.Origin.X/cell),
            Mathf.FloorToInt(p.Origin.Z/cell))))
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
            if (unshaded) node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            if (Detail != LodMode.FullDetail)
            {
                float radius = node.GetAabb().Size.Length() * 0.5f;
                node.VisibilityRangeBegin = Mathf.Max(0, begin - radius);
                node.VisibilityRangeEnd = Mathf.Min(end, range) + radius + 10f;
            }
            root.AddChild(node);
            _damage?.Register(model, node, mesh, locations, begin <= 0, look);
            if (piece is { } named) Drawn(named, look, node);
        }
    }

    private static bool Blended(ArrayMesh mesh)
    {
        for (int i=0; i<mesh.GetSurfaceCount(); ++i)
            if (mesh.SurfaceGetMaterial(i)?.HasMeta("blended") != false) return true;
        return false;
    }

    private void Count(ArrayMesh mesh) { ++_meshes; _surfaces += mesh.GetSurfaceCount(); }

    private void AddGeometry(Node3D root, PcmReader pcm, string name, int layer, Action<WorldBatch>? more = null, WorldIndex.Look? look = null)
    {
        bool inside = root.GetParent().Name == "Interiors";
        root = Under(root, look);
        var batch = new WorldBatch((int)Detail);
        foreach (int part in pcm.WorldParts) pcm.Emit(batch, part, layer);
        if (layer == -1) batch.ResolveGrass();
        more?.Invoke(batch);
        bool merge = _physics == null || Boxes?.Has(name) == true;
        var meshes = layer == -1
            ? batch.Finish(name, false, merge).Concat(batch.Finish(name, true)).ToArray()
            : batch.Finish(name, merge: merge).ToArray();
        bool streets = layer == -1 && Detail != LodMode.FullDetail && meshes.Length > 0;
        var bounds = meshes.Length == 0 ? new Aabb() : meshes[0].GetAabb();
        foreach (var mesh in meshes) bounds = bounds.Merge(mesh.GetAabb());
        if (inside) _rooms.Add(bounds.Grow(1f));
        if (inside && _neighborhoods?.Shut(name) == true) _shut.Add(bounds.Grow(1f));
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
            if (_physics != null && Boxes?.Has(name) != true && (layer == -1 || inside))
            {
                var body = new StaticBody3D { Name = name, CollisionLayer = BoxWorld.Solid | BoxWorld.Camera };
                var shape = mesh.CreateTrimeshShape();
                shape.BackfaceCollision = true;
                body.SetMeta("usm_surface_mesh", mesh);
                body.AddChild(new CollisionShape3D { Shape = shape });
                Under(_physics, look).AddChild(body);
            }
            if (streets && !mesh.HasMeta("scrolling"))
            {
                node.CustomAabb = bounds;
                node.VisibilityRangeEnd = distance;
            }
            if (inside && Detail != LodMode.FullDetail)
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
