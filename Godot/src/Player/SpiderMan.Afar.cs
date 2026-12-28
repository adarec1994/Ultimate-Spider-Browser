using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Online;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    internal sealed class Likeness
    {
        public bool Grounded = true, Mounted, Holds;
        public float Unhurt = float.MaxValue;
        public Attack? Blow;
        public Func<Blow, Vector3, bool>? Struck;
    }

    internal Likeness? Afar { get; set; }
    private protected virtual PoseAim? Sight => null;
    internal Quaternion[] Aiming => Sight?.Aiming ?? [];
    internal Keepsake? Keepsake { get; set; }
    internal bool Grounded => Afar is { } far ? far.Grounded : IsOnFloor();
    internal bool Aboard => Afar is { } far ? far.Mounted : Mounted;

    internal void Reflect(Pose pose)
    {
        if (Afar is not { } far) return;
        (Velocity, Facing) = (pose.Speed, pose.Ahead);
        (far.Grounded, far.Mounted, far.Holds, far.Unhurt) = (pose.Is(Posture.Grounded), pose.Is(Posture.Mounted), pose.Is(Posture.Holds), pose.Unhurt);
        far.Blow = pose.Attack == 0 ? null : Find(pose.Attack);
        _plight = pose.Is(Posture.Down) ? Plight.Beaten : pose.Is(Posture.Stricken) ? Plight.Reeling : Plight.None;
        Line = pose.Is(Posture.Swings) ? WebLine.Swing : WebLine.None;
        Wall = pose.Is(Posture.Clings) ? Vector3.Forward : Vector3.Zero;
        if (Health.Most != pose.Most) Health.Refill(pose.Most);
        Health.Set(pose.Points);
    }

    private protected virtual IEnumerable<Attack> Arsenal => Repertoire;

    internal Attack? Find(uint name)
    {
        foreach (var attack in Arsenal)
            if (Models.GameAssets.Hash(attack.Name) == name) return attack;
        return null;
    }

    internal Posture Does()
    {
        var doing = Posture.None;
        if (IsOnFloor()) doing |= Posture.Grounded;
        if (Mounted) doing |= Posture.Mounted;
        if (Down) doing |= Posture.Down;
        if (Stricken) doing |= Posture.Stricken;
        if (Line == WebLine.Swing) doing |= Posture.Swings;
        if (Wall != Vector3.Zero) doing |= Posture.Clings;
        if (RaceLocked) doing |= Posture.Locked;
        if (Keepsake is { Out: true }) doing |= Posture.Holds;
        return doing;
    }
}
