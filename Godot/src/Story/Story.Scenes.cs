using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using SpiderBrowser.Player;
using SpiderBrowser.Scenes;
using System;
using System.Linq;

namespace SpiderBrowser.Story;

internal sealed class StoryScene(string name, SceneStage? stage)
{
    public string Name => name;
    public SceneStage? Stage => stage;
}

public partial class Story
{
    private StoryFilm? _film;
    private MissionCover? _cover;
    private const string CoverMark = "cover:";
    private string _unveiled = "";

    internal bool Unveil(string title)
    {
        if (title == "" || title.Equals("fade", StringComparison.OrdinalIgnoreCase) || title.Equals(_unveiled, StringComparison.OrdinalIgnoreCase)) return false;
        _unveiled = title;
        return (_cover = MissionCover.Show(this, _assets, title)) != null;
    }

    private SceneStage? _stage;

    internal bool Busy => _film is { Over: false } || _stage is { Over: false } || Credits != null;
    public string Scene => _stage?.Name ?? "";
    private bool _bare;
    internal bool Quiet => _bare || _stage?.Quiet == true || Credits != null;
    internal bool MayPause => _film is not { Over: false } && _stage?.Optional != true;
    internal bool MayLookDown => _film is not { Over: false } && _stage is not { Over: false, OverGame: false } && Credits == null;
    internal Vector3? Eye => _stage?.Eye;

    private void AddScenes()
    {
        var add = _library.Add;
        add("create_cut_scene(str)", c =>
        {
            string name = c.Text();
            var stage = SceneStage.Open(this, name);
            if (stage == null) GD.Print($"[Story] There is no scene {name}.");
            c.ReturnThing(new StoryScene(name, stage));
        });
        foreach (string name in new[] { "cut_scene.wait_play()", "cut_scene.wait_play(entity_list)" })
            _library.Wait(name, c =>
            {
                var stage = c.Thing<StoryScene>()?.Stage;
                if (c.First && stage != null && name.EndsWith("(entity_list)") && c.Thing<StoryList<StoryEntity?>>() is { } list) stage.Given = [.. list.Items];
                if (!c.First) return stage is not { Over: false } || stage != _stage;
                if (stage is not { Over: false }) return true;
                GD.Print($"[Story] Scene {stage.Name}");
                _stage?.Close(false);
                _stage = stage;
                return false;
            });
        add("end_cut_scenes()", _ => EndScene(false));
        add("is_cut_scene_playing()", c => c.Return(_stage is { Over: false }));
        _library.Wait("play_prerender(str)", c =>
        {
            if (!c.First) return _film is not { Over: false };
            string name = c.Text();
            GD.Print($"[Story] Film {name}");
            _filmName = name;
            _film = StoryFilm.Show(this, _assets, name, _city.EffectsGain);
            return _film == null;
        });
    }

    public bool ShowScene(string pack, string name)
    {
        if (pack != "" && !_packs.Contains(pack.ToUpperInvariant())) _packs.Add(pack.ToUpperInvariant());
        if (SceneStage.Open(this, name) is not { } stage) return false;
        EndScene(false);
        _stage = stage;
        return true;
    }

    public string[] Scenes() => [.. _assets.Resources.Where(e => e.Type == 57 && _assets.Mount.HashNames.ContainsKey(e.Hash))
        .Select(e => $"{e.Path.Split('/')[^2].Split('.')[0]}:{_assets.Mount.HashNames[e.Hash]}").OrderBy(n => n)];

    public string SceneState() => _stage?.State ?? "";
    public float SceneLength() => _stage?.Length ?? 0f;
    public void Clothe(string pack) => DressAs(pack);

    public void WindScene(float seconds)
    {
        for (; seconds > 0f && _stage != null; seconds -= 0.05f) PlayScene(Math.Min(seconds, 0.05f));
    }

    private void PlayScene(float step)
    {
        if (_stage == null) return;
        _stage.Advance(step);
        if (_stage.Over)
        {
            _bare &= !_stage.Hides;
            _stage = null;
        }
        Still();
        GetViewport().Disable3D = _stage?.Covers == true;
    }

    internal void EndScene(bool skipped)
    {
        if (_stage is not { } stage) return;
        if (skipped) stage.Skip();
        else stage.Close(false);
        _bare &= !stage.Hides;
        _stage = null;
        GetViewport().Disable3D = false;
    }

    internal bool Skip(InputEvent input)
    {
        if (Echoes) return false;
        if (_film is { Over: false } film)
        {
            film._Input(input);
            return true;
        }
        if (Credits != null && StoryFilm.Ends(input))
        {
            _machine.Raise("CREDITS_FINISHED");
            return true;
        }
        if (_stage is not { Skippable: true } || !StoryFilm.Ends(input)) return false;
        EndScene(true);
        return true;
    }

    internal void Carry(Node thing) => _things.AddChild(thing);

    internal StoryEntity Enter(string name, Node3D body)
    {
        _things.AddChild(body);
        var made = new StoryEntity { Name = name, Body = body };
        _entities.Add(made);
        return made;
    }

    internal void Leave(StoryEntity made)
    {
        foreach (var child in _entities.Where(e => e.Parent == made && e.Valid).ToArray()) child.Attach(null, _things, true);
        made.Destroy();
    }

    internal void ShowPage(ScenePage page)
    {
        page.Pressed = Skip;
        var sheet = Hud?.GetParent() ?? this;
        sheet.AddChild(page);
        sheet.MoveChild(page, 0);
    }

    internal void TimeOfDay(int hour) => _city.SetTimeOfDay(Skies[Math.Clamp(hour, 0, 3)]);

    private bool _held, _stopped, _dark;

    internal void Hold(bool on)
    {
        _held = on;
        Still();
    }

    internal bool Stopped
    {
        get => _stopped;
        set
        {
            _stopped = value;
            Still();
        }
    }

    private void Still()
    {
        if (_hero.Player is { } hero) hero.ProcessMode = _held || _stopped ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        if (_city.Life is { } life) life.ProcessMode = _stopped ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
    }

    internal void PointsTheWay(bool on)
    {
        _machine.Raise(on ? "SHOW_FINGERS_OF_GOD" : "HIDE_FINGERS_OF_GOD");
        if (_city.Tokens is { } tokens) tokens.Visible = on;
    }

    internal void Darken(bool dark, float seconds)
    {
        if (!dark && !_dark && !(Hud?.Darkness > 0f)) return;
        _dark = dark;
        Hud?.Fade(dark, seconds);
        if (_hero.Player is { } hero && (dark || _stage is not { Over: false })) hero.Frozen = dark;
    }

    internal GameEntry? InPacks(uint type, uint hash)
    {
        foreach (string name in Enumerable.Reverse(_packs))
            if (Pack(name)?.Children.FirstOrDefault(e => e.Type == type && e.Hash == hash) is { } entry) return entry;
        return _assets.Find(type, hash);
    }
}
