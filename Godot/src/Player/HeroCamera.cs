using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public enum Gait { Foot = 1, Wall = 2, Swing = 3, Falling = 5, Jump = 6, Bound = 7, Pole = 8, Zip = 9, Throw = 13, Water = 14 }

internal readonly record struct Subject(Transform3D Pose, Vector3 Body, Gait Gait, float Radius, float Floor, Vector3 Jolt, (Vector3 From, Vector3 To)? Pole = null);

internal sealed class HeroCamera(SpiderMan body)
{
    internal const float Wide = 90f, Near = 0.1f;
    private const float MinReach = 2.25f, MaxReach = 8f, Seen = 99f, Clearance = 0.25f, Short = 0.1f, Dry = -2f;
    private static readonly Vector3 Y = Vector3.Up;

    private struct Frame
    {
        public Vector3 At, Ahead, Up;

        public readonly Vector3 Upright(Vector3 up)
        {
            var level = (Ahead - Y * Ahead.Y).Normalized();
            return (up - level * up.Dot(level)).Normalized();
        }

        public readonly Vector3 Side => Up.Cross(Ahead).Normalized();

        public void Smooth(in Frame old, float mix)
        {
            Ahead = Mix(Ahead, old.Ahead, mix).Normalized();
            Up = Upright(Mix(Up, old.Up, mix).Normalized());
        }

        public void Smooth(in Frame old, float place, float turn)
        {
            At = Mix(At, old.At, place);
            Smooth(old, turn);
        }

        public void Shake(Vector3 jolt, Vector3 from)
        {
            if (jolt.LengthSquared() >= 1e-8f) At += jolt * (1.5f / (0.25f * At.DistanceTo(from) + 1f));
        }

        public void Include(Vector3 point, float radius, float cosine)
        {
            var way = point - At;
            float square = way.LengthSquared() * cosine * cosine;
            float beyond = MathF.Max(MathF.Sqrt(way.LengthSquared() - square) - radius, 0f);
            float least = MathF.Min(MathF.Sqrt(square / MathF.Max(beyond * beyond + square, 1e-10f)), 0.98f);
            way = way.Normalized();
            Constrain(ref Ahead, way, least, 1f);
            if (way.Y >= 0.999f) return;
            var above = way.Cross(Y.Cross(way).Normalized());
            float most = MathF.Sqrt(1f - least * least);
            Constrain(ref Ahead, above, -0.5f * most, most);
        }

        public void Behind(Vector3 other, Vector3 him, float cosine, float mix)
        {
            var old = At;
            ConstrainAbout((him - other).Normalized(), ref At, him, cosine, 1f);
            At = Mix(At, old, mix);
        }
    }

    private struct Target
    {
        public Vector3 At, Look, Speed, Up, Ahead, Body;
        public float Radius, Min, Max, Floor;
        public Gait Gait, Before;
        public Vector3 Jolt;
    }

    private Frame _calm = new() { Ahead = Vector3.Back, Up = Y };
    private Vector3 _last, _lastUp = Y, _lookAt, _upTo = Y;
    private Frame _oldWay, _oldPlace;
    private bool _looking, _centring = true, _started, _wayKept, _placeKept, _apart;
    private float _centreTime, _wayLeft, _placeLeft, _min = 2.25f, _max = 4.5f, _low = -0.5f, _high = 0.7f;
    private int _skip, _skipWay = 1, _skipPlace = 1, _mode, _before;
    private Gait _gait = Gait.Foot, _previous = Gait.Foot;
    private (Vector3 At, float Radius)? _extra;
    private float _sluggish, _slow, _medium, _fast, _pronto;

    internal bool Underwater { get; set; }
    internal bool Fights { get; set; } = true;
    internal bool MayFight { get; set; } = true;
    internal bool AlwaysRelative { get; private set; }
    internal int Mode => _mode;
    internal bool Looking => _looking;
    internal Transform3D Pose { get; private set; } = Transform3D.Identity;
    internal Vector3 Place => GameSpace.ToGodot(_calm.At);

    private static Vector3 Mix(Vector3 next, Vector3 old, float mix) => next + (old - next) * mix;
    private static float Mix(float next, float old, float mix) => next + (old - next) * mix;

