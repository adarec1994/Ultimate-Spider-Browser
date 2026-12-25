using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Physics;

internal sealed class Ragdoll
{
    private const float Heavy = 3f, Bounce = 0.1f, TopBounce = 100f, EaseIn = 0.15f;
    private const float Capture = 1f / 30f, Blend = 2f / 15f;
    private const float HipBall = 0.1f, Longest = 0.0512820520f;
    private const int Tunnels = 120;

    private struct Ball
    {
        public Vector3 Local, At, Out;
        public float Size;
        public bool Hit;
    }

    private sealed class Limb
    {
        public required RagdollPart Part;
        public required Body Body;
        public required Transform3D Offset;
        public required Ball[] Balls;
        public Vector3 TubeA, TubeB, TubeFrom, TubeTo, Last, Shift;
        public float Least;
        public int Bone, Stray;
        public List<Touch> Touches = [], Before = [];
    }

    private sealed class Touch
    {
        public Vector3 On, At, Way;
        public readonly Memory Push = new(), Rub = new();
    }

    private readonly Skeleton3D _rig;
    private readonly Limb[] _limbs;
    private readonly Body[] _bodies;
    private readonly Joint[] _joints;
    private readonly Touch?[] _tubes = new Touch?[RagdollParts.Apart.Length];
    private readonly Solver _solver = new();
    private readonly Surroundings _world;
    private readonly List<(int Bone, Quaternion From, Quaternion To)> _slack = [];
    private readonly Dictionary<int, Quaternion> _start = [];
    private readonly Dictionary<int, int> _limbOf = [];
    private readonly int[] _order;
    private readonly List<(SymbioteChain Chain, int Bone, Transform3D Back)> _chains = [];
    private float _resting;
    private Memory _line = new();

    public bool Rests { get; private set; }
    public float Age { get; private set; }
    public Vector3 Hips { get; private set; }
    public Vector3 Speed => _bodies[0].Speed;
    public Vector3? Anchor { get; set; }
    public int Held { get; set; } = 9;
    public float Rope { get; set; }
    public float Thump { get; private set; }

    public Vector3 PartPosition(int part) => _bodies[part].Place;

