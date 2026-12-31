using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed class ShockerEffects(GameAssets assets)
{
    internal const uint Hits = 570, Booms = 571, Small = 572, Large = 573, Quakes = 574, Puffs = 575;
    private static readonly string[] Homes = ["CITY_SHOCKER", ShockerData.Story, "S02_IGC5_PACK", "S02_IGC4_PACK"];

    private GameEntry? Find(string name)
    {
        foreach (string pack in Homes)
            if (assets.TryGet($"game://packs/pc/{pack}.PCPACK", out var held) && held.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(name)) is { } entry) return entry;
        return null;
    }

    internal GameEffect? Charge()
    {
        if (GameEffect.Create(assets, Find("FX_SHOCKER_CHARGE"), quiet: true) is not { } glow) return null;
        (glow.Size, glow.Scale) = (0.7f, Vector3.One * 0.7f);
        glow.Kept = true;
        glow.ProcessMode = Node.ProcessModeEnum.Pausable;
        return glow;
    }

    internal void Muzzle(Node world, Vector3 from, Vector3 goal, float size)
    {
        var way = goal - from;
        if (way.LengthSquared() < 1e-4f || Flash(world, "FX_SHOCKER_BLAST", from, 0.7f, size) is not { } blast) return;
        way = way.Normalized();
        blast.GlobalBasis = Basis.LookingAt(way, MathF.Abs(way.Y) > 0.98f ? Vector3.Right : Vector3.Up).Scaled(Vector3.One * size);
    }

    private GameEffect? Flash(Node world, string name, Vector3 at, float lasts, float size)
    {
        if (GameEffect.Create(assets, Find(name), quiet: true) is not { } effect) return null;
        world.AddChild(effect);
        (effect.Left, effect.GlobalPosition) = (lasts, at);
        if (size != 1f) (effect.Size, effect.Scale) = (size, Vector3.One * size);
        return effect;
    }

    internal void Show(Node world, uint what, Vector3 at)
    {
        switch (what)
        {
            case Hits: Flash(world, "FX_SHOCKHIT_B", at, 0.35f, 0.7f); break;
            case Booms:
                Flash(world, "FX_SHOCKHIT_B", at, 0.45f, 1.7f);
                Flash(world, "FX_SHOCKER_BLASTOVERLOAD2", at, 0.45f, 0.45f);
                world.AddChild(new ShockRing(at, 5f, 0.4f, flat: false));
                break;
            case Small or Large:
                float wide = what == Large ? 12f : 5.5f;
                Flash(world, "FX_SHOCKHIT_B", at, 0.4f, what == Large ? 1.6f : 1f);
                if (what == Large) Flash(world, "FX_SHOCKER_BLASTOVERLOAD2", at, 0.55f, 0.6f);
                for (int i = 0; i < 3; ++i) world.AddChild(new ShockRing(at + Vector3.Down * (0.75f - 0.45f * i), wide, 0.42f, 0.07f * i));
                break;
            case Quakes:
                world.AddChild(new ShockRing(at + Vector3.Up * 0.15f, 4.5f, 0.38f));
                world.AddChild(new ShockRing(at + Vector3.Up * 0.3f, 3.5f, 0.38f, 0.07f));
                break;
            case Puffs:
                Muzzle(world, at, at + Vector3.Down, 0.75f);
                world.AddChild(new ShockRing(at + Vector3.Down * 0.4f, 1.9f, 0.3f));
                break;
        }
    }

    private static Shader? s_shader;

    internal static ShaderMaterial Paint() => new()
    {
        Shader = s_shader ??= new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, blend_add;
                uniform float strong = 1.0;
                uniform float thick = 0.12;
                void fragment() {
                    float far = length(UV * 2.0 - 1.0), edge = 0.94;
                    float line = smoothstep(edge - thick, edge - 0.02, far) * (1.0 - smoothstep(edge - 0.02, 1.0, far));
                    float inner = smoothstep(edge - thick * 2.6, edge - thick * 2.0, far) * (1.0 - smoothstep(edge - thick * 2.0, edge - thick * 1.6, far));
                    ALBEDO = mix(vec3(0.36, 0.62, 1.0), vec3(0.86, 0.97, 1.0), line);
                    ALPHA = (line * 0.75 + inner * 0.3) * strong;
                }
                """
        }
    };
}

internal sealed partial class ShockRing(Vector3 at, float wide, float lasts, float waits = 0f, bool flat = true) : MeshInstance3D
{
    private readonly ShaderMaterial _paint = ShockerEffects.Paint();
    private float _age = -waits;

    public override void _Ready()
    {
        (TopLevel, CastShadow, ProcessMode, MaterialOverride, Visible) = (true, ShadowCastingSetting.Off, ProcessModeEnum.Pausable, _paint, false);
        Mesh = new QuadMesh { Size = Vector2.One * 2f };
        GlobalPosition = at;
        _Process(0.0);
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        if (_age > lasts)
        {
            QueueFree();
            return;
        }
        if (!(Visible = _age >= 0f)) return;
        float share = _age / lasts, grown = 1f - (1f - share) * (1f - share);
        var turned = flat ? new Basis(Vector3.Right, -0.5f * MathF.PI) : GetViewport().GetCamera3D() is { } eye ? eye.GlobalBasis : Basis.Identity;
        GlobalBasis = turned * Basis.FromScale(Vector3.One * MathF.Max(0.05f, wide * grown));
        _paint.SetShaderParameter("strong", (1f - share) * (1f - 0.4f * share));
        _paint.SetShaderParameter("thick", Mathf.Lerp(0.3f, 0.08f, share));
    }
}

internal sealed partial class ShockWave(Shocker owner, Vector3 from, Vector3 goal, bool big, bool wheels = false, bool ghost = false) : Node3D
{
    internal const float Swift = 58f;
    private const float Furthest = 46f, Apart = 0.55f;
    private readonly MeshInstance3D[] _rings = new MeshInstance3D[big ? 4 : 3];
    private readonly ShaderMaterial _paint = ShockerEffects.Paint();
    private Vector3 _way = Vector3.Forward;
    private float _gone;
    private int _hits;

    private float Wide => big ? Mathf.Lerp(0.9f, 2.4f, MathF.Min(1f, _gone / 16f)) : Mathf.Lerp(0.5f, 1.15f, MathF.Min(1f, _gone / 16f));

    public override void _Ready()
    {
        (TopLevel, ProcessMode) = (true, ProcessModeEnum.Pausable);
        if (!(goal - from).IsZeroApprox()) _way = (goal - from).Normalized();
        GlobalTransform = new Transform3D(Basis.LookingAt(_way, MathF.Abs(_way.Y) > 0.98f ? Vector3.Right : Vector3.Up), from);
        var shape = new QuadMesh { Size = Vector2.One * 2f };
        for (int i = 0; i < _rings.Length; ++i) AddChild(_rings[i] = new MeshInstance3D { Mesh = shape, MaterialOverride = _paint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        if (GetParent() is { } world) owner.Effects?.Muzzle(world, from, goal, big ? 1.5f : 0.85f);
        if (!ghost) owner.Anew();
        Shapes();
        ResetPhysicsInterpolation();
    }

    private void Shapes()
    {
        for (int i = 0; i < _rings.Length; ++i)
        {
            float behind = Apart * (big ? 1.6f : 1f) * i;
            _rings[i].Visible = _gone > behind;
            _rings[i].Transform = new Transform3D(Basis.FromScale(Vector3.One * (Wide * (1f - 0.16f * i))), Vector3.Back * behind);
        }
        _paint.SetShaderParameter("strong", Math.Clamp(1.15f - _gone / Furthest, 0f, 1f));
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsInstanceValid(owner) || !owner.IsInsideTree())
        {
            QueueFree();
            return;
        }
        var before = GlobalPosition;
        var next = before + _way * (Swift * (float)delta);
        var wall = owner.Bars(before, next);
        if (wall is { } bar) next = bar.Position - _way * 0.1f;
        _gone += next.DistanceTo(before);
        bool met = false;
        if (!ghost)
        {
            _hits += owner.Sweeps(before, next, Wide, big, _gone);
            met = big ? _hits > 0 || owner.Touches(before, next, 0.8f) : _hits > 2;
        }
        else if (big) met = owner.Touches(before, next, 0.8f);
        if (wheels && next.DistanceTo(goal) < 1.8f) met = true;
        GlobalPosition = next;
        Shapes();
        if (wall == null && !met && _gone < Furthest) return;
        if (!ghost && (wall != null || met)) owner.Ebbs(next, big);
        QueueFree();
    }
}
