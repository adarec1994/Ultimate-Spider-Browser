using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class Rhino
{
    private const float Rolling = 22f, Farthest = 30f, Cracks = 3.25f, Stubborn = 0.45f;

    private sealed class Wave
    {
        public Vector3 Place, Way;
        public float Gone, Cracked;
    }

    private readonly List<Wave> _waves = [];
    public int Waves => _waves.Count;

    private protected void Rumble(bool strong)
    {
        if (Afar != null) return;
        if (strong)
        {
            Shake(0.1f, 16f, 0.75f);
            Shake(0.04f, 20f, 0.5f);
        }
        else Shake(0.05f, 18f, 0.3f);
        Pads.Shake(strong ? 0.7f : 0.4f, strong ? 1f : 0.6f, strong ? 0.35f : 0.18f);
    }

    private protected virtual void Quake(Vector3 at, float wide, float harm, string name, bool anew = true)
    {
        Strikes(name, harm, "Enter_Prop_Physics", at + Up * 0.3f, at + Up * 1.1f, wide, anew, 9f);
        City?.Shake(at, 0f, wide * 1.3f, 2f * harm);
        City?.Life?.Bowls(at + Up * 0.5f, at + Up * 0.5f, wide * 0.8f, Up * 6f, 3f, 0);
        Flash(RhinoEffects.Pounds, at);
        Flash(RhinoEffects.Rings + (uint)Math.Clamp((int)wide, 0, RhinoEffects.Sizes - 1), at);
        Sounds?.Play("rhi_groundslam", 1f);
        City?.Life?.ReportDanger(at);
        Rumble(true);
    }

    private void Bulldozes(Vector3 before, float dt)
    {
        var ahead = Onward;
        float share = Math.Clamp(_speed / Fastest, 0f, 1f), step = _speed * dt;
        var nose = Middle - Up * 0.5f + ahead * 1.2f;
        _swept += dt;
        bool anew = _swept > 0.5f;
        if (anew) _swept = 0f;
        int hits = Strikes("RHINO_CHARGE", 12f + 13f * share, "Enter_Prop_Physics", nose - ahead * step, nose + ahead * (step + 0.5f), 1.1f, anew, 10f + 10f * share);
        int cars = City?.Life?.Bowls(nose, nose + ahead * (1f + 2f * step), 1f, ahead * (_speed * 1.05f) + Up * (4f + 3f * share), 3f, 0) ?? 0;
        if (++_beat % 3 == 0) City?.RamProps(nose, nose + ahead * (1f + step), 1.4f, 80f);
        if (hits + cars > 0)
        {
            Rumble(cars > 0);
            if (cars > 0)
            {
                Flash(RhinoEffects.Walls, nose + ahead);
                Sounds?.Play("hit_car", 1f);
            }
            _speed *= cars > 0 ? 0.88f : 0.97f;
            City?.Life?.ReportDanger(nose);
        }
        float went = (GlobalPosition - before).Dot(ahead) / dt;
        _blocked = went < 0.45f * _speed ? _blocked + dt : 0f;
        if (_blocked < 0.03f) return;
        if (Walled(ahead) is { } wall)
        {
            if (_speed > Skidded) Crashes(wall);
            else if (_blocked > 0.25f)
            {
                _spent = true;
                Halts();
            }
            else _speed = MathF.Max(4f, went);
            return;
        }
        if (_blocked > Stubborn)
        {
            _spent = true;
            Halts();
            return;
        }
        if (_nudge != 0f) return;
        float side = GD.Randf() < 0.5f ? 1f : -1f;
        foreach (var (place, normal, _) in Touches())
            if (normal.Slide(Up).Dot(ahead) < -0.3f) side = (GlobalPosition - place).Dot(ahead.Cross(Up)) >= 0f ? 1f : -1f;
        _nudge = side * 13f;
    }

    private Hit? Walled(Vector3 ahead)
    {
        var aside = ahead.Cross(Up);
        Hit? met = null;
        int many = 0;
        foreach (float high in new[] { -0.7f, 0.6f })
            foreach (float side in new[] { -0.85f, 0f, 0.85f })
            {
                var from = Middle + Up * high + aside * side;
                if (Ray(from, from + ahead * (Radius + 1.4f), BoxWorld.Solid) is not { } hit || MathF.Abs(hit.Normal.Y) > 0.5f || hit.Normal.Dot(ahead) > -0.5f) continue;
                ++many;
                if (side == 0f || met == null) met = hit;
            }
        return many >= 3 ? met : null;
    }

    private void Crashes(Hit wall)
    {
        Enters(Rush.Crashes, RhinoData.Crashing);
        _spent = true;
        Flash(RhinoEffects.Walls, wall.Position + wall.Normal * 0.2f);
        Sounds?.Play("wall_hit", 1f);
        Sounds?.Play("rhi_groundslam", 0.8f);
        Strikes("RHINO_CRASH", 20f, "Enter_Prop_Physics", Middle, wall.Position, 2.4f, true, 9f);
        City?.Shake(wall.Position, 0f, 7f, 80f);
        City?.Life?.ReportDanger(wall.Position);
        Rumble(true);
    }

    private void Shoulders(float dt)
    {
        bool pushes = IsOnFloor() && !Heaving && _rush == Rush.None && !Gripping && Pushed != Vector3.Zero && Blocked() is { } way && way.Dot(Pushed) > 0.4f;
        _shoves = pushes ? _shoves + dt : 0f;
        if (_shoves < 0.14f) return;
        _shoves = 0f;
        var ahead = Onward;
        var nose = Middle - Up * 0.7f + ahead * 0.9f;
        if (City?.Life?.Bowls(nose, nose + ahead * 0.6f, 0.6f, ahead * 8f + Up * 2.5f, 1.2f, 3) > 0)
        {
            Sounds?.Play("hit_car", 0.7f);
            Rumble(false);
        }
        else City?.RamProps(nose, nose + ahead * 0.6f, 1f, 40f);
    }

    private readonly List<(Vector3 Place, Vector3 Normal, uint Layer)> _touches = [];

    private List<(Vector3 Place, Vector3 Normal, uint Layer)> Touches()
    {
        _touches.Clear();
        for (int i = 0; i < GetSlideCollisionCount(); ++i)
        {
            using var touch = GetSlideCollision(i);
            for (int k = 0; k < touch.GetCollisionCount(); ++k)
                _touches.Add((touch.GetPosition(k), touch.GetNormal(k), (touch.GetCollider(k) as CollisionObject3D)?.CollisionLayer ?? BoxWorld.Solid));
        }
        return _touches;
    }

    private Vector3? Blocked()
    {
        foreach (var (_, normal, layer) in Touches())
            if (normal.Slide(Up) is var off && off.LengthSquared() > 0.25f && (layer & BoxWorld.Solid) == 0) return -off.Normalized();
        return null;
    }

    private float _lands = float.PositiveInfinity;
    private string _struck = "";

    private protected override void Runs(Attack attack, float before, float now, bool landed)
    {
        base.Runs(attack, before, now, landed);
        if (_struck != Assaulting) (_struck, _lands) = (Assaulting, Motion.Times(Assaulting, "attack_times") is [var first, ..] ? first : float.PositiveInfinity);
        if (attack.Name == RhinoData.Shockwave && before < _lands && Pushed == Vector3.Zero && !Engaged) Swings(Gaze, 6f * (now - before));
        if (before < _lands && now >= _lands) Hits(attack);
        if (attack.Name == RhinoData.Roar && before < Bellows && now >= Bellows) Bellow();
        if (attack.Name is RhinoData.Bash or RhinoData.Ram && now >= Motion.Duration(Assaulting) - 0.03f)
        {
            _speed = MathF.Max(Again, _speed);
            Desist();
            if (Triggered) Charges(_speed);
            else Skids();
            return;
        }
        float rests = attack.Name switch { RhinoData.Roar => 1.7f, RhinoData.Dash => 0.45f, RhinoData.Uppercut => 0.75f, _ => 0.38f };
        if (now > _lands + rests && Following == "" && (Pushed != Vector3.Zero || Triggered && !_spent || JumpBuffer > 0f)) Desist();
    }

    private protected virtual float Bellows => (1.3f - 0.3f) / 1.1f;

    private protected virtual void Hits(Attack attack)
    {
        Vector3 ahead = Onward, right = ahead.Cross(Up);
        var life = City?.Life;
        void Sends(string limb, Vector3 speed, float wide)
        {
            var at = Tip(limb) ?? Middle + ahead * 2f;
            if (life?.Bowls(Middle.Lerp(at, 0.5f), at, wide, speed, 2.5f, (int)(0.5f * attack.Damage)) > 0) Sounds?.Play("hit_car", 1f);
        }
        switch (attack.Name)
        {
            case RhinoData.Backhand:
                Sends("BIP01 R HAND", right * 11f + ahead * 6f + Up * 5f, 1f);
                Rumble(false);
                break;
            case RhinoData.BackhandLeft:
                Sends("BIP01 L HAND", -right * 11f + ahead * 6f + Up * 5f, 1f);
                Rumble(false);
                break;
            case RhinoData.Pound:
                Flash(RhinoEffects.Punches, Reached(2.4f));
                Quake(Reached(2.4f), 3.6f, 16f, "RHINO_POUND", false);
                break;
            case RhinoData.Dash:
                Flash(RhinoEffects.Dashes, Tip("BIP01 R HAND") ?? Middle + ahead * 3f);
                Sends("BIP01 R HAND", ahead * 17f + Up * 6f, 1.4f);
                Quake(Reached(3f), 3f, 14f, "RHINO_DASH", false);
                break;
            case RhinoData.Headbutt:
                Sends("BIP01 HEAD", ahead * 5f + Up * 11f, 1.4f);
                Rumble(false);
                break;
            case RhinoData.Stomp: Quake(Reached(1.1f), 5.5f, attack.Damage, "RHINO_STOMP", false); break;
            case RhinoData.Uppercut:
                Sends("BIP01 L HAND", ahead * 6f + Up * 14f, 1.5f);
                Rumble(false);
                break;
            case RhinoData.Shockwave:
                Quake(Reached(3.2f), 3f, 16f, "RHINO_FISTS", false);
                Rouses();
                break;
            case RhinoData.Roar: Quake(Reached(2f), 4f, 10f, "RHINO_ROAR", false); break;
            case RhinoData.Bash:
                Sends("BIP01 R HAND", ahead * 20f + right * 6f + Up * 6f, 1.6f);
                Strikes("RHINO_BASH", attack.Damage, "Enter_Prop_Physics", Middle + ahead, Middle + ahead * 3f, 1.8f, false, 18f);
                Rumble(true);
                break;
            case RhinoData.Ram:
                Sends("BIP01 HEAD", ahead * 14f + Up * 12f, 1.8f);
                Strikes("RHINO_RAM", attack.Damage, "Enter_Prop_Physics", Middle + ahead, Middle + ahead * 2.6f, 2f, false, 15f);
                Rumble(true);
                break;
        }
    }

    private protected virtual void Bellow()
    {
        Rumble(true);
        Strikes("RHINO_BELLOW", 4f, "Enter_Prop_Physics", Middle, Middle + Up * 0.1f, 8f, true, 5f);
        City?.Life?.ReportDanger(GlobalPosition);
        City?.Life?.ReportDanger(GlobalPosition + Onward * 12f);
    }

    private void Rouses()
    {
        var way = Onward;
        if (City?.Life?.Seek(Middle, way, false) is ({ Around: true } mark, _) && (mark.Place - Middle).Slide(Up) is var gap && gap.LengthSquared() > 4f && gap.Normalized().Dot(way) > 0.7f) way = gap.Normalized();
        _waves.Add(new Wave { Place = GlobalPosition + way * 3.4f + Up * 0.1f, Way = way });
    }

    private void Rolls(float dt)
    {
        for (int i = _waves.Count - 1; i >= 0; --i)
        {
            var wave = _waves[i];
            float step = Rolling * dt;
            var next = wave.Place + wave.Way * step;
            var wall = Ray(wave.Place + Up * 1.1f, next + wave.Way * 0.5f + Up * 1.1f, BoxWorld.Solid);
            if (wall is { } met && MathF.Abs(met.Normal.Y) < 0.5f || Ray(next + Up * 1.6f, next + Vector3.Down * 3f, BoxWorld.Solid) is not { } ground || (wave.Gone += step) > Farthest)
            {
                Flash(RhinoEffects.Pounds, wave.Place);
                _waves.RemoveAt(i);
                continue;
            }
            next.Y = ground.Position.Y + 0.1f;
            Strikes("RHINO_WAVE", 20f, "Enter_Prop_Physics", wave.Place + Up * 0.6f, next + Up * 0.6f, 1.3f, false, 9f);
            City?.Life?.Bowls(wave.Place + Up * 0.4f, next + Up * 0.4f, 1.6f, wave.Way * 9f + Up * 9f, 4f, 8);
            wave.Place = next;
            if ((wave.Cracked += step) >= Cracks)
            {
                wave.Cracked = 0f;
                Flash(RhinoEffects.Squibs, next);
                float turn = Mathf.PosMod(MathF.Atan2(-wave.Way.X, -wave.Way.Z), Mathf.Tau);
                Flash(RhinoEffects.Cracks + (uint)((int)MathF.Round(turn / Mathf.Tau * RhinoEffects.Bearings) % RhinoEffects.Bearings), next);
                City?.RamProps(next + Up * 0.5f, next + Up * 0.7f, 1.6f, 60f);
            }
        }
    }

    private protected override bool Takes(Attack attack, IMark mark, float amount)
    {
        if (City?.Life?.Beaten(mark) == true) return true;
        Vector3 ahead = Onward, right = ahead.Cross(Up);
        bool fells = mark is IPrey { Points: var left } && left <= amount;
        var push = attack.Name switch
        {
            RhinoData.Backhand => fells ? right * 10f + ahead * 5f + Up * 5f : Vector3.Zero,
            RhinoData.BackhandLeft => fells ? -right * 10f + ahead * 5f + Up * 5f : Vector3.Zero,
            RhinoData.Pound => ahead * 4f + Up * 7f,
            RhinoData.Dash => ahead * 18f + Up * 6f,
            RhinoData.Headbutt => ahead * 4f + Up * 11f,
            RhinoData.Uppercut => ahead * 6f + Up * 14f,
            _ => Vector3.Zero
        };
        if (push == Vector3.Zero) return false;
        mark.Struck(new Blow(amount, Harm.Directed, push.Slide(Up).Normalized(), "Enter_Prop_Physics", "", attack.Radius, true, attack) { Count = Combat.Blow.Next(), Push = GameSpace.ToGodot(push) });
        return true;
    }

    public override void _Input(InputEvent input)
    {
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && !Led && Binds.Read(input) is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.LeftShoulder })
        {
            Roars();
            return;
        }
        base._Input(input);
    }

    public override void HoldFeed(bool held)
    {
        if (held) Roars();
    }

    private void Roars()
    {
        if (Gripping || Heaving || Stricken || Down || !IsOnFloor() || CurrentAttack != null || _rush is Rush.Crashes or Rush.Soars or Rush.Dives or Rush.Winds) return;
        Halts();
        _spent = Triggered;
        Begin(RhinoData.Roaring, null, Vector3.Zero);
    }
}
