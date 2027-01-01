using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Traffic;

internal sealed class PatrolCar
{
    private const float Top = 42f, Backward = 11f, Pulls = 13.5f, Stops = 27f, Coasts = 2.6f, Drags = 9f, Grip = 9f, Slides = 1.5f, Sideways = 23f, Tight = 5.2f, Quick = 11f, Scrubs = 5f, Weight = 24f, Ride = 0.92f, Least = 0.5f, Bounce = 0.22f, Strong = 400f;
    private const uint Hard = BoxWorld.Solid | BoxWorld.Fixture;
    private static readonly Vector3 Up = Vector3.Up;

    private readonly CityLife _life;
    private readonly BoxShape3D _box;
    private readonly PhysicsShapeQueryParameters3D _query;
    private readonly PhysicsRayQueryParameters3D _ray = new() { CollisionMask = BoxWorld.Solid };
    private readonly float _half, _base;
    private Vector3 _at, _speed;
    private float _yaw, _wheel, _turns, _pitch, _roll, _ram, _skid, _hit, _lifted, _burns = -1f;
    private int _left = (int)Strong;
    private bool _siren, _floor = true;

    internal TrafficCar Car { get; }
    internal CarView View { get; }
    internal Vector3 At => _at;
    internal float Yaw => _yaw;
    internal Vector3 Ahead => new(-MathF.Sin(_yaw), 0f, -MathF.Cos(_yaw));
    internal float Speed => _speed.Dot(Ahead);
    internal Vector3 Velocity => _speed;
    internal bool Siren { get => _siren; set => _siren = value; }
    internal bool Honks { get; set; }
    internal bool Grounded => _floor;
    internal bool Wrecked => _left <= 0;
    internal bool Burnt { get; private set; }
    internal float Share => _left / Strong;
    internal float Bump { get; private set; }
    internal int Bumped { get; private set; }

    internal PatrolCar(CityLife life, TrafficCar car, CarView view)
    {
        (_life, Car, View) = (life, car, view);
        var bounds = view.Bounds;
        (_half, _base) = (bounds.Size.Z * 0.485f, car.WheelBase * 0.5f);
        _box = new BoxShape3D { Size = new Vector3(bounds.Size.X * 0.93f, 0.85f, bounds.Size.Z * 0.97f) };
        _query = new PhysicsShapeQueryParameters3D { Shape = _box, CollisionMask = Hard, Exclude = [view.GetRid()] };
        _ray.Exclude = [view.GetRid()];
    }

    internal void Put(Vector3 at, float yaw)
    {
        (_at, _yaw, _speed, _wheel, _floor) = (at, yaw, Vector3.Zero, 0f, true);
        if (Under(at + Up * 1.5f, 6f) is { } ground) _at.Y = ground + Ride;
    }

    internal void Leave()
    {
        Car.Siren = false;
        if (GodotObject.IsInstanceValid(View)) View.QueueFree();
    }

    internal void Hurt(float amount)
    {
        if (Wrecked) return;
        _left = Math.Max(0, _left - (int)MathF.Ceiling(amount));
        if (!Wrecked) return;
        (_siren, _burns) = (false, 6f);
        View.Ignite(_life.Flames(), Random.Shared);
    }

    internal bool Burns(float dt)
    {
        if (_burns < 0f || (_burns -= dt) >= 0f) return false;
        return Burnt = true;
    }

    private float? Under(Vector3 from, float reach)
    {
        (_ray.From, _ray.To) = (from, from + Vector3.Down * reach);
        using var hit = View.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        return hit.Count == 0 ? null : hit["position"].AsVector3().Y;
    }

    private Transform3D Frame(Vector3 at) => new(new Basis(Up, _yaw), at + Up * 0.12f);

    private (Vector3 Normal, GodotObject? Other, Vector3 Point)? Touch(Vector3 at)
    {
        _query.Transform = Frame(at);
        _query.Motion = Vector3.Zero;
        using var rest = View.GetWorld3D().DirectSpaceState.GetRestInfo(_query);
        if (rest.Count == 0) return null;
        return (rest["normal"].AsVector3(), GodotObject.InstanceFromId(rest["collider_id"].AsUInt64()), rest["point"].AsVector3());
    }

    private void Frees()
    {
        var space = View.GetWorld3D().DirectSpaceState;
        for (int i = 0; i < 4; ++i)
        {
            _query.Transform = Frame(_at);
            _query.Motion = Vector3.Zero;
            var pairs = space.CollideShape(_query, 12);
            var push = Vector3.Zero;
            for (int k = 0; k + 1 < pairs.Count; k += 2)
            {
                var way = (pairs[k + 1] - pairs[k]).Slide(Up);
                if (way.LengthSquared() > push.LengthSquared()) push = way;
            }
            if (push.LengthSquared() < 1e-5f) return;
            _at += push.LimitLength(0.35f) * 1.02f;
            float into = -_speed.Dot(push.Normalized());
            if (into > 0f) _speed += push.Normalized() * into;
        }
    }

