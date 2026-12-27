using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SpiderBrowser.Scenes;

internal sealed class SceneStage
{
    private sealed class Role
    {
        public required string Name;
        public SceneFigure? Figure;
        public StoryEntity? Entity;
        public SceneActor? Actor;
        public bool Made, Plays;
        public Transform3D Stood;
        public Voice? Voice;
    }

    private sealed class Voice(SceneFace face, IEnumerable<(SceneLips Lips, float Left)> lines)
    {
        private readonly List<(SceneLips Lips, float Left)> _lines = [.. lines];
        private readonly List<(int Shape, float Weight)> _shapes = [];
        private SceneLips? _line;
        private float _said;

        public void Show(ThingKeys? look, float share, float step)
        {
            _shapes.Clear();
            if (look != null)
            {
                int frame = new Between(look.Frames, share).From;
                for (int i = 0; i < 6 && look.Byte(frame, i) is not 255 and var shape; ++i) _shapes.Add((shape, look.Byte(frame, 6 + i) / 255f));
            }
            for (int i = 0; i < _lines.Count; ++i)
                if ((_lines[i] = _lines[i] with { Left = _lines[i].Left - step }).Left < 0f)
                {
                    (_line, _said) = (_lines[i].Lips, 0f);
                    _lines.RemoveAt(i--);
                }
            _said += step;
            if (_line?.At(_said, _shapes) == false) _line = null;
            face.Show(_shapes);
        }

        public void Off() => face.Off();
    }

    private sealed class Nearby(SceneClose close)
    {
        private float _in = close.In, _stays = close.Stays, _out = close.Out;

        public SceneClose Close => close;
        public bool Over => _in <= 0f && _stays <= 0f && _out <= 0f;
        public float Share => _in > 0f ? (close.In - _in) / close.In : _stays > 0f || close.Out <= 0f ? 1f : _out / close.Out;

        public void Advance(float step)
        {
            if (_in > 0f)
            {
                float slow = close.Rush + _in, done = step / (slow * slow);
                (step, _in) = (MathF.Max(0f, done - _in), MathF.Max(0f, _in - done));
            }
            if (_stays > 0f) (step, _stays) = (MathF.Max(0f, step - _stays), MathF.Max(0f, _stays - step));
            if (_out > 0f && step > 0f)
            {
                float slow = close.Out - _out + close.Rush;
                _out = MathF.Max(0f, _out - step / (slow * slow));
            }
        }
    }

    private sealed class Moment
    {
        public static readonly Moment Nothing = new() { Length = 1f };

        public float Length;
        public ThingKeys? Page;
        public readonly List<PanelKeys> Panels = [];
        public readonly List<(string Name, EyeKeys Keys)> Eyes = [];
        public readonly List<(string Name, ThingKeys Keys)> Things = [];
        public readonly List<(Role Role, BodyKeys Keys)> Bodies = [];
        public readonly Dictionary<string, ThingKeys> Faces = new(StringComparer.OrdinalIgnoreCase);
        public bool Paints => Panels.Any(FigurePaint.Wanted);
    }

    private static readonly uint PageRig = GameAssets.Hash("PAGE_CAMERA"), FaceRig = GameAssets.Hash("MORPH"), ThingRig = GameAssets.Hash("ENTITY"), MarkRig = GameAssets.Hash("ENTITY_EVENT");
    private static readonly uint StreetCar = GameAssets.Hash("VCL_MODCAR");
    private const float Longest = 0.1f, Lock = 1f;
    private const string Slider = "slider";

    private readonly Story.Story _story;
    private readonly GameAssets _assets;
    private readonly GameEntry _source;
    private readonly SceneFile _file;
    private readonly Dictionary<uint, Task<SceneReel?>> _reels = [];
    private readonly Dictionary<string, Role> _roles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, StoryEntity> _made = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (Transform3D Pose, float Width)> _eyes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, byte[]?> _rigs = [];
    private readonly Dictionary<SceneActor, Task<(FaceShapes? Shapes, (SceneLips Lips, float Left)[] Lines)>> _faces = [];
    private readonly Dictionary<int, Task<Moment>> _moments = [];
    private readonly HashSet<Node> _grouped = [];
    private readonly List<Nearby> _near = [];
    private ScenePage? _page;
    private AudioStreamPlayer? _speaker;
    private int _shot = -1, _block;
    private float _time, _played;
    private bool _ready, _stood, _paints, _fenceless;
    private Transform3D _around = Transform3D.Identity;

