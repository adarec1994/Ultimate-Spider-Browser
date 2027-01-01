using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Officer
{
    private const uint Tells = 600, TellsShot = 600, TellsDrives = 601, TellsSiren = 602, TellsQuiet = 603, TellsWalks = 604, TellsBoom = 605, TellsCuffs = 606, TellsStands = 607, TellsHeads = 608, TellsWails = 609, TellsHushes = 610, Told = 611;
    private const float Reminds = 0.8f, Forgotten = 2.6f;
    private float _told, _reminds, _heard;
    private Vector3 _stands, _heads;
    private float _parked;
    private bool _wails;

    public int Learnt { get; private set; }

    private sealed record Build(Mesh Mesh, Skin Skin, Material?[] Paint, Transform3D[] Rests);
    private readonly Build?[] _builds = new Build?[2];

    private const float Legs = 0.8206f / 0.9495f;
    private float _legs = 1f;
    internal float Stature = 1f;
    internal NodePath Hips = "";

    public bool Stout { get; private set; }

    private void Stands(float legs)
    {
        float by = legs / _legs;
        _legs = legs;
        if (by == 1f) return;
        var player = GetNode<AnimationPlayer>("Visual/AnimationPlayer");
        foreach (var clip in player.GetAnimationList().Where(n => !n.ToString().Contains("_cara_") && !n.ToString().EndsWith(OfficerData.Drives) && !n.ToString().EndsWith(OfficerData.GetsIn) && !n.ToString().EndsWith(OfficerData.GetsOut)).Select(n => player.GetAnimation(n)).Distinct())
        {
            int track = clip.FindTrack(Hips, Animation.TrackType.Position3D);
            if (track < 0) continue;
            for (int i = clip.TrackGetKeyCount(track) - 1; i >= 0; --i)
            {
                var place = clip.TrackGetKeyValue(track, i).AsVector3();
                clip.TrackSetKeyValue(track, i, place with { Y = (place.Y + Stature) * by - Stature });
            }
        }
    }

    internal override void Clothe(GameAssets assets, HeroCostume suit)
    {
        var frame = GetNode<Skeleton3D>("Visual/Skeleton3D");
        Stout = suit == HeroCostume.Officer[1];
        var part = frame.GetNode<MeshInstance3D>("Geometry");
        _builds[0] ??= new(part.Mesh, part.Skin, Painted(part), [.. Enumerable.Range(0, frame.GetBoneCount()).Select(frame.GetBoneRest)]);
        if (Stout && (_builds[1] ??= Borrowed(assets, frame, _builds[0]!.Rests)) == null) Stout = false;
        var (mesh, skin, paint, rests) = _builds[Stout ? 1 : 0]!;
        (part.Mesh, part.Skin) = (mesh, skin);
        for (int i = 0; i < paint.Length; ++i) part.SetSurfaceOverrideMaterial(i, paint[i]);
        for (int i = 0; i < rests.Length; ++i)
        {
            frame.SetBoneRest(i, rests[i]);
            frame.SetBonePosePosition(i, rests[i].Origin);
        }
        Stands(Stout ? Legs : 1f);
        if (Afar == null && City is { Hud: { } hud } city && city.ActiveHero == this) hud.Changes(this);
    }

    private static Material?[] Painted(MeshInstance3D part) => [.. Enumerable.Range(0, part.GetSurfaceOverrideMaterialCount()).Select(part.GetSurfaceOverrideMaterial)];

    private Build? Borrowed(GameAssets assets, Skeleton3D frame, Transform3D[] slim)
    {
        if (!assets.TryGet($"game://packs/pc/{OfficerData.StoutPack}.PCPACK", out var pack) || pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(OfficerData.Stout)) is not { } model) return null;
        var cap = OfficerData.Cap(assets, pack);
        if (assets.Puppet(model, cap?.Parts, out _, out _) is not { } other) return null;
        try
        {
            var part = other.GetNode<MeshInstance3D>("Geometry");
            Wardrobe.Dress(part, Wardrobe.AllPictures(assets, pack, model), cap, OfficerData.Badge);
            var skin = new Skin();
            var rests = (Transform3D[])slim.Clone();
            for (int i = 0; i < other.GetBoneCount(); ++i)
            {
                int from = i, mine;
                while ((mine = frame.FindBone(other.GetBoneName(from))) < 0 && other.GetBoneParent(from) >= 0) from = other.GetBoneParent(from);
                skin.AddBind(Math.Max(0, mine), other.GetBoneGlobalRest(from).AffineInverse());
                if (mine >= 0 && from == i && other.GetBoneParent(i) >= 0) rests[mine] = other.GetBoneRest(i);
            }
            return new(part.Mesh, skin, Painted(part), rests);
        }
        finally { other.Free(); }
    }

    private void Tell(uint what, Vector3 at)
    {
        if (Afar == null) City?.Life?.Flash(Impacts, what, at);
    }

    internal override void Shows(uint what, Vector3 at)
    {
        if (what is >= Tells and < Told)
        {
            Learns(what, at);
            return;
        }
        if (GetParent() is { } world) Effects?.Show(world, what, at);
    }

    private void Learns(uint what, Vector3 at)
    {
        if (Afar == null) return;
        ++Learnt;
        switch (what)
        {
            case TellsShot when _pistol is { } gun && _home is { } home:
                _told = 1.2f;
                _aimTime = 0f;
                var from = Muzzle;
                var way = at - from;
                if (!way.IsZeroApprox()) City?.Life?.HeroFires(gun, home, _gun, from, way.Normalized(), new Blow(0f, Harm.Shot, way.Normalized()), 0f, null, way.Length() + 2f);
                break;
            case TellsDrives or TellsSiren or TellsQuiet:
                (_heard, _wails) = (Forgotten, what == TellsSiren || what == TellsDrives && _wails);
                break;
            case TellsWalks: _heard = 0f; break;
            case TellsStands: (_stands, _heard, _parked) = (at, 0f, Forgotten); break;
            case TellsHeads: _heads = at; break;
            case TellsWails or TellsHushes: _wails = what == TellsWails; break;
            case TellsCuffs: City?.Life?.Collars(at, 1.5f); break;
            case TellsBoom: Effects?.Show(GetParent(), ShieldEffects.Booms, at); break;
        }
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        _told -= dt;
        _aimTime = MathF.Min(Levelled, _aimTime + dt);
        Shown();
        _heard -= dt;
        _parked -= dt;
        if (_heard <= 0f && _parked <= 0f || City?.Life is not { } life)
        {
            _car?.Leave();
            _car = null;
            return;
        }
        bool fresh = _car == null;
        if ((_car ??= life.Patrol()) is not { } car) return;
        if (_heard > 0f)
        {
            var seat = car.View.GlobalTransform.AffineInverse() * car.View.Seat(0);
            car.Follow(Visual.GlobalTransform.Orthonormalized() * seat.Orthonormalized().AffineInverse(), Velocity.Dot(car.Ahead), _wails, dt);
            return;
        }
        var ahead = (_heads - _stands).Slide(Up);
        if (ahead.LengthSquared() < 1f) return;
        var goal = new Transform3D(Basis.LookingAt(ahead.Normalized(), Up), _stands);
        var now = new Transform3D(Basis.LookingAt(car.Ahead, Up), car.At);
        float share = fresh || now.Origin.DistanceTo(_stands) > 25f ? 1f : 1f - MathF.Exp(-7f * dt);
        var pose = now.InterpolateWith(goal, share);
        car.Follow(pose, MathF.Min(20f, (pose.Origin - now.Origin).Length() / MathF.Max(dt, 1e-3f)), _wails, dt);
    }

    public override void _ExitTree()
    {
        _car?.Leave();
        _car = null;
        base._ExitTree();
    }
}
