using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Combat;

internal sealed record Move(string State, string Clip, float Length, float Once, RootPath? Path, ClipSignal[] Signals, bool Lying)
{
    public float Pace => Path is { Travel.Z: > 0f } path ? path.Travel.Z / Length : 0f;
    public float? When(string signal) => Signals.FirstOrDefault(s => s.Is(signal))?.Time;
    public bool Rolls => Once < Length;
    public uint Way { get; init; }
    public uint Kind { get; init; }
    public float Blend { get; init; }
    public float Rate { get; init; } = 1f;
    public bool Backward { get; init; }
    public uint Flags { get; init; }
    public bool Guides => Way is 0 or 0x1F0;
}

internal sealed record AimedClip(string HighLeft, string HighRight, string LowLeft, string LowRight, float Lowest, float Rise, float Leftmost, float Sweep)
{
    public (float Across, float Up) Shares(Vector3 way, Vector3 forward) => (Share(way.Dot(new Vector3(forward.Z, 0f, -forward.X)), Leftmost, Sweep), Share(way.Y, Lowest, Rise));
    private static float Share(float sine, float from, float span) => span > 0f ? Math.Clamp((sine - from) / span, 0f, 1f) : 0.5f;
}

internal sealed class MoveSet
{
    private readonly Dictionary<uint, List<Move>> _kinds = [];
    private readonly Dictionary<string, Move> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly AnimationLibrary _library;
    public Attack[] Attacks { get; } = [];
    public Health.Record Health { get; } = new(10f, 0f, 7f, -1f);
    public float Recovery { get; } = 2f;
    public List<Habit> Habits { get; } = [];
    public IReadOnlyList<Chain> Chains { get; } = [];
    public (float Step, float Limit, float Hold) Guard { get; }
    public IReadOnlyDictionary<uint, Fall> Falls { get; } = new Dictionary<uint, Fall>();
    private readonly Dictionary<string, Fall> _limp = [];
    public Fall? Limp(string state) => _limp.GetValueOrDefault(state);
    public MoveRules Rules { get; } = new();
    public IReadOnlyDictionary<string, Flight> Flights { get; } = new Dictionary<string, Flight>();
    private readonly HashSet<uint> _blocked = [];
    public bool Blocks(Attack attack) => _blocked.Contains(attack.Category);
    public IReadOnlySet<uint> Unfelt { get; } = new HashSet<uint>();
    public uint Brain { get; }
    public bool Mortal { get; }
    public float OutFor { get; } = 8f;

    private byte[] _table = [];
    private readonly Dictionary<string, float?> _numbers = new(StringComparer.OrdinalIgnoreCase);

    public float Number(string name, float fallback)
    {
        if (!_numbers.TryGetValue(name, out var known))
        {
            float found = Attack.Number(_table, name, float.NaN);
            _numbers[name] = known = float.IsNaN(found) ? null : found;
        }
        return known ?? fallback;
    }

    public float Number(string part, string name, float fallback)
    {
        const uint Follows = 0x1C001ACE;
        uint U(int at) => BitConverter.ToUInt32(_table, at);
        bool Head(int at) => U(at) is > 0 and < 0x400 && U(at + 4) > 0xFFFF && U(at + 8) == 0 && U(at + 12) == 0 && U(at + 16) == 0 && U(at + 20) is 0 or Follows;
        uint wanted = GameAssets.Hash(part), key = GameAssets.Hash(name);
        for (int at = 0; at <= _table.Length - 28; at += 4)
        {
            if (U(at + 4) != wanted || !Head(at) || U(at + 20) != Follows) continue;
            for (int on = at + 32; on <= _table.Length - 28 && !Head(on); on += 4)
            {
                if (U(on) != key) continue;
                if (U(on - 4) == 0) return BitConverter.ToSingle(_table, on - 8);
                if (U(on - 4) == 1) return BitConverter.ToInt32(_table, on - 8);
            }
        }
        return fallback;
    }

