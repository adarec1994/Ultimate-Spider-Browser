using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Story;

internal readonly record struct MissionCondition(int Offset, uint Value, uint Flags)
{
    private static float Cell(ScriptVariables table, int offset) => BitConverter.Int32BitsToSingle(table.Cells[offset / 4]);

    public bool Met(ScriptMachine machine)
    {
        float left = Cell((Flags & 0x40) != 0 ? machine.Saved : machine.Shared, Offset);
        float right = (Flags & 0x100) != 0 ? Cell(machine.Shared, (int)Value) : (Flags & 0x80) != 0 ? Cell(machine.Saved, (int)Value) : BitConverter.UInt32BitsToSingle(Value);
        return (Flags & 1) != 0 ? left == right : (Flags & 2) != 0 ? left != right : (Flags & 4) != 0 ? left > right
            : (Flags & 8) != 0 ? left < right : (Flags & 0x10) != 0 ? left >= right : (Flags & 0x20) != 0 && left <= right;
    }

    public bool Waits(ScriptMachine machine)
    {
        string On(bool saved, int at) => (saved ? machine.Saved : machine.Shared).NameOf(at / 4) ?? "";
        return On((Flags & 0x40) != 0, Offset).StartsWith("g_force_pn", StringComparison.OrdinalIgnoreCase) || (Flags & 0x180) != 0 && On((Flags & 0x100) == 0, (int)Value).Equals("g_next_shenani_time", StringComparison.OrdinalIgnoreCase);
    }

    public string Tell(ScriptMachine machine)
    {
        var table = (Flags & 0x40) != 0 ? machine.Saved : machine.Shared;
        string sign = (Flags & 0x3F) switch { 1 => "==", 2 => "!=", 4 => ">", 8 => "<", 0x10 => ">=", _ => "<=" };
        string right = (Flags & 0x100) != 0 ? machine.Shared.NameOf((int)Value / 4) : (Flags & 0x80) != 0 ? machine.Saved.NameOf((int)Value / 4) : $"{BitConverter.UInt32BitsToSingle(Value):0.##}";
        return $"{(Met(machine) ? "" : "NOT ")}{table.NameOf(Offset / 4)} ({Cell(table, Offset):0.##}) {sign} {right}";
    }
}

internal sealed class MissionPlace
{
    public string Name = "", Anchor = "";
    public Transform3D Pose = Transform3D.Identity;
    public uint Flags;
    public int Markers;
    public int FirstText, Texts;
    public MissionCondition[] Conditions = [];
    public bool Placed => (Flags & 1) != 0;
}

internal sealed class MissionEntry
{
    public required MissionTable Table;
    public string Script = "", Title = "";
    public string Before = "", After = "";
    public float Nearest, Farthest;
    public int Priority;
    public uint Flags;
    public MissionPlace[] Places = [];
    public MissionCondition[] Conditions = [];
    public bool Has(uint flag) => (Flags & flag) != 0;
}

internal sealed class MissionTable
{
    public GameEntry Pack { get; }
    public MissionEntry[] Entries { get; }
    public Vector3[] Markers { get; }
    public string[] Texts { get; }

    private readonly byte[] _data;
    private int _at;

