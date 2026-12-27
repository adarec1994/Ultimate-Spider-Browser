using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed partial class Debris : Node3D
{
    private const float RestTime = 0.5f, RestSpeed = 0.1225f, MostSpin = 20f, Lies = 0.5f, FadeTime = 1.5f, Longest = 20f;
    private static readonly PhysicsMaterial Scrap = new() { Friction = 2f };
    private static readonly Dictionary<Shader, Shader> Fades = [];

    internal enum End { Stays, Goes, Fades }

    internal readonly record struct Burst(Vector3 Speed, float Scatter, float Time)
    {
        internal static Burst Read(byte[] data, int record)
        {
            float Real(int at) => BitConverter.ToSingle(data, record + at);
            return new(GameSpace.ToGodot(new Vector3(Real(220), Real(224), Real(228))), Real(232), Real(236));
        }
    }

    internal sealed record Kit(List<(ArrayMesh Mesh, Transform3D Pose)> Pieces, End End);

    private readonly List<RigidBody3D> _pieces = [];
    private readonly List<ShaderMaterial> _paint = [];
    private End _end;
    private float _time, _most, _rest;
    private bool _down, _settled;

    internal static Kit KitOf(GameAssets assets, GameEntry model)
    {
        List<(ArrayMesh, Transform3D)> pieces = [.. Traffic.CarModel.Pieces(assets, model).Select(p => (p.Mesh, p.Pose))];
        try
        {
            if (pieces.Count == 0) pieces.Add((new PcmReader(model, assets).ReadMesh(), Transform3D.Identity));
        }
        catch (InvalidDataException) { }
        return new Kit(pieces, EndOf(assets, model));
    }

    private static End EndOf(GameAssets assets, GameEntry model)
    {
        const uint Script = 15;
        if (assets.Find(model, 4, model.Hash) is not { } entity) return End.Stays;
        byte[] data = entity.ReadBytes(1 << 20);
        for (int at = 0; at <= data.Length - 8; at += 4)
            if (BitConverter.ToUInt32(data, at + 4) == Script && BitConverter.ToUInt32(data, at) is > 0xFFFF and var name && assets.Mount.HashNames.ContainsKey(name))
                return name == GameAssets.Hash("OBJECT_FADE_AWAY") ? End.Fades : End.Goes;
        return End.Stays;
    }

    internal IReadOnlyList<RigidBody3D> Flying => _down ? [] : _pieces;
    internal float Left => _most - _time;

    internal static Debris Of(Kit kit, Transform3D pose, Burst burst, Random random)
    {
        var heap = new Debris { Name = "Debris", TopLevel = true, _end = kit.End, _most = burst.Time < 0f ? Longest : burst.Time };
        float Swing() => (2f * random.NextSingle() - 1f) * burst.Scatter;
        foreach (var (mesh, part) in kit.Pieces)
        {
            var bounds = mesh.GetAabb();
            var piece = new RigidBody3D
            {
                CollisionLayer = 0, CollisionMask = BoxWorld.Solid | BoxWorld.Made, Mass = Math.Max(5f, bounds.Volume * 60f), PhysicsMaterialOverride = Scrap,
                LinearDamp = 0f, AngularDamp = 0f, LinearDampMode = RigidBody3D.DampMode.Replace, AngularDampMode = RigidBody3D.DampMode.Replace,
                ContactMonitor = true, MaxContactsReported = 1
            };
            piece.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = bounds.Size.Clamp(Vector3.One * 0.1f, Vector3.One * 6f) * 0.85f } });
            piece.AddChild(new MeshInstance3D { Mesh = mesh, Position = -bounds.GetCenter() });
            heap.AddChild(piece);
            piece.Transform = pose * part * new Transform3D(Basis.Identity, bounds.GetCenter());
            piece.LinearVelocity = burst.Speed + new Vector3(Swing(), Swing(), Swing());
            piece.AngularVelocity = new Vector3(Swing(), Swing(), Swing()).LimitLength(MostSpin);
            heap._pieces.Add(piece);
        }
        return heap;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _time += dt;
        if (_settled)
        {
            float gone = (_time - Lies) / FadeTime;
            foreach (var paint in _paint) paint.SetShaderParameter("opacity", Math.Clamp(1f - gone, 0f, 1f));
            if (gone >= 1f) QueueFree();
            return;
        }
        _rest = _pieces.All(p => p.LinearVelocity.LengthSquared() + p.AngularVelocity.LengthSquared() <= RestSpeed) ? _rest + dt : 0f;
        if (_rest >= RestTime || _time >= _most) Stop();
    }

    internal void Stop()
    {
        if (_down) return;
        _down = true;
        if (_end == End.Goes)
        {
            QueueFree();
            return;
        }
        foreach (var piece in _pieces) piece.Freeze = true;
        if (_end == End.Stays)
        {
            SetPhysicsProcess(false);
            return;
        }
        (_settled, _time) = (true, 0f);
        foreach (var shape in _pieces.SelectMany(p => p.GetChildren().OfType<MeshInstance3D>()))
            for (int k = 0; k < shape.Mesh.GetSurfaceCount(); ++k)
                if (shape.Mesh.SurfaceGetMaterial(k) is ShaderMaterial solid)
                {
                    var paint = Fading(solid);
                    shape.SetSurfaceOverrideMaterial(k, paint);
                    _paint.Add(paint);
                }
    }

    internal static ShaderMaterial Fading(ShaderMaterial solid)
    {
        if (!Fades.TryGetValue(solid.Shader, out var shader))
            Fades[solid.Shader] = shader = new Shader
            {
                Code = solid.Shader.Code.Replace("render_mode ", "render_mode depth_draw_always, ").Replace("void fragment() {", "void fragment() {\n    ALPHA = opacity;")
            };
        var copy = (ShaderMaterial)solid.Duplicate();
        copy.Shader = shader;
        if (solid.RenderPriority < 0) copy.RenderPriority = solid.RenderPriority + 3;
        return copy;
    }
}
