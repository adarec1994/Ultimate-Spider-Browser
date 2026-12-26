using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Combat;

internal interface IMark
{
    Vector3 Place { get; }
    Vector3 Chest => Place;
    Vector3 Ahead { get; }
    bool Around { get; }
    bool Standing { get; }
    bool Alive { get; }
    string Surface { get; }
    bool Expects(in Blow blow, float soon);
    bool Struck(in Blow blow);
    void Hang(Vector3 from, float length, Material? web);
}

internal readonly record struct Moment(uint Input, uint Kind, float Since, Vector3 Gap, bool Target, bool Aware, bool Wall, float Level);

internal static class MoveTree
{
    public const uint Jump = 1, Grab = 2, Punch = 4, Kick = 8, Web = 0x10, Leap = 0x20, Again = 0x40000, HoldWeb = 0x100000, Still = 0x200000;
    private const uint AnyWay = 0x7FA00000, Straight = 0x55000000, Slanted = 0x2A800000;
    public const int Nobody = 4, Anybody = 5, Anyhow = 6;
    private const int Never = -100;
    private static readonly uint[] Codes =
    [
        Punch, Kick, Web, Leap, Grab, Jump, Again, 0x80000, HoldWeb, Still, 0x20000, 0x10000, HoldWeb, 0x80000, Again | Punch, Again | Kick, 0x20000, 0x10000
    ];

    public static uint Push(Vector3 stick, Vector3 facing)
    {
        const float narrow = 0.866f, wide = 0.7071f;
        stick = stick.Slide(Vector3.Up);
        if (stick.LengthSquared() <= 1e-4f) return Still;
        stick = stick.Normalized();
        facing = facing.Slide(Vector3.Up).Normalized();
        float ahead = stick.Dot(facing), aside = stick.Dot(facing.Cross(Vector3.Up));
        uint bits = ahead > narrow ? 0x60000000u : ahead > wide ? 0x20000000u : ahead < -narrow ? 0x18000000u : ahead < -wide ? 0x08000000u : 0u;
        return bits | (aside > narrow ? 0x06000000u : aside > wide ? 0x02000000u : aside < -narrow ? 0x01800000u : aside < -wide ? 0x00800000u : 0u);
    }

    private static uint Needed(uint button)
    {
        uint bits = 0;
        for (int i = 0; i < Codes.Length; ++i)
            if ((button >> i & 1) != 0) bits |= Codes[i];
        return bits;
    }

    private static int Pressed(Cue cue, uint input)
    {
        int points;
        if (cue.Push == AnyWay) points = 1;
        else if ((cue.Push & input & Still) != 0) points = 3;
        else if ((cue.Push & input) == 0) return Never;
        else points = (cue.Push & Straight) != 0 ? 3 : (cue.Push & Slanted) != 0 ? 2 : 1;
        uint needed = Needed(cue.Button);
        if ((input & needed) != needed) return Never;
        return points + ((input & ~needed & ~AnyWay) != 0 ? 1 : 2);
    }

    private static int Aimed(Cue cue, in Moment now) => cue.Wants switch
    {
        Nobody => now.Target || now.Aware ? 0 : 10,
        Anybody => now.Aware ? 1 : Never,
        _ => now.Target ? (int)MathF.Floor(10.5f - 2.5f * Math.Clamp(cue.Wants / 7f, 0f, 1f)) : Never
    };

    private static bool Follows(Cue cue, in Moment now)
    {
        foreach (var link in cue.After)
            if (link.Kind == now.Kind && (!link.Timed || now.Since >= link.From && now.Since <= link.To)) return true;
        return false;
    }

    private static bool Reaches(Cue cue, Vector3 gap)
    {
        float flat = new Vector2(gap.X, gap.Z).Length(), high = MathF.Abs(gap.Y);
        return flat >= cue.Near && flat <= cue.Far && high >= cue.Low && high <= cue.High;
    }

    public static Attack? Pick(IReadOnlyList<Attack> table, in Moment now, Random random)
    {
        int most = 0, tied = 0;
        Attack? best = null;
        foreach (var attack in table)
        {
            if (attack.Cue.Level > now.Level + 0.0001f || !Follows(attack.Cue, now) || !Reaches(attack.Cue, now.Gap)) continue;
            int points = Aimed(attack.Cue, now) + Pressed(attack.Cue, now.Input);
            if (attack.Style == Style.Bounce && !now.Wall || points < most) continue;
            tied = points > most ? 1 : tied + 1;
            most = points;
            if (random.Next(tied) == 0) best = attack;
        }
        return best;
    }
}