    internal MissionTable(GameEntry pack, byte[] data)
    {
        (Pack, _data) = (pack, data);
        int Count(int at) => Int(at) & 0xFFFFFF;
        int markers = Count(20), entries = Count(76);
        Markers = new Vector3[markers];
        for (int i = 0; i < markers; ++i) Markers[i] = new Vector3(Number(88 + 12 * i), Number(92 + 12 * i), Number(96 + 12 * i));
        int first = 88 + 12 * markers + 48 * Count(36) + 4 * Count(60);
        Entries = new MissionEntry[entries];
        _at = first + 52 * entries;
        for (int i = 0; i < entries; ++i)
        {
            int p = first + 52 * i;
            var entry = Entries[i] = new MissionEntry { Table = this, Nearest = Number(p), Farthest = Number(p + 4), Priority = data[p + 32], Flags = (uint)Int(p + 40) };
            entry.Places = new MissionPlace[Int(p + 12) & 0xFFFF];
            _at = _at + 3 & ~3;
            int records = _at;
            _at += 104 * entry.Places.Length;
            for (int j = 0; j < entry.Places.Length; ++j)
            {
                int r = records + 104 * j;
                if (Int(r) != 0x31415926) throw new System.IO.InvalidDataException($"The mission table of {pack.Name} is broken at {r:X}.");
                var place = entry.Places[j] = new MissionPlace { Flags = (uint)Int(r + 84), Markers = data[r + 32], FirstText = Int(r + 68), Texts = Int(r + 72) };
                int m = _at + 15 & ~15;
                Vector3 Row(int k) => new(Number(m + 16 * k), Number(m + 16 * k + 4), Number(m + 16 * k + 8));
                place.Pose = new Transform3D(new Basis(Row(0), Row(1), Row(2)), Row(3));
                _at = m + 64;
                if ((place.Flags & 6) != 0) place.Anchor = Text();
                if ((place.Flags & 8) != 0) place.Name = Text();
                place.Conditions = Conditions(Int(r + 92) & 0xFFFF);
            }
            entry.Conditions = Conditions(Int(p + 20) & 0xFFFF);
            (entry.Script, entry.Title) = (Text(), Text());
            (entry.Before, entry.After) = (Text(), Text());
        }
        _at = _at + 15 & ~15;
        Texts = new string[Count(60)];
        for (int i = 0; i < Texts.Length; ++i) Texts[i] = Text();
        _data = [];
    }

    private int Int(int at) => BitConverter.ToInt32(_data, at);
    private float Number(int at) => BitConverter.ToSingle(_data, at);

    private string Text()
    {
        _at = _at + 3 & ~3;
        int size = Int(_at);
        string text = Encoding.Latin1.GetString(_data, _at + 4, size).Split('\0')[0];
        _at = _at + 4 + size + 3 & ~3;
        return text;
    }

    private MissionCondition[] Conditions(int count)
    {
        _at = _at + 3 & ~3;
        var made = new MissionCondition[count];
        for (int i = 0; i < count; ++i, _at += 12) made[i] = new(Int(_at), (uint)Int(_at + 4), (uint)Int(_at + 8));
        return made;
    }
}

internal sealed class Mission
{
    public required MissionEntry Entry { get; init; }
    public required MissionPlace Where { get; init; }
    public required Transform3D Pose { get; set; }
    public ScriptModule? Module { get; set; }
    public StoryList<string> Strings { get; } = new();
    public string Script => Entry.Script;
    public string Name => Where.Name;
    public Vector3 Place => Pose.Origin;
    public Vector3 Marker(int index) => index >= 0 && index < Where.Markers && index < Entry.Table.Markers.Length ? Entry.Table.Markers[index] : Vector3.Zero;
}

internal sealed class Missions
{
    private const float Reach = 200f;
    private static readonly string[] Clearing = ["kill_shenanigans()", "clear_all_scripts()"];
    private readonly Story _story;
    private readonly MissionTable? _main;
    private readonly Dictionary<string, MissionTable?> _tables = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _near = [], _recent = [];
    private readonly List<Mission> _candidates = [];
    private readonly HashSet<string> _broken = new(StringComparer.OrdinalIgnoreCase);
    private readonly Random _random = new();
    private int _turn, _clock, _seconds;
    private float _clockPart, _realPart;
    private bool _leave;
    private Mission? _next, _shown;

    public Mission? Current { get; private set; }
    public bool Active => Current != null;
    public bool Loading => _next != null;
    public bool Locked { get; set; }
    public string? Only { get; set; }
    public event Action<Mission>? Started, Ended;

    internal Missions(Story story)
    {
        _story = story;
        _main = Table(Story.Arena);
        if (_main != null) GD.Print($"[Story] {_main.Entries.Length} entries in the story's mission table.");
    }

