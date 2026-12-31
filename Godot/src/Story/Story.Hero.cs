using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private ScriptModule? _person;
    private SpiderMan? _played;

    private bool On(string script) => MissionName.Equals(script, StringComparison.OrdinalIgnoreCase);
    private bool Lesson => On("S01_FATHERS_PRIDE") || On("S02_WORKOUT");
    private int Kind => _missions.Active ? (int)Var("g_mission_type") : -1;
    private bool Pastime => Kind == 1 && !On("LM_STORM_RACES");
    internal bool Finished => Var("gv_story_finished") != 0f;
    internal bool GoalsClosed => Kind == 4;
    internal bool MaySave => _arena != null && !_missions.Loading && Hud?.Asking != true && !(_missions.Active && Lesson);
    internal bool MayVisit => MaySave;
    internal bool MustAbort => _missions.Active && !Pastime;
    internal bool MayAbort => _missions.Active && !Pastime && !Lesson;
    public bool CanSwitch => _arena != null && !_missions.Loading && Hud?.Asking != true && (Finished || _city.Unlocked && (!_missions.Active || Pastime));

    private bool _venomStays, _stays;
    internal bool Stays => _stays && Opening;
    private string? _picked;

    internal bool Owns(HeroCostume suit) => Roams || suit == HeroCostume.Default(false) || Array.IndexOf(HeroCostume.Spider, suit) is >= 0 and var at && Variable("gv_unlockable_costumes", at) is > 0f;

    internal bool Choose(bool venom, string pack)
    {
        if (!CanSwitch) return false;
        bool before = _venomStays;
        (_venomStays, _picked) = (venom, pack);
        if (venom != _city.IsVenom ? Tell("toggle_hero()") : Wear(pack)) return true;
        (_venomStays, _picked) = (before, null);
        return false;
    }

    private string Meant(string costume)
    {
        if (_picked is { } pack)
        {
            _picked = null;
            return pack;
        }
        return _venomStays && _city.IsVenom && !_missions.Active && costume.Equals("ULTIMATE_SPIDERMAN", StringComparison.OrdinalIgnoreCase) ? _city.HeroPack : costume;
    }

    internal (int Have, int Need, int Left, bool Met)[] Goals()
    {
        string[] names = ["TOKENS_COLLECTED", "RACE_POINTS_EARNED", "COMBAT_TOURS_COMPLETED", "CITY_EVENTS_COMPLETED"];
        bool all = Finished || GoalsClosed;
        return Array.ConvertAll(names, name =>
        {
            int have = (int)Fact(name + "_COUNT"), need = (int)Fact(name + "_MAX"), found = (int)Fact(name + "_TOT_COUNT"), most = (int)Fact(name + "_TOT_MAX");
            return (all ? found : have, all ? most : need, most - found, !all && have >= need);
        });
    }

    internal bool StoryWaits => !Finished && !GoalsClosed && Array.TrueForAll(Goals(), g => g.Met);

    internal bool LeaveForUnlockables() => Tell("clear_missions_for_unlockables()");

    private void Embody()
    {
        var hero = _hero.Player;
        if (hero == _played && _person != null) return;
        if (hero != _played)
        {
            if (IsInstanceValid(_played)) _played!.Hurt -= HeroHurt;
            if (hero != null) hero.Hurt += HeroHurt;
        }
        _played = hero;
        if (_person != null) _machine.Unload(_person);
        _person = null;
        if (hero == null) return;
        string name = hero.Huge ? "VENOM" : "ULTIMATE_SPIDERMAN";
        if (Pack(name) is not { } pack || Read(pack, name) is not { } file) return;
        _person = _machine.Load(file, bare: true);
        if (_machine.Make(_person, "ENX_MASTER_OBJECT", _machine.IdOf(_hero)) is { } self && hero is Carnage or Rhino) self.Omits = "drain_management";
        hero.Told = signal =>
        {
            if (signal.StartsWith("entity::")) _machine.Raise(signal, _hero);
            else _machine.Raise(signal);
        };
        hero.Health.Widen(hero.KeepsHealth ? hero.MostHitPoints : Math.Max(1f, Var("gv_current_max_hitpoints")));
    }

    private void HeroHurt(float damage)
    {
        _machine.Raise("entity::DAMAGED", _hero);
        if (!_played!.Health.Gone) return;
        _spared = _city.Paired;
        if (!_spared) _machine.Raise("entity::DESTROYED", _hero);
    }

    private bool _spared, _again;

    internal void HeroBeaten()
    {
        if (_spared) _machine.Raise("entity::DESTROYED", _hero);
        _spared = false;
        _again = _missions.Active && _city.Paired;
        _machine.Raise("entity::SUBDUED", _hero);
    }

    internal void WallJumped() => _machine.Raise("entity::TRICK_WALL_JUMP", _hero);

    private const string WebTouched = "entity::COLLIDED_WITH_SWING_WEB";

    private void FeelWeb()
    {
        if (_hero.Player is not { Swinging: true } hero || !_entities.Exists(e => _machine.Watched(WebTouched, e))) return;
        if (hero.WebMeets(BoxWorld.Made) is Node met && _entities.Find(e => e.Valid && e.Body!.IsAncestorOf(met)) is { } thing) _machine.Raise(WebTouched, thing);
    }

    private void Revive()
    {
        if (_hero.Player is not { } hero) return;
        bool frozen = hero.Frozen;
        hero.Tuning.Restore();
        if (hero.Down) hero.SetHitPoints(hero.MostHitPoints);
        _city.WakeMate();
        hero.Revive();
        hero.Frozen = frozen;
        SpiderMan.Deaf = false;
    }

    public SavedGame Keep()
    {
        var game = new SavedGame { Name = Profile, Played = Played, When = (long)Time.GetUnixTimeFromSystem(), Chapter = (int)Var("gv_num_current_story"), Finished = Var("gv_story_finished") != 0f };
        var offsets = _machine.Saved.Offsets.OrderBy(o => o.Value).ToArray();
        for (int i = 0; i < offsets.Length; ++i)
        {
            int start = offsets[i].Value, end = i + 1 < offsets.Length ? offsets[i + 1].Value : _machine.Saved.Cells.Length;
            game.Cells[offsets[i].Key] = _machine.Saved.Cells[start..end];
        }
        foreach (var (name, value) in _facts) game.Facts[name] = value;
        Keeps(game);
        game.Growth = Evolution.Mine.Give();
        return game;
    }

    internal void Begin(SavedGame? saved, bool stays = false)
    {
        Stop();
        if (_assets.TryGet("game://packs/pc/GAME.PCPACK", out var game)) First(game);
        _facts.Clear();
        (_venomStays, _picked, _stays) = (stays && _city.IsVenom, null, stays);
        (Played, Profile) = (0.0, saved?.Name ?? _city.Named);
        if (saved != null)
        {
            foreach (var (name, cells) in saved.Cells)
                if (_machine.Saved.Offsets.TryGetValue(name, out int at))
                    Array.Copy(cells, 0, _machine.Saved.Cells, at, Math.Min(cells.Length, _machine.Saved.Cells.Length - at));
            foreach (var (name, value) in saved.Facts) _facts[name] = value;
            Played = saved.Played;
        }
        Evolution.Mine.Take(saved?.Growth ?? (saved == null && !Roams || _city.RoamSlot == SavedGame.Party && Roams ? [] : Evolution.Old()), Changed);
        if (Roams) OpenTheCity();
        (_opened, _unkept) = (Played, -1f);
        _missions.Clear();
        _city.SwingLevel = (int)Fact("SWING_SPEED");
        if (Playing) Wake();
    }

    public double Played { get; private set; }
    public string Profile { get; private set; } = "";

    private void Stop()
    {
        _missions.Halt();
        EndScene(false);
        (_dark, Stopped, Fenceless) = (false, false, false);
        foreach (var module in _machine.Modules.ToArray()) Unload(module);
        foreach (var entity in _entities) entity.Destroy();
        foreach (var trigger in _triggers) trigger.Gone = true;
        foreach (var tracker in _trackers) tracker.Gone = true;
        foreach (var sound in _sounds) Stop(sound);
        Sweep();
        foreach (var play in _plays) Leave(play);
        _plays.Clear();
        _boards.Clear();
        _hero.Player?.Shoulder(false);
        _shortcuts.Clear();
        if (IsInstanceValid(_played)) _played!.Hurt -= HeroHurt;
        (_arena, _person, _played) = (null, null, null);
        SpiderMan.Deaf = false;
        if (_hero.Player is { } hero) (hero.Frozen, hero.FixedView, hero.LooksAround) = (false, null, true);
        Hud?.Clear();
        _screen?.Clear();
        _bare = false;
        (_boxLook, _textLook, Heat) = (0, 0, 0);
        EndCredits();
    }

    private void Wake()
    {
        if (_city.Life is { } life) Listen(life);
        if (_arena == null && Pack(Arena) is { } pack) _arena = Load(pack, Arena);
    }
}

