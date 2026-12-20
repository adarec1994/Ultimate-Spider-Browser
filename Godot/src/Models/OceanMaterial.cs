using Godot;

namespace SpiderBrowser.Models;

internal sealed partial class PcmReader
{
    private ShaderMaterial OceanMaterial(int at, string name)
    {
        var sea = new ShaderMaterial
        {
            ResourceName = name,
            Shader = GD.Load<Shader>("res://src/World/Ocean.gdshader"),
            RenderPriority = -100
        };
        sea.SetMeta("water_level", Float(at + 268));
        sea.SetMeta("frames", Name(Int(at + 24)));
        sea.SetShaderParameter("coast_map", CityWorld.CoastMap);
        sea.SetShaderParameter("wave_scale", Float(at + 264));
        sea.SetMeta("ocean_offset", at);
        if (_assets.ResolveTexture(_entry, Name(Int(at + 64))) is { } coast)
            sea.SetShaderParameter("coast", coast);
        UpdateOceanSky(sea);
        return sea;
    }

    internal void UpdateOceanSky(ShaderMaterial sea)
    {
        if (!sea.HasMeta("ocean_offset")) return;
        int at = sea.GetMeta("ocean_offset").AsInt32();
        int sky = _assets.Materials.SkyIndex;
        string variant = _assets.Materials.Sky.ToString().ToLowerInvariant();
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
        Bind("water_map", _assets.TryGet($"game://packs/water_{variant}.dat", out var file)
            ? _assets.Texture(file) : null);
    }
}
