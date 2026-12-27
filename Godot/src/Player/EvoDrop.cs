using Godot;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

internal sealed partial class EvoDrop : Node3D
{
    private const float Lasts = 45f, Fades = 4f, Pulls = 5f, Touch = 0.75f, Wait = 0.45f, Size = 0.17f;
    private const int Each = 6, Most = 8;
    private static Mesh? s_shape;
    private static Shader? s_skin;
    private static ShaderMaterial? s_ink;
    private AgentVenom _hero = null!;
    private MeshInstance3D _blob = null!;
    private Vector3 _speed;
    private float _age, _floor, _turn;
    private int _worth;
    private bool _called;

    private const string Skin = """
        shader_type spatial;
        render_mode unshaded;
        uniform vec3 dark;
        uniform vec3 bright;
        uniform vec3 rim;
        void vertex() {
            float wave = sin(VERTEX.y * 21.0 + TIME * 7.0 + NODE_POSITION_WORLD.x * 3.0) + sin(VERTEX.x * 17.0 - TIME * 5.0 + NODE_POSITION_WORLD.z * 3.0);
            VERTEX += NORMAL * wave * 0.022;
        }
        void fragment() {
            float face = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
            float lit = dot(NORMAL, normalize(vec3(-0.45, 0.75, 0.5)));
            vec3 tone = lit > 0.35 ? bright : dark;
            if (lit > 0.88) tone = mix(rim, vec3(1.0), 0.6);
            if (face < 0.42) tone = rim;
            ALBEDO = OUTPUT_IS_SRGB ? tone : pow(tone, vec3(2.2));
        }
        """;
    private const string Ink = """
        shader_type spatial;
        render_mode unshaded, cull_front;
        void vertex() { VERTEX += NORMAL * 0.032; }
        void fragment() { ALBEDO = vec3(0.0); }
        """;

    private static void Shape() => s_shape ??= Blob(Size, new Color(0.15f, 0.03f, 0.24f), new Color(0.42f, 0.13f, 0.62f), new Color(0.72f, 0.28f, 0.98f));

    internal static Mesh Blob(float size, Color dark, Color lit, Color rim)
    {
        s_skin ??= new Shader { Code = Skin };
        s_ink ??= new ShaderMaterial { Shader = new Shader { Code = Ink } };
        var look = new ShaderMaterial { Shader = s_skin, NextPass = s_ink };
        look.SetShaderParameter("dark", new Vector3(dark.R, dark.G, dark.B));
        look.SetShaderParameter("bright", new Vector3(lit.R, lit.G, lit.B));
        look.SetShaderParameter("rim", new Vector3(rim.R, rim.G, rim.B));
        return new SphereMesh { Radius = size, Height = 2f * size, RadialSegments = 14, Rings = 8, Material = look };
    }

    internal static void Spill(CityWorld city, AgentVenom hero, Vector3 at, int worth)
    {
        Shape();
        int count = Math.Clamp((worth + Each - 1) / Each, 1, Most);
        var ground = hero.Ray(at + Vector3.Up * 0.6f, at + Vector3.Down * 30f, BoxWorld.Solid);
        float floor = (ground?.Position.Y ?? at.Y) + Size * 1.5f, start = GD.Randf() * Mathf.Tau;
        for (int i = 0; i < count; ++i)
        {
            float turn = start + i * Mathf.Tau / count;
            var drop = new EvoDrop
            {
                Name = "Evo", _hero = hero, _worth = worth / count + (i < worth % count ? 1 : 0), _floor = floor, _turn = turn,
                _speed = new Vector3(MathF.Cos(turn) * (1.4f + GD.Randf()), 4.2f + 1.6f * GD.Randf(), MathF.Sin(turn) * (1.4f + GD.Randf()))
            };
            drop._blob = new MeshInstance3D { Mesh = s_shape, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            drop.AddChild(drop._blob);
            city.AddChild(drop);
            drop.GlobalPosition = new Vector3(at.X, MathF.Max(at.Y, floor), at.Z);
            drop.ResetPhysicsInterpolation();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if (!IsInstanceValid(_hero) || !_hero.IsInsideTree() || _age > Lasts)
        {
            QueueFree();
            return;
        }
        var goal = _hero.Core;
        var gap = goal - GlobalPosition;
        float far = gap.Length();
        _called |= _age > Wait && far < Pulls && !_hero.Down;
        if (_called)
        {
            _speed = _speed.Lerp(gap / MathF.Max(far, 0.01f) * (12f + _hero.Velocity.Length()), 1f - MathF.Exp(-9f * dt));
            GlobalPosition += _speed * dt;
            if (far < MathF.Max(Touch, _speed.Length() * dt * 1.5f))
            {
                _hero.GainEvo(_worth);
                QueueFree();
                return;
            }
        }
        else
        {
            var at = GlobalPosition + _speed * dt;
            _speed += Vector3.Down * (13f * dt);
            if (at.Y <= _floor)
            {
                at.Y = _floor;
                _speed = _speed.Y < -1.2f ? new Vector3(_speed.X * 0.5f, -_speed.Y * 0.4f, _speed.Z * 0.5f) : Vector3.Zero;
            }
            GlobalPosition = at;
        }
        float fade = Math.Clamp((Lasts - _age) / Fades, 0f, 1f), beat = 0.08f * MathF.Sin(_age * 6f + _turn);
        _blob.Scale = new Vector3(1f - beat, 1f + beat, 1f - beat) * Math.Clamp(_age * 8f, 0.05f, 1f) * fade;
    }
}
