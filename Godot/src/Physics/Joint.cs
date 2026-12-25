using Godot;
using System;

namespace SpiderBrowser.Physics;

internal sealed class Joint
{
    private const float Near = 0.05f, Firm = 5f, ShortStep = 1f / 240f;
    private readonly Body _a, _b;
    private readonly bool _elbow;
    private readonly float _drag;
    private readonly Vector3 _pointA, _pointB, _axisA, _axisB, _sideA, _across, _along, _low, _high;
    private readonly (Vector3 Way, float Cos, float Sin)[] _cones;
    private readonly bool[] _near = [false, false];
    private bool _lowNear, _highNear;
    private readonly Memory[] _point = [new(), new(), new()], _bend = [new(), new()], _cone = [new(), new()];
    private readonly Memory _slow = new(), _lowest = new(), _highest = new();

    public Joint(Body a, Body b, Vector3 pointA, Vector3 pointB, bool elbow, Vector3 axisA, Vector3 axisB, Vector3 sideA, Vector3 sideB,
        float low, float high, (Vector3 Way, float Angle)[] cones, float drag)
    {
        (_a, _b, _pointA, _pointB, _elbow, _drag) = (a, b, pointA, pointB, elbow, drag);
        (_axisA, _axisB, _sideA) = (axisA.Normalized(), axisB.Normalized(), sideA.Normalized());
        _low = (new Basis(_axisB, low) * sideB).Normalized();
        _high = (new Basis(_axisB, high) * sideB).Normalized();
        _across = Square(_axisA);
        _along = _axisA.Cross(_across);
        _cones = Array.ConvertAll(cones, c => (c.Way.Normalized(), MathF.Cos(c.Angle), MathF.Sin(c.Angle)));
    }

    private static Vector3 Square(Vector3 way)
    {
        var side = way.Cross(Vector3.Right);
        if (side.Length() < 1e-4f) side = way.Cross(Vector3.Up);
        return side.Normalized();
    }

    private static Basis Between(Vector3 from, Vector3 to)
    {
        var axis = from.Cross(to);
        float sine = axis.Length();
        return sine * sine < 1e-5f ? Basis.Identity : new Basis(axis / sine, MathF.Atan2(sine, from.Dot(to)));
    }

    public float Close()
    {
        var gap = _a.Place + _a.Out(_pointA) - _b.Place - _b.Out(_pointB);
        _b.Place += gap;
        return gap.LengthSquared();
    }

    public void Foresee(bool held)
    {
        if (held)
        {
            _near[0] = _near[1] = _lowNear = _highNear = true;
            return;
        }
        var axis = _b.NextTurn * _axisB;
        var side = _a.NextTurn * _sideA;
        if (!_elbow)
        {
            for (int i = 0; i < _cones.Length; ++i) _near[i] = _cones[i].Cos + Near >= axis.Dot(_a.NextTurn * _cones[i].Way);
            side = Between(_a.NextTurn * _axisA, axis) * side;
        }
        _lowNear = side.Cross(_b.NextTurn * _low).Dot(axis) >= -Near;
        _highNear = side.Cross(_b.NextTurn * _high).Dot(axis) <= Near;
    }

    private static float Off(Vector3 a, Vector3 b, Vector3 axis) => -a.Cross(b).Dot(axis);

    public void SetUp(Solver solver, float dt)
    {
        solver.Join(_a, _a.Out(_pointA), _b, _b.Out(_pointB), dt, _point);
        Vector3 axisA = _a.Out(_axisA), axis = _b.Out(_axisB), side = _a.Out(_sideA);
        if (_drag > 0f)
        {
            var spin = _b.Spin - _a.Spin;
            var slow = solver.Turn(_a, _b, spin.Length() <= 1e-4f ? axis : spin.Normalized(), _slow);
            slow.Most = dt * _drag;
            slow.Least = -slow.Most;
        }
        if (_elbow)
        {
            Straight(_a.Out(_across), _bend[0]);
            Straight(_a.Out(_along), _bend[1]);
        }
        else
        {
            for (int i = 0; i < _cones.Length; ++i)
            {
                if (!_near[i]) continue;
                var way = _a.Out(_cones[i].Way);
                var out_ = axis - way * axis.Dot(way);
                float length = out_.Length();
                if (length < 1e-4f) continue;
                var edge = way * _cones[i].Cos + out_ * (_cones[i].Sin / length);
                Stop(edge, axis, edge.Cross(way) / _cones[i].Sin, _cone[i]);
            }
            side = Between(axisA, axis) * side;
        }
        if (_lowNear) Stop(side, _b.Out(_low), -axis, _lowest);
        if (_highNear) Stop(side, _b.Out(_high), axis, _highest);

        void Straight(Vector3 round, Memory memory)
        {
            var row = solver.Turn(_a, _b, round, memory);
            row.Most = Solver.Limitless;
            row.Fix = Off(axisA, axis, round) / MathF.Max(dt, ShortStep) * -0.5f;
        }

        void Stop(Vector3 a, Vector3 b, Vector3 round, Memory memory) =>
            Solver.Hold(solver.Turn(_a, _b, round, memory), Off(a, b, round), dt, Firm);
    }
}
