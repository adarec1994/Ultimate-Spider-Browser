using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace SpiderBrowser.Models;

internal sealed partial class GameEffect : Node3D
{
    private const float Forever = 1e6f, LayerGap = 0.002f, LongestStep = 0.3f, RollStep = 1f / 30f, Reach = 25f, Margin = 8f;
    private const int Opaque = 0, Subtracts = 4, AddsUp = 3;
    private const int LayerHeader = 28, StyleSize = 0x540;

    private readonly record struct Shape(int Kind, Vector3 From, Vector3 Across, Vector3 Along, float Radius)
    {
        public Vector3 Pick(Random random)
        {
            float One() => random.NextSingle();
            float Two() => 2f * random.NextSingle() - 1f;
            var at = Vector3.Zero;
            switch (Kind)
            {
                case 9:
                    at = new Vector3(One() * (Across.X - From.X), One() * (Across.Y - From.Y), One() * (Across.Z - From.Z));
                    break;
                case 15:
                    float x, y;
                    int tries = 0;
                    do (x, y) = (Two(), Two()); while (x * x + y * y >= 1f && ++tries < 100);
                    at = (Across * x + Along * y) * Radius;
                    break;
                case 16:
                    var (sin, cos) = MathF.SinCos(One() * MathF.Tau);
                    at = (Across * cos + Along * sin) * Radius;
                    break;
                case 17 or 20 or 21 or 22:
                    int turns = 0;
                    do at = new Vector3(Kind == 20 ? One() : Two(), Kind == 21 ? One() : Two(), Kind == 22 ? One() : Two());
                    while (at.LengthSquared() >= 1f && ++turns < 100);
                    at *= Radius;
                    break;
                case 18:
                    at = new Vector3(Two(), Two(), Two()).Normalized() * Radius;
                    break;
                case 19:
                    at = Across * One();
                    break;
            }
            at += From;
            return new Vector3(at.X, at.Y, -at.Z);
        }
    }

    private readonly record struct Spread(int Kind, float Low, float High)
    {
        public float Pick(Random random)
        {
            float share = random.NextSingle();
            if (Kind == 13) share = share < 0.5f ? 2f * share * (1f - share) : 1f - 2f * share * (1f - share);
            return Low + share * (High - Low);
        }
    }

    private enum Deed { Source = 23, Age = 24, Move = 35, Pull = 37, Drag = 39, Floor = 42, Align = 44, Point = 48, Line = 49 }

    private readonly record struct Act(Deed Deed, float From, float To, float Force, Vector3 Way, Vector3 Place);

    private sealed class Layer
    {
        public required Texture2D Art;
        public int Number, Most, Frames, Copies, Burst, Blend;
        public float Start, Lasts, To, PerSecond, Offset, Pace, Lean;
        public bool Turns, Plays, Drifts, Faces, Rides;
        public Vector3 Side, Up;
        public Shape Origin;
        public Shape? Launch;
        public Spread Life, Tilt, Whirl;
        public Vector4 Pivot;
        public Vector3 Scatter, Velocity, Wander, Pull;
        public readonly Color[] Palette = new Color[8], Fade = new Color[16];
        public readonly Vector2[] Sizes = new Vector2[8], Growth = new Vector2[16], Spin = new Vector2[8], Film = new Vector2[8];
        public readonly List<Act> Acts = [];
    }

    private struct Speck
    {
        public Vector3 Position, Velocity;
        public float Age, Life, Tilt, Whirl;
        public uint Seed;
    }

    private sealed class Cloud
    {
        public required Layer Layer;
        public required MultiMesh Sprites;
        public readonly List<Speck> Specks = [];
        public float[] Buffer = [];
        public float Due;
    }

    private static readonly Dictionary<string, Layer[]> Known = [];
    private static readonly Dictionary<int, Shader> Shaders = [];
    private static readonly QuadMesh Square = new() { Size = Vector2.One };
    private readonly Random _random = new();
    private readonly List<Cloud> _clouds = [];
    private float _time;

