using Godot;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const float AidTime = 5f, AidReach = 2.6f, AidRise = 1.8f, Grace = 1.5f, Again = 1f;
    private const byte Woken = 255, Afresh = 254, Lost = 253;
    private const ushort Everyone = ushort.MaxValue;
    private string AllDown => PartnerCount > 1 ? "EVERYONE IS DOWN! RESTARTING..." : "BOTH DOWN! RESTARTING...";
    private float _aid, _waited, _waking;
    private bool _aiding, _fell;
    private byte _toldAid;
    private int _whom = -1, _helper = -1;

    internal bool Paired => Out != null && Others.Any();
    internal bool Aiding => _aiding;
    public float Aid => _aid / AidTime;
    public float Aided { get; private set; }
    internal Ally? Helper => Aided > 0f && AllyOf(_helper) is { Shown: true } ally ? ally : null;
    internal Ally? Needy { get; private set; }
    internal IEnumerable<Ally> Downed => Out == null ? [] : Others.Where(a => a.Down);
    public bool HeroDown => _hero?.Down == true;
    public bool MateDown => Downed.Any();
    public bool MayAid => Needy != null;

    private Ally? Reached() => _hero is { Down: false, Stricken: false, RaceLocked: false } hero
        ? _aiding ? AllyOf(_whom) is { Shown: true, Down: true } held && Near(hero, held) ? held : null
        : Downed.Where(a => Near(hero, a)).MinBy(a => a.Place.DistanceSquaredTo(hero.GlobalPosition)) : null;

    private static bool Near(SpiderMan hero, Ally ally)
    {
        var way = ally.Place - (hero.GlobalPosition + hero.RootOffset);
        return MathF.Abs(way.Y) < AidRise && way.Slide(Vector3.Up).Length() < AidReach;
    }

    internal bool Helps(SpiderMan hero) => hero == _hero && MayAid && hero.IsOnFloor() && hero.MayUse;

    private void Fall() => (_fell, _waited, Aided) = (true, 0f, 0f);

    private void AdvanceAid(float dt)
    {
        if (_hero is not { } hero) return;
        Needy = Reached();
        AidOn(hero, dt);
        if (!hero.Down) (_fell, _waited, Aided) = (false, 0f, 0f);
        _waking -= dt;
        if (Visiting)
        {
            if (hero.Down && !Paired && (_waited += dt) >= Recovers) Rise(hero, 1f);
            return;
        }
        bool staged = Story is { MayLookDown: false };
        if (staged && MateDown && _waking <= 0f && (_fell || !hero.Down)) WakeAll(Woken);
        if (!_fell) return;
        if (Paired)
        {
            if (staged)
            {
                Rise(hero, HalfHealth);
                return;
            }
            if (Others.Any(a => !a.Down))
            {
                _waited = 0f;
                return;
            }
            if ((_waited += dt) < Grace) return;
        }
        _fell = false;
        if (Story != null) Story.HeroBeaten();
        else HeroDeath(hero);
    }

    private const float HalfHealth = 0.5f;

    private void AidOn(SpiderMan hero, float dt)
    {
        if (_aiding && (!MayAid || !hero.Led || !hero.KeepsHold)) LetBe(hero);
        else if (!_aiding && hero.KeepsHold && Helps(hero))
        {
            if (_whom != Needy!.Number) _aid = 0f;
            (_aiding, _whom) = (true, Needy.Number);
            hero.Kneel(Needy.Place);
        }
        if (_aiding)
        {
            hero.Tend(dt);
            _aid += dt;
            if (_aid >= AidTime)
            {
                LetBe(hero);
                _aid = 0f;
                Wake(_whom, Woken);
            }
        }
        else _aid = MateDown ? MathF.Max(0f, _aid - dt) : 0f;
        byte share = (byte)(Math.Clamp(Aid, 0f, 1f) * 25f);
        if (share == _toldAid) return;
        _toldAid = share;
        Tell(_whom, (byte)(share * 4));
    }

    private void LetBe(SpiderMan hero)
    {
        _aiding = false;
        hero.Unlead();
    }

    private void Wake(int whom, byte how)
    {
        _waking = Again;
        Tell(whom, how);
    }

    private void WakeAll(byte how)
    {
        foreach (var ally in Downed.ToArray()) Wake(ally.Number, how);
    }

    private void Tell(int whom, byte what, int? by = null)
    {
        void Say(BinaryWriter to)
        {
            to.Write((ushort)whom);
            to.Write((ushort)(by ?? Seat));
            to.Write(what);
        }
        if (Visiting || whom == Everyone) Out?.Add(News.Aid, Say);
        else if (whom >= 0) Out?.AddTo(whom, News.Aid, Say);
    }

    internal void Restarting()
    {
        Hud?.Crown(AllDown, false);
        Tell(Everyone, Lost);
    }

    internal void WakeMate()
    {
        if (!Visiting) WakeAll(Afresh);
    }

    private void Aids(BinaryReader from)
    {
        int whom = from.ReadUInt16(), by = from.ReadUInt16();
        byte what = from.ReadByte();
        if (!Visiting && whom != Seat)
        {
            Tell(whom, what, by);
            return;
        }
        if (what == Lost)
        {
            Hud?.Crown(AllDown, false);
            return;
        }
        if (what < Lost)
        {
            (Aided, _helper) = (what / 100f, by);
            return;
        }
        if (_hero is not { Down: true } hero) return;
        Rise(hero, what == Woken ? HalfHealth : 1f);
        if (what == Afresh && AllyOf(0) is { Shown: true } ally && ally.Place.DistanceTo(hero.GlobalPosition) > Along) MeetAt(ally.Place);
    }

    private void Rise(SpiderMan hero, float share)
    {
        (_fell, _waited, Aided) = (false, 0f, 0f);
        hero.Rouse(share);
    }
}