    private static void Constrain(ref Vector3 way, Vector3 axis, float low, float high)
    {
        float along = way.Dot(axis), wanted = Math.Clamp(along, low, high);
        if (wanted == along) return;
        var rest = way - axis * along;
        if (rest.LengthSquared() > 1e-4f) way = axis * wanted + rest.Normalized() * MathF.Sqrt(1f - wanted * wanted);
    }

    private static void ConstrainAbout(Vector3 axis, ref Vector3 point, Vector3 centre, float low, float high)
    {
        var way = point - centre;
        float length = way.Length();
        if (length <= 1e-4f) return;
        way /= length;
        Constrain(ref way, axis, low, high);
        point = centre + way * length;
    }

    private static void Push(ref Vector3 point, float radius, Vector3 centre)
    {
        var way = point - centre;
        float length = way.Length();
        if (length < radius - 0.01f && length > 1e-5f) point = centre + way * (radius / length);
    }

    private static void Pull(ref Vector3 point, float radius, Vector3 centre)
    {
        var way = point - centre;
        float length = way.Length();
        if (length > radius + 0.01f) point = centre + way * (radius / length);
    }

    private static void PushLevel(ref Vector3 point, float radius, Vector3 centre, Vector3 axis) =>
        Push(ref point, radius, centre + axis * (point - centre).Dot(axis));

    private static void Leash(ref Frame frame, in Target target, float length)
    {
        Pull(ref frame.At, length, target.At);
        var way = target.At - frame.At;
        frame.Ahead = way.LengthSquared() > 1e-8f ? way.Normalized() : target.Ahead;
    }

    internal void Centre(float time)
    {
        _looking = false;
        _centring = true;
        _centreTime = time;
        if (time == 0f) _started = false;
    }

    internal void Turn(float heading, float height)
    {
        var way = GameSpace.ToGodot(Vector3.Forward.Rotated(Vector3.Up, heading));
        var from = GameSpace.ToGodot(body.GlobalPosition + body.RootOffset) + Y * 0.525f;
        float rise = Math.Clamp(height, -0.9f, 0.9f);
        _calm.Ahead = (way * MathF.Sqrt(1f - rise * rise) - Y * rise).Normalized();
        _calm.At = from - _calm.Ahead * 3.36f;
        _calm.Up = Y;
        (_centring, _looking, _started) = (false, false, true);
        (_last, _wayKept, _placeKept, _skipWay, _skipPlace) = (from, false, false, 1, 1);
        Finish(_calm);
    }

    private Target Find(in Subject subject, float dt)
    {
        var pose = subject.Pose;
        var target = new Target
        {
            At = GameSpace.ToGodot(pose.Origin), Up = GameSpace.ToGodot(pose.Basis.Y.Normalized()), Ahead = GameSpace.ToGodot(-pose.Basis.Z.Normalized()),
            Body = GameSpace.ToGodot(subject.Body), Radius = subject.Radius, Floor = MathF.Max(subject.Floor, 0.1f), Gait = subject.Gait, Jolt = GameSpace.ToGodot(subject.Jolt)
        };
        target.Look = target.At;
        target.Min = (target.Radius * 0.66f + 0.5f) * MinReach;
        target.Max = MathF.Min(2f * target.Min, MathF.Max(MaxReach, 3.6f * target.Radius));
        var from = target.At;
        if (subject is { Gait: Gait.Pole, Pole: { } pole })
        {
            target.Up = Y;
            target.At = GameSpace.ToGodot(Geometry3D.GetClosestPointToSegment(pose.Origin, pole.From, pole.To));
        }
        else target.At += target.Up * (0.7f * target.Radius);
        target.Look += target.At - from;
        if (target.At.DistanceSquaredTo(_last) >= 64f) return target;
        target.At = Mix(target.At, _last, _pronto);
        if (target.Up.Dot(_lastUp) > -0.99f) target.Up = Mix(target.Up, _lastUp, _slow).Normalized();
        if (dt > 0f) target.Speed = (target.At - _last) / dt;
        return target;
    }