    public bool Emitting { get; set; } = true;
    public Color Tint { get; set; } = Colors.White;
    public float Size { get; set; } = 1f;
    public Color Wash { set { foreach (var layer in GetChildren().OfType<MultiMeshInstance3D>()) ((ShaderMaterial)layer.MaterialOverride).SetShaderParameter("wash", value); } }
    public int Specks { get; private set; }
    public bool Kept { get; set; }
    public float Left { get; set; } = float.PositiveInfinity;
    public float Away { get; set; }
    public float Clip { get; set; } = float.PositiveInfinity;
    private bool _hidden;
    private float _rate = 1f, _ahead;
    private Vector3? _last;
    private EffectNoise? _noise;

    public void Restart()
    {
        (_time, _last) = (0f, null);
        _noise?.Again();
        foreach (var cloud in _clouds)
        {
            cloud.Specks.Clear();
            cloud.Due = 0f;
        }
    }

    public void Set(int state, float value)
    {
        if (state == 1) Away = value;
    }

    public void PreRoll(float seconds) => _ahead += Math.Clamp(seconds, 0f, 30f);

    public static GameEffect? Create(GameAssets assets, GameEntry? entity, bool quiet = false, int number = 0, float rate = 1f)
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
        var effect = new GameEffect { Name = Path.GetFileNameWithoutExtension(entity.Name), _rate = rate };
        for (int i = 0; i < layers.Length; ++i)
        {
            var layer = layers[i];
            var sprites = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true,
                Mesh = Square, InstanceCount = layer.Most * layer.Copies, VisibleInstanceCount = 0
            };
            var material = new ShaderMaterial { Shader = Paint(layer.Blend) };
            material.SetShaderParameter("art", layer.Art);
            material.SetShaderParameter("frames", (float)layer.Frames);
            material.SetShaderParameter("faces", layer.Faces);
            effect.AddChild(new MultiMeshInstance3D
            {
                Name = $"Layer{i}", Multimesh = sprites, MaterialOverride = material, TopLevel = true, SortingOffset = i * LayerGap,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            effect._clouds.Add(new Cloud { Layer = layer, Sprites = sprites, Buffer = new float[layer.Most * layer.Copies * 20] });
        }
        if (number == 0 && (effect._noise = EffectNoise.Of(assets, entity)) is { } noise) effect.AddChild(noise);
        return effect;
    }

    internal static void AddPrograms(List<Shader> programs)
    {
        programs.Add(Paint(2));
        programs.Add(Paint(AddsUp));
    }

