using Godot;
using SpiderBrowser.Combat;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    internal float Lean => Stricken ? 0f : Movement().X;

    internal void Shove(Vector3 way, float force)
    {
        if (RaceLocked || Rounding || Stricken || Dazed || force < 1f) return;
        bool light = force < 2.5f;
        Suffer(new Blow(force, Harm.Blast, way, light ? "Wounded_Upper" : "Enter_Prop_Physics"),
            light ? default : way * Mathf.Min(20f, 2f * force) + Up * 3f);
    }

    internal bool Shot(float damage, Vector3 way, Vector3 momentum, PhysicsBody3D car) =>
        Suffer(new Blow(damage, Harm.Blast, way, "Car_Combat_Damage_Physics"), momentum, car);
}
