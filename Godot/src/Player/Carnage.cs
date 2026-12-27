using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class Carnage : Venom
{
    internal const string Snares = "Carnage_Snare", Yanks = "Carnage_Yank", Pounds = "Carnage_Pound", Hurls = "Carnage_Hurl", Slams = "Tentacle_Slam_state", Dives = "Carnage_Dive", Smashes = "Carnage_Smash", Feasts = "Carnage_Feast", Spits = "Carnage_Spit";
    internal const float SlamFrom = 0.55f, Lets = 0.267f;
    private const float Sprint = 9.4f, Stroll = 2.6f, Burdened = 0.72f;
    private float _stride = 1f, _step = 1f;

    public override void _Ready()
    {
        base._Ready();
        (_stride, _step) = (RunSpeed, WalkSpeed);
        (RunSpeed, WalkSpeed) = (Sprint, Stroll);
        if (Rig != null) Rig.TreeExiting += Drops;
    }

    internal override bool Bulky => false;
    internal override Reaches Inwards => new(1.1f, 1.6f, 0.9f, 0.4f, 1.2f, 1f);
    internal override Reaches Outwards => new(1f, 1.2f, 1f, 0.4f, 1.2f, 1f);
    internal override float Takeoffs => 0.5f;
    protected override (float Back, float Down) Clinging => (0.42f, 0.4f);
    protected override bool Lunges => true;
    protected override bool Evades => _hold == Hold.Slams || CurrentAttack?.Name == CarnageData.Charge || Assaulting is "dodge_left_state" or "dodge_right_state" or "jump_over_state";
    protected override bool Occupied => base.Occupied || Gripping || _dive != Dive.None;
    protected override bool Unmoved => base.Unmoved || Gripping || _dive != Dive.None;
    private protected override bool Clings => !Gripping && _dive == Dive.None && base.Clings;
    private protected override bool Hurries(Attack next) => next.Damage <= 0f;
    private protected override uint Trigger => CarnageData.Blasts;
    private protected override uint Kept => _kick >= Presses ? CarnageData.KeepsKick : 0u;
    private protected override Attack? Sweeping => _sweep;
    protected override bool WebHeld => Controls.Shot == 0 && base.WebHeld;
    private protected override bool Starves => false;
    private protected override float Tempo(string state) => state switch { "RUN" => RunSpeed / _stride * (HoldsSomeone ? Burdened : 1f), "Walk" => WalkSpeed / _step, _ => 1f };

    private static Attack Blow(string name, float damage, string reaction, float radius) =>
        new(GameAssets.Hash(name), name, reaction, "Dodge", damage, Style.Heavy, Approach.None, 0f, radius, 3f, false, new Cue(0u, 0u, MoveTree.Nobody, 0f, 1000f, 0f, 1000f, 0, []));

    private Attack? _sweep;

    private int Strikes(string name, float damage, string reaction, Vector3 from, Vector3 to, float radius, bool anew = true)
    {
        if (City is not { } city) return 0;
        _sweep = Blow(name, damage, reaction, radius);
        if (anew) city.BeginPropAttack();
        city.Strike(from, from, to, radius, damage);
        _sweep = null;
        var swept = city.Life?.Swept;
        foreach (var (surface, at) in swept ?? [])
        {
            Sounds?.Foley("ATTACK_IMPACT", surface, 1f);
            city.Life?.Flash(Impacts, Impacts.Lands, at);
        }
        return swept?.Count ?? 0;
    }

    private const float Presses = 0.24f, Longest = 2.6f, Least = 0.35f;
    private float _kick, _clock;
    private bool _kickHeld;

    private bool KickKept => _kickHeld || !Deaf && (Binds.Down(Key.E) || Binds.Down(Key.Alt) || Binds.Down(JoyButton.Y));
    public void HoldKick(bool held)
    {
        if (held && !_kickHeld) PressAttack("Kick");
        _kickHeld = held;
    }

    protected override void PressAttack(string button)
    {
        if (Gripping)
        {
            if (button == "Punch") Pound();
            else Slam();
            return;
        }
        if (_dive != Dive.None) return;
        if (button == "Kick" && Line == WebLine.Zip && !WebZip.Crawling && WebZip.Travel > 0f)
        {
            Velocity = WebZip.FlightVelocity;
            Release();
            Air.Begin();
        }
        if (button == "Punch" && Plunges()) return;
        base.PressAttack(button);
    }

    private protected override bool Takes(Attack attack, IMark mark, float amount) => base.Takes(attack, mark, amount) || !attack.Grips && City?.Life?.Beaten(mark) == true;

    private protected override void Runs(Attack attack, float before, float now, bool landed)
    {
        base.Runs(attack, before, now, landed);
        switch (attack.Name)
        {
            case CarnageData.Waits when _kick <= 0f:
                var foe = Sought();
                Begin(CarnageData.Lashing(foe != null), foe, Vector3.Zero);
                break;
            case CarnageData.Charge:
                if (now >= _pushes)
                {
                    Strikes(Aura, 1f, "Wounded_Upper", Middle, Middle + Up * 0.1f, Presence);
                    _pushes = now + 1f;
                }
                if (now is > 0.4f and < Longest) Pads.Shake(0.15f + 0.1f * now, 0.1f * now, 0.08f);
                if (_kick > 0f && now < Longest || now < Least) break;
                float share = Math.Clamp((now - Least) / (Longest - Least), 0f, 1f);
                Begin(CarnageData.Bursting with { Damage = Mathf.Lerp(12f, 26f, share) * CarnageData.Fiercer, Radius = Mathf.Lerp(1f, 1.5f, share) }, null, Vector3.Zero);
                break;
            case CarnageData.Burst when before <= 0.35f && now > 0.35f: Pads.Shake(0.7f, 1f, 0.35f); break;
            case CarnageData.Heals:
                if (WebHeld && Health.Points < Health.Most && Unhurt > 0.05f) break;
                if (Unhurt <= 0.05f) _asked = -Startled;
                Desist();
                break;
        }
    }

    private protected override void Starts(Attack attack)
    {
        base.Starts(attack);
        _pushes = 0f;
    }

    private IMark? Sought() => City?.Life?.Seek(Middle, Pushed is var push && push != Vector3.Zero ? push.Normalized() : Level, false) is ({ Around: true } mark, <= Traffic.CityLife.Targeted) ? mark : null;

    private Vector3 Level => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);

    private const string Aura = "CARNAGE_CHARGE";
    private const float Slowly = 2f, Swiftly = 0.1f, Asks = 0.12f, Startled = 0.6f, Presence = 2f;
    private float _asked, _grown, _pushes;
    private bool Heals => CurrentAttack?.Name == CarnageData.Heals;

    private void Regrows(float dt)
    {
        if (Down || Health.Gone || Health.Points >= Health.Most) _grown = 0f;
        else if ((_grown += dt / (Heals ? Swiftly : Slowly)) >= 1f)
        {
            Health.Add(MathF.Floor(_grown));
            _grown %= 1f;
        }
        if (_asked < 0f) _asked = MathF.Min(0f, _asked + dt);
        else _asked = WebHeld && CurrentAttack == null && !Gripping && !Heaving && _dive == Dive.None && IsOnFloor() && Pushed == Vector3.Zero ? _asked + dt : 0f;
        if (_asked < Asks || Stricken || Down || Health.Points >= Health.Most) return;
        _asked = 0f;
        Begin(CarnageData.Mending, null, Vector3.Zero);
    }

    private enum Dive { None, Falls, Lands }
    private const float Hang = 0.16f, Hastens = 130f, Swiftest = 62f, Homes = 16f, Widest = 6f, Low = 1.6f, Rests = 0.3f;
    private Dive _dive;
    private float _dived, _diveFrom;
    private IMark? _under;

    private bool Plunges()
    {
        if (IsOnFloor() || Wall != Vector3.Zero || Line == WebLine.Swing || Leaping || Stricken || Down || CurrentAttack != null || City?.Life is not { } life) return false;
        if (Line == WebLine.Zip)
        {
            if (WebZip.Crawling || WebZip.Travel <= 0f) return false;
            Velocity = WebZip.FlightVelocity;
            Release();
        }
        var way = Pushed is var push && push != Vector3.Zero ? push.Normalized() : Facing.Slide(Up).Normalized();
        var (mark, zone) = life.Seek(Middle, (way * 0.6f - Up).Normalized(), false);
        _under = zone <= Traffic.CityLife.Targeted ? mark : null;
        (_dive, _dived, _diveFrom) = (Dive.Falls, 0f, GlobalPosition.Y);
        PlayOnce(Dives);
        ActionTime = float.PositiveInfinity;
        return true;
    }

    private void Falls(Vector3 direction, float dt)
    {
        _dived += dt;
        _diveFrom = MathF.Max(_diveFrom, GlobalPosition.Y);
        var flat = _under is { Around: true } foe ? (foe.Place - Middle).Slide(Up).LimitLength(1f) * Homes : direction * 0.5f * Homes;
        if (_under is { Around: true } near) flat = flat.LimitLength((near.Place - Middle).Slide(Up).Length() / MathF.Max(0.06f, (Middle.Y - near.Place.Y) / MathF.Max(8f, -Velocity.Y)));
        if (!flat.IsZeroApprox()) Facing = flat.Normalized();
        float down = _dived < Hang ? MathF.Max(Velocity.Y, 0f) * 0.8f : MathF.Max(Velocity.Y - Hastens * dt, -Swiftest);
        Velocity = Velocity.Slide(Up).Lerp(flat, 1f - MathF.Exp(-9f * dt)) + Up * down;
    }

    private void Smashed()
    {
        float drop = Math.Clamp((_diveFrom - GlobalPosition.Y) / 28f, 0f, 1f), wide = Mathf.Lerp(3.4f, Widest, drop);
        _dive = Dive.Lands;
        _dived = 0f;
        Velocity = Vector3.Zero;
        PlayOnce(Smashes);
        Motion.Snap(Action);
        Quake(GlobalPosition, wide, Mathf.Lerp(14f, 34f, drop) * CarnageData.Fiercer, "CARNAGE_SMASH");
    }

    private void Quake(Vector3 at, float wide, float harm, string name)
    {
        Strikes(name, harm, "Enter_Prop_Physics", at + Up * 0.3f, at + Up * 1.1f, wide);
        City?.Shake(at, wide * 0.6f, wide * 1.4f, harm);
        ((VenomEffects)Web).Crush(this, at);
        Sounds?.Play("vn_jumpland_big", 1f);
        City?.Life?.ReportDanger(at);
        Pads.Shake(0.6f, 1f, 0.3f);
        City?.Jolt();
    }

    protected override void Land(float impact, Vector2 move)
    {
        if (_dive == Dive.Falls) Smashed();
        else base.Land(impact, move);
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        if (Gripping || _dive != Dive.None)
        {
            Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
            return;
        }
        base.WebInput(direction, forward, dt);
    }

    protected override void Jump(Vector3 direction)
    {
        if (_dive != Dive.None || Gripping && _hold != Hold.Holds)
        {
            JumpBuffer = 0f;
            return;
        }
        base.Jump(direction);
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        if (_dive == Dive.Falls)
        {
            Falls(direction, dt);
            return;
        }
        if (_dive == Dive.Lands || Rooted)
        {
            Stays(dt);
            return;
        }
        base.GroundAirStep(direction, HoldsSomeone ? speed * Burdened : speed, dt);
    }

    private void Stays(float dt)
    {
        var step = Vector3.Zero;
        if (Rooted && ActionTime > 0f && Motion.Selected == Action)
        {
            float now = Motion.Duration(Action) - ActionTime;
            step = Carry(Action, now - dt, now).Slide(Up) / dt;
        }
        Velocity = IsOnFloor() ? step - Up * 0.7f : step + Up * (Velocity.Y - 9.8f * 3f * dt);
    }

    public override void ClearInput()
    {
        base.ClearInput();
        (_kick, _asked) = (0f, 0f);
    }

    private protected override void Renew()
    {
        Drops();
        _dive = Dive.None;
        base.Renew();
    }

    protected override void Interrupted()
    {
        base.Interrupted();
        Drops();
        _dive = Dive.None;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        _kick = KickKept ? _kick + dt : 0f;
        if (_dive == Dive.Falls && (Wall != Vector3.Zero || Line != WebLine.None || Underwater)) _dive = Dive.None;
        if (_dive == Dive.Lands && ((_dived += dt) > 0.1f && ActionTime <= Rests || !IsOnFloor() && _dived > 0.2f)) (_dive, ActionTime) = (Dive.None, 0f);
        Grips(dt);
        base._PhysicsProcess(delta);
        Regrows(dt);
        Carries(dt);
        Writhes(dt);
        if (!s_shown && _clock > 1.5f && City is { Hud: { } hud } city && city.ActiveHero == this)
        {
            s_shown = true;
            hud.Say(Moveset, 8f);
        }
    }

    private const string Moveset = "\"Q\" CLAWS     \"E\" TENTACLES     \"F\" GRAB     \"G\" HEAL";
    private static bool s_shown;
}
