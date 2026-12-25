using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class GwenData
{
    internal const string Moves = "res://characters/spider_gwen/moves.res", Idle = "gwen_idle";
    private const string Punch = "Punch", Kick = "Kick";
    private const int Hits = 5;

    private const string Swinging = "Swing_Cycle_A";
    private static readonly Dictionary<string, string> Poses = new()
    {
        ["usmidl"] = Idle, ["usmidlfidget01"] = "gwen_twitch1", ["usmidlfidget02"] = "gwen_twitch2", ["usmwalk"] = "gwen_walk", ["usmrun"] = "gwen_run", ["usmjmp2lch"] = "gwen_jump",
        ["usmjmp2fly"] = "gwen_fall", ["usmjmp2lnd"] = "gwen_land", ["usmtrickjmpu1"] = "gwen_flip", ["usmtrickjmpu1rev"] = "gwen_flip"
    };
    private static readonly (string Button, string[] Limbs)[] Strings =
    [
        (Punch, ["BIP01 R HAND", "BIP01 L HAND", "BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT"]),
        (Kick, ["BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT"])
    ];

    private static readonly Dictionary<string, (string Clip, string Limb)> Dives = new()
    {
        ["usmairattack1"] = ("gwen_airpunch0", "BIP01 R HAND"), ["usmairthrustpchhit"] = ("gwen_airpunch1", "BIP01 R HAND"), ["usmairthrustpchlnd"] = ("gwen_airpunch2", "BIP01 L HAND"),
        ["usmairkck"] = ("gwen_airkick0", "BIP01 R FOOT"), ["usmairthrustkckhit"] = ("gwen_airkick1", "BIP01 R FOOT"), ["usmairthrustkcklnd"] = ("gwen_airkick2", "BIP01 R FOOT")
    };

    internal static AnimationLibrary Own(AnimationLibrary shared)
    {
        var own = new AnimationLibrary();
        foreach (var library in new[] { shared, GD.Load<AnimationLibrary>(Moves) })
            foreach (var clip in library.GetAnimationList()) own.AddAnimation(clip, library.GetAnimation(clip));
        return own;
    }

    internal static void Teach(SpiderMan body, HeroMotion motion, AnimationLibrary library)
    {
        string His(string button, int hit) => body.States[$"{button}{hit}Close"].AsString();
        static string Hers(string button, int hit) => $"gwen_{(button == Punch ? "p" : "k")}{hit}";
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

        foreach (var (button, limbs) in Strings)
            for (int i = 1; i <= Hits; ++i)
            {
                string clip = Hers(button, i);
                motion.ClipSignals[clip] = Retime(motion.ClipSignals.GetValueOrDefault(His(button, i), []), library.GetAnimation(clip), limbs[i - 1]);
                foreach (string reach in new[] { "Close", "Medium" }) body.States[$"{button}{i}{reach}"] = clip;
            }
        foreach (var state in body.States.Keys.ToArray())
            if (body.States[state].VariantType == Variant.Type.String && Poses.TryGetValue(body.States[state].AsString(), out var clip)) body.States[state] = clip;
        foreach (var (his, clip) in Poses)
            if (motion.ClipSignals.TryGetValue(his, out var heard)) motion.ClipSignals[clip] = Tread(heard, library.GetAnimation(clip));
        foreach (var (his, (clip, limb)) in Dives)
        {
            if (!library.HasAnimation(his)) continue;
            var (from, to) = (library.GetAnimation(his), library.GetAnimation(clip));
            RootPath.Copy(from, to);
            foreach (string mark in new[] { "attack_times", "chain_times" })
                if (from.HasMeta(mark)) to.SetMeta(mark, from.GetMeta(mark));
            motion.ClipSignals[clip] = Retime(motion.ClipSignals.GetValueOrDefault(his, []), to, limb);
            foreach (var state in body.States.Keys.ToArray())
                if (body.States[state].VariantType == Variant.Type.String && body.States[state].AsString() == his) body.States[state] = clip;
        }
        body.States[Swinging] = Enumerable.Range(0, body.States[Swinging].AsStringArray().Length).Select(i => $"gwen_swing{i}").ToArray();
        body.IdleWeights = new Dictionary<string, float> { ["Fidget1"] = 0.1f, ["Fidget2"] = 0.1f, ["idle"] = 0.8f };
        body.Repertoire = [.. body.Repertoire.Select(a => Button(a) != null ? a with { Cue = a.Cue with { Level = 0 } } : a)];
        body.Weighs = (attack, flair, level) =>
        {
            if (Button(attack) is not { } button) return attack.Damage + flair;
            var now = weights.Last(w => w.From <= level + 0.0001f);
            return attack.Damage * (button == Punch ? now.Punch : now.Kick) + flair * now.Bonus;
        };
    }

    private static float Built(int hits) => SpiderMan.Varied * (hits - 1) * (hits + 2) / 2f;

    private static string? Button(Attack attack) => attack.Name.Length == 0 || attack.Name[^1] is < '1' or > '5' ? null : attack.Name[..^1] switch { Punch => Punch, Kick => Kick, _ => null };

    private static float Lasts(SpiderMan body, AnimationLibrary library, int hits, Func<int, string> button, Func<string, int, string> clip)
    {
        float dt = 1f / Engine.PhysicsTicksPerSecond;
        int ticks = 0;
        for (int i = 1; i <= hits; ++i)
        {
            string state = $"{button(i)}{i}Close";
            var move = library.GetAnimation(clip(button(i), i));
            float length = (float)move.Length, time = 0f;
            float[] beats = i < hits ? move.GetMeta("chain_times").AsFloat32Array() : [];
            do
            {
                time += dt;
                ++ticks;
            }
            while (body.Logic.Next(GameAssets.Hash(state), body.Kinds[state], Read) == null && time < length + 1f / 30f && !Array.Exists(beats, b => b > time - dt && b < time + dt));

            float Read(uint what) => what switch
            {
                MoveRules.Since or MoveRules.Moment => time,
                MoveRules.Share => time / length,
                MoveRules.Left => 30f * (length - time),
                _ => 0f
            };
        }
        return ticks * dt;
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
