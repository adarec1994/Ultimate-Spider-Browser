using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Physics;

internal sealed class Memory
{
    public int Step = -1;
    public float Rate;
}

internal sealed class Solver
{
    public const float Limitless = 1e7f;
    private const float Slop = 0.02f, Soft = 0.3f, ShortStep = 1f / 240f;

    internal sealed class Row
    {
        public Body A = null!;
        public Body? B;
        public bool Turning;
        public Vector3 Way, ArmA, ArmB, TurnA, TurnB;
        public float Least, Most, Sum, Before, Off, LastOff, Goal, Fix, Stiff, Grip;
        public Row? Under;
        public bool Free;
        public Memory Memory = null!;

        public float Speed => Turning
            ? (A.Spin - (B?.Spin ?? Vector3.Zero)).Dot(Way)
            : (A.Speed + A.Spin.Cross(ArmA) - (B == null ? Vector3.Zero : B.Speed + B.Spin.Cross(ArmB))).Dot(Way);

        public float LastSpeed =>
            (A.LastSpeed + A.LastSpin.Cross(ArmA) - (B == null ? Vector3.Zero : B.LastSpeed + B.LastSpin.Cross(ArmB))).Dot(Way);

        private float Given => Turning
            ? (A.Veer - (B?.Veer ?? Vector3.Zero)).Dot(Way)
            : (A.Give + A.Veer.Cross(ArmA) - (B == null ? Vector3.Zero : B.Give + B.Veer.Cross(ArmB))).Dot(Way);

        public void Apply(float pulse)
        {
            A.Veer += pulse * TurnA;
            if (B != null) B.Veer -= pulse * TurnB;
            if (Turning) return;
            A.Give += pulse * A.Light * Way;
            if (B != null) B.Give -= pulse * B.Light * Way;
        }

        public float Clamp(float pulse)
        {
            if (Under != null)
            {
                Most = MathF.Abs(Under.Sum) * Grip;
                Least = -Most;
            }
            return Math.Clamp(pulse, Least, Most);
        }

        public float Relax()
        {
            LastOff = Off;
            Off = Given - Goal;
            Before = Sum;
            Sum = Clamp(Sum - Off / Stiff);
            Apply(Sum - Before);
            float change = (Sum - Before) * Stiff;
            return change * change;
        }
    }

    internal sealed class Point
    {
        public Body A = null!, B = null!;
        public Vector3 ArmA, ArmB, Sum, Before, Off, LastOff, Goal, Fix, Stiff;
        public Basis TurnA, TurnB, Inverse;
        public Memory[] Memory = null!;

        public Vector3 Speed => A.Speed + A.Spin.Cross(ArmA) - B.Speed - B.Spin.Cross(ArmB);

        public void Weigh()
        {
            TurnA = Turns(A, ArmA);
            TurnB = Turns(B, ArmB);
            float light = A.Light + B.Light;
            Vector3 x = new Vector3(light, 0f, 0f) + TurnA.X.Cross(ArmA) + TurnB.X.Cross(ArmB),
                y = new Vector3(0f, light, 0f) + TurnA.Y.Cross(ArmA) + TurnB.Y.Cross(ArmB),
                z = new Vector3(0f, 0f, light) + TurnA.Z.Cross(ArmA) + TurnB.Z.Cross(ArmB);
            Vector3 yz = y.Cross(z), zx = z.Cross(x), xy = x.Cross(y);
            float scale = 1f / xy.Dot(z);
            Inverse = new Basis(yz * scale, zx * scale, xy * scale);
            Stiff = new Vector3(x.X, y.Y, z.Z);
        }

        private static Basis Turns(Body body, Vector3 arm) =>
            new(body.Loose * arm.Cross(Vector3.Right), body.Loose * arm.Cross(Vector3.Up), body.Loose * arm.Cross(new Vector3(0f, 0f, 1f)));

        public void Apply(Vector3 pulse)
        {
            A.Give += pulse * A.Light;
            A.Veer += TurnA * pulse;
            B.Give -= pulse * B.Light;
            B.Veer -= TurnB * pulse;
        }

        public float Relax()
        {
            LastOff = Off;
            Off = A.Give + A.Veer.Cross(ArmA) - B.Give - B.Veer.Cross(ArmB) - Goal;
            Before = Sum;
            var step = -(Inverse * Off);
            Sum += step;
            Apply(step);
            step *= Stiff;
            return MathF.Max(step.X * step.X, MathF.Max(step.Y * step.Y, step.Z * step.Z));
        }
    }

    private readonly List<Row> _touches = [], _limits = [];
    private readonly List<Point> _points = [];
    private readonly Stack<Row> _spareRows = [];
    private readonly Stack<Point> _sparePoints = [];
    private int _step;

    public void Clear()
    {
        foreach (var row in _touches) _spareRows.Push(row);
        foreach (var row in _limits) _spareRows.Push(row);
        foreach (var point in _points) _sparePoints.Push(point);
        _touches.Clear();
        _limits.Clear();
        _points.Clear();
    }

    private Row Fresh(List<Row> into, Body a, Body? b, Vector3 way, Memory memory)
    {
        if (!_spareRows.TryPop(out var row)) row = new Row();
        (row.A, row.B, row.Way, row.Memory) = (a, b, way, memory);
        row.Sum = row.Before = row.Off = row.LastOff = row.Goal = row.Fix = row.Grip = 0f;
        (row.Least, row.Most, row.Under) = (-Limitless, 0f, null);
        into.Add(row);
        return row;
    }