    public IReadOnlyList<StoryEntity?> Given { get; set; } = [];
    public bool Started { get; private set; }
    public bool Over { get; private set; }
    public string Name { get; }
    public bool Covers => _page?.Covers == true;
    public bool Quiet => Started && !Over && Hides;
    public bool Hides => _file.HidesHud;
    public bool OverGame => _file.OverGame;
    public bool Optional => Started && !Over && _file.Skippable;
    public bool Skippable => Started && !Over && _ready && _file.Skippable && _played > Lock;
    public Vector3? Eye { get; private set; }

    public string State => !_ready ? "loading" : $"{_roles.Values.Count(r => r.Voice != null)} faces shot {_shot} block {_block} at {_time:0.00} of {_played:0.00} {(_speaker is { Playing: true } ? "heard" : "silent")} {_page?.State}";

    public float Length => _file.Shots.Sum(s => s.Reels.Length == 0 || !_reels[s.Reels[0]].IsCompleted ? s.Closes.Select(c => c.In + c.Stays + c.Out).DefaultIfEmpty(0f).Max()
        : _reels[s.Reels[0]].Result?.Blocks.Sum(b => b.Length) ?? 0f);

    private SceneShot Shot => _file.Shots[_shot];
    private SceneReel? Reel => Shot.Reels.Length == 0 ? null : _reels[Shot.Reels[0]].Result;

    private SceneStage(Story.Story story, GameEntry source, SceneFile file, string name)
    {
        (_story, _assets, _source, _file, Name) = (story, story.Assets, source, file, name);
        foreach (uint reel in file.Shots.SelectMany(s => s.Reels).Distinct())
            _reels[reel] = _assets.Find(source, 26, reel) is { } entry ? Task.Run(() => Load(entry)) : Task.FromResult<SceneReel?>(null);
        foreach (var actor in file.Shots.SelectMany(s => s.Voices).Where(a => a.Face != ""))
        {
            var shapes = _assets.Find(source, 22, GameAssets.Hash(actor.Face));
            var lines = actor.Lines.Select(l => (Entry: _assets.Find(source, 50, l.Lips), l.Frame)).ToArray();
            _faces[actor] = Task.Run(() => (Shapes(shapes), lines.Where(l => l.Entry != null)
                .Select(l => (Lips: SceneLips.Read(l.Entry!.ReadBytes(4 << 20)), Left: l.Frame / 30f)).Where(l => l.Lips != null).Select(l => (l.Lips!, l.Left)).ToArray()));
        }
    }

    private static FaceShapes? Shapes(GameEntry? entry)
    {
        try { return entry == null ? null : FaceShapes.Read(entry); }
        catch (Exception e) when (e is IOException or InvalidDataException) { return null; }
    }

    private static SceneReel? Load(GameEntry entry)
    {
        try { return SceneReel.Read(entry); }
        catch (Exception e) when (e is IOException or InvalidDataException) { return null; }
    }

    public static SceneStage? Open(Story.Story story, string path)
    {
        string name = System.IO.Path.GetFileNameWithoutExtension(path.Replace('\\', '/'));
        uint hash = GameAssets.Hash(name);
        if (story.InPacks(57, hash) is not { } entry) return null;
        try
        {
            var file = SceneFile.Read(entry.ReadBytes(1 << 20));
            return file.Shots.Length == 0 ? null : new SceneStage(story, entry, file, name);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            GD.PushWarning($"[Story] Scene {name}: {e.Message}");
            return null;
        }
    }

    private StoryEntity? Living(string name)
    {
        const string list = "LIST_";
        string called = _file.Actors.FirstOrDefault(a => a.Name == GameAssets.Hash(name))?.Path is { Length: > 0 } path ? path : name;
        if (!called.StartsWith(list, StringComparison.OrdinalIgnoreCase) || !int.TryParse(called.AsSpan(list.Length), out int number)) return _story.FindEntity(called);
        return number < Given.Count && Given[number] is { Valid: true } one ? one : null;
    }

