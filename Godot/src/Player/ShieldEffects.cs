using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed class ShieldEffects(GameAssets assets)
{
    internal const uint Booms = 595, Bursts = 596;
    private const string Mercs = "CITY_MERC_GANG";
    private static readonly string[] Blasts = [HeroRole.Agent.Pack, "PK_V09_GREAT_ESCAPE"], Fires = ["V09_EXTRA_PACK", "PK_V09_GREAT_ESCAPE"];
    private const float Slim = 0.2f;

    private GameEntry? Find(IEnumerable<string> packs, uint type, string name)
    {
        foreach (string pack in packs)
            if (assets.TryGet($"game://packs/pc/{pack}.PCPACK", out var held) && held.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) is { } entry) return entry;
        return null;
    }

    internal Node3D? Grenade() => Find([Mercs, "CITY_SRK_GANG"], 21, "SABLE_MERCGRENADE") is { } entry ? assets.Build(entry, out _, out _, animate: false) : null;

    internal GameEffect? Flame(float slim = Slim)
    {
        if (GameEffect.Create(assets, Find(Fires, 4, "FX_MISSILETRAIL"), quiet: true) is not { } flame) return null;
        (flame.Size, flame.Scale) = (slim, Vector3.One * slim);
        flame.Kept = true;
        flame.ProcessMode = Node.ProcessModeEnum.Pausable;
        return flame;
    }

    private void Flash(Node world, string[] packs, string name, Vector3 at, float lasts, float size)
    {
        if (GameEffect.Create(assets, Find(packs, 4, name), quiet: true) is not { } boom) return;
        world.AddChild(boom);
        (boom.Left, boom.GlobalPosition) = (lasts, at);
        (boom.Size, boom.Scale) = (size, Vector3.One * size);
    }

    internal void Show(Node world, uint what, Vector3 at)
    {
        if (what == Booms) Flash(world, [Mercs, "CITY_FTB_GANG"], "FX_EXPLO_AERIALSM", at, 1.6f, 1f);
        else if (what == Bursts)
        {
            for (int i = 0; i < 5; ++i)
            {
                float turn = MathF.Tau * i / 5f;
                Flash(world, [Mercs, "CITY_FTB_GANG"], "FX_EXPLO_AERIALSM", at + new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)) * 1.9f, 1.2f, 0.5f);
            }
        }
    }
}

internal sealed partial class ShieldGrenade(ShieldAgent owner, Vector3 from, Vector3 goal, bool ghost = false) : Node3D
{
    internal const float Swift = 42f;
    private const float Falls = 9.8f, Lasts = 3f;
    private Vector3 _speed;
    private float _age;
    private Node3D? _shell;

    public override void _Ready()
    {
        TopLevel = true;
        ProcessMode = ProcessModeEnum.Pausable;
        GlobalPosition = from;
        float time = MathF.Max(0.05f, from.DistanceTo(goal) / Swift);
        _speed = (goal - from) / time + Vector3.Up * (0.5f * Falls * time);
        if ((_shell = owner.Effects?.Grenade()) is { } shell) AddChild(shell);
        AddChild(new BladeTrail(this, 0.16f));
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if (!IsInstanceValid(owner) || !owner.IsInsideTree())
        {
            QueueFree();
            return;
        }
        _speed += Vector3.Down * (Falls * dt);
        var next = GlobalPosition + _speed * dt;
        var met = ghost ? owner.Bars(GlobalPosition, next)?.Position : owner.Meets(GlobalPosition, next + _speed.Normalized() * 0.15f);
        if (met != null || _age > Lasts)
        {
            if (!ghost) owner.Explodes((met ?? next) - _speed.Normalized() * 0.2f);
            QueueFree();
            return;
        }
        GlobalPosition = next;
        _shell?.RotateObjectLocal(Vector3.Right, 14f * dt);
    }
}