    private static Texture2D Named(ImageTexture made, string name)
    {
        made.ResourceName = name;
        return made;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Texture2D, Texture2D> Clear = new();

    private static Texture2D Cleared(Texture2D art) => Clear.GetValue(art, static found =>
    {
        if (found is not ImageTexture { } picture || picture.GetFormat() != Image.Format.Dxt1) return found;
        using var image = picture.GetImage();
        return image == null || image.Decompress() != Error.Ok ? found : Named(ImageTexture.CreateFromImage(image), found.ResourceName);
    });

    private static Shader Paint(int blend)
    {
        if (Shaders.TryGetValue(blend, out var shader)) return shader;
        return Shaders[blend] = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, skip_vertex_transform, BLENDING;
                uniform sampler2D art : repeat_disable, filter_linear_mipmap;
                uniform float frames = 1.0;
                uniform bool faces = true;
                uniform vec4 wash = vec4(0.0);
                void vertex() {
                    UV.x = (UV.x + INSTANCE_CUSTOM.x) / frames;
                    vec2 at = VERTEX.xy + INSTANCE_CUSTOM.yz;
                    vec3 way = MODEL_MATRIX[0].xyz * at.x + MODEL_MATRIX[1].xyz * at.y;
                    if (faces) way = INV_VIEW_MATRIX[0].xyz * way.x + INV_VIEW_MATRIX[1].xyz * way.y;
                    VERTEX = (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz + way, 1.0)).xyz;
                }
                void fragment() {
                    vec4 paint = texture(art, UV) * clamp(COLOR, 0.0, 1.0);
                    if (wash.a > 0.0) {
                        float bright = max(paint.r, max(paint.g, paint.b)), pale = min(paint.r, min(paint.g, paint.b));
                        float lit = clamp(0.55 * bright + 0.3 * paint.g + 0.5 * pale, 0.0, 1.0);
                        vec3 ramp = lit < 0.45 ? wash.rgb * vec3(lit / 0.45, pow(lit / 0.45, 1.6), pow(lit / 0.45, 2.0)) : mix(wash.rgb, vec3(1.0, 1.0, 0.82), (lit - 0.45) / 0.55);
                        vec3 c = clamp(mix(paint.rgb, ramp, wash.a), 0.0, 1.0);
                        paint.rgb = mix(pow((c + 0.055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(0.04045)));
                    }
                    ALBEDO = paint.rgb;
                    ALPHA = COVER;
                }
                """.Replace("BLENDING", blend switch { AddsUp => "blend_add", Subtracts => "blend_sub", _ => "blend_mix" })
                .Replace("COVER", blend == Opaque ? "1.0" : "paint.a")
        };
    }

    private static IEnumerable<Layer> Read(GameAssets assets, GameEntry entity, int number)
    {
        byte[] data = entity.ReadBytes(4 << 20);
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
                if (style > end - StyleSize || I(style) != 7 || assets.ResolveTexture(entity, name) is not { } found) continue;
                var art = Cleared(found);
                var layer = new Layer
                {
                    Art = art, Number = i, Most = Math.Clamp(I(head), 1, 512), Start = F(head + 4), Lasts = MathF.Min(F(head + 8), Forever),
                    Plays = I(style + 12) == 1, Turns = I(style + 16) == 1, Drifts = I(style + 20) == 1,
                    Faces = I(style + 24) != 0, Side = Flip(style + 64), Up = Flip(style + 80),
                    Frames = Math.Clamp(I(style + 28), 1, 16), Blend = I(style + 1328), Lean = F(style + 1340), Rides = I(head + 16) != 0,
                    Copies = Math.Clamp((int)F(style + 1312), 1, 64), Offset = F(style + 1320), Pace = F(style + 1324),
                    Pivot = new Vector4(F(style + 912), F(style + 916), F(style + 920), F(style + 924)),
                    Scatter = Flip(style + 1216), Velocity = Flip(style + 1232), Wander = Flip(style + 1248), Pull = Flip(style + 1264)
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

                Vector3 Raw(int at) => new(F(at), F(at + 4), F(at + 8));
                Shape Form(int p)
                {
                    int kind = I(p);
                    return kind switch
                    {
                        9 or 19 when p + 28 <= end => new(kind, Raw(p + 4), Raw(p + 16), default, 0f),
                        15 or 16 when p + 44 <= end => new(kind, Raw(p + 4), Raw(p + 16), Raw(p + 28), F(p + 40)),
                        17 or 18 or 20 or 21 or 22 when p + 20 <= end => new(kind, Raw(p + 4), default, default, F(p + 16)),
                        _ => new(11, Raw(p + 4), default, default, 0f)
                    };
                }
                Spread Range(int pointer, float otherwise)
                {
                    if (I(pointer) == 0) return new(10, otherwise, otherwise);
                    int p = Follow(pointer), kind = I(p);
                    return new(kind, F(p + 4), kind is 8 or 13 ? F(p + 8) : F(p + 4));
                }

                bool sourced = false;
                int steps = Math.Clamp(I(actions + 4), 0, 16);
                for (int j = 0; j < steps; ++j)
                {
                    int op = Follow(actions + 20 + 4 * j);
                    if (op > end - 56) continue;
                    var deed = (Deed)I(op);
                    int values = deed == Deed.Source ? op + 52 : op + 48, room = end - values;
                    Vector3 Point(int k) => Flip(values + 4 * k);
                    Act Do(float force = 0f, Vector3 way = default, Vector3 place = default) => new(deed, F(values), MathF.Min(F(values + 4), Forever), force, way, place);
                    switch (deed)
                    {
                        case Deed.Source when room >= 16:
                            int args = Follow(op + 28);
                            (layer.To, layer.PerSecond, layer.Burst) = (MathF.Min(F(op + 56), Forever), F(op + 60), Math.Max(1, (int)F(op + 64)));
                            layer.Life = Range(args + 32, 1f);
                            layer.Tilt = Range(args + 20, 1f);
                            layer.Whirl = Range(args + 44, 0f);
                            if (I(args) != 0) layer.Origin = Form(Follow(args));
                            if (I(args + 40) != 0) layer.Launch = Form(Follow(args + 40));
                            sourced = layer.Life.High > 0f;
                            layer.Acts.Add(Do());
                            break;
                        case Deed.Age or Deed.Move or Deed.Align:
                            layer.Acts.Add(Do());
                            break;
                        case Deed.Pull when room >= 20:
                            layer.Acts.Add(Do(way: Point(2)));
                            break;
                        case Deed.Drag when room >= 12:
                            layer.Acts.Add(Do(F(values + 8)));
                            break;
                        case Deed.Point when room >= 24:
                            layer.Acts.Add(Do(F(values + 20), place: Point(2)));
                            break;
                        case Deed.Floor when room >= 36:
                            layer.Acts.Add(Do(F(values + 32), Point(2).Normalized(), Point(5)));
                            break;
                        case Deed.Line when room >= 36:
                            layer.Acts.Add(Do(F(values + 32), Point(5), Point(2)));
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
        var place = GlobalTransform;
        var eye = GetViewport().GetCamera3D()?.GlobalPosition ?? place.Origin;
        bool hidden = eye.DistanceSquaredTo(place.Origin) > Clip * Clip;
        if (_hidden != hidden)
        {
            _hidden = hidden;
            foreach (var layer in GetChildren().OfType<MultiMeshInstance3D>()) layer.Visible = !hidden;
        }
        if (hidden) return;
        for (; _ahead > 0f; _ahead -= RollStep) Advance(RollStep * _rate, place);
        Advance((float)delta * _rate, place);
        var shift = Away == 0f ? Vector3.Zero : (place.Origin - eye).Normalized() * Away;
        bool alive = false, over = true;
        Specks = 0;
        for (int i = 0; i < _clouds.Count; ++i)
        {
            var cloud = _clouds[i];
            alive |= cloud.Specks.Count > 0 || Emitting && _time < MathF.Min(cloud.Layer.Start + cloud.Layer.To, cloud.Layer.Lasts);
            over &= _time >= cloud.Layer.Lasts;
            float reach = MathF.Max(Reach, Draw(cloud, place, shift) + Margin);
            GetChild<MultiMeshInstance3D>(i).CustomAabb = new Aabb(place.Origin + shift - Vector3.One * reach, Vector3.One * (2f * reach));
            Specks += cloud.Specks.Count;
        }
        if (Kept) Visible = !over;
        else if (!alive || over) QueueFree();
    }

    private void Advance(float dt, in Transform3D place)
    {
        _time += dt;
        var from = _last ?? place.Origin;
        _last = place.Origin;
        foreach (var cloud in _clouds) Step(cloud, MathF.Min(dt, LongestStep), place, from);
    }

    private void Step(Cloud cloud, float dt, in Transform3D place, Vector3 from)
    {
        var (layer, specks) = (cloud.Layer, cloud.Specks);
        if (_time >= layer.Lasts) specks.Clear();
        float time = _time - layer.Start;
        if (time < 0f || _time >= layer.Lasts) return;
        foreach (var act in layer.Acts)
        {
            if (time < act.From || time > act.To) continue;
            if (act.Deed == Deed.Source)
            {
                if (Emitting) Emit(cloud, dt, place, from);
                continue;
            }
            var all = CollectionsMarshal.AsSpan(specks);
            switch (act.Deed)
            {
                case Deed.Age:
                    foreach (ref var speck in all) speck.Age += dt;
                    break;
                case Deed.Move:
                    foreach (ref var speck in all)
                    {
                        speck.Position += speck.Velocity * dt;
                        speck.Tilt += speck.Whirl * dt;
                    }
                    break;
                case Deed.Pull:
                    foreach (ref var speck in all) speck.Velocity += act.Way * dt;
                    break;
                case Deed.Drag:
                    float slowing = -act.Force * dt;
                    float kept = 1f + slowing * (1f + slowing * (0.5f + slowing / 6f));
                    foreach (ref var speck in all) speck.Velocity *= kept;
                    break;
                case Deed.Floor:
                    foreach (ref var speck in all)
                    {
                        float falling = speck.Velocity.Dot(act.Way);
                        if (falling < 0f && (speck.Position - act.Place).Dot(act.Way) < 0f) speck.Velocity -= act.Way * ((1f + act.Force) * falling);
                    }
                    break;
                case Deed.Point:
                    var middle = layer.Rides ? act.Place : place * act.Place;
                    foreach (ref var speck in all) speck.Velocity -= Drawn(speck.Position - middle, act.Force * dt);
                    break;
                case Deed.Line:
                    var start = layer.Rides ? act.Place : place * act.Place;
                    var along = ((layer.Rides ? act.Way : place * act.Way) - start).Normalized();
                    foreach (ref var speck in all)
                    {
                        var gap = speck.Position - start;
                        speck.Velocity -= Drawn(gap - along * gap.Dot(along), act.Force * dt);
                    }
                    break;
                case Deed.Align when GetViewport().GetCamera3D() is { } camera:
                    var view = camera.GlobalBasis;
                    float roll = MathF.Atan2(view.X.Y, view.Y.Y) - 0.5f * MathF.PI;
                    foreach (ref var speck in all)
                    {
                        var way = layer.Rides ? place.Basis * speck.Velocity : speck.Velocity;
                        float rise = way.Dot(view.Y), side = way.Dot(view.X);
                        if (rise != 0f || side != 0f) speck.Tilt = MathF.Atan2(rise, side) + roll;
                    }
                    break;
            }
        }
        for (int i = specks.Count - 1; i >= 0; --i)
        {
            if (specks[i].Age < specks[i].Life) continue;
            specks[i] = specks[^1];
            specks.RemoveAt(specks.Count - 1);
        }
    }

    private static Vector3 Drawn(Vector3 gap, float force)
    {
        const float Nearest = 0.001f;
        float far = MathF.Max(gap.LengthSquared(), Nearest);
        return gap / MathF.Sqrt(far) * (force / far);
    }

    private void Emit(Cloud cloud, float dt, in Transform3D place, Vector3 from)
    {
        var (layer, specks) = (cloud.Layer, cloud.Specks);
        cloud.Due += layer.PerSecond * dt;
        int times = (int)cloud.Due, count = times * layer.Burst;
        cloud.Due -= times;
        if (count > 0 && specks.Count < layer.Most) _noise?.Fired(layer.Number);
        for (int i = 1; i <= count && specks.Count < layer.Most; ++i)
        {
            var speck = new Speck
            {
                Position = layer.Origin.Pick(_random), Velocity = layer.Launch?.Pick(_random) ?? Vector3.Zero,
                Life = layer.Life.Pick(_random), Tilt = layer.Tilt.Pick(_random), Whirl = layer.Whirl.Pick(_random), Seed = (uint)_random.Next()
            };
            if (!layer.Rides)
            {
                speck.Position = place.Basis * speck.Position + from.Lerp(place.Origin, (float)i / count);
                speck.Velocity = place.Basis * speck.Velocity;
            }
            specks.Add(speck);
        }
    }

    private float Draw(Cloud cloud, Transform3D place, Vector3 shift)
    {
        var (layer, buffer, home, far) = (cloud.Layer, cloud.Buffer, place.Origin, 0f);
        if (!layer.Rides) place = Transform3D.Identity;
        place.Origin += shift;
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
            if (!layer.Rides) far = MathF.Max(far, speck.Position.DistanceSquaredTo(home));
            for (int copy = 0; copy < layer.Copies; ++copy)
            {
                var color = layer.Palette[Slot()] * fade;
                var size = layer.Sizes[Slot()] * growth + new Vector2(layer.Pivot.X, layer.Pivot.Y);
                var point = speck.Position;
                if (layer.Drifts)
                {
                    point += Within(layer.Scatter);
                    point += (layer.Velocity + Within(layer.Wander)) * age + layer.Pull * age * age;
                }
                var (x, y) = (across, along);
                if (layer.Turns)
                {
                    float angle = Mathf.DegToRad(age * layer.Spin[Slot()].Y + layer.Spin[Slot()].X) - layer.Lean * speck.Tilt;
                    var (sin, cos) = MathF.SinCos(angle);
                    (x, y) = (across * cos - along * sin, along * cos + across * sin);
                }
                float frame = 0f;
                if (layer.Plays) frame = Mathf.PosMod(MathF.Floor(age * layer.Film[Slot()].Y + layer.Film[Slot()].X), layer.Frames);
                x *= size.X * Size;
                y *= size.Y * Size;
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
        return MathF.Sqrt(far);
    }
}
