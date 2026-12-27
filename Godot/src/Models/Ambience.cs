using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Models;

internal sealed partial class Ambience : Node
{
    private const uint Around = 12, Districts = 45;
    private const int Most = 2;
    private const float Calm = 0.25f, Brisk = 1f / 6f, Silent = 0.00001f;
    private static readonly uint Aloft = GameAssets.Hash("BG_DEF_Sky");

    internal sealed record Bed(string Name, AudioStreamWav Wave, float Volume);
    internal sealed record Plan(List<Region> Regions, Dictionary<uint, Bed> Beds);
    internal readonly record struct Region(Aabb Box, Place[] Places);
    internal readonly record struct Place(Aabb Box, bool Blends, uint Sound);

    private sealed class Voice(Bed bed, uint sound, float to, float time)
    {
        public readonly Bed Bed = bed;
        public readonly uint Sound = sound;
        public AudioStreamPlayer? Player;
        public float Age, From, To = to, Left = time, Time = time;
        public bool Fades;
        public float Level => Time <= 0f ? To : From + (To - From) * (1f - Left / Time);

        public void Turn(float to, float time) => (From, To, Left, Time) = (Level, to, time, time);
    }

    private readonly Plan _plan;
    private readonly List<Voice> _voices = [], _snapshot = [];
    private readonly List<Place> _places = [], _blending = [];
    private readonly List<(uint Sound, float Level)> _asked = [];

    internal Ambience(Plan plan)
    {
        (_plan, Name) = (plan, "Ambience");
    }

    internal static Plan Read(GameMount mount)
    {
        var files = mount.Resources.Where(e => e.Type is Around).GroupBy(e => e.Hash).ToDictionary(g => g.Key, g => g.First());
        var plan = new Plan([], []);
        if (mount.Resources.FirstOrDefault(e => e.Type == Districts && e.Size > 1024) is not { } list) return plan;
        foreach (var (name, box) in RegionsOf(list.ReadBytes(1 << 20)))
            if (files.TryGetValue(GameAssets.Hash(name), out var file) && PlacesOf(file.ReadBytes(1 << 20)) is { Length: > 0 } places) plan.Regions.Add(new Region(box, places));
        var banks = SoundBanks.Of(mount);
        foreach (uint sound in plan.Regions.SelectMany(r => r.Places).Select(p => p.Sound).Append(Aloft).Where(s => s != 0).Distinct())
            if (mount.HashNames.TryGetValue(sound, out var name) && MenuAudio.Read(mount, "STREAMS_SFX", name, true) is { } wave) plan.Beds[sound] = new Bed(name, wave, banks.About(sound).Volume);
        return plan;
    }

    private static IEnumerable<(string Name, Aabb Box)> RegionsOf(byte[] data)
    {
        const int First = 0x24, Size = 84;
        int count = BitConverter.ToUInt16(data, 0x14), at = First + count * Size;
        for (int k = 0; k < count && at < data.Length - 4; ++k)
        {
            int record = First + k * Size, length = BitConverter.ToInt32(data, at);
            if (length < 1 || at + 4 + length > data.Length) yield break;
            string name = Encoding.ASCII.GetString(data, at + 4, length - 1);
            at += 4 + (length + 3 & ~3) + 4 * BitConverter.ToUInt16(data, record + 76);
            yield return (name, BoxOf(data, record + 20, record + 32));
        }
    }

    private static Aabb BoxOf(byte[] data, int middle, int turn)
    {
        float Real(int at) => BitConverter.ToSingle(data, at);
        float Side(int axis) => MathF.Abs(Real(turn + 4 * axis)) + MathF.Abs(Real(turn + 4 * axis + 12)) + MathF.Abs(Real(turn + 4 * axis + 24));
        var half = new Vector3(Side(0), Side(1), Side(2));
        return new Aabb(new Vector3(Real(middle), Real(middle + 4), Real(middle + 8)) - half, 2f * half);
    }

    private static Place[] PlacesOf(byte[] data)
    {
        const int Boxes = 0xB0, Box = 0x4C, Hour = 68, Title = 64;
        int Word(int at) => BitConverter.ToInt32(data, at);
        float Real(int at) => BitConverter.ToSingle(data, at);
        for (int count = 1; data.Length - 4 - count * Title >= Boxes + count * Box; ++count)
        {
            int titles = data.Length - count * Title;
            if (Word(titles - 4) != count || data[titles] != 'A') continue;
            int hours = Enumerable.Range(0, count).Sum(k => Word(titles + k * Title + 36)), hour = titles - 4 - hours * Hour;
            var places = new Place[count];
            for (int k = 0; k < count; ++k)
            {
                int title = titles + k * Title, box = Boxes + k * Box, when = Word(title + 36);
                var half = new Vector3(Real(box + 60), Real(box + 64), Real(box + 68));
                places[k] = new Place(new Aabb(new Vector3(Real(box + 4), Real(box + 8), Real(box + 12)) - half, 2f * half), (Word(title + 32) & 1) != 0, when > 0 ? BitConverter.ToUInt32(data, hour + 16) : 0);
                hour += when * Hour;
            }
            return places;
        }
        return [];
    }

