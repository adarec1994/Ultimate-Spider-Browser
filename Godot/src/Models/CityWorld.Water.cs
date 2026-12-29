using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const float Surface = -3f, Bed = -80f, Shallow = 2f;
    private WorldIndex.Zone[] _dry = [], _slips = [];
    private (Transform3D Pose, WorldIndex.Look? Look)[] _exits = [];

    private void KnowWater(WorldIndex world, GameAssets assets)
    {
        const string Exit = "WATER_EXIT_MARKER", Dry = "_EXCLUDE_", Slip = "_FAKE_WATER_";
        var names = assets.Mount.HashNames;
        _dry = [.. world.Zones.Where(z => z.Name.Contains(Dry, StringComparison.OrdinalIgnoreCase))];
        _slips = [.. world.Zones.Where(z => z.Told && z.Name.Contains(Slip, StringComparison.OrdinalIgnoreCase))];
        _exits = [.. world.Marks.Where(m => names.GetValueOrDefault(m.Name, "").EndsWith(Exit, StringComparison.OrdinalIgnoreCase)).Select(m => (m.Pose, m.Look))];
    }

    private static Shader? _soil;
    private ShaderMaterial? _ground;
    private const string Soil = """
        shader_type spatial;
        render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

        uniform sampler2D coast : hint_default_black, repeat_disable, filter_linear;
        uniform vec4 coast_map;
        uniform float clear_air;
        global uniform vec3 usm_horizon;
        global uniform float usm_painted;
        global uniform vec4 usm_mist;
        global uniform vec3 usm_gloom;
        global uniform int usm_sky;
        global uniform vec3 usm_turn_far;
        varying vec3 world;
        const vec3 tones[4] = {vec3(0.306, 0.302, 0.306), vec3(0.071, 0.063, 0.086), vec3(0.129, 0.098, 0.192), vec3(0.278, 0.180, 0.098)};

        void vertex() {
            world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            vec4 clip = PROJECTION_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX, 1.0));
            clip.z = mix(CLIP_SPACE_FAR, 1.0, 0.000002) * clip.w;
            POSITION = clip;
        }

        void fragment() {
            if (CAMERA_POSITION_WORLD.y < world.y) discard;
            vec2 at = (vec2(world.x, -world.z) - coast_map.xy) / coast_map.zw;
            ivec2 cells = textureSize(coast, 0);
            float wet = usm_painted > 0.5 ? texelFetch(coast, clamp(ivec2(at * vec2(cells)), ivec2(0), cells - 1), 0).a : textureLod(coast, at, 0.0).a;
            if (wet > 0.0) discard;
            vec3 tone = usm_painted > 0.5 ? tones[usm_sky] : mix(tones[0] * usm_turn_far, usm_horizon, smoothstep(90.0, 2400.0, distance(CAMERA_POSITION_WORLD, world)) * (1.0 - clear_air));
            tone = mix(tone * usm_gloom, usm_mist.rgb, (1.0 - exp(-usm_mist.a * max(distance(CAMERA_POSITION_WORLD, world) - 8.0, 0.0))) * (1.0 - clear_air));
            ALBEDO = OUTPUT_IS_SRGB ? tone : pow(tone, vec3(2.2));
        }
        """;

    private void LayGround(Node3D sea)
    {
        if (_sea?.GetShaderParameter("coast").AsGodotObject() is not Texture2D coast) return;
        var soil = _ground = new ShaderMaterial { ResourceName = "Ground", Shader = _soil ??= new Shader { Code = Soil }, RenderPriority = -110 };
        soil.SetShaderParameter("coast", coast);
        soil.SetShaderParameter("coast_map", CoastMap);
        sea.AddChild(new MeshInstance3D
        {
            Name = "Ground", Mesh = new PlaneMesh { Size = new Vector2(CoastMap.Z, CoastMap.W).Abs(), SubdivideWidth = 15, SubdivideDepth = 15 },
            Position = new Vector3(CoastMap.X + 0.5f * CoastMap.Z, -0.5f - WaterLevel, -CoastMap.Y - 0.5f * CoastMap.W),
            MaterialOverride = soil, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, IgnoreOcclusionCulling = true
        });
    }

    internal void Splash(Vector3 at)
    {
        const string Sound = "sm_oceansplash";
        at.Y = Surface;
        if (_runtime is not { } assets || !assets.TryGet($"game://packs/pc/{WorldIndex.Arena}.PCPACK", out var pack)) return;
        uint hash = GameAssets.Hash("fx_charactersplash");
        if (GameEffect.Create(assets, pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == hash), quiet: true) is { } effect)
        {
            AddChild(effect);
            (effect.GlobalPosition, effect.Tint) = (at, Waterfront.Water(Sky));
        }
        var banks = SpiderBrowser.Story.SoundBanks.Of(assets);
        if (banks.Open(Sound)?.Loading.Result is not { } wave) return;
        var speaker = new SpiderBrowser.Story.Speaker { Once = true };
        AddChild(speaker);
        speaker.GlobalPosition = at;
        speaker.Play(wave, banks.About(Sound));
    }

    private void ForgetWater() => (_dry, _slips, _exits) = ([], [], []);

    private bool Within(WorldIndex.Zone[] zones, Vector3 at)
    {
        at = GameSpace.ToGodot(at);
        foreach (var zone in zones) if (zone.Holds(at) && Now(zone.Look)) return true;
        return false;
    }

    internal static bool IsDeep(Vector3 at) => at.Y is <= Surface and >= Bed;
    public bool IsWater(Vector3 at) => at.Y <= Surface && Loaded && !Encloses(at) && !Within(_dry, at);
    internal bool IsSlip(Vector3 at) => at.Y is <= Shallow and >= Surface && Loaded && Within(_slips, at);

    internal Transform3D? WayOut(Vector3 at)
    {
        Transform3D? nearest = null;
        foreach (var (pose, look) in _exits)
            if (Now(look) && (nearest is not { } best || pose.Origin.DistanceSquaredTo(at) < best.Origin.DistanceSquaredTo(at))) nearest = pose;
        return nearest;
    }
}
