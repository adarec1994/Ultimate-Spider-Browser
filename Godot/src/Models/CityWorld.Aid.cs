using Godot;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.IO;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const float AidTime = 5f, AidReach = 2.6f, AidRise = 1.8f, Grace = 1.5f, Again = 1f;
    private const byte Woken = 255, Afresh = 254, Lost = 253;
    private const string BothDown = "BOTH DOWN! RESTARTING...";
    private float _aid, _waited, _waking;
    private bool _aiding, _fell;
    private byte _toldAid;

    internal bool Paired => Out != null && Partner is { Shown: true };
    internal bool Aiding => _aiding;
    public float Aid => _aid / AidTime;
    public float Aided { get; private set; }
    public bool HeroDown => _hero?.Down == true;
    public bool MateDown => Paired && Partner!.Down;
    public bool MayAid => MateDown && _hero is { Down: false, Stricken: false, RaceLocked: false } hero && Near(hero);

    private bool Near(SpiderMan hero)
    {
        var way = Partner!.Place - (hero.GlobalPosition + hero.RootOffset);
        return MathF.Abs(way.Y) < AidRise && way.Slide(Vector3.Up).Length() < AidReach;
    }

    internal bool Helps(SpiderMan hero) => hero == _hero && MayAid && hero.IsOnFloor() && hero.MayUse;

    private void Fall() => (_fell, _waited, Aided) = (true, 0f, 0f);

    private void AdvanceAid(float dt)
    {
        if (_hero is not { } hero) return;
        AidOn(hero, dt);
        if (!hero.Down) (_fell, _waited, Aided) = (false, 0f, 0f);
        _waking -= dt;
        if (Visiting)
        {
            if (hero.Down && !Paired && (_waited += dt) >= Recovers) Rise(hero, 1f);
            return;
        }
        bool staged = Story is { MayLookDown: false };
        if (staged && MateDown && _waking <= 0f && (_fell || !hero.Down)) Wake(Woken);
        if (!_fell) return;
        if (Paired)
        {
            if (staged)
            {
                Rise(hero, HalfHealth);
                return;
            }
            if (!Partner!.Down)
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
            _aiding = true;
            hero.Kneel(Partner!.Place);
        }
        if (_aiding)
        {
            hero.Tend(dt);
            _aid += dt;
            if (_aid >= AidTime)
            {
                LetBe(hero);
                _aid = 0f;
                Wake(Woken);
            }
        }
        else _aid = MateDown ? MathF.Max(0f, _aid - dt) : 0f;
        byte share = (byte)(Math.Clamp(Aid, 0f, 1f) * 25f);
        if (share == _toldAid) return;
        _toldAid = share;
        Out?.Add(News.Aid, to => to.Write((byte)(share * 4)));
    }

    private void LetBe(SpiderMan hero)
    {
        _aiding = false;
        hero.Unlead();
    }

    private void Wake(byte how)
    {
        _waking = Again;
        Out?.Add(News.Aid, to => to.Write(how));
    }

    internal void Restarting()
    {
        Hud?.Crown(BothDown, false);
        Out?.Add(News.Aid, to => to.Write(Lost));
    }

    internal void WakeMate()
    {
        if (!Visiting && MateDown) Wake(Afresh);
    }

    private void Aids(BinaryReader from)
    {
        byte what = from.ReadByte();
        if (what == Lost)
        {
            Hud?.Crown(BothDown, false);
            return;
        }
        if (what < Lost)
        {
            Aided = what / 100f;
            return;
        }
        if (_hero is not { Down: true } hero) return;
        Rise(hero, what == Woken ? HalfHealth : 1f);
        if (what == Afresh && Partner is { Shown: true } ally && ally.Place.DistanceTo(hero.GlobalPosition) > Along) MeetAt(ally.Place);
    }

    private void Rise(SpiderMan hero, float share)
    {
        (_fell, _waited, Aided) = (false, 0f, 0f);
        hero.Rouse(share);
    }
}
