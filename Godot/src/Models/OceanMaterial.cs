using Godot;

namespace SpiderBrowser.Models;

internal sealed partial class PcmReader
{
    // USM.exe 40CB70 binds the animated frame, a per-sky highlight,
    // a city-space shoreline mask and three banks of four RGB colors.
    private ShaderMaterial OceanMaterial(int at, string name)
    {
        int sky = _assets.Materials.SkyIndex;
        string variant = _assets.Materials.Sky.ToString().ToLowerInvariant();
        var sea = new ShaderMaterial
        {
            ResourceName = name,
            Shader = GD.Load<Shader>("res://src/World/Ocean.gdshader"),
            RenderPriority = -100
        };
        sea.SetMeta("water_level", Float(at + 268));
        sea.SetMeta("frames", Name(Int(at + 24)));
        sea.SetShaderParameter("wave_scale", Float(at + 264));
        sea.SetShaderParameter("sky_color", Vec(at + 72 + sky * 16));
        sea.SetShaderParameter("deep_color", Vec(at + 136 + sky * 16));
        sea.SetShaderParameter("glint_color", Vec(at + 200 + sky * 16));
        sea.SetShaderParameter("horizon", _assets.Materials.Horizon);

        void Bind(string slot, Texture2D? image)
        {
            if (image != null) sea.SetShaderParameter(slot, image);
            else GD.PushWarning($"[NYC] Missing ocean texture {slot} for {variant}.");
        }
        Bind("specular_map", _assets.ResolveTexture(_entry, Name(Int(at + 32 + sky * 8))));
        Bind("coast", _assets.ResolveTexture(_entry, Name(Int(at + 64))));
        Bind("water_map", _assets.TryGet($"game://packs/water_{variant}.dat", out var file)
            ? _assets.Texture(file) : null);
        return sea;
    }
}
