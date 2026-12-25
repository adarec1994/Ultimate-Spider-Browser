using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;

namespace SpiderBrowser.Player;

internal static class VenomData
{
    internal static void Configure(SpiderMan body, GameAssets assets, GameEntry model, SoundTable sounds)
    {
        var effects = body.GetNode("Web");
        foreach (var name in new[] { "FX_DECAL_LAND", "FX_VENOMCLAW" })
        {
            if (assets.Find(model, 21, GameAssets.Hash(name)) is not { } entry) continue;
            var node = assets.Build(entry, out _, out _, animate: false);
            if (node is MeshInstance3D { Mesh: ArrayMesh mesh } decal)
            {
                for (int i = mesh.GetSurfaceCount() - 1; i >= 0; --i)
                {
                    if (mesh.SurfaceGetName(i) is "bounding_box" or "1cap")
                    {
                        mesh.SurfaceRemove(i);
                        continue;
                    }
                    if (mesh.SurfaceGetMaterial(i) is ShaderMaterial source)
                    {
                        var diffuse = source.GetShaderParameter("diffuse").As<Texture2D>();
                        var pass = new PcmPass(2, 0, 1, Vector2.Zero, false, false, 0);
                        mesh.SurfaceSetMaterial(i, assets.Materials.Create(name, mesh.SurfaceGetName(i),
                            "us_decal3d", diffuse, null, pass: pass));
                    }
                }
                decal.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            node.Name = name;
            node.Visible = false;
            effects.AddChild(node);
        }
        foreach (var (effect, group) in new[] { ("FX_VNM_WALLCRAWLDEBRIS", "walldebri"), ("FX_VNM_JUMPIMPACT", "landing") })
            if (assets.Find(model, 4, GameAssets.Hash(effect)) is { } entry)
            {
                byte[] data = entry.ReadBytes(1 << 20);
                sounds.Read(data);
                VenomParticles.Attach(effects, assets, model, data, group == "walldebri");
            }
    }
}
