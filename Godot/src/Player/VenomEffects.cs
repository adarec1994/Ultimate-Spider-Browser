using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

public partial class VenomEffects : Node3D, IHeroWeb
{
    private const int WallPuffs = 7, MaxMarks = 30;
    private static readonly Vector3[] Corners = [new(1, 1, 1), new(-1, 1, 1), new(1, 1, -1), new(-1, 1, -1)];
    public Godot.Collections.Array<SymbioteChain> Chains { get; } = [];
    public Godot.Collections.Array<Node3D> Puffs { get; } = [];
    public Map ActiveMarks { get; } = new();
    public Map Delayed { get; } = new();
    public MeshInstance3D? LandModel { get; private set; }
    public MeshInstance3D? ClawModel { get; private set; }
    internal bool Claws { get; set; } = true;
    public Node3D? Landing { get; private set; }
    public float Extension { get; private set; }
    public int NextPuff { get; private set; }
    Vector3 IHeroWeb.Grip => Vector3.Zero;
    private readonly List<MeshInstance3D> _marks = [];
    private readonly Dictionary<string, Vector3> _swiping = [];
    private Skeleton3D _rig = null!;
    private string _state = "";
    private bool _line, _attached, _single;

    public override void _Ready()
    {
        LandModel = GetNodeOrNull<MeshInstance3D>("FX_DECAL_LAND");
        ClawModel = GetNodeOrNull<MeshInstance3D>("FX_VENOMCLAW");
        Landing = GetNodeOrNull<Node3D>("LandingBurst");
    }

    internal void Bind(SpiderMan body)
    {
        _rig = body.Rig;
        _single = body is not (AgentVenom or Carnage);
        foreach (string chain in new[] { "UpLeftTent", "UpRightTent" })
            if (_rig.GetNodeOrNull<SymbioteChain>(chain) is { } tentacle) Chains.Add(tentacle);
        if (GetNodeOrNull<Node3D>("WallBurst") is not { } puff) return;
        Puffs.Add(puff);
        for (int i = 1; i < WallPuffs; i++)
        {
            var copy = (Node3D)puff.Duplicate();
            copy.Name = $"WallBurst{i}";
            AddChild(copy);
            Puffs.Add(copy);
        }
    }

    private static void Emit(CpuParticles3D cloud)
    {
        cloud.Restart();
        cloud.Emitting = true;
    }

    private void Burst(Node3D? group, Vector3 point, Vector3 normal)
    {
        if (group == null) return;
        group.GlobalPosition = point + normal * 0.035f;
        foreach (var cloud in group.GetChildren().OfType<CpuParticles3D>())
        {
            if (cloud.EmissionShape == CpuParticles3D.EmissionShapeEnum.DirectedPoints || cloud.Name == "FX_HALO_02")
                cloud.GlobalBasis = Surface(point, normal, Vector3.Forward).Basis;
            else
            {
                var v = cloud.HasMeta("velocity") ? cloud.GetMeta("velocity").AsVector3() : Vector3.Zero;
                cloud.Direction = v.IsZeroApprox() ? normal : (normal * v.Z + Vector3.Up * v.Y).Normalized();
            }
            float delay = cloud.HasMeta("delay") ? cloud.GetMeta("delay").AsSingle() : 0f;
            if (delay > 0f) Delayed[cloud] = delay;
            else Emit(cloud);
        }
    }

    private void Puff(SpiderMan body, Vector3 point, Vector3 normal)
    {
        if (Puffs.Count == 0) return;
        Burst(Puffs[NextPuff], point, normal);
        NextPuff = (NextPuff + 1) % Puffs.Count;
        body.Sounds?.Play("walldebri", 1f);
    }

    private Vector3 Bone(string name)
    {
        int index = _rig.FindBone(name);
        return (index >= 0 ? _rig.GlobalTransform * _rig.GetBoneGlobalPose(index) : _rig.GlobalTransform).Origin;
    }

    private static Transform3D Surface(Vector3 point, Vector3 normal, Vector3 along)
    {
        var tangent = along.Slide(normal);
        if (tangent.LengthSquared() < 0.001f)
            tangent = (MathF.Abs(normal.Y) < 0.9f ? Vector3.Up : Vector3.Forward).Slide(normal);
        return new Transform3D(Basis.LookingAt(tangent.Normalized(), normal), point + normal * 0.01f);
    }