    private void Ask(Vector3 point)
    {
        Region? home = null;
        foreach (var region in _plan.Regions)
            if (region.Box.HasPoint(point) && (home is not { } old || region.Box.Volume < old.Box.Volume)) home = region;
        if (home is not { } here) return;
        _places.Clear();
        _blending.Clear();
        foreach (var place in here.Places)
        {
            if (place.Sound == 0 || !place.Box.HasPoint(point)) continue;
            (place.Blends ? _blending : _places).Add(place);
        }
        if (_blending.Count == 0)
        {
            foreach (var place in _places) _asked.Add((place.Sound, 1f / _places.Count));
            return;
        }
        if (_blending.Count == 1)
        {
            _asked.Add((_blending[0].Sound, 1f));
            return;
        }
        var pair = _blending.Count == 2 ? _blending : Loudest(point);
        float share = Share(point, pair[0], pair[1]);
        _asked.Add((pair[0].Sound, share));
        _asked.Add((pair[1].Sound, 1f - share));
    }

    private List<Place> Loudest(Vector3 point) =>
        [.. _blending.OrderByDescending(p => _blending.Sum(o => o == p ? 1f : Share(point, p, o))).Take(2)];

    private static float Share(Vector3 point, Place one, Place other)
    {
        Vector3 mine = one.Box.GetCenter(), theirs = other.Box.GetCenter(), way = (theirs - mine).Normalized();
        if (way == Vector3.Zero) return 0.5f;
        float Edge(Vector3 half)
        {
            float least = float.MaxValue;
            for (int k = 0; k < 3; ++k)
                if (MathF.Abs(way[k]) > 1e-6f) least = MathF.Min(least, half[k] / MathF.Abs(way[k]));
            return least;
        }
        Vector3 from = theirs - way * Edge(other.Box.Size * 0.5f), to = mine + way * Edge(one.Box.Size * 0.5f);
        float length = from.DistanceTo(to);
        if (length < 0.0001f) return 0.5f;
        return 1f - Math.Clamp((point - from).Dot((to - from) / length) / length, 0f, 1f);
    }

    private List<Voice> Playing()
    {
        _snapshot.Clear();
        _snapshot.AddRange(_voices);
        return _snapshot;
    }

    private bool Wanted(uint sound)
    {
        foreach (var request in _asked)
            if (request.Sound == sound) return true;
        return false;
    }

    private Voice? Current(uint sound)
    {
        foreach (var voice in _voices)
            if (voice.Sound == sound) return voice;
        return null;
    }

    internal void Step(Vector3 point, bool above, float gain, float dt)
    {
        _asked.Clear();
        if (above) _asked.Add((Aloft, 1f));
        else Ask(point);
        foreach (var voice in Playing())
            if (!Wanted(voice.Sound)) Fade(voice, Calm);
        foreach (var (sound, level) in _asked)
        {
            if (Current(sound) is { } known)
            {
                known.Turn(level, MathF.Abs(level - known.Level) * (known.Age < Calm ? Calm : Brisk));
                known.Fades = false;
                continue;
            }
            if (!_plan.Beds.TryGetValue(sound, out var bed)) continue;
            while (_voices.Exists(v => v.Player == null) && _voices.Where(v => v is { Player: not null, Fades: false }).ToArray() is { Length: >= Most } full) Fade(full.MinBy(v => v.To)!, Brisk);
            _voices.Add(new Voice(bed, sound, level, _voices.Exists(v => v.Player != null) ? Brisk : Calm));
        }
        foreach (var voice in Playing())
        {
            if (voice.Player == null)
            {
                if (_voices.Count(v => v.Player != null) >= Most) continue;
                voice.Player = Mixer.Join(new AudioStreamPlayer { Name = voice.Bed.Name, Stream = voice.Bed.Wave, VolumeLinear = Silent, Bus = Mixer.For("AMBIENT") });
                AddChild(voice.Player);
                voice.Player.Play();
            }
            voice.Age += dt;
            voice.Left = MathF.Max(0f, voice.Left - dt);
            float level = voice.Level;
            voice.Player.VolumeLinear = MathF.Max(level * voice.Bed.Volume * gain, Silent);
            if (voice is { Fades: true, Left: <= 0f }) Remove(voice);
        }
    }

    private void Fade(Voice voice, float time)
    {
        if (voice.Fades) return;
        if (voice.Player == null)
        {
            Remove(voice);
            return;
        }
        voice.Turn(0f, time);
        voice.Fades = true;
    }

    private void Remove(Voice voice)
    {
        _voices.Remove(voice);
        if (voice.Player is not { } player) return;
        player.Stop();
        player.Name = "Gone";
        player.QueueFree();
    }
}
