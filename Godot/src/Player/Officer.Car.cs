using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

public partial class Officer
{
    private enum Aboardness { No, In, Drives, Out }

    private const float Boards = 4.2f, Slow = 7f, Arrives = 62f, Sends = 11f, Patience = 14f, Chase = 6.4f, Over = 2.1f, Looks = 1.1f, Recentres = 1.6f;
    private PatrolCar? _car;
    private Aboardness _aboard;
    private Transform3D _from;
    private Vector3[]? _route;
    private float _since, _sent, _sway, _tip, _idle, _sightly, _reported;
    private bool _horn;
    private (float Gas, float Steer, bool Brake)? _bot;

    public bool Driving => _aboard != Aboardness.No;
    public bool AtWheel => _aboard == Aboardness.Drives;
    public bool HasCar => _car != null;
    public Vector3 CarAt => _car?.At ?? Vector3.Zero;
    public float CarSpeed => _car?.Speed ?? 0f;
    public bool Honking => _car?.Honks == true;
    public bool SirenOn => _car?.Siren == true;
    public float CarShare => _car?.Share ?? 0f;
    public int Bumps => _car?.Bumped ?? 0;
    public Node3D? CarNode => _car?.View;

    public void Wheel(float gas, float steer, bool brake) => _bot = (gas, steer, brake);
    public void LetWheel() => _bot = null;

    internal Vector3 Spot => _car is { } car && Driving ? car.At : Middle;

    private bool ByCar => _aboard == Aboardness.No && !Stricken && !Down && _holds <= 0f && !_guarding && CurrentAttack == null && IsOnFloor() && _car is { Wrecked: false } near && near.At.DistanceTo(Middle) < Boards;

    public void CarKey()
    {
        if (Stricken || Down || _holds > 0f || City?.Life is not { } life) return;
        switch (_aboard)
        {
            case Aboardness.Drives:
                if (_car is { } mine && mine.Velocity.Length() < Slow) GetOut();
                else City.Hud?.Say("SLOW DOWN TO GET OUT", 1.5f, own: true);
                return;
            case not Aboardness.No: return;
        }
        if (_car is { Wrecked: false } near && near.At.DistanceTo(Middle) < Boards && IsOnFloor())
        {
            GetIn(near);
            return;
        }
        if (_route != null) return;
        Calls(life);
    }

    private void Calls(CityLife life)
    {
        if (life.WayTo(GlobalPosition, Arrives) is not { Length: > 1 } way || way[^1].DistanceTo(GlobalPosition) > 90f)
        {
            City?.Hud?.Say("NO ROAD NEARBY FOR A POLICE CAR", 2f, own: true);
            return;
        }
        _car?.Leave();
        if ((_car = life.Patrol()) is not { } car) return;
        var first = (way[1] - way[0]).Slide(Up).Normalized();
        car.Put(way[0], MathF.Atan2(-first.X, -first.Z));
        car.Siren = true;
        (_route, _sent) = (way, 0f);
        Sounds?.Play("officer_call", 0.7f, 2);
        City?.Hud?.Say("A POLICE CAR IS ON ITS WAY", 2.5f, own: true);
    }

