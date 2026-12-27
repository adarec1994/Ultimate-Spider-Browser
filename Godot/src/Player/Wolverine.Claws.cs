using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Wolverine
{
    private enum Dive { None, Falls, Lands }

    private const ulong Brief = 13, Presses = 6;
    private const float Watches = 9f, Answers = 0.65f, Close = 6.5f, Across = 4.4f, Untouched = 0.5f;
    private readonly List<(Vector3 Place, float Radius)> _threats = [];
    private ulong? _grabbing;
    private bool _guarding, _evading;
    private int _hits;
    private float _spoke = -20f;
    public bool Guarding => _guarding;
    public int Parries { get; private set; }

    private protected override (IMark? Mark, int Zone) Seeks(CityLife life, Vector3 way, bool web) =>
        base.Seeks(life, way, web) is var found && found.Zone > CityLife.Targeted && Pushed == Vector3.Zero && IsOnFloor() && base.Seeks(life, Gaze, web) is { Zone: <= CityLife.Targeted } seen ? seen : found;

    private IMark? Sought(float range) => City?.Life is { } life && Seeks(life, Pushed is var push && push != Vector3.Zero ? push.Normalized() : Onward, false) is ({ Around: true } mark, <= CityLife.Targeted) && mark.Place.DistanceTo(Middle) < range ? mark : null;

    private void Speaks(string group, float odds, float pause = 12f)
    {
        if (_clock - _spoke < pause || GD.Randf() > odds) return;
        _spoke = _clock;
        Sounds?.Say(group, "2", "1");
    }

    protected override void PressAttack(string button)
    {
        if (Gripping)
        {
            if (button == "Punch") Slam();
            else Knees();
            return;
        }
        if (_dive != Dive.None) return;
        bool free = !Deaf && !Frozen && !RaceLocked && !Led && !Stricken && !Down && !Mounted && Allows("punch");
        if (free && Plunges()) return;
        if (free && _fast && IsOnFloor() && CurrentAttack == null && Charges(button == "Punch" ? WolverineData.Slide : WolverineData.Lunge1, 13f, Pushed)) return;
        KeepsBlocking();
        base.PressAttack(button);
    }

    private bool Charges(string kind, float range, Vector3 direction)
    {
        var foe = Sought(range);
        return Begin(WolverineData.Charging(kind, foe != null), foe, direction);
    }

    private void Pounces(Vector3 direction)
    {
        if (Occupied || Stricken || Down || !IsOnFloor() || Wall != Vector3.Zero || !Allows("web_splat") || CurrentAttack is { Damage: > 0f }) return;
        Charges(WolverineData.Pounce, 17f, direction);
    }

    private protected override void Starts(Attack attack)
    {
        base.Starts(attack);
        KeepsBlocking();
        (_guarding, _fast, _skid, _hits) = (false, false, 0f, 0);
        _evading = attack.Damage <= 0f && attack.Name is WolverineData.RollsLeft or WolverineData.RollsRight or WolverineData.Springs or WolverineData.Vaults;
        if (attack.Damage > 0f && Engaged && _clock - _fought > 9f) Speaks("threat", 0.45f);
        if (Engaged) _fought = _clock;
    }

    private float _fought = -20f;

    private protected override void Runs(Attack attack, float before, float now, bool landed)
    {
        _evading &= now < Untouched;
        Healing(attack, now);
        if (landed && attack.Style == Style.Heavy)
        {
            Pads.Shake(0.4f, 0.6f, 0.12f);
            Speaks("gloat", 0.12f, 16f);
        }
    }

    private protected override void Ends(Attack attack) => _evading = false;

    private protected override bool Takes(Attack attack, IMark mark, float amount)
    {
        bool plants = attack.Name == WolverineData.Plant;
        if (++_hits > 1 && plants) City?.BeginPropAttack();
        if (City?.Life?.Beaten(mark) == true) return true;
        if (plants && _hits == 1 || WolverineData.Throw(attack.Name) is not { } force) return false;
        var push = Onward * force.X + Up * force.Y;
        mark.Struck(new Blow(amount, Harm.Directed, Onward, "Enter_Prop_Physics", "", attack.Radius, true, attack) { Count = Combat.Blow.Next(), Binds = Ties, Push = GameSpace.ToGodot(push) });
        return true;
    }

    private Attack? _sweep;
    private protected override Attack? Sweeping => _sweep;

    private int Strikes(string name, float damage, string reaction, Vector3 from, Vector3 to, float radius)
    {
        if (City is not { } city) return 0;
        _sweep = new Attack(GameAssets.Hash(name), name, reaction, "Dodge", damage, Style.Heavy, Approach.None, 0f, radius, 3f, false, new Cue(0u, 0u, MoveTree.Nobody, 0f, 1000f, 0f, 1000f, 0, []));
        city.BeginPropAttack();
        city.Strike(from, from, to, radius, damage);
        _sweep = null;
        var swept = city.Life?.Swept;
        foreach (var (surface, at) in swept ?? [])
        {
            Sounds?.Foley("ATTACK_IMPACT", surface, 1f);
            city.Life?.Flash(Impacts, Models.Impacts.Lands, at);
        }
        return swept?.Count ?? 0;
    }

    private const float Hang = 0.14f, Hastening = 120f, Swiftest = 58f, Homes = 15f, Narrow = 2.4f, Widest = 4.2f;
    private Dive _dive;
    private float _dived, _diveFrom;
    private IMark? _under;
    public string Diving => _dive.ToString();

    private bool Plunges()
    {
        if (IsOnFloor() || Wall != Vector3.Zero || Line != WebLine.None || Leaping || CurrentAttack != null || City?.Life is not { } life || Ray(GlobalPosition, GlobalPosition + Vector3.Down * 1.2f) != null) return false;
        var (mark, zone) = life.Seek(Middle, ((Pushed is var push && push != Vector3.Zero ? push.Normalized() : Onward) * 0.6f - Up).Normalized(), false);
        _under = zone <= CityLife.Targeted ? mark : null;
        (_dive, _dived, _diveFrom) = (Dive.Falls, 0f, GlobalPosition.Y);
        PlayOnce(WolverineData.Diving);
        ActionTime = float.PositiveInfinity;
        Sounds?.Say("exert_b", "1", "0");
        return true;
    }

    private void Falls(Vector3 direction, float dt)
    {
        _dived += dt;
        _diveFrom = MathF.Max(_diveFrom, GlobalPosition.Y);
        var flat = direction * 0.5f * Homes;
        if (_under is { Around: true } foe)
        {
            var gap = (foe.Place - Middle).Slide(Up);
            gap -= gap.LimitLength(0.7f);
            flat = (gap.LimitLength(1f) * Homes).LimitLength(gap.Length() / MathF.Max(0.06f, (Middle.Y - foe.Place.Y) / MathF.Max(8f, -Velocity.Y)));
        }
        if (flat.LengthSquared() > 0.5f) Facing = flat.Normalized();
        float down = _dived < Hang ? MathF.Max(Velocity.Y, 0f) * 0.8f : MathF.Max(Velocity.Y - Hastening * dt, -Swiftest);
        Velocity = Velocity.Slide(Up).Lerp(flat, 1f - MathF.Exp(-9f * dt)) + Up * down;
    }

    private void Impales()
    {
        float drop = Math.Clamp((_diveFrom - GlobalPosition.Y) / 25f, 0f, 1f), wide = Mathf.Lerp(Narrow, Widest, drop);
        (_dive, _dived, Velocity) = (Dive.Lands, 0f, Vector3.Zero);
        PlayOnce(WolverineData.Impaling);
        Motion.Snap(Action);
        var at = GlobalPosition + Onward * 0.8f;
        int many = Strikes("WOLVERINE_DIVE", Mathf.Lerp(14f, 32f, drop) * Wrath, "Enter_Prop_Physics", at + Up * 0.3f, at + Up * 1.1f, wide);
        City?.Shake(at, 0f, wide, 30f * drop);
        if (drop > 0.12f) ((VenomEffects)Web).Crush(this, at, drop > 0.5f);
        Sounds?.Play(many > 0 ? "impact" : "jump_landing", 1f);
        Sounds?.Foley("ATTACK_IMPACT", "DEFAULT", 1f);
        City?.Life?.ReportDanger(at);
        Pads.Shake(0.5f, 0.6f + 0.4f * drop, 0.25f);
    }

    private void DiveStep(float dt)
    {
        if (_dive == Dive.None) return;
        if (Stricken || Down || Underwater || _dive == Dive.Falls && (Wall != Vector3.Zero || Line != WebLine.None)) _dive = Dive.None;
        else if (_dive == Dive.Lands && ((_dived += dt) > 0.12f && (ActionTime <= 0.05f || _dived > 0.34f && Pushed != Vector3.Zero) || !IsOnFloor() && _dived > 0.2f)) (_dive, ActionTime) = (Dive.None, 0f);
    }

    private Vector3? Nearest(float range)
    {
        _threats.Clear();
        City?.Life?.Threats(Middle, range, _threats);
        return _threats.Count == 0 ? null : _threats.MinBy(t => t.Place.DistanceSquaredTo(Middle)).Place;
    }

    private bool Dodge(Vector3 direction)
    {
        if (!Allows("dodge") || Nearest(Close) is not { } enemy) return false;
        var gap = (enemy - Middle).Slide(Up);
        if (gap.IsZeroApprox()) return false;
        float angle = Mathf.RadToDeg(gap.SignedAngleTo(direction, Up)), off = MathF.Abs(angle);
        string name = off > 135f ? WolverineData.Springs : off > 35f ? angle > 0f ? WolverineData.RollsLeft : WolverineData.RollsRight : gap.Length() < Across ? WolverineData.Vaults : "";
        if (name == "" || Repertoire.FirstOrDefault(a => a.Name == name) is not { } dodge || City?.Life?.Seek(Middle, gap.Normalized(), false).Mark is not { Alive: true } mark) return false;
        Facing = gap.Normalized();
        return Begin(dodge, mark, direction);
    }

    protected override void PressGrab()
    {
        if (_hold == Hold.Holds) Hurls();
        else if (!Gripping && _dive == Dive.None && Allows("grab")) _grabbing = Engine.GetPhysicsFrames();
    }

    private void Releases(InputEvent input)
    {
        if (_grabbing is not { } since || Binds.Read(input) is not (InputEventKey { Pressed: false, PhysicalKeycode: Key.F } or InputEventJoypadButton { Pressed: false, ButtonIndex: JoyButton.B })) return;
        _grabbing = null;
        if (Engine.GetPhysicsFrames() - since <= Brief) Reaches();
    }

    private void KeepsBlocking()
    {
        if (_grabbing != null) _grabbing = 0;
    }

    private void KeepGuard(Vector3 direction, float dt)
    {
        bool held = !Deaf && (Binds.Down(Key.F) || Binds.Down(JoyButton.B));
        if (_grabbing == null ? held && !Gripping : !held && Engine.GetPhysicsFrames() - _grabbing > Brief) _grabbing = held ? 0 : null;
        _guarding = _grabbing is { } since && Engine.GetPhysicsFrames() - since > Presses && IsOnFloor() && Wall == Vector3.Zero && !Occupied;
        if (!_guarding) return;
        var way = direction.IsZeroApprox() && Nearest(Watches) is { } enemy ? (enemy - Middle).Slide(Up) : direction;
        if (!way.IsZeroApprox() && Action != WolverineData.Parrying) Facing = Turn(Facing, way.Normalized(), Up, dt, 12f, 0.999f);
    }

    private protected override bool Catches(in Blow blow, bool lands)
    {
        bool shot = blow.Kind == Harm.Shot;
        if (!_guarding || blow.Paired || !shot && (blow.Kind != Harm.Directed || blow.Dodge == "")) return false;
        var way = blow.Way.Slide(Up);
        way = way.IsZeroApprox() ? Vector3.Zero : way.Normalized();
        if (way.Dot(Facing) > 0.3f) return false;
        if (!lands) return true;
        ++Parries;
        if (!shot)
        {
            if (way != Vector3.Zero) Facing = -way;
            PlayOnce(WolverineData.Parrying);
            Motion.Snap(Action);
            ActionTime = MathF.Min(ActionTime, Answers);
        }
        Sounds?.Play("punch_blocked", 1f);
        Pads.Shake(0.3f, 0.2f, 0.1f);
        City?.Life?.Flash(Impacts, WolverineEffects.Blocks, GlobalPosition + Up * 1.2f + Onward * 0.65f);
        return true;
    }

    private protected override string Otherwise(string category) =>
        category.StartsWith("Wounded_", StringComparison.OrdinalIgnoreCase) && !category.Contains("Upercut", StringComparison.OrdinalIgnoreCase) ? "wounded_front" :
        category.Equals("Enter_Prop_Physics", StringComparison.OrdinalIgnoreCase) ? Tumbles : Flung;
}
