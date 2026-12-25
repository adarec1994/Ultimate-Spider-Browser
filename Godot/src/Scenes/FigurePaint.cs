using Godot;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Scenes;

internal sealed class FigurePaint
{
    private const int Groups = 5, Windows = 16, Number = 20, Angle = 24;
    private static Shader? _fill, _ring;
    private readonly ShaderMaterial[] _paints = new ShaderMaterial[Groups], _rims = new ShaderMaterial[Groups], _rings = new ShaderMaterial[Groups];
    private readonly Vector4[][] _tones = new Vector4[Groups][], _lines = new Vector4[Groups][];
    private int _used;

    public FigurePaint()
    {
        const string head = "shader_type spatial;\nrender_mode unshaded, shadows_disabled, fog_disabled, ";
        const string body = """
            varying flat vec3 tone;
            void vertex() {
                vec4 how = panels[(CAMERA_VISIBLE_LAYERS >> 20u) & 15u];
                float width = line_width(-MODELVIEW_MATRIX[3].z, CAMERA_VISIBLE_LAYERS, PROJECTION_MATRIX);
                tone = how.rgb;
                PLACE
            }
            void fragment() { ALBEDO = OUTPUT_IS_SRGB ? tone : pow(tone, vec3(2.2)); COVER }
            """;
        _fill ??= new Shader
        {
            Code = head + "cull_disabled;\nuniform vec4 panels[16];\nuniform float swell;\n" + PcmShader.LineWidth + body.Replace("COVER", "ALPHA = 1.0;").Replace("PLACE", """
                vec4 at = MODELVIEW_MATRIX * vec4(VERTEX + NORMAL * width * swell, 1.0);
                at.xyz *= 1.0 - (2.5 * width + 0.002) / max(length(at.xyz), 0.1);
                POSITION = how.a > swell ? PROJECTION_MATRIX * at : vec4(2.0, 2.0, 2.0, 1.0);
                """)
        };
        _ring ??= new Shader
        {
            Code = head + "cull_front;\nuniform vec4 panels[16];\n" + PcmShader.LineWidth + body.Replace("COVER", "").Replace("PLACE", """
                vec4 at = MODELVIEW_MATRIX * vec4(VERTEX + NORMAL * width * how.a, 1.0);
                at.xyz *= 1.0 + 0.6 / max(length(at.xyz), 0.1);
                POSITION = how.a > 0.0 ? PROJECTION_MATRIX * at : vec4(2.0, 2.0, 2.0, 1.0);
                """)
        };
        for (int i = 0; i < Groups; ++i)
        {
            (_tones[i], _lines[i]) = (new Vector4[Windows], new Vector4[Windows]);
            _rings[i] = new ShaderMaterial { Shader = _ring };
            _rims[i] = new ShaderMaterial { Shader = _fill, NextPass = _rings[i], RenderPriority = 1 };
            _rims[i].SetShaderParameter("swell", 1.05f);
            _paints[i] = new ShaderMaterial { Shader = _fill, NextPass = _rims[i], RenderPriority = 1 };
        }
    }

    public Material Of(int group) => _paints[group];

    public static bool Wanted(PanelKeys keys) => keys.Has(PanelKeys.Figure) || keys.Has(PanelKeys.Figure + 1);

    public void Begin() => _used = 0;

    public uint Mark(PanelKeys keys, int frame, float width)
    {
        uint mark = (uint)Math.Clamp((int)MathF.Round(128f + 32f * MathF.Log2(MathF.Max(0.001f, MathF.Tan(0.5f * width)))), 1, 255) << Angle;
        if (!Wanted(keys) || _used >= Windows - 1) return mark;
        ++_used;
        for (int group = 0; group < Groups; ++group) (_tones[group][_used], _lines[group][_used]) = (Vector4.Zero, Vector4.Zero);
        for (int part = PanelKeys.Figure; part < PanelKeys.Figure + 2; ++part)
        {
            if (!keys.Has(part)) continue;
            int flags = keys.Whole(frame, part, 7);
            if ((flags & 1) == 0) continue;
            for (int group = 0; group < Groups; ++group)
            {
                if ((flags & 0x40 << group) == 0) continue;
                _tones[group][_used] = (flags & 8) == 0 ? Vector4.Zero : new Vector4(keys.Number(frame, part, 3), keys.Number(frame, part, 4), keys.Number(frame, part, 5), (flags & 2) != 0 ? 1f : 2f);
                _lines[group][_used] = (flags & 4) == 0 ? Vector4.Zero : new Vector4(keys.Number(frame, part, 0), keys.Number(frame, part, 1), keys.Number(frame, part, 2), keys.Number(frame, part, 6));
            }
        }
        return mark | (uint)_used << Number;
    }

    public void End()
    {
        if (_used == 0) return;
        for (int group = 0; group < Groups; ++group)
        {
            var tones = Colors(_tones[group]);
            _paints[group].SetShaderParameter("panels", tones);
            _rims[group].SetShaderParameter("panels", tones);
            _rings[group].SetShaderParameter("panels", Colors(_lines[group]));
        }

        static Color[] Colors(Vector4[] values) => Array.ConvertAll(values, v => new Color(v.X, v.Y, v.Z, v.W));
    }
}
