using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SpiderBrowser.Models;

internal sealed partial class GameEffect : Node3D
{
    private const float Forever = 1e6f;
    private const int LayerHeader = 28, StyleSize = 0x540;

    private readonly record struct Domain(int Kind, Vector3 Center, Vector3 U, Vector3 V, float Outer, float Inner)
    {
        public Vector3 Pick(Random random)
        {
            float turn = random.NextSingle() * Mathf.Tau;
            switch (Kind)
            {
                case 15: return Center + (U * MathF.Cos(turn) + V * MathF.Sin(turn)) * (Inner + (Outer - Inner) * MathF.Sqrt(random.NextSingle()));
                case 16: return Center + (U * MathF.Cos(turn) + V * MathF.Sin(turn)) * Outer;
                case 17 or 21:
                    float up = 2f * random.NextSingle() - 1f, flat = MathF.Sqrt(1f - up * up);
                    return Center + new Vector3(flat * MathF.Cos(turn), up, flat * MathF.Sin(turn)) *
                        (Inner + (Outer - Inner) * MathF.Cbrt(random.NextSingle()));
                default: return Center;
            }
        }
    }

    private readonly record struct Force(float From, float To, float Drag, Vector3 Pull);

    private sealed class Layer
    {
        public required Texture2D Art;
        public int Most, Frames, Copies, Burst;
        public float Start, Lasts, From, To, PerSecond, ShortLife, LongLife, Offset, Pace;
        public bool Turns, Plays, Drifts, Adds, Faces;
        public Vector3 Side, Up;
        public Domain Origin;
        public Domain? Launch;
        public Vector4 Pivot;
        public Vector3 Scatter, Velocity, Wander, Pull, Low, High;
        public readonly Color[] Palette = new Color[8], Fade = new Color[16];
        public readonly Vector2[] Sizes = new Vector2[8], Growth = new Vector2[16], Spin = new Vector2[8], Film = new Vector2[8];
        public readonly List<Force> Forces = [];
    }

    private struct Speck
    {
        public Vector3 Position, Velocity;
        public float Age, Life;
        public uint Seed;
    }

    private sealed class Cloud
    {
        public required Layer Layer;
        public required MultiMesh Sprites;
        public readonly List<Speck> Specks = [];
        public float[] Buffer = [];
    }

    private static readonly Dictionary<string, Layer[]> Known = [];
    private static readonly Dictionary<bool, Shader> Shaders = [];
    private static readonly QuadMesh Square = new() { Size = Vector2.One };
    private readonly Random _random = new();
    private readonly List<Cloud> _clouds = [];
    private float _time;

    public bool Emitting { get; set; } = true;
    public Color Tint { get; set; } = Colors.White;
    public int Specks { get; private set; }
    public bool Kept { get; set; }
    public float Left { get; set; } = float.PositiveInfinity;
    private float _share = 1f, _early, _rate = 1f;

    public void Restart()
    {
        _time = _early;
        foreach (var cloud in _clouds) cloud.Specks.Clear();
    }

    public void Set(int state, float value)
    {
        if (state == 1) _time = _early = value;
        else if (state == 2) _share = Math.Clamp(value, 0f, 1f);
    }

