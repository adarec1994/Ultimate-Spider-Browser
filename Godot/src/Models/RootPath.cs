using Godot;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SpiderBrowser.Models;

internal sealed class RootPath
{
    private const string Key = "root", Cycle = "cycle";
    private const int Values = 7;
    private readonly Vector3[] _places;
    private readonly Quaternion[] _frames;
    private readonly float[] _turns, _floors;
    private readonly float _rate;

    public Vector3 Travel => _places[^1];
    public float Turn => _turns[^1];

    public static void Keep(Animation clip, IntPtr keys, int samples, float rate, bool loop)
    {
        if (loop) clip.SetMeta(Cycle, true);
        var kept = new float[samples * Values + 1];
        Marshal.Copy(keys, kept, 1, samples * Values);
        kept[0] = rate;
        clip.SetMeta(Key, kept);
    }

    public static void Copy(Animation from, Animation to)
    {
        foreach (string key in (string[])[Key, Cycle])
            if (from.HasMeta(key)) to.SetMeta(key, from.GetMeta(key));
    }

    public static void Copy(Animation from, Animation to, float start, float end, float speed = 1f)
    {
        if (!from.HasMeta(Key)) return;
        var kept = from.GetMeta(Key).AsFloat32Array();
        int count = (kept.Length - 1) / Values, first = Math.Clamp((int)MathF.Round(start * kept[0]), 0, count - 1), last = Math.Clamp((int)MathF.Round(end * kept[0]), first, count - 1);
        to.SetMeta(Key, (float[])[kept[0] * speed, .. kept[(1 + first * Values)..(1 + (last + 1) * Values)]]);
    }

    public static void Join(Animation to, Animation[] parts)
    {
        const int Side = 3;
        if (Array.Exists(parts, p => !p.HasMeta(Key))) return;
        const float Rate = 30f;
        List<float> kept = [Rate];
        float[] shift = [0f, 0f, 0f];
        foreach (var part in parts)
        {
            var own = part.GetMeta(Key).AsFloat32Array();
            int count = (own.Length - 1) / Values, frames = Math.Max(1, (int)MathF.Round((float)part.Length * Rate));
            bool ends = part == parts[^1];
            for (int i = 0; i < frames + (ends ? 1 : 0); ++i)
            {
                int row = 1 + Values * Math.Clamp((int)MathF.Round(i / Rate * own[0]), 0, count - 1);
                for (int k = 0; k < Values; ++k) kept.Add(own[row + k] + (k is >= Side and < Side + 3 ? shift[k - Side] - own[1 + k] : 0f));
            }
            for (int k = 0; k < 3; ++k) shift[k] += own[1 + Values * (count - 1) + Side + k] - own[1 + Side + k];
        }
        to.SetMeta(Key, kept.ToArray());
    }

    public static void Level(Animation clip, float? first, float? last)
    {
        const int High = 6;
        if (!clip.HasMeta(Key)) return;
        var kept = clip.GetMeta(Key).AsFloat32Array();
        int count = (kept.Length - 1) / Values;
        ref float Of(int frame) => ref kept[1 + frame * Values + High];
        float from = first - Of(0) ?? 0f, to = last - Of(count - 1) ?? 0f;
        for (int i = 0; i < count; ++i) Of(i) += Mathf.Lerp(from, to, count > 1 ? (float)i / (count - 1) : 1f);
        clip.SetMeta(Key, kept);
    }

    public static void Rise(Animation clip, float high)
    {
        const int Tall = 4, Floor = 6;
        if (!clip.HasMeta(Key)) return;
        var kept = clip.GetMeta(Key).AsFloat32Array();
        int count = (kept.Length - 1) / Values;
        for (int i = 0; i < count; ++i)
        {
            float share = count > 1 ? (float)i / (count - 1) : 1f, by = high * share * share;
            kept[1 + i * Values + Tall] += by;
            kept[1 + i * Values + Floor] += by;
        }
        clip.SetMeta(Key, kept);
    }

    public static void Flatten(Animation clip, float high, float[] raised, float rate)
    {
        const int Tall = 4, Floor = 6;
        if (!clip.HasMeta(Key)) return;
        var kept = clip.GetMeta(Key).AsFloat32Array();
        for (int i = 0; i < (kept.Length - 1) / Values; ++i)
        {
            float frame = Math.Clamp(i / kept[0] * rate, 0f, raised.Length - 1);
            int now = (int)frame;
            kept[1 + i * Values + Tall] += raised[0] - Mathf.Lerp(raised[now], raised[Math.Min(now + 1, raised.Length - 1)], frame - now);
            kept[1 + i * Values + Floor] = high;
        }
        clip.SetMeta(Key, kept);
    }

    public static void Reach(Animation clip, float share, float since = 0f)
    {
        const int Aside = 3, Ahead = 5;
        if (share == 1f || !clip.HasMeta(Key)) return;
        var kept = clip.GetMeta(Key).AsFloat32Array();
        int from = 1 + Values * Math.Clamp((int)MathF.Round(since * kept[0]), 0, (kept.Length - 1) / Values - 1);
        float aside = kept[from + Aside], ahead = kept[from + Ahead];
        for (int at = from; at < kept.Length; at += Values)
            (kept[at + Aside], kept[at + Ahead]) = (aside + (kept[at + Aside] - aside) * share, ahead + (kept[at + Ahead] - ahead) * share);
        clip.SetMeta(Key, kept);
    }

