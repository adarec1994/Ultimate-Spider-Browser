using Godot;

namespace SpiderBrowser.Models;

internal static class GameSpace
{
    internal static Vector3 ToGodot(Vector3 v) => new(v.X, v.Y, -v.Z);

    internal static Transform3D ToGodot(Transform3D t) => new(
        ToGodot(t.Basis.X), ToGodot(t.Basis.Y), -ToGodot(t.Basis.Z), ToGodot(t.Origin));

    internal static Quaternion ToGodot(Quaternion q) => new(-q.X, -q.Y, q.Z, q.W);
}