    private void Drivers(float dt)
    {
        if (_car is not { } car || _aboard == Aboardness.Drives) return;
        if (car.Burns(dt)) Explodes(car);
        if (_car == null) return;
        if ((_parks -= dt) <= 0f)
        {
            _parks = car.Velocity.Length() > 0.5f ? 0.2f : 0.9f;
            Tell(TellsStands, car.At);
            Tell(TellsHeads, car.At + car.Ahead * 10f);
            if (car.Siren != (_reported > 0f))
            {
                _reported = car.Siren ? 1f : 0f;
                Tell(car.Siren ? TellsWails : TellsHushes, car.At);
            }
        }
        if (_route is not { } way)
        {
            car.Step(0f, 0f, true, dt);
            if (car.At.DistanceTo(Middle) < 260f || Driving) return;
            car.Leave();
            _car = null;
            return;
        }
        _sent += dt;
        var goal = way[^1];
        float left = (goal - car.At).Slide(Up).Length();
        var aim = goal;
        for (int i = 1; i < way.Length; ++i)
        {
            var near = Geometry3D.GetClosestPointToSegment(car.At, way[i - 1], way[i]);
            if (near.DistanceTo(car.At) > 12f || (way[i] - car.At).Slide(Up).Dot(car.Ahead) < 1f) continue;
            aim = near.MoveToward(way[i], 7f);
            break;
        }
        float turn = -car.Ahead.SignedAngleTo((aim - car.At).Slide(Up).Normalized(), Up), swift = MathF.Min(17f, MathF.Sqrt(2f * 9f * MathF.Max(0f, left - 2.5f)));
        _stuck = MathF.Abs(car.Speed) < 1f && left > 5f && _sent > 1f ? _stuck + dt : _backs > 0f ? _stuck : 0f;
        if (_stuck > 1f) (_stuck, _backs) = (0f, 1.1f);
        if ((_backs -= dt) > 0f) car.Step(-1f, Math.Clamp(-turn * 1.8f - 0.5f, -1f, 1f), false, dt);
        else car.Step(Math.Clamp((swift - car.Speed) * 0.5f, -1f, 1f), Math.Clamp(turn * 1.8f, -1f, 1f), false, dt);
        if ((left < 3.2f || (goal - car.At).Dot(car.Ahead) < 0f) && car.Velocity.Length() < 2.5f) Waits(car);
        else if (_sent > Patience)
        {
            if (left < 45f || City?.Life?.Sees(goal) == true && left < 90f)
            {
                Waits(car);
                return;
            }
            var last = (way[^1] - way[^2]).Slide(Up).Normalized();
            car.Put(goal, MathF.Atan2(-last.X, -last.Z));
            Waits(car);
        }
    }

    private void Waits(PatrolCar car)
    {
        car.Siren = false;
        _route = null;
    }

    private void GetIn(PatrolCar car)
    {
        if (_guarding || CurrentAttack != null) return;
        _route = null;
        Lowers();
        Lowers2();
        (_aboard, _since) = (Aboardness.In, 0f);
        _from = Visual.GlobalTransform.Orthonormalized();
        car.View.OpenDoor(0, true);
        (_sway, _tip, _idle) = (Mathf.AngleDifference(car.Yaw, Yaw), -0.12f, 0f);
        Follow();
        (CollisionLayer, _deed) = (0, CollisionLayer);
    }

    private uint _deed = 2;
    private void Lowers2() => _reticle?.Show(false, false);

    private void GetOut()
    {
        if (_car is not { } car) return;
        (_aboard, _since) = (Aboardness.Out, 0f);
        car.View.OpenDoor(0, false);
        car.Honks = false;
    }

    private void Sits(PatrolCar car, float dt)
    {
        var seat = car.View.Seat(0).Orthonormalized();
        _since += dt;
        string state = _aboard == Aboardness.In ? GunnerData.GetsIn : _aboard == Aboardness.Out ? GunnerData.GetsOut : GunnerData.Drives;
        var path = Motion.Path(state);
        float lasts = Motion.Duration(state);
        switch (_aboard)
        {
            case Aboardness.In:
                var pose = path == null ? seat : seat * path.Frame(lasts).AffineInverse() * path.Frame(MathF.Min(_since, lasts));
                Lead(_since < 0.35f ? _from.InterpolateWith(pose, _since / 0.35f) : pose, state, dt, fresh: _since <= dt * 1.5f);
                if (_since >= lasts) Settles();
                break;
            case Aboardness.Out:
                Lead(path == null ? seat : seat * path.Frame(MathF.Min(_since, lasts)), state, dt, fresh: _since <= dt * 1.5f);
                if (_since >= lasts) Alights();
                break;
            default: Lead(seat, state, dt, fresh: _since <= dt * 1.5f); break;
        }
    }

