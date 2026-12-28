using Godot;

namespace SpiderBrowser.Models;

internal static class SurfaceMaps
{
    internal const string Single = "float(0)";

    internal const string Unlit = "ambient_light_disabled, ";
    internal static bool TakesOcclusion => RenderingServer.GetCurrentRenderingMethod() == "forward_plus";
    internal static string Fragment => (TakesOcclusion ? Dark : "") + Relief;
    private const string Dark = "IRRADIANCE = vec4(0.0, 0.0, 0.0, 1.0);\nRADIANCE = vec4(0.0, 0.0, 0.0, 1.0);\n";

    internal const string Uniforms = """
        global uniform bool usm_pbr;
        global uniform float usm_highlight;
        varying vec2 surface;
        varying vec3 surface_flat;

        float brightness(vec3 color) { return dot(color, vec3(0.299, 0.587, 0.114)); }
        """ + "\n" + Slope;

    internal const string Slope = """
        vec2 slope_at(vec2 uv, float slice) {
            vec2 pixel = 1.0 / vec2(textureSize(diffuse, 0));
            vec2 dx = vec2(pixel.x, 0.0), dy = vec2(0.0, pixel.y);
            return vec2(brightness(texture(diffuse, uv + dx).rgb) - brightness(texture(diffuse, uv - dx).rgb),
                        brightness(texture(diffuse, uv + dy).rgb) - brightness(texture(diffuse, uv - dy).rgb));
        }
        """;

    private static readonly string ApplyNormal = RenderingServer.GetCurrentRenderingDriverName() == "vulkan"
        ? """
            vec3 mapped = NORMAL * sqrt(most) - near * (tangent * slope.x + bitangent * slope.y);
            float length_squared = dot(mapped, mapped);
            if (length_squared > 0.0 && !isinf(length_squared)) NORMAL = mapped * inversesqrt(length_squared);
            """
        : "NORMAL = normalize(NORMAL - near * inversesqrt(most) * (tangent * slope.x + bitangent * slope.y));";

    private static readonly string Relief = $$"""
            surface = vec2(1.0, 0.0);
            surface_flat = NORMAL;
            if (usm_pbr && has_texture && !glow && distant_slot < 0) {
                float near = 1.0 - smoothstep(35.0, 110.0, length(VERTEX));
                if (near > 0.0) {
                    vec3 along = dFdx(VERTEX), up = dFdy(VERTEX), side_a = cross(up, NORMAL), side_b = cross(NORMAL, along);
                    vec2 uv_a = dFdx(UV), uv_b = dFdy(UV);
                    vec3 tangent = side_a * uv_a.x + side_b * uv_b.x, bitangent = side_a * uv_a.y + side_b * uv_b.y;
                    vec2 moves = max(abs(uv_a), abs(uv_b));
                    float most = max(dot(tangent, tangent), dot(bitangent, bitangent));
                    float light = brightness(texel.rgb);
                    vec2 slope = slope_at(UV, SURFACE_SLICE) * 3.0 * (1.0 - glass);
                    surface = vec2(mix(mix(0.85, 0.45, light), 0.12, glass), near);
                    if (max(moves.x, moves.y) > 0.000001 && most > 0.0) {
                        {{ApplyNormal}}
                    }
                }
            }
        """;

    internal const string Light = """
            if (surface.y > 0.0) {
                float relief = incidence - dot(normalize(surface_flat), LIGHT);
                DIFFUSE_LIGHT += shade * relief * 0.9 * mix(0.35, 1.0, ATTENUATION) * surface.y * LIGHT_COLOR / PI;
            }
            if (surface.y > 0.0 && incidence > 0.0) {
                vec3 middle = normalize(LIGHT + VIEW);
                float rough = max(surface.x * surface.x, 0.01), facing = max(dot(NORMAL, middle), 0.0), seen = max(dot(NORMAL, VIEW), 0.05);
                float spread = facing * facing * (rough * rough - 1.0) + 1.0;
                float shine = rough * rough / (PI * spread * spread) / (4.0 * mix(incidence * seen, incidence + seen, 0.5) + 0.05);
                float mirror = 0.04 + 0.96 * pow(1.0 - max(dot(LIGHT, middle), 0.0), 5.0);
                SPECULAR_LIGHT += min(shine, 12.0) * mirror * incidence * ATTENUATION * LIGHT_COLOR * surface.y;
            }
        """;
}
