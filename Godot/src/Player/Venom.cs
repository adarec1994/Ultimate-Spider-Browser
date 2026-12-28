using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Venom : SpiderMan
{
    private bool _preparing, _superFlight, _fromWall;
    private Vector3 _launchDirection, _launchWall;
    private JumpType _launchType;
    private float _jumpTimer, _windup;

    public override void _Ready()
    {
        RunSpeed = 12.6f;
        WalkSpeed = 4.15f;
        Controls.LatchPress = true;
        base._Ready();
        Hand = -1;
        if (Rig != null) ((VenomEffects)Web).Bind(this);
    }

    public override void ClearInput()
    {
        base.ClearInput();
        if (!_preparing) return;
        _preparing = false;
        ActionTime = 0f;
    }

    internal override bool Huge => true;
    protected override (float Back, float Down) Clinging => (0.5f, 1f);

    private protected override void Renew()
    {
        _superFlight = _fromWall = false;
        StopFeeding();
        StopHeaving();
        base.Renew();
    }

    private float WallSignal() => Motion.ActionTimes("InstantSuperWallJumpLaunch") is [var time, ..] ? time : 0.1f;

    private void PrepareLeap(Vector3 direction)
    {
        if (!(IsOnFloor() || Wall != Vector3.Zero) || Line != WebLine.None || Leaping
            || !Tuning.Flag("loco_allow_super_jump")) return;
        _preparing = true;
        _windup = 0f;
        _launchWall = Wall;
        _fromWall = Wall != Vector3.Zero;
        if (!_fromWall)
        {
            _launchDirection = direction;
            if (!direction.IsZeroApprox()) Facing = direction.Normalized();
            _launchType = JumpType.SuperRun;
            PlayOnce("SuperJumpLaunch");
            _jumpTimer = Motion.Signals(Action).Where(s => s.Is("SOUND_GROUP") || s.Is("SAY_SOUND_GROUP"))
                .Select(s => s.Time).DefaultIfEmpty(1f / 30f).First();
        }
        else if (direction.IsZeroApprox())
        {
            _launchType = JumpType.SuperWallIdle;
            _launchDirection = Up;
            PlayOnce("SuperJumpLaunch");
            _jumpTimer = 1f / 30f;
        }
        else
        {
            _launchDirection = direction.Normalized();
            Facing = _launchDirection;
            var origin = GlobalPosition + RootOffset;
            var end = origin + _launchDirection * 7f;
            bool supported = Ray(origin, end) == null && Ray(end, end - Wall * 1.5f) != null;
            _launchType = supported ? JumpType.SuperWall : JumpType.InstantSuperWall;
            PlayOnce(supported ? "SuperWallJumpPreLaunch" : "InstantSuperWallJumpLaunch");
            _jumpTimer = supported ? Motion.Duration(Action) : WallSignal();
        }
        Motion.Snap(Action);
    }

    private void Takeoff()
    {
        string type = _launchType switch
        {
            JumpType.SuperRun => "jump_super_jump_run",
            JumpType.SuperWallIdle => "jump_super_jump_wall_idle",
            JumpType.SuperWall => "jump_super_jump_wall",
            _ => "jump_instant_super_jump_wall"
        };
        float height = Tuning.Get(type + "_height", 45f);
        bool wall = _fromWall && !WallCorner.Along(_launchWall, Up);
        bool crawling = wall && _launchType is JumpType.SuperWall or JumpType.InstantSuperWall;
        float rise = wall ? Rise(height) : Rise(height, Tuning.Get("physics_gravity_normal", 3.75f));
        _preparing = false;
        _superFlight = true;
        Air.Begin(_launchType, crawling ? new Plane(_launchWall, GlobalPosition) : null, _windup);
        if (wall && _launchType == JumpType.SuperWallIdle)
        {
            float clearance = Tuning.Get("jump_super_jump_wall_height", 2.8f);
            Velocity = Up * rise + _launchWall.Slide(Up).Normalized() * (clearance * rise / (2f * height));
        }
        else
        {
            float speed = Tuning.Get(type + "_distance", 120f) * rise / (4f * height);
            var along = crawling && _launchDirection.Y > 0f ? _launchDirection.Lerp(Up, _launchDirection.Y) : _launchDirection;
            Velocity = (_fromWall ? _launchWall : Up) * rise + along * speed;
        }
        Coyote = 0f;
        if (!_fromWall) return;
        if (_launchWall.Slide(Up) is var off && off.LengthSquared() > 0.01f) Facing = off.Normalized();
        else Facing = Facing.Slide(Up).Normalized();
        LeaveWall();
        WallCooldown = 0.38f;
        City?.RaceWallJump(GlobalPosition + RootOffset);
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        if (Controls.Zip)
        {
            Zip(direction);
            if (Line == WebLine.Zip) _preparing = _superFlight = false;
        }
        if (_preparing)
        {
            _windup += dt;
            _jumpTimer -= dt;
            if (_jumpTimer <= 0.00001f)
            {
                if (Action == "SuperWallJumpPreLaunch")
                {
                    PlayOnce("InstantSuperWallJumpLaunch");
                    Motion.Snap(Action);
                    _jumpTimer = WallSignal();
                }
                else Takeoff();
            }
        }
        else if (Controls.Pending && !Controls.Zip) PrepareLeap(direction);
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
    }

    protected override string WallClip(float side) =>
        side > 0f ? "Jump_Off_Wall_Right_State" : "Jump_Off_Wall_Left_State";

    protected override void Jump(Vector3 direction)
    {
        if (_preparing || (Line == WebLine.Zip && !WebZip.Crawling)
            || (Line == WebLine.None && Wall == Vector3.Zero && Coyote <= 0f))
        {
            JumpBuffer = 0f;
            return;
        }
        _superFlight = false;
        base.Jump(direction);
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        if (IsOnFloor() && Action == "BigJmpLandToSlide" && ActionTime > 0f)
        {
            Velocity = Carried(dt) - Up * 0.7f;
            return;
        }
        base.GroundAirStep(_preparing ? _launchDirection : direction, speed, dt);
    }

    internal override Reaches Inwards => new(2.8f, 2.1f, 1.4f, 0.6f, 2.8f, 1.6f);
    internal override Reaches Outwards => new(2f, 2.5f, 1f, 0.4f, 2f, 1.35f);
    internal override float Takeoffs => 1.3f;

    public override void WallStep(Vector3 way, float dt)
    {
        if (_preparing && !Rounding) Gathers(Action == "SuperJumpLaunch" ? "" : Action, dt);
        else base.WallStep(way, dt);
    }

    protected override void TryWall(Vector3 direction)
    {
        if (_preparing) return;
        base.TryWall(direction);
        if (Wall != Vector3.Zero) _superFlight = false;
    }

    protected override void PressAttack(string button)
    {
        if (!_preparing) base.PressAttack(button);
    }

    protected override void Land(float impact, Vector2 move)
    {
        LandSound();
        bool big = _superFlight || impact < -40f;
        _superFlight = false;
        PlayOnce(!big ? "SoftJmpLand" : move.IsZeroApprox() ? "BigJmpLand" : "BigJmpLandToSlide");
        Motion.Snap(Action);
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (_preparing && Wall != Vector3.Zero)
        {
            Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Wall), RootOffset);
            Motion.Step(Action, dt);
            return;
        }
        bool still = move.IsZeroApprox(), done = ActionTime <= 0.00001f;
        if (_superFlight && Action == "SuperJumpLaunch" && done) PlayOnce("BigJumpToFly");
        if (IsOnFloor() && Line == WebLine.None && Wall == Vector3.Zero && !_preparing)
            switch (Action)
            {
                case "SoftJmpLand" when done:
                    PlayOnce(still ? "SoftJmpLandToIdle" : "SoftJmpLandToRun");
                    break;
                case "BigJmpLandToSlide" when done:
                case "BigJmpLand" when !still && Motion.Duration(Action) - ActionTime >= 0.1f:
                    PlayOnce("BigJmpLandToRun");
                    break;
                case "BigJmpLandToRun" when still:
                case "SoftJmpLandToIdle" when !still:
                    ActionTime = 0f;
                    break;
            }
        base.Animate(dt, move, walk);
    }

    protected override string FallPose()
    {
        if (_superFlight) return _fromWall && Velocity.Y > 0f ? "CrawlBigJumpFly" : "BigJumpFly";
        return Velocity.Y > 0f ? "JumpToFly" : "JumpFly";
    }
}