    private byte[]? Rig(uint hash)
    {
        if (!_rigs.TryGetValue(hash, out var rig)) _rigs[hash] = rig = _assets.Find(_source, 2, hash)?.ReadBytes(16 << 20);
        return rig;
    }

    private static bool Bodied(SceneTrack track) =>
        track.Kind == SceneReel.Body || track.Kind == SceneReel.Thing && track.Rig != PageRig && track.Rig != FaceRig && track.Rig != ThingRig && track.Rig != MarkRig;

    public bool Casts(StoryEntity entity) => _roles.Values.Any(r => r.Entity == entity) || _made.ContainsValue(entity) || Started && !Over && _file.Actors.Any(a => a.Name == GameAssets.Hash(entity.Name));

    private Role Cast(string name)
    {
        if (_roles.TryGetValue(name, out var known)) return known;
        var actor = _file.Actors.FirstOrDefault(a => a.Name == GameAssets.Hash(name));
        var role = _roles[name] = new Role { Name = name, Actor = actor };
        try
        {
            if (Living(name) is { } living && (living.Puppet(_assets) ?? (living is StoryHero or StoryPerson ? null : SceneFigure.Spot())) is { } own)
            {
                (role.Entity, role.Figure) = (living, own);
                if (actor is { Costume: not 0 }) living.Wear(actor.Costume);
            }
            else if (actor != null && actor.Kind == StreetCar && _story.Park(name, (actor.Look & 2) != 0) is { } car) (role.Entity, role.Figure, role.Made) = (car, SceneFigure.Spot(), true);
            else if (actor != null && _assets.Find(_source, 4, actor.Kind) is { } entity)
            {
                byte[] data = entity.ReadBytes(1 << 20);
                if (SceneFigure.Mesh(_assets, entity, data) is { } mesh && _assets.Mount.TryGet(mesh.Path[..mesh.Path.LastIndexOf('/')], out var pack))
                {
                    role.Figure = SceneFigure.Of(_assets, pack, mesh, data, actor.Costume, (int)actor.Name) ?? SceneFigure.Of(_assets, mesh) ?? SceneFigure.Spot();
                    var body = role.Figure.Body ?? _assets.Whole(mesh);
                    (role.Made, role.Entity) = (true, _story.Enter(name, body));
                    body.Visible = false;
                }
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { GD.PushWarning($"[Story] {Name}: {name}: {e.Message}"); }
        if (role.Figure == null) GD.Print($"[Story] {Name}: nobody plays {name}.");
        else
        {
            role.Figure.From = GameSpace.ToGodot(_around);
            if (!role.Made && role.Figure.Body is { } stands) role.Stood = stands.Transform;
        }
        return role;
    }

    private StoryEntity? Thing(string name)
    {
        if (_made.TryGetValue(name, out var made)) return made;
        if (Living(name) is { } there) return there;
        if (_file.Actors.FirstOrDefault(a => a.Name == GameAssets.Hash(name)) is not { } actor) return null;
        Node3D? body = null;
        if (actor.Kind != MarkRig && _assets.Find(_source, 4, actor.Kind) is { } entity && SceneFigure.Mesh(_assets, entity, entity.ReadBytes(1 << 20)) is { } mesh) body = _assets.Whole(mesh);
        return _made[name] = _story.Enter(name, body ?? new Node3D());
    }

    private bool Prepare()
    {
        if (_reels.Values.Any(r => !r.IsCompleted) || _faces.Values.Any(f => !f.IsCompleted)) return false;
        if (_shot < 0)
        {
            foreach (var reel in _reels.Values)
                foreach (var track in reel.Result?.Blocks.SelectMany(b => b.Tracks) ?? [])
                    if (Bodied(track)) Cast(track.Name);
            Turn(0);
        }
        return Fetch(0) is null or { IsCompleted: true } && (_speaker == null || _voice is null or { Loading.IsCompleted: true });
    }

    private SoundBanks.Clip? _voice;
    internal bool Speaks => _speaker is { Playing: true };

    private void Turn(int shot)
    {
        _shot = shot;
        (_block, _time) = (0, 0f);
        _moments.Clear();
        _near.Clear();
        _near.AddRange(Shot.Closes.Select(c => new Nearby(c)));
        if (Shot.Sound != 0)
        {
            _voice = SoundBanks.Of(_assets).Open(Shot.Sound);
            _speaker?.QueueFree();
            _speaker = _voice == null ? null : Mixer.Join(new AudioStreamPlayer { Name = "Scene" });
            if (_speaker != null) _story.Carry(_speaker);
        }
        Fetch(0);
        Fetch(1);
    }

    private Task<Moment>? Fetch(int block)
    {
        if (Reel is not { } reel || block < 0 || block >= reel.Blocks.Length) return null;
        if (_moments.TryGetValue(block, out var task)) return task;
        var source = reel.Blocks[block];
        var bodies = source.Tracks.Where(Bodied).Select(t => (Track: t, Role: Cast(t.Name), Rig: Rig(t.Rig))).ToArray();
        byte[]? page = Rig(PageRig), thing = Rig(ThingRig), mark = Rig(MarkRig), face = Rig(FaceRig);
        return _moments[block] = Task.Run(() =>
        {
            var made = new Moment { Length = MathF.Max(0.001f, source.Length) };
            foreach (var track in source.Tracks)
                switch (track.Kind)
                {
                    case SceneReel.Eye when SceneReel.ReadEye(track) is { } eye: made.Eyes.Add((track.Name, eye)); break;
                    case SceneReel.Panel when SceneReel.ReadPanel(track) is { } panel: made.Panels.Add(panel); break;
                    case SceneReel.Thing when track.Rig == PageRig && page != null: made.Page ??= SceneReel.ReadThing(track, page); break;
                    case SceneReel.Thing when track.Rig == ThingRig && thing != null && SceneReel.ReadThing(track, thing) is { } path: made.Things.Add((track.Name, path)); break;
                    case SceneReel.Thing when track.Rig == FaceRig && face != null && track.Name.StartsWith(Slider, StringComparison.OrdinalIgnoreCase) && SceneReel.ReadThing(track, face) is { } look: made.Faces[track.Name[Slider.Length..]] = look; break;
                    case SceneReel.Thing when track.Rig == MarkRig && mark != null && SceneReel.ReadThing(track, mark) is { } path: made.Things.Add((track.Name, path)); break;
                }
            foreach (var (track, role, rig) in bodies)
                if (role.Figure != null && rig != null && reel.ReadBody(track, rig, role.Figure) is { } keys) made.Bodies.Add((role, keys));
            return made;
        });
    }

    public void Advance(float step)
    {
        if (Over) return;
        if (!Started)
        {
            (Started, _fenceless) = (true, _story.Fenceless);
            if (_file.StopsWorld) (_stood, _story.Stopped) = (_story.Stopped, true);
            if (_file.HidesMarks) _story.PointsTheWay(false);
            if (_file.Around != "" && Living(_file.Around) is { } middle) _around = middle.Pose;
        }
        if (!_ready)
        {
            if (!Prepare()) return;
            Begin();
        }
        else
        {
            step = MathF.Min(step, Longest);
            _time += step;
            _played += step;
            foreach (var near in _near) near.Advance(step);
            while (Fetch(_block)?.Result is { } now && _time >= now.Length)
            {
                Signal(now, 1f, true);
                _time -= now.Length;
                _moments.Remove(_block++);
            }
            if (Reel is not { } reel ? _time >= 0f && _speaker is not { Playing: true } && _near.TrueForAll(n => n.Over) : _block >= reel.Blocks.Length)
            {
                if (_shot + 1 >= _file.Shots.Length)
                {
                    Close(false);
                    return;
                }
                float rest = _time;
                Free();
                Turn(_shot + 1);
                _time = rest;
                Dress();
                if (_speaker != null && Shot.Sound != 0) Speak();
            }
        }
        Fetch(_block + 1);
        if ((Fetch(_block)?.Result ?? (_near.Count > 0 ? Moment.Nothing : null)) is not { } moment) return;
        Play(moment, _time / moment.Length);
        foreach (var role in _roles.Values) role.Voice?.Show(moment.Faces.GetValueOrDefault(role.Name), _time / moment.Length, step);
    }

    private void Begin()
    {
        _ready = true;
        _page = new ScenePage(_assets, _source) { Shut = _story.City.Shuts };
        _story.ShowPage(_page);
        _story.Darken(false, 0f);
        Dress();
        Speak();
    }

    private void Speak()
    {
        if (_speaker == null || _voice is not { } clip || clip.Loading.Result is not { } wave) return;
        (_speaker.Stream, _speaker.VolumeLinear, _speaker.Bus) = (wave, MathF.Max(0.00001f, _story.City.EffectsGain * clip.Tone.Volume), Mixer.For(clip.Tone.Kind));
        _speaker.Play();
    }

    private void Dress()
    {
        if (Shot.Hour >= 0) _story.TimeOfDay(Shot.Hour);
        if (Shot.Black || Shot.HoldsHero) _story.Fenceless = true;
        _story.City.Life?.Still(this, !Shot.Traffic, !Shot.People);
        var names = new HashSet<string>(Reel?.Blocks.SelectMany(b => b.Tracks).Where(Bodied).Select(t => t.Name) ?? [], StringComparer.OrdinalIgnoreCase);
        foreach (var role in _roles.Values)
            if (role.Made && role.Entity is { Valid: true, Body: { } idle } && !names.Contains(role.Name)) idle.Visible = false;
        bool plays = names.Contains("HERO");
        _story.Hold(plays);
        if (_story.Hero.Player is { } hero)
        {
            if (plays && !_story.Echoes) hero.Visible = true;
            else hero.Frozen = Shot.HoldsHero;
            if (Shot.HoldsHero) SpiderMan.Deaf = true;
        }
        foreach (var role in _roles.Values)
        {
            if (role.Made || role.Entity is not { Valid: true } living || living is StoryHero || !names.Contains(role.Name)) continue;
            if (living is StoryPerson person) person.Person.Body.Staged = true;
            _story.Suspend(living, true);
            role.Plays = true;
        }
        foreach (var actor in Shot.Voices)
            if (_faces.TryGetValue(actor, out var face) && face.Result is ({ } shapes, var lines) && _roles.Values.FirstOrDefault(r => GameAssets.Hash(r.Name) == actor.Name) is { } role &&
                (role.Figure?.Body ?? role.Entity?.Body) is { } body)
            {
                var seen = actor.Part == "" ? body : body.FindChildren("*", "", true, false).FirstOrDefault(c => ((string)c.Name).Equals(actor.Part, StringComparison.OrdinalIgnoreCase)) ?? body;
                if (SceneFace.On(seen, shapes) is { } moves) role.Voice = new Voice(moves, lines);
            }
    }

    private void Group()
    {
        var groups = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Shot.Layers.Length && i < 4; ++i)
            foreach (string name in Shot.Layers[i]) groups.TryAdd(name, i + 1);
        bool all = Shot.Layers.Length > 0 && Shot.Layers[0].Length == 0;
        if (_story.Lead.Player is { } hero) Mark(hero.Visual, 0);
        foreach (var role in _roles.Values)
            if ((role.Figure?.Body ?? role.Entity?.Body) is { } body && !role.Name.Equals("HERO", StringComparison.OrdinalIgnoreCase)) Mark(body, Of(role.Name));
        foreach (var (name, thing) in _made)
            if (thing.Valid) Mark(thing.Body!, Of(name));
        foreach (var (name, group) in groups)
            if (!_roles.ContainsKey(name) && !_made.ContainsKey(name) && Living(name) is { Valid: true, Body: { } other } && !name.Equals("HERO", StringComparison.OrdinalIgnoreCase)) Mark(other, group);

        int Of(string name) => groups.TryGetValue(name, out int group) ? group : all ? 1 : -1;
    }

    private void Mark(Node node, int group)
    {
        uint layer = group < 0 ? ScenePage.World : ScenePage.Layer(group);
        if (node is VisualInstance3D seen && (seen.Layers & ~Models.PaintedLight.Casts) != layer)
        {
            seen.Layers = layer | seen.Layers & Models.PaintedLight.Casts;
            _grouped.Add(seen);
        }
        if (_paints && group >= 0 && node is MeshInstance3D { MaterialOverlay: null } drawn && Person(drawn)) drawn.MaterialOverlay = _page!.Figures.Of(group);
        foreach (var child in node.GetChildren()) Mark(child, group);
    }

    private static bool Person(MeshInstance3D drawn)
    {
        for (int i = 0; i < drawn.GetSurfaceOverrideMaterialCount(); ++i)
            if (drawn.GetActiveMaterial(i) is ShaderMaterial material && material.GetShaderParameter("person").AsBool()) return true;
        return false;
    }

    private void Play(Moment now, float share)
    {
        foreach (var (role, keys) in now.Bodies)
        {
            if (role.Figure is not { } figure || role.Entity is not { Valid: true }) continue;
            if ((figure.Body ?? role.Entity.Body) is { Visible: false } body) body.Visible = true;
            Put(role, keys, share);
        }
        foreach (var (name, keys) in now.Things)
            if (Thing(name) is { Valid: true } thing && thing is not StoryHero) thing.Pose = _around * keys.Pose(share);
        foreach (var (name, keys) in now.Eyes)
        {
            var (pose, width) = keys.At(share);
            if (Shot.Eyes.FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } hung)
                pose = GameSpace.ToGodot((Living(hung.On) ?? _story.Lead).Pose) * pose;
            else pose = GameSpace.ToGodot(_around) * pose;
            _eyes[name] = (pose, width);
            if (!_made.TryGetValue(name, out var eye)) _made[name] = eye = _story.Enter(name, new Node3D());
            if (eye.Valid) eye.Body!.GlobalTransform = pose;
        }
        Signal(now, share, false);
        _paints |= now.Paints;
        Group();
        if (_page == null) return;
        PageEye? over = now.Page is { } page ? PageEye.Read(page, share) : null;
        _page.Show(over, [.. now.Panels.Select(p => (p, p.Frame(share))).Where(p => p.Item2 >= 0), .. _near.Where(n => !n.Over).Select(n => (Show(n), 0))], Look);
        if (_page.Widest is { } spot && Eye?.DistanceSquaredTo(spot) is null or > 25f) _story.City.RainAt(spot);
        Eye = _page.Widest;
    }