    private MissionTable? Table(string name)
    {
        if (_tables.TryGetValue(name, out var table)) return table;
        if (_story.Assets.TryGet($"game://packs/pc/{name.ToUpperInvariant()}.PCPACK", out var pack) && pack.Children.FirstOrDefault(e => e.Type == 27) is { } entry)
        {
            try { table = new MissionTable(pack, entry.ReadBytes(1 << 22)); }
            catch (Exception e) { GD.PushWarning($"[Story] The missions of {name} cannot be read: {e.Message}"); }
        }
        return _tables[name] = table;
    }

    public void Stop() => _leave |= Current != null;

    public void Halt()
    {
        End(false);
        _next = null;
    }

    public void Clear()
    {
        End(false);
        (_next, _leave, Locked) = (null, false, true);
        (_clock, _seconds, _clockPart, _realPart) = ((int)_story.Var("game_clock_timer"), (int)_story.Var("real_world_timer"), 0f, 0f);
        _recent.Clear();
    }

    public void Advance(float step)
    {
        Tick(step);
        if (Current is { } mission && (_leave || mission.Module == null || !_story.Machine.Alive(mission.Module))) End();
        if (_next is { } next)
        {
            _next = null;
            Bring(next);
        }
        else if (Current == null && !Locked && !_story.Machine.Runs(Clearing) && Choose() is { } chosen)
        {
            if (chosen.Entry.Has(0x3000)) _next = chosen;
            else Bring(chosen);
        }
    }

    private void Tick(float step)
    {
        _realPart += step;
        if (_realPart >= 1f)
        {
            _realPart -= 1f;
            _story.SetVar("real_world_timer", ++_seconds);
        }
        for (_clockPart += step; _clockPart >= 1f; _clockPart -= 1f)
        {
            if (++_clock % 60 == 0)
            {
                _story.Raise("TIME_MINUTE_INC");
                if (_clock / 60 % 60 == 0) _story.Raise("TIME_HOUR_INC");
            }
            if (_clock > 86400)
            {
                _clock -= 86400;
                _story.SetVar("game_days", _story.Var("game_days") + 1f);
                _story.Raise("TIME_DAY_INC");
                float day = _story.Var("game_day_of_the_week") + 1f;
                _story.SetVar("game_day_of_the_week", day > 6f ? 0f : day);
            }
            _story.SetVar("game_clock_timer", _clock);
        }
    }

    private bool Night => _clock / 3600 % 24 is <= 7 or >= 19;

    private Mission? Choose()
    {
        if (!_story.Hero.Valid) return null;
        var best = _candidates;
        best.Clear();
        int rank = int.MaxValue;
        bool grounded = _story.City.Role is { } role && (role == Player.HeroRole.Sable || role.Massive || role == Player.HeroRole.Wolverine || role == Player.HeroRole.Beetle || role == Player.HeroRole.Electro || role == Player.HeroRole.Boomerang || role == Player.HeroRole.Shocker || role == Player.HeroRole.Agent || role == Player.HeroRole.Officer || role.Hired || role.Ganged || role == Player.HeroRole.Torch || role == Player.HeroRole.Octopus);
        if (_main != null) Collect(_main, best, grounded, ref rank);
        if (_turn >= _near.Count) Survey();
        if (_turn < _near.Count && Table(_near[_turn++]) is { } table) Collect(table, best, grounded, ref rank);
        if (best.Count == 0) return null;
        if (best.Count == 1) return best[0];
        for (int i = 0; i < 6; ++i)
        {
            var pick = best[_random.Next(best.Count)];
            if (_recent.Contains(pick.Name)) continue;
            _recent.Insert(0, pick.Name);
            if (_recent.Count > 10) _recent.RemoveAt(10);
            return pick;
        }
        return best[_random.Next(best.Count)];
    }

    private void Survey()
    {
        _turn = 0;
        _near.Clear();
        _story.DistrictsAround(_story.Hero.Place, Reach, _near);
    }

