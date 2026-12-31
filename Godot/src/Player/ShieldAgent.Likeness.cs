using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class ShieldAgent
{
    private const uint Tells = 580, TellsShot = 580, TellsGrenade = 581, TellsJets = 582, TellsCold = 583, Told = 584;
    private const float Reminds = 1f, Cools = 1.8f, Little = 0.2f, Large = 0.4f, Farthest = 120f;
    private static readonly Vector3[] Vents = [new(-0.075f, 0.2f, 0.27f), new(0.075f, 0.2f, 0.27f)];
    private readonly GameEffect?[] _flames = new GameEffect?[2];
    private int _back = -1;
    private Transform3D _bind = Transform3D.Identity;
    private ShieldGrenade? _ghost;
    private float _reminds, _burns = -1f, _flare = Little;
    private bool _burnt;

    public int Learnt { get; private set; }
    public bool Burning => _flames[0] != null;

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
        if (GetParent() is not { } world) return;
        if (what == ShieldEffects.Booms && Afar != null && _ghost is { } late && IsInstanceValid(late)) late.QueueFree();
        Effects?.Show(world, what, at);
    }

    private void Learns(uint what, Vector3 at)
    {
        if (Afar == null || GetParent() is not { } world) return;
        ++Learnt;
        switch (what)
        {
            case TellsShot when _rifle is { } gun && _home is { } home:
                var from = Muzzle;
                var way = at - from;
                if (!way.IsZeroApprox()) City?.Life?.HeroFires(gun, home, _gun, from, way.Normalized(), new Blow(0f, Harm.Shot, way.Normalized()), 0f, null, way.Length() + 2f);
                break;
            case TellsGrenade: world.AddChild(_ghost = new ShieldGrenade(this, Muzzle, at, true)); break;
            case TellsJets: _burns = 0f; break;
            case TellsCold: _burns = -1f; break;
        }
    }

    private void Glimmers()
    {
        bool burns = !Stricken && !Down && (Afar != null ? _burns >= 0f : _jets || _brakes);
        if (Afar == null)
        {
            _reminds -= 1f / Engine.PhysicsTicksPerSecond;
            if (burns != _burnt || burns && _reminds <= 0f) Tell(burns ? TellsJets : TellsCold, Middle);
            if (burns != _burnt || _reminds <= 0f) _reminds = Reminds;
            _burnt = burns;
        }
        for (int i = 0; i < 2; ++i)
        {
            if (burns && _flames[i] == null && _back >= 0 && Effects?.Flame() is { } made)
            {
                AddChild(_flames[i] = made);
                made.TopLevel = true;
            }
            if (_flames[i] is not { } flame) continue;
            if (!burns || !IsInstanceValid(flame))
            {
                if (IsInstanceValid(flame)) flame.QueueFree();
                _flames[i] = null;
                continue;
            }
            float slim = _flare = i > 0 ? _flare : Mathf.MoveToward(_flare, Mathf.Lerp(Little, Large, Math.Clamp(Speed / Rushing, 0f, 1f)), 0.6f / Engine.PhysicsTicksPerSecond);
            flame.Size = slim;
            var pack = Rig.GlobalTransform * Rig.GetBoneGlobalPose(_back) * _bind;
            var down = -pack.Basis.Y.Normalized();
            flame.GlobalTransform = new Transform3D(Basis.LookingAt(-down, MathF.Abs(down.Y) > 0.98f ? Onward : Up).Scaled(Vector3.One * slim), pack * Vents[i]);
        }
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        _aimTime = MathF.Min(Levelled, _aimTime + dt);
        if (_burns >= 0f && (_burns += dt) > Cools) _burns = -1f;
        Glimmers();
    }
}
