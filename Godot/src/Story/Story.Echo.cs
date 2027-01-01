using Godot;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using SpiderBrowser.Scenes;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private sealed class Echoed
    {
        public byte Kind;
        public string Name = "", Path = "", Pack = "";
        public int Tag;
        public StoryEntity? Entity;
        public readonly Track<ThingGlimpse> Seen = new();
        public Color Tint = Colors.White;
        public bool Failed;
    }

    private sealed class StoryMarker : StoryEntity
    {
        public Vector3 At;
        public override bool Valid => !Gone;
        public override Vector3 Place { get => At; set => At = value; }
        public override Transform3D Pose { get => new(Basis.Identity, At); set => At = value.Origin; }
        public override void Destroy() => Gone = true;
    }

    internal bool Echoes { get; private set; }
    internal StoryHero Lead { get; private set; } = null!;
    private readonly Dictionary<int, Echoed> _echoed = [];
    private readonly Dictionary<int, StorySound> _voiced = [];
    private readonly Dictionary<int, StoryTracker> _pointers = [];
    private string _echoMission = "", _echoHint = "", _echoBox = "";
    private bool _echoDark, _masked;

    internal static Story? Echo(CityWorld city, GameAssets assets)
    {
        if (Create(city, assets) is not { } story) return null;
        (story.Name, story.Echoes, story.Playing) = ("Echo", true, true);
        story.Lead = new StoryHero(() => city.AllyOf(0)?.Body) { Name = "HERO" };
        return story;
    }

    private void EchoOn(double delta)
    {
        if (!_city.Loaded || _city.ActiveHero is not { } hero) return;
        if (_screen == null && Hud is { } hud) _screen = StoryHud.Attach(_city, this, hud, hud.Assets);
        if (GetTree().Paused) return;
        float step = (float)delta;
        _now += step;
        PlayScene(step);
        bool masked = _stage is { Over: false, OverGame: false } scene && scene.Started;
        if (masked != _masked)
        {
            _masked = masked;
            hero.Visible = !masked;
            foreach (var ally in _city.Allies) ally.Staged = masked;
            if (!masked)
            {
                (hero.Frozen, SpiderMan.Deaf) = (false, false);
                Hold(false);
            }
        }
        foreach (var gone in _entities.FindAll(e => e.Valid && e.Until is { } until && _now >= until)) gone.Destroy();
        _entities.RemoveAll(e => e.Gone);
        Hear(step);
        Presses();
    }

    private void Presses()
    {
        for (int i = 0; i < SharedButtons; ++i)
        {
            bool down = IsDown(i);
            if (down && !_down[i]) _city.Press((byte)i);
            _down[i] = down;
        }
    }

    internal void EndEcho()
    {
        EndScene(false);
        _film?.End();
        if (_masked && _city.ActiveHero is { } hero) (hero.Visible, hero.Frozen, SpiderMan.Deaf) = (true, false, false);
        foreach (var ally in _city.Allies) ally.Staged = false;
        Hold(false);
        Stopped = false;
        foreach (int id in _echoed.Keys.ToArray()) Lose(id);
        foreach (var sound in _sounds) Stop(sound);
        _sounds.Clear();
        _trackers.Clear();
        _alarms.Clear();
        Hud?.Clear();
        Hud?.Echo("", "", 0);
        _screen?.Clear();
        _screen?.QueueFree();
        _screen = null;
    }

    internal void Receive(byte kind, BinaryReader from, float when)
    {
        if (kind == Thing)
        {
            int id = from.ReadUInt16();
            var seen = ThingGlimpse.Read(from, when);
            if (_echoed.TryGetValue(id, out var echoed)) echoed.Seen.Add(seen);
            return;
        }
        ReadMeters(from);
    }

    internal static bool Speaks(byte kind) => kind is Thing or Meters;

    private void ReadMeters(BinaryReader from)
    {
        int count = from.ReadByte();
        var now = new HashSet<int>();
        for (int i = 0; i < count; i++)
        {
            int id = from.ReadUInt16(), icon = from.ReadByte(), flags = from.ReadByte();
            var at = from.Point();
            float left = from.Share();
            int key = id is Nobody ? -1 - i : id;
            now.Add(key);
            var known = _echoed.GetValueOrDefault(id)?.Entity as StoryPerson;
            if (!_pointers.TryGetValue(key, out var tracker) || known != null && tracker.Target != known)
            {
                if (tracker != null) tracker.Gone = true;
                _trackers.Remove(tracker!);
                _pointers[key] = tracker = new StoryTracker { Target = known is { Valid: true } ? known : new StoryMarker { Name = $"MARK_{key}" } };
                _trackers.Add(tracker);
            }
            if (tracker.Target is StoryMarker marker)
            {
                marker.At = icon == Waypoint && _city.Tokens?.DuelGate is { } own ? GameSpace.ToGodot(own) : at;
                (marker.Numbers["HIT_POINTS"], marker.Numbers["MAX_HIT_POINTS"]) = (left, 1f);
            }
            if (tracker.Icon != icon) tracker.Show(icon);
            (tracker.Pointed, tracker.Mapped) = ((flags & 1) != 0, (flags & 2) != 0);
            tracker.ShowHealth((flags & 4) != 0);
        }
        foreach (int key in _pointers.Keys.Where(k => !now.Contains(k)).ToArray())
        {
            _pointers[key].Gone = true;
            _trackers.Remove(_pointers[key]);
            _pointers.Remove(key);
        }
        int alarms = from.ReadByte();
        while (_alarms.Count > alarms) _alarms.RemoveAt(_alarms.Count - 1);
        for (int i = 0; i < alarms; i++)
        {
            if (i == _alarms.Count)
            {
                _alarms.Add(new StoryAlarm());
                _screen?.Appear();
            }
            (_alarms[i].Place, _alarms[i].Left) = (from.Point(), from.Share());
        }
        if (from.ReadBoolean()) StoryHud.ReadMeters(_screen, from);
    }

    internal void Show(float when)
    {
        foreach (var echoed in _echoed.Values)
        {
            if (echoed.Failed || echoed.Kind is 1 or 2)
            {
                if (echoed.Entity == null && !echoed.Failed) Bring(echoed);
                continue;
            }
            if (echoed.Seen.At(when, float.PositiveInfinity) is not var (from, to, share)) continue;
            if (echoed.Entity == null) Bring(echoed);
            if (echoed.Entity is not { Valid: true, Body: { } body }) continue;
            if (_stage is { Over: false, OverGame: false } && echoed.Entity.Name != "" && Acts(echoed.Entity)) continue;
            var pose = share <= 0f || from.Pose.IsEqualApprox(to.Pose) ? from.Pose : from.Pose.InterpolateWith(to.Pose, share);
            if (body.IsInsideTree() && !body.GlobalTransform.IsEqualApprox(pose)) body.GlobalTransform = pose;
            bool visible = from.Visible && !(_city.Tokens?.Duelling == true && Bubbles(echoed.Path));
            if (body.Visible != visible)
            {
                if (echoed.Entity.Standing) PropDamage.Show(body, visible);
                else echoed.Entity.Visible = visible;
            }
            if (echoed.Tint == from.Tint) continue;
            echoed.Tint = from.Tint;
            echoed.Entity.Paint(new Vector3(from.Tint.R, from.Tint.G, from.Tint.B), from.Tint.A);
        }
    }

    private static bool Bubbles(string path) => path.Contains("fx_tm", StringComparison.OrdinalIgnoreCase) || path.Contains("marktrick", StringComparison.OrdinalIgnoreCase);

    private bool Acts(StoryEntity entity) => _stage?.Casts(entity) == true;

    private void Bring(Echoed echoed)
    {
        try
        {
            switch (echoed.Kind)
            {
                case 1:
                    if (_city.Life is { } life && life.PersonOf(echoed.Tag) is { } person)
                        echoed.Entity = new StoryPerson { Name = echoed.Name, File = echoed.Path, Person = person, Pack = Pack(person.Body.Pack) ?? Pack(Arena)!, Life = life, Borrowed = true };
                    break;
                case 2:
                    if (_city.Life is { } roads && roads.RideOf(echoed.Tag) is { } ride) echoed.Entity = new StoryCar { Name = echoed.Name, File = echoed.Path, Ride = ride, Life = roads, Borrowed = true };
                    break;
                case 3: echoed.Entity = FindEntity(echoed.Name); break;
                case 4:
                    uint hash = GameAssets.Hash(echoed.Path);
                    if (Pack(echoed.Pack) is not { } home || _assets.Find(Inside(home), 21, hash) is not { } mesh) break;
                    var body = _assets.Build(mesh, out _);
                    _things.AddChild(body);
                    echoed.Entity = new StoryEntity { Name = echoed.Name, File = echoed.Path, Body = body };
                    _entities.Add(echoed.Entity);
                    break;
                case 0 when echoed.Path.StartsWith("decal:"):
                    (echoed.Kind, echoed.Path) = (4, echoed.Path[6..]);
                    Bring(echoed);
                    return;
                default: echoed.Entity = Create(null, echoed.Pack == "" ? echoed.Path : echoed.Pack + ':' + echoed.Path, echoed.Name); break;
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            GD.PushWarning($"[Online] {echoed.Path}: {e.Message}");
        }
        if (echoed.Entity == null) echoed.Failed = echoed.Kind is not (1 or 2);
        else if (echoed.Kind is 1 or 2) _entities.Add(echoed.Entity);
    }

    private void Lose(int id)
    {
        if (!_echoed.Remove(id, out var echoed) || echoed.Entity is not { } entity) return;
        entity.Destroy();
        _entities.Remove(entity);
    }

    internal void Learn(News news, BinaryReader from)
    {
        switch (news)
        {
            case News.Stage:
                var packs = new List<string>();
                for (int i = from.ReadByte(); i > 0; i--) packs.Add(from.ReadString());
                _packs.Clear();
                _packs.AddRange(packs);
                _echoMission = from.ReadString();
                SetVar("g_mission_type", from.ReadSingle());
                SetVar("g_mission_status", from.ReadSingle());
                SetVar("gv_story_finished", from.ReadBoolean() ? 1f : 0f);
                break;
            case News.Thing:
            {
                int id = from.ReadUInt16();
                Lose(id);
                _echoed[id] = new Echoed { Kind = from.ReadByte(), Name = from.ReadString(), Path = from.ReadString(), Pack = from.ReadString(), Tag = from.ReadUInt16() };
                break;
            }
            case News.Lost: Lose(from.ReadUInt16()); break;
            case News.Board: ReadBoard(from); break;
            case News.Scene:
            {
                string name = from.ReadString();
                var given = new List<StoryEntity?>();
                for (int i = from.ReadByte(); i > 0; i--)
                {
                    int id = from.ReadUInt16();
                    if (_echoed.GetValueOrDefault(id) is { Entity: null } late) Bring(late);
                    given.Add(id == TheHero ? Lead : _echoed.GetValueOrDefault(id)?.Entity);
                }
                foreach (var late in _echoed.Values)
                    if (late is { Entity: null, Failed: false }) Bring(late);
                EndScene(false);
                if (SceneStage.Open(this, name) is not { } stage) break;
                stage.Given = given;
                _stage = stage;
                break;
            }
            case News.SceneOver: EndScene(false); break;
            case News.Film:
                string film = from.ReadString();
                _film?.End();
                _cover?.End();
                if (film.StartsWith(CoverMark, StringComparison.Ordinal))
                {
                    Unveil(film[CoverMark.Length..]);
                    break;
                }
                _film = film == "" ? null : StoryFilm.Show(this, _assets, film, _city.EffectsGain);
                break;
            case News.Sound:
            {
                int id = from.ReadInt32();
                string name = from.ReadString();
                bool music = from.ReadBoolean();
                float wait = from.Small();
                int whose = from.ReadUInt16();
                Vector3? at = from.ReadBoolean() ? from.Point() : null;
                var sound = Sound(name, null, music);
                sound.Entity = whose == TheHero ? Lead : _echoed.GetValueOrDefault(whose)?.Entity;
                if (sound.Entity == null) sound.Place = at;
                Start(sound, wait);
                _voiced[id] = sound;
                break;
            }
            case News.Hush:
                if (_voiced.Remove(from.ReadInt32(), out var heard))
                {
                    float fade = from.Small();
                    if (fade > 0f) heard.Fade = fade;
                    else Stop(heard);
                }
                break;
        }
    }

    private void ReadBoard(BinaryReader from)
    {
        string hint = from.ReadString();
        int look = from.ReadByte();
        if (hint != _echoHint)
        {
            _echoHint = hint;
            MissionText = hint;
            if (hint == "") Hud?.Hush();
            else Hud?.Say(hint, 1e9f, look);
        }
        string title = from.ReadString(), text = from.ReadString();
        int box = from.ReadByte();
        if (title + text != _echoBox)
        {
            _echoBox = title + text;
            Hud?.Echo(title, text, box);
        }
        bool dark = from.ReadBoolean();
        if (dark != _echoDark)
        {
            _echoDark = dark;
            Hud?.Fade(dark, 0.4f);
        }
        _bare = from.ReadBoolean();
        Heat = from.ReadByte();
        from.ReadByte();
        from.ReadBoolean();
        if (from.ReadBoolean()) StoryHud.ReadBoard(_screen, from);
    }
}
