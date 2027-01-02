using Godot;
using SpiderBrowser.Player;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed record TokenSite(int Id, int Type, int Course, Vector3 Position, string Label)
{
    internal Node3D Icon = null!;
    internal bool Pickup => Type <= 2;
}

public partial class TokenGame : Node3D
{
    internal const string SavePath = "user://nyc_tokens.cfg";
    private const float Touch = 1.75f, Turning = CityWorld.TokenRange + 10f;
    private GameAssets _assets = null!;
    private GameEntry _source = null!;
    private SpiderMan _hero = null!;
    private TokenSite[] _sites = [];
    private Dictionary<int, Course> _tricks = [], _storm = [];
    private readonly Dictionary<int, float> _best = [];
    private readonly HashSet<int> _found = [];
    private readonly int[] _totals = new int[3], _counts = new int[3];
    private readonly AudioStreamPlayer _pickup = new(), _checkpoint = new(), _beep = new();
    private bool _playing, _temporary;
    private float _angle, _notice;
    private int _category, _wins;
    private Vector3 _previous;
    private TokenSite? _near, _tracked;
    public int Collected => _found.Count;
    public int RaceCount => _tricks.Count;
    public int Challenges => _storm.Count;
    public int StormWins => _wins;
    public int Medals => _best.Count;

    internal Story.Story? Script { get; set; }
    private readonly bool[] _enabled = new bool[16];
    private TokenSite? _inside;
    private float _look;

    internal void Forget() => _temporary = true;

    internal void Quiet()
    {
        Array.Clear(_enabled);
        _look = 0f;
    }

    internal void Enable(int type, bool on)
    {
        if ((uint)type >= _enabled.Length) return;
        _enabled[type] = on;
        _look = 0f;
    }

    internal int IndexOf(int type, int course) => _sites.FirstOrDefault(s => s.Type == type && s.Course == course)?.Id ?? -1;
    internal Vector3? PlaceOf(int type, int course) => _sites.FirstOrDefault(s => s.Type == type && s.Course == course)?.Position;
    internal int TotalOf(int type) => _sites.Count(s => s.Type == type);
    private bool Has(TokenSite site) => Script != null ? Script.Var("gv_token_collected", site.Id) != 0f : _found.Contains(site.Id);

    private static readonly string[] Metals = ["bronze", "silver", "gold", "ultimate"];

    internal IEnumerable<(int Type, Vector3 Place, int Medal)> Destinations(bool venom)
    {
        foreach (var site in _sites)
        {
            if (site.Type is not (4 or 5 or 6 or 8) || Beyond(site) || !(Script != null ? _enabled[site.Type] && !Has(site) : site.Icon.Visible)) continue;
            int medal = 0;
            if (site.Type is 4 or 5)
                medal = Script == null ? _tricks.GetValueOrDefault(site.Course)?.Medal(_best.GetValueOrDefault(site.Course)) ?? 0
                    : Array.FindLastIndex(Metals, m => Script.Var($"gv_{(venom ? "venom_" : "")}trick_marker_{m}_medal_status", site.Course) == 1f) + 1;
            yield return (site.Type, site.Icon.Position, medal);
        }
    }

    private void Follow(Story.Story script, float dt)
    {
        if ((_look -= dt) <= 0f)
        {
            _look = 0.25f;
            foreach (var site in _sites) site.Icon.Visible = _enabled[site.Type] && !Beyond(site) && script.Var("gv_token_collected", site.Id) == 0f;
        }
        var here = Center;
        var last = here.DistanceSquaredTo(_previous) > 100f ? here : _previous;
        _previous = here;
        _angle = (_angle + Mathf.Tau * dt) % Mathf.Tau;
        var mates = MateMoves();
        TokenSite? inside = null, theirs = null;
        foreach (var site in _sites)
        {
            if (!site.Icon.Visible) continue;
            bool reached = Touched(mates, site.Position);
            if (!reached && site.Position.DistanceSquaredTo(here) > Turning * Turning) continue;
            site.Icon.Rotation = new Vector3(0f, _angle, 0f);
            bool own = Touches(site.Position, Touch, last, here);
            if (!own && !reached) continue;
            if (!site.Pickup)
            {
                if (own) inside ??= site;
                else theirs ??= site;
                continue;
            }
            site.Icon.Visible = false;
            if (_pickup.Stream != null) _pickup.Play();
            Burst(site.Position, new Color("ffe580"));
            script.TokenFound(site.Type, site.Id, TotalOf(site.Type), site.Label);
        }
        inside ??= theirs;
        if (inside == _inside) return;
        if (_inside != null) script.TokenLeft();
        _inside = inside;
        if (inside != null) script.TokenEntered(inside.Type, inside.Course, inside.Label);
    }