    public static GameEffect? Create(GameAssets assets, GameEntry? entity, float time = 0f, bool quiet = false, int number = 0, float rate = 1f)
    {
        if (entity == null) return null;
        string key = number == 0 ? entity.Path : $"{entity.Path}#{number}";
        if (!Known.TryGetValue(key, out var layers))
        {
            try { layers = [.. Read(assets, entity, number)]; }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
            {
                if (!quiet) GD.PushWarning($"[Effects] {entity.Name}: {e.Message}");
                layers = [];
            }
            Known[key] = layers;
        }
        if (layers.Length == 0) return null;
        var effect = new GameEffect { Name = Path.GetFileNameWithoutExtension(entity.Name), _time = time, _early = time, _rate = rate };
        for (int i = 0; i < layers.Length; ++i)
        {
            var layer = layers[i];
            var sprites = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true,
                Mesh = Square, InstanceCount = layer.Most * layer.Copies, VisibleInstanceCount = 0
            };
            var material = new ShaderMaterial { Shader = Paint(layer.Adds), RenderPriority = i };
            material.SetShaderParameter("art", layer.Art);
            material.SetShaderParameter("frames", (float)layer.Frames);
            material.SetShaderParameter("faces", layer.Faces);
            effect.AddChild(new MultiMeshInstance3D
            {
                Name = $"Layer{i}", Multimesh = sprites, MaterialOverride = material, TopLevel = true,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            effect._clouds.Add(new Cloud { Layer = layer, Sprites = sprites, Buffer = new float[layer.Most * layer.Copies * 20] });
        }
        return effect;
    }

    private static Shader Paint(bool add)
    {
        if (Shaders.TryGetValue(add, out var shader)) return shader;
        return Shaders[add] = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, skip_vertex_transform, BLENDING;
                uniform sampler2D art : repeat_disable, filter_linear_mipmap;
                uniform float frames = 1.0;
                uniform bool faces = true;
                void vertex() {
                    UV.x = (UV.x + INSTANCE_CUSTOM.x) / frames;
                    vec2 at = VERTEX.xy + INSTANCE_CUSTOM.yz;
                    vec3 way = MODEL_MATRIX[0].xyz * at.x + MODEL_MATRIX[1].xyz * at.y;
                    if (faces) way = INV_VIEW_MATRIX[0].xyz * way.x + INV_VIEW_MATRIX[1].xyz * way.y;
                    VERTEX = (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz + way, 1.0)).xyz;
                }
                void fragment() {
                    vec4 paint = texture(art, UV) * COLOR;
                    vec3 c = clamp(paint.rgb, 0.0, 1.0);
                    ALBEDO = mix(pow((c + 0.055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(0.04045)));
                    ALPHA = paint.a;
                }
                """.Replace("BLENDING", add ? "blend_add" : "blend_mix")
        };
    }

    private static IEnumerable<Layer> Read(GameAssets assets, GameEntry entity, int number)
    {
        var data = entity.ReadBytes(4 << 20);
        int I(int at) => BitConverter.ToInt32(data, at);
        float F(int at) => BitConverter.ToSingle(data, at);
        Vector3 Flip(int at) => new(F(at), F(at + 4), -F(at + 8));
        Vector2 Pair(int at) => new(F(at), F(at + 4));
        Color Tone(int at) => new(F(at), F(at + 4), F(at + 8), F(at + 12));

        for (int at = 0; at <= data.Length - 160; at += 4)
        {
            int size = I(at), count = I(at + 4);
            if (count is < 1 or > 12 || I(at + 12) != count || I(at + 16) != 1 || I(at + 20) != size - 20 ||
                size < count * StyleSize || size > data.Length - at || number-- > 0) continue;
            int table = at + 144, end = at + size, text = end, stored = I(at + 8);
            int Follow(int pointer)
            {
                int to = table + (I(pointer) - stored);
                return to >= table && to <= end - 4 ? to : throw new InvalidDataException("a pointer leaves the particle block");
            }
            for (int i = 0; i < count; ++i)
            {
                int stop = Array.IndexOf(data, (byte)0, text);
                if (stop < 0) throw new InvalidDataException("the texture names are cut off");
                string name = Encoding.ASCII.GetString(data, text, stop - text);
                text = stop + 1;
                int head = Follow(table + 4 * i);
                if (head > end - LayerHeader) throw new InvalidDataException("a layer is cut off");
                int style = Follow(head + 20), actions = Follow(head + 24);
                if (style > end - StyleSize || I(style) != 7 || assets.ResolveTexture(entity, name) is not { } art) continue;
                var layer = new Layer
                {
                    Art = art, Most = Math.Clamp(I(head), 1, 512), Start = F(head + 4), Lasts = MathF.Min(F(head + 8), Forever),
                    Plays = I(style + 12) == 1, Turns = I(style + 16) == 1, Drifts = I(style + 20) == 1,
                    Faces = I(style + 24) != 0, Side = Flip(style + 64), Up = Flip(style + 80),
                    Frames = Math.Clamp(I(style + 28), 1, 16), Adds = I(style + 1328) == 3,
                    Copies = Math.Clamp((int)F(style + 1312), 1, 64), Offset = F(style + 1320), Pace = F(style + 1324),
                    Pivot = new Vector4(F(style + 912), F(style + 916), F(style + 920), F(style + 924)),
                    Scatter = Flip(style + 1216), Velocity = Flip(style + 1232), Wander = Flip(style + 1248), Pull = Flip(style + 1264),
                    Low = new Vector3(F(style + 1280), F(style + 1284), F(style + 1288)),
                    High = new Vector3(F(style + 1296), F(style + 1300), F(style + 1304))
                };
                for (int j = 0; j < 8; ++j)
                {
                    layer.Palette[j] = Tone(style + 96 + 16 * j);
                    layer.Sizes[j] = Pair(style + 528 + 16 * j);
                    layer.Spin[j] = Pair(style + 960 + 16 * j);
                    layer.Film[j] = Pair(style + 1088 + 16 * j);
                }
                for (int j = 0; j < 16; ++j)
                {
                    layer.Fade[j] = Tone(style + 224 + 16 * j);
                    layer.Growth[j] = Pair(style + 656 + 16 * j);
                }

                Domain Shape(int p)
                {
                    int kind = I(p);
                    return kind switch
                    {
                        15 or 16 => new(kind, Flip(p + 4), Flip(p + 16), Flip(p + 28), F(p + 40), kind == 15 && p + 48 <= end ? F(p + 44) : 0f),
                        17 or 21 => new(kind, Flip(p + 4), default, default, F(p + 16), kind == 17 ? F(p + 20) : 0f),
                        _ => new(11, Flip(p + 4), default, default, 0f, 0f)
                    };
                }

                bool sourced = false;
                int steps = Math.Clamp(I(actions + 4), 0, 16);
                for (int j = 0; j < steps; ++j)
                {
                    int op = Follow(actions + 20 + 4 * j);
                    if (op > end - 56) continue;
                    switch (I(op))
                    {
                        case 23 when op <= end - 68:
                            int args = Follow(op + 28);
                            int life = Follow(args + 32);
                            (layer.From, layer.To) = (F(op + 52), MathF.Min(F(op + 56), Forever));
                            (layer.PerSecond, layer.Burst) = (F(op + 60), Math.Max(1, (int)F(op + 64)));
                            layer.ShortLife = F(life + 4);
                            layer.LongLife = I(life) == 8 ? F(life + 8) : layer.ShortLife;
                            if (I(args) != 0) layer.Origin = Shape(Follow(args));
                            if (I(args + 40) != 0) layer.Launch = Shape(Follow(args + 40));
                            sourced = layer.LongLife > 0f;
                            break;
                        case 37 when op <= end - 68:
                            layer.Forces.Add(new(F(op + 48), MathF.Min(F(op + 52), Forever), 0f, Flip(op + 56)));
                            break;
                        case 39 when op <= end - 60:
                            layer.Forces.Add(new(F(op + 48), MathF.Min(F(op + 52), Forever), F(op + 56), Vector3.Zero));
                            break;
                    }
                }
                if (sourced) yield return layer;
            }
            yield break;
        }
        throw new InvalidDataException("no particle block");
    }

    public override void _Process(double delta)
    {
        if ((Left -= (float)delta) <= 0f)
        {
            QueueFree();
            return;
        }
        if (!Visible) return;
        float dt = MathF.Min((float)delta, 0.1f) * _rate;
        _time += dt;
        var place = GlobalTransform;
        bool alive = false, over = true;
        Specks = 0;
        for (int i = 0; i < _clouds.Count; ++i)
        {
            var cloud = _clouds[i];
            Step(cloud, dt);
            alive |= cloud.Specks.Count > 0 || Emitting && _time < MathF.Min(cloud.Layer.Start + cloud.Layer.To, cloud.Layer.Lasts);
            over &= _time >= cloud.Layer.Lasts;
            Draw(cloud, place);
            GetChild<MultiMeshInstance3D>(i).CustomAabb = new Aabb(place.Origin - Vector3.One * 25f, Vector3.One * 50f);
            Specks += cloud.Specks.Count;
        }
        if (Kept) Visible = !over;
        else if (!alive || over) QueueFree();
    }

    private void Step(Cloud cloud, float dt)
    {
        var (layer, specks) = (cloud.Layer, cloud.Specks);
        if (_time >= layer.Lasts) specks.Clear();
        float time = _time - layer.Start;
        for (int i = specks.Count - 1; i >= 0; --i)
        {
            var speck = specks[i];
            speck.Age += dt;
            if (speck.Age >= speck.Life)
            {
                specks.RemoveAt(i);
                continue;
            }
            foreach (var force in layer.Forces)
            {
                if (time < force.From || time >= force.To) continue;
                speck.Velocity += force.Pull * dt - speck.Velocity * MathF.Min(1f, force.Drag * dt);
            }
            speck.Position += speck.Velocity * dt;
            specks[i] = speck;
        }
        if (!Emitting || time < MathF.Max(layer.From, 0f) || time - dt >= layer.To || _time >= layer.Lasts) return;
        float due = layer.PerSecond * _share * dt;
        int bursts = (int)due + (_random.NextSingle() < due - MathF.Floor(due) ? 1 : 0);
        for (int n = bursts * layer.Burst; n > 0 && specks.Count < layer.Most; --n)
            specks.Add(new Speck
            {
                Position = layer.Origin.Pick(_random), Velocity = layer.Launch?.Pick(_random) ?? Vector3.Zero,
                Life = Mathf.Lerp(layer.ShortLife, layer.LongLife, _random.NextSingle()), Seed = (uint)_random.Next()
            });
    }

    private void Draw(Cloud cloud, Transform3D place)
    {
        var (layer, buffer) = (cloud.Layer, cloud.Buffer);
        var (across, along) = layer.Faces ? (Vector3.Right, Vector3.Up) : (place.Basis * layer.Side, place.Basis * layer.Up);
        int at = 0;
        foreach (var speck in cloud.Specks)
        {
            uint seed = speck.Seed;
            uint Next() => seed = unchecked(1103515245u * seed + 12345u);
            int Slot() => (int)(Next() >> 29);
            Vector3 Within(Vector3 reach) =>
                new((Side() * 2f - 1f) * reach.X, (Side() * 2f - 1f) * reach.Y, (Side() * 2f - 1f) * reach.Z);
            float Side() => (Next() >> 16) / 65536f;

            float life = speck.Age / speck.Life, age = speck.Age * layer.Pace + layer.Offset;
            float curve = Math.Clamp(life, 0f, 0.99f) * 15f;
            int key = (int)curve;
            var fade = layer.Fade[key].Lerp(layer.Fade[key + 1], curve - key) * Tint;
            var growth = layer.Growth[key].Lerp(layer.Growth[key + 1], curve - key);
            for (int copy = 0; copy < layer.Copies; ++copy)
            {
                var color = layer.Palette[Slot()] * fade;
                var size = layer.Sizes[Slot()] * growth + new Vector2(layer.Pivot.X, layer.Pivot.Y);
                var point = speck.Position;
                if (layer.Drifts)
                {
                    point += Within(layer.Scatter);
                    point += (layer.Velocity + Within(layer.Wander)) * age + layer.Pull * age * age;
                    point = point.Clamp(layer.Low, layer.High);
                }
                var (x, y) = (across, along);
                if (layer.Turns)
                {
                    float angle = Mathf.DegToRad(age * layer.Spin[Slot()].Y + layer.Spin[Slot()].X);
                    var (sin, cos) = MathF.SinCos(angle);
                    (x, y) = (across * cos - along * sin, along * cos + across * sin);
                }
                float frame = 0f;
                if (layer.Plays) frame = Mathf.PosMod(MathF.Floor(age * layer.Film[Slot()].Y + layer.Film[Slot()].X), layer.Frames);
                x *= size.X;
                y *= size.Y;
                point = place * point;
                (buffer[at], buffer[at + 1], buffer[at + 2], buffer[at + 3]) = (x.X, y.X, 0f, point.X);
                (buffer[at + 4], buffer[at + 5], buffer[at + 6], buffer[at + 7]) = (x.Y, y.Y, 0f, point.Y);
                (buffer[at + 8], buffer[at + 9], buffer[at + 10], buffer[at + 11]) = (x.Z, y.Z, 0f, point.Z);
                (buffer[at + 12], buffer[at + 13], buffer[at + 14], buffer[at + 15]) = (color.R, color.G, color.B, color.A);
                (buffer[at + 16], buffer[at + 17], buffer[at + 18]) = (frame, 0.5f - layer.Pivot.Z, layer.Pivot.W - 0.5f);
                at += 20;
            }
        }
        cloud.Sprites.VisibleInstanceCount = at / 20;
        if (at > 0) cloud.Sprites.Buffer = buffer;
    }
}
