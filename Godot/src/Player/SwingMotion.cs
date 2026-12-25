using Godot;
using System;
using System.Linq;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

public partial class SwingMotion : RefCounted
{
    private const float Period = 1f / 30f;
    private static readonly Vector3 Up = Vector3.Up;
    public Basis Frame { get; set; } = Basis.Identity;
    public float LaunchYaw { get; private set; }
    private readonly float[] _history = new float[30];
    private readonly Map _rules;
    private int _index;
    private float _filled;

    public SwingMotion() => _rules = new Map();
    internal SwingMotion(Map rules) => _rules = rules;

    public string Choose(string group, Map inputs, string previous, float roll)
    {
        foreach (var item in _rules[group].AsGodotArray())
        {
            var rule = item.AsGodotDictionary();
            string before = rule["previous"].AsString();
            if (before != "" && before != previous) continue;
            var parameters = rule["parameters"].AsInt32Array();
            var bounds = rule["bounds"].AsFloat32Array();
            bool matches = true;
            for (int i = 0; i < parameters.Length && matches; i++)
            {
                float value = inputs.TryGetValue(parameters[i], out var input) ? input.AsSingle() : 0f;
                matches = value >= bounds[2 * i] && value <= bounds[2 * i + 1];
            }
            if (!matches) continue;
            var choices = rule["choices"].AsGodotDictionary();
            if (roll < 0f) roll = choices.Count > 1 ? GD.Randf() : 0f;
            foreach (var (state, weight) in choices)
            {
                roll -= weight.AsSingle();
                if (roll <= 0f) return state.AsString();
            }
        }
        GD.PushError("Missing mounted animation for " + group);
        return "Swing_Cycle_A";
    }

    public string Launch(Vector3 heading, Vector3 velocity, Vector3 arm, bool ground)
    {
        if (heading.Slide(Up).LengthSquared() < 0.0001f) heading = Vector3.Forward;
        Frame = Basis.LookingAt(heading, Up);
        var travel = velocity.Slide(Up);
        if (travel.IsZeroApprox()) travel = heading;
        LaunchYaw = -Mathf.RadToDeg(travel.SignedAngleTo(arm.Slide(Up), Up));
        return Choose("Swing_Launch", new Map { [13] = LaunchYaw }, ground ? "Jump_To_Swing" : "", -1f);
    }

    internal void Orient(Vector3 pull, Vector3 velocity, float elapsed)
    {
        var up = pull.LengthSquared() >= 0.01f ? pull.Normalized() : Up;
        var tangent = velocity.Slide(up);
        if (tangent.LengthSquared() < 0.0001f) tangent = -Frame.Z.Slide(up);
        if (tangent.LengthSquared() < 0.0001f) tangent = up.Cross(Frame.X);
        var target = Basis.LookingAt(tangent.Normalized(), up);
        float amount = elapsed < 1f ? elapsed * elapsed : 0.5f;
        var forward = -Frame.Slerp(target, amount).Z.Slide(up);
        Frame = forward.LengthSquared() > 0.0001f ? Basis.LookingAt(forward.Normalized(), up) : target;
    }

    public string WallPose(Vector3 normal, float gap, float speed)
    {
        if (gap < 1.2f && speed < 10f)
            return Up.Cross(normal).Dot(-Frame.Z) < 0f ? "SwingToStickyHangRight" : "SwingToStickyHangLeft";
        if (speed <= 10f) return "";
        float bearing = Mathf.RadToDeg(MathF.Atan2(normal.Dot(Frame.X), normal.Dot(-Frame.Z)));
        if (MathF.Abs(bearing) is < 45f or > 135f) return "";
        return bearing > 0f ? "SwingBounceRight" : "SwingBounceLeft";
    }

    public float Angle()
    {
        float arc = MathF.Acos(Math.Clamp(Frame.Z.Y, -1f, 1f));
        return Mathf.RadToDeg(Mathf.PosMod(Frame.Y.Y <= 0f ? -arc : arc, MathF.Tau));
    }

    internal string ExitPose(float height, float elapsed) =>
        Choose("Jump_From_Swing", new Map { [10] = Angle(), [17] = elapsed, [106] = height }, "", -1f);

    public float Sample(float degrees, float dt, bool entering)
    {
        if (entering)
        {
            Array.Fill(_history, degrees);
            _index = 0;
            _filled = 0f;
        }
        while (dt >= 0.0005f)
        {
            if (_filled >= Period - 0.000001f)
            {
                _index = (_index + 1) % _history.Length;
                _filled = 0f;
            }
            float part = MathF.Min(dt, Period - _filled);
            _filled += part;
            _history[_index] = Mathf.Lerp(_history[_index], degrees, part / _filled);
            dt -= part;
        }
        return _history.Average();
    }

    public float Pose(float degrees) => degrees switch
    {
        < 22.5f => 12f + MathF.Max(degrees, 0f) / 45f,
        < 180f => degrees / 22.5f,
        _ => 8f + (degrees - 180f) / 45f
    };
}