    internal void Setup(GameAssets assets, GameEntry source, IEnumerable<TokenSite> sites, bool fresh, bool temporary)
    {
        _assets = assets;
        _source = source;
        (_tricks, _storm) = CityCourses.Read(assets);
        _sites = sites.ToArray();
        _temporary = temporary || OS.GetCmdlineUserArgs().Contains("--fresh-tokens");
        using var save = new ConfigFile();
        if (!_temporary && !fresh && save.Load(SavePath) == Error.Ok)
        {
            _wins = Math.Clamp(save.GetValue("storm", "wins", 0).AsInt32(), 0, 5);
            foreach (var race in _tricks.Values)
            {
                float time = save.GetValue("times", race.Id.ToString(), 0f).AsSingle();
                if (race.Medal(time) > 0) _best[race.Id] = time;
            }
        }
        foreach (var site in _sites)
        {
            site.Icon = new Node3D { Name = $"Site_{site.Id}", Position = site.Position };
            AddChild(site.Icon);
            if (!site.Pickup) continue;
            _totals[site.Type]++;
            if (save.GetValue("tokens", site.Id.ToString(), false).AsBool() && _found.Add(site.Id))
                _counts[site.Type]++;
        }
        if (_wins == 0 && _storm.TryGetValue(0, out var intro))
            foreach (var site in _sites.Where(s => s.Type == 8))
                site.Icon.Position = intro.Spawn + Vector3.Up * 0.41f;
        Refresh();
        Sound(_pickup, "Pickup", "STREAMS_SFX", "Token_SFX");
        Sound(_checkpoint, "Waypoint", "STREAMS_SFX", "FX_RaceWaypoint");
        Sound(_beep, "Countdown", "CITY_ARENA", "FE_TAM_COUNTDOWN");
    }

    private void Sound(AudioStreamPlayer player, string node, string bank, string sample)
    {
        player.Name = node;
        player.Stream = MenuAudio.Read(_assets.Mount, bank, sample);
        player.Bus = Story.Mixer.For("SFX");
        AddChild(Story.Mixer.Join(player));
    }

    internal void SetVolume(float gain)
    {
        foreach (var (player, sample) in new[] { (_pickup, "Token_SFX"), (_checkpoint, "FX_RaceWaypoint"), (_beep, "FE_TAM_COUNTDOWN") })
            player.VolumeLinear = Math.Max(0.00001f, gain * Story.SoundBanks.Of(_assets).About(sample).Volume);
    }

    private void Save()
    {
        if (_temporary) return;
        using var save = new ConfigFile();
        save.SetValue("storm", "wins", _wins);
        foreach (int id in _found) save.SetValue("tokens", id.ToString(), true);
        foreach (var (id, time) in _best) save.SetValue("times", id.ToString(), time);
        if (save.Save(SavePath) != Error.Ok) GD.PushWarning("Could not save NYC token progress.");
    }