    internal void Step(in Subject subject, Vector2 look, (Vector3 Place, float Radius)? prey, IReadOnlyList<(Vector3 Place, float Radius)> foes, float dt)
    {
        (_sluggish, _slow, _medium, _fast, _pronto) = (MathF.Pow(0.04f, dt), MathF.Pow(0.0016f, dt), MathF.Pow(2.56e-6f, dt), MathF.Pow(6.5536e-12f, dt), MathF.Pow(4.29497e-23f, dt));
        if (subject.Gait != _gait) (_previous, _gait) = (_gait, subject.Gait);
        var target = Find(subject, dt);
        target.Before = _previous;
        if (!_started || target.At.DistanceSquaredTo(_last) > 256f)
        {
            Centre(0f);
            _started = true;
            (_last, _lastUp, _wayKept, _placeKept, _skipWay, _skipPlace) = (target.At, target.Up, false, false, 1, 1);
            target.Speed = Vector3.Zero;
        }
        AlwaysRelative = false;
        var frame = new Frame { At = _calm.At, Ahead = _calm.Ahead, Up = Y };
        Settle(ref frame, ref target, look, prey, foes, dt);
        _calm = frame;
        frame.Shake(target.Jolt, target.At);
        Finish(frame);
        (_last, _lastUp) = (target.At, target.Up);
    }

    private void Finish(in Frame frame)
    {
        Vector3 ahead = GameSpace.ToGodot(frame.Ahead), up = GameSpace.ToGodot(frame.Upright(frame.Up));
        if (ahead.Cross(up).LengthSquared() < 1e-6f) up = MathF.Abs(ahead.Normalized().Dot(Pose.Basis.Y)) < 0.99f ? Pose.Basis.Y : Pose.Basis.Z;
        Pose = new Transform3D(Basis.LookingAt(ahead, up), GameSpace.ToGodot(frame.At));
    }

    private void Settle(ref Frame frame, ref Target target, Vector2 look, (Vector3, float)? prey, IReadOnlyList<(Vector3, float)> foes, float dt)
    {
        var old = frame;
        SmoothWay(ref frame, ref target, look, prey, foes, dt);
        if (target.Speed.LengthSquared() >= 1e-4f) return;
        if (frame.At.DistanceSquaredTo(old.At) < 1e-4f) frame.At = old.At;
        if (frame.Ahead.DistanceSquaredTo(old.Ahead) < 1e-6f) frame.Ahead = old.Ahead;
    }

    private void SmoothWay(ref Frame frame, ref Target target, Vector2 look, (Vector3, float)? prey, IReadOnlyList<(Vector3, float)> foes, float dt)
    {
        var old = frame;
        BlendWay(ref frame, ref target, look, prey, foes, dt);
        if (_skipWay <= 0 && _skip <= 0) frame.Smooth(old, _medium);
        else (_skipWay, _skip) = (Math.Max(_skipWay - 1, 0), Math.Max(_skip - 1, 0));
    }

    private void BlendWay(ref Frame frame, ref Target target, Vector2 look, (Vector3, float)? prey, IReadOnlyList<(Vector3, float)> foes, float dt)
    {
        Include(ref frame, ref target, look, prey, foes, dt);
        if (_before != _mode) _wayLeft = _mode == 2 ? 1f : 0f;
        if (!_wayKept || _mode != 2) _wayLeft = 0f;
        if (_wayLeft > 0f)
        {
            frame.Smooth(_oldWay, _wayLeft);
            _wayLeft -= dt;
        }
        (_oldWay, _wayKept) = (frame, true);
    }

    private void Include(ref Frame frame, ref Target target, Vector2 look, (Vector3, float)? prey, IReadOnlyList<(Vector3, float)> foes, float dt)
    {
        SmoothPlace(ref frame, ref target, look, prey, foes, dt);
        if (_looking)
        {
            frame.Ahead = (_lookAt - frame.At).Normalized();
            Constrain(ref frame.Ahead, Y, -0.97f, 0.97f);
            return;
        }
        var lead = target.Gait is Gait.Wall or Gait.Bound ? Vector3.Zero : new Vector3(target.Speed.X, 0f, target.Speed.Z) * 2f * dt;
        frame.Include(target.At + lead, 0.1f, 0.9f);
        if (_extra is { } extra) frame.Include(extra.At, extra.Radius, 0.88f);
        frame.Include(target.Look, target.Radius, 0.8f);
        Constrain(ref frame.Ahead, Y, target.Gait == Gait.Foot ? -0.5f : -0.97f, 0.97f);
    }

