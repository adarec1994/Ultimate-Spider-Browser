using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private bool Signals(Assault move, float before)
    {
        string? lands = null;
        foreach (var signal in Motion.Signals(move.State))
        {
            if (signal.Time < before || signal.Time >= move.Time) continue;
            if (signal.Is("ATTACK") || signal.Is("ANIM_ACTION"))
            {
                if (move.Bouncing) continue;
                if (move.Slung && move.Mark is { Around: true } caught) caught.Hang(move.Perch, move.Rope, (_web as WebStrand)?.Look);
                if (!Within(move)) move.Missed = true;
                if (!move.Later) lands = signal.Actor;
                if (signal.Is("ATTACK")) Breaks(move, signal.Actor);
            }
            else if (signal.Is("FX_SMALL") || signal.Is("FX_BIG")) lands = signal.Actor;
            else if (signal.Is("ATTACK_BEGIN")) _limbs[signal.Actor] = null;
            else if (signal.Is("ATTACK_END")) _still.Add(signal.Actor);
            else if (signal.Is("WEB_START")) Casts(move, signal.Actor);
            else if (signal.Is("WEB_END")) _web.LetGo(signal.Actor);
        }
        bool struck = lands != null && move.Attack.Harms && move.Attack.Cue.Wants != MoveTree.Nobody && !move.Slung && Land(move, lands);
        Sweep(move);
        return struck;
    }

    private bool Land(Assault move, string limb)
    {
        var at = Tip(limb) ?? Middle;
        if (move.Mark is not { } struck || !Here(struck))
        {
            if (!move.Missed || move.First is not { Around: true }) return false;
            foreach (uint sound in Impacts?.Sounds(Models.Impacts.Blocked) ?? []) Sounds?.Play(sound, 1f);
            City?.Life?.Flash(Impacts, Models.Impacts.Blocked, at);
            return false;
        }
        if (move.Missed) return false;
        float amount = Weighs?.Invoke(move.Attack, _flair, Level) ?? move.Attack.Damage + _flair;
        if (!Takes(move.Attack, struck, amount)) struck.Struck(Blow(move, struck, amount));
        Ring(move, struck.Surface);
        if (Bodily(move.Attack)) City?.Life?.Flash(Impacts, Models.Impacts.Lands, at);
        Shocks(move.Attack, at);
        return true;
    }

    private void Ring(Assault move, string surface)
    {
        if (Motion.Signals(move.State).LastOrDefault(s => s.Is("ATTACK_IMPACT_SOUND")) is not { } sound) return;
        Sounds?.Play(sound.Arg(0), 1f);
        Sounds?.Foley("ATTACK_IMPACT", surface, Models.Impacts.Loudness(sound.Arg(1)));
    }

    private readonly Dictionary<string, Vector3?> _limbs = [];
    private readonly List<string> _still = [];

    private static string? Tentacle(string limb) => SymbioteChain.Names.FirstOrDefault(n => n.Equals(limb.Split('_')[0], StringComparison.OrdinalIgnoreCase));

    internal Vector3? Tip(string limb)
    {
        string[] parts = limb.Split('_');
        string? chain = Tentacle(limb);
        if (chain != null)
        {
            if (parts.Length < 2 || Rig.GetNodeOrNull<SymbioteChain>(chain) is not { } tentacle) return null;
            return tentacle.GlobalTransform * tentacle.Get("Point" + parts[1]).AsVector3();
        }
        int bone = Rig.FindBone(ClipSignal.BoneName(limb)) is >= 0 and var known ? known : Rig.FindBone(limb.ToLowerInvariant());
        return bone < 0 ? null : Rig.GlobalTransform * Rig.GetBoneGlobalPose(bone).Origin;
    }

    private void Sweep(Assault move)
    {
        if (_limbs.Count > 0 && City is { } city)
        {
            var origin = GlobalPosition + Visual.GlobalBasis.Y;
            foreach (string limb in _limbs.Keys.ToArray())
            {
                if (!_limbs.TryGetValue(limb, out var last)) break;
                if (Tip(limb) is not { } point) continue;
                city.Strike(origin, last ?? point, point, move.Attack.Radius, move.Attack.Damage);
                if (_limbs.ContainsKey(limb)) _limbs[limb] = point;
                foreach (var (surface, at) in city.Life?.Swept ?? [])
                {
                    Ring(move, surface);
                    city.Life?.Flash(Impacts, Models.Impacts.Lands, at);
                }
            }
        }
        foreach (string limb in _still) _limbs.Remove(limb);
        _still.Clear();
    }

    private void Breaks(Assault move, string limb)
    {
        if (move.Attack.With != 0 || move.Attack.Damage <= 0f || City is not { } city || Tip(limb) is not { } point) return;
        var up = Visual.GlobalBasis.Y;
        var origin = GlobalPosition + up;
        var lunge = move.Way == Drawn && move.Mark == null && Motion.Path(move.State) is { } path ? Facing.Slide(up).Normalized() * MathF.Max(0f, path.Between(0f, move.Lands).Step.Z) : Vector3.Zero;
        float harm = Repertoire.Where(a => a.Category == move.Attack.Category).Append(move.Attack).Max(a => a.Damage);
        bool hit = city.Smash(origin, point, point + lunge, move.Attack.Radius, harm);
        if (limb.EndsWith(" HAND", StringComparison.OrdinalIgnoreCase) && (point - origin).Slide(up) is var reach && reach.Dot(Facing) > 0.75f)
            hit |= city.Smash(origin, point, origin + reach.Normalized() * 0.75f, MathF.Min(move.Attack.Radius, 0.8f), harm);
        if (hit) Sounds?.Foley("ATTACK_IMPACT", "DEFAULT", 1f);
    }
}
