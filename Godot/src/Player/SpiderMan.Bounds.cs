using Godot;
using System;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private const int Unavailable = 102;
    private Vector3 _within;

    internal Func<Vector3, bool>? Bounds { get; set; }

    private void StayInside(float dt)
    {
        var at = GlobalPosition + RootOffset;
        if (Bounds == null || Bounds(at))
        {
            _within = at;
            return;
        }
        if (Air.Type != JumpType.GlassHouse || IsOnFloor() || Line != WebLine.None || Wall != Vector3.Zero)
        {
            var way = (_within - at).Slide(Up);
            way = way.LengthSquared() > 0.0001f ? way.Normalized() : Vector3.Back;
            Release();
            LeaveWall();
            Air.Begin(JumpType.GlassHouse);
            Facing = way;
            float height = Tuning.Get("jump_glass_house_height", 6f), rise = Rise(height, Tuning.Get("physics_gravity_normal", 3.75f));
            Velocity = Vector3.Zero;
            Launch(Up * rise + way * (0.1f * Tuning.Get("jump_glass_house_distance", 5f) * rise / (4f * height)));
            Coyote = 0f;
            PlayOnce("JumpLaunch");
            if (City?.Hud is { } hud)
            {
                hud.Say(hud.Words(Unavailable), 2f, always: true);
                hud.Play("FE_Glass_Wall_Fail_1");
            }
        }
        Velocity += (_within - at) * (30f * dt);
    }
}