    private void SmoothPlace(ref Frame frame, ref Target target, Vector2 look, (Vector3, float)? prey, IReadOnlyList<(Vector3, float)> foes, float dt)
    {
        var old = frame.At;
        Collide(ref frame, ref target, look, prey, foes, dt);
        if (_skipPlace <= 0 && _skip <= 0) frame.At = target.At + Mix(frame.At - target.At, old - target.At, _slow);
        else _skipPlace = Math.Max(_skipPlace - 1, 0);
    }

    private void Collide(ref Frame frame, ref Target target, Vector2 look, (Vector3, float)? prey, IReadOnlyList<(Vector3, float)> foes, float dt)
    {
        var old = frame.At;
        BlendPlace(ref frame, ref target, look, prey, foes, dt);
        var place = frame.At;
        bool held = _skipPlace <= 0 && Rebound(old, ref place, BoxWorld.SeeThrough);
        if (Underwater) place.Y = MathF.Max(place.Y, Dry);
        uint solid = held && old.DistanceSquaredTo(target.At) > (target.Max + 1f) * (target.Max + 1f) ? BoxWorld.Camera | BoxWorld.SeeThrough : BoxWorld.Camera;
        Rebound(target.At, ref place, solid);
        if (body.Touching(GameSpace.ToGodot(place), Clearance, BoxWorld.Camera | BoxWorld.SeeThrough) is var (point, normal))
            place = GameSpace.ToGodot(point + normal * Clearance);
        frame.At = place;
    }

    private bool Rebound(Vector3 from, ref Vector3 to, uint layers)
    {
        var way = to - from;
        float length = way.Length();
        if (length < 1e-4f) return false;
        way /= length;
        if (body.Ray(GameSpace.ToGodot(from), GameSpace.ToGodot(from + way * MathF.Min(length, Seen)), layers) is not { } hit) return false;
        Vector3 point = GameSpace.ToGodot(hit.Position), normal = GameSpace.ToGodot(hit.Normal);
        to = point - way * Short;
        float off = normal.Dot(to - point);
        if (off > 0f && off < Clearance) to += normal * (Clearance - off);
        return true;
    }

    private void BlendPlace(ref Frame frame, ref Target target, Vector2 look, (Vector3, float)? prey, IReadOnlyList<(Vector3, float)> foes, float dt)
    {
        SwingIn(ref frame, ref target, look, prey, foes, dt);
        if (_before != _mode) _placeLeft = _mode == 2 ? 1f : 0f;
        if (!_placeKept || _mode != 2) _placeLeft = 0f;
        var from = frame.At - target.At;
        if (_placeLeft > 0f)
        {
            float level = new Vector2(from.X, from.Z).Length();
            float far = Mix(level, new Vector2(_oldPlace.At.X, _oldPlace.At.Z).Length(), _placeLeft);
            from = Mix(from, _oldPlace.At, _placeLeft);
            var way = new Vector2(from.X, from.Z).Normalized() * far;
            from = new Vector3(way.X, from.Y, way.Y);
            frame.At = target.At + from;
            _placeLeft -= dt;
        }
        (_oldPlace.At, _placeKept) = (from, true);
    }

    private void Enter(int mode) => (_before, _mode) = (_mode, mode);

    private void SwingIn(ref Frame frame, ref Target target, Vector2 look, (Vector3, float)? prey, IReadOnlyList<(Vector3, float)> foes, float dt)
    {
        if (!_centring)
        {
            LookRound(ref frame, ref target, look, prey, foes, dt);
            return;
        }
        Enter(1);
        var (way, axis, reach) = (-target.Ahead, target.Up, (target.Min + target.Max) * 0.5f);
        if (target.Gait == Gait.Water) (way, axis, reach) = (target.Up, Y, target.Max);
        bool wall = target.Gait is Gait.Wall or Gait.Bound;
        Constrain(ref way, axis, wall || target.Gait == Gait.Foot ? 0.3f : target.Gait == Gait.Water ? 0.7f : 0f, wall ? 1f : 0.7f);
        var place = target.At + way * reach;
        var ahead = (target.At - place).Normalized();
        if (_centreTime == 0f)
        {
            _centring = false;
            (frame.At, frame.Ahead) = (place, ahead);
            return;
        }
        frame.Ahead = Mix(ahead, frame.Ahead, _slow).Normalized();
        frame.At = Mix(place, frame.At, _slow);
        _centreTime -= dt;
        if (_centreTime <= 0f)
        {
            (_centreTime, _centring, _looking) = (0f, false, true);
            _lookAt = frame.At + frame.Ahead;
        }
        _skip = 1;
    }

