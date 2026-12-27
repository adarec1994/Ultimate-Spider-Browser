using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed partial class WolverineEffects(GameAssets assets, GameEntry pack)
{
    internal const uint Blocks = 401;
    private readonly GameEntry? _regen = Find(pack, 4, "FX_WLV_REGEN"), _shell = Find(pack, 21, "FX_WLV_REGEN_CYLINDER"), _block = Find(pack, 4, "FX_WLV_BLOCK");

    private static GameEntry? Find(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name));

    internal sealed partial class Glow(GameEffect? effect, Node3D? shell) : Node3D
    {
        private const float Fades = 1f / 3f;
        private readonly List<ShaderMaterial> _paint = [];
        private float _left = float.PositiveInfinity;
        internal bool Ends => float.IsFinite(_left);

        public override void _Ready()
        {
            if (effect != null) AddChild(effect);
            if (shell == null) return;
            AddChild(shell);
            foreach (var part in shell.FindChildren("*", nameof(MeshInstance3D), true, false).Append(shell).OfType<MeshInstance3D>())
            {
                part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                for (int i = 0; i < part.Mesh.GetSurfaceCount(); ++i)
                {
                    if (part.GetActiveMaterial(i)?.Duplicate() is not ShaderMaterial paint) continue;
                    part.SetSurfaceOverrideMaterial(i, paint);
                    _paint.Add(paint);
                }
            }
        }

        internal void End() => _left = MathF.Min(_left, Fades);

        public override void _Process(double delta)
        {
            if (!Ends) return;
            if ((_left -= (float)delta) <= 0f)
            {
                QueueFree();
                return;
            }
            var color = new Color(1f, 1f, 1f, _left / Fades);
            if (effect != null) effect.Tint = color;
            foreach (var paint in _paint) paint.SetShaderParameter("render_color", color);
        }
    }

    internal Glow Mends(Node3D body)
    {
        var glow = new Glow(GameEffect.Create(assets, _regen, quiet: true), _shell == null ? null : assets.Build(_shell, out _)) { Name = "Regeneration" };
        body.AddChild(glow);
        return glow;
    }

    internal void Show(Node world, uint what, Vector3 at)
    {
        if (what != Blocks || GameEffect.Create(assets, _block, quiet: true) is not { } flash) return;
        world.AddChild(flash);
        flash.Left = 1.2f;
        flash.GlobalPosition = at;
    }

    internal static Mesh Gashes()
    {
        const float Long = 0.62f, Wide = 0.021f, Apart = 0.085f, Bows = 0.05f;
        const int Steps = 9;
        var shape = new SurfaceTool();
        shape.Begin(Mesh.PrimitiveType.Triangles);
        for (int cut = -1; cut <= 1; ++cut)
        {
            float length = Long * (cut == 0 ? 1f : 0.84f);
            (Vector3 Left, Vector3 Right, float Along)? last = null;
            for (int i = 0; i <= Steps; ++i)
            {
                float along = i / (float)Steps, span = 2f * along - 1f, half = 0.5f * Wide * MathF.Sqrt(MathF.Max(0f, 1f - span * span));
                var middle = new Vector3(cut * Apart + Bows * (span * span - 0.5f), 0f, 0.5f * length * span);
                var now = (Left: middle - Vector3.Right * half, Right: middle + Vector3.Right * half, along);
                if (last is var (left, right, before))
                    foreach (var (point, across, down) in new[] { (left, 0f, before), (right, 1f, before), (now.Right, 1f, along), (left, 0f, before), (now.Right, 1f, along), (now.Left, 0f, along) })
                    {
                        shape.SetNormal(Vector3.Up);
                        shape.SetUV(new Vector2(across, down));
                        shape.AddVertex(point);
                    }
                last = now;
            }
        }
        shape.SetMaterial(new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode cull_disabled, depth_draw_never, shadows_disabled;
                    uniform float opacity = 1.0;
                    void fragment() {
                        float rim = smoothstep(0.55, 1.0, UV.x);
                        ALBEDO = mix(vec3(0.02), vec3(0.42), rim);
                        ROUGHNESS = 1.0;
                        SPECULAR = 0.0;
                        ALPHA = opacity * mix(0.85, 0.35, rim) * smoothstep(0.0, 0.12, UV.y) * smoothstep(1.0, 0.88, UV.y);
                    }
                    """
            }
        });
        return shape.Commit();
    }
}