    private PanelKeys Show(Nearby near)
    {
        var close = near.Close;
        string eye = $"GLAMCAM{close.Eye}";
        var who = Living(close.Of);
        if (who != null && Beside(who, close) is var stand) _eyes[eye] = (stand, close.Width);
        float share = near.Share;
        var middle = close.At;
        if (share < 1f)
        {
            var from = who == null ? new Vector3(0f, 0f, close.At.Z) : new Vector3(-1f, -1f, 2f * close.At.Z);
            if (who != null && _story.Hero.Player?.Camera is { } sees && GameSpace.ToGodot(who.Place) is var place && !sees.IsPositionBehind(place))
            {
                var spot = _page!.Spot(sees.UnprojectPosition(place));
                (from.X, from.Y) = (spot.X, spot.Y);
            }
            middle = from.Lerp(close.At, share);
        }
        string name = _assets.Mount.HashNames.GetValueOrDefault(close.Panel) ?? eye;
        return PanelKeys.Of(name, middle, close.First.Lerp(close.Size, share), close.Edge * share, "grad_burst03", eye);
    }

    private Transform3D Beside(StoryEntity who, SceneClose close)
    {
        var part = close.Bone != 0 && _assets.Mount.HashNames.TryGetValue(close.Bone, out var bone) ? who.Member(bone, false) : null;
        var pose = (part ?? who).Pose;
        var way = (-pose.Basis.Z).Rotated(pose.Basis.X, close.Side.X).Rotated(pose.Basis.Y, close.Side.Y);
        Vector3 at = GameSpace.ToGodot(pose.Origin), from = GameSpace.ToGodot(pose.Origin + way * close.Side.Z);
        if (_story.Hero.Player?.Ray(at, from, BoxWorld.Camera) is { } wall) from = wall.Position;
        return from.IsEqualApprox(at) ? new Transform3D(Basis.Identity, at) : new Transform3D(Basis.LookingAt(at - from), from);
    }