    internal void AddIcons(int type, ArrayMesh mesh)
    {
        foreach (var site in _sites.Where(s => s.Type == type))
            site.Icon.AddChild(new MeshInstance3D { Mesh = mesh, VisibilityRangeEnd = CityWorld.TokenRange,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    internal void Bind(SpiderMan hero)
    {
        _hero = hero;
        Upgrade();
        if (Script != null) _look = 0f;
        else Refresh();
    }

    private bool Beyond(TokenSite site) => _hero is Sable or Rhino or Wolverine or Beetle or Electro or Boomerang or Shocker or ShieldAgent or Officer or Mercenary or Gangster or HighRoller or HumanTorch or Octopus && site.Type is 4 or 5 or 8;

    private void Upgrade()
    {
        if (Script == null) _hero.Swing.SpeedLevel = Math.Min(3, _wins);
    }

    internal void SetPlaying(bool enabled)
    {
        _playing = enabled;
        if (!enabled) StopRace();
        _previous = Center;
        _near = null;
        _notice = 0;
        Refresh();
    }

    private Vector3 Center => _hero.GlobalPosition + Vector3.Up * 0.81f;
    private int TierWins(int tier) => _best.Keys.Count(id => _tricks[id].Tier == tier);
    private bool CanChallenge => _storm.ContainsKey(_wins) && (_wins == 0 || TierWins(_wins-1) >= 5);
    private Course? At(TokenSite site) => site.Type == 8 ? _storm.GetValueOrDefault(_wins) : _tricks.GetValueOrDefault(site.Course);

    private void Refresh()
    {
        if (Follows) return;
        if (Script != null)
        {
            (_look, _inside) = (0f, null);
            return;
        }
        foreach (var site in _sites)
        {
            if (site.Type == 8 && _wins > 0) site.Icon.Position = site.Position;
            site.Icon.Visible = !_playing || (_race == null && !Beyond(site) && site.Type switch
            {
                <= 2 => !_found.Contains(site.Id),
                4 => At(site) is { } race && race.Tier <= Math.Max(0, _wins-1),
                8 => CanChallenge,
                _ => false
            });
        }
        if (_tracked?.Icon.Visible == false) _tracked = null;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_playing) return;
        if (!IsVisibleInTree())
        {
            StopRace();
            _near = null;
            _previous = Center;
            return;
        }
        float dt = (float)delta;
        if (Follows)
        {
            FollowOn(dt);
            return;
        }
        if (Script != null)
        {
            Follow(Script, dt);
            return;
        }
        Vector3 here = Center;
        Vector3 last = here.DistanceSquaredTo(_previous) > 100f ? here : _previous;
        _previous = here;
        var mates = MateMoves();
        if (_race != null)
        {
            RaceStep(last, here, dt);
            return;
        }
        _notice = Math.Max(0, _notice - dt);
        _near = null;
        _angle = (_angle + Mathf.Tau * dt) % Mathf.Tau;
        foreach (var site in _sites)
        {
            if (!site.Icon.Visible) continue;
            Vector3 at = site.Icon.Position;
            float d = at.DistanceSquaredTo(here);
            bool reached = site.Pickup && Touched(mates, at);
            if (d > Turning * Turning && !reached) continue;
            site.Icon.Rotation = new Vector3(0, _angle, 0);
            if (!site.Pickup)
            {
                if (d <= Touch * Touch) _near = site;
                continue;
            }
            if (!reached && (d > 144 || !Touches(at, Touch, last, here)) || !_found.Add(site.Id)) continue;
            site.Icon.Visible = false;
            _category = site.Type;
            _counts[_category]++;
            _notice = 1.5f;
            if (_pickup.Stream != null) _pickup.Play();
            Burst(at, new Color("ffe580"));
            Save();
        }
    }

    private static bool Touches(Vector3 at, float radius, Vector3 from, Vector3 to)
    {
        Vector3 v = to - from;
        float t = v.IsZeroApprox() ? 0 : Math.Clamp((at - from).Dot(v) / v.LengthSquared(), 0, 1);
        return at.DistanceSquaredTo(from + t * v) <= radius * radius;
    }

    private Course? _race;
    private float _elapsed, _countdown;
    private int _gate, _grade;
    private bool _result, _jumped, _newBest;
    private Node3D? _marker, _rival;
    private int _rivalIndex;
    public int GateIndex => _gate;
    public int CurrentGate => _race != null && !_result && _gate < _race.Gates.Length ? (int)_race.Gates[_gate].Kind : 0;
    public bool Racing => _race != null;
    public bool Finished => _result;
    public int Grade => _grade;
    public float RaceTime => _elapsed;

    internal bool Command(string input)
    {
        if (Follows)
        {
            if (!_playing || input == "accept" && _near == null && !(_race != null && _result) || input != "accept" && _race == null) return false;
            _shared?.Order(input, _near?.Id ?? -1);
            return true;
        }
        if (!_playing || Script != null) return false;
        if (_race == null)
        {
            if (input != "accept" || _near == null || At(_near) is not { } race) return false;
            Start(race);
        }
        else if (input == "cancel" || (input == "decline" && _result)) StopRace();
        else if (input == "retry" || (input == "accept" && _result)) Start(_race);
        else return false;
        return true;
    }

    private void ClearMarkers()
    {
        foreach (var old in new[] { _marker, _rival })
        {
            if (old == null) continue;
            old.QueueFree();
            RemoveChild(old);
        }
        _marker = _rival = null;
    }

    private int _races;

    private void Start(Course race)
    {
        _races = (_races + 1) % 250;
        ClearMarkers();
        _near = _tracked = null;
        _race = race;
        _notice = _elapsed = 0;
        _result = _jumped = _newBest = false;
        _grade = _gate = 0;
        _mateGates.Clear();
        (_duel, _champion) = (-1, null);
        _countdown = 2;
        _hero.RaceLocked = true;
        var spawn = race.Spawn;
        if (Follows && (race.Gates[0].Center - spawn).Slide(Vector3.Up) is var way && !way.IsZeroApprox())
        {
            var side = spawn + way.Normalized().Cross(Vector3.Up) * Aside;
            if (_hero.Ray(side + Vector3.Up, side + Vector3.Down * 1.5f) != null) spawn = side;
        }
        _hero.RaceStart(spawn, race.Gates[0].Center);
        _previous = Center;
        Refresh();
        ShowGate();
        if (race.Storm) SpawnRival(race);
        if (_beep.Stream != null) _beep.Play();
    }

    private void StopRace()
    {
        if (_race == null) return;
        ClearMarkers();
        _race = null;
        (_duel, _champion) = (-1, null);
        _result = false;
        _hero.RaceLocked = false;
        _previous = Center;
        Refresh();
    }

    internal void WallJump(Vector3 center)
    {
        if (Follows && _race == null)
        {
            _shared?.Press(100);
            return;
        }
        if (_race == null || _countdown > 0 || _result || _gate >= _race.Gates.Length) return;
        Gate g = _race.Gates[_gate];
        _jumped = g.Kind == GateKind.WallJump && center.DistanceTo(g.Center) <= g.Radius;
    }

    private bool Passed(Gate g, Vector3 from, Vector3 to, SpiderMan who)
    {
        if (g.Kind == GateKind.Hoop)
        {
            float a = (from - g.Center).Dot(g.Normal), b = (to - g.Center).Dot(g.Normal);
            return a != b && a*b <= 0 && from.Lerp(to, a/(a-b)).DistanceTo(g.Center) <= g.Radius;
        }
        if (g.Kind == GateKind.WallJump) return _jumped;
        if (!Touches(g.Center, g.Radius, from, to)) return false;
        return g.Kind switch
        {
            GateKind.Land or GateKind.Platform => who.Grounded,
            GateKind.Grab => !who.Wall.IsZeroApprox(),
            _ => true
        };
    }

    private void RaceStep(Vector3 last, Vector3 here, float dt)
    {
        if (_result) return;
        if (_countdown > 0)
        {
            float old = _countdown;
            _countdown = Math.Max(0, _countdown - dt);
            if ((int)Math.Ceiling(old) != (int)Math.Ceiling(_countdown) && _beep.Stream != null) _beep.Play();
            if (_countdown <= 0) _hero.RaceLocked = false;
            return;
        }
        _elapsed += dt;
        var race = _race!;
        if (race.Storm ? AdvanceRival(race, dt) : _elapsed > race.Times[3])
        {
            Finish(false);
            return;
        }
        if (!Passed(race.Gates[_gate], last, here, _hero)) return;
        _jumped = false;
        Burst(here, Look?.Flare ?? GateColor(race.Gates[_gate].Kind));
        if (_checkpoint.Stream != null) _checkpoint.Play();
        if (++_gate == race.Gates.Length)
        {
            _champion = 0;
            Finish(true);
        }
        else ShowGate();
    }

    private void Finish(bool won)
    {
        _result = true;
        _hero.RaceLocked = true;
        _hero.ClearInput();
        ClearMarkers();
        if (!won) return;
        var race = _race!;
        if (race.Storm)
        {
            _grade = 1;
            if (race.Id != _wins) return;
            _wins++;
            Upgrade();
        }
        else
        {
            _grade = race.Medal(_elapsed);
            if (_best.TryGetValue(race.Id, out var time) && time <= _elapsed) return;
            _best[race.Id] = _elapsed;
            _newBest = true;
        }
        Save();
    }
}
