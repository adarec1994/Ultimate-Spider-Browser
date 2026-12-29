using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed class BoomerangEffects(GameAssets assets, GameEntry home)
{
    internal const uint Booms = 555;
    internal const float Large = 0.95f, Handy = 0.62f;
    private static readonly string[] Blasts = [BoomerangData.Gang, "CH_VWR_GREEN_GOBLIN"], Fires = ["V09_EXTRA_PACK", BoomerangData.Jets];

    private const float Slim = 0.45f;

    private GameEntry? Find(string[] packs, uint type, string name)
    {
        foreach (string pack in packs)
            if (assets.TryGet($"game://packs/pc/{pack}.PCPACK", out var held) && held.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) is { } entry) return entry;
        return null;
    }

    private static IEnumerable<MeshInstance3D> Parts(Node root) => root.FindChildren("*", nameof(MeshInstance3D), true, false).Append(root).OfType<MeshInstance3D>();

    internal Node3D? Blade()
    {
        if (home.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(BoomerangData.Item)) is not { } entry || assets.Build(entry, out _, out _, animate: false) is not { } blade) return null;
        foreach (var part in Parts(blade)) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return blade;
    }

    internal GameEffect? Flame()
    {
        if (GameEffect.Create(assets, Find(Fires, 4, "FX_MISSILETRAIL"), quiet: true) is not { } flame) return null;
        (flame.Size, flame.Scale) = (Slim, Vector3.One * Slim);
        flame.Kept = true;
        flame.ProcessMode = Node.ProcessModeEnum.Pausable;
        return flame;
    }

    internal void Show(Node world, uint what, Vector3 at)
    {
        if (what != Booms || GameEffect.Create(assets, Find(Blasts, 4, "FX_EXPLO_AERIALSM"), quiet: true) is not { } boom) return;
        world.AddChild(boom);
        (boom.Left, boom.GlobalPosition) = (1.4f, at);
        (boom.Size, boom.Scale) = (0.8f, Vector3.One * 0.8f);
    }
}

internal sealed partial class BladeTrail(Node3D blade, float wide = 0.4f) : MeshInstance3D
{
    private const int Most = 14;
    private static ShaderMaterial? s_paint;
    private readonly List<Vector3> _places = [];
    private readonly ImmediateMesh _shape = new();

    private static ShaderMaterial Paint => s_paint ??= new ShaderMaterial
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, blend_add;
                void fragment() {
                    float edge = 1.0 - abs(UV.x * 2.0 - 1.0);
                    ALBEDO = vec3(1.0, 0.78, 0.3);
                    ALPHA = 0.45 * edge * UV.y * UV.y;
                }
                """
        }
    };

    public override void _Ready()
    {
        (TopLevel, Mesh, CastShadow, ProcessMode, MaterialOverride) = (true, _shape, ShadowCastingSetting.Off, ProcessModeEnum.Pausable, Paint);
        GlobalTransform = Transform3D.Identity;
    }

    internal void Breaks() => _places.Clear();

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(blade) || !blade.IsInsideTree() || GetViewport().GetCamera3D() is not { } eye) return;
        _places.Add(blade.GlobalPosition);
        if (_places.Count > Most) _places.RemoveAt(0);
        _shape.ClearSurfaces();
        if (_places.Count < 3 || _places[0].DistanceSquaredTo(_places[^1]) < 0.04f) return;
        _shape.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < _places.Count; ++i)
        {
            var along = _places[Math.Min(i + 1, _places.Count - 1)] - _places[Math.Max(i - 1, 0)];
            var side = along.Cross(eye.GlobalPosition - _places[i]);
            side = side.LengthSquared() > 1e-8f ? side.Normalized() * (0.5f * wide) : Vector3.Zero;
            float share = i / (_places.Count - 1f);
            foreach (float hand in new[] { -1f, 1f })
            {
                _shape.SurfaceSetUV(new Vector2(0.5f + 0.5f * hand, share));
                _shape.SurfaceAddVertex(_places[i] + side * hand);
            }
        }
        _shape.SurfaceEnd();
    }
}