    private void Moves(Vector3 step)
    {
        var space = View.GetWorld3D().DirectSpaceState;
        for (int i = 0; i < 3 && step.LengthSquared() > 1e-8f; ++i)
        {
            _query.Transform = Frame(_at);
            _query.Motion = step;
            var free = space.CastMotion(_query);
            if (free[0] >= 1f)
            {
                _at += step;
                return;
            }
            _at += step * MathF.Max(0f, free[0] - 0.002f);
            step *= 1f - free[0];
            if (Touch(_at + step.Normalized() * 0.06f) is not var (normal, other, point)) return;
            normal = normal.Slide(Up);
            if (normal.LengthSquared() < 0.02f)
            {
                _at += step;
                return;
            }
            normal = normal.Normalized();
            if (step.Dot(normal) >= 0f)
            {
                _at += step;
                return;
            }
            Strikes(-_speed.Dot(normal), normal, other, point);
            step = step.Slide(normal);
        }
    }

    private void Breaks(float dt)
    {
        if ((_presses -= dt) > 0f || _speed.LengthSquared() < 25f) return;
        _presses = 0.05f;
        if ((_forgets += 0.05f) > 0.6f)
        {
            _forgets = 0f;
            _pressed.Clear();
        }
        int had = _pressed.Count;
        var size = _box.Size;
        _life.Presses(Frame(_at + _speed * 0.05f), size, Car, _speed, MathF.Min(120f, _speed.LengthSquared() * 0.5f), _pressed);
        if (_pressed.Count == had) return;
        _speed *= 0.94f;
        Bump = MathF.Max(Bump, 4.5f);
        Hurt(1.5f);
    }

    private readonly HashSet<object> _pressed = [];
    private float _presses, _forgets;

    private void Strikes(float force, Vector3 normal, GodotObject? other, Vector3 point)
    {
        if (force <= 0f) return;
        bool car = other is CarView view && _life.Bumps(view, point, -normal, force);
        _speed += normal * force * (car ? 0.75f : 1f + Bounce);
        float side = (point - _at).Slide(Up).Cross(normal).Y;
        _yaw += Math.Clamp(side * force * 0.006f, -0.12f, 0.12f);
        if (force < 3f) return;
        Bump = MathF.Max(Bump, force);
        ++Bumped;
        if (_hit > 0f) return;
        _hit = 0.25f;
        if (force > 6f) Hurt((force - 5f) * (car ? 0.9f : 1.5f));
        View.Sounds?.Shot("imp_from_throw", _life.Loudness * Math.Clamp(force / 14f, 0.25f, 1f));
    }

    internal float Shakes()
    {
        float bump = Bump;
        Bump = 0f;
        return bump;
    }

    internal void Step(float gas, float steer, bool brake, float dt)
    {
        _hit -= dt;
        if (Wrecked) (gas, steer, brake) = (0f, 0f, true);
        var (ahead, right) = (Ahead, new Vector3(MathF.Cos(_yaw), 0f, -MathF.Sin(_yaw)));
        float along = _speed.Dot(ahead), aside = _speed.Dot(right), before = along;
        _wheel = Mathf.MoveToward(_wheel, steer, (steer * _wheel < 0f || MathF.Abs(steer) < MathF.Abs(_wheel) ? 12f : 7f) * dt);
        if (_floor)
        {
            if (gas > 0.02f) along = along < 0f ? MathF.Min(0f, along + Stops * gas * dt) : MathF.Min(MathF.Max(along, Top), along + Pulls * gas * (1f - along / Top * 0.75f) * dt);
            else if (gas < -0.02f) along = along > 0.4f ? MathF.Max(0f, along + Stops * gas * dt) : MathF.Max(-Backward, along + 9f * gas * dt);
            else along = Mathf.MoveToward(along, 0f, Coasts * dt);
            if (brake) along = Mathf.MoveToward(along, 0f, Drags * dt);
            float pace = MathF.Abs(along), most = MathF.Min(pace / Tight, (brake ? 30f : Sideways) / MathF.Max(1f, pace));
            _turns = Mathf.Lerp(_turns, _wheel * most * MathF.Sign(along), 1f - MathF.Exp(-Quick * dt));
            if (!brake && pace > 14f) along -= MathF.Sign(along) * MathF.Abs(_wheel) * Scrubs * dt;
            float was = MathF.Sqrt(along * along + aside * aside), turned = _turns * dt;
            _yaw -= turned;
            (ahead, right) = (Ahead, new Vector3(MathF.Cos(_yaw), 0f, -MathF.Sin(_yaw)));
            (along, aside) = (along * MathF.Cos(turned) + aside * MathF.Sin(turned), aside * MathF.Cos(turned) - along * MathF.Sin(turned));
            aside *= MathF.Exp(-(brake ? Slides : Grip) * dt);
            if (!brake && pace > 3f) along = MathF.Sign(along) * MathF.Sqrt(MathF.Max(along * along, was * was - aside * aside));
        }
        else _turns = 0f;
        _skid = Math.Clamp(MathF.Abs(aside) / 7f + (_floor && gas < -0.6f && along > 9f ? 0.5f : 0f) - 0.12f, 0f, 1f);
        float fall = _speed.Y;
        _speed = ahead * along + right * aside + Up * fall;

        if ((_ram -= dt) <= 0f && MathF.Abs(along) > 4f)
        {
            _ram = 0.1f;
            _life.Mows(this, GameSpace.ToGodot(_at + ahead * (MathF.Sign(along) * (_half - 0.4f))), MathF.Min(25f, along * along * 0.06f));
        }
        Breaks(dt);
        Frees();
        Moves(_speed.Slide(Up) * dt);
        Settles(dt);

        float pitch = Math.Clamp((before - along) / MathF.Max(dt, 1e-4f) / 30f, -1f, 1f) * 0.05f;
        Show(pitch, Math.Clamp(along * _wheel * 0.02f, -1f, 1f) * 0.1f, along, dt);
    }

