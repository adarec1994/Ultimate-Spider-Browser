using Godot;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const string Fortress = "res://places/triskelion.res";
    private Node3D? _beams;

    private void AddTriskelion(Node3D root, GameAssets assets)
    {
        _beams = null;
        if (GD.Load<ArrayMesh>(Fortress) is not { } source) return;
        var looks = source.GetMeta("looks").AsGodotArray();
        WorldBatch Fresh()
        {
            var made = new WorldBatch((int)Detail);
            made.Begin(0, Vector3.Zero, 0f, Vector2.Zero, assets.Materials, Transform3D.Identity);
            return made;
        }
        var (stone, light) = (Fresh(), Fresh());
        var walls = new List<Vector3>();
        for (int i = 0; i < source.GetSurfaceCount(); ++i)
        {
            var look = looks[i].AsGodotDictionary();
            string name = look["name"].AsString();
            int blend = look["blend"].AsInt32();
            using var arrays = source.SurfaceGetArrays(i);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            var colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            var corners = new List<int>(arrays[(int)Mesh.ArrayType.Index].AsInt32Array());
            var material = assets.Materials.Describe("triskelion", name, blend == 0 ? "smsimple" : "smtranslucent", null, null, true,
                new PcmPass(blend, 0, 1f, Vector2.Zero, 0, false, 0f), false);
            (material.Tints, material.Room) = (look["tints"].AsVector3Array(), blend == 0 ? 0 : 16);
            material.Material?.SetShaderParameter("room", (float)material.Room);
            material.Material?.SetShaderParameter("lod_color", material.Tints[assets.Materials.SkyIndex]);
            if (blend == 0) foreach (int corner in corners) walls.Add(points[corner]);
            (blend == 0 ? stone : light).Append(material, points, normals, uv, colors, corners);
        }
        var fortress = new Node3D { Name = "Triskelion" };
        _beams = new Node3D { Name = "Searchlights", Visible = false };
        root.AddChild(fortress);
        fortress.AddChild(_beams);
        foreach (var (home, batch) in new[] { (fortress, stone), (_beams, light) })
            foreach (var mesh in batch.Finish("Triskelion"))
            {
                Count(mesh);
                home.AddChild(new MeshInstance3D
                {
                    Name = "Triskelion", Mesh = mesh, IgnoreOcclusionCulling = true,
                    CastShadow = home == _beams ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On
                }, true);
            }
        if (_physics != null)
        {
            var body = new StaticBody3D { Name = "Triskelion", CollisionLayer = BoxWorld.Solid | BoxWorld.Camera };
            body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = [.. walls], BackfaceCollision = true } });
            _physics.AddChild(body);
        }
    }

    private void ShowBeams()
    {
        if (IsInstanceValid(_beams)) _beams!.Visible = Sky is SkyType.Night or SkyType.Rainy;
    }
}