    private void Collect(MissionTable table, List<Mission> best, bool grounded, ref int rank)
    {
        foreach (var entry in table.Entries)
        {
            if (entry.Priority > rank || _broken.Contains(entry.Script) || Only != null && !entry.Script.Equals(Only, StringComparison.OrdinalIgnoreCase)) continue;
            if (Called && IsCrime(entry.Script)) continue;
            if (grounded && Beyond(entry.Script) || !Possible(entry) || Where(entry) is not { } place) continue;
            if (entry.Priority < rank)
            {
                best.Clear();
                rank = entry.Priority;
            }
            var mission = new Mission { Entry = entry, Where = place, Pose = place.Pose };
            mission.Strings.Items.AddRange(table.Texts.Skip(place.FirstText).Take(place.Texts));
            best.Add(mission);
        }
    }

    private static readonly string[] Webbing = ["TRICK_RACE", "VENOM_TRICK_RACE", "LM_STORM_RACES", "PN01_", "PN12_"];
    private static bool Beyond(string script)
    {
        foreach (string prefix in Webbing)
            if (script.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static readonly (string Script, string Words)[] Crimes =
    [
        ("PN04_BEAT_DOWN", "ASSAULT IN PROGRESS"), ("PN05_ROBBERY_AV", "ARMORED CAR ROBBERY"), ("PN06_COP_CHASE", "OFFICER IN PURSUIT NEEDS HELP"), ("PN07_COP_SHOOTOUT", "SHOTS FIRED AT OFFICERS"),
        ("PN11_CAR_CHASE", "SUSPECTS FLEEING IN A STOLEN CAR"), ("PN17_ROBBERY_SF", "STORE ROBBERY IN PROGRESS")
    ];
    private string _lastCrime = "";
    internal bool Called { get; set; }

    private static bool IsCrime(string script) => Array.Exists(Crimes, c => script.StartsWith(c.Script, StringComparison.OrdinalIgnoreCase));
    internal static string Words(string script) => Array.Find(Crimes, c => script.StartsWith(c.Script, StringComparison.OrdinalIgnoreCase)).Words ?? "CRIME IN PROGRESS";
    internal static bool Flees(Mission call) => call.Script.StartsWith("PN06", StringComparison.OrdinalIgnoreCase) || call.Script.StartsWith("PN11", StringComparison.OrdinalIgnoreCase);
    internal static float Starts(Mission call) => Flees(call) ? call.Entry.Nearest + 15f : Math.Clamp(call.Entry.Farthest * 0.85f, MathF.Max(35f, call.Entry.Nearest + 5f), 150f);

    internal Mission? Hear(float nearest, float farthest)
    {
        var here = _story.Hero.Place;
        var districts = new List<string>();
        _story.DistrictsAround(here, farthest, districts);
        var found = new List<Mission>();
        foreach (var table in districts.Append(Story.Arena).Distinct().Select(Table).OfType<MissionTable>())
            foreach (var entry in table.Entries)
            {
                if (!IsCrime(entry.Script) || _broken.Contains(entry.Script) || Only != null && !entry.Script.Equals(Only, StringComparison.OrdinalIgnoreCase) || !Possible(entry, true)) continue;
                foreach (var place in entry.Places)
                {
                    if (!Met(place.Conditions) || place.Place(_story) is not { } at || new Vector2(at.X - here.X, at.Z - here.Z).Length() is var gap && (gap < nearest || gap > farthest)) continue;
                    var mission = new Mission { Entry = entry, Where = place, Pose = place.Pose };
                    mission.Pose = mission.Pose with { Origin = at };
                    mission.Strings.Items.AddRange(table.Texts.Skip(place.FirstText).Take(place.Texts));
                    found.Add(mission);
                }
            }
        if (found.Count == 0) return null;
        var kinds = found.Select(m => m.Script).Distinct().Where(s => found.TrueForAll(m => m.Script == s) || s != _lastCrime).ToArray();
        _lastCrime = kinds[_random.Next(kinds.Length)];
        var some = found.Where(m => m.Script == _lastCrime).ToArray();
        return some[_random.Next(some.Length)];
    }

    internal bool Send(Mission call)
    {
        if (Current != null || _next != null || Locked || _story.Machine.Runs(Clearing)) return false;
        _next = call;
        return true;
    }

    private bool Possible(MissionEntry entry, bool now = false)
    {
        uint who = _story.HeroKind switch { 2 => 0x4000u, 3 => 0x10000u, _ => 0x8000u };
        if (!entry.Has(who) || entry.Has(0x800) && !entry.Has(Night ? 0x400u : 0x200u)) return false;
        return Met(entry.Conditions, now);
    }

    private bool Met(MissionCondition[] conditions, bool now = false)
    {
        foreach (var condition in conditions)
            if (!condition.Met(_story.Machine) && !(now && condition.Waits(_story.Machine))) return false;
        return true;
    }

    public IEnumerable<string> Why(string script)
    {
        var here = _story.Hero.Place;
        foreach (var entry in _tables.Values.OfType<MissionTable>().SelectMany(t => t.Entries).Where(e => e.Script.Equals(script, StringComparison.OrdinalIgnoreCase)))
        {
            yield return $"{entry.Script} flags {entry.Flags:X} priority {entry.Priority} from {entry.Nearest} to {entry.Farthest}: {string.Join(", ", entry.Conditions.Select(c => c.Tell(_story.Machine)))}";
            foreach (var place in entry.Places)
                yield return $"    {place.Name} {place.Anchor} {place.Place(_story)} {(place.Place(_story) is { } at ? at.DistanceTo(here) : -1f):0} m: {string.Join(", ", place.Conditions.Select(c => c.Tell(_story.Machine)))}";
        }
    }

    private MissionPlace? Where(MissionEntry entry)
    {
        var here = _story.Hero.Place;
        MissionPlace? found = null;
        float reach = 0f, seen = 0f;
        foreach (var place in entry.Places)
        {
            if (!Met(place.Conditions)) continue;
            float distance = 0f;
            if (!entry.Has(0x2000) && (place.Flags & 7) != 0)
            {
                var at = place.Place(_story);
                if (at is not { } point) continue;
                distance = new Vector2(point.X - here.X, point.Z - here.Z).LengthSquared();
                if (distance < entry.Nearest * entry.Nearest || distance > entry.Farthest * entry.Farthest) continue;
                if (entry.Has(0x100) && InView(point) != entry.Has(0x80)) continue;
                if (entry.Has(0x40) && _story.Blocked(here, here + (point - here).LimitLength(99.9f)) == entry.Has(0x20)) continue;
            }
            seen += 1f;
            if (found == null)
            {
                (found, reach) = (place, distance);
                if (entry.Has(8)) break;
            }
            else if (entry.Has(0x10))
            {
                if (_random.NextDouble() <= 1f / seen) found = place;
            }
            else if (entry.Has(2) && distance < reach || entry.Has(4) && distance > reach) (found, reach) = (place, distance);
        }
        return found;
    }

    private bool InView(Vector3 point)
    {
        if (_story.GetViewport()?.GetCamera3D() is not { } camera) return false;
        return (-camera.GlobalBasis.Z).AngleTo(GameSpace.ToGodot(point) - camera.GlobalPosition) < 1.134464f;
    }

    private void Bring(Mission mission)
    {
        if (_shown != mission && _story.Unveil(mission.Entry.Title))
        {
            _next = _shown = mission;
            return;
        }
        _shown = null;
        string name = mission.Script.ToUpperInvariant();
        if (!_story.Assets.TryGet($"game://packs/pc/PK_{name}.PCPACK", out var pack))
        {
            pack = mission.Entry.Table.Pack;
        }
        try { mission.Module = _story.Load(pack, name, mission); }
        catch (Exception e) { GD.PushWarning($"[Story] {name}: {e.Message}"); }
        if (mission.Module == null)
        {
            if (_broken.Add(mission.Script)) GD.Print($"[Story] There is no script for {name}.");
            return;
        }
        Current = mission;
        _leave = false;
        Dress(mission.Entry.Before);
        GD.Print($"[Story] {name} {mission.Name}");
        Started?.Invoke(mission);
    }

    private void End(bool dress = true)
    {
        _leave = false;
        if (Current is not { } mission) return;
        Current = null;
        if (mission.Module != null) _story.Unload(mission.Module);
        if (dress) Dress(mission.Entry.After);
        Ended?.Invoke(mission);
    }

    private void Dress(string costume)
    {
        if (costume != "" && !costume.Equals(_story.City.HeroPack, StringComparison.OrdinalIgnoreCase)) _story.DressAs(costume);
    }

    public void Fill(ScriptModule module, ScriptClass type)
    {
        if (module.Instances[type].LastOrDefault() is not { } target || target.Module.Mission is not Mission mission || mission.Name == "") return;
        uint hash = GameAssets.Hash(mission.Name);
        var entry = mission.Entry.Table.Pack.Children.FirstOrDefault(e => e.Type == 16 && e.Hash == hash)
            ?? _story.Assets.Find(16, hash);
        if (entry == null) return;
        var data = entry.ReadBytes(1 << 20);
        int Int(int at) => BitConverter.ToInt32(data, at);
        float Number(int at) => BitConverter.ToSingle(data, at);
        int objects = Int(20) & 0xFFFFFF, fields = Int(28) & 0xFFFFFF, field = 40 + 12 * objects, number = field + 8 * fields, texts = number;
        for (int i = 0; i < fields; ++i) texts += 4 * Size(Int(field + 8 * i) >>> 16);
        string Text(int at) => Encoding.Latin1.GetString(data, texts + at, Math.Max(0, Array.IndexOf(data, (byte)0, texts + at) - texts - at));
        var made = new ScriptInstance?[objects];
        for (int i = 0; i < objects; ++i)
        {
            int at = 40 + 12 * i, link = Int(at + 8), above = link >> 16 & 0xFF, count = link >>> 24;
            string name = Text(Int(at));
            if (above == 0xFF) made[i] = name.Equals(target.Class.Name, StringComparison.OrdinalIgnoreCase) ? target : null;
            else if (made[above] is { } parent && _story.Machine.Make(target.Module, name) is { } part)
            {
                made[i] = part;
                parent.Fields[(link & 0xFFFF) / 4] = _story.Machine.IdOf(part);
            }
            for (int j = 0; j < count; ++j, field += 8)
            {
                int kind = Int(field) >>> 16, to = (Int(field) & 0xFFFF) / 4, value = Int(field + 4);
                int from = number;
                number += 4 * Size(kind);
                if (made[i] is not { } owner || to + Math.Max(1, Size(kind)) > owner.Fields.Length) continue;
                var cells = owner.Fields;
                switch (kind)
                {
                    case 2: cells[to] = _story.Machine.TextId(Text(value)); break;
                    case 5: cells[to] = _story.Machine.IdOf(_story.FindEntity(Text(value))); break;
                    case 6: cells[to] = _story.Machine.IdOf(_story.FindTrigger(Text(value))); break;
                    case 0x8003 or 0x8004:
                        var point = mission.Pose * new Vector3(Number(from), Number(from + 4), Number(from + 8));
                        for (int k = 0; k < 3; ++k) cells[to + k] = BitConverter.SingleToInt32Bits(point[k]);
                        if (kind == 0x8003) break;
                        var (sin, cos) = MathF.SinCos(Number(from + 12));
                        var way = mission.Pose.Basis * new Vector3(-sin, 0f, cos);
                        cells[to + 3] = BitConverter.SingleToInt32Bits(-MathF.Atan2(way.X, way.Z));
                        break;
                    default:
                        for (int k = 0; k < Size(kind); ++k) cells[to + k] = Int(from + 4 * k);
                        break;
                }
            }
        }
    }

    private static int Size(int kind) => (kind & 0x7FFF) switch { 0 => 1, 3 => 3, 4 => 4, _ => 0 };
}

internal static class MissionPlaces
{
    public static Vector3? Place(this MissionPlace place, Story story) =>
        place.Placed ? place.Pose.Origin : (place.Flags & 2) != 0 ? story.FindEntity(place.Anchor)?.Place : story.FindTrigger(place.Anchor)?.Middle;
}
