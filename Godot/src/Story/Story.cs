using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story : Node3D
{
    internal const string Arena = "CITY_ARENA";

    private CityWorld _city = null!;
    private GameAssets _assets = null!;
    private readonly ScriptLibrary _library = new();
    private ScriptMachine _machine = null!;
    private Missions _missions = null!;
    private ScriptModule? _arena;
    private StoryHero _hero = null!;
    private readonly StoryController _controller = new();
    private readonly List<StoryEntity> _entities = [];
    private readonly List<StoryTrigger> _triggers = [];
    private readonly List<StoryTracker> _trackers = [];
    private readonly Dictionary<string, float> _facts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Random _random = new();
    private Neighborhoods? _hoods;
    private double _now;

    internal ScriptMachine Machine => _machine;
    internal Missions Missions => _missions;
    internal CityWorld City => _city;
    internal GameAssets Assets => _assets;
    internal StoryHero Hero => _hero;
    internal CombatHud? Hud => _city.Hud;
    internal IReadOnlyList<StoryTracker> Trackers => _trackers;
    internal IEnumerable<Frontend.EnemyBar> Bars()
    {
        foreach (var tracker in _trackers)
        {
            if (tracker is not { Gone: false, HealthShown: true, Target.Valid: true }) continue;
            if (tracker.Target is StoryPerson { Person: { Hidden: false } person })
            {
                if (person.Fight.Stance is not (Combat.Stance.Eaten or Combat.Stance.Cuffed)) yield return Traffic.CityLife.Bar(person);
                continue;
            }
            var place = GameSpace.ToGodot(tracker.Target.Place);
            float most = tracker.Target.Number("MAX_HIT_POINTS");
            yield return new Frontend.EnemyBar(place + Vector3.Up * 0.3f, place, most > 0f ? Math.Clamp(tracker.Target.Number("HIT_POINTS") / most, 0f, 1f) : 1f, false, 0f);
        }
    }
    private readonly List<StoryAlarm> _alarms = [];
    internal IReadOnlyList<StoryAlarm> Alarms => _alarms;
    public bool Playing { get; private set; }
    public string LastEvent { get; private set; } = "";

    internal static Story? Create(CityWorld city, GameAssets assets)
    {
        if (!assets.TryGet("game://packs/pc/GAME.PCPACK", out var game) || !assets.TryGet($"game://packs/pc/{Arena}.PCPACK", out var arena)) return null;
        GameEntry? One(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name));
        if (One(game, 42, "MASTER") is not { } saved || One(game, 43, "MASTER") is not { } shared || One(arena, 15, Arena) == null) return null;
        var story = new Story { Name = "Story", ProcessMode = ProcessModeEnum.Always, ProcessPhysicsPriority = -5, _city = city, _assets = assets };
        story._machine = new ScriptMachine(new ScriptVariables(shared.ReadBytes(1 << 20)), new ScriptVariables(saved.ReadBytes(1 << 20)));
        story._machine.Fixture = (_, name) => name == "CONTROLLER_1" ? story._controller : null;
        story._hero = new StoryHero(() => city.ActiveHero) { Name = "HERO" };
        story._hero.Tongue.Team = () => GameAssets.Hash(story.Beastly ? "VENOM" : "SPIDERMAN");
        story.Lead = story._hero;
        story._hoods = Neighborhoods.Load(assets);
        story._missions = new Missions(story);
        story._missions.Started += story.HuntBegins;
        story._missions.Ended += _ =>
        {
            story.HuntEnds();
            story.Changed();
        };
        story.AddWorld();
        story.AddThings();
        story.AddTexts();
        story.AddMaths();
        story.AddWalls();
        story.AddInteractions();
        story.AddTubes();
        story.AddDecals();
        return story;
    }

    private void First(GameEntry game)
    {
        Array.Clear(_machine.Saved.Cells);
        Array.Clear(_machine.Shared.Cells);
        foreach (string name in new[] { "INIT_GV", "INIT_SV" })
            if (Load(game, name) is { } first)
            {
                _machine.Advance(0f);
                _machine.Unload(first);
            }
    }

    internal ScriptFile? Read(GameEntry pack, string name)
    {
        if (pack.Children.FirstOrDefault(e => e.Type == 15 && e.Hash == GameAssets.Hash(name)) is not { } entry) return null;
        return new ScriptFile(name.ToUpperInvariant(), entry.ReadBytes(1 << 22), _assets.Mount.HashNames, _library.Find);
    }

    internal ScriptModule? Load(GameEntry pack, string name, object? mission = null) => Read(pack, name) is { } file ? _machine.Load(file, mission) : null;

    internal float Var(string name, int index = 0) => (name.StartsWith("gv_") ? _machine.Saved : _machine.Shared).Has(name)
        ? (name.StartsWith("gv_") ? _machine.Saved : _machine.Shared)[name, index] : _machine.Saved.Has(name) ? _machine.Saved[name, index] : 0f;

    internal void SetVar(string name, float value, int index = 0)
    {
        var table = _machine.Saved.Has(name) ? _machine.Saved : _machine.Shared;
        table[name, index] = value;
    }

    public float Variable(string name) => Var(name);
    public void SetVariable(string name, float value) => SetVar(name, value);
    public float Variable(string name, int index) => Var(name, index);
    public void SetVarAt(string name, int index, float value) => SetVar(name, value, index);
    public string Suit() => _city.HeroPack;

    internal float Fact(string name) => _facts.GetValueOrDefault(name);

    internal void SetPlaying(bool playing)
    {
        Playing = playing;
        if (playing)
        {
            Wake();
        }
        else SpiderMan.Deaf = false;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Echoes)
        {
            EchoOn(delta);
            return;
        }
        if (!Playing || !_city.Loaded || _city.ActiveHero == null) return;
        if (_screen == null && Hud is { } hud) _screen = StoryHud.Attach(_city, this, hud, hud.Assets);
        bool held = Hud?.Holding == true;
        if (GetTree().Paused && !held) return;
        float step = held ? 0f : (float)delta;
        _now += step;
        Played += step;
        Embody();
        Fence();
        if (!held)
        {
            if (!_stopped) Watch();
            Buttons();
            _missions.Advance(step);
            AdvanceCars();
            FeelWeb();
            if (!_stopped) Soak();
        }
        _turns++;
        MeetMates();
        _machine.Advance(step);
        AdvanceDuel();
        KeepTogether(step);
        if (_stage != null) PlayScene(Hud?.Holding == true ? 0f : step);
        Sweep();
        Turn(step);
        AdvanceCredits(step);
        if (!held) Interact(step);
        Hear(step);
        KeepUp(step);
    }

    private void Watch()
    {
        for (int i = 0; i < _triggers.Count; ++i)
        {
            var trigger = _triggers[i];
            if (trigger.Gone || !trigger.Active) continue;
            IEnumerable<StoryEntity> who = trigger.Anybody ? People.Where(p => p != trigger.Around).Prepend<StoryEntity>(_hero).Concat(Racing ? [] : _mates) : Racing ? [_hero] : [_hero, .. _mates];
            bool? enters = null;
            if (trigger.Again)
            {
                trigger.Inside.RemoveWhere(e => !e.Valid);
                foreach (var one in who)
                {
                    if (!one.Valid) continue;
                    bool inside = trigger.Holds(one.Place);
                    if (inside == trigger.Inside.Contains(one)) continue;
                    if (inside) trigger.Inside.Add(one);
                    else trigger.Inside.Remove(one);
                    (trigger.Last, enters) = (one is StoryMate ? _hero : one, inside);
                    break;
                }
            }
            else if (who.FirstOrDefault(e => e.Valid && trigger.Holds(e.Place)) is { } first)
            {
                trigger.Last = first is StoryMate ? _hero : first;
                if (trigger.Inside.Count == 0) enters = trigger.Inside.Add(first);
            }
            else if (trigger.Inside.Count > 0)
            {
                trigger.Inside.Clear();
                enters = false;
            }
            if (enters is { } way) _machine.Raise(way ? "trigger::ENTER" : "trigger::LEAVE", trigger);
        }
    }

    private static readonly (string Name, Func<bool> Held)[] Pad =
    [
        ("SQUARE", () => Told(Key.Q, JoyButton.X)), ("CIRCLE", () => Told(Key.F, JoyButton.B)), ("TRIANGLE", () => Told(Key.E, JoyButton.Y)),
        ("R2", () => !Frontend.ChatBox.Writes && Binds.Down(Key.C) || Binds.Down(JoyAxis.TriggerRight)), ("L2", () => !Frontend.ChatBox.Writes && Binds.Down(Key.V) || Binds.Down(JoyAxis.TriggerLeft)),
        ("X", () => Told(Key.Space, JoyButton.A)), ("L1", () => Pads.Pressed(JoyButton.LeftShoulder)), ("R1", () => Pads.Pressed(JoyButton.RightShoulder)),
        ("START", () => Pads.Pressed(JoyButton.Start)), ("SELECT", () => Told(Key.M, JoyButton.Back)),
        ("LEFT", () => Pads.Pressed(JoyButton.DpadLeft) || Pads.Left.X <= -0.5f), ("RIGHT", () => Pads.Pressed(JoyButton.DpadRight) || Pads.Left.X >= 0.5f),
        ("UP", () => Pads.Pressed(JoyButton.DpadUp) || Pads.Left.Y <= -0.5f), ("DOWN", () => Pads.Pressed(JoyButton.DpadDown) || Pads.Left.Y >= 0.5f),
        ("LSTICK_LEFT", () => Pads.Left.X <= -0.5f), ("LSTICK_RIGHT", () => Pads.Left.X >= 0.5f), ("LSTICK_UP", () => Pads.Left.Y <= -0.5f), ("LSTICK_DOWN", () => Pads.Left.Y >= 0.5f),
        ("RSTICK_LEFT", () => Pads.Right.X <= -0.5f), ("RSTICK_RIGHT", () => Pads.Right.X >= 0.5f), ("RSTICK_UP", () => Pads.Right.Y <= -0.5f), ("RSTICK_DOWN", () => Pads.Right.Y >= 0.5f)
    ];
    private const int SharedButtons = 5;
    private readonly bool[] _down = new bool[Pad.Length];

    private bool IsDown(int i) => Pad[i].Held() || Pad[i].Name == "R2" && _city.Hero?.Controls.Swing > 0 || Pad[i].Name == "L2" && _city.Hero?.Controls.Shot > 0;

    private static bool Told(Key key, JoyButton button) => !Frontend.ChatBox.Writes && Binds.Down(key) || Binds.Down(button);

    private void Buttons()
    {
        for (int i = 0; i < Pad.Length; ++i)
        {
            bool down = IsDown(i);
            if (down != _down[i]) _machine.Raise($"script_controller::{Pad[i].Name}_{(down ? "PRESSED" : "RELEASED")}", _controller);
            _down[i] = down;
        }
    }

    public void Press(string button) => _machine.Raise($"script_controller::{button}_PRESSED", _controller);
    public void Raise(string name) => _machine.Raise(name);
    public void RaiseOn(string who, string name) => _machine.Raise(name, People.FirstOrDefault(p => p.Name.Equals(who, StringComparison.OrdinalIgnoreCase)));
    public string MissionName => Echoes ? _echoMission : _missions.Current?.Script ?? "";
    public string[] Missed() => [.. _machine.Missed];
    public string[] Threads() => _machine.Modules.SelectMany(m => m.Instances.Values.SelectMany(l => l.SelectMany(i => i.Threads.Select(t => $"{t.Where} of {t.Entry.Name}")))).ToArray();
    public string[] Sounding() => _sounds.Where(s => s.Status == 2).Select(s => s.Name).ToArray();
    public string[] Things() => _entities.Where(e => e.Valid).Select(e => $"{e.Name} {e.File} {e.Place}").ToArray();

    public Godot.Collections.Array<Godot.Collections.Dictionary> Persons() => [.. People.Select(p => new Godot.Collections.Dictionary
    {
        ["name"] = p.Name, ["machine"] = p.Machine, ["state"] = p.Fight.Mind?.State ?? "", ["stance"] = p.Fight.Stance.ToString(), ["clip"] = p.Fight.Move?.State ?? "",
        ["health"] = p.Fight.Health.Points, ["most"] = p.Fight.Health.Most, ["place"] = GameSpace.ToGodot(p.Place), ["team"] = p.Fight.Team, ["asleep"] = p.Fight.Asleep,
        ["hidden"] = p.Person.Hidden, ["finished"] = p.Fight.Finished, ["extra"] = p.Fight.Mind?.Charge ?? "", ["errand"] = p.Fight.Mind?.Errand is { } errand ? GameSpace.ToGodot(errand) : Vector3.Zero
    })];

    public string Only { get => _missions.Only ?? ""; set => _missions.Only = value == "" ? null : value; }
    public string[] Why(string script) => [.. _missions.Why(script)];

    public Vector3[] Marks() => [.. _trackers.Where(t => !t.Gone && (t.Pointed || t.Mapped) && t.Target.Valid).OrderByDescending(t => t.Pointed).Select(t => GameSpace.ToGodot(t.Target.Place))];

    public bool Strike(string name, float damage, string reaction = "Wounded_Upper")
    {
        if (People.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } person) return false;
        return person.Person.Hit(new Combat.Blow(damage, Combat.Harm.Directed, person.Place - _hero.Place, reaction, ByHero: true));
    }

    public string[] Lacks() => [.. _library.Links.Where(l => l.Action == null).Select(l => l.Name).Order()];

    public string Skills(string name)
    {
        if (People.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } person) return "nobody";
        var moves = person.Fight.Moves;
        return string.Join("\n", moves.Chains.Select(c => $"{c.Name} w{c.Weight} {c.Near}-{c.Far} from {c.From} pause {c.Pause}: " + string.Join(", ", c.Hits.Select(h => $"{h.Name}({moves.Kind(h.Name).Count}) {h.Approach} {h.Style} dmg {h.Damage} arms {string.Join('+', h.Arms)} marks {string.Join(' ', moves.Kind(h.Name).SelectMany(m => m.Signals).Select(x => $"{x.Type}@{x.Time:0.00}"))}")))) +
            "\ngaits: " + moves.Gaits + $"\nfrom {person.Person.Body.Pack}: {moves.States}" +
            "\narms: " + string.Join(", ", person.Person.Body.Arms.Select((a, i) => $"{a.Name} in {a.Bone}, damage {a.Damage}, spread {a.Spread}, {a.Flash.Name}/{a.Struck.Name}/{a.Glance.Name}, from {person.Person.Body.Muzzle(i)}"));
    }

    public string Rules(string name, string state) =>
        People.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } person ? person.Fight.Moves.Rules.Tell(state) : "nobody";

    public bool Bring(string pack, string path, string name, Vector3 at, string machine = "")
    {
        if (!_packs.Contains(pack.ToUpperInvariant())) _packs.Add(pack.ToUpperInvariant());
        if (Create(null, pack + ':' + path, name) is not StoryPerson person) return false;
        person.Place = GameSpace.ToGodot(at);
        if (machine != "") Run(person, machine);
        return true;
    }

    public bool Toss(string name, Vector3 at, Vector3 speed)
    {
        if (FindEntity(name) is not { Valid: true, Body: not null } thing) return false;
        if (thing is StoryCar car)
        {
            car.Life.Hang(car.Ride, new Transform3D(car.Pose.Basis, GameSpace.ToGodot(at)));
            car.Throw(GameSpace.ToGodot(speed), 1f, 0.5f);
            return true;
        }
        thing.Pose = new Transform3D(thing.Pose.Basis, GameSpace.ToGodot(at));
        Fly(thing, GameSpace.ToGodot(speed), Vector3.Zero, 1f);
        return true;
    }

    public bool Web(string name)
    {
        if (People.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } person) return false;
        return person.Fight.Suffer(new Combat.Blow(10f, Combat.Harm.Web, person.Place - _hero.Place, "Fd_Web_Tie_By_Spider", ByHero: true,
            By: _city.ActiveHero?.Repertoire.FirstOrDefault(a => a.Name == "Fd_Web_Tie")));
    }

    public bool TieUp(string name)
    {
        if (People.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } person || person.Fight.Finished) return false;
        person.Fight.Subdue();
        return true;
    }

    private void Sweep()
    {
        if (_entities.Exists(Over))
            foreach (var gone in _entities.FindAll(Over))
                if (_entities.Remove(gone))
                {
                    Retire(gone);
                    _machine.Forget(gone);
                }
        _triggers.RemoveAll(t =>
        {
            if (!t.Gone) return false;
            _machine.Forget(t);
            return true;
        });
        _trackers.RemoveAll(t =>
        {
            if (!t.Gone && t.Target.Valid) return false;
            _machine.Forget(t);
            return true;
        });
    }

    private static bool Over(StoryEntity thing) => thing.Gone || thing is StoryPerson { Valid: false };

    private void Retire(StoryEntity thing)
    {
        if (thing.Own is not { } own) return;
        thing.Own = null;
        _machine.Dismiss(own);
        foreach (var child in _entities.Where(e => e.Parent == thing && e.Owner == own.Module).ToArray()) child.Destroy();
        Leave(own.Module);
    }

    private void Leave(ScriptModule role)
    {
        if (role.Gone || _entities.Exists(e => e.Own?.Module == role) || _items.Values.Any(i => i?.Act.Module == role)) return;
        Unload(role, true);
    }

    internal void Unload(ScriptModule module, bool quiet = false)
    {
        _machine.Unload(module, quiet);
        foreach (var entity in _entities.Where(e => e.Owner == module)) entity.Destroy();
        foreach (var (thing, node) in _borrowed.Where(b => b.Key.Asker == module).ToArray())
        {
            _borrowed.Remove(thing);
            _entities.Remove(thing);
            _machine.Forget(thing);
            _city.Renew(node);
        }
        foreach (var trigger in _triggers.Where(t => t.Owner == module)) trigger.Gone = true;
        foreach (var tracker in _trackers.Where(t => t.Owner == module)) tracker.Gone = true;
        foreach (var alarm in _alarms.Where(a => a.Owner == module).ToArray()) Calm(alarm);
        foreach (string pack in _bringers.Where(b => b.Value == module).Select(b => b.Key).ToArray())
        {
            _bringers.Remove(pack);
            _packs.Remove(pack);
            if (Pack(pack) is { } file) _city.Life?.ReleasePeople(file);
        }
        foreach (var stranger in _strangers.Values.Concat<StoryEntity>(_passers.Values)) _machine.Forget(stranger);
        _strangers.Clear();
        _passers.Clear();
        Silence(module);
        Raze(module);
        Sweep();
        _shortcuts.RemoveAll(static s => s.Owner.Gone);
        if (quiet) return;
        Dry();
        _machine.Collect();
    }

    public override void _ExitTree()
    {
        KeepRoam();
        Evolution.Mine.LetGo(Changed);
        Playing = false;
        Mixer.Reset();
    }
}
