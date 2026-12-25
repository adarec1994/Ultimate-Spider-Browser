using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class SteelCable : MeshInstance3D, IHeroWeb
{
    internal const float Flies = 150f;
    private const float Returns = 110f, Thick = 0.012f, PerMetre = 0.0012f, Wave = 0.35f, Coils = 1.4f;
    private const int Pieces = 24, Sides = 4;
    private enum Stage { In, Out, Bites, Back }

    private readonly ImmediateMesh _shape = new();
    private readonly Vector3[] _points = new Vector3[Pieces + 1];
    private readonly Vector3[,] _rim = new Vector3[2, Sides], _way = new Vector3[2, Sides];
    private Node3D _hook = null!;
    private Stage _stage;
    private Vector3 _target, _tip, _drift;
    private float _out;

    public Vector3 Grip => new(0f, 0f, 0f);
    public bool Taut => _stage == Stage.Bites;
    public Vector3 Tip => _tip;

    public override void _Ready()
    {
        GlobalTransform = Transform3D.Identity;
        Mesh = _shape;
        MaterialOverride = Steel(0.45f);
        AddChild(_hook = Hook());
        _hook.Hide();
    }

    private static StandardMaterial3D Steel(float rough) => new()
    {
        AlbedoColor = new Color(0.66f, 0.69f, 0.74f), Metallic = 0.35f, Roughness = rough, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        EmissionEnabled = true, Emission = new Color(0.2f, 0.21f, 0.23f)
    };

    private static Node3D Hook()
    {
        var hook = new Node3D { Name = "Hook", TopLevel = true };
        var steel = Steel(0.35f);
        void Rod(Vector3 from, Vector3 to, float thick)
        {
            var way = to - from;
            var rod = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = thick * 0.5f, BottomRadius = thick, Height = way.Length(), RadialSegments = 6, Rings = 1 }, MaterialOverride = steel };
            var up = way.Normalized();
            var side = up.Cross(MathF.Abs(up.Z) < 0.9f ? Vector3.Back : Vector3.Right).Normalized();
            rod.Transform = new Transform3D(new Basis(side, up, side.Cross(up)), (from + to) * 0.5f);
            hook.AddChild(rod);
        }
        Rod(new Vector3(0f, 0f, 0.16f), Vector3.Zero, 0.016f);
        for (int i = 0; i < 3; ++i)
        {
            var aside = Vector3.Up.Rotated(Vector3.Back, Mathf.Tau * i / 3f);
            Rod(Vector3.Zero, aside * 0.075f + Vector3.Back * 0.03f, 0.013f);
            Rod(aside * 0.075f + Vector3.Back * 0.03f, aside * 0.1f + Vector3.Back * 0.1f, 0.011f);
        }
        return hook;
    }

    internal void Throw(SpiderMan body, Vector3 target)
    {
        (_stage, _target, _out) = (Stage.Out, target, 0f);
        body.Sounds?.Play("cable_shot", 0.8f);
        body.Sounds?.Play("cable_runs", 0.8f);
    }

    void IHeroWeb.Fire(SpiderMan body) => Throw(body, body.Anchor);

    void IHeroWeb.Release() => LetGo();

    internal void LetGo()
    {
        if (_stage is Stage.Out or Stage.Bites) (_stage, _drift) = (Stage.Back, Vector3.Zero);
    }

    void IHeroWeb.Reset()
    {
        _stage = Stage.In;
        _shape.ClearSurfaces();
        _hook.Hide();
        Hide();
    }

    void IHeroWeb.Signals(SpiderMan body, List<ClipSignal> signals) { }

    void IHeroWeb.UpdateStrand(SpiderMan body, Vector3 hand, float dt)
    {
        if (_stage == Stage.In)
        {
            if (Visible) ((IHeroWeb)this).Reset();
            return;
        }
        if (body.Hand >= 0) hand = body.Rig.ToGlobal(body.Rig.GetBoneGlobalPose(body.Hand).Origin);
        if (body.Line == WebLine.Swing) _target = body.Anchor;
        switch (_stage)
        {
            case Stage.Out:
                _out += Flies * dt;
                float far = hand.DistanceTo(_target);
                _tip = far > 0.01f ? hand + (_target - hand) * MathF.Min(1f, _out / far) : _target;
                if (_out < far) break;
                _stage = Stage.Bites;
                body.Sounds?.Play("cable_bites", 0.6f);
                break;
            case Stage.Bites:
                _tip = _target;
                break;
            case Stage.Back:
                _drift += Vector3.Down * (9.8f * dt);
                _tip = (_tip + _drift * dt).MoveToward(hand, Returns * dt);
                if (_tip.DistanceTo(hand) > 0.4f) break;
                ((IHeroWeb)this).Reset();
                return;
        }
        Show();
        Draw(body, hand);
        var along = _tip - hand;
        _hook.Visible = true;
        if (along.LengthSquared() > 0.01f)
            _hook.GlobalTransform = new Transform3D(Basis.LookingAt(along.Normalized(), MathF.Abs(along.Normalized().Y) < 0.99f ? Vector3.Up : Vector3.Right), _tip);
    }

    private void Draw(SpiderMan body, Vector3 hand)
    {
        var along = _tip - hand;
        float far = along.Length();
        if (far < 0.05f)
        {
            _shape.ClearSurfaces();
            return;
        }
        var way = along / far;
        var side = way.Cross(MathF.Abs(way.Y) < 0.95f ? Vector3.Up : Vector3.Right).Normalized();
        var across = side.Cross(way);
        float loose = _stage switch { Stage.Bites => 0f, Stage.Out => Wave * MathF.Min(1f, far / 12f), _ => 1.6f * Wave };
        float sag = body.Line == WebLine.Swing && _stage == Stage.Bites ? Math.Clamp(0.5f * (body.Swing.Length - far - 0.5f), 0f, 2f) : 0f;
        for (int i = 0; i <= Pieces; ++i)
        {
            float t = (float)i / Pieces, belly = 4f * t * (1f - t), angle = Coils * Mathf.Tau * t * MathF.Max(1f, far / 14f) + 0.35f * _out;
            _points[i] = hand + along * t + (side * MathF.Cos(angle) + across * MathF.Sin(angle)) * (loose * belly) + Vector3.Down * (sag * belly);
        }
        var eye = (GetViewport().GetCamera3D() ?? body.Camera).GlobalPosition;
        _shape.ClearSurfaces();
        _shape.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i <= Pieces; ++i)
        {
            var run = (_points[Math.Min(Pieces, i + 1)] - _points[Math.Max(0, i - 1)]).Normalized();
            var one = run.Cross(side.Cross(run).IsZeroApprox() ? across : side).Normalized();
            float thick = 0.5f * MathF.Max(Thick, PerMetre * eye.DistanceTo(_points[i]));
            for (int k = 0; k < Sides; ++k)
            {
                _way[1, k] = one.Rotated(run, Mathf.Tau * k / Sides);
                _rim[1, k] = _points[i] + _way[1, k] * thick;
            }
            for (int k = 0; i > 0 && k < Sides; ++k)
            {
                int next = (k + 1) % Sides;
                foreach (var (row, at) in new[] { (0, k), (1, k), (1, next), (0, k), (1, next), (0, next) })
                {
                    _shape.SurfaceSetNormal(_way[row, at]);
                    _shape.SurfaceAddVertex(_rim[row, at]);
                }
            }
            for (int k = 0; k < Sides; ++k) (_way[0, k], _rim[0, k]) = (_way[1, k], _rim[1, k]);
        }
        _shape.SurfaceEnd();
    }
}