    private static Hit? Contact(SpiderMan body, Vector3 at, Vector3 normal)
    {
        if (body.Ray(at + normal * 0.5f, at - normal * 0.5f) is { } direct && direct.Normal.Dot(normal) > 0.65f) return direct;
        foreach (var axis in Corners)
        {
            var corner = axis * (axis.Dot(normal) >= 0f ? 0.5f : -0.5f);
            if (body.Ray(at + corner, at - corner) is not { } near || near.Normal.Dot(normal) < 0.65f) continue;
            var half = near.Normal * 0.5f;
            if (body.Ray(at + half, at - half) is { } hit && hit.Normal.Dot(normal) > 0.65f) return hit;
        }
        return null;
    }

    private void Mark(SpiderMan body, MeshInstance3D? model, Hit hit, Vector3 along, float life)
    {
        if (model == null || !Claws && model == ClawModel || model.Mesh.GetSurfaceCount() == 0) return;
        var frame = Surface(hit.Position, hit.Normal, model == ClawModel ? -along : along);
        var up = frame.Basis.Y;
        var size = model.GetAabb().Size;
        foreach (var corner in new[] { frame.Basis.X * size.X * 0.42f, frame.Basis.Z * size.Z * 0.42f })
            for (int side = -1; side <= 1; side += 2)
            {
                var p = hit.Position + corner * side;
                if (body.Ray(p + up * 0.1f, p - up * 0.1f) is not { } support || support.Normal.Dot(up) < 0.94f) return;
            }
        MeshInstance3D? slot = null;
        float least = float.PositiveInfinity;
        foreach (var mark in _marks)
        {
            if (!mark.Visible)
            {
                slot = mark;
                least = 0f;
                continue;
            }
            if (mark.GlobalPosition.DistanceSquaredTo(frame.Origin) < 0.16f) return;
            float age = ActiveMarks[mark].AsVector2().X;
            if (age >= least) continue;
            least = age;
            slot = mark;
        }
        if (slot == null || (least > 0f && _marks.Count < MaxMarks))
        {
            slot = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(slot);
            _marks.Add(slot);
        }
        if (slot.Mesh != model.Mesh)
        {
            slot.Mesh = model.Mesh;
            for (int i = 0; i < slot.Mesh.GetSurfaceCount(); ++i) slot.SetSurfaceOverrideMaterial(i, (Material)slot.Mesh.SurfaceGetMaterial(i).Duplicate());
        }
        slot.GlobalTransform = frame;
        Fade(slot, 1f);
        slot.Visible = true;
        ActiveMarks[slot] = new Vector2(life, life);
    }

    private static void Fade(MeshInstance3D mark, float opacity)
    {
        for (int i = 0; i < mark.GetSurfaceOverrideMaterialCount(); ++i)
            (mark.GetSurfaceOverrideMaterial(i) as ShaderMaterial)?.SetShaderParameter("opacity", opacity);
    }

    private void WallDamage(SpiderMan body)
    {
        var normal = body.Wall;
        if (normal.IsZeroApprox() && body.WebZip.Crawling && body.Line == WebLine.Zip) normal = body.WebZip.WallFrame().Y;
        if (normal.IsZeroApprox()) return;
        foreach (string side in new[] { "l_", "r_" })
        {
            var hand = Bone(side + "hand");
            var hit = Contact(body, hand, normal);
            if (hit == null && body.Onto is { } onto) hit = Contact(body, hand, onto);
            Puff(body, hand, hit?.Normal ?? normal);
            if (hit is { } contact) Mark(body, ClawModel, contact, hand - Bone(side + "foot"), 60f);
        }
    }

    private void Stomp(SpiderMan body, string bone)
    {
        if (Contact(body, Bone(bone), Vector3.Up) is not { } hit) return;
        Burst(Landing, hit.Position, hit.Normal);
        body.Sounds?.Play("landing", 1f);
        if (hit.Paved()) Mark(body, LandModel, hit, body.Facing, 30f);
    }

    internal void Crush(SpiderMan body, Vector3 at, bool dents = true)
    {
        if (body.Ray(at + Vector3.Up, at + Vector3.Down) is not { } hit) return;
        Burst(Landing, hit.Position, hit.Normal);
        if (dents && hit.Paved()) Mark(body, LandModel, hit, body.Facing, 30f);
    }