    public static void Arc(Animation clip, float from, float to, float ahead, float high)
    {
        const int Tall = 4, Ahead = 5, Floor = 6;
        if (!clip.HasMeta(Key)) return;
        var kept = clip.GetMeta(Key).AsFloat32Array();
        for (int i = 0; i < (kept.Length - 1) / Values; ++i)
        {
            float share = Math.Clamp((i / kept[0] - from) / (to - from), 0f, 1f), up = 4f * high * share * (1f - share);
            kept[1 + i * Values + Tall] += up;
            kept[1 + i * Values + Floor] += up;
            kept[1 + i * Values + Ahead] += ahead * share;
        }
        clip.SetMeta(Key, kept);
    }

    public static void Squat(Animation clip, float share)
    {
        const int Tall = 4, Floor = 6;
        if (!clip.HasMeta(Key)) return;
        var kept = clip.GetMeta(Key).AsFloat32Array();
        float tall = kept[1 + Tall], floor = kept[1 + Floor];
        for (int at = 1; at < kept.Length; at += Values) (kept[at + Tall], kept[at + Floor]) = (tall + (kept[at + Tall] - tall) * share, floor + (kept[at + Floor] - floor) * share);
        clip.SetMeta(Key, kept);
    }

    public static float Once(Animation clip) => (float)(clip.Length - (clip.HasMeta(Cycle) ? clip.Step : 0.0));

    public static RootPath? Of(Animation? clip) => clip != null && clip.HasMeta(Key) ? new(clip.GetMeta(Key).AsFloat32Array()) : null;

    private RootPath(float[] kept)
    {
        int count = (kept.Length - 1) / Values;
        (_rate, _places, _turns, _floors, _frames) = (kept[0], new Vector3[count], new float[count], new float[count], new Quaternion[count]);
        for (int i = 0; i < count; ++i)
        {
            var key = kept.AsSpan(1 + i * Values, Values);
            _places[i] = new Vector3(key[3], key[4], key[5]);
            _floors[i] = key[6];
            _frames[i] = new Quaternion(-key[0], -key[1], -key[2], MathF.Sqrt(MathF.Max(0f, 1f - key[0] * key[0] - key[1] * key[1] - key[2] * key[2]))).Normalized();
            if (MathF.Abs(key[0]) > 0.05f || MathF.Abs(key[2]) > 0.05f) continue;
            float turn = -2f * MathF.Atan2(key[1], MathF.Sqrt(MathF.Max(0f, 1f - key[1] * key[1])));
            _turns[i] = i == 0 ? turn : _turns[i - 1] + Mathf.Wrap(turn - _turns[i - 1], -Mathf.Pi, Mathf.Pi);
        }
    }

    public (Vector3 Place, float Turn) At(float time)
    {
        float frame = Math.Clamp(time * _rate, 0f, _places.Length - 1);
        int i = (int)frame, next = Math.Min(i + 1, _places.Length - 1);
        return (_places[i].Lerp(_places[next], frame - i), Mathf.Lerp(_turns[i], _turns[next], frame - i));
    }

    public Transform3D Frame(float time)
    {
        var (now, first) = (Whole(time), Whole(0f));
        return first.AffineInverse() * now;

        Transform3D Whole(float at)
        {
            float frame = Math.Clamp(at * _rate, 0f, _places.Length - 1);
            int i = (int)frame, next = Math.Min(i + 1, _places.Length - 1);
            return new Transform3D(new Basis(_frames[i].Slerp(_frames[next], frame - i)), _places[i].Lerp(_places[next], frame - i));
        }
    }

    public float Stretch(Vector3 ahead, Vector3 way)
    {
        ahead = (ahead with { Y = 0f }).Normalized();
        way = (way with { Y = 0f }).Normalized();
        if (ahead.IsZeroApprox() || way.IsZeroApprox()) return 1f;
        float whole = MathF.Max(MathF.Abs(Turn), 0.01f), angle = ahead.AngleTo(way);
        return (ahead.Cross(way).Y * Turn > 0f ? angle : 2f * whole - angle) / whole;
    }

    public float Floor(float time)
    {
        float frame = Math.Clamp(time * _rate, 0f, _floors.Length - 1);
        int i = (int)frame;
        return Mathf.Lerp(_floors[i], _floors[Math.Min(i + 1, _floors.Length - 1)], frame - i);
    }

    public (Vector3 Step, float Turn) Between(float from, float to)
    {
        var (start, turned) = At(from);
        var (end, turn) = At(to);
        var way = end - start;
        float sin = MathF.Sin(turned), cos = MathF.Cos(turned);
        return (new Vector3(way.X * cos - way.Z * sin, way.Y, way.X * sin + way.Z * cos), turn - turned);
    }
}