    public bool Has(string part, uint kind)
    {
        uint hash = GameAssets.Hash(part);
        for (int at = 0; at <= _table.Length - 8; at += 4)
            if (BitConverter.ToUInt32(_table, at) == kind && BitConverter.ToUInt32(_table, at + 4) == hash) return true;
        return false;
    }

    private readonly Dictionary<string, string> _words = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyDictionary<uint, string> _names = new Dictionary<uint, string>();
    public string Text(string name) => _words.TryGetValue(name, out var known) ? known : _words[name] = Attack.Text(_table, _names, name);

    public string Machine { get; } = "";
    public string Team { get; } = "";
    public string Speaker { get; } = "";
    public uint[] Respects { get; } = [];

    public MoveSet(GameAssets assets, GameEntry pack, AnimationLibrary library, string? owner = null)
    {
        _library = library;
        var names = _names = assets.Mount.HashNames;
        GameEntry? Biggest(uint type) => pack.Children.Where(e => e.Type == type).MaxBy(e => e.Size);
        GameEntry? Own(uint type) => (owner == null ? null : Named(assets, pack, type, owner)) ?? Biggest(type);
        var clips = library.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
        var signals = new Dictionary<string, ClipSignal[]>();
        foreach (var container in pack.Children.Where(e => e.Type == 1))
            foreach (var (clip, found) in HeroData.ReadMotion(container.ReadBytes(16 << 20), library, clips, names)) signals[clip] = found;
        if (Own(3) is { } logic)
        {
            var data = logic.ReadBytes(4 << 20);
            ReadAimed(data, clips, library, signals, _aimed);
            ReadStates(data, names, clips, library, signals);
            Rules = new(data, names);
            _limp = Fall.States(data, names);
            foreach (var state in _states.Values)
                if (!_limp.ContainsKey(state.State) && Rules.Asking(state.State, MoveRules.Upward, MoveRules.Height).Any(to => State(to)?.Kind == state.Kind)) _airy.Add(state.Kind);
            Falls = _limp.Values.Where(f => (Rules.First(f.Category, _ => 0f) ?? f.State) == f.State).DistinctBy(f => f.Category).ToDictionary(f => f.Category);
            Flights = Flight.Read(data, names);
        }
        if (Own(56) is { } table)
        {
            var data = _table = table.ReadBytes(1 << 20);
            var numbered = new List<Attack?>();
            Attacks = [.. Attack.Read(data, names, numbered)];
            Chains = Attack.Chains(data, names, i => i >= 0 && i < numbered.Count ? numbered[i] : null);
            Recovery = Attack.Number(data, "default_attack_recovery_time", Recovery);
            OutFor = Attack.Number(data, "unconscious_time", OutFor);
            float Frames(string name, float fallback) => Attack.Number(data, name, fallback) / 30f;
            Guard = (Frames("punch_to_block_timer", 0f), Frames("punch_to_block_limit", 1f), Frames("punch_blocking_timer", 0f));
            _blocked = Attack.Blocked(data, names);
            Unfelt = Attack.Unfelt(data, names);
            Brain = Attack.Part(data, "combat_inode");
            Mortal = Attack.Part(data, "instant_kill") != 0;
            Habits = Attack.Habits(data, names);
            (Team, Machine, Speaker) = Attack.Belongs(data, names);
            Respects = [.. Teams.All.Where(t => Attack.Flagged(data, t)).Select(GameAssets.Hash)];
            for (int i = 0; i < Habits.Count; ++i) Habits[i].Attack = Attacks.FirstOrDefault(a => a.Name == Habits[i].Name) ?? Attacks.ElementAtOrDefault(i);
        }
        foreach (var entity in pack.Children.Where(e => e.Type == 4 && (owner == null ? e.Size > 15000 : e.Hash == GameAssets.Hash(owner))))
        {
            var data = entity.ReadBytes(1 << 20);
            if (Combat.Health.Find(data) is not { } record) continue;
            (Health, Impacts) = (record, new(entity, data));
        }
    }

    public Impacts? Impacts { get; }

