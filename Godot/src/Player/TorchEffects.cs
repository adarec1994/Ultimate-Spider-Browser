using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed class TorchEffects(GameAssets assets)
{
    internal const uint Hits = 600, Swipes = 601, Booms = 602, Jumps = 603, Stomps = 604, Comets = 605, Novas = 606, Puffs = 607, Trails = 608, Whirls = 609;
    private static readonly string[] Home = [HeroRole.Torch.Pack, "PK_LM_STORM_RACES"], Fires = ["PK_LM_STORM_RACES"], Goblins = ["CH_VWR_GREEN_GOBLIN", "PK_S07_GG_VS_SPIDEY"], Skins = ["CITY_SKINHEAD_GANG", "CITY_SKINHEAD_BOSS"], Mercs = ["CITY_FTB_GANG", "CITY_MERC_GANG"];
    private readonly Dictionary<string, GameEntry?> _known = [];

    private GameEntry? Find(string[] packs, string name)
    {
        if (_known.TryGetValue(name, out var known)) return known;
        foreach (string pack in packs)
            if (assets.TryGet($"game://packs/pc/{pack}.PCPACK", out var held) && held.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(name)) is { } entry) return _known[name] = entry;
        return _known[name] = null;
    }

    private GameEffect? Held(string[] packs, string name, float size = 1f)
    {
        if (GameEffect.Create(assets, Find(packs, name), quiet: true) is not { } effect) return null;
        effect.Kept = true;
        effect.ProcessMode = Node.ProcessModeEnum.Pausable;
        if (size != 1f) (effect.Size, effect.Scale) = (size, Vector3.One * size);
        return effect;
    }

    internal GameEffect? Flame(bool head) => Held(Home, head ? "FX_FLAME_ONHEAD" : "FX_FLAME_ON");
    internal GameEffect? Tail(bool head) => Held(Home, head ? "FX_JSTORM_HEAD" : "FX_JSTORM_TRAIL");
    internal GameEffect? Ball(float size = 1f) => Held(Fires, "FX_GG_FIREBALL_SMOKELESS", size) ?? Held(Goblins, "FX_GG_FIREBALL", size);
    internal GameEffect? Handful() => Held(Goblins, "FX_GG_FIREBALLCHRGUP", 0.8f);
    internal GameEffect? Jet() => Held(Skins, "FX_FLAMETHROWER", 1.6f);

    private void Flash(Node world, string[] packs, string name, Vector3 at, float lasts, float size = 1f)
    {
        if (GameEffect.Create(assets, Find(packs, name), quiet: true) is not { } effect) return;
        world.AddChild(effect);
        (effect.Left, effect.GlobalPosition) = (lasts, at);
        if (size != 1f) (effect.Size, effect.Scale) = (size, Vector3.One * size);
    }

    private void Burst(Node world, Vector3 at, float lasts, float size) => Flash(world, Skins, "FX_FLAMETHROWER_HITREACT", at, lasts, size);
    private void Boom(Node world, Vector3 at, float size, float lasts = 1.4f) => Flash(world, Mercs, "FX_EXPLO_AERIALSM", at, lasts, size);

    internal void Show(Node world, uint what, Vector3 at)
    {
        switch (what)
        {
            case Hits: Burst(world, at, 0.45f, 0.3f); break;
            case Swipes: Burst(world, at, 0.6f, 0.55f); break;
            case Booms: Boom(world, at, 0.6f); break;
            case Puffs: Burst(world, at, 0.7f, 0.7f); break;
            case Trails: Burst(world, at, 0.5f, 0.6f); break;
            case Whirls:
                Boom(world, at, 0.75f, 0.8f);
                Flash(world, Goblins, "FX_GG_FIREJUMP", at + Vector3.Down * 0.8f, 2f, 0.8f);
                break;
            case Jumps: Flash(world, Goblins, "FX_GG_FIREJUMP", at, 2.4f); break;
            case Stomps: Flash(world, Goblins, "FX_GG_FIRESTOMP", at, 2.6f); break;
            case Comets:
                Flash(world, Goblins, "FX_GG_FIRESTOMP", at, 2.6f, 1.15f);
                Flash(world, Goblins, "FX_GG_FIREJUMP", at, 2.4f, 1.1f);
                Boom(world, at + Vector3.Up, 0.7f, 0.5f);
                break;
            case Novas:
                Boom(world, at, 1.1f, 0.6f);
                Flash(world, Goblins, "FX_GG_FIREJUMP", at + Vector3.Down * 0.9f, 2.4f, 1.3f);
                for (int i = 0; i < 6; ++i)
                {
                    var (sin, cos) = MathF.SinCos(MathF.Tau * i / 6f);
                    Boom(world, at + new Vector3(cos, 0f, sin) * 6f, 0.7f, 0.7f);
                }
                break;
        }
    }
}