    private void LookRound(ref Frame frame, ref Target target, Vector2 look, (Vector3, float)? prey, IReadOnlyList<(Vector3, float)> foes, float dt)
    {
        if (MathF.Abs(look.X) <= 0.1f && MathF.Abs(look.Y) <= 0.35f)
        {
            if (_looking && target.Gait != Gait.Throw && (target.Gait is Gait.Swing or Gait.Falling or Gait.Jump || target.Speed.LengthSquared() > 1e-4f)) _looking = false;
        }
        else
        {
            frame.At += target.Speed * dt;
            var pivot = target.At + target.Up * (target.Gait == Gait.Foot ? 1.25f * target.Radius : 0f);
            var centre = Mix(pivot, frame.At + frame.Ahead * pivot.DistanceTo(frame.At), _slow);
            var arm = (frame.At - centre).Rotated(frame.Up, -look.X * dt * 4f);
            float pitch = look.Y * dt * 3.5f;
            arm = arm.Rotated(frame.Side, -pitch);
            float length = arm.Length();
            if (length < 4f)
            {
                arm /= MathF.Max(length, 1e-5f);
                if (target.Gait is Gait.Wall or Gait.Bound)
                {
                    float over = arm.Dot(target.Up);
                    if (over > 0f) length += (1f - MathF.Sqrt(MathF.Max(1f - over * over, 0f))) * 4f;
                }
                else if (pitch < 0f) length -= pitch * 4f;
                arm *= MathF.Min(length, 4f);
            }
            frame.At = centre + arm;
            if (target.Gait is Gait.Foot or Gait.Wall or Gait.Bound)
            {
                float radius = 1.3f * target.Radius;
                Push(ref frame.At, radius, target.Body);
                var floor = target.Body - target.Up * MathF.Max(target.Floor - 0.25f, 0f);
                float above = (centre - floor).Dot(target.Up), below = (frame.At - floor).Dot(target.Up);
                if (above * below < 0f)
                {
                    float share = above / (above - below);
                    frame.At = centre + (frame.At - centre) * share;
                    Push(ref frame.At, radius, floor);
                }
            }
            ConstrainAbout(Y, ref frame.At, centre, target.Gait == Gait.Foot ? -0.9f : -0.97f, 0.97f);
            (_lookAt, _looking, _skip) = (centre, true, 1);
        }
        if (_looking) Enter(1);
        else Fight(ref frame, ref target, prey, foes, dt);
    }

    private void Fight(ref Frame frame, ref Target target, (Vector3 Place, float Radius)? prey, IReadOnlyList<(Vector3 Place, float Radius)> foes, float dt)
    {
        _extra = null;
        if (target.Gait is Gait.Wall or Gait.Bound or Gait.Swing or Gait.Zip or Gait.Pole) _apart = true;
        else if (target.Gait is not (Gait.Falling or Gait.Jump)) _apart = false;
        bool far = prey is { } gone && GameSpace.ToGodot(gone.Place).DistanceSquaredTo(target.At) > 3600f;
        if (!Fights || !MayFight || _apart || far || prey == null && foes.Count == 0)
        {
            Follow(ref frame, ref target);
            return;
        }
        Enter(2);
        if (prey is { } one) FaceOne(ref frame, ref target, GameSpace.ToGodot(one.Place), one.Radius, dt);
        else FaceMany(ref frame, ref target, foes);
    }