    internal static GameEntry? Named(GameAssets assets, GameEntry pack, uint type, string owner)
    {
        uint hash = GameAssets.Hash(owner), websuit = GameAssets.Hash("fx_websuit");
        foreach (var entry in pack.Children)
            if (entry.Type == type && entry.Hash == hash && hash != websuit) return entry;
        var candidates = pack.Children.Where(e => e.Type == type && e.Hash != websuit).ToArray();
        if (candidates.Length == 0 || pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == hash) is not { } entity) return null;
        var data = entity.ReadBytes(1 << 20);
        for (int at = 0; at <= data.Length - 4; at += 4)
        {
            uint word = BitConverter.ToUInt32(data, at);
            if (word <= 0xFFFF) continue;
            foreach (var candidate in candidates)
                if (candidate.Hash == word) return candidate;
        }
        return null;
    }

    private readonly Dictionary<string, AimedClip> _aimed = [];
    public AimedClip? Aimed(string clip) => _aimed.GetValueOrDefault(clip);

    private static void ReadAimed(byte[] data, Dictionary<uint, string> clips, AnimationLibrary library, Dictionary<string, ClipSignal[]> signals, Dictionary<string, AimedClip> made)
    {
        const uint aimed = 0x1E6, around = 0x1E5;
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        float Real(int at) => BitConverter.ToSingle(data, at);
        for (int at = 0; at <= data.Length - 72; at += 4)
        {
            string Named(int place) => clips[Word(at + place)];
            Animation Corner(int place) => library.GetAnimation(Named(place));
            Animation mix;
            AimedClip parts;
            if (Word(at) == aimed && clips.ContainsKey(Word(at + 40)) && clips.ContainsKey(Word(at + 48)))
            {
                mix = Mix(Corner(48), Corner(40), Level(Real(at + 56), Real(at + 64)));
                parts = new(Named(40), Named(40), Named(48), Named(48), Real(at + 56), Real(at + 64), 0f, 0f);
            }
            else if (Word(at) == around && at <= data.Length - 96 && new[] { 40, 48, 56, 64 }.All(place => clips.ContainsKey(Word(at + place))))
            {
                mix = Mix(Mix(Corner(56), Corner(64), 0.5f), Mix(Corner(40), Corner(48), 0.5f), Level(Real(at + 72), Real(at + 88)));
                parts = new(Named(40), Named(48), Named(56), Named(64), Real(at + 72), Real(at + 88), Real(at + 80), Real(at + 92));
            }
            else continue;
            string name = Encoding.ASCII.GetString(data, at + 12, 28).TrimEnd('\0'), like = clips[Word(at + (Word(at) == aimed ? 48 : 56))];
            if (!library.HasAnimation(name)) library.AddAnimation(name, mix);
            clips[Word(at + 8)] = name;
            made[name] = parts;
            signals[name] = signals.GetValueOrDefault(like, []);
        }

        static float Level(float lowest, float span) => span > 0f ? Math.Clamp(-lowest / span, 0f, 1f) : 0.5f;
    }

    private static Animation Mix(Animation from, Animation to, float share)
    {
        var mixed = (Animation)from.Duplicate();
        for (int track = 0; track < mixed.GetTrackCount(); ++track)
        {
            var kind = mixed.TrackGetType(track);
            int other = to.FindTrack(mixed.TrackGetPath(track), kind);
            if (other < 0) continue;
            for (int key = 0; key < mixed.TrackGetKeyCount(track); ++key)
            {
                double time = mixed.TrackGetKeyTime(track, key);
                if (kind == Animation.TrackType.Rotation3D)
                    mixed.TrackSetKeyValue(track, key, mixed.TrackGetKeyValue(track, key).AsQuaternion().Normalized().Slerp(to.RotationTrackInterpolate(other, time).Normalized(), share));
                else if (kind == Animation.TrackType.Position3D)
                    mixed.TrackSetKeyValue(track, key, mixed.TrackGetKeyValue(track, key).AsVector3().Lerp(to.PositionTrackInterpolate(other, time), share));
            }
        }
        return mixed;
    }

    private static float Mixing(uint flags, float length) =>
        (flags & 0x20) != 0 ? 0f : (flags & 0x40) != 0 ? 2f / 15f : (flags & 0x80) != 0 ? 4f / 15f : (flags & 0x100) != 0 ? MathF.Min(length * 0.2f, 4f / 15f) : 0f;

    private void ReadStates(byte[] data, IReadOnlyDictionary<uint, string> names, Dictionary<uint, string> clips,
        AnimationLibrary library, Dictionary<string, ClipSignal[]> signals)
    {
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        var starts = new List<int>();
        var numbers = new MoveNumbers(data, names);
        for (int at = 0; at <= data.Length - 24; at += 4)
        {
            if (Word(at) != 0x212 || !names.TryGetValue(Word(at + 4), out var state) || !clips.TryGetValue(Word(at + 20), out var clip)) continue;
            var move = Make(state, library.GetAnimation(clip), clip, signals.GetValueOrDefault(clip, [])) with { Way = Word(at + 84), Kind = Word(at + 8), Flags = Word(at + 12) & 0xFFFF };
            move = move with { Blend = Mixing(Word(at + 12), move.Length), Rate = numbers.Find(at, "playback_speed") is > 0f and var rate ? rate : 1f, Backward = numbers.Find(at, "reverse_facing") is > 0f };
            _states.TryAdd(state, move);
            if (!_kinds.TryGetValue(Word(at + 8), out var kind)) _kinds[Word(at + 8)] = kind = [];
            kind.Add(move);
            starts.Add(at);
        }
        int End(int i, int most) => Math.Min(data.Length, i + 1 < starts.Count ? starts[i + 1] : starts[i] + most);
        for (int i = 0; i < starts.Count; ++i) ReadNext(data, names, starts[i], End(i, 400));
        foreach (var (category, kind) in _kinds)
        {
            if (kind.Count < 2) continue;
            var own = kind.Select(m => GameAssets.Hash(m.State)).ToHashSet();
            bool Leads(int i)
            {
                for (int at = starts[i] + 116; at <= End(i, 400) - 4; at += 4)
                    if (Word(at) != Word(starts[i] + 4) && own.Contains(Word(at))) return true;
                return false;
            }
            if (!Enumerable.Range(0, starts.Count).Any(i => Word(starts[i] + 8) == category && Leads(i))) _apart.Add(category);
        }
        foreach (string from in new[] { "idle", "Walk" })
            for (int i = 0; i < starts.Count; ++i)
                if (names[Word(starts[i] + 4)].Equals(from, StringComparison.OrdinalIgnoreCase))
                    ReadGaits(data, names, starts[i] + 100, Math.Min(data.Length, i + 1 < starts.Count ? starts[i + 1] : starts[i] + 1500));
        for (int at = 0; at <= data.Length - 24; at += 4)
        {
            if (Word(at) != 0x213 || !names.TryGetValue(Word(at + 4), out var category) || !category.Equals("Idle_Walk_Run", StringComparison.OrdinalIgnoreCase)) continue;
            int end = at + 24;
            while (end <= data.Length - 24 && end < at + 1500 && !(Word(end) is 0x212 or 0x213 && names.ContainsKey(Word(end + 4)))) end += 4;
            ReadGaits(data, names, at + 48, end);
        }
        _gaits.Sort((a, b) => a.From.CompareTo(b.From));
    }

    private readonly Dictionary<Move, Move> _next = [];
    private readonly HashSet<Move> _brief = [];

    public bool Brief(Move move) => _brief.Contains(move);

    public Move? Next(Move move) => _next.GetValueOrDefault(move);

    private readonly HashSet<uint> _airy = [];
    public bool Airy(Move? move) => move != null && _airy.Contains(move.Kind);
    public bool Settles(Move move) => Rules.Onward(move.State).All(to => State(to)?.Kind != move.Kind);

    public bool Circles(Move first)
    {
        var been = new List<Move>();
        for (var move = first; ; been.Add(move), move = State(Rules.Onward(move.State).First())!)
            if (been.Contains(move)) return true;
            else if (Rules.Onward(move.State).FirstOrDefault() is not { } on || State(on)?.Kind != first.Kind) return false;
    }

    private readonly Dictionary<Move, float> _lands = [];
    public float? Lands(Move move) => _lands.TryGetValue(move, out float soon) ? soon : null;

    private void ReadNext(byte[] data, IReadOnlyDictionary<uint, string> names, int start, int end)
    {
        uint Word(int i) => BitConverter.ToUInt32(data, i);
        if (Word(start + 84) == 0x1FF && _states.TryGetValue(names[Word(start + 4)], out var fly))
            for (int at = start + 116; at <= end - 12; at += 4)
                if (Word(at) == 0x7A && BitConverter.ToSingle(data, at + 8) is > 0f and < 1f and var soon) _lands.TryAdd(fly, soon);
        if (!_states.TryGetValue(names[Word(start + 4)], out var move) || _next.ContainsKey(move)) return;
        if (end - start >= 144 && Word(start + 132) == 0x5B && Word(start + 140) == 0x7F7FFFFF && Word(start + 96) == 1 && names.TryGetValue(Word(start + 120), out var goes) &&
            _states.TryGetValue(goes, out var after) && _kinds.GetValueOrDefault(Word(start + 8))?.Contains(after) == true) _brief.Add(move);
        for (int at = start + 116; at <= end - 12; at += 4)
            if (Word(at) == 0x68 && Word(at + 4) == 0xFF7FFFFF && Word(at + 8) == 0 && Word(at - 36) == 1 && names.TryGetValue(Word(at - 12), out var name) &&
                _states.TryGetValue(name, out var next))
            {
                _next[move] = next;
                return;
            }
    }

    private readonly List<(float From, float To, Move Move)> _gaits = [];

    private void ReadGaits(byte[] data, IReadOnlyDictionary<uint, string> names, int at, int end)
    {
        const uint Filled = 0xCDCDCD01, Loose = 0xCDCDCD00;
        uint Word(int i) => BitConverter.ToUInt32(data, i);
        float Real(int i) => BitConverter.ToSingle(data, i);
        for (; at <= end - 24; at += 4)
        {
            uint count = Word(at - 24);
            if (count is 0 or > 4 || Word(at - 16) != count || Word(at - 12) != Filled || Word(at - 8) != 0 || Word(at - 4) != 0 || Word(at + 4) != 0 || Word(at + 8) != 0 ||
                !names.TryGetValue(Word(at), out var name) || !_states.TryGetValue(name, out var move) || move.Pace <= 0f) continue;
            int first = Word(at + 12) == Loose ? at + 24 : at + 12;
            if (first + 12 * count > data.Length) continue;
            float from = -1f, to = -1f;
            bool others = true;
            for (int k = 0; k < count; ++k)
            {
                int one = first + 12 * k;
                if (Word(one) == 0) (from, to) = (Real(one + 4), Real(one + 8));
                else others &= Real(one + 4) <= 0f && Real(one + 8) >= 0f;
            }
            if (others && from >= 0f && to > from && !_gaits.Exists(g => g.Move == move)) _gaits.Add((from, to, move));
        }
    }

    internal string Gaits => string.Join(", ", _gaits.Select(g => $"{g.Move.State} from {g.From:0.#}: {g.Move.Pace:0.0} m/s"));

    public Move? Gait(float speed)
    {
        if (_gaits.Count == 0) return null;
        for (int i = _gaits.Count - 1; i >= 0; --i)
            if (speed >= _gaits[i].From) return _gaits[i].Move;
        return _gaits[0].Move;
    }

    private static Move Make(string state, Animation clip, string name, ClipSignal[] signals)
    {
        var path = RootPath.Of(clip);
        float once = RootPath.Once(clip);
        return new(state, name, (float)clip.Length, once, path, signals, Low(clip, once, path?.Travel.Y ?? 0f));
    }

    private static bool Low(Animation clip, float end, float rise)
    {
        for (int track = 0; track < clip.GetTrackCount(); ++track)
            if (clip.TrackGetType(track) == Animation.TrackType.Position3D && clip.TrackGetPath(track).GetConcatenatedSubNames() == "pelvis")
                return clip.PositionTrackInterpolate(track, end).Y + rise < -0.4f;
        return false;
    }

    public Vector3 Carries(Move move)
    {
        var clip = _library.GetAnimation(move.Clip);
        for (int track = 0; track < clip.GetTrackCount(); ++track)
            if (clip.TrackGetType(track) == Animation.TrackType.Position3D && clip.TrackGetPath(track).GetConcatenatedSubNames() == "pelvis")
                return GameSpace.ToGodot(clip.PositionTrackInterpolate(track, move.Once));
        return Vector3.Zero;
    }

    public Move? Clip(string name) => _library.HasAnimation(name) ? Make(name, _library.GetAnimation(name), name, []) : null;

    private readonly Dictionary<uint, Move?> _borrowed = [];

    public Move? Clip(uint hash, GameAssets assets, GameEntry model)
    {
        if (_borrowed.TryGetValue(hash, out var known)) return known;
        string? name = _library.GetAnimationList().Select(n => n.ToString()).FirstOrDefault(n => n != "RESET" && GameAssets.Hash(n) == hash);
        byte[]? container = null;
        if (name == null && assets.Borrow(model, hash) is var (found, clip, data))
        {
            _library.AddAnimation(name = found, clip);
            container = data;
        }
        if (name == null) return _borrowed[hash] = null;
        container ??= assets.Holder(hash, System.IO.Path.GetFileNameWithoutExtension(model.Name));
        var signals = container == null ? [] : HeroData.ReadMotion(container, _library, new() { [hash] = name }, assets.Mount.HashNames);
        return _borrowed[hash] = Make(name, _library.GetAnimation(name), name, signals.GetValueOrDefault(name, []));
    }

    public Move? State(string state) => _states.GetValueOrDefault(state);
    public IReadOnlyCollection<Move> All => _states.Values;
    internal string States => string.Join(", ", _states.Values.Select(m => $"{m.State}={m.Clip}"));
    public IReadOnlyList<Move> Kind(string category) => _kinds.GetValueOrDefault(GameAssets.Hash(category), []);
    public bool Has(string category) => _kinds.ContainsKey(GameAssets.Hash(category));

    private readonly HashSet<uint> _apart = [];

    public IReadOnlyList<Move> Stages(string attack, Move? from = null)
    {
        var all = Kind(attack);
        uint kind = GameAssets.Hash(attack);
        if (all.Count < 2) return all;
        var first = from ?? (Rules.Begins(kind) is { } begins ? all.FirstOrDefault(m => m.State.Equals(begins, StringComparison.OrdinalIgnoreCase)) : null);
        if (first == null || all.Any(m => m.State.Contains("Fail", StringComparison.OrdinalIgnoreCase))) return _apart.Contains(kind) ? [first ?? all[0]] : all;
        var line = new List<Move> { first };
        while (Rules.Onward(line[^1].State).Select(State).FirstOrDefault(m => m?.Kind == kind) is { } next && !line.Contains(next)) line.Add(next);
        return line;
    }

    public Move? Answer(string category, string attack, Random random)
    {
        IReadOnlyList<Move> choices = [.. Kind(category) is var all && all.Count > 1 ? all.Where(m => !all.Any(o => o != m && Next(o) == m)) : all];
        if (choices.Count == 0) return null;
        string wanted = attack.Contains("Punch", StringComparison.OrdinalIgnoreCase) ? "Pch" : attack.Contains("Kick", StringComparison.OrdinalIgnoreCase) ? "Kck" : "";
        var fitting = wanted == "" ? choices : [.. choices.Where(m => m.State.Contains(wanted, StringComparison.OrdinalIgnoreCase))];
        return category == "Knock_Down_Blow" && fitting.Count > 0 ? fitting[random.Next(fitting.Count)] : choices[0];
    }
}