    private static void Put(Role role, BodyKeys keys, float share)
    {
        if (role.Figure is not { } figure) return;
        if (!role.Made || figure.Body == null)
        {
            var (place, ahead) = figure.Stand(keys, share);
            role.Entity?.Stage(place, ahead);
        }
        figure.Pose(keys, share);
    }

    private (Transform3D Pose, float Width)? Look(string name)
    {
        if (_eyes.TryGetValue(name, out var eye)) return eye;
        return _story.Hero.Player is { } hero && name.Equals("chase_cam", StringComparison.OrdinalIgnoreCase) ? (hero.Camera.GlobalTransform, Mathf.DegToRad(hero.Camera.Fov)) : null;
    }

    private int _given;

    private void Signal(Moment now, float share, bool last)
    {
        int upTo = last ? int.MaxValue : (int)(share * MathF.Max(1f, now.Things.Count == 0 ? 1 : now.Things[0].Keys.Frames - 1));
        foreach (var (name, keys) in now.Things)
            foreach (var (frame, signal) in keys.Signals)
                if (frame >= _given && (last || frame <= upTo) && Thing(name) is { } mark && _assets.Mount.HashNames.TryGetValue(signal, out var word))
                    _story.Machine.Raise("entity::" + word, mark);
        _given = last ? 0 : upTo + 1;
    }