    private static string Pedals => Pads.InUse
        ? "\"SPACE\" GAS     \"V\" BRAKE     \"F\" HANDBRAKE     \"C\" HORN     \"Q\" SIREN     \"E\" GET OUT"
        : "\"SPACE\" HANDBRAKE     \"E\" HORN     \"Q\" SIREN     \"G\" GET OUT";
    private static bool s_taught;

    private void Settles()
    {
        (_aboard, _since) = (Aboardness.Drives, 0f);
        if (s_taught || City is not { Hud: { } hud } city || city.ActiveHero != this) return;
        s_taught = true;
        hud.Say(Pedals, 8f, own: true);
    }

    private void Alights()
    {
        _aboard = Aboardness.No;
        CollisionLayer = _deed;
        Unlead();
        Tell(TellsWalks, Middle);
        if (_car is not { } car) return;
        var aside = (GlobalPosition - car.At).Slide(Up);
        if (aside.Length() < 1.5f) GlobalPosition += (aside.IsZeroApprox() ? car.View.GlobalBasis.X : aside.Normalized()) * (1.6f - aside.Length());
        ResetPhysicsInterpolation();
    }

    private void Bails(Vector3 way, float harm)
    {
        if (_car is not { } car || !Driving) return;
        var door = car.View.GlobalTransform * (car.View.Seat(0).Origin - car.View.GlobalPosition);
        var side = -car.View.GlobalBasis.X.Slide(Up).Normalized();
        if ((car.View.Seat(0).Origin - car.At).Dot(side) < 0f) side = -side;
        _aboard = Aboardness.No;
        CollisionLayer = _deed;
        Unlead(false);
        GlobalPosition = car.At + side * 1.7f - Up * 0.4f;
        Velocity = car.Velocity * 0.4f + side * 3f;
        Tell(TellsWalks, Middle);
        ResetPhysicsInterpolation();
        if (harm > 0f) Suffer(new Blow(harm, Harm.Blast, way, "Enter_Prop_Physics"), side * 4f + Up * 3f);
    }

    private void Explodes(PatrolCar car)
    {
        var at = car.At;
        car.View.Sounds?.Shot("EXPLODE", 1f, true);
        Tell(TellsBoom, at);
        Effects?.Show(GetParent(), ShieldEffects.Booms, at);
        City?.Life?.Blasts(at, 6f, 30f);
        City?.Life?.ReportDanger(at);
        City?.Shake(at, 0f, 9f, 60f);
        Sounds?.Play("officer_boom", Math.Clamp(1.3f - at.DistanceTo(Middle) / 80f, 0.2f, 1f), 3);
        if (Driving) Bails(at, 40f);
        else if (Middle.DistanceTo(at) < 6f) Suffer(new Blow(35f, Harm.Blast, Middle - at, "Enter_Prop_Physics"), (Middle - at).Normalized() * 8f + Up * 4f);
        car.Leave();
        _car = null;
    }

    protected override void LeadOn(float dt)
    {
        if (!Driving) return;
        if (_car is not { } car)
        {
            _aboard = Aboardness.No;
            CollisionLayer = _deed;
            Unlead();
            return;
        }
        if (_aboard == Aboardness.Drives) Steers(car, dt);
        if (_car != null && Driving) Sits(car, dt);
    }