internal sealed partial class TorchFire(HumanTorch owner, Vector3 from, Vector3 way, IMark? mark, Vector3? goal = null) : Node3D
{
    private const float Swift = 46f, Turns = 2.2f, Lasts = 3f, Wide = 0.4f, Strong = 0.55f;
    private Vector3 _way = way.Normalized();
    private float _age;

    public override void _Ready()
    {
        (TopLevel, ProcessMode, GlobalPosition) = (true, ProcessModeEnum.Pausable, from);
        if (owner.Effects?.Ball(Strong) is { } flames) AddChild(flames);
        if (owner.Effects?.Tail(true) is { } tail)
        {
            AddChild(tail);
            tail.Basis = Basis.LookingAt(-_way, MathF.Abs(_way.Y) > 0.97f ? Vector3.Right : Vector3.Up);
        }
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta, step = Swift * dt;
        _age += dt;
        if (!IsInstanceValid(owner) || !owner.IsInsideTree())
        {
            QueueFree();
            return;
        }
        if (goal is { } there)
        {
            if (_age > Lasts || GlobalPosition.DistanceTo(there) <= step + 0.4f) QueueFree();
            else GlobalPosition += _way * step;
            return;
        }
        if (mark is { Around: true, Alive: true } && (mark.Place - GlobalPosition).Normalized() is var toward && !toward.IsZeroApprox())
        {
            float angle = _way.AngleTo(toward), most = Turns * dt;
            _way = angle <= most || angle < 1e-3f ? toward : angle > 1.4f ? _way : _way.Slerp(toward, most / angle).Normalized();
        }
        var next = GlobalPosition + _way * step;
        var met = owner.Meets(GlobalPosition, next + _way * 0.3f, Wide);
        if (met != null || _age > Lasts)
        {
            owner.Explodes((met ?? next) - _way * 0.25f);
            QueueFree();
            return;
        }
        GlobalPosition = next;
    }
}

internal sealed partial class TorchWhirl(HumanTorch owner, float lasts, float wide) : Node3D
{
    private const int Many = 4;
    private const float Turns = 10f;
    private readonly List<GameEffect> _balls = [];
    private float _age;

    public override void _Ready()
    {
        (TopLevel, ProcessMode) = (true, ProcessModeEnum.Pausable);
        for (int i = 0; i < Many; ++i)
        {
            if (owner.Effects?.Ball(0.9f) is { } ball)
            {
                AddChild(ball);
                _balls.Add(ball);
            }
        }
        Places();
    }

    private void Places()
    {
        GlobalPosition = owner.Heart;
        float share = Math.Clamp(_age / 0.25f, 0.2f, 1f);
        for (int i = 0; i < _balls.Count; ++i)
        {
            var (sin, cos) = MathF.SinCos(_age * Turns + MathF.Tau * i / _balls.Count);
            _balls[i].Position = new Vector3(cos * wide * share, MathF.Sin(_age * 6f + i * 1.7f) * 0.6f, -sin * wide * share);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        _age += (float)delta;
        if (_age > lasts || !IsInstanceValid(owner) || !owner.IsInsideTree() || owner.Down)
        {
            QueueFree();
            return;
        }
        Places();
    }
}
