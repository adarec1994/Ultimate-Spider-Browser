using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed partial class Waterfront : Node3D
{
    private const float Sight = 150f, Every = 0.25f, Shining = 2.5f, Dark = 0.5f, Fading = 19f / 30f, Dimmest = 0.0975f;
    private const int Narrow = 16, Wide = 14;

    private sealed class Spot(GameEntry entry, Transform3D pose, bool tinted)
    {
        public readonly GameEntry Entry = entry;
        public readonly Transform3D Pose = pose;
        public readonly bool Tinted = tinted;
        public GameEffect? Shown;
    }

    private static readonly (string Pack, Vector3[] Lamps, Vector3[] Stacks, Vector3[] Lights)[] Bridge =
    [
        ("II", [new(-260.244f, 107.748f, -182.079f), new(-260.244f, 107.748f, -165.555f), new(-342.309f, 121.814f, -182.079f), new(-342.309f, 121.814f, -165.555f)], [],
            [new(-342.3f, 121.81f, -173.83f), new(-260.31f, 107.83f, -173.83f)]),
        ("IJ", [new(-536.08f, 107.732f, -165.263f), new(-536.08f, 107.732f, -181.828f), new(-454.015f, 121.814f, -181.828f), new(-454.015f, 121.814f, -165.263f)],
            [new(-545.64f, 62f, -273.11f), new(-510.55f, 62f, -273.11f)],
            [new(-454.17f, 121.39f, -175.38f), new(-536.44f, 107.63f, -175.38f)])
    ];

    private readonly List<Spot> _spots = [];
    private readonly List<Node3D> _lamps = [];
    private readonly List<ShaderMaterial> _glass = [];
    private GameAssets _assets = null!;
    private CityWorld _city = null!;
    private float _wait, _beat;

    public int Spots => _spots.Count;
    public int Shown => _spots.Count(s => s.Shown != null);
    public int Lamps => _lamps.Count;
    public Vector3[] Places => [.. _spots.Select(s => s.Pose.Origin)];

    public static Waterfront Create(CityWorld city, GameAssets assets, WorldIndex world)
    {
        var made = new Waterfront { Name = "Waterfront", _assets = assets, _city = city };
        var marks = new Dictionary<uint, Transform3D>();
        foreach (var (name, pose, _) in world.Marks) marks.TryAdd(name, pose);
        GameEntry? Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : null;
        GameEntry? Find(GameEntry pack, uint type, string name)
        {
            uint hash = GameAssets.Hash(name);
            return pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == hash);
        }
        foreach (string district in world.Regions.Select(r => r.Zone).Where(z => z.Length == 2).Distinct())
        {
            if (Pack(district) is not { } pack || Find(pack, 4, "fx_shorebreak") is not { } narrow || Find(pack, 4, "fx_shorebreak_wide") is not { } wide) continue;
            void Line(string name, int count, GameEntry entry)
            {
                for (int i = 1; i <= count; ++i)
                    if (marks.TryGetValue(GameAssets.Hash($"{name}{i:00}"), out var pose))
                        made._spots.Add(new Spot(entry, new Transform3D(Basis.LookingAt(-pose.Basis.Z, Vector3.Up), pose.Origin), true));
            }
            Line($"{district}_FX_SHORELINE", Narrow, narrow);
            Line($"{district}_FX_SHORELINE_b", Wide, wide);
        }
        foreach (var (name, lamps, stacks, lights) in Bridge)
        {
            if (Pack(name) is not { } pack) continue;
            if (Find(pack, 4, "fx_smokestack") is { } smoke)
                foreach (var at in stacks) made._spots.Add(new Spot(smoke, new Transform3D(Basis.Identity, GameSpace.ToGodot(at)), false));
            foreach (var at in lights)
            {
                var light = new Node3D { Name = "Light", Position = GameSpace.ToGodot(at) };
                made.AddChild(light, true);
                LampHolder.Hang(light, Find(pack, 4, "fx_bridgelight"));
            }
            if (Find(pack, 21, "ii_torchtop_glow") is not { } glow) continue;
            foreach (var at in lamps)
            {
                var lamp = assets.Whole(glow);
                lamp.Position = GameSpace.ToGodot(at);
                made.AddChild(lamp);
                made._lamps.Add(lamp);
                foreach (var part in lamp.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
                    for (int i = 0; part.Mesh is { } mesh && i < mesh.GetSurfaceCount(); ++i)
                    {
                        if (part.GetActiveMaterial(i) is not ShaderMaterial shared) continue;
                        var own = (ShaderMaterial)shared.Duplicate();
                        part.SetSurfaceOverrideMaterial(i, own);
                        made._glass.Add(own);
                    }
            }
        }
        return made;
    }

    internal static Color Water(CityWorld.SkyType sky) => sky switch
    {
        CityWorld.SkyType.Night => new Color(0.55f, 0.7f, 0.55f),
        CityWorld.SkyType.Rainy => new Color(0.5f, 0.6f, 0.6f),
        CityWorld.SkyType.Sunset => new Color(0.25f, 0.64f, 1f),
        _ => Colors.White
    };

    public override void _Process(double delta)
    {
        Blink((float)delta);
        if ((_wait -= (float)delta) > 0f || GetViewport().GetCamera3D() is not { } camera) return;
        _wait = Every;
        var eye = camera.GlobalPosition;
        var tint = Water(_city.Sky);
        foreach (var spot in _spots)
        {
            bool near = eye.DistanceSquaredTo(spot.Pose.Origin) < Sight * Sight;
            if (near && spot.Shown == null && GameEffect.Create(_assets, spot.Entry, quiet: true) is { } effect)
            {
                effect.Kept = true;
                AddChild(effect);
                effect.GlobalTransform = spot.Pose;
                spot.Shown = effect;
            }
            else if (!near && spot.Shown is { } gone)
            {
                gone.QueueFree();
                spot.Shown = null;
            }
            if (spot is { Tinted: true, Shown: { } shown }) shown.Tint = tint;
        }
    }

    private void Blink(float delta)
    {
        if (_lamps.Count == 0) return;
        _beat = (_beat + delta) % (Shining + Fading + Dark);
        bool lit = _beat < Shining + Fading;
        foreach (var lamp in _lamps) lamp.Visible = lit;
        if (!lit) return;
        float alpha = _beat < Shining ? 1f : Mathf.Lerp(1f, Dimmest, (_beat - Shining) / Fading);
        foreach (var glass in _glass) glass.SetShaderParameter("render_color", new Color(1f, 1f, 1f, alpha));
    }
}