    private void Free()
    {
        foreach (var role in _roles.Values)
        {
            role.Voice?.Off();
            role.Voice = null;
            if (!role.Plays) continue;
            role.Plays = false;
            if (role.Entity is not { Valid: true } living) continue;
            if (living is StoryPerson person) person.Person.Body.Staged = false;
            _story.Suspend(living, false);
        }
        _story.Hold(false);
        if (_story.Hero.Player is { } hero) hero.Frozen = false;
        if (Shot.HoldsHero) SpiderMan.Deaf = false;
    }

    public void Skip()
    {
        if (!Started || Over) return;
        if (Reel is { } reel && _ready && Fetch(reel.Blocks.Length - 1)?.Result is { } end)
            foreach (var (role, keys) in end.Bodies)
                if (!role.Made) Put(role, keys, 1f);
        Close(true);
    }

    public void Close(bool dark)
    {
        if (Over) return;
        Over = true;
        _speaker?.QueueFree();
        _page?.Close();
        _page = null;
        foreach (var node in _grouped)
            if (GodotObject.IsInstanceValid(node))
            {
                var seen = (VisualInstance3D)node;
                seen.Layers = ScenePage.World | seen.Layers & Models.PaintedLight.Casts;
                if (node is MeshInstance3D drawn) drawn.MaterialOverlay = null;
            }
        _story.City.Life?.Resume(this);
        foreach (var role in _roles.Values)
        {
            if (role.Figure == null || role.Entity == null) continue;
            var stay = role.Actor is { Stays: true };
            if (role.Made && !stay) _story.Leave(role.Entity);
            else if (!role.Made && role.Figure.Body is Skeleton3D bones && GodotObject.IsInstanceValid(bones)) bones.Transform = role.Stood;
            if (role.Actor?.End is var (at, facing) && role.Entity.Valid) role.Entity.Pose = new Transform3D(StoryEntity.Facing(facing), at);
        }
        foreach (var (name, thing) in _made)
            if (_file.Actors.FirstOrDefault(a => a.Name == GameAssets.Hash(name)) is not { Stays: true } actor) _story.Leave(thing);
            else if (actor.End is var (at, facing) && thing.Valid) thing.Pose = new Transform3D(StoryEntity.Facing(facing), at);
        if (Started && _file.StopsWorld) _story.Stopped = _stood;
        if (Started) _story.Fenceless = _fenceless;
        if (Started && _file.HidesMarks) _story.PointsTheWay(true);
        if (_ready) Free();
        if (dark) _story.Darken(true, 0f);
    }
}
