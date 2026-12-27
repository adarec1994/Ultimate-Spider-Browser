using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

internal sealed class Past(int most)
{
    private readonly List<Vector3> _spots = [];

    internal void Note(Vector3 at)
    {
        if (_spots.Count > 0 && _spots[^1].DistanceTo(at) > 6f) _spots.Clear();
        if (_spots.Count > 0 && _spots[^1].DistanceSquaredTo(at) < 0.0004f)
        {
            if (_spots.Count > 1) _spots.RemoveAt(0);
            return;
        }
        _spots.Add(at);
        if (_spots.Count > most) _spots.RemoveAt(0);
    }

    internal void Forget() => _spots.Clear();

    internal int Read(Span<Vector3> into, float length)
    {
        if (_spots.Count < 2) return 0;
        float step = length / (into.Length - 1), walked = 0f;
        int found = 1;
        into[0] = _spots[^1];
        for (int i = _spots.Count - 1; i > 0 && found < into.Length; --i)
        {
            Vector3 from = _spots[i], to = _spots[i - 1];
            float span = from.DistanceTo(to);
            while (found < into.Length && walked + span >= step * found)
            {
                into[found] = from.Lerp(to, (step * found - walked) / MathF.Max(span, 1e-5f));
                ++found;
            }
            walked += span;
        }
        if (found < 3) return 0;
        var last = into[found - 1];
        for (int i = found; i < into.Length; ++i) into[i] = last;
        return found;
    }
}

public partial class Wake : MeshInstance3D
{
    private const int Steps = 14;
    private const float Tiles = 0.72f;
    private readonly ImmediateMesh _shape = new();
    private bool _drawn;

    internal static Wake Of(string name, Texture2D? art) => new()
    {
        Name = name, TopLevel = true, CastShadow = ShadowCastingSetting.Off, ExtraCullMargin = 4f, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
        MaterialOverride = new StandardMaterial3D
        {
            AlbedoTexture = art, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, VertexColorUseAsAlbedo = true,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled
        }
    };

    public override void _Ready() => Mesh = _shape;

    internal void Fold()
    {
        if (_drawn) _shape.ClearSurfaces();
        _drawn = false;
    }

    internal void Lay(Past past, Vector3 across, float width, float length, float strength)
    {
        Span<Vector3> path = stackalloc Vector3[Steps];
        if (strength <= 0.01f || past.Read(path, length) == 0)
        {
            Fold();
            return;
        }
        _shape.ClearSurfaces();
        GlobalTransform = new Transform3D(Basis.Identity, path[0]);
        _shape.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < Steps; ++i)
        {
            float along = i / (Steps - 1f);
            var way = path[Math.Max(i - 1, 0)] - path[Math.Min(i + 1, Steps - 1)];
            var side = way.LengthSquared() > 1e-6f ? way.Normalized().Cross(across) : Vector3.Right;
            side = side.LengthSquared() > 1e-4f ? side.Normalized() : Vector3.Right;
            side *= 0.5f * width * (1f - 0.5f * along);
            _shape.SurfaceSetColor(new Color(1f, 1f, 1f, strength * (1f - along) * MathF.Min(1f, 0.25f + 6f * along)));
            _shape.SurfaceSetUV(new Vector2(0f, along * length * Tiles));
            _shape.SurfaceAddVertex(path[i] - path[0] - side);
            _shape.SurfaceSetColor(new Color(1f, 1f, 1f, strength * (1f - along) * MathF.Min(1f, 0.25f + 6f * along)));
            _shape.SurfaceSetUV(new Vector2(1f, along * length * Tiles));
            _shape.SurfaceAddVertex(path[i] - path[0] + side);
        }
        _shape.SurfaceEnd();
        _drawn = true;
    }
}
