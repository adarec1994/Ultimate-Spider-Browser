using SpiderBrowser.Online;
using SpiderBrowser.Story;
using System;
using System.IO;

namespace SpiderBrowser.Frontend;

public partial class StoryHud
{
    private const float Drifts = 0.35f;
    private int _chaseWho, _chasePrey, _bossKind, _guestKind;

    private sealed class Meter : StoryEntity
    {
        public override bool Valid => !Gone;
        public override void Destroy() => Gone = true;
    }

    private static float Fill(StoryEntity? who) => who?.Number("MAX_HIT_POINTS") is > 0f and var most ? Math.Clamp(who.Number("HIT_POINTS") / most, 0f, 1f) : 0f;

    internal void WriteBoard(BinaryWriter to)
    {
        to.Write(_map.On);
        to.Write(_clock.On);
        to.Write(Ticking);
        to.Write(Rising);
        to.Write(_race.On);
        to.Write((byte)_runner);
        to.Write((byte)_rival);
        to.Write(_chase.On);
        to.Write((byte)_chaseWho);
        to.Write((byte)_chasePrey);
        to.Write(_boss.On);
        to.Write((byte)_bossKind);
        to.Write(_guest.On);
        to.Write((byte)_guestKind);
        to.Write(ScoreShown);
        to.Write(Score);
        to.Write(Announcing);
        to.Write((sbyte)_medal);
    }

    internal static void ReadBoard(StoryHud? hud, BinaryReader from)
    {
        bool map = from.ReadBoolean(), clock = from.ReadBoolean(), ticking = from.ReadBoolean(), rising = from.ReadBoolean();
        bool race = from.ReadBoolean();
        int runner = from.ReadByte(), rival = from.ReadByte();
        bool chase = from.ReadBoolean();
        int who = from.ReadByte(), prey = from.ReadByte();
        bool boss = from.ReadBoolean();
        int bossKind = from.ReadByte();
        bool guest = from.ReadBoolean();
        int guestKind = from.ReadByte();
        bool scored = from.ReadBoolean();
        float score = from.ReadSingle();
        bool goes = from.ReadBoolean();
        int medal = from.ReadSByte();
        if (hud == null) return;
        hud.MapShown = map;
        if (clock != hud._clock.On) hud.ShowClock(clock);
        (hud.Ticking, hud.Rising, hud.ScoreShown, hud.Score) = (ticking, rising, scored, score);
        if (race != hud._race.On) hud.ShowRace(race);
        hud.SetRunners(runner, rival);
        if (chase != hud._chase.On || chase && (who, prey) != (hud._chaseWho, hud._chasePrey)) hud.ShowChase(chase, who, prey);
        if (boss != hud._boss.On || boss && bossKind != hud._bossKind)
        {
            if (boss) hud.ShowBoss(bossKind, new Meter { Name = "BOSS" });
            else hud.HideBoss();
        }
        if (guest != hud._guest.On || guest && guestKind != hud._guestKind)
        {
            if (guest) hud.ShowGuest(guestKind, new Meter { Name = "GUEST" });
            else hud.HideGuest();
        }
        if (goes && !hud.Announcing) hud._go = 0f;
        if (medal >= 0 && hud._medal < 0)
        {
            (hud._medal, hud._medalTime, hud._medalAge, hud._medalGoes) = (Math.Min(medal, 3), 0f, 0f, false);
            hud._hud.Play("FE_MD_IN");
        }
        else if (medal < 0 && hud._medal >= 0) hud._medalGoes = true;
    }

    internal void WriteMeters(BinaryWriter to)
    {
        to.Write(Clock);
        to.Share(_heroAt);
        to.Write((byte)_racing.Count);
        foreach (var (who, at) in _racing)
        {
            to.Write((ushort)who);
            to.Share(at);
        }
        to.Share(_bossAt);
        to.Share(_chaseAt);
        to.Share(Fill(_bossOf));
        to.Share(Fill(_guestOf));
    }

    internal static void ReadMeters(StoryHud? hud, BinaryReader from)
    {
        float clock = from.ReadSingle(), hero = from.Share();
        var racing = new (int Who, float At)[from.ReadByte()];
        for (int i = 0; i < racing.Length; i++) racing[i] = (from.ReadUInt16(), from.Share());
        float boss = from.Share(), chase = from.Share(), left = from.Share(), other = from.Share();
        if (hud == null || !float.IsFinite(clock)) return;
        if (!hud.Ticking || MathF.Abs(hud.Clock - clock) > Drifts) hud.Clock = clock;
        hud.SetRace(hero, boss);
        hud._racing.Clear();
        foreach (var (who, at) in racing) hud._racing[who] = at;
        hud.SetChase(chase);
        foreach (var (whose, fill) in new[] { (hud._bossOf, left), (hud._guestOf, other) })
            if (whose is Meter meter) (meter.Numbers["HIT_POINTS"], meter.Numbers["MAX_HIT_POINTS"]) = (fill, 1f);
    }
}
