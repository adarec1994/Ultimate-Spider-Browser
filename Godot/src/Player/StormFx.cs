using Godot;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

public sealed partial class StormFx : Node3D
{
    private const string Home = "res://characters/electro/effects.res";
    private const int Stride = 17, Packed = 20;
    private const float Rate = 30f;
    private enum Turned { World, Camera, Pole }

    private sealed record Layer(Mesh Mesh, ShaderMaterial Paint, Turned Face, int[] Starts, int[] Counts, bool[] Keeps, int[] Firsts, float[] Rows, float[] Rects, int Most);
    private sealed record Play(int Frames, bool Loops, Layer[] Layers);

    private static readonly Dictionary<(string, string), Play?> s_known = [];
    private static readonly Dictionary<(string, string, int, bool), ShaderMaterial> s_paints = [];
    private static readonly Shader?[] s_shaders = new Shader?[3];
    private static readonly Dictionary<string, Resource> s_stores = [];

    private readonly Play _play;
    private readonly (MultiMeshInstance3D View, float[] Words)[] _views;
    private float _age, _fade = -1f;

    internal Func<Transform3D>? Follows { get; set; }
    internal float Left { get; set; } = float.PositiveInfinity;
    internal float Size { get; set; } = 1f;
    internal Vector3 Stretch { get; set; } = Vector3.One;
    internal float Strong { get; set; } = 1f;

    private StormFx(Play play)
    {
        _play = play;
        _views = new (MultiMeshInstance3D, float[])[play.Layers.Length];
    }

    public static bool Ready => ResourceLoader.Exists(Home);

    internal static StormFx? Make(string name, string home = Home) => Known(name, home) is { } play ? new StormFx(play) { Name = "Storm_" + name } : null;

    private static Play? Known(string name, string home)
    {
        if (s_known.TryGetValue((name, home), out var play)) return play;
        if (!ResourceLoader.Exists(home)) return null;
        if (!s_stores.TryGetValue(home, out var store)) s_stores[home] = store = GD.Load<Resource>(home);
        var plan = store.GetMeta("plan").AsGodotDictionary();
        return s_known[(name, home)] = plan.TryGetValue(name, out var found) ? Read(found.AsGodotDictionary(), home, store) : null;
    }

    private static Play Read(Map plan, string home, Resource store)
    {
        var data = store.GetMeta("data").AsByteArray();
        var meshes = store.GetMeta("meshes").AsGodotDictionary();
        var layers = new List<Layer>();
        foreach (var item in plan["groups"].AsGodotArray())
        {
            var group = item.AsGodotDictionary();
            int[] starts = group["start"].AsInt32Array(), counts = group["count"].AsInt32Array(), firsts = new int[counts.Length];
            int total = 0;
            for (int i = 0; i < counts.Length; ++i) (firsts[i], total) = (total, total + counts[i]);
            var halves = MemoryMarshal.Cast<byte, Half>(data.AsSpan(group["at"].AsInt32() * 2, total * Stride * 2));
            var rows = new float[halves.Length];
            for (int i = 0; i < rows.Length; ++i) rows[i] = (float)halves[i];
            layers.Add(new(meshes[group["mesh"]].As<Mesh>(), Paint(home, store, group["tex"].AsString(), group["blend"].AsInt32(), group["mix"].AsInt32() != 0), (Turned)group["face"].AsInt32(),
                starts, counts, Array.ConvertAll(group["keep"].AsInt32Array(), k => k != 0), firsts, rows, group["rects"].AsFloat32Array(), counts.Length));
        }
        return new(plan["frames"].AsInt32(), plan["loop"].AsBool(), [.. layers]);
    }

    private static ShaderMaterial Paint(string home, Resource store, string picture, int blend, bool mixes)
    {
        if (s_paints.TryGetValue((home, picture, blend, mixes), out var paint)) return paint;
        paint = new ShaderMaterial { Shader = s_shaders[blend] ??= Draws(blend) };
        paint.SetShaderParameter("picture", store.GetMeta("textures").AsGodotDictionary()[picture]);
        paint.SetShaderParameter("mixes", mixes);
        return s_paints[(home, picture, blend, mixes)] = paint;
    }

