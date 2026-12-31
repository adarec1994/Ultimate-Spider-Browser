using Godot;
using System;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private const string Waking = "Wounded_Fireball_GG_Get_Up", Tending = "usmpkupgmnsflr";
    private const float Sheltered = 2.5f, Bent = 0.45f, Sways = 0.05f;
    private float _safe, _tended;

    internal void Rouse(float share)
    {
        if (!Down) return;
        Health.Set(Health.Most * share);
        bool lay = _doll != null || IsOnFloor() && Action == Lying;
        Gathers();
        Stiffen();
        (_plight, _shaken, _safe) = (Plight.Reeling, 0f, Sheltered);
        if (lay && Motion.Has(Waking)) Endure(Waking);
        else Recover();
    }

    internal void Kneel(Vector3 beside)
    {
        Follow();
        _tended = 0f;
        var way = (beside - GlobalPosition).Slide(Up);
        if (way.IsZeroApprox()) return;
        Facing = way.Normalized();
        Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Up), RootOffset);
        ResetPhysicsInterpolation();
    }

    internal void Tend(float dt)
    {
        _tended += dt;
        bool bends = Motion.Has(Tending);
        Lead(new Transform3D(Basis.LookingAt(Facing, Up), GlobalPosition + RootOffset), bends ? Tending : "idle", dt, bends ? MathF.Min(_tended, Bent + Sways * MathF.Sin(5f * _tended)) : null);
    }
}