    public Row Touch(Body a, Vector3 armA, Body? b, Vector3 armB, Vector3 way, Memory memory)
    {
        var row = Fresh(_touches, a, b, way, memory);
        (row.Turning, row.ArmA, row.ArmB) = (false, armA, armB);
        row.TurnA = a.Loose * armA.Cross(way);
        row.Stiff = a.Light + row.TurnA.Cross(armA).Dot(way);
        if (b == null) return row;
        row.TurnB = b.Loose * armB.Cross(way);
        row.Stiff += b.Light + row.TurnB.Cross(armB).Dot(way);
        return row;
    }

    public Row Turn(Body a, Body b, Vector3 axis, Memory memory)
    {
        var row = Fresh(_limits, a, b, axis, memory);
        row.Turning = true;
        row.TurnA = a.Loose * axis;
        row.TurnB = b.Loose * axis;
        row.Stiff = (a.Loose + b.Loose) * axis.LengthSquared();
        return row;
    }

    public Point Join(Body a, Vector3 armA, Body b, Vector3 armB, float dt, Memory[] memory)
    {
        if (!_sparePoints.TryPop(out var point)) point = new Point();
        (point.A, point.B, point.ArmA, point.ArmB, point.Memory) = (a, b, armA, armB, memory);
        point.Sum = point.Before = point.Off = point.LastOff = point.Goal = Vector3.Zero;
        point.Fix = (a.Place + armA - b.Place - armB) * (-0.5f / MathF.Max(dt, ShortStep));
        point.Weigh();
        _points.Add(point);
        return point;
    }

    public static void Hold(Row row, float over, float dt, float limit)
    {
        float speed = -((over - Slop) / MathF.Max(dt, ShortStep));
        if (speed <= 0f) speed *= Soft;
        speed = MathF.Max(speed, -limit);
        (row.Goal, row.Fix) = speed < 0f ? (0f, speed) : (speed, 0f);
    }

    private static float Kept(Memory memory, int step) => memory.Step == step ? memory.Rate : 0f;

    public void Solve(IReadOnlyList<Body> bodies, float dt)
    {
        int last = _step, now = ++_step;
        foreach (var body in bodies) body.Drive(dt);
        foreach (var rows in new[] { _touches, _limits })
            foreach (var row in rows)
            {
                row.Goal -= row.Speed;
                row.Sum = row.Clamp(dt * Kept(row.Memory, last));
                row.Apply(row.Sum);
            }
        foreach (var point in _points)
        {
            point.Goal -= point.Speed;
            point.Sum = dt * new Vector3(Kept(point.Memory[0], last), Kept(point.Memory[1], last), Kept(point.Memory[2], last));
            point.Apply(point.Sum);
        }
        Iterate(bodies, 4, 4, 0.01f);
        foreach (var rows in new[] { _touches, _limits })
            foreach (var row in rows)
            {
                (row.Memory.Step, row.Memory.Rate) = (now, row.Sum / dt);
                row.Goal += row.Fix;
            }
        foreach (var point in _points)
        {
            for (int i = 0; i < 3; ++i) (point.Memory[i].Step, point.Memory[i].Rate) = (now, point.Sum[i] / dt);
            point.Goal += point.Fix;
        }
        Iterate(bodies, 4, 8, 0.25f);
        foreach (var body in bodies) body.Move(dt);
    }

    private void Iterate(IReadOnlyList<Body> bodies, int most, int least, float enough)
    {
        int round = 0, all = 0;
        float worst = 100f, square = 0f, product = 0f;
        while (all <= most && worst > enough || round < 1)
        {
            ++round;
            ++all;
            bool steady = round > least;
            if (steady) square = product = 0f;
            worst = 0f;
            foreach (var row in _touches) Relax(row);
            foreach (var point in _points)
            {
                worst = MathF.Max(worst, point.Relax());
                if (!steady) continue;
                var change = point.Off - point.LastOff;
                product += change.Dot(point.LastOff);
                square += change.LengthSquared();
            }
            foreach (var row in _limits) Relax(row);
            if (!steady || square < 1e-7f) continue;
            float leap = -(product / square) - 1f;
            if (leap < 1f) continue;
            foreach (var body in bodies) body.Give = body.Veer = Vector3.Zero;
            foreach (var row in _touches) Leap(row, leap);
            foreach (var point in _points)
            {
                point.Sum = point.Before + (point.Sum - point.Before) * leap;
                point.Apply(point.Sum);
            }
            foreach (var row in _limits) Leap(row, leap);
            round = 0;

            void Relax(Row row)
            {
                worst = MathF.Max(worst, row.Relax());
                if (!steady) return;
                float margin = 0.2f / row.Stiff;
                row.Free = margin + row.Least < row.Sum && row.Sum < row.Most - margin;
                if (!row.Free) return;
                float change = row.Off - row.LastOff;
                product += change * row.LastOff;
                square += change * change;
            }
        }
    }

    private static void Leap(Row row, float leap)
    {
        if (row.Free) row.Sum = row.Before + (row.Sum - row.Before) * leap;
        row.Sum = row.Clamp(row.Sum);
        row.Apply(row.Sum);
    }
}
