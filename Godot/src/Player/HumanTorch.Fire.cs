using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class HumanTorch
{
    private enum Act { None, Throws, StreamsIn, Streams, StreamsOut, Hits, Lifts, Rises, SlamsIn, Slams, Lands, Dives, DashesIn, Dashes, DashesOut, Spins, NovasIn, NovasHeld, Novas, Dodges, Guards, Parries, Boasts }

    private const float Sighted = 75f, CarSight = 50f, Untouched = 0.45f, Steadies = 1.2f, Pressed = 0.26f, Beside = 1.25f, HitRange = 13f, HitSpeed = 36f;
    private const float BallHarm = 12f, BallWide = 2.2f, Refire = 0.3f, Holds = 0.3f, StreamFar = 11f, StreamOften = 0.14f, StreamHarm = 4.5f, StreamLasts = 4f, StreamRests = 0.7f;
    private const float RiseAt = 0.39f, RiseSpeed = 21f, High = 4.5f, SlamSpeed = 46f, DashSpeed = 42f, DashLasts = 0.46f, DashRests = 1.1f, SpinFrom = 0.24f, SpinTo = 1.62f, SpinWide = 4.4f, NovaWide = 14f, NovaRests = 7f, NovaLeast = 0.45f, NovaMost = 2f;
    private const string RightHand = "BIP01 R HAND", LeftHand = "BIP01 L HAND";

    private readonly record struct Punch(string Pose, float[] At, float Harm, string Reaction, float Chains, bool Heavy = false);

    private static readonly Punch[] Combo =
    [
        new(TorchData.Hit1, [0.2f], 9f, "Wounded_Upper", 0.32f), new(TorchData.Hit2, [0.15f, 0.24f], 6f, "Wounded_Upper", 0.36f),
        new(TorchData.Hit3, [0.24f, 0.3f], 7f, "Wounded_Upper", 0.44f), new(TorchData.Hit4, [0.49f], 20f, "Enter_Prop_Physics", 9f, true)
    ];

    private readonly List<(Vector3 Place, float Radius)> _threats = [];
    private (int Left, int Right) _palms = (-1, -1);
    private Act _act;
    private string _pose = "";
    private bool _left, _wants, _again, _comet, _struck, _guards;
    private int _hit, _done;
    private float _since, _feeding = -1f, _pressing, _refire, _tick, _rests, _novas, _cheers, _strong, _boasts, _steady;
    private IMark? _mark, _prey;
    private Vector3 _way = Vector3.Forward, _dodge;

    public string Acting => _act.ToString();
    public int Balls { get; private set; }
    public int Booms { get; private set; }
    public int Parries { get; private set; }
    public bool Guarding => _act is Act.Guards or Act.Parries;
    private bool Firing => _act is Act.Throws or Act.StreamsIn or Act.Streams;
    private bool Busy => _act is not (Act.None or Act.Throws or Act.StreamsIn or Act.Streams or Act.StreamsOut or Act.Boasts);
    private float Inclined => _act is Act.Throws or Act.StreamsIn or Act.Streams or Act.Hits or Act.Dashes or Act.DashesIn ? Math.Clamp(MathF.Asin(Math.Clamp(_way.Y, -1f, 1f)), -1f, 0.9f) * (_act == Act.Dashes ? 1f : 0.8f) : 0f;
    private string? Pose() => _act == Act.None ? null : _pose;
    private float Lasts => Motion.Duration(_pose);

    internal void Equip(Skeleton3D rig, TorchEffects effects)
    {
        Effects = effects;
        _palms = (Joint(rig, LeftHand), Joint(rig, RightHand));
        Kindles(rig);
    }

    private static int Joint(Skeleton3D rig, string name) => rig.FindBone(ClipSignal.BoneName(name)) is >= 0 and var bone ? bone : rig.FindBone(name.ToLowerInvariant());
    private Vector3 At(int bone) => bone >= 0 ? (Rig.GlobalTransform * Rig.GetBoneGlobalPose(bone)).Origin : Middle;
    private Vector3 Hand(bool left) => At(left ? _palms.Left : _palms.Right);
    internal Vector3 Heart => Middle;
    internal Vector3 Palms => (Hand(true) + Hand(false)) * 0.5f;

    private void Enters(Act act, string pose)
    {
        (_act, _pose, _since, _struck, _again, _done, _tick) = (act, pose, 0f, false, false, 0, 0f);
        if (Motion.Selected == pose) Motion.Restart(pose);
    }

    private void Leaves()
    {
        Ceases();
        Charges(false);
        (_act, _pose, _feeding, _mark, _prey, _comet, _idles) = (Act.None, "", -1f, null, null, false, 0f);
    }

    private IMark? Aimed(float reach) => City?.Life?.InSight(Middle + Up * 0.4f, Gaze, reach, _mark) ?? City?.Life?.Vehicle(Middle + Up * 0.4f, Gaze, MathF.Min(reach, CarSight));

    private void Points(float reach)
    {
        _mark = Aimed(reach);
        var way = _mark is { } mark ? mark.Place + Up * 0.1f - Middle : Gaze;
        if (!way.IsZeroApprox()) _way = way.Normalized();
    }

    private void Squares()
    {
        if (_way.Slide(Up) is var level && level.LengthSquared() > 1e-3f) Facing = level.Normalized();
    }

    private bool Dodge(Vector3 direction)
    {
        _threats.Clear();
        City?.Life?.Threats(Middle, 9f, _threats);
        if (Busy || _threats.Count == 0) return false;
        var gap = (_threats.MinBy(t => t.Place.DistanceSquaredTo(Middle)).Place - Middle).Slide(Up);
        if (gap.IsZeroApprox()) return false;
        _dodge = direction.Slide(Up).Normalized();
        bool back = gap.Normalized().Dot(_dodge) < -0.5f;
        Facing = back ? -_dodge : _dodge;
        Leaves();
        Enters(Act.Dodges, back ? TorchData.DodgesBack : TorchData.DodgesAhead);
        Sounds?.Play("torch_launch", 0.8f, 2);
        return true;
    }

    protected override void PressAttack(string button)
    {
        if (button == "Kick")
        {
            Kicks();
            return;
        }
        if (_act == Act.Hits) _again = true;
        if (Busy) return;
        _hit = 0;
        Punches();
    }

    private void Punches()
    {
        _prey = _prey is { Around: true, Alive: true } same && same.Place.DistanceTo(Middle) < HitRange ? same
            : Aimed(HitRange) ?? (City?.Life?.Seek(Middle, Onward, false) is var (mark, zone) && zone <= Traffic.CityLife.Targeted ? mark : null);
        if (_prey != null && _prey.Place.DistanceTo(Middle) > HitRange) _prey = null;
        _way = _prey is { } prey && (prey.Place - Middle) is var way && !way.IsZeroApprox() ? way.Normalized() : Pushed is var pushed && !pushed.IsZeroApprox() ? pushed.Normalized() : Onward;
        Ceases();
        Enters(Act.Hits, Combo[_hit].Pose);
        if (_prey == null) Squares();
        Sounds?.Play("torch_swing", 0.8f, 3);
        Cheers("torch_shouts", _hit == 3 ? 0.4f : 0.06f);
    }

    private void Kicks()
    {
        if (_act == Act.Rises && _since > RiseAt + 0.12f)
        {
            Enters(Act.Dives, TorchData.Dives);
            _comet = true;
            Sounds?.Play("torch_launch", 1f, 2);
            return;
        }
        if (Busy) return;
        Leaves();
        if (Over(High) is { } low && low < High)
        {
            Enters(Act.Rises, TorchData.Rises);
            Charges(true);
            Sounds?.Play("torch_charge", 0.7f, 1);
            return;
        }
        _comet = false;
        Enters(Act.SlamsIn, TorchData.SlamsIn);
        Sounds?.Play("torch_launch", 0.9f, 2);
    }

    private void Cheers(string group, float often)
    {
        if (_cheers > 0f || GD.Randf() > often) return;
        _cheers = 7f;
        Sounds?.Say(group, "2", "1");
    }

    public override void _Input(InputEvent input)
    {
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && !Led && Binds.Read(input) is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            HoldSpecial(input.IsPressed());
            return;
        }
        base._Input(input);
    }

    public void HoldSpecial(bool held)
    {
        if (held)
        {
            if (_wants) return;
            _wants = true;
            if (!Busy && !Stricken && !Down && !Underwater) _feeding = 0f;
            return;
        }
        if (_feeding is >= 0f and < Pressed && !Busy)
        {
            Leaves();
            Enters(Act.Spins, TorchData.Spins);
            Sounds?.Play("torch_launch", 1f, 2);
        }
        (_feeding, _wants) = (-1f, false);
    }

    private bool SpecialHeld => !Deaf && (Binds.Down(Key.G) || Binds.Down(JoyButton.LeftShoulder));
    private bool Grazes => IsOnFloor() || Over(1.6f) is < 1.25f;

    private void ActStep(float dt)
    {
        _since += dt;
        _refire -= dt;
        _rests -= dt;
        _novas -= dt;
        _steady -= dt;
        if (Stricken) (_steady, _feeding) = (Steadies, -1f);
        _cheers -= dt;
        if ((Stricken || Down || Underwater) && _act != Act.None) Leaves();
    }

    private void Powers(bool both, float dt)
    {
        _guards = Sinks && Grazes && Controls.Swing == 0;
        if (_guards && !Busy && !Firing && Pushed == Vector3.Zero)
        {
            Leaves();
            Enters(Act.Guards, TorchData.Guards);
            return;
        }
        if (_wants && _feeding < 0f && !Busy && SpecialHeld) _feeding = Pressed * 0.5f;
        if (_feeding >= 0f && !Busy && (_feeding += dt) > Pressed) Gathers();
        _pressing = Controls.Shot != 0 ? _pressing + dt : 0f;
        if (both && _rests <= 0f && !Busy)
        {
            Leaves();
            Points(Sighted * 0.6f);
            Squares();
            Enters(Act.DashesIn, TorchData.DashesIn);
            Sounds?.Play("torch_charge", 0.7f, 1);
        }
        else if (Controls.Shot != 0 && !Busy && !both && _refire <= 0f)
        {
            if (_pressing > Holds && _act == Act.Throws && _struck)
            {
                if (_mark is { Around: true, Alive: true } far && far.Place.DistanceTo(Middle) > StreamFar + 3f) Throws();
                else Enters(Act.StreamsIn, TorchData.StreamsIn);
            }
            else if (_act is Act.None or Act.StreamsOut or Act.Boasts || _act == Act.Throws && _struck && _pressing <= dt * 1.5f) Throws();
        }
    }

    private void Throws()
    {
        Points(Sighted);
        _left = !_left;
        Enters(Act.Throws, _left ? TorchData.ThrowsLeft : TorchData.ThrowsRight);
        _refire = Refire;
    }

    private Vector3? Sighting(Vector3 from) =>
        Ray(Camera.GlobalPosition + Gaze * 5f, Camera.GlobalPosition + Gaze * 130f) is { } seen && (seen.Position - from).Normalized().Dot(Gaze) > 0.6f ? seen.Position : null;

    internal Vector3? Meets(Vector3 from, Vector3 to, float spare)
    {
        var solid = Ray(from, to)?.Position;
        var body = City?.Life?.Along(from, to, spare);
        return body is { } him && (solid is not { } wall || him.DistanceSquaredTo(from) < wall.DistanceSquaredTo(from)) ? him : solid;
    }

    private void Hurls()
    {
        Balls++;
        var from = Hand(_left);
        if (_mark is not { Around: true }) _mark = Aimed(Sighted);
        var goal = _mark is { Around: true } mark ? mark.Place + Up * 0.15f : Sighting(from) ?? from + Gaze * 90f;
        var way = (goal - from).Normalized();
        GetParent()?.AddChild(new TorchFire(this, from, way, _mark));
        Tell(_left ? TellsLeft : TellsRight, Meets(from, from + way * 110f, 0.4f) ?? from + way * 110f);
        City?.BeginPropAttack();
        Sounds?.Play("torch_fireball", 0.85f, 4);
        Pads.Shake(0.25f, 0.2f, 0.08f);
        Cheers("torch_shouts", 0.05f);
    }

    internal void Explodes(Vector3 at)
    {
        Booms++;
        Flash(TorchEffects.Booms, at);
        City?.Life?.Blasts(at, BallWide, BallHarm);
        City?.Life?.ReportDanger(at);
        Sounds?.Play("torch_boom", Math.Clamp(1.1f - at.DistanceTo(Middle) / 90f, 0.15f, 1f), 4);
    }

    private void Scorches(float dt)
    {
        Sounds?.Hold("torch_stream", 0.8f, 1f);
        Points(StreamFar + 12f);
        var from = Palms;
        var way = _mark is { Around: true } mark ? (mark.Place + Up * 0.1f - from).Normalized() : _way;
        _way = way;
        var stop = Meets(from, from + way * StreamFar, 0.4f);
        Streams(from, way);
        if ((_tick -= dt) > 0f) return;
        _tick = StreamOften;
        Tell(TellsStream, from + way * 3f);
        var end = stop is { } there ? there + way * 0.9f : from + way * StreamFar;
        City?.BeginPropAttack();
        if (Strikes("TORCH_FLAMES", StreamHarm, "Wounded_Upper", from, end, 0.85f) > 0) Pads.Shake(0.2f, 0.2f, 0.1f);
        City?.Life?.Bowls(from, end, 0.6f, way * 2.5f, 1f, 4);
        if (stop is not { } met) return;
        City?.Life?.Blasts(met, 0.8f, 2.5f);
        City?.Life?.ReportDanger(met);
        Flash(TorchEffects.Hits, met - way * 0.2f);
    }

    private void Bursts(string name, Vector3 at, float wide, float harm, float push, float shake, uint look)
    {
        City?.BeginPropAttack();
        Strikes(name, harm, "Enter_Prop_Physics", at, at + Up * 0.1f, wide, true, push);
        City?.Life?.Bowls(at, at + Up * 0.1f, wide * 0.8f, Up * (4f + push * 0.4f), 4f, (int)(8f + wide));
        City?.Life?.Blasts(at, wide * 0.6f, harm * 0.4f);
        City?.Shake(at, 0f, wide, harm * 2.2f);
        City?.Life?.ReportDanger(at);
        Flash(look, at);
        if (Afar == null) Shake(0.05f + shake * 0.06f, 14f, 0.3f + shake * 0.2f);
        Pads.Shake(0.5f + shake * 0.4f, 0.6f + shake * 0.4f, 0.2f + shake * 0.2f);
    }

    private void Gathers()
    {
        (_feeding, _wants) = (-1f, false);
        if (_novas > 0f) return;
        Leaves();
        Enters(Act.NovasIn, TorchData.NovasIn);
        Charges(true);
        Sounds?.Play("torch_charge", 1f, 1);
    }

    private bool Leads(float dt)
    {
        _turning = Busy ? 0f : _turning;
        switch (_act)
        {
            case Act.Lifts:
                Velocity = _since < 0.24f ? Up * -0.7f : Up * MathF.Max(0f, 9f - 11f * (_since - 0.24f));
                return true;
            case Act.Dodges:
                Velocity = _dodge * MathF.Max(0f, 17f - 26f * _since);
                return true;
            case Act.Hits:
                Velocity = Closes(dt);
                return true;
            case Act.Rises:
                Velocity = Velocity.MoveToward(_since < RiseAt ? Up * (Over(1.4f) is < 1f ? 2.5f : 0f) : Up * MathF.Max(0f, RiseSpeed - 40f * MathF.Max(0f, _since - RiseAt - 0.18f)) + Pushed * 4f, 150f * dt);
                return true;
            case Act.Dives:
                Velocity = Velocity.MoveToward(Up * 13f + Pushed * 6f, 120f * dt);
                return true;
            case Act.SlamsIn:
                Velocity = Velocity.MoveToward(Up * 5f + Pushed * 6f, 80f * dt);
                return true;
            case Act.Slams:
                var flat = _mark is { Around: true } mark && mark.Place.Y < Middle.Y + 1f ? (mark.Place - Middle).Slide(Up) * 5f : Pushed * 14f;
                Velocity = flat.LimitLength(26f) - Up * SlamSpeed;
                return true;
            case Act.Lands or Act.Guards or Act.Parries:
                Velocity = Up * (City?.IsWater(GlobalPosition + Vector3.Down) == true ? 0f : -2.5f);
                return true;
            case Act.DashesIn:
                Velocity = Velocity.MoveToward(-_way * 2f, 120f * dt);
                return true;
            case Act.Dashes:
                Velocity = _way * DashSpeed;
                if (_way.Y < 0.05f && Over(1.5f) is { } low && low < Skims) Velocity = Velocity with { Y = MathF.Max(Velocity.Y, (Skims - low) * 9f) };
                return true;
            case Act.DashesOut:
                Velocity = Velocity.MoveToward(Pushed * Glides, 90f * dt);
                return true;
            case Act.Spins or Act.NovasIn or Act.NovasHeld or Act.Novas:
                var want = Pushed * (_act == Act.Spins ? 9f : 3f);
                if (Rises) want += Up * 5f;
                else if (Over(1.6f) is { } near && near < 1.1f) want += Up * (1.2f - near) * 5f;
                Velocity = Velocity.MoveToward(want, 60f * dt);
                _roll = Mathf.Lerp(_roll, 0f, 1f - MathF.Exp(-8f * dt));
                return true;
        }
        return false;
    }

    private Vector3 Closes(float dt)
    {
        var punch = Combo[_hit];
        if (_prey is not { Around: true } prey) return Velocity.MoveToward(_since < punch.At[^1] ? _way * 7f : Vector3.Zero, 80f * dt);
        var gap = prey.Place - Middle;
        var flat = gap.Slide(Up);
        if (!gap.IsZeroApprox()) _way = gap.Normalized();
        if (flat.LengthSquared() > 1e-3f) Facing = Turn(Onward, flat.Normalized(), Up, dt, 25f, 0.9999f);
        if (_since > punch.At[^1] + 0.05f) return Velocity.MoveToward(Vector3.Zero, 120f * dt);
        var goal = prey.Place - (flat.LengthSquared() > 1e-3f ? flat.Normalized() : Onward) * Beside + Up * 0.15f;
        if (goal.Y - RootOffset.Y < GlobalPosition.Y && Over(1f) is { } low && low < 0.35f) goal.Y = MathF.Max(goal.Y, Middle.Y);
        return ((goal - Middle) / MathF.Max(dt * 2f, punch.At[0] - _since)).LimitLength(_since < punch.At[0] ? HitSpeed : 8f);
    }

    private void Impact()
    {
        var at = GlobalPosition + Up * 0.2f;
        bool comet = _comet;
        Bursts(comet ? "TORCH_COMET" : "TORCH_SLAM", at, comet ? 9f : 6f, comet ? 34f : 17f, comet ? 14f : 10f, comet ? 1f : 0.6f, comet ? TorchEffects.Comets : TorchEffects.Stomps);
        Sounds?.Play("torch_stomp", 1f, 2);
        Sounds?.Play("torch_boom", 0.9f, 4);
        if (comet) Cheers("torch_boasts", 0.5f);
        if (City?.IsWater(GlobalPosition + Vector3.Down) == true)
        {
            Leaves();
            Velocity = Up * 8f;
            return;
        }
        Enters(Act.Lands, comet ? TorchData.LandsHard : TorchData.Lands);
        _comet = comet;
    }

    private bool Moves => Pushed != Vector3.Zero || Controls.Swing != 0 || Rises;

    private void Works(float dt)
    {
        switch (_act)
        {
            case Act.None:
                _idles = !IsOnFloor() && Velocity.Length() < 1f && Controls.Shot == 0 && !Moves ? _idles + dt : 0f;
                if (_idles < 9f || Afar != null) break;
                _idles = 0f;
                _boasts = (_boasts + 1f) % 2f;
                Enters(Act.Boasts, _boasts > 0f ? TorchData.Cheers : TorchData.Chats);
                Cheers("torch_boasts", 0.8f);
                break;
            case Act.Boasts when _since >= Lasts || Velocity.Length() > 1.5f || Moves: Leaves(); break;
            case Act.Lifts:
                if (!_struck && _since >= 0.24f)
                {
                    _struck = true;
                    Sounds?.Play("torch_launch", 1f, 2);
                    Flash(TorchEffects.Puffs, GlobalPosition + Up * 0.2f);
                }
                if (_since >= Lasts || _since > 0.42f && Moves) Leaves();
                break;
            case Act.Dodges when _since >= Lasts || _since > 0.42f && Moves: Leaves(); break;
            case Act.Guards when !_guards && _since > 0.2f: Leaves(); break;
            case Act.Parries when _since >= Lasts: Enters(Act.Guards, TorchData.Guards); break;
            case Act.Throws:
                if (!_struck && _since >= (_left ? 0.14f : 0.11f))
                {
                    _struck = true;
                    Hurls();
                }
                if (_since >= Lasts) Leaves();
                break;
            case Act.StreamsIn:
                Points(StreamFar + 12f);
                if (Controls.Shot == 0) Leaves();
                else if (_since >= Lasts)
                {
                    Enters(Act.Streams, TorchData.Streams);
                    Sounds?.Play("torch_fireball", 0.9f, 4);
                }
                break;
            case Act.Streams:
                Scorches(dt);
                if (Controls.Shot != 0 && _since < StreamLasts) break;
                Ceases();
                _refire = _since < StreamLasts ? 0.15f : StreamRests;
                Enters(Act.StreamsOut, TorchData.StreamsOut);
                break;
            case Act.StreamsOut when _since >= Lasts || _since > 0.2f && Moves: Leaves(); break;
            case Act.Hits:
                var punch = Combo[_hit];
                if (_done < punch.At.Length && _since >= punch.At[_done])
                {
                    _done++;
                    var at = Middle + _way * 1.35f;
                    City?.BeginPropAttack();
                    int hits = Strikes("TORCH_HIT" + _hit, punch.Harm, punch.Reaction, Middle, at, punch.Heavy ? 1.9f : 1.15f, punch.Heavy, punch.Heavy ? 14f : 0f);
                    City?.Life?.Bowls(Middle, at, 0.8f, _way * 4f, 2f, 6);
                    Flash(punch.Heavy ? TorchEffects.Booms : TorchEffects.Swipes, at + _way * 0.2f);
                    if (punch.Heavy) City?.Life?.Blasts(at, 1.6f, 6f);
                    if (hits > 0 || punch.Heavy) Sounds?.Play(punch.Heavy ? "torch_boom" : "torch_burn", 0.9f, 4);
                    if (hits > 0) Pads.Shake(0.3f, punch.Heavy ? 0.8f : 0.3f, 0.12f);
                }
                if (_again && _since >= punch.Chains && _hit < Combo.Length - 1)
                {
                    ++_hit;
                    Punches();
                }
                else if (_since >= Lasts || _since > punch.At[^1] + 0.28f && !_again && Moves) Leaves();
                break;
            case Act.Rises:
                if (!_struck && _since >= RiseAt)
                {
                    _struck = true;
                    Charges(false);
                    Bursts("TORCH_BURST", GlobalPosition + Up * 0.3f, 4.6f, 11f, 13f, 0.5f, TorchEffects.Jumps);
                    Sounds?.Play("torch_firejump", 1f, 2);
                }
                if (_since >= Lasts || _since > 0.85f && Moves) Leaves();
                break;
            case Act.SlamsIn when _since >= Lasts:
                Points(40f);
                Enters(Act.Slams, TorchData.Slams);
                break;
            case Act.Dives when _since >= Lasts:
                Points(45f);
                Enters(Act.Slams, TorchData.Slams);
                _comet = true;
                Sounds?.Play("torch_launch", 1f, 2);
                break;
            case Act.Slams:
                if (IsOnFloor() || Over(1.2f) is < 0.5f) Impact();
                else if (_since > 4f) Leaves();
                break;
            case Act.Lands when _since >= Lasts || _since > 0.4f && Moves: Leaves(); break;
            case Act.DashesIn when _since >= Lasts:
                Points(Sighted * 0.6f);
                Squares();
                Enters(Act.Dashes, TorchData.Dashes);
                Sounds?.Play("torch_firejump", 0.9f, 2);
                Flash(TorchEffects.Puffs, Middle);
                break;
            case Act.Dashes:
                if ((_tick -= dt) <= 0f)
                {
                    _tick = 0.05f;
                    var nose = Middle + _way * 1.8f;
                    City?.BeginPropAttack();
                    if (Strikes("TORCH_DASH", 16f, "Enter_Prop_Physics", Middle, nose, 1.4f, true, 13f) > 0) Pads.Shake(0.5f, 0.6f, 0.1f);
                    City?.Life?.Bowls(Middle, nose, 1.2f, _way * 9f + Up * 2f, 3f, 14);
                    City?.Life?.Blasts(nose, 1.1f, 3.5f);
                    Flash(TorchEffects.Trails, Middle - _way * 0.5f);
                }
                if (_since < DashLasts && !(Velocity.Length() < 4f && _since > 0.1f)) break;
                _rests = DashRests;
                Enters(Act.DashesOut, TorchData.DashesOut);
                break;
            case Act.DashesOut when _since >= Lasts || _since > 0.15f && Moves: Leaves(); break;
            case Act.Spins:
                if (_since is >= SpinFrom and < SpinTo)
                {
                    if (!_struck)
                    {
                        _struck = true;
                        Whirls();
                        Sounds?.Play("torch_firejump", 0.9f, 2);
                    }
                    Sounds?.Hold("torch_stream", 0.7f, 1.1f);
                    if ((_tick -= dt) <= 0f)
                    {
                        _tick = 0.22f;
                        City?.BeginPropAttack();
                        if (Strikes("TORCH_SPIN", 7f, "Wounded_Upper", Middle, Middle + Up * 0.1f, SpinWide, true, 3f) > 0) Pads.Shake(0.3f, 0.3f, 0.1f);
                        City?.Life?.Bowls(Middle, Middle + Up * 0.1f, SpinWide, Up * 3f, 1f, 6);
                    }
                }
                else if (_since >= SpinTo && _done == 0)
                {
                    _done = 1;
                    Bursts("TORCH_SPUN", Middle, SpinWide + 1.2f, 9f, 12f, 0.4f, TorchEffects.Whirls);
                    Sounds?.Play("torch_boom", 1f, 4);
                }
                if (_since >= Lasts || _since > SpinTo + 0.15f && Moves) Leaves();
                break;
            case Act.NovasIn or Act.NovasHeld:
                _strong = _act == Act.NovasIn ? 0f : Math.Clamp(_since / 1.4f, 0f, 1f);
                if (_act == Act.NovasIn)
                {
                    if (_since >= Lasts) Enters(Act.NovasHeld, TorchData.NovasHeld);
                    break;
                }
                if (_since < NovaLeast || SpecialHeld && _since < NovaMost) break;
                Enters(Act.Novas, TorchData.Novas);
                break;
            case Act.Novas:
                if (!_struck && _since >= 0.07f)
                {
                    _struck = true;
                    Charges(false);
                    _novas = NovaRests;
                    Bursts("TORCH_NOVA", Middle, Mathf.Lerp(8f, NovaWide, _strong), Mathf.Lerp(24f, 48f, _strong), Mathf.Lerp(11f, 18f, _strong), 1f, TorchEffects.Novas);
                    Sounds?.Play("torch_stomp", 1f, 2);
                    Sounds?.Play("torch_firejump", 1f, 2);
                    Cheers("torch_boasts", 0.7f);
                }
                if (_since >= Lasts || _since > 0.6f && Moves) Leaves();
                break;
        }
    }

    private static bool Heavy(string reaction) => reaction.Equals("Enter_Prop_Physics", StringComparison.OrdinalIgnoreCase) || reaction.Equals("Knock_Down_Blow", StringComparison.OrdinalIgnoreCase);

    private protected override bool Catches(in Blow blow, bool lands)
    {
        if (!lands && (blow.Kind == Harm.Shot || _steady > 0f && !Heavy(blow.Reaction))) return true;
        if (!Guarding || blow.Paired || blow.Kind != Harm.Directed || blow.Dodge == "") return false;
        var way = blow.Way.Slide(Up);
        way = way.IsZeroApprox() ? Vector3.Zero : way.Normalized();
        if (way.Dot(Facing) > 0.4f) return false;
        if (!lands) return true;
        if (way != Vector3.Zero) Facing = -way;
        ++Parries;
        Enters(Act.Parries, TorchData.Parries);
        Sounds?.Play("punch_blocked", 0.9f, 3);
        Pads.Shake(0.3f, 0.2f, 0.1f);
        City?.Life?.Flash(Impacts, Models.Impacts.Blocked, GlobalPosition + Up * 1.2f + Onward * 0.55f);
        return true;
    }
}
