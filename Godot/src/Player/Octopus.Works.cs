using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Octopus
{
    private enum Deed { None, Combo, Heavy, Sweep, Spin, Guard, Dodge, Grab, Laser, Slam, Whirl, Rise, Sink, Stamp, Poke, Rage, Lands }

    private const float Tapped = 0.22f, Asked = 0.34f, Chase = 24f, Beside = 2.1f, LaserFar = 75f, GrabFar = 16f, CarFar = 11f;
    private readonly List<(Vector3 Place, float Radius)> _threats = [];
    private Deed _deed;
    private string _part = "";
    private float _partTime, _spent, _heft, _tick, _aims = -1f, _asks = -1f, _lull;
    private int _blow, _done;
    private bool _asked, _heavy, _again, _shotWas, _spins;
    private IMark? _mark, _foe;
    private Vector3 _way = Vector3.Forward, _goal;

    public string Deeds => _deed.ToString();
    public int Beams { get; private set; }
    private bool Occupied => _deed is not (Deed.None or Deed.Lands or Deed.Laser) && !(_deed == Deed.Grab && Holding && _part == "holds");
    private float PartLasts => MathF.Max(0.05f, Motion.Duration(Named(_part)));
    private bool PartDone => _partTime >= PartLasts - 0.001f;
    private bool Moved => Pushed != Vector3.Zero || Rushes;
    private bool KickHeld => !Deaf && (Binds.Down(Key.E) || Binds.Down(Key.Alt) || Binds.Down(JoyButton.Y));

    private void Begins(Deed deed, string part)
    {
        (_deed, _spent, _done, _struck, _again) = (deed, 0f, 0, false, false);
        Shifts(part);
    }

    private void Shifts(string part)
    {
        (_part, _partTime) = (part, 0f);
        if (Motion.Selected == Named(part)) Motion.Restart(Named(part));
    }

    private void Ends()
    {
        if (_deed == Deed.Laser) Tell(TellsDark, Middle);
        Beam(false);
        (_deed, _part, _heavy, _again) = (Deed.None, "", false, false);
        Spins(false);
    }

    private void Points(float reach)
    {
        _mark = City?.Life?.InSight(Middle + Up * 0.4f, Gaze, reach, _mark) ?? City?.Life?.Vehicle(Middle + Up * 0.4f, Gaze, MathF.Min(reach, 50f));
        var way = _mark is { } mark ? mark.Place - Middle : Gaze;
        if (!way.IsZeroApprox()) _way = way.Normalized();
    }

    private IMark? Nearby(float reach)
    {
        var way = Pushed is var push && push != Vector3.Zero ? push.Normalized() : Onward;
        var foe = City?.Life?.InSight(Middle + Up * 0.4f, Gaze, reach, null) ?? (City?.Life?.Seek(Middle, way, false) is var (mark, zone) && zone <= CityLife.Targeted ? mark : null);
        return foe != null && foe.Place.DistanceTo(Middle) < reach + (_tall ? Lofty : 0f) ? foe : null;
    }

    private void Squares(Vector3 way)
    {
        if (way.Slide(Up) is var level && level.LengthSquared() > 1e-3f) Facing = level.Normalized();
    }

    protected override void PressAttack(string button)
    {
        if (Climbing || _hooks) return;
        bool kick = button == "Kick";
        if (Holding)
        {
            if (_part != "holds") return;
            if (kick || _load != null) Hurls();
            else Smashes();
            return;
        }
        if (_deed == Deed.Combo && !kick)
        {
            _again = true;
            return;
        }
        if (_deed == Deed.Combo) Ends();
        if (Occupied) return;
        if (_tall)
        {
            Ends();
            _foe = Nearby(13f);
            if (_foe is { } below) Squares(below.Place - Middle);
            Begins(kick ? Deed.Poke : Deed.Stamp, kick ? "tall_poke" : "tall_stamp");
            Sounds?.Play(kick ? "ock_mighty" : "ock_strong", 1f, 1);
            return;
        }
        if (!IsOnFloor() && Ray(Middle, Middle - Up * 2.6f) == null)
        {
            if (kick)
            {
                Begins(Deed.Slam, "slam_in");
                Sounds?.Play("ock_arm", 1f, 2);
                Sounds?.Play("ock_strong", 0.9f, 1);
            }
            else
            {
                Begins(Deed.Whirl, "strike");
                Motion.Snap(Named("strike"));
                _partTime = 0.3f;
                Motion.Advance(0.3);
                Sounds?.Play("ock_arm", 1f, 2);
            }
            return;
        }
        if (kick)
        {
            if (!_heavy) (_heavy, _heft) = (true, 0f);
        }
        else Blows(1);
    }

    private void Blows(int which)
    {
        _blow = which;
        _foe = Nearby(11f);
        _way = _foe is { } foe && (foe.Place - Middle).Slide(Up) is var way && !way.IsZeroApprox() ? way.Normalized() : Pushed is var push && push != Vector3.Zero ? push.Normalized() : Onward;
        Facing = _way;
        Begins(Deed.Combo, "combo" + which);
        Sounds?.Play("ock_arm", 0.8f, 2);
    }

    public override void _Input(InputEvent input)
    {
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && !Led && Binds.Read(input) is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            HoldArms(input.IsPressed());
            return;
        }
        base._Input(input);
    }

    public void HoldArms(bool held)
    {
        if (held)
        {
            if (!Stricken && !Down && _asks < 0f && !_asked) (_asks, _asked) = (0f, true);
            return;
        }
        if (_asks is >= 0f and < Asked && !Occupied && !Holding && !Climbing && !_hooks)
        {
            if (_lull > 0f) Sounds?.Play("ock_iron", 0.5f, 1);
            else if (_tall)
            {
                _foe = Nearby(13f);
                if (_foe is { } below) Squares(below.Place - Middle);
                Begins(Deed.Rage, "tall_rage");
                _lull = 7f;
                Sounds?.Play("ock_boasts", 1f, 1);
            }
            else if (IsOnFloor())
            {
                Begins(Deed.Sweep, "sweep");
                _lull = 2.5f;
                Sounds?.Play("ock_mighty", 1f, 1);
            }
        }
        (_asks, _asked) = (-1f, false);
    }

    private void Powers(bool both, float dt)
    {
        _lull -= dt;
        if (_asks >= 0f && (_asks += dt) > Asked && !Occupied && !Holding && !Climbing && !_hooks && (_tall || IsOnFloor()))
        {
            _asks = -1f;
            if (_deed == Deed.Laser) Ends();
            if (_tall) Begins(Deed.Sink, "tall_down");
            else
            {
                Begins(Deed.Rise, "tall_up");
                (_tall, _height) = (true, GlobalPosition.Y);
                Sounds?.Play("ock_boasts", 1f, 1);
            }
            Sounds?.Play("ock_rise", 1f, 1);
        }
        if (_heavy && !Occupied)
        {
            _heft += dt;
            if (!KickHeld)
            {
                _heavy = false;
                _foe = Nearby(11f);
                Squares(_foe is { } foe ? foe.Place - Middle : Pushed is var push && push != Vector3.Zero ? push : Onward);
                Begins(Deed.Heavy, "heavy");
                Sounds?.Play("ock_mighty", 1f, 1);
            }
            else if (_heft > Tapped)
            {
                _heavy = false;
                Begins(Deed.Spin, "spin_in");
                Sounds?.Play("ock_spins", 1f, 1);
            }
        }
        bool shot = Controls.Shot != 0 && !both;
        bool pressed = shot && !_shotWas;
        _shotWas = shot;
        if (Climbing || _hooks) return;
        if (pressed)
        {
            if (Holding && _part == "holds") Hurls();
            else if (!Occupied && !Holding) _aims = 0f;
        }
        if (_aims < 0f || Occupied || Holding) return;
        if (!shot)
        {
            _aims = -1f;
            if (_deed != Deed.Laser) Snatches();
        }
        else if ((_aims += dt) > Tapped && _deed != Deed.Laser)
        {
            Points(LaserFar);
            Squares(_way);
            Begins(Deed.Laser, _tall ? "tall" : "idle");
            _tick = 0.3f;
            Sounds?.Play("ock_gather", 1f, 1);
            Sounds?.Play("ock_aims", 0.9f, 1);
        }
    }

    private bool Dodges(Vector3 direction)
    {
        _threats.Clear();
        City?.Life?.Threats(Middle, 9f, _threats);
        if (Occupied || Holding || _threats.Count == 0 || !IsOnFloor()) return false;
        var gap = (_threats.MinBy(t => t.Place.DistanceSquaredTo(Middle)).Place - Middle).Slide(Up);
        var way = direction.Normalized();
        bool away = !gap.IsZeroApprox() && way.Dot(gap.Normalized()) < -0.5f;
        Facing = away ? gap.Normalized() : way;
        Begins(Deed.Dodge, away ? "dodge_back" : "dodge_ahead");
        Dusts(Floor(Middle), 1f, false);
        Sounds?.Play("ock_roll", 0.9f, 2);
        Sounds?.Play("ock_rolls", 0.7f, 1);
        return true;
    }

    private void Settles(Vector3 flat, float dt) => Velocity = flat - Up * (IsOnFloor() ? 0.7f : MathF.Min(Deepest, MathF.Max(0f, -Velocity.Y) + Falls * dt));

    private bool Leads(float dt)
    {
        switch (_deed)
        {
            case Deed.None or Deed.Lands or Deed.Laser: return false;
            case Deed.Grab: if (_part == "holds") return false; break;
            case Deed.Dodge or Deed.Combo or Deed.Heavy:
                float now = MathF.Min(_partTime, PartLasts), lands = Hits(0);
                var step = Carry(Named(_part), MathF.Max(0f, now - dt), now) / dt;
                if (_deed != Deed.Dodge && _partTime < lands && _foe is { Around: true } foe)
                {
                    var gap = (foe.Place - Middle).Slide(Up);
                    if (!gap.IsZeroApprox()) Facing = Turn(Onward, gap.Normalized(), Up, dt, 16f, 0.9999f);
                    float left = MathF.Max(dt, lands - _partTime), far = gap.Length() - Beside - 0.9f;
                    step = far > 0.05f ? gap.Normalized() * MathF.Min(far / left, Chase) : Vector3.Zero;
                }
                else if (_deed != Deed.Dodge && _foe is { Around: true } near && near.Place.DistanceTo(Middle) < 2.4f) step = Vector3.Zero;
                Settles(step.Slide(Up), dt);
                return true;
            case Deed.Spin:
                var want = _part == "spin" ? (Pushed is var push && push != Vector3.Zero ? push.Normalized() : Onward) * 14f : Vector3.Zero;
                if (_part == "spin" && want != Vector3.Zero) Facing = Turn(Onward, want.Normalized(), Up, dt, 5f, 0.9999f);
                Settles(Velocity.Slide(Up).MoveToward(want, 45f * dt), dt);
                return true;
            case Deed.Slam:
                Velocity = _part == "slam_in" ? Velocity.MoveToward(Up * 3f, 90f * dt) : _part == "slam" ? Onward * 7f - Up * 50f : Vector3.Down * 0.7f;
                return true;
            case Deed.Whirl:
                Velocity = Velocity.Slide(Up) * MathF.Exp(-2f * dt) + Up * MathF.Max(-3f, Velocity.Y - Falls * 0.4f * dt);
                return true;
        }
        if (_deed == Deed.Guard && Pushed is var turn && turn != Vector3.Zero) Facing = Turn(Onward, turn.Normalized(), Up, dt, 9f, 0.9999f);
        Settles(Velocity.Slide(Up).MoveToward(Vector3.Zero, 70f * dt), dt);
        return true;
    }

    private float Hits(int which) => Motion.Times(Named(_part), "hits") is var hits && which < hits.Length ? hits[which] : float.PositiveInfinity;

    private void Cuts(Vector3 at, float wide, float harm, string reaction, float flings, string name)
    {
        Strikes(name, harm, reaction, Middle, at, wide, true, flings);
        City?.Life?.Bowls(Middle, at, wide * 0.7f, Onward * (2f + flings * 0.3f), 1.5f, 6);
        City?.Life?.ReportDanger(at);
    }

    private void Stomps_(Vector3 at, float wide, float harm, bool great)
    {
        var ground = Floor(at);
        Shines(One("stomp", 2), ground, great ? 1.7f : 1.1f);
        Dusts(ground, great ? 1.9f : 1.3f, true);
        Strikes("OCTOPUS_STAMP", harm, "Enter_Prop_Physics", ground + Up * 0.4f, ground + Up * 0.9f, wide, true, great ? 12f : 8f);
        City?.Life?.Blasts(ground + Up * 0.5f, wide * 0.7f, harm * 0.6f);
        City?.Life?.Bowls(ground, ground + Up, wide, Up * 4f, 2f, 8);
        City?.Shake(ground, 0f, wide * 1.3f, harm * 2f);
        City?.Life?.ReportDanger(ground);
        float near = Math.Clamp(1.1f - ground.DistanceTo(Middle) / 60f, 0.3f, 1f);
        Sounds?.Play("ock_ground", near, 3);
        Sounds?.Play("ock_stomp", near, 3);
        Pads.Shake(great ? 0.8f : 0.5f, great ? 1f : 0.7f, 0.2f);
        if (Afar == null) Shake(great ? 0.1f : 0.05f, 15f, great ? 0.35f : 0.2f);
    }

    private Vector3 Aims(int arm, float reach) => _foe is { Around: true } foe && foe.Place.DistanceTo(Middle) < reach ? foe.Place : Claw(arm);

    private void Lunges_(int arm, Vector3 at, float lands, float lead = 0.13f, float trail = 0.09f)
    {
        if (_partTime > lands - lead && _partTime < lands + trail) Reaches(arm, at, at - Middle, 1f, 0.45f);
    }

    private void Works(float dt)
    {
        if (Afar != null) return;
        _spent += dt;
        _partTime += dt;
        switch (_deed)
        {
            case Deed.Lands when PartDone || Pushed != Vector3.Zero && _partTime > 0.12f: _deed = Deed.None; break;
            case Deed.Dodge when PartDone || _partTime > 0.46f && Moved: Ends(); break;
            case Deed.Combo: Combos(); break;
            case Deed.Heavy:
                for (int i = 0; i < 2; ++i)
                {
                    int arm = i == 0 ? UpperLeft : UpperRight;
                    if (_foe is { Around: true }) Lunges_(arm, Aims(arm, 6.5f) + Up * 0.1f, Hits(i));
                    if (_done != i || _partTime < Hits(i)) continue;
                    ++_done;
                    var at = Aims(arm, 6.5f);
                    Shines(i == 0 ? One("hit", 2) : "bighit", at, i == 0 ? 0.55f : 0.8f);
                    Cuts(at, i == 0 ? 2f : 2.6f, i == 0 ? 13f : 24f, i == 0 ? "Wounded_Big_Front" : "Enter_Prop_Physics", i == 0 ? 0f : 15f, "OCTOPUS_HEAVY" + i);
                    Sounds?.Play("ock_hit", 1f, 2);
                    Sounds?.Play("ock_swing", 0.8f, 1);
                    Pads.Shake(0.5f, 0.7f, 0.15f);
                }
                if (PartDone || _done > 1 && _partTime > Hits(1) + 0.3f && Moved) Ends();
                break;
            case Deed.Sweep:
                for (int i = 0; i < 2; ++i)
                {
                    if (_done != i || _partTime < Hits(i)) continue;
                    ++_done;
                    Strikes("OCTOPUS_SWEEP" + i, 16f, "Enter_Prop_Physics", Middle, Middle + Up * 0.1f, i == 0 ? 5f : 6.5f, true, 13f);
                    City?.Life?.Bowls(Middle, Middle + Up * 0.1f, 5f, Up * 5f, 4f, 12);
                    City?.Shake(Middle, 0f, 6.5f, 40f);
                    City?.Life?.Blasts(Middle, 4.5f, 9f);
                    City?.Life?.ReportDanger(Middle);
                    Dusts(Floor(Middle + Onward * (i == 0 ? 3f : -3f)), 1.4f, false);
                    Sounds?.Play("ock_swing", 1f, 2);
                    Sounds?.Play("ock_arm", 1f, 2);
                    Pads.Shake(0.7f, 0.8f, 0.2f);
                }
                if (PartDone || _done > 1 && _partTime > Hits(1) + 0.35f && Moved) Ends();
                break;
            case Deed.Spin: Spinning(dt); break;
            case Deed.Guard:
                if (_part == "guard_in" && PartDone) Shifts("guard");
                if (_part == "guard_hit" && PartDone) Shifts("guard");
                if (_part is "guard" or "guard_in" && !Sinks) Shifts("guard_out");
                else if (_part == "guard_out" && (PartDone || Moved)) Ends();
                break;
            case Deed.Grab: Grabbing(dt); break;
            case Deed.Laser: Lasers(dt); break;
            case Deed.Slam:
                if (_part == "slam_in" && PartDone) Shifts("slam");
                else if (_part == "slam" && (IsOnFloor() || _partTime > 0.1f && Velocity.Y > -5f || _partTime > 4f || City?.IsWater(GlobalPosition) == true))
                {
                    Shifts("slam_out");
                    Stomps_(Middle + Onward * 1.2f, 6f, 28f, true);
                    Sounds?.Play("ock_mighty", 1f, 1);
                }
                else if (_part == "slam_out" && (PartDone || _partTime > 0.45f && Moved)) Ends();
                break;
            case Deed.Whirl:
                if (_done == 0 && _partTime >= Hits(0))
                {
                    ++_done;
                    Strikes("OCTOPUS_WHIRL", 20f, "Enter_Prop_Physics", Middle, Middle + Up * 0.1f, 6.5f, true, 12f);
                    City?.Life?.Bowls(Middle, Middle + Up * 0.1f, 5f, Up * 4f, 3f, 10);
                    City?.Life?.Blasts(Middle, 4f, 8f);
                    City?.Life?.ReportDanger(Middle);
                    Sounds?.Play("ock_swing", 1f, 2);
                    Sounds?.Play("ock_rush", 1f, 1);
                    Sounds?.Play("ock_strong", 0.9f, 1);
                    Pads.Shake(0.6f, 0.7f, 0.2f);
                }
                if (PartDone || _done > 0 && (IsOnFloor() || _partTime > Hits(0) + 0.3f && Moved)) Ends();
                break;
            case Deed.Rise when PartDone: Ends(); break;
            case Deed.Sink when PartDone:
                Ends();
                (_tall, _leapt) = (false, false);
                break;
            case Deed.Stamp: Towering([UpperLeft, UpperRight, LowerLeft, LowerRight], 20f, 3.6f, false); break;
            case Deed.Poke: Towering([UpperLeft], 11f, 2.6f, true); break;
            case Deed.Rage: Towering([UpperLeft, UpperRight, UpperLeft, UpperRight, UpperLeft, UpperRight, UpperLeft], 17f, 3.6f, true); break;
            case Deed.None when Sinks && IsOnFloor() && !_tall && !Holding && _asks < 0f && !_heavy:
                Begins(Deed.Guard, "guard_in");
                Sounds?.Play("ock_hum", 0.9f, 1);
                break;
        }
        if (_deed is not Deed.Grab && Holding) Frees();
    }

    private void Towering(int[] arms, float harm, float wide, bool last)
    {
        int many = Motion.Times(Named(_part), "hits").Length;
        for (int i = _done; i < Math.Min(many, _done + 2); ++i)
        {
            int arm = arms[i % arms.Length];
            bool great = last && i == many - 1 || _deed == Deed.Rage && i == 5;
            if (_partTime > Hits(i) - 0.14f && _partTime < Hits(i) + 0.03f)
            {
                _threats.Clear();
                City?.Life?.Threats(Floor_(Middle) + Onward * 5f, 9f, _threats);
                var goal = _threats.Count > 0 ? _threats.OrderBy(t => t.Place.DistanceSquaredTo(Middle)).ElementAt(i % Math.Min(3, _threats.Count)).Place : Claw(arm) with { Y = Floor_(Middle).Y };
                _goal = Floor(goal);
                Reaches(arm, _goal, Vector3.Down + (_goal - Middle).Slide(Up).Normalized() * 0.3f, 1f, 0.5f);
            }
            if (i != _done || _partTime < Hits(i)) continue;
            ++_done;
            Stomps_(_goal == Vector3.Zero ? Claw(arm) : _goal, great ? wide * 1.7f : wide, great ? harm * 1.8f : harm, great);
            Sounds?.Play("ock_hit", 0.9f, 2);
            if (great) Sounds?.Play("ock_strong", 1f, 1);
        }
        if (PartDone) Ends();
    }

    private Vector3 Floor_(Vector3 at) => Ray(at, at - Up * 12f, BoxWorld.Solid) is { } ground ? ground.Position : at - Up * 4f;

    private void Combos()
    {
        float lands = Hits(0);
        int[] arms = _blow == 1 ? [UpperRight] : _blow == 2 ? [UpperLeft] : [UpperRight, UpperLeft];
        bool last = _blow == 3;
        if (_foe is { Around: true } && !_struck)
            foreach (int arm in arms) Lunges_(arm, Aims(arm, 6f) + Up * 0.1f, lands);
        if (!_struck && _partTime >= lands)
        {
            _struck = true;
            var at = Aims(arms[0], 6f);
            Shines(last ? "bighit" : One("hit", 2), at, last ? 0.7f : 0.45f);
            Cuts(at, last ? 2.6f : 1.8f, last ? 19f : 11f, last ? "Enter_Prop_Physics" : "Wounded_Upper", last ? 13f : 0f, "OCTOPUS_COMBO" + _blow);
            if (last) Dusts(Floor(at), 1.3f, true);
            Sounds?.Play("ock_hit", 0.95f, 2);
            Sounds?.Play("ock_swing", 0.7f, 1);
            Sounds?.Play(last ? "ock_strong" : "ock_light", 0.8f, 1);
            Pads.Shake(0.4f, last ? 0.8f : 0.4f, 0.12f);
        }
        if (_struck && _again && _blow < 3 && _partTime >= lands + 0.14f) Blows(_blow + 1);
        else if (PartDone || _struck && _partTime > lands + (last ? 0.45f : 0.3f) && Moved) Ends();
    }

    private void Spinning(float dt)
    {
        if (_part == "spin_in")
        {
            if (!PartDone) return;
            Shifts("spin");
            _tick = 0f;
            Spins(true);
            return;
        }
        if (_part == "spin")
        {
            if ((_tick -= dt) <= 0f)
            {
                _tick = 0.16f;
                Strikes("OCTOPUS_SPIN", 7f, "Wounded_Big_Front", Middle, Middle + Onward * 1f, 4f, true, 9f);
                City?.Life?.Bowls(Middle, Middle + Onward, 3f, Onward * 5f + Up * 3f, 2f, 6);
                City?.Life?.Blasts(Middle + Onward * 1.5f, 2.4f, 6f);
                City?.Life?.ReportDanger(Middle);
                Sounds?.Play("ock_stomp", 0.6f, 3);
                Sounds?.Play("ock_swing", 0.6f, 2);
                Dusts(Floor(Middle), 1.1f, false);
                Pads.Shake(0.4f, 0.4f, 0.1f);
            }
            if (KickHeld && _spent < 4.5f || _partTime < 0.3f) return;
            Spins(false);
            Shifts("spin_out");
            _done = 0;
            return;
        }
        if (_done == 0 && _partTime > 0.34f)
        {
            ++_done;
            Stomps_(Middle + Onward * 2.2f, 4f, 18f, false);
            Sounds?.Play("ock_strong", 1f, 1);
        }
        if (PartDone || _partTime > 0.6f && Moved) Ends();
    }

    private protected override bool Catches(in Blow blow, bool lands)
    {
        if (_deed != Deed.Guard || _part is "guard_out" || blow.Paired || blow.Kind is not (Harm.Directed or Harm.Shot)) return false;
        var way = blow.Way.Slide(Up);
        if (!way.IsZeroApprox() && way.Normalized().Dot(Onward) > 0.75f) return false;
        if (!lands) return true;
        Shifts("guard_hit");
        Sounds?.Play("ock_guard", 0.9f, 3);
        Pads.Shake(0.3f, 0.3f, 0.1f);
        var at = Middle + Onward * 1.1f + Up * 0.3f;
        Shines(One("hit", 2), at, 0.4f);
        if (blow.Kind == Harm.Directed) Strikes("OCTOPUS_PARRY", 7f, "Knock_Down_Blow", Middle, Middle - way.Normalized() * 1.6f, 1.2f, true, 5f);
        return true;
    }

    private void Lasers(float dt)
    {
        bool on = Controls.Shot != 0 && !Controls.Zip;
        Points(LaserFar);
        if (_way.Slide(Up) is var level && level.LengthSquared() > 1e-3f) Facing = Turn(Onward, level.Normalized(), Up, dt, 14f, 0.9999f);
        var from = Middle + Up * 1.2f;
        var goal = _mark is { Around: true } mark ? mark.Place + Up * 0.15f : Ray(Camera.GlobalPosition + Gaze * 5f, Camera.GlobalPosition + Gaze * 130f) is { } seen && (seen.Position - from).Normalized().Dot(Gaze) > 0.6f ? seen.Position : from + Gaze * LaserFar;
        var way = (goal - from).Normalized();
        var at = Meets(from, from + way * MathF.Min(LaserFar, from.DistanceTo(goal) + 1.5f), 0.4f) ?? goal;
        _goal = at;
        if (_shines == null && _tick > 0f && StormFx.Make("glint", OctopusData.Effects) is { } glint && GetParent() is { } world)
        {
            (_shines = glint).Follows = () => new Transform3D(Basis.Identity, Claw(UpperRight) + _way * 0.5f);
            glint.Size = 0.35f;
            world.AddChild(glint);
        }
        if (_spent > 0.3f && on)
        {
            Beam(true);
            Sounds?.Hold("ock_beam", 0.9f, 1f);
            if ((_tick -= dt) <= 0f)
            {
                _tick = 0.12f;
                ++Beams;
                Shines(Beams % 2 == 0 ? One("hit", 2) : "sparks", at - way * 0.15f, 0.28f);
                City?.Life?.Blasts(at - way * 0.15f, 1.4f, 3.5f);
                City?.Life?.ReportDanger(at);
                Tell(TellsBeam, at);
                if (Beams % 6 == 1) Sounds?.Play("ock_laser", 0.7f, 2);
                Pads.Shake(0.2f, 0.2f, 0.12f);
            }
        }
        else _tick -= dt;
        if (!on && _spent > 0.4f) Ends();
    }

    private Vector3? Meets(Vector3 from, Vector3 to, float spare)
    {
        var solid = Ray(from, to)?.Position;
        var body = City?.Life?.Along(from, to, spare);
        return body is { } him && (solid is not { } wall || him.DistanceSquaredTo(from) < wall.DistanceSquaredTo(from)) ? him : solid;
    }
}
