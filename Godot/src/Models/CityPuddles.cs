using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed class CityPuddles
{
    private const float Cell = 4.5f, NoFloor = -10000f, Pools = 0.6f, Nearest = 70f, Farthest = 250f;
    private const int Pace = 48;
    private static readonly Vector2I Nowhere = new(int.MinValue, int.MinValue);
    private readonly MultiMesh _pools;
    private readonly Vector2I[] _held, _around;
    private readonly int _side;
    private Vector2I _center = Nowhere;
    private int _next;

    internal float Reach { get; }
    internal static float ReachOf(float scale) => MathF.Min(Farthest, Nearest * MathF.Pow(MathF.Max(1f, scale), 0.7f));

    internal CityPuddles(MultiMesh pools, float reach, int side)
    {
        (_pools, Reach, _side) = (pools, reach, side);
        int radius = side / 2;
        _held = [.. Enumerable.Repeat(Nowhere, side * side)];
        _around = [.. Enumerable.Range(0, side * side).Select(i => new Vector2I(i % side - radius, i / side - radius)).OrderBy(c => c.LengthSquared())];
    }

    internal static int SideOf(float reach) => 2 * Mathf.CeilToInt(reach / Cell) + 1;

    private static float Chance(int x, int z) => Mathf.PosMod(MathF.Sin(x * 12.9898f + z * 78.233f) * 43758.547f, 1f);

    internal void Follow(Vector3 eye, PhysicsDirectSpaceState3D? space)
    {
        if (space == null) return;
        var center = new Vector2I(Mathf.FloorToInt(eye.X / Cell), Mathf.FloorToInt(eye.Z / Cell));
        if (center != _center) (_center, _next) = (center, 0);
        if (_next >= _around.Length) return;
        using var query = new PhysicsRayQueryParameters3D { HitBackFaces = true };
        for (int left = Pace; left > 0 && _next < _around.Length; ++_next)
        {
            var cell = _center + _around[_next];
            int slot = Mathf.PosMod(cell.X, _side) + _side * Mathf.PosMod(cell.Y, _side);
            if (_held[slot] == cell) continue;
            _held[slot] = cell;
            var at = new Vector3((cell.X + 0.2f + 0.6f * Chance(cell.Y, cell.X)) * Cell, NoFloor, (cell.Y + 0.2f + 0.6f * Chance(cell.X + 7, cell.Y)) * Cell);
            if (Chance(cell.X, cell.Y) < Pools)
            {
                --left;
                if (Floor(at.X, at.Z) is { Up: > 0.98f } floor && Even(at.X, at.Z, floor.Height)) at.Y = floor.Height;
            }
            _pools.SetInstanceTransform(slot, new Transform3D(Basis.Identity, at));
        }

        (float Height, float Up)? Floor(float x, float z)
        {
            query.From = new Vector3(x, 900, z);
            query.To = new Vector3(x, -100, z);
            using var hit = space.IntersectRay(query);
            return hit.Count != 0 && hit["collider"].AsGodotObject() is StaticBody3D ? (hit["position"].AsVector3().Y, hit["normal"].AsVector3().Y) : null;
        }

        bool Even(float x, float z, float height)
        {
            const float reach = 1.3f;
            foreach (var (dx, dz) in new[] { (reach, reach), (-reach, -reach), (reach, -reach), (-reach, reach) })
                if (Floor(x + dx, z + dz) is not { } there || MathF.Abs(there.Height - height) > 0.02f) return false;
            return true;
        }
    }
}
