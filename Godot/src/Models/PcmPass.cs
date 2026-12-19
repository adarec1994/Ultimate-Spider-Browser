using Godot;

namespace SpiderBrowser.Models;

// USM.exe 774A90 selects a render state for each material, independently
// of the storage format of its DDS. Reference is an 8-bit strict alpha test.
internal readonly record struct PcmPass(int Blend, int Reference, float Opacity, Vector2 Scroll, bool StencilOnly);

internal sealed partial class PcmReader
{
    private PcmPass ReadPass(int at, int size, string shader)
    {
        int Field(int offset) => offset + 4 <= size ? Int(at + offset) : 0;
        int blend = 0, reference = 128, scroll = 0;
        bool fade = false, stencil = false;
        float opacity = 1f;

        switch (shader)
        {
            // 4169E0 / 418870 pass an outdoor material to 418C70.
            case "smsimple" or "ussimpletrilinear" or "ussimpleprop" or "usmsimplemorphable":
            case "smtranslucent" or "ustranslucenttrilinear":
                scroll = 116;
                goto case "usstreet";
            case "usstreet":
                blend = Field(112);
                fade = true;
                break;
            // 417300 / 419390 use the shorter interior layout (419790).
            case "ussimpleinterior" or "usmsimplemorphableinterior" or "ustranslucentinterior":
                scroll = 48;
                goto case "usfloor";
            case "usfloor":
                blend = Field(44);
                break;
            case "smshiny": // 419F20
                blend = Field(104);
                fade = true;
                break;
            case "usshinyinterior": // 41A550
                blend = Field(36);
                break;
            case "usbuildingsimple": // 407B30
                blend = Field(112);
                reference = 0;
                break;
            case "usm_building" or "usbuildingglass":
                // 416060 / 416690 use texture alpha to select window color.
                // Both explicitly select an opaque render state.
                break;
            case "usperson" or "uspersonsolid" or "uspersonmorphable" or "uspersonmorphable_nickfurye":
                blend = Field(76); // 41C4C0 / 41D180 / 41E4B0
                reference = 0;
                break;
            case "us_frontend": // 415EE0 passes material - 4 to 406E50
                blend = Field(40);
                reference = 0;
                break;
            case "us_decal3d":
                // 407260 uses 0 and 1 for stencil geometry, 2 for color.
                stencil = Field(104) != 2;
                fade = true;
                break;
            case "us_grunge" or "us_grunge_morphable" or "us_outline":
                fade = true;
                break;
        }

        if (blend is < 0 or > 8) blend = 0;
        if (fade && size >= 92)
        {
            // 413850 selects an RGBA multiplier. 418C70 and 419F20
            // promote opaque/cutout to source-alpha blending when faded.
            float alpha = Float(at + 40 + _assets.Materials.SkyIndex * 16);
            if (float.IsFinite(alpha)) opacity = Mathf.Clamp(alpha, 0, 1);
            if (opacity != 1 && blend <= 1) blend = 2;
        }
        Vector2 speed = scroll != 0 && scroll + 8 <= size
            ? new Vector2(Float(at + scroll), Float(at + scroll + 4)) : Vector2.Zero;
        return new PcmPass(blend, reference, opacity, speed.IsFinite() ? speed : Vector2.Zero, stencil);
    }
}
