using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed class ElectroEffects(GameAssets assets, GameEntry suited, GameEntry bare)
{
    internal const uint Hits = 510, Bursts = 512, Sheds = 514, Goes = 516, Comes = 517;
    private const float Swells = 0.32f, Wide = 7f;

    private GameEntry? Find(bool free, uint type, string name) => (free ? bare : suited).Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name));
    private static string Of(bool free, string name) => name + (free ? "_B" : "_O");

    private GameEffect? Kept(bool free, string name)
    {
        if (GameEffect.Create(assets, Find(free, 4, name), quiet: true) is not { } effect) return null;
        effect.Kept = true;
        effect.ProcessMode = Node.ProcessModeEnum.Pausable;
        return effect;
    }

    internal GameEffect? Cloud(bool free) => Kept(free, Of(free, "FX_ELECTROCLOUD"));
    internal GameEffect? Glow(bool free) => Kept(free, Of(free, "FX_ELECTROCHARGE"));
    internal GameEffect? Trail() => Kept(true, "FX_ELECTROTRAIL_B");
    internal GameEffect? Feeds() => Kept(true, "FX_SIGNDRAIN");
    internal GameEffect? Fries(bool free) => Kept(free, Of(free, "FX_ELECTROCUTE"));

    internal Node3D? Strand(bool free, int kind)
    {
        if (Find(free, 21, free ? $"FX_ELECTRO_BOLT_B{kind + 1}" : $"FX_ELECTRO_BOLT{kind + 1}") is not { } entry || assets.Build(entry, out _, out _, animate: false) is not { } strand) return null;
        foreach (var part in Parts(strand)) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return strand;
    }

    internal static IEnumerable<MeshInstance3D> Parts(Node root) => root.FindChildren("*", nameof(MeshInstance3D), true, false).Append(root).OfType<MeshInstance3D>();

    private void Flash(Node world, bool free, string name, Vector3 at, float lasts, float size = 1f)
    {
        if (GameEffect.Create(assets, Find(free, 4, name), quiet: true) is not { } effect) return;
        world.AddChild(effect);
        effect.Left = lasts;
        effect.GlobalPosition = at;
        if (size != 1f) (effect.Size, effect.Scale) = (size, Vector3.One * size);
    }

    internal void Show(Node world, uint what, Vector3 at)
    {
        bool free = (what & 1) != 0;
        switch (what)
        {
            case Hits or Hits + 1: Flash(world, free, Of(free, "FX_ELECTROHIT_S"), at, 0.45f, 1.5f); break;
            case Bursts or Bursts + 1:
                Flash(world, free, Of(free, "FX_ELECTROHIT"), at, 0.9f, 1.8f);
                Flash(world, free, Of(free, "FX_ELECTRO_DISCHRG"), at, 1.2f, 1.5f);
                if (Find(free, 21, free ? "FX_ELECTROSPHERE_B" : "FX_ELECTROSPHERE") is { } entry && assets.Build(entry, out _, out _, animate: false) is { } ball)
                {
                    foreach (var part in Parts(ball)) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    world.AddChild(ball);
                    ball.GlobalPosition = at;
                    ball.Scale = Vector3.One * 0.4f;
                    var swell = ball.CreateTween();
                    swell.TweenProperty(ball, "scale", Vector3.One * Wide, Swells).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
                    swell.TweenCallback(Callable.From(ball.QueueFree));
                }
                break;
            case Sheds or Sheds + 1:
                Flash(world, free, Of(free, "FX_ELECTRO_DISCHRG"), at, 1.2f);
                Flash(world, free, Of(free, "FX_ELECTROHIT"), at, 0.7f);
                break;
            case Goes: Flash(world, true, "FX_ELECTRO_TELEPORTIN", at, 1.2f); break;
            case Comes:
                Flash(world, true, "FX_ELECTRO_TELEPORTOUT", at, 1.2f);
                Flash(world, true, "FX_ELECTROHIT_B", at, 0.7f, 1.4f);
                break;
        }
    }
}

