using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed partial class BeetleEffects(GameAssets assets, GameEntry pack)
{
    internal const uint Booms = 440, Smokes = 441, Shocks = 442, Zaps = 443;
    private const string Boom = "FX_BEETLE_EXPLOSM", Smoke = "FX_BEETLE_SBMB", Zap = "FX_BEETLE_PLASMAHIT", Blade = "FX_BEETLE_BLADE", Charge = "FX_BEETLE_CHRGUP_BIG", Trail = "FX_BEETLE_MISSILETRAIL", Pulse = "FX_BEETLE_S_PULSE",
        Ripple = "FX_BSHOCKW", Beam = "FX_BEETLE_MULTIBEAM", Device = "BEETLE_DEVICE", Mine = "FX_BMINE";
    internal const float SmokeLasts = 9f;

    private GameEntry? Find(uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name));

    private GameEffect? Effect(string name)
    {
        if (GameEffect.Create(assets, Find(4, name), quiet: true) is not { } effect) return null;
        effect.Kept = true;
        return effect;
    }

    private Node3D? Model(string name) => Find(21, name) is { } entry ? assets.Build(entry, out _, out _, animate: false) : null;

    internal GameEffect? Bladed() => Effect(Blade);
    internal GameEffect? Charged() => Effect(Charge);
    internal GameEffect? Trailed() => Effect(Trail);
    internal GameEffect? Pulsed() => Effect(Pulse);
    internal Node3D? Thrown() => Model(Device);
    internal Node3D? Laid() => Model(Mine);

    internal Node3D? Beamed()
    {
        if (Model(Beam) is not { } beam) return null;
        foreach (var part in Parts(beam)) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        beam.Visible = false;
        return beam;
    }

    private static IEnumerable<MeshInstance3D> Parts(Node root) => root.FindChildren("*", nameof(MeshInstance3D), true, false).Append(root).OfType<MeshInstance3D>();

    private void Flash(Node world, string name, Vector3 at, float lasts, float size = 1f)
    {
        if (GameEffect.Create(assets, Find(4, name), quiet: true) is not { } effect) return;
        world.AddChild(effect);
        effect.Left = lasts;
        effect.GlobalPosition = at;
        if (size != 1f) (effect.Size, effect.Scale) = (size, Vector3.One * size);
    }

    internal void Show(Node world, uint what, Vector3 at)
    {
        switch (what)
        {
            case Booms: Flash(world, Boom, at, 3f, 1.6f); break;
            case Smokes: Flash(world, Smoke, at, SmokeLasts); break;
            case Zaps: Flash(world, Zap, at, 1f); break;
            case Shocks:
                for (int i = 0; i < 3; ++i)
                    if (Model(Ripple) is { } model)
                    {
                        var ring = new Ring(0.1f * i);
                        ring.Wear(model);
                        world.AddChild(ring);
                        ring.GlobalPosition = at;
                    }
                break;
        }
    }

    private sealed partial class Ring(float wait) : Node3D
    {
        private const float Grows = 0.35f, Fades = 0.15f, Small = 0.1f, Wide = 7f;
        private readonly List<ShaderMaterial> _paint = [];
        private float _time = -wait;

        internal void Wear(Node3D model)
        {
            AddChild(model);
            Visible = false;
            foreach (var part in Parts(model))
            {
                part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                for (int i = 0; i < part.Mesh.GetSurfaceCount(); ++i)
                {
                    if (part.GetActiveMaterial(i)?.Duplicate() is not ShaderMaterial paint) continue;
                    part.SetSurfaceOverrideMaterial(i, paint);
                    _paint.Add(paint);
                }
            }
        }

        public override void _Process(double delta)
        {
            _time += (float)delta;
            if (_time < 0f) return;
            if (_time >= Grows + Fades)
            {
                QueueFree();
                return;
            }
            Visible = true;
            Scale = Vector3.One * Mathf.Lerp(Small, Wide, MathF.Min(1f, _time / Grows));
            foreach (var paint in _paint) paint.SetShaderParameter("opacity", _time < Grows ? 1f : 1f - (_time - Grows) / Fades);
        }
    }
}
