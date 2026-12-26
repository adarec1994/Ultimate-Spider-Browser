using Godot;
using System;

namespace SpiderBrowser.Models;

public partial class TokenGame
{
    private static readonly Color WebPink = new("ff3f9e"), WebTeal = new("35e0d0");
    private ShaderMaterial? _webGlass, _webDisc;

    private bool Guest => _hero.City?.Role.Guest == true;
    private Color OwnTint(Course race, GateKind kind) => race.Storm ? Guest ? WebPink : Colors.Red : GateColor(kind);

    private const string Web = """
        float web(vec2 at, float spokes, float rings, float soft) {
            float turn = atan(at.y, at.x) + TIME * 0.12;
            float far = length(at);
            float part = fract(turn * spokes / TAU) - 0.5;
            float spoke = abs(abs(part) - 0.5) * TAU / spokes * far;
            float sag = far * (1.0 + 0.13 * (1.0 - 4.0 * part * part));
            float ring = abs(fract(sag * rings) - 0.5) / rings;
            float thin = 0.008 + 0.005 * far;
            return max(1.0 - smoothstep(thin, thin + soft, spoke), 1.0 - smoothstep(thin, thin + soft, ring)) * smoothstep(0.02, 0.09, far);
        }
        """;

    private ShaderMaterial WebGlass() => _webGlass ??= new ShaderMaterial { Shader = new Shader { Code = $$"""
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_back;
        uniform vec4 pink : source_color;
        instance uniform vec4 accent : source_color = vec4(1.0);
        {{Web}}
        void fragment() {
            vec3 facing = normalize(NORMAL);
            float edge = 1.0 - clamp(dot(facing, normalize(VIEW)), 0.0, 1.0);
            vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), VIEW));
            vec3 over = cross(normalize(VIEW), side);
            vec2 at = vec2(dot(facing, side), dot(facing, over));
            float soft = max(fwidth(at.x) + fwidth(at.y), 0.004);
            float lines = web(at, 12.0, 3.5, soft);
            float rim = smoothstep(0.62, 0.95, edge);
            float band = smoothstep(0.34, 0.4, edge) * (1.0 - smoothstep(0.62, 0.68, edge));
            float shine = smoothstep(0.24, 0.1, distance(at, vec2(-0.42, 0.5)));
            vec3 colour = mix(pink.rgb, pink.rgb * 1.15, rim);
            colour = mix(colour, accent.rgb, band);
            colour = mix(colour, vec3(1.0), clamp(lines * 0.95 + shine * 0.7, 0.0, 1.0));
            ALBEDO = colour;
            ALPHA = clamp(0.2 + rim * 0.62 + band * 0.6 + lines * 0.62 + shine * 0.4, 0.0, 0.95);
        }
        """ } };

    private ShaderMaterial WebDisc() => _webDisc ??= new ShaderMaterial { Shader = new Shader { Code = $$"""
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;
        uniform vec4 pink : source_color;
        {{Web}}
        void fragment() {
            vec2 at = UV * 2.0 - 1.0;
            float far = length(at);
            float lines = web(at, 12.0, 3.5, max(fwidth(at.x) + fwidth(at.y), 0.004));
            float rim = smoothstep(0.8, 0.97, far);
            ALBEDO = mix(pink.rgb, vec3(1.0), lines);
            ALPHA = clamp(0.16 + rim * 0.55 + lines * 0.6, 0.0, 0.95) * (1.0 - smoothstep(0.97, 1.0, far));
        }
        """ } };

    private void WebBubble(Node3D marker, float radius, Color accent)
    {
        var glass = WebGlass();
        glass.SetShaderParameter("pink", WebPink);
        var ball = new MeshInstance3D
        {
            Name = "Web", Mesh = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 48, Rings = 24 }, MaterialOverride = glass,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        ball.SetInstanceShaderParameter("accent", accent);
        marker.AddChild(ball);
        foreach (bool left in new[] { false, true })
        {
            var half = Sprite("FX_TRICKSPIDER", Math.Min(3f, radius * 0.42f), Colors.White);
            (half.FlipH, half.Offset, half.RenderPriority) = (left, new Vector2(left ? -32 : 32, 0), 1);
            marker.AddChild(half);
        }
    }

    private void WebHoop(Node3D marker, float radius)
    {
        var disc = WebDisc();
        disc.SetShaderParameter("pink", WebPink);
        marker.AddChild(new MeshInstance3D
        {
            Name = "Web", Mesh = new QuadMesh { Size = Vector2.One * radius * 1.9f }, MaterialOverride = disc, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }
}
