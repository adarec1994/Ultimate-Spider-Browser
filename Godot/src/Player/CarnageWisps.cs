using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed partial class CarnageWisps : MeshInstance3D
{
    private const float Rate = 30f, Wide = 0.25f, Root = 0.125f, Tip = 1.125f, Tiles = 0.96f, Round = 30f;
    private static readonly StringName Clock = "clock";
    private static readonly (string Bone, Vector3 Toward, float Size, bool Back)[] Sprouts =
    [
        ("r_calf", new(0.75f, 2f, -1.4f), 0.5f, false), ("l_calf", new(-2f, 1f, -1.4f), 0.5f, true), ("r_calf", new(0.75f, 1.5f, -1.4f), 0.25f, true), ("l_calf", new(-3f, 1.5f, -1.4f), 0.25f, false),
        ("r_hand", new(0.75f, 2.5f, -1.4f), 0.3f, false), ("l_hand", new(-2f, 1.5f, -1.4f), 0.4f, true), ("r_clavicle", new(0.6f, 1.5f, -0.5f), 0.6f, false), ("l_clavicle", new(-0.75f, 2f, -0.5f), 0.75f, true),
        ("spine2", new(0.5f, 1.8f, -1f), 0.5f, false), ("spine2", new(-0.75f, 2f, -1f), 0.4f, true), ("spine1", new(0.4f, 1.5f, -0.6f), 0.4f, false), ("spine1", new(-0.75f, 2f, -0.4f), 0.35f, true),
        ("spine", new(0.3f, 1.5f, -0.2f), 0.3f, false), ("spine", new(-0.75f, 2f, -0.4f), 0.3f, true), ("r_upperarm", new(0.6f, 1.5f, -0.3f), 0.5f, false), ("l_upperarm", new(-0.75f, 2f, -0.5f), 0.4f, true),
        ("r_upperarm", new(0.6f, 1.5f, 0f), 0.3f, true), ("l_upperarm", new(-0.75f, 2f, 0f), 0.2f, false), ("head", new(0f, 1.5f, 0f), 0.4f, false), ("head", new(-0.5f, 2f, 0f), 0.3f, true)
    ];

    private const string Source = """
        shader_type spatial;
        render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
        uniform sampler2D film : hint_default_black, repeat_disable, filter_linear;
        uniform float pictures = 15.0;
        instance uniform float clock = 0.0;
        varying vec2 at;
        void vertex() {
            vec3 eye = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
            VERTEX += normalize(cross(NORMAL, VERTEX - eye)) * UV2.x * (UV.x - 0.5);
            float shown = floor(mod(clock + abs(UV2.y), 2.0 * pictures) * 0.5);
            if (UV2.y < 0.0) shown = pictures - 1.0 - shown;
            at = vec2((shown + clamp(UV.x, 0.016, 0.984)) / pictures, UV.y);
        }
        void fragment() {
            vec4 seen = texture(film, at);
            ALBEDO = OUTPUT_IS_SRGB ? seen.rgb : pow(seen.rgb, vec3(2.2));
            ALPHA = seen.a;
        }
        """;

    private static Shader? s_shader;
    private float _clock;

    internal static void Grow(Skeleton3D rig, GameAssets assets, GameEntry model, Func<int, Transform3D> stance)
    {
        if (assets.Film(model, "fx_carn_tentacles") is not { } film || Sheet(film) is not { } sheet) return;
        var binds = new Dictionary<int, int>();
        var skin = new Skin();
        var (spots, ways, places, looks, bones, weights, faces) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<Vector2>(), new List<int>(), new List<float>(), new List<int>());
        foreach (var (name, toward, size, back) in Sprouts)
        {
            int bone = rig.FindBone(name);
            if (bone < 0) continue;
            var pose = stance(bone);
            if (!binds.TryGetValue(bone, out int bind))
            {
                binds[bone] = bind = binds.Count;
                skin.AddBind(bone, pose.AffineInverse());
            }
            var way = (GameSpace.ToGodot(toward) - pose.Origin).Normalized();
            float phase = 1f + GD.RandRange(0, (int)Round - 1);
            int first = spots.Count;
            foreach (var (along, place) in new[] { (Tip, 0.992f), (Root, 1f - Tiles) })
                for (int side = 0; side < 2; ++side)
                {
                    spots.Add(pose.Origin + way * (along * size));
                    ways.Add(way);
                    places.Add(new Vector2(side, place));
                    looks.Add(new Vector2(size * Wide, back ? -phase : phase));
                    bones.AddRange([bind, 0, 0, 0]);
                    weights.AddRange([1f, 0f, 0f, 0f]);
                }
            faces.AddRange([first, first + 1, first + 2, first + 1, first + 3, first + 2]);
        }
        if (faces.Count == 0) return;
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = spots.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = ways.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = places.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = looks.ToArray();
        arrays[(int)Mesh.ArrayType.Bones] = bones.ToArray();
        arrays[(int)Mesh.ArrayType.Weights] = weights.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = faces.ToArray();
        var mesh = new ArrayMesh { ResourceName = "Wisps" };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        var look = new ShaderMaterial { Shader = s_shader ??= new Shader { Code = Source } };
        look.SetShaderParameter("film", sheet);
        rig.AddChild(new CarnageWisps
        {
            Name = "Wisps", Mesh = mesh, MaterialOverride = look, Skin = skin, Skeleton = new NodePath(".."), CastShadow = ShadowCastingSetting.Off, CustomAabb = new Aabb(-3f, -3f, -3f, 6f, 6f, 6f)
        });
    }

    private static ImageTexture? Sheet(Texture2D?[] film)
    {
        var pictures = film.OfType<Texture2D>().Distinct().ToArray();
        if (pictures.Length == 0) return null;
        int wide = pictures[0].GetWidth(), high = pictures[0].GetHeight();
        var sheet = Image.CreateEmpty(wide * pictures.Length, high, false, Image.Format.Rgba8);
        for (int i = 0; i < pictures.Length; ++i)
        {
            using var picture = pictures[i].GetImage();
            if (picture == null || picture.IsEmpty()) return null;
            if (picture.IsCompressed()) picture.Decompress();
            picture.Convert(Image.Format.Rgba8);
            sheet.BlitRect(picture, new Rect2I(0, 0, wide, high), new Vector2I(wide * i, 0));
        }
        return ImageTexture.CreateFromImage(sheet);
    }

    public override void _Process(double delta)
    {
        _clock = (_clock + (float)delta * Rate) % Round;
        SetInstanceShaderParameter(Clock, _clock);
    }
}
