using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Traffic;

internal enum Interest { Danger = 1, Spectacle = 2, Hazard = 3, Applause = 4, Curiosity = 5 }

internal sealed class PointsOfInterest
{
    internal sealed class Point
    {
        public Vector3 Position;
        public Interest Kind;
        public float Radius, Priority, Time;
        public int Id = -1;
    }

    private const int Capacity = 75;
    private readonly List<Point> _points = [];
    public int Count => _points.Count;

    public void Add(Vector3 position, Interest kind, float radius, float priority, float time)
    {
        foreach (var point in _points)
        {
            if (point.Id >= 0 || point.Kind != kind || point.Position.DistanceSquaredTo(position) > 9f) continue;
            point.Time = Mathf.Max(point.Time, time);
            return;
        }
        if (_points.Count < Capacity)
            _points.Add(new Point { Position = position, Kind = kind, Radius = radius, Priority = priority, Time = time });
    }

    private int _next;

    public int Place(Vector3 position, Interest kind, float radius, float priority)
    {
        if (_points.Count >= Capacity) return -1;
        foreach (var point in _points)
            if (point.Id >= 0 && point.Kind == kind && point.Radius == radius && point.Priority == priority &&
                point.Position.IsEqualApprox(position)) return -1;
        _points.Add(new Point { Position = position, Kind = kind, Radius = radius, Priority = priority, Time = float.PositiveInfinity, Id = _next });
        return _next++;
    }

    public bool Remove(int id) => _points.RemoveAll(p => p.Id == id && id >= 0) > 0;

    public bool Move(int id, Vector3 position)
    {
        foreach (var point in _points)
        {
            if (point.Id != id) continue;
            point.Position = position;
            return true;
        }
        return false;
    }

    public void Advance(float dt)
    {
        for (int i = _points.Count - 1; i >= 0; --i)
            if ((_points[i].Time -= dt) <= 0f) _points.RemoveAt(i);
    }

    public Point? Strongest(Vector3 position)
    {
        Point? best = null;
        foreach (var point in _points)
            if (point.Position.DistanceSquaredTo(position) <= point.Radius * point.Radius &&
                (best == null || point.Priority > best.Priority)) best = point;
        return best;
    }

    public bool Reaches(Point point, Vector3 position) => _points.Contains(point) && point.Position.DistanceSquaredTo(position) <= point.Radius * point.Radius;

    public bool DangerAt(Vector3 position) => DangerAt(position, 0, null);

    public bool DangerAt<T>(Vector3 position, T source, Func<T, int, bool>? own)
    {
        foreach (var point in _points)
            if (point.Kind is Interest.Danger or Interest.Hazard &&
                point.Position.DistanceSquaredTo(position) <= point.Radius * point.Radius && own?.Invoke(source, point.Id) != true) return true;
        return false;
    }

    public void Clear() => _points.Clear();
}