internal sealed partial class ElectroArc(ElectroEffects look, bool free, Func<Vector3> from, Func<Vector3> to, float lasts, float strong = 1f, bool amber = false) : Node3D
{
    private const float Often = 0.045f, Piece = 4.5f, Broad = 2.6f, Bows = 0.07f;
    private const int Most = 14;
    private readonly List<Node3D> _strands = [];
    private float _age, _next;

    private static readonly Dictionary<Texture2D, ShaderMaterial> _ambers = [];
    private static Shader? _amber;

    public override void _Ready() => TopLevel = true;

    internal void Lasts(float more) => lasts = MathF.Max(lasts, _age + more);
    internal void Ends() => lasts = 0f;

    private static Texture2D? Picture(Material? from) => from switch
    {
        BaseMaterial3D plain => plain.AlbedoTexture,
        ShaderMaterial { Shader: { } shader } made => shader.GetShaderUniformList().Select(u => made.GetShaderParameter(u.AsGodotDictionary()["name"].AsString()).As<GodotObject>()).OfType<Texture2D>().FirstOrDefault(),
        _ => null
    };

    private static void Hues(Node3D strand)
    {
        foreach (var part in ElectroEffects.Parts(strand))
            for (int i = 0; i < (part.Mesh?.GetSurfaceCount() ?? 0); ++i)
            {
                if (Picture(part.GetActiveMaterial(i)) is not { } picture) continue;
                if (!_ambers.TryGetValue(picture, out var paint))
                {
                    _amber ??= new Shader { Code = "shader_type spatial;\nrender_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, blend_mix;\nuniform sampler2D picture : source_color, filter_linear_mipmap, repeat_enable;\nvoid fragment() {\n\tvec4 ink = texture(picture, UV);\n\tfloat glow = max(ink.r, max(ink.g, ink.b)) * ink.a;\n\tALBEDO = mix(vec3(1.0, 0.45, 0.02), vec3(1.0, 0.86, 0.12), smoothstep(0.3, 0.9, glow));\n\tALPHA = smoothstep(0.1, 0.4, glow);\n}\n" };
                    _ambers[picture] = paint = new ShaderMaterial { Shader = _amber };
                    paint.SetShaderParameter("picture", picture);
                }
                part.SetSurfaceOverrideMaterial(i, paint);
            }
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        if (_age > lasts)
        {
            QueueFree();
            return;
        }
        if ((_next -= (float)delta) > 0f) return;
        _next = Often;
        Vector3 start = from(), end = to(), way = end - start;
        float far = way.Length();
        if (far < 0.05f) return;
        int many = Math.Clamp(Mathf.CeilToInt(far / Piece), 1, Most);
        while (_strands.Count < many && look.Strand(free, _strands.Count % 3) is { } made)
        {
            AddChild(made);
            if (amber) Hues(made);
            _strands.Add(made);
        }
        way /= far;
        var side = way.Cross(MathF.Abs(way.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized();
        var at = start;
        for (int i = 0; i < _strands.Count; ++i)
        {
            var strand = _strands[i];
            strand.Visible = i < many;
            if (i >= many) continue;
            var next = i == many - 1 ? end : start + way * (far * (i + 1) / many) + side.Rotated(way, GD.Randf() * MathF.Tau) * (GD.Randf() * Bows * far / many);
            var along = next - at;
            float length = along.Length();
            along /= length;
            var up = side.Rotated(way, GD.Randf() * MathF.Tau).Slide(along).Normalized();
            strand.GlobalTransform = new Transform3D(Basis.LookingAt(along, up).ScaledLocal(new Vector3(Broad * strong * (GD.Randf() < 0.5f ? -1f : 1f), Broad * strong, length)), at);
            at = next;
        }
    }
}
