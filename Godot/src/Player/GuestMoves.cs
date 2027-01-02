using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class GuestMoves
{
    private const string Punch = "Punch", Kick = "Kick";
    private const int Hits = 5;

    private const string Swinging = "Swing_Cycle_A";
    private static readonly Dictionary<string, string> Poses = new()
    {
        ["usmidl"] = "idle", ["usmidlfidget01"] = "twitch1", ["usmidlfidget02"] = "twitch2", ["usmwalk"] = "walk", ["usmrun"] = "run", ["usmjmp2lch"] = "jump",
        ["usmjmp2fly"] = "fall", ["usmjmp2lnd"] = "land", ["usmtrickjmpu1"] = "flip", ["usmtrickjmpu1rev"] = "flip"
    };
    private static readonly Dictionary<string, string> Dives = new()
    {
        ["usmairattack1"] = "airpunch0", ["usmairthrustpchhit"] = "airpunch1", ["usmairthrustpchlnd"] = "airpunch2", ["usmairkck"] = "airkick0", ["usmairthrustkckhit"] = "airkick1", ["usmairthrustkcklnd"] = "airkick2"
    };

    internal static AnimationLibrary Own(GuestKit kit, AnimationLibrary shared)
    {
        var own = new AnimationLibrary();
        foreach (var library in new[] { shared, GD.Load<AnimationLibrary>(kit.Moves) })
            foreach (var clip in library.GetAnimationList()) own.AddAnimation(clip, library.GetAnimation(clip));
        return own;
    }

    internal static void Teach(GuestKit kit, SpiderMan body, HeroMotion motion, AnimationLibrary library)
    {
        string His(string button, int hit) => body.States[$"{button}{hit}Close"].AsString();
        string Hers(string button, int hit) => $"{kit.Prefix}_{(button == Punch ? "p" : "k")}{hit}";
        static string Mixed(int hit) => hit % 2 == 1 ? Punch : Kick;
        float Loop(int hits, Func<int, string> button, Func<string, int, string> clip) => Lasts(body, library, hits, button, clip);

        float whole = body.Repertoire.First(a => a.Name == Punch + 1).Damage, mix = Loop(Hits, Mixed, Hers);
        var weights = Enumerable.Range(1, Hits).Select(n =>
        {
            float Each(string button) => n / Loop(n, _ => button, His) * Loop(Hits, _ => button, Hers) / Hits;
            float punch = Each(Punch), kick = Each(Kick), rate = (n * whole + Built(n)) / Loop(n, Mixed, His);
            float plain = Enumerable.Range(1, Hits).Sum(i => whole * (Mixed(i) == Punch ? punch : kick));
            return (From: body.Repertoire.First(a => a.Name == Punch + n).Cue.Level, Punch: punch, Kick: kick, Bonus: (rate * mix - plain) / Built(Hits));
        }).ToArray();
        var shares = kit.Earns ? new[] { Punch, Kick }.SelectMany(button => Enumerable.Range(1, Hits).SelectMany(last => Enumerable.Range(1, last).Select(hit =>
            (Key: (button, hit, last), Value: Takes(body, library, button, hit, last, Hers) / Takes(body, library, button, hit, last, His))))).ToDictionary(s => s.Key, s => s.Value) : [];

        foreach (var (button, limbs) in new[] { (Punch, kit.Punches), (Kick, kit.Kicks) })
            for (int i = 1; i <= Hits; ++i)
            {
                string clip = Hers(button, i);
                motion.ClipSignals[clip] = Retime(motion.ClipSignals.GetValueOrDefault(His(button, i), []), library.GetAnimation(clip), limbs[i - 1]);
                foreach (string reach in new[] { "Close", "Medium" }) body.States[$"{button}{i}{reach}"] = clip;
            }
        foreach (var state in body.States.Keys.ToArray())
            if (body.States[state].VariantType == Variant.Type.String && Poses.TryGetValue(body.States[state].AsString(), out var clip)) body.States[state] = kit.Clip(clip);
        foreach (var (his, clip) in Poses)
            if (motion.ClipSignals.TryGetValue(his, out var heard)) motion.ClipSignals[kit.Clip(clip)] = Tread(heard, library.GetAnimation(kit.Clip(clip)));
        foreach (var (his, dive) in Dives)
        {
            string clip = kit.Clip(dive), limb = kit.Dives[dive];
            if (!library.HasAnimation(his)) continue;
            var (from, to) = (library.GetAnimation(his), library.GetAnimation(clip));
            RootPath.Copy(from, to);
            foreach (string mark in new[] { "attack_times", "chain_times" })
                if (from.HasMeta(mark)) to.SetMeta(mark, from.GetMeta(mark));
            motion.ClipSignals[clip] = Retime(motion.ClipSignals.GetValueOrDefault(his, []), to, limb);
            foreach (var state in body.States.Keys.ToArray())
                if (body.States[state].VariantType == Variant.Type.String && body.States[state].AsString() == his) body.States[state] = clip;
        }
        body.States[Swinging] = Enumerable.Range(0, body.States[Swinging].AsStringArray().Length).Select(i => kit.Clip($"swing{i}")).ToArray();
        Fly(kit, body, motion, library);
        body.Tricks = state => kit.Air.TryGetValue(state, out var tricks) ? Pick(state, GD.RandRange(0, tricks.Length - 1)) : state;
        body.IdleWeights = new Dictionary<string, float> { ["Fidget1"] = 0.1f, ["Fidget2"] = 0.1f, ["idle"] = 0.8f };
        if (!kit.Earns) body.Repertoire = [.. body.Repertoire.Select(a => Button(a) != null ? a with { Cue = a.Cue with { Level = 0 } } : a)];
        body.Weighs = (attack, flair, level) =>
        {
            if (Button(attack) is not { } button) return attack.Damage + flair;
            if (kit.Earns)
            {
                int last = Enumerable.Range(1, Hits).Last(n => weights[n - 1].From <= level + 0.0001f), hit = attack.Name[^1] - '0';
                return (attack.Damage + flair) * shares[(button, Math.Min(hit, last), last)];
            }
            var now = weights.Last(w => w.From <= level + 0.0001f);
            return attack.Damage * (button == Punch ? now.Punch : now.Kick) + flair * now.Bonus;
        };
    }

    private static string Pick(string state, int i) => i == 0 ? state : $"{state}_{i + 1}";

    private static void Fly(GuestKit kit, SpiderMan body, HeroMotion motion, AnimationLibrary library)
    {
        var (kinds, flags) = (new Dictionary<string, uint>(body.Kinds), new Dictionary<string, uint>(motion.Flags));
        var (ways, skips) = (new Dictionary<string, uint>(body.Ways), new Dictionary<string, float>(body.Skips));
        var transitions = new Dictionary<string, string[]>(body.Transitions);
        foreach (var (state, clips) in kit.Air)
        {
            if (!body.States.TryGetValue(state, out var known)) continue;
            string his = known.AsString();
            var heard = motion.ClipSignals.GetValueOrDefault(his, []);
            double length = library.GetAnimation(his).Length;
            for (int i = 0; i < clips.Length; ++i)
            {
                string clip = kit.Clip(clips[i]), own = Pick(state, i);
                float pace = (float)(library.GetAnimation(clip).Length / length);
                motion.ClipSignals.TryAdd(clip, [.. heard.Select(s => s with { Time = s.Time * pace })]);
                body.States[own] = clip;
                if (i == 0) continue;
                Copy(kinds, state, own);
                Copy(flags, state, own);
                Copy(ways, state, own);
                Copy(skips, state, own);
                Copy(transitions, state, own);
            }
        }
        (body.Kinds, motion.Flags, body.Ways, body.Skips, body.Transitions) = (kinds, flags, ways, skips, transitions);

        static void Copy<T>(Dictionary<string, T> all, string from, string to)
        {
            if (all.TryGetValue(from, out var value)) all[to] = value;
        }
    }

    internal static void Vary(GuestKit kit, SpiderMan body)
    {
        foreach (string group in new[] { "Swing_Launch", "Jump_From_Swing" })
            foreach (var item in body.SwingRules[group].AsGodotArray())
            {
                var rule = item.AsGodotDictionary();
                var varied = new Godot.Collections.Dictionary();
                foreach (var (state, weight) in rule["choices"].AsGodotDictionary())
                {
                    int many = kit.Air.TryGetValue(state.AsString(), out var clips) ? clips.Length : 1;
                    for (int i = 0; i < many; ++i) varied[Pick(state.AsString(), i)] = weight.AsSingle() / many;
                }
                rule["choices"] = varied;
            }
    }

    private static float Built(int hits) => SpiderMan.Varied * (hits - 1) * (hits + 2) / 2f;

    private static string? Button(Attack attack) => attack.Name.Length == 0 || attack.Name[^1] is < '1' or > '5' ? null : attack.Name[..^1] switch { Punch => Punch, Kick => Kick, _ => null };

    private static float Takes(SpiderMan body, AnimationLibrary library, string button, int hit, int last, Func<string, int, string> clip)
    {
        float Lands(int i) => library.GetAnimation(clip(button, i)).GetMeta("attack_times").AsFloat32Array()[0];
        float time = Lands(hit);
        if (hit > 1) time += Lasts(body, library, button, hit - 1, clip(button, hit - 1), true) - Lands(hit - 1);
        if (hit == last) time += Lasts(body, library, button, hit, clip(button, hit), false) - Lands(hit);
        return time;
    }

    private static float Lasts(SpiderMan body, AnimationLibrary library, int hits, Func<int, string> button, Func<string, int, string> clip) =>
        Enumerable.Range(1, hits).Sum(i => Lasts(body, library, button(i), i, clip(button(i), i), i < hits));

    private static float Lasts(SpiderMan body, AnimationLibrary library, string button, int hit, string clip, bool chained)
    {
        float dt = 1f / Engine.PhysicsTicksPerSecond;
        int ticks = 0;
        string state = $"{button}{hit}Close";
        var move = library.GetAnimation(clip);
        float length = (float)move.Length, time = 0f;
        float[] beats = chained ? move.GetMeta("chain_times").AsFloat32Array() : [];
        do
        {
            time += dt;
            ++ticks;
        }
        while (body.Logic.Next(GameAssets.Hash(state), body.Kinds[state], Read) == null && time < length + 1f / 30f && !Array.Exists(beats, b => b > time - dt && b < time + dt));
        return ticks * dt;

        float Read(uint what) => what switch
        {
            MoveRules.Since or MoveRules.Moment => time,
            MoveRules.Share => time / length,
            MoveRules.Left => 30f * (length - time),
            _ => 0f
        };
    }

    private static ClipSignal[] Tread(ClipSignal[] his, Animation move)
    {
        if (!move.HasMeta("steps")) return his;
        float[] steps = move.GetMeta("steps").AsFloat32Array();
        var heard = new List<ClipSignal>();
        foreach (var (foot, time) in new[] { ("FOOTSTEP_L", steps[0]), ("FOOTSTEP_R", steps[1]) })
            if (his.FirstOrDefault(s => s.Is(foot)) is { } step) heard.Add(step with { Time = time });
        return [.. heard.OrderBy(s => s.Time)];
    }

    private static ClipSignal[] Retime(ClipSignal[] his, Animation move, string limb)
    {
        float lands = move.GetMeta("attack_times").AsFloat32Array()[0], landed = his.FirstOrDefault(s => s.Is("ATTACK"))?.Time ?? lands;
        var heard = new List<ClipSignal> { new(lands, "ATTACK", limb, []), new(MathF.Max(0f, lands - 0.1f), "MO_START", limb, []), new(lands + 0.13f, "MO_END", limb, []) };
        foreach (var signal in his)
        {
            if (signal.Is("ATTACK") || signal.Is("CMBT_CHAIN") || signal.Is("MO_START") || signal.Is("MO_END") || signal.Is("FOOTSTEP_L") || signal.Is("FOOTSTEP_R")) continue;
            bool blow = signal.Is("FX_SMALL") || signal.Is("TERRAIN_FX");
            heard.Add(signal with { Time = blow ? lands : signal.Time * lands / landed, Actor = blow ? limb : signal.Actor });
        }
        return [.. heard.OrderBy(s => s.Time)];
    }
}
