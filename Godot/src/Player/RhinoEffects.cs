using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal partial class RhinoEffects
{
    internal const uint Treads = 300, Gallops = 301, Lands = 302, Pounds = 303, Punches = 304, Dashes = 305, Falls = 306, Walls = 307, Squibs = 308, Rings = 320, Cracks = 340;
    internal const int Bearings = 36, Sizes = 10;

    protected readonly record struct Piece(string Name, float Size = 1f, float Ahead = 0f, float Down = 0f, float Lasts = 0f);

    protected virtual Dictionary<uint, Piece[]> Parts => Own;

    private static readonly Dictionary<uint, Piece[]> Own = new()
    {
        [Treads] = [new("FX_RHINO_FTSTEP", Ahead: 0.25f)], [Gallops] = [new("FX_RHINO_CHRGSHOCKWV", Down: 0.35f)], [Lands] = [new("FX_RHINO_FTSTEP", 1.6f, 0.1f)],
        [Pounds] = [new("FX_RHINO_GPOUND", Down: 0.1f), new("FX_CONCRETEHIT_MED")], [Punches] = [new("FX_RHINO_CHRGPUNCH", 1.5f), new("FX_RHINO_GPOUND", Down: 0.1f)], [Dashes] = [new("FX_RHINO_TELEPUNCH", Lasts: 0.22f)],
        [Falls] = [new("FX_RHINO_FALLBACK")], [Walls] = [new("FX_CONCRETEHIT_LG")], [Squibs] = [new("FX_RHINO_FTSTOMP")]
    };

    protected const string Dent = "FX_DECAL_LAND";
    private const string Wave = "FX_POUND_WAVE", Bed = "FX_DECAL_RHINOFALL", Crack = "CREVICE_DECAL";
    private const int Most = 30;
    private readonly GameAssets _assets;
    private readonly Dictionary<string, GameEntry> _found = [];
    private readonly Dictionary<string, (Node3D Model, float Wide)> _models = [];
    private readonly List<Fading> _marks = [];

    internal RhinoEffects(GameAssets assets, GameEntry pack)
    {
        _assets = assets;
        foreach (string name in Parts.Values.SelectMany(p => p).Select(p => p.Name).Distinct())
            if (pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(name)) is { } entry) _found[name] = entry;
        foreach (string name in new[] { Wave, Dent, Bed, Crack })
            if (pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(name)) is { } entry) _found[name] = entry;
    }

    private sealed partial class Fading(float lasts, float grows, Vector3 most) : Node3D
    {
        private readonly List<ShaderMaterial> _paint = [];
        private float _time;
        internal float Wait { get; init; }

        internal void Wear(Node model)
        {
            AddChild(model);
            foreach (var part in model.FindChildren("*", nameof(MeshInstance3D), true, false).Append(model).OfType<MeshInstance3D>())
            {
                part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                for (int i = 0; i < part.Mesh.GetSurfaceCount(); ++i)
                {
                    if ((part.GetSurfaceOverrideMaterial(i) ?? part.Mesh.SurfaceGetMaterial(i))?.Duplicate() is not ShaderMaterial paint) continue;
                    part.SetSurfaceOverrideMaterial(i, paint);
                    _paint.Add(paint);
                }
            }
            Visible = Wait <= 0f;
        }

        public override void _Process(double delta)
        {
            _time += (float)delta;
            float time = _time - Wait;
            if (time < 0f) return;
            if (time >= lasts)
            {
                QueueFree();
                return;
            }
            Visible = true;
            if (grows > 0f) Scale = (0.1f * Vector3.One).Lerp(most, MathF.Min(1f, time / grows));
            float spent = time / lasts, left = grows > 0f ? 1f - Math.Clamp((time - 0.5f * grows) / MathF.Max(0.01f, lasts - 0.5f * grows), 0f, 1f) : 1f - spent * spent * spent * spent;
            foreach (var paint in _paint) paint.SetShaderParameter("opacity", left);
        }
    }

    private (Node3D Model, float Wide)? Model(string name)
    {
        if (_models.TryGetValue(name, out var known)) return known;
        if (!_found.TryGetValue(name, out var entry)) return null;
        var node = _assets.Build(entry, out var bounds, out _, animate: false);
        return _models[name] = (node, MathF.Max(0.1f, new Vector2(bounds.Size.X, bounds.Size.Z).Length() * 0.35f));
    }

    internal void Show(Node world, uint what, Vector3 at, Func<Vector3, Hit?>? ground = null)
    {
        if (what >= Cracks && what < Cracks + Bearings)
        {
            Stamps(world, Crack, at, Vector3.Forward.Rotated(Vector3.Up, Mathf.Tau * (what - Cracks) / Bearings), 20f, ground);
            return;
        }
        if (what >= Rings && what < Rings + Sizes)
        {
            Ring(world, at, 2f + (what - Rings));
            return;
        }
        if (!Parts.TryGetValue(what, out var pieces)) return;
        foreach (var piece in pieces)
        {
            if (!_found.TryGetValue(piece.Name, out var entry) || GameEffect.Create(_assets, entry, quiet: true) is not { } effect) continue;
            world.AddChild(effect);
            effect.Left = 6f;
            effect.GlobalPosition = at + Vector3.Down * piece.Down;
            if (piece.Ahead > 0f) effect.PreRoll(piece.Ahead);
            if (piece.Size != 1f) (effect.Size, effect.Scale) = (piece.Size, Vector3.One * piece.Size);
            if (piece.Lasts > 0f) world.GetTree().CreateTimer(piece.Lasts, false).Timeout += () =>
            {
                if (GodotObject.IsInstanceValid(effect)) effect.Emitting = false;
            };
        }
        if (what is Pounds or Punches) Stamps(world, Dent, at, Vector3.Forward.Rotated(Vector3.Up, GD.Randf() * Mathf.Tau), 30f, ground);
        else if (what == Falls) Stamps(world, Bed, at, Vector3.Forward.Rotated(Vector3.Up, GD.Randf() * Mathf.Tau), 30f, ground);
    }

    private void Ring(Node world, Vector3 at, float wide)
    {
        const int Many = 5;
        if (Model(Wave) is not var (model, own)) return;
        float size = wide / own;
        for (int i = 0; i < Many; ++i)
        {
            var ring = new Fading(0.5f, 0.25f, new Vector3(size, size * 0.45f, size)) { Wait = 0.066f * i };
            ring.Wear(model.Duplicate());
            world.AddChild(ring);
            ring.GlobalPosition = at + Vector3.Up * 0.1f;
            ring.Rotation = new Vector3(0f, 0.1746f * i, 0f);
        }
    }

    private void Stamps(Node world, string name, Vector3 at, Vector3 along, float life, Func<Vector3, Hit?>? ground)
    {
        if (Model(name) is not var (model, wide) || ground?.Invoke(at) is not { } hit || hit.Normal.Y < 0.7f) return;
        var side = hit.Normal.Cross(-along).Normalized();
        var back = side.Cross(hit.Normal).Normalized();
        _marks.RemoveAll(m => !GodotObject.IsInstanceValid(m) || m.IsQueuedForDeletion());
        if (name != Crack && _marks.Exists(m => m.GlobalPosition.DistanceTo(hit.Position) < 0.5f * wide)) return;
        for (int i = 0; i < 4; ++i)
        {
            var corner = hit.Position + 0.7f * wide * ((i & 1) == 0 ? side : -side) + 0.7f * wide * ((i & 2) == 0 ? back : -back);
            if (ground(corner) is not { } near || near.Normal.Dot(hit.Normal) < 0.95f || MathF.Abs((near.Position - hit.Position).Dot(hit.Normal)) > 0.12f) return;
        }
        if (_marks.Count >= Most)
        {
            _marks[0].QueueFree();
            _marks.RemoveAt(0);
        }
        var mark = new Fading(life, 0f, Vector3.One);
        mark.Wear(model.Duplicate());
        world.AddChild(mark);
        mark.GlobalTransform = new Transform3D(new Basis(side, hit.Normal, back), hit.Position + hit.Normal * (0.012f + 0.001f * (_marks.Count % 8)));
        _marks.Add(mark);
    }
}