    private void FaceOne(ref Frame frame, ref Target target, Vector3 foe, float size, float dt)
    {
        AlwaysRelative = true;
        frame.At += target.Speed * (0.75f * dt);
        _skip = 1;
        var old = frame;
        ConstrainAbout(target.Up, ref frame.At, target.At, 0.35f, 0.5f);
        target.Max *= 0.8f;
        size = Math.Clamp(size * 0.5f, 0.75f, 2.5f);
        float level = new Vector2(foe.X - target.At.X, foe.Z - target.At.Z).Length();
        float side = Math.Clamp((level / Math.Clamp(size + target.Radius, 3f, 5f) - 1f) * 1.7f - 1f, -1f, 0.7f);
        frame.Behind(foe, target.At, side, _pronto);
        frame.At = Mix(frame.At, old.At, _fast);
        float gap = MathF.Max(foe.DistanceTo(target.At) - (size + target.Radius), 0f) * 0.5f + 1f;
        float more = (MathF.Max(target.Radius, size) - target.Radius) / (gap * gap) * 1.485f;
        target.Min += more;
        target.Max += more;
        Pull(ref frame.At, target.Max, target.At);
        PushLevel(ref frame.At, target.Min, target.At, frame.Up);
        PushLevel(ref frame.At, target.Min, foe, frame.Up);
        _extra = (2f * foe - target.At, size);
        frame.Smooth(old, _medium, _slow);
    }

    private void FaceMany(ref Frame frame, ref Target target, IReadOnlyList<(Vector3 Place, float Radius)> foes)
    {
        var centre = Vector3.Zero;
        Span<(Vector3 Way, float Weight)> found = stackalloc (Vector3, float)[Math.Min(foes.Count, 32)];
        for (int i = 0; i < found.Length; ++i)
        {
            var way = GameSpace.ToGodot(foes[i].Place) - target.At;
            float weight = Math.Clamp(1f - (way.Length() - 10f) * 0.05f, 0f, 1f);
            found[i] = (way * weight, weight);
            centre += found[i].Way;
        }
        centre /= found.Length;
        float spread = 0f;
        foreach (var (way, weight) in found) spread = MathF.Max(spread, way.DistanceTo(centre) * weight);
        target.Max *= Math.Clamp(spread * 0.065f + 1.1f, 1.1f, 1.75f);
        target.Min = target.Max * 0.75f;
        Leash(ref frame, target, target.Max);
        PushLevel(ref frame.At, target.Min, target.At, frame.Up);
        ConstrainAbout(target.Up, ref frame.At, target.At, 0.3f, 0.35f);
        float far = centre.Length();
        centre += target.At;
        if (far > 3f)
        {
            var old = frame;
            frame.Behind(centre, target.At, 0.6f, _pronto);
            float share = Math.Clamp(MathF.Abs(far - 16.5f) * 0.0740741f, 0f, 1f);
            frame.Smooth(old, share, share);
        }
        frame.Include(centre, spread, 0.8f);
    }

    private void Follow(ref Frame frame, ref Target target)
    {
        Enter(3);
        bool wall = target.Gait is Gait.Wall or Gait.Bound or Gait.Water || target is { Before: Gait.Wall, Gait: Gait.Zip };
        bool air = target.Gait is Gait.Swing or Gait.Falling or Gait.Jump;
        target.Min = _min = Mix(target.Min, _min, _slow);
        target.Max = _max = Mix(target.Max, _max, _slow);
        _low = Mix(wall || target.Gait == Gait.Foot ? 0.3f : 0f, _low, _slow);
        _high = Mix(wall ? 1f : 0.7f, _high, _slow);
        var up = Y;
        if (air)
        {
            var side = frame.Up.Cross(frame.Ahead);
            float lean = side.Dot(target.Speed) / 15f;
            lean = Math.Clamp(lean * MathF.Abs(lean) * 0.125f, -0.5f, 0.5f);
            up = frame.Up * MathF.Sqrt(1f - lean * lean) + side * lean;
        }
        frame.Up = _upTo = Mix(up, _upTo, _slow).Normalized();
        if (target.Gait == Gait.Zip)
        {
            var goal = target.At + target.Ahead * 5f;
            frame.Behind(goal, target.At, 0.8f, _pronto);
            frame.Include(goal, 0f, 0.8f);
        }
        ConstrainAbout(target.Up, ref frame.At, target.At, _low, _high);
        if (!wall || target.Up.Y < -0.15f) PushLevel(ref frame.At, target.Min, target.At, Y);
        Leash(ref frame, target, target.Max);
        if (!air) return;
        var across = (target.At - frame.At).Cross(Y).Normalized();
        if (across.LengthSquared() > 1e-8f) Constrain(ref frame.Ahead, across, -0.1f, 0.1f);
    }
}