public sealed class SavedGame
{
    public const int Roam = -1, Party = -2;
    private const string Folder = "user://saves";
    private static int[]? _known;
    public Dictionary<string, int[]> Cells { get; } = [];
    public Dictionary<string, float> Facts { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, int>? Growth;
    public string Name = "";
    public long When;
    public double Played;
    public int Chapter;
    public bool Finished;

    private static string PathOf(int slot) => slot switch { Roam => "user://saves/FreeRoam.cfg", Party => "user://saves/Multiplayer.cfg", _ => $"user://saves/Save{slot}.cfg" };
    public static bool Exists(int slot) => FileAccess.FileExists(PathOf(slot));
    public static IReadOnlyList<int> All => _known ??= [.. DirAccess.GetFilesAt(Folder).Select(Slot).Where(s => s >= 0).Select(s => (Slot: s, When: Changed(s))).OrderByDescending(s => s.When).ThenByDescending(s => s.Slot).Select(s => s.Slot)];
    public static int Next => All.DefaultIfEmpty(-1).Max() + 1;
    public static void Look() => _known = null;
    private static int Slot(string file) => file.StartsWith("Save", StringComparison.Ordinal) && file.EndsWith(".cfg", StringComparison.Ordinal) && int.TryParse(file.AsSpan(4, file.Length - 8), System.Globalization.NumberStyles.None, null, out int slot) ? slot : -1;
    public static ulong Changed(int slot) => FileAccess.GetModifiedTime(PathOf(slot));

    public static SavedGame? Load(int slot)
    {
        using var file = new ConfigFile();
        if (!Exists(slot) || file.Load(PathOf(slot)) != Error.Ok || !file.HasSection("variables")) return null;
        var game = new SavedGame
        {
            Name = file.GetValue("game", "name", "").AsString(), When = file.GetValue("game", "when", 0).AsInt64(),
            Played = file.GetValue("game", "played", 0.0).AsDouble(), Chapter = file.GetValue("game", "chapter", 0).AsInt32(), Finished = file.GetValue("game", "finished", false).AsBool()
        };
        foreach (string name in file.GetSectionKeys("variables")) game.Cells[name] = file.GetValue("variables", name).AsInt32Array();
        if (file.HasSection("facts"))
            foreach (string name in file.GetSectionKeys("facts")) game.Facts[name] = file.GetValue("facts", name).AsSingle();
        if (file.HasSection("agent_venom")) game.Growth = file.GetSectionKeys("agent_venom").ToDictionary(k => k, k => file.GetValue("agent_venom", k, 0).AsInt32());
        return game;
    }

    public bool Store(int slot)
    {
        using var file = new ConfigFile();
        if (Name.Length > 0) file.SetValue("game", "name", Name);
        file.SetValue("game", "when", When);
        file.SetValue("game", "played", Played);
        file.SetValue("game", "chapter", Chapter);
        file.SetValue("game", "finished", Finished);
        foreach (var (name, cells) in Cells) file.SetValue("variables", name, cells);
        foreach (var (name, value) in Facts) file.SetValue("facts", name, value);
        foreach (var (name, value) in Growth ?? []) file.SetValue("agent_venom", name, value);
        Look();
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        string path = PathOf(slot);
        if (file.Save(path + ".new") != Error.Ok) return false;
        if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(path);
        return DirAccess.RenameAbsolute(path + ".new", path) == Error.Ok;
    }
}