    public Ragdoll(Skeleton3D rig, RagdollPart[] parts, Surroundings world, Vector3 speed, Animation? toward = null)
    {
        (_rig, _world) = (rig, world);
        int count = rig.GetBoneCount();
        _order = new int[count];
        var pose = new Transform3D[count];
        for (int i = 0; i < count; ++i) (_order[i], pose[i]) = (i, rig.GetBonePose(i));
        Array.Sort(_order, (a, b) => Depth(a).CompareTo(Depth(b)));
        var frame = rig.GlobalTransform;
        var now = Place(frame, pose);

        foreach (var child in rig.GetChildren())
        {
            if (child is not SymbioteChain chain) continue;
            int bone = rig.FindBone(chain.Shape == SymbioteChain.CrossSection.Tongue ? "head" : "spine1");
            if (bone >= 0) _chains.Add((chain, bone, rig.GetBoneGlobalPose(bone).AffineInverse()));
        }

        var slack = (Transform3D[])pose.Clone();
        foreach (var (name, turn) in RagdollParts.Slack)
        {
            if (rig.FindBone(name) is not (>= 0 and var bone)) continue;
            bool only = name == "neck" && rig.FindBone("neck_aux") < 0;
            slack[bone].Basis = only ? Basis.Identity : new Basis(GameSpace.ToGodot(turn.Normalized().Inverse()));
        }
        var straight = Place(frame, slack);

        _limbs = new Limb[parts.Length];
        _bodies = new Body[parts.Length];
        for (int i = 0; i < parts.Length; ++i)
        {
            var part = parts[i];
            int first = Find(part.First), last = Find(part.Last);
            Transform3D a = straight[first], b = straight[last];
            var end = part.InLast ? b * part.Beyond : b.Origin + a.Basis * part.Beyond;
            var middle = (a.Origin + end) * 0.5f;
            var body = _bodies[i] = new Body(part.Mass, 0.4f * part.Mass * RagdollParts.Ball * RagdollParts.Ball, part.Grip) { Place = middle, Weight = Heavy };
            var along = (end - a.Origin).Normalized();
            Ball At(Vector3 place, float size) => new() { Local = place - middle, Size = size };
            Ball[] balls = part.Balls == 1 ? [At(middle, part.FirstBall)]
                : [At(a.Origin + along * part.FirstBall, part.FirstBall), At(end - along * part.LastBall, part.LastBall)];
            _limbs[i] = new Limb
            {
                Part = part, Body = body, Bone = first, Balls = balls,
                Offset = new Transform3D(a.Basis, a.Origin - middle),
                TubeA = a.Origin - middle, TubeB = b.Origin + a.Basis * part.TubeBeyond - middle,
                Least = part.Balls == 1 ? part.FirstBall : MathF.Min(part.FirstBall, part.LastBall)
            };
            _limbOf[first] = i;
        }
        var joints = new List<Joint>();
        for (int i = 0; i < parts.Length; ++i)
        {
            if (parts[i].Joint is not { } joint) continue;
            Body above = _bodies[joint.From], below = _bodies[i];
            Basis from = straight[rig.GetBoneParent(_limbs[i].Bone)].Basis, own = straight[_limbs[i].Bone].Basis;
            var point = straight[_limbs[i].Bone].Origin;
            joints.Add(new Joint(above, below, point - above.Place, point - below.Place, joint.Elbow, from * joint.AxisA, own * joint.AxisB,
                from * joint.SideA, own * joint.SideB, joint.Low, joint.High, Array.ConvertAll(joint.Cones, c => (from * c.Way, c.Angle)), joint.Drag));
        }
        _joints = [.. joints];

        var next = toward == null ? null : Place(frame, Ahead(pose, toward));
        for (int i = 0; i < _limbs.Length; ++i)
        {
            var (limb, body) = (_limbs[i], _bodies[i]);
            var centre = limb.Offset.AffineInverse().Origin;
            var home = now[limb.Bone] * limb.Offset.AffineInverse();
            (body.Place, body.Turn) = (home.Origin, home.Basis.Orthonormalized());
            body.Speed = body.LastSpeed = speed;
            if (next == null) continue;
            var (was, will) = (now[limb.Bone], next[limb.Bone]);
            var turn = (will.Basis * was.Basis.Inverse()).GetRotationQuaternion();
            if (turn.W < 0f) turn = -turn;
            float angle = turn.GetAngle();
            body.Spin = body.LastSpin = angle > 1e-4f ? turn.GetAxis() * (angle / Capture) : Vector3.Zero;
            body.Speed = body.LastSpeed = (will.Origin - was.Origin) / Capture + body.Spin.Cross(will.Basis * centre);
        }
        if (next != null) SetSpeed(Speed + speed);
        foreach (var limb in _limbs) limb.Last = limb.Body.Place;
        for (int i = 0; i < 64; ++i)
        {
            float gap = 0f;
            foreach (var joint in _joints) gap = MathF.Max(gap, joint.Close());
            if (gap <= 1e-5f) break;
        }
        Hips = now[_limbs[0].Bone].Origin;
        Ease(pose, slack);
    }

    private int Depth(int bone)
    {
        int depth = 0;
        while ((bone = _rig.GetBoneParent(bone)) >= 0) ++depth;
        return depth;
    }

    private int Find(string bone) => _rig.FindBone(bone) is >= 0 and var index ? index
        : throw new InvalidOperationException($"No bone called {bone} to hang a rag doll on.");

    private Transform3D[] Place(Transform3D frame, Transform3D[] pose)
    {
        var placed = new Transform3D[pose.Length];
        foreach (int i in _order)
        {
            int above = _rig.GetBoneParent(i);
            placed[i] = (above < 0 ? frame : placed[above]) * pose[i];
        }
        for (int i = 0; i < placed.Length; ++i)
        {
            placed[i] = GameSpace.ToGodot(placed[i]);
            placed[i].Basis = placed[i].Basis.Orthonormalized();
        }
        return placed;
    }

