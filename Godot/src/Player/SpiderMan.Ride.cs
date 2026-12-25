using Godot;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private const float Carries = 5f;
    private Node3D? _ride;
    private Transform3D _rode;

    private void Rides(GodotObject? on)
    {
        var ride = on is Node3D node and not (RigidBody3D or CharacterBody3D) ? node : null;
        if (ride == _ride) return;
        (_ride, _rode) = (ride, ride?.GlobalTransform ?? default);
    }

    private void RideOn()
    {
        if (_ride == null) return;
        if (!IsInstanceValid(_ride) || !_ride.IsInsideTree() || Wall == Vector3.Zero && !IsOnFloor() || Line != WebLine.None)
        {
            _ride = null;
            return;
        }
        var now = _ride.GlobalTransform;
        if (now.IsEqualApprox(_rode)) return;
        var by = now * _rode.AffineInverse();
        _rode = now;
        var at = by * Middle;
        if (at.DistanceSquaredTo(Middle) > Carries * Carries)
        {
            _ride = null;
            return;
        }
        var turn = by.Basis.Orthonormalized();
        GlobalPosition = _left = at - RootOffset;
        _peak = GlobalPosition.Y;
        Facing = (turn * Facing).Normalized();
        if (Wall != Vector3.Zero)
        {
            Wall = (turn * Wall).Normalized();
            _square = turn * _square;
            if (_corner is { } corner) _corner = corner with { Normal = (turn * corner.Normal).Normalized(), Point = by * corner.Point };
        }
        else if (Facing.Slide(Up).Normalized() is var ahead && !ahead.IsZeroApprox()) (Facing, Visual.Basis) = (ahead, Basis.LookingAt(ahead, Up));
    }

    private void Stands() => Rides(IsOnFloor() && Ray(Middle, GlobalPosition - Up * 0.35f) is { } ground ? ground.Collider : null);
}
