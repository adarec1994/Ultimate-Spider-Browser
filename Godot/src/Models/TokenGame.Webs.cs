using Godot;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Models;

public partial class TokenGame
{
    private ShaderMaterial? _webGlass, _webDisc;

    private WebLook? Look => _hero.City?.Role.Kit?.Bubble;
    private Color OwnTint(Course race, GateKind kind) => race.Storm ? Look?.Flare ?? Colors.Red : GateColor(kind);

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
        float dice(vec2 cell) { return fract(sin(dot(cell, vec2(127.1, 311.7))) * 43758.5453); }
        float zap(vec2 at) {
            float beat = floor(TIME * 14.0), far = length(at), lit = 0.0;
            for (int i = 0; i < 3; i++) {
                float seed = mod(float(i) * 17.0 + beat, 97.0);
                float turn = fract(atan(at.y, at.x) / TAU + 0.5 + dice(vec2(seed, 1.0)));
                float part = turn * 24.0, cell = floor(part);
                float bend = mix(dice(vec2(cell, seed)), dice(vec2(cell + 1.0, seed)), fract(part));
                float gap = abs(far - 0.5 - 0.36 * bend);
                lit = max(lit, smoothstep(0.045, 0.015, gap) * step(turn, 0.3));
            }
            return lit;
        }
        """;

    private ShaderMaterial WebGlass() => _webGlass ??= new ShaderMaterial { Shader = new Shader { Code = $$"""
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_back;
        uniform vec4 glass : source_color;
        uniform vec4 rimmed : source_color;
        uniform vec4 thread : source_color;
        uniform float bolts = 0.0;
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
            vec3 colour = mix(glass.rgb, rimmed.rgb * 1.15, rim);
            colour = mix(colour, accent.rgb, band);
            colour = mix(mix(colour, thread.rgb, lines * 0.95), vec3(1.0), shine * 0.7);
            float crackle = bolts * zap(at);
            colour = mix(colour, vec3(1.0, 0.72, 0.02), crackle);
            ALBEDO = colour;
            ALPHA = clamp(0.2 + bolts * 0.22 + rim * 0.62 + band * 0.6 + lines * 0.62 + shine * 0.4 + crackle, 0.0, 0.95);
        }
        """ } };

    private ShaderMaterial WebDisc() => _webDisc ??= new ShaderMaterial { Shader = new Shader { Code = $$"""
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;
        uniform vec4 glass : source_color;
        uniform vec4 rimmed : source_color;
        uniform vec4 thread : source_color;
        uniform float bolts = 0.0;
        {{Web}}
        void fragment() {
            vec2 at = UV * 2.0 - 1.0;
            float far = length(at);
            float lines = web(at, 12.0, 3.5, max(fwidth(at.x) + fwidth(at.y), 0.004));
            float rim = smoothstep(0.8, 0.97, far);
            float crackle = bolts * zap(at);
            ALBEDO = mix(mix(mix(glass.rgb, rimmed.rgb, rim), thread.rgb, lines), vec3(1.0, 0.72, 0.02), crackle);
            ALPHA = clamp(0.16 + bolts * 0.2 + rim * 0.55 + lines * 0.6 + crackle, 0.0, 0.95) * (1.0 - smoothstep(0.97, 1.0, far));
        }
        """ } };

    private ShaderMaterial Coloured(ShaderMaterial skin)
    {
        var look = Look!;
        skin.SetShaderParameter("glass", new Color(look.Glass));
        skin.SetShaderParameter("rimmed", new Color(look.Rim));
        skin.SetShaderParameter("thread", new Color(look.Thread));
        skin.SetShaderParameter("bolts", look.Bolts);
        return skin;
    }

    private void WebBubble(Node3D marker, float radius, Color accent)
    {
        var glass = Coloured(WebGlass());
        var ball = new MeshInstance3D
        {
            Name = "Web", Mesh = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 48, Rings = 24 }, MaterialOverride = glass,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        ball.SetInstanceShaderParameter("accent", accent);
        marker.AddChild(ball);
        foreach (bool left in new[] { false, true })
        {
            var half = Sprite("FX_TRICKSPIDER", Math.Min(3f, radius * 0.42f), new Color(Look!.Emblem));
            (half.FlipH, half.Offset, half.RenderPriority) = (left, new Vector2(left ? -32 : 32, 0), 1);
            marker.AddChild(half);
        }
    }

    private void WebHoop(Node3D marker, float radius)
    {
        var disc = Coloured(WebDisc());
        marker.AddChild(new MeshInstance3D
        {
            Name = "Web", Mesh = new QuadMesh { Size = Vector2.One * radius * 1.9f }, MaterialOverride = disc, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }
}