    private Transform3D[] Ahead(Transform3D[] pose, Animation clip)
    {
        var ahead = (Transform3D[])pose.Clone();
        for (int track = 0; track < clip.GetTrackCount(); ++track)
        {
            if (clip.TrackGetType(track) != Animation.TrackType.Rotation3D) continue;
            int bone = _rig.FindBone(clip.TrackGetPath(track).GetConcatenatedSubNames());
            if (bone < 0) continue;
            var turn = pose[bone].Basis.GetRotationQuaternion().Slerp(clip.RotationTrackInterpolate(track, Capture).Normalized(), Capture / Blend);
            ahead[bone].Basis = new Basis(turn);
        }
        return ahead;
    }

    private void Ease(Transform3D[] pose, Transform3D[] slack)
    {
        var moves = new bool[pose.Length];
        for (int k = _order.Length - 1; k >= 0; --k)
        {
            int bone = _order[k], above = _rig.GetBoneParent(bone);
            if (above >= 0 && (moves[bone] || _limbOf.ContainsKey(bone))) moves[above] = true;
        }
        foreach (int bone in _order)
        {
            int above = _rig.GetBoneParent(bone);
            var turn = pose[bone].Basis.GetRotationQuaternion();
            _start[bone] = turn;
            if (_limbOf.ContainsKey(bone) || !moves[bone] && (above < 0 || !_limbOf.ContainsKey(above))) continue;
            _slack.Add((bone, turn, slack[bone].Basis.GetRotationQuaternion()));
        }
    }

    public void SetSpeed(Vector3 speed)
    {
        if (speed.Length() < 1e-4f) speed = Vector3.Zero;
        foreach (var body in _bodies) (body.Speed, body.LastSpeed, body.Push) = (speed, speed, Vector3.Zero);
    }

    public void Kick(Vector3 speed)
    {
        _bodies[0].Push += speed * _bodies[0].Mass;
        Wake();
    }

    private void Wake()
    {
        Rests = false;
        _resting = 0f;
    }

    public void Advance(float dt)
    {
        if (dt <= 0f) return;
        int steps = Math.Max(1, (int)(dt / Longest));
        if (dt / steps > Longest) ++steps;
        Thump = 0f;
        for (int i = 0; i < steps; ++i) Step(dt / steps);
        Age += dt;
        Settle(dt);
        FollowHips();
    }

    private void Step(float dt)
    {
        foreach (var body in _bodies) body.Begin(dt);
        Collide();
        foreach (var joint in _joints) joint.Foresee(Anchor != null);
        _solver.Clear();
        for (int i = _limbs.Length - 1; i >= 0; --i) Press(_limbs[i], dt);
        for (int i = _tubes.Length - 1; i >= 0; --i)
        {
            if (_tubes[i] is not { } touch) continue;
            var (a, b) = (_bodies[RagdollParts.Apart[i].A], _bodies[RagdollParts.Apart[i].B]);
            Vector3 armA = a.Out(touch.On), armB = b.Out(touch.At);
            var row = _solver.Touch(a, armA, b, armB, touch.Way, touch.Push);
            Solver.Hold(row, (a.Place + armA - b.Place - armB).Dot(touch.Way), dt, 5f);
        }
        if (Anchor is { } anchor) Hang(anchor, dt);
        for (int i = _joints.Length - 1; i >= 0; --i) _joints[i].SetUp(_solver, dt);
        _solver.Solve(_bodies, dt);
    }

    private void Collide()
    {
        var (low, high) = (_bodies[0].NextPlace, _bodies[0].NextPlace);
        foreach (var limb in _limbs)
        {
            float size = 0f;
            foreach (var ball in limb.Balls) size = MathF.Max(size, ball.Local.Length() + ball.Size);
            var reach = Vector3.One * size;
            low = low.Min(limb.Body.NextPlace - reach).Min(limb.Last - reach);
            high = high.Max(limb.Body.NextPlace + reach).Max(limb.Last + reach);
        }
        _world.Gather((low + high) * 0.5f, MathF.Min((high - low).Length() * 0.5f + 0.2f, 99.9f));
        foreach (var limb in _limbs) Follow(limb);
        foreach (var limb in _limbs)
        {
            var next = new Transform3D(limb.Body.NextTurn, limb.Body.NextPlace);
            for (int i = 0; i < limb.Balls.Length; ++i)
            {
                ref var ball = ref limb.Balls[i];
                ball.At = ball.Out = next * ball.Local;
                ball.Hit = _world.PushOut(ref ball.Out, ball.Size);
            }
            (limb.TubeFrom, limb.TubeTo) = (next * limb.TubeA, next * limb.TubeB);
        }
        for (int i = 0; i < _tubes.Length; ++i) Separate(i);
        foreach (var limb in _limbs) Feel(limb);
        foreach (var limb in _limbs) limb.Body.NextPlace -= limb.Shift;
    }