    private static Shader Draws(int blend) => new()
    {
        Code = "shader_type spatial;\nrender_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, " + blend switch { 1 => "blend_mix", 2 => "blend_sub", _ => "blend_add" } + """
;
uniform sampler2D picture : source_color, filter_linear_mipmap, repeat_enable;
uniform bool mixes;
void vertex() { UV = INSTANCE_CUSTOM.xy + UV * INSTANCE_CUSTOM.zw; }
void fragment() {
	vec4 ink = texture(picture, UV);
	vec3 dye = pow(max(COLOR.rgb, vec3(0.0)), vec3(2.2));
	float deep = clamp(ink.a * COLOR.a, 0.0, 1.0);
	float flat_deep = floor(deep * 4.0 + 0.5) / 4.0;
	ALBEDO = mixes ? ink.rgb + dye * (1.0 - ink.rgb) : ink.rgb * dye;
	ALPHA = mix(deep, flat_deep, 0.8);
}
"""
    };

    public override void _Ready()
    {
        for (int i = 0; i < _views.Length; ++i)
        {
            var layer = _play.Layers[i];
            var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = layer.Mesh, InstanceCount = layer.Most, VisibleInstanceCount = 0 };
            var view = new MultiMeshInstance3D { Multimesh = many, MaterialOverride = layer.Paint, TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(Vector3.One * -8000f, Vector3.One * 16000f), PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
            AddChild(view);
            view.GlobalTransform = Transform3D.Identity;
            _views[i] = (view, new float[layer.Most * Packed]);
        }
    }

    internal void Fades(float time = 0.15f)
    {
        if (_fade < 0f) _fade = Left = time;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if ((Left -= dt) <= 0f || !_play.Loops && _age * Rate >= _play.Frames)
        {
            QueueFree();
            return;
        }
        if (Follows?.Invoke() is { } place) GlobalTransform = place;
        if (GetViewport()?.GetCamera3D() is { } eye) Lays((int)(_age * Rate), eye.GlobalBasis.Orthonormalized(), _fade > 0f ? Strong * Left / _fade : Strong);
    }

    private void Lays(int frame, Basis eye, float strong)
    {
        var root = GlobalTransform;
        var frameBasis = root.Basis.Orthonormalized() * new Basis(Vector3.Up, MathF.PI) * Basis.FromScale(Stretch * Size);
        float flat = Size * (Stretch.X + Stretch.Y) * 0.5f;
        for (int k = 0; k < _views.Length; ++k)
        {
            var (view, words) = _views[k];
            var layer = _play.Layers[k];
            int shown = 0;
            for (int i = 0; i < layer.Starts.Length; ++i)
            {
                int at = frame - layer.Starts[i];
                if (_play.Loops) at = layer.Keeps[i] ? frame % layer.Counts[i] : Mathf.PosMod(at, _play.Frames);
                if (at < 0 || at >= layer.Counts[i]) continue;
                var row = layer.Rows.AsSpan((layer.Firsts[i] + at) * Stride, Stride);
                if (row[15] < 0.01f) continue;
                Vector3 x = new(row[0], row[1], row[2]), y = new(row[3], row[4], row[5]), z = new(row[6], row[7], row[8]), spot = root.Origin + frameBasis * new Vector3(row[9], row[10], row[11]);
                switch (layer.Face)
                {
                    case Turned.World: (x, y, z) = (frameBasis * x, frameBasis * y, frameBasis * z); break;
                    case Turned.Camera: (x, y, z) = (eye * x * flat, eye * y * flat, eye * z * flat); break;
                    default:
                        float wide = x.Length() * flat;
                        y = frameBasis * y;
                        x = y.Cross(eye.Z);
                        x = x.LengthSquared() > 1e-10f ? x.Normalized() * wide : eye.X * wide;
                        z = eye.Z * 0.01f;
                        break;
                }
                var w = words.AsSpan(shown++ * Packed, Packed);
                (w[0], w[1], w[2], w[3]) = (x.X, y.X, z.X, spot.X);
                (w[4], w[5], w[6], w[7]) = (x.Y, y.Y, z.Y, spot.Y);
                (w[8], w[9], w[10], w[11]) = (x.Z, y.Z, z.Z, spot.Z);
                (w[12], w[13], w[14], w[15]) = (row[12], row[13], row[14], row[15] * strong);
                int cut = (int)row[16] * 4;
                (w[16], w[17], w[18], w[19]) = (layer.Rects[cut], layer.Rects[cut + 1], layer.Rects[cut + 2] - layer.Rects[cut], layer.Rects[cut + 3] - layer.Rects[cut + 1]);
            }
            view.Multimesh.VisibleInstanceCount = shown;
            view.Visible = shown > 0;
            if (shown > 0) view.Multimesh.Buffer = words;
        }
    }
}
