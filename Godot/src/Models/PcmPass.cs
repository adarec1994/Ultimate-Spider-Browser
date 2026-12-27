using Godot;
using System;

namespace SpiderBrowser.Models;

internal readonly record struct PcmPass(int Blend, int Reference, float Opacity, Vector2 Scroll,
    int Hole, bool CullBack, float DepthBias);

internal sealed partial class PcmReader
{
    private PcmPass ReadPass(int at, int size, string shader)
    {
        int Field(int offset) => offset + 4 <= size ? Int(at + offset) : 0;
        int blend = 0, reference = 128, scroll = 0, hole = 0;
        bool fade = false;
        float opacity = 1f, depthBias = 0f;
        bool cullBack = false;
        float Bias(int offset, float? fixedUnits = null)
        {
            int value = Field(offset);
            if (value <= 0) return 0f;
            return fixedUnits ?? (value + 1f);
        }

        switch (shader)
        {
            case "smsimple" or "ussimpletrilinear" or "ussimpleprop" or "usmsimplemorphable":
            case "smtranslucent" or "ustranslucenttrilinear":
                scroll = 116;
                cullBack = Field(124) != 2;
                depthBias = Bias(128, shader is "smtranslucent" or "ustranslucenttrilinear" ? 4f : null);
                blend = Field(112);
                fade = true;
                break;
            case "usstreet":
                cullBack = Field(116) == 0;
                depthBias = Bias(124, 1f);
                blend = Field(112);
                fade = true;
                break;
            case "ussimpleinterior" or "usmsimplemorphableinterior" or "ustranslucentinterior":
                scroll = 48;
                cullBack = Field(56) != 2;
                depthBias = Bias(60, shader == "ustranslucentinterior" ? 4f : null);
                blend = Field(44);
                break;
            case "usfloor":
                cullBack = Field(48) == 0;
                depthBias = Bias(56, 1f);
                blend = Field(44);
                break;
            case "smshiny" or "usmshinymorphable":
                cullBack = Field(116) != 2;
                blend = Field(104);
                fade = true;
                break;
            case "usshinyinterior" or "usmshinymorphableinterior":
                cullBack = Field(48) != 2;
                blend = Field(36);
                break;
            case "usbuildingsimple":
                cullBack = Field(124) != 2;
                depthBias = Bias(116);
                blend = Field(112);
                reference = 0;
                break;
            case "usm_building" or "usbuildingglass":
                cullBack = true;
                break;
            case "usperson" or "uspersonsolid" or "uspersonmorphable" or "uspersonmorphable_nickfurye":
                cullBack = true;
                blend = Field(76);
                reference = 0;
                break;
            case "us_frontend":
                blend = Field(40);
                reference = 0;
                break;
            case "us_decal3d":
                hole = Math.Clamp(Field(104) + 1, 1, 3);
                cullBack = fade = true;
                break;
            case "us_grunge" or "us_grunge_morphable":
                fade = true;
                break;
            case "us_outline":
                cullBack = fade = true;
                break;
            case "usoutlineinterior":
                cullBack = true;
                break;
        }

        if (blend is < 0 or > 8) blend = 0;
        if (fade && size >= 92)
        {
            float alpha = Float(at + 40 + _assets.Materials.SkyIndex * 16);
            if (float.IsFinite(alpha)) opacity = Mathf.Clamp(alpha, 0, 1);
            if (opacity != 1 && blend <= 1) blend = 2;
        }
        Vector2 speed = scroll != 0 && scroll + 8 <= size
            ? new Vector2(Float(at + scroll), Float(at + scroll + 4)) : Vector2.Zero;
        return new PcmPass(blend, reference, opacity, speed.IsFinite() ? speed : Vector2.Zero, hole, cullBack, depthBias);
    }
}