    private void Steers(PatrolCar car, float dt)
    {
        var move = Movement();
        float gas = -move.Y, steer = move.X;
        bool brake = !Deaf && (Binds.Down(Key.Space) || Binds.Down(JoyButton.B));
        if (Pads.InUse && !Deaf)
        {
            gas = (Binds.Down(JoyButton.A) ? 1f : 0f) - (Binds.Down(JoyAxis.TriggerLeft) ? 1f : 0f);
            steer = MathF.Sign(move.X) * MathF.Pow(Math.Clamp((MathF.Abs(move.X) - 0.1f) / 0.85f, 0f, 1f), 1.4f);
        }
        if (_bot is { } bot) (gas, steer, brake) = bot;
        car.Honks = (_horn || Binds.Down(JoyAxis.TriggerRight)) && !Deaf;
        car.Step(gas, steer, brake, dt);
        if (car.Shakes() is var jolt && jolt > 4f)
        {
            Shake(MathF.Min(0.14f, jolt * 0.008f), 13f, 0.3f);
            Pads.Shake(MathF.Min(1f, jolt / 18f), MathF.Min(1f, jolt / 12f), 0.2f);
            if (jolt > 16f) Health.Take(new Blow(MathF.Min(18f, (jolt - 14f) * 0.9f), Harm.Plain, Vector3.Zero));
            if (Health.Gone)
            {
                Bails(car.Ahead, 1f);
                return;
            }
        }
        if (car.Wrecked && car.Velocity.Length() < 3f && _since > 0.5f) Bails(car.At - Middle, 0f);
        if (car.Burns(dt)) Explodes(car);
        _reminds -= dt;
        if (_reminds <= 0f || _reported != (car.Siren ? 1f : 0f))
        {
            (_reminds, _reported) = (Reminds, car.Siren ? 1f : 0f);
            Tell(car.Siren ? TellsSiren : TellsQuiet, Middle);
        }
        if (City?.IsWater(car.At) == true && car.At.Y < -1f)
        {
            Bails(Up, 0f);
            car.Leave();
            _car = null;
        }
    }

    private bool Dashboard(InputEvent read)
    {
        if (_aboard != Aboardness.Drives) return Driving;
        var key = read is InputEventKey { Echo: false } k ? k.PhysicalKeycode : Key.None;
        var button = read is InputEventJoypadButton b ? b.ButtonIndex : JoyButton.Invalid;
        bool down = read.IsPressed();
        if (key is Key.Q or Key.Ctrl || button == JoyButton.X)
        {
            if (down) ToggleSiren();
        }
        else if (key is Key.E or Key.Alt) _horn = down;
        else if (key is Key.F or Key.Shift || button == JoyButton.Y)
        {
            if (down) CarKey();
        }
        else if (key == Key.B || button == JoyButton.RightStick) (_sway, _tip) = (0f, -0.12f);
        else return button is JoyButton.A or JoyButton.B;
        return true;
    }

    public void ToggleSiren()
    {
        if (_car is not { Wrecked: false } car) return;
        car.Siren = !car.Siren;
        if (car.Siren && Random.Shared.Next(3) == 0) Sounds?.Say("officer_chases", "2", "1");
    }

    private Transform3D? CarView(float dt)
    {
        if (_car is not { } car) return null;
        _sightly = MathF.Min(1f, _sightly + dt / 0.4f);
        bool looks = Looked.LengthSquared() > 0.0004f;
        _idle = looks ? 0f : _idle + dt;
        _sway = Mathf.Wrap(_sway - Looked.X * Turns * dt, -MathF.PI, MathF.PI);
        _tip = Math.Clamp(_tip - Looked.Y * Nods * dt, -0.9f, 0.35f);
        if (_idle > Looks && MathF.Abs(car.Speed) > 3f)
        {
            float back = 1f - MathF.Exp(-Recentres * dt);
            _sway = Mathf.LerpAngle(_sway, car.Speed < -3f ? MathF.PI : 0f, back);
            _tip = Mathf.Lerp(_tip, -0.12f, back);
        }
        _lag = Mathf.LerpAngle(_lag, car.Yaw, 1f - MathF.Exp(-6f * dt));
        var turned = Basis.FromEuler(new Vector3(_tip, _lag + _sway, 0f));
        var pivot = car.At + Up * 1.25f;
        float far = Chase + Math.Clamp(car.Velocity.Length() * 0.045f, 0f, 1.8f);
        var from = pivot + turned.Z * far + Up * (Over - 1.25f);
        if (Ray(pivot, from + (from - pivot).Normalized() * 0.3f, BoxWorld.Solid) is { } wall) from = wall.Position - (from - pivot).Normalized() * 0.3f;
        return new Transform3D(turned, from);
    }

    private float _lag, _stuck, _backs, _parks;
}