    private void Follow(Limb limb)
    {
        var body = limb.Body;
        var step = body.NextPlace - limb.Last;
        float far = step.LengthSquared();
        limb.Stray = (body.NextPlace - body.Place).LengthSquared() * 4f >= far ? 0 : limb.Stray + 1;
        limb.Shift = Vector3.Zero;
        if (limb.Stray < Tunnels && far > 0.04f * limb.Least * limb.Least)
        {
            var ahead = body.NextPlace + step * (limb.Least / MathF.Sqrt(far) * 0.75f);
            if (_world.Cross(limb.Last, ahead) is { } hit && hit.Point.DistanceSquaredTo(limb.Last) >= 1e-6f) limb.Shift = hit.Point - ahead;
        }
        body.NextPlace += limb.Shift;
        limb.Last = body.NextPlace;
    }

    private void Separate(int pair)
    {
        var (a, b) = (_limbs[RagdollParts.Apart[pair].A], _limbs[RagdollParts.Apart[pair].B]);
        var ends = Geometry3D.GetClosestPointsBetweenSegments(a.TubeFrom, a.TubeTo, b.TubeFrom, b.TubeTo);
        var gap = ends[1] - ends[0];
        float distance = gap.Length();
        if (distance > a.Part.Tube + b.Part.Tube)
        {
            _tubes[pair] = null;
            return;
        }
        var way = distance > 1e-4f ? gap / distance : (a.TubeFrom - a.TubeTo).Cross(Vector3.Up).Normalized();
        var touch = _tubes[pair] ??= new Touch();
        touch.On = Within(a.Body, ends[0] + way * a.Part.Tube);
        touch.At = Within(b.Body, ends[1] - way * b.Part.Tube);
        touch.Way = way;
    }

    private static Vector3 Within(Body body, Vector3 at) => body.NextTurn.Transposed() * (at - body.NextPlace);

    private static void Feel(Limb limb)
    {
        (limb.Touches, limb.Before) = (limb.Before, limb.Touches);
        limb.Touches.Clear();
        foreach (var ball in limb.Balls)
        {
            if (!ball.Hit) continue;
            var way = ball.At - ball.Out;
            float depth = way.Length();
            if (depth <= 1e-5f) continue;
            way /= depth;
            limb.Touches.Add(new Touch { On = Within(limb.Body, ball.At + way * ball.Size), At = ball.Out + way * ball.Size, Way = way });
        }
    }

