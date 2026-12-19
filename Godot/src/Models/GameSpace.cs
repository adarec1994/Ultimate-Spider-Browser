using Godot;

namespace SpiderBrowser.Models;

// USM.exe 587DA0 sets projection W = +Z. Game data is Y-up, +Z forward.
// Reflect Z once as spatial values enter Godot (Y-up, -Z forward).
// The native pose decoder, raw PCM records, colors and UVs stay in game space.
internal static class GameSpace
{
    internal static Vector3 ToGodot(Vector3 v) => new(v.X, v.Y, -v.Z);

    // A local transform changes basis on both sides: F * T * F.
    // A proper rotation stays proper, including on bones and physics bodies.
    internal static Transform3D ToGodot(Transform3D t) => new(
        ToGodot(t.Basis.X), ToGodot(t.Basis.Y), -ToGodot(t.Basis.Z), ToGodot(t.Origin));

    internal static Quaternion ToGodot(Quaternion q) => new(-q.X, -q.Y, q.Z, q.W);
}