    private void Settles(float dt)
    {
        var (ahead, right) = (Ahead, new Vector3(MathF.Cos(_yaw), 0f, -MathF.Sin(_yaw)));
        float front = 0f, back = 0f, left = 0f, other = 0f, sum = 0f, high = float.NegativeInfinity;
        int found = 0;
        for (int i = 0; i < 4; ++i)
        {
            bool nose = i < 2, rights = (i & 1) == 1;
            var wheel = _at + ahead * (nose ? _base : -_base) + right * (rights ? 0.75f : -0.75f);
            float ground = Under(wheel + Up * 0.35f, 2.1f) ?? _at.Y - Ride - 0.6f;
            if (ground > _at.Y - Ride - 0.55f) ++found;
            high = MathF.Max(high, ground);
            sum += ground;
            if (nose) front += ground;
            else back += ground;
            if (rights) other += ground;
            else left += ground;
        }
        float rest = MathF.Max(sum / 4f, high - 0.25f) + Ride;
        if (_floor && found >= 2 && rest > _at.Y - 0.35f || _at.Y <= rest)
        {
            float was = _at.Y;
            if (!_floor && _speed.Y < -7f)
            {
                Bump = MathF.Max(Bump, -_speed.Y * 0.6f);
                if (_speed.Y < -12f) Hurt((-_speed.Y - 10f) * 3f);
            }
            _at.Y = Mathf.Lerp(_at.Y, rest, 1f - MathF.Exp(-16f * dt));
            if (_at.Y < rest - 0.3f) _at.Y = rest - 0.3f;
            _lifted = Mathf.Lerp(_lifted, (_at.Y - was) / MathF.Max(dt, 1e-4f), 0.3f);
            (_floor, _speed.Y) = (true, 0f);
            float tilt = MathF.Atan2((front - back) * 0.5f, _base * 2f), lean = MathF.Atan2((other - left) * 0.5f, 1.5f);
            _pitch = Mathf.Lerp(_pitch, Math.Clamp(tilt, -0.5f, 0.5f), 1f - MathF.Exp(-12f * dt));
            _roll = Mathf.Lerp(_roll, Math.Clamp(lean, -0.4f, 0.4f), 1f - MathF.Exp(-12f * dt));
            return;
        }
        if (_floor) _speed.Y = Math.Clamp(_lifted, -4f, 9f);
        _floor = false;
        _speed.Y -= Weight * dt;
        _at.Y = MathF.Max(rest, _at.Y + _speed.Y * dt);
    }

    internal void Show(float pitch, float roll, float along, float dt)
    {
        Car.Mirror(new CarGlimpse
        {
            When = 0f, Looks = (_siren ? CarLooks.Siren : CarLooks.None) | CarLooks.Beacons, Style = CarStyle.PoliceCar, Speed = along, Steer = _wheel, Pitch = pitch + _pitch, Roll = roll + _roll,
            Damage = (byte)(Worn | Worn << 4), Left = (ushort)Math.Max(1, _left), Most = (ushort)Strong
        }, GameSpace.ToGodot(_at), GameSpace.ToGodot(Ahead), dt);
        Finish(dt);
    }

    private int Worn => Math.Clamp((int)((1f - Share) * 4f), 0, 3);

    internal void Follow(Transform3D pose, float speed, bool siren, float dt)
    {
        (_at, _siren) = (pose.Origin, siren);
        var ahead = (-pose.Basis.Z).Slide(Up);
        if (!ahead.IsZeroApprox()) _yaw = MathF.Atan2(-ahead.X, -ahead.Z);
        _speed = Ahead * speed;
        Show(0f, 0f, speed, dt);
    }

    private void Finish(float dt)
    {
        Car.Skids(_skid);
        View.Show(Car, dt, _life.Dark);
        _life.Blinks(View, _siren);
        if (View.Sounds is { } sounds) sounds.Pressed = Honks;
        View.Sounds?.Advance(Car, _life.EyeGap(Car.Position), _life.Loudness, dt);
        _life.Passes(this, dt);
    }
}
