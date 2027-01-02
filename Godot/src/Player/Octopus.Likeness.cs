using Godot;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class Octopus
{
    private const uint Shown = 700, ShownLast = 715, TellsHook = 720, TellsLets = 724, TellsHolds = 725, TellsBeam = 726, TellsDark = 727, TellsSpin = 728, TellsStill = 729;
    private static readonly string[] Sights = ["hit1", "hit2", "bighit", "stomp1", "stomp2", "gust", "sparks", "muzzle", "dust", "puff"];
    private StormFx? _shines, _whirls;
    private ClawBeam? _right, _left;
    private Vector3 _farHeld;
    private float _farHolds, _beamed;
    public int Learnt { get; private set; }

    private void Tell(uint what, Vector3 at)
    {
        if (Afar == null && IsInsideTree()) City?.Life?.Flash(Impacts, what, at);
    }

    private static string One(string sight, int many) => sight + GD.RandRange(1, many);
    private Vector3 Floor(Vector3 at) => Ray(at + Up * 1.2f, at - Up * 7f, BoxWorld.Solid) is { } ground ? ground.Position + Up * 0.05f : at - Up * 0.9f;

    private void Shines(string sight, Vector3 at, float size)
    {
        Makes(sight, at, size);
        int which = Array.IndexOf(Sights, sight);
        if (which >= 0) Tell(Shown + (uint)which, at);
    }

    private void Makes(string sight, Vector3 at, float size)
    {
        bool dusty = sight is "dust" or "puff";
        if ((dusty ? StormFx.Make(sight) : StormFx.Make(sight, OctopusData.Effects)) is not { } made || GetParent() is not { } world) return;
        made.Size = size;
        world.AddChild(made);
        made.GlobalTransform = new Transform3D(Basis.LookingAt(Onward, Up), at);
    }

    private void Dusts(Vector3 at, float size, bool hard) => Shines(hard ? "dust" : "puff", at, size);

    private void Beam(bool on)
    {
        if (!on)
        {
            if (_shines is { } glint && IsInstanceValid(glint)) glint.Fades();
            if (_right is { } one && IsInstanceValid(one)) one.QueueFree();
            if (_left is { } two && IsInstanceValid(two)) two.QueueFree();
            (_shines, _right, _left) = (null, null, null);
            return;
        }
        if (_right != null || GetParent() is not { } world) return;
        world.AddChild(_right = new ClawBeam(() => Claw(UpperRight) + (_goal - Claw(UpperRight)).Normalized() * 0.35f, () => _goal));
        world.AddChild(_left = new ClawBeam(() => Claw(UpperLeft) + (_goal - Claw(UpperLeft)).Normalized() * 0.35f, () => _goal));
    }

    private void Spins(bool on)
    {
        if (on == _spins) return;
        _spins = on;
        Tell(on ? TellsSpin : TellsStill, Middle);
        if (!on)
        {
            if (_whirls is { } old && IsInstanceValid(old)) old.Fades();
            _whirls = null;
            return;
        }
        if (StormFx.Make("spin", OctopusData.Effects) is not { } made || GetParent() is not { } world) return;
        made.Follows = () => new Transform3D(Basis.LookingAt(Onward, Up), Middle - Up * 0.2f);
        made.Size = 1.6f;
        world.AddChild(_whirls = made);
    }

    internal override void Shows(uint what, Vector3 at)
    {
        if (what is < Shown or > TellsStill)
        {
            base.Shows(what, at);
            return;
        }
        if (Afar == null) return;
        ++Learnt;
        switch (what)
        {
            case >= Shown and < ShownLast when what - Shown < Sights.Length:
                string sight = Sights[what - Shown];
                Makes(sight, at, sight switch { "bighit" => 0.7f, "stomp1" or "stomp2" => 1.3f, "gust" => 0.45f, "dust" => 1.5f, "puff" => 1.1f, _ => 0.4f });
                break;
            case TellsHook or TellsHook + 1: (_hookArm, _hook, _hookLeft) = ((int)(what - TellsHook), at, 1.5f); break;
            case TellsLets: _hookLeft = 0f; break;
            case TellsHolds: (_farHeld, _farHolds) = (_farHolds > 0f ? _farHeld.Lerp(at, 0.6f) : at, 0.25f); break;
            case TellsBeam:
                (_goal, _beamed) = (at, 0.35f);
                Beam(true);
                break;
            case TellsDark: _beamed = 0.01f; break;
            case TellsSpin: Spins(true); break;
            case TellsStill: Spins(false); break;
        }
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        _clock += dt;
        if (_beamed > 0f)
        {
            Braces_();
            if ((_beamed -= dt) <= 0f) Beam(false);
        }
        _tall = Motion.Selected.StartsWith(Named("tall"));
        Stands(dt);
        Bends(dt);
    }

    public override void _ExitTree()
    {
        Beam(false);
        if (_whirls is { } old && IsInstanceValid(old)) old.QueueFree();
        base._ExitTree();
    }
}

internal sealed partial class ClawBeam(Func<Vector3> from, Func<Vector3> to) : MeshInstance3D
{
    private static CylinderMesh? s_shape;
    private static ShaderMaterial? s_paint;

    public override void _Ready()
    {
        TopLevel = true;
        s_shape ??= new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 10, Rings = 1, CapTop = false, CapBottom = false };
        s_paint ??= new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
shader_type spatial;
render_mode unshaded, cull_back, shadows_disabled, fog_disabled;
void fragment() {
	float facing = abs(dot(NORMAL, VIEW));
	float pulse = 0.5 + 0.5 * sin(UV.y * 40.0 - TIME * 60.0);
	ALBEDO = facing > 0.72 ? vec3(1.0, 0.93, 0.88) : facing > 0.3 + 0.12 * pulse ? vec3(1.0, 0.16, 0.1) : vec3(0.42, 0.01, 0.02);
}
"""
            }
        };
        (Mesh, MaterialOverride, CastShadow, PhysicsInterpolationMode) = (s_shape, s_paint, ShadowCastingSetting.Off, PhysicsInterpolationModeEnum.Off);
        Lays();
    }

    public override void _Process(double delta) => Lays();

    private void Lays()
    {
        Vector3 a = from(), b = to(), way = b - a;
        float far = MathF.Max(0.05f, way.Length()), wide = 0.055f + 0.018f * GD.Randf();
        var y = way / far;
        var x = y.Cross(MathF.Abs(y.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized();
        GlobalTransform = new Transform3D(new Basis(x * wide, way, x.Cross(y) * wide), (a + b) * 0.5f);
    }
}