    private void Press(Limb limb, float dt)
    {
        var body = limb.Body;
        foreach (var touch in limb.Touches)
        {
            Touch? before = null;
            float nearest = float.MaxValue;
            foreach (var old in limb.Before)
            {
                float off = old.Way.DistanceSquaredTo(touch.Way) + old.At.DistanceSquaredTo(touch.At) + old.On.DistanceSquaredTo(touch.On);
                if (off < nearest) (nearest, before) = (off, old);
            }
            if (before != null)
            {
                (touch.Push.Step, touch.Push.Rate) = (before.Push.Step, before.Push.Rate);
                (touch.Rub.Step, touch.Rub.Rate) = (before.Rub.Step, before.Rub.Rate);
            }
            var arm = body.Out(touch.On);
            var row = _solver.Touch(body, arm, null, touch.At, touch.Way, touch.Push);
            float over = (body.Place + arm - touch.At).Dot(touch.Way);
            Solver.Hold(row, over, dt, 5f);
            if (over >= 0f && MathF.Max(row.Speed, row.LastSpeed) is var hit && hit > body.Weight)
            {
                Thump = MathF.Max(Thump, hit);
                float back = MathF.Min(hit * Bounce, TopBounce);
                if (row.Fix > -1e-5f) row.Goal -= back;
                else if (-back < row.Fix) (row.Goal, row.Fix) = (-back, 0f);
            }
            var slide = body.Speed + body.Spin.Cross(arm);
            slide -= touch.Way * slide.Dot(touch.Way);
            if (slide.Length() < 1e-4f)
            {
                slide = body.Light * touch.Way + row.TurnA.Cross(arm);
                slide -= touch.Way * slide.Dot(touch.Way);
            }
            if (slide.Length() <= 1e-4f) continue;
            var rub = _solver.Touch(body, arm, null, touch.At, slide.Normalized(), touch.Rub);
            (rub.Under, rub.Grip, rub.Least, rub.Most) = (row, body.Grip, 0f, 0f);
        }
    }

    private void Hang(Vector3 anchor, float dt)
    {
        var body = _bodies[Held];
        var way = body.Place - anchor;
        float length = way.Length();
        if (length < 1e-3f) return;
        way /= length;
        Solver.Hold(_solver.Touch(body, Vector3.Zero, null, anchor, way, _line), length - Rope, dt, 50f);
    }

    private void Settle(float dt)
    {
        int still = 0;
        foreach (var body in _bodies) if (body.Still) ++still;
        if (still < 0.8f * _bodies.Length)
        {
            Wake();
            return;
        }
        _resting += dt;
        if (_resting >= 0.25f || still == _bodies.Length) Rests = true;
    }

    private Transform3D HipBone => new Transform3D(_bodies[0].Turn, _bodies[0].Place) * _limbs[0].Offset;

    private void FollowHips()
    {
        var to = HipBone.Origin;
        var step = to - Hips;
        float far = step.Length();
        _world.Gather((to + Hips) * 0.5f, far * 0.5f + HipBall + 0.1f);
        if (far > 0.01f)
        {
            var ahead = to + step * (HipBall * 0.25f / far);
            if (_world.Cross(Hips, ahead) is { } hit && hit.Point.DistanceSquaredTo(Hips) >= 1e-6f && hit.Normal.Dot(step) < 0f) to += hit.Point - ahead;
        }
        _world.PushOut(ref to, HipBall);
        Hips = to;
    }

    public Vector3 Facing
    {
        get
        {
            var hips = HipBone.Basis;
            var way = MathF.Abs(hips.X.Y) >= 0.7f ? -hips.Z : -hips.Z.Y < 0f ? -hips.X : hips.X;
            way.Y = 0f;
            return way.LengthSquared() > 1e-6f ? way.Normalized() : new Vector3(0f, 0f, 1f);
        }
    }

    public void Pose()
    {
        float share = MathF.Min(1f, Age / EaseIn);
        foreach (var (bone, from, to) in _slack) _rig.SetBonePoseRotation(bone, from.Slerp(to, share));
        var inverse = _rig.GlobalTransform.AffineInverse();
        foreach (int bone in _order)
        {
            if (!_limbOf.TryGetValue(bone, out int limb)) continue;
            var body = _bodies[limb];
            var placed = inverse * GameSpace.ToGodot(new Transform3D(body.Turn, body.Place) * _limbs[limb].Offset);
            int above = _rig.GetBoneParent(bone);
            if (above >= 0) placed = _rig.GetBoneGlobalPose(above).AffineInverse() * placed;
            var turn = placed.Basis.GetRotationQuaternion();
            if (limb == 0) _rig.SetBonePosePosition(bone, placed.Origin);
            _rig.SetBonePoseRotation(bone, limb == 0 ? turn : _start[bone].Slerp(turn, share));
        }
        foreach (var (chain, bone, back) in _chains) chain.Transform = _rig.GetBoneGlobalPose(bone) * back;
    }

    public void Release()
    {
        foreach (var (chain, _, _) in _chains) chain.Transform = Transform3D.Identity;
    }
}
