using Godot;
using SpiderBrowser.Archive;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

internal static class GuestFigure
{
    internal static readonly StringName BonesKey = "bones", PortraitKey = "portrait", MiddleKey = "middle", InkKey = "ink", TintKey = "tint", LitKey = "lit",
        GaugeKey = "gauge", GaugeFlashKey = "gauge_flash", TrimKey = "trim";
    private const string Host = "ULTIMATE_SPIDERMAN";

    internal static ArrayMesh? Load(string path) => ResourceLoader.Exists(path) ? GD.Load<ArrayMesh>(path) : null;
    internal static Texture2D? Art(string path, string name) => path.GetBaseDir().PathJoin(name + ".res") is var file && ResourceLoader.Exists(file) ? GD.Load<Texture2D>(file) : null;
    internal static Texture2D? Portrait(string path) => Load(path) is { } figure ? figure.GetMeta(PortraitKey, default).As<Texture2D>() : null;

    internal static void Dress(GameAssets assets, Skeleton3D live, string path, string name)
    {
        var figure = GD.Load<ArrayMesh>(path) ?? throw new InvalidDataException($"Missing {path}.");
        if (!assets.TryGet($"game://packs/pc/{Host}.PCPACK", out var pack) ||
            pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(Host)) is not { } host)
            throw new InvalidDataException($"Missing {Host} model.");

        Grow(live, figure);
        var skin = new Skin();
        foreach (string bone in figure.GetMeta(BonesKey).AsStringArray())
        {
            int to = live.FindBone(bone);
            if (to < 0) throw new InvalidDataException($"Unmapped {name} bone {bone}.");
            skin.AddBind(to, live.GetBoneGlobalRest(to).AffineInverse());
        }

        var mesh = (ArrayMesh)figure.Duplicate();
        mesh.ResourceName = name;
        var line = PcmShader.InkLine(figure.GetMeta(MiddleKey).AsVector3());
        for (int i = 0; i < mesh.GetSurfaceCount(); ++i)
            mesh.SurfaceSetMaterial(i, Paint(assets, host, name, (BaseMaterial3D)mesh.SurfaceGetMaterial(i), line));

        var geometry = live.GetNode<MeshInstance3D>("Geometry");
        geometry.Mesh = mesh;
        geometry.Skin = skin;
    }

    private static void Grow(Skeleton3D live, ArrayMesh figure)
    {
        if (!figure.HasMeta("extra_names")) return;
        string[] names = figure.GetMeta("extra_names").AsStringArray(), parents = figure.GetMeta("extra_parents").AsStringArray();
        var rests = figure.GetMeta("extra_rests").AsGodotArray();
        for (int i = 0; i < names.Length; ++i)
        {
            if (live.FindBone(names[i]) >= 0) continue;
            int bone = live.AddBone(names[i]);
            live.SetBoneParent(bone, live.FindBone(parents[i]));
            live.SetBoneRest(bone, rests[i].AsTransform3D());
            live.ResetBonePose(bone);
        }
    }

    internal static ArrayMesh? Prop(GameAssets assets, string path, string name)
    {
        if (Load(path) is not { } made || !assets.TryGet($"game://packs/pc/{Host}.PCPACK", out var pack) || pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(Host)) is not { } host) return null;
        var mesh = (ArrayMesh)made.Duplicate();
        var line = PcmShader.InkLine(made.GetMeta(MiddleKey).AsVector3());
        for (int i = 0; i < mesh.GetSurfaceCount(); ++i) mesh.SurfaceSetMaterial(i, Paint(assets, host, name, (BaseMaterial3D)made.SurfaceGetMaterial(i), line));
        return mesh;
    }

    private static ShaderMaterial Paint(GameAssets assets, GameEntry host, string name, BaseMaterial3D cloth, ShaderMaterial line)
    {
        var tint = cloth.GetMeta(TintKey).AsVector3();
        var person = new PersonMaterial(assets.ResolveTexture(host, cloth.GetMeta(InkKey).AsString()), new Vector4(tint.X, tint.Y, tint.Z, 1f), cloth.GetMeta(LitKey).AsBool());
        var paint = assets.Materials.Create(name, cloth.ResourceName, "usperson", cloth.AlbedoTexture, person);
        paint.NextPass = line;
        return paint;
    }
}
