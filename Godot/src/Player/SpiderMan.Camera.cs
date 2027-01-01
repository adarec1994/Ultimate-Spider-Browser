using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private const float StickRest = 7000f, StickScale = 3.880933e-5f, StickLeast = 0.1f;
    private static readonly SphereShape3D Lens = new() { Radius = 0.25f };

    [Export] public bool InvertCameraH { get; set; }
    [Export] public bool InvertCameraV { get; set; }
    [Export(PropertyHint.Range, "0,100,1")] public int MouseSensitivity { get; set; } = 50;

    private HeroCamera? _eye;
    private Vector2 _mouse, _stick;
    private Vector3 _course, _courseUp = Up;
    private float _yaw;
    private readonly List<(Vector3 Place, float Radius)> _foes = [];

    internal HeroCamera Eye => _eye ??= new HeroCamera(this);

    public float Yaw
    {
        get => _yaw;
        set
        {
            _yaw = value;
            if (IsInsideTree()) Eye.Turn(value, 0.3f);
        }
    }

    public float Pitch
    {
        get => MathF.Asin(Math.Clamp(-Camera.GlobalBasis.Z.Y, -1f, 1f));
        set
        {
            if (IsInsideTree()) Eye.Turn(_yaw, MathF.Sin(-value));
        }
    }

    protected private virtual Gait? Manner => null;

    internal Gait Gait
    {
        get
        {
            if (Manner is { } manner) return manner;
            if (Wall != Vector3.Zero) return _washed ? Gait.Water : Gait.Wall;
            if (Line == WebLine.Swing) return Gait.Swing;
            if (Line == WebLine.Zip) return Gait.Zip;
            if (Mounted || IsOnFloor() && !Leaping) return Gait.Foot;
            if (Air.WallUp.HasValue) return Gait.Bound;
            return Velocity.Y < -10f ? Gait.Falling : Gait.Jump;
        }
    }

    private readonly PhysicsShapeQueryParameters3D _lensQuery = new() { Shape = Lens };

    internal (Vector3 Point, Vector3 Normal)? Touching(Vector3 centre, float radius, uint layers)
    {
        Lens.Radius = radius;
        _lensQuery.Transform = new Transform3D(Basis.Identity, centre);
        _lensQuery.CollisionMask = layers;
        _lensQuery.Motion = Vector3.Zero;
        using var rest = GetWorld3D().DirectSpaceState.GetRestInfo(_lensQuery);
        return rest.Count == 0 ? null : (rest[Hit.PointKey].AsVector3(), rest[Hit.NormalKey].AsVector3());
    }

    internal bool Passes(Vector3 from, Vector3 to)
    {
        Lens.Radius = Radius;
        _lensQuery.Transform = new Transform3D(Basis.Identity, from);
        _lensQuery.CollisionMask = CollisionMask;
        _lensQuery.Motion = to - from;
        return GetWorld3D().DirectSpaceState.CastMotion(_lensQuery)[0] >= 1f;
    }

    private static float Rested(float value)
    {
        float raw = MathF.Truncate(value * 32767f), beyond = (MathF.Abs(raw) - StickRest) * StickScale;
        return beyond < StickLeast ? 0f : MathF.CopySign(beyond, raw);
    }

    private static float Stronger(float a, float b) => MathF.Abs(b) > MathF.Abs(a) ? b : a;

    private protected Vector2 Moused { get; private set; }

    private Vector2 LookAxes()
    {
        var mouse = _mouse * (Mathf.Clamp(MouseSensitivity + Binds.Sensitivity - 50, 0, 100) * 0.001f + 0.001f);
        (Moused, _mouse) = (_mouse, Vector2.Zero);
        var pad = Pads.Right;
        if (MathF.Abs(pad.X) < StickLeast) pad.X = 0f;
        if (MathF.Abs(pad.Y) < StickLeast) pad.Y = 0f;
        var look = new Vector2(
            Stronger(Stronger(Rested(mouse.X), pad.X), Axis(Binds.Down(Key.Kp6), Binds.Down(Key.Kp4))),
            Stronger(Stronger(Rested(mouse.Y), pad.Y), Axis(Held(Key.Kp2, Key.Pagedown), Held(Key.Kp8, Key.Pageup))));
        if (Frontend.ChatBox.Writes) look = Vector2.Zero;
        if (InvertCameraH != Binds.InvertX) look.X = -look.X;
        if (InvertCameraV != Binds.InvertY) look.Y = -look.Y;
        return look;
    }

    private Vector3 Course(Vector2 stick)
    {
        float size = stick.Length();
        if (size <= 0.0001f)
        {
            _stick = Vector2.Zero;
            return _course = Vector3.Zero;
        }
        var up = Wall != Vector3.Zero ? Wall : Air.WallUp ?? Up;
        var ahead = Vector3.Forward.Rotated(Up, _yaw);
        var aside = ahead.Cross(Up);
        if (up != Up)
        {
            if (MathF.Abs(up.Y) < 0.1f) (ahead, aside) = (Up.Slide(up).Normalized(), Up.Slide(up).Normalized().Cross(up));
            (ahead, aside) = (ahead.Slide(up), aside.Slide(up));
        }
        var wanted = aside * stick.X - ahead * stick.Y;
        float change = stick.DistanceTo(_stick);
        if (_course != Vector3.Zero)
        {
            if (!up.IsEqualApprox(_courseUp) && up.Dot(_courseUp) > -0.999f) _course = new Quaternion(_courseUp, up) * _course;
            Vector2 before = _stick.Normalized(), now = stick / size;
            _course = _course.Rotated(up, MathF.Asin(Math.Clamp(before.Y * now.X - now.Y * before.X, -1f, 1f))) * size;
        }
        _course = (_course + (wanted - _course).LimitLength(MathF.Max(Eye.AlwaysRelative ? 1f : 0.025f, 1.75f * change))).Slide(up);
        _course = _course.LengthSquared() > 1e-8f ? _course.Normalized() : wanted.Normalized();
        (_stick, _courseUp) = (stick, up);
        return _course * size;
    }

    protected Vector2 Looked { get; private set; }

    private Subject Followed()
    {
        if (City?.Story?.Shadowed is { } other)
            return new Subject(GameSpace.ToGodot(other.Pose), GameSpace.ToGodot(other.Place), Gait.Foot, 1.15f, RootOffset.Y, Vector3.Zero);
        var pose = Visual.GlobalTransform * Rig.Transform;
        var jolt = Vector3.Zero;
        if (Motion.Eye is { } eye)
        {
            jolt = pose.Basis.Orthonormalized() * eye.Jolt(Motion.Position);
            pose *= eye.Root(Motion.Position);
        }
        return new Subject(pose, GlobalPosition + RootOffset, Gait, Framed, Wall != Vector3.Zero ? WallPlant : RootOffset.Y, jolt);
    }

    private void CameraStep(float dt)
    {
        var subject = Followed();
        _foes.Clear();
        if (!Mounted) City?.Life?.Threats(subject.Body, 30f, _foes);
        (Vector3, float)? prey = !Mounted && City?.Story?.Watched is { } watched ? (watched.Place, 1.1f) : null;
        var look = Looked = LookAxes();
        Eye.Step(subject, RaceLocked || Mounted || !LooksAround || Deaf ? Vector2.Zero : look, prey, _foes, dt);
        Camera.GlobalTransform = FixedView is { } view && !view.From.IsEqualApprox(view.At)
            ? new Transform3D(Basis.Identity, view.From).LookingAt(view.At, MathF.Abs((view.At - view.From).Normalized().Y) > 0.999f ? Vector3.Forward : Up) : Views(dt) is { } own ? Eye.Pose.InterpolateWith(own, Blends) : Eye.Pose;
        if (_shakes.Count > 0) Quake(dt);
        var away = (subject.Body - Eye.Place).Slide(Up);
        if (away.LengthSquared() > 1e-4f) _yaw = MathF.Atan2(-away.X, -away.Z);
        if (Blends >= 1f && (-Camera.GlobalBasis.Z).Slide(Up) is var looks && looks.LengthSquared() > 1e-4f) _yaw = MathF.Atan2(-looks.X, -looks.Z);
        Visual.Visible = !Swallowed && Camera.GlobalPosition.DistanceTo(subject.Pose.Origin + Up * 0.26f) > Closest;
    }

    private protected virtual Transform3D? Views(float dt) => null;
    private protected virtual float Blends => 0f;

    internal bool FacesFoes { get => Eye.MayFight; set => Eye.MayFight = value; }

    internal bool LooksAround { get; set; } = true;
    internal (Vector3 From, Vector3 At)? FixedView { get; set; }
    private readonly List<(float Size, float Rate, float Lasts, float Age)> _shakes = [];

    internal void Shake(float size, float rate, float lasts)
    {
        if (lasts > 0f) _shakes.Add((size, rate, lasts, 0f));
    }

    private void Quake(float dt)
    {
        var way = Vector2.Zero;
        for (int i = _shakes.Count - 1; i >= 0; --i)
        {
            var shake = _shakes[i] with { Age = _shakes[i].Age + dt };
            _shakes[i] = shake;
            if (shake.Age >= shake.Lasts)
            {
                _shakes.RemoveAt(i);
                continue;
            }
            float phase = Mathf.Tau * shake.Rate * shake.Age, left = shake.Size * (1f - shake.Age / shake.Lasts);
            way += new Vector2(MathF.Sin(phase), MathF.Cos(1.3f * phase)) * left;
        }
        Camera.TranslateObjectLocal(new Vector3(way.X, way.Y, 0f));
    }

    internal void SwingIn() => Eye.Centre(0.01f);

    private void CenterCamera()
    {
        if (FacesFoes && _foes.Count > 0) Eye.Fights = !Eye.Fights;
        else Eye.Centre(0.5f);
    }
}
