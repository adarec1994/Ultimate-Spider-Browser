using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using System;

namespace SpiderBrowser.Player;

internal sealed class Ally
{
    internal readonly HeroRole Role;
    internal readonly HeroCostume Suit;
    private readonly SpiderMan _body;
    private readonly Vector3[] _rest, _before = new Vector3[SymbioteChain.Told], _after = new Vector3[SymbioteChain.Told];

    internal bool Alive => GodotObject.IsInstanceValid(_body) && !_body.IsQueuedForDeletion();
    internal bool Shown => Alive && _body.Visible;
    internal Vector3 Place => _body.Visual.GlobalPosition;
    internal SpiderMan Body => _body;
    internal Pose Latest { get; private set; } = new();
    internal bool Down => Latest.Is(Posture.Down);
    internal float Share => Latest.Most > 0f ? Math.Clamp(Latest.Points / Latest.Most, 0f, 1f) : 0f;
    internal bool Staged { get; set; }
    internal int Number { get; init; }
    internal string Name { get; set; } = "";
    internal string Title => Name.Length > 0 ? Name : Role.Title;

    internal void Know(Pose pose)
    {
        Latest = pose;
        if (Alive) _body.Reflect(pose);
    }

    private Ally(HeroRole role, HeroCostume suit, SpiderMan body)
    {
        (Role, Suit, _body, _rest) = (role, suit, body, new Vector3[body.Rig.GetBoneCount()]);
        for (int i = 0; i < _rest.Length; i++) _rest[i] = body.Rig.GetBoneRest(i).Origin;
    }

    internal static Ally Create(Node city, GameAssets assets, HeroRole role, HeroCostume suit, int number, string name)
    {
        var body = HeroData.Create(assets, role);
        try
        {
            if (role.Changes) body.Clothe(assets, suit);
            if (!role.Roams && (role.Guest || suit != HeroCostume.Default(role.Symbiote))) suit.Dress(assets, body.GetNode<Skeleton3D>("Visual/Skeleton3D"));
            if (body.GetNode("Web") is WebStrand web) web.Mirrored = true;
            (body.Name, body.Visible, body.ProcessMode) = ("Ally" + number, false, Node.ProcessModeEnum.Disabled);
            body.PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off;
            (body.CollisionLayer, body.CollisionMask) = (0, 0);
            body.Afar = new SpiderMan.Likeness();
            city.AddChild(body);
            if (body.Sounds is { } sounds) (sounds.ProcessMode, sounds.Afar) = (Node.ProcessModeEnum.Pausable, true);
            return new Ally(role, suit, body) { Number = number, Name = name };
        }
        catch
        {
            body.QueueFree();
            throw;
        }
    }

    internal void Hide()
    {
        if (!Alive || !_body.Visible) return;
        _body.Visible = false;
        (_body.Web as IHeroWeb)?.Reset();
    }

    internal void Take(Pose from, Pose to, float share, float dt)
    {
        if (!Alive || Staged) return;
        _body.Visible = true;
        bool leaps = from.Place.DistanceSquaredTo(to.Place) > 15f * 15f;
        if (leaps) share = 1f;
        var turn = new Basis(from.Turn.Slerp(to.Turn, share));
        var at = from.Place.Lerp(to.Place, share);
        _body.GlobalPosition = at - _body.RootOffset;
        _body.Visual.GlobalTransform = new Transform3D(turn, at);
        var rig = _body.Rig;
        int bones = Math.Min(rig.GetBoneCount(), Math.Min(from.Bones.Length, to.Bones.Length));
        for (int i = 0; i < bones; i++)
        {
            rig.SetBonePoseRotation(i, from.Bones[i].Slerp(to.Bones[i], share));
            rig.SetBonePosePosition(i, _rest[i]);
        }
        foreach (var (bone, place) in from.Moves)
            if (bone < bones) rig.SetBonePosePosition(bone, place);
        foreach (var (bone, place) in to.Moves)
            if (bone < bones) rig.SetBonePosePosition(bone, rig.GetBonePosePosition(bone).Lerp(place, share));
        SymbioteChain.Heed(from.Moves, _before);
        SymbioteChain.Heed(to.Moves, _after);
        SymbioteChain.Echo(rig, _before, _after, share);
        _body.Likens(dt);
        if (_body.Web is not WebStrand web) return;
        if (from.Web.Length != to.Web.Length || leaps) web.Mirror(to.Web, dt);
        else
        {
            var points = new Vector3[to.Web.Length];
            for (int i = 0; i < points.Length; i++) points[i] = from.Web[i].Lerp(to.Web[i], share);
            web.Mirror(points, dt);
        }
    }

    internal void Hear(Pose pose)
    {
        if (!Shown || _body.Sounds is not { } sounds) return;
        foreach (var (group, volume) in pose.Sounds) sounds.Play(group, volume);
    }

    internal void Leave()
    {
        if (Alive) _body.QueueFree();
    }
}