    private void Scratch(SpiderMan body, string hand)
    {
        var pos = Bone(hand);
        var last = _swiping[hand];
        var delta = pos - last;
        var shoulder = Bone(hand[..2] + "upperarm");
        var contact = body.Ray(shoulder, pos + (pos - shoulder).Normalized() * 0.28f);
        if (contact == null && delta.LengthSquared() > 0.0001f) contact = body.Ray(last, pos);
        if (contact is not { } hit)
        {
            _swiping[hand] = pos;
            return;
        }
        _swiping.Remove(hand);
        Mark(body, ClawModel, hit, delta, 60f);
        Puff(body, hit.Position, hit.Normal);
        body.Sounds?.Foley("ATTACK_IMPACT", hit.Surface(), 1f);
    }

    void IHeroWeb.Signals(SpiderMan body, List<ClipSignal> signals)
    {
        string state = body.Motion.Playback.GetCurrentNode();
        if (state != _state) _swiping.Clear();
        _state = state;
        float debris = -1f;
        foreach (var signal in signals)
        {
            if (signal.Is("FX_SMALL"))
            {
                if (signal.Time == debris) continue;
                debris = signal.Time;
                WallDamage(body);
            }
            else if (signal.Is("TERRAIN_FX")) Stomp(body, signal.Bone);
            else if (signal.Bone is "l_hand" or "r_hand" && (state.Contains("Claw") || state.Contains("lash") || state == "JPunch"))
            {
                if (signal.Is("ATTACK_BEGIN")) _swiping[signal.Bone] = Bone(signal.Bone);
                else if (signal.Is("ATTACK_END")) _swiping.Remove(signal.Bone);
            }
        }
        foreach (string hand in _swiping.Keys.ToArray()) Scratch(body, hand);
    }

    void IHeroWeb.Fire(SpiderMan body) => _line = true;

    private void Retract()
    {
        _line = false;
        (Extension, _attached) = (0f, false);
        foreach (var chain in Chains) chain.Reach(Vector3.Zero, Vector3.Zero, 0f);
    }

    void IHeroWeb.Release() => Retract();

    void IHeroWeb.Reset()
    {
        Retract();
        _state = "";
        _swiping.Clear();
        ActiveMarks.Clear();
        Delayed.Clear();
        NextPuff = 0;
        foreach (var mark in _marks) mark.Visible = false;
        foreach (var group in Puffs.Append(Landing))
            if (group != null)
                foreach (var cloud in group.GetChildren().OfType<CpuParticles3D>()) cloud.Emitting = false;
    }

    void IHeroWeb.UpdateStrand(SpiderMan body, Vector3 hand, float dt)
    {
        foreach (var key in Delayed.Keys.ToArray())
        {
            float left = Delayed[key].AsSingle() - dt;
            Delayed[key] = left;
            if (left > 0f) continue;
            Emit(key.As<CpuParticles3D>());
            Delayed.Remove(key);
        }
        foreach (var key in ActiveMarks.Keys.ToArray())
        {
            var mark = key.As<MeshInstance3D>();
            var age = ActiveMarks[key].AsVector2();
            age.X -= dt;
            if (age.X <= 0f)
            {
                mark.Visible = false;
                ActiveMarks.Remove(key);
                continue;
            }
            Fade(mark, 1f - MathF.Pow(1f - age.X / age.Y, 4f));
            ActiveMarks[key] = age;
        }
        if (!_line) return;
        bool attached = body.WebZip.StrandActive;
        if (attached && !_attached && !body.WebZip.Pull && !body.WebZip.Crawling) body.Sounds?.Play("zip", 1f);
        _attached = attached;
        Extension = !_single ? Mathf.MoveToward(Extension, attached ? 1f : 0f, 15f * dt) : attached && !body.WebZip.Crawling ? body.WebZip.Cast : 0f;
        var tip = _rig.ToLocal(body.Anchor);
        for (int i = _single ? 1 : 0; i < Chains.Count; i++)
            Chains[i].Reach(tip, _rig.ToLocal(Bone(i == 0 ? "l_clavicle" : "r_clavicle")), Extension);
    }
}
