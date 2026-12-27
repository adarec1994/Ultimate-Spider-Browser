using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

public enum WebLine { None, Swing, Zip }

public partial class SpiderMan : CharacterBody3D
{
    protected static readonly Vector3 Up = Vector3.Up;
    protected static readonly Vector3 Chest = Vector3.Up * 1.07f;
    private const float StepHeight = 0.34f, RunStick = 6f / 7f, RestStick = 0.1f / 7f;
    private const float TurnGain = 10f, WallRunTurnGain = 3f, TurnDeadzone = 0.99f;

    [Export] public SphereShape3D? CameraShape { get; set; }

    public Map States { get; set; } = new();
    internal Map? SwingRules { get; set; }
    internal IReadOnlyDictionary<string, Vector2> Attacks { get; set; } = new Dictionary<string, Vector2>();
    internal IReadOnlyDictionary<string, string[]> Transitions { get; set; } = new Dictionary<string, string[]>();
    internal IReadOnlyDictionary<string, float> IdleWeights { get; set; } = new Dictionary<string, float>();
    internal Tuning Tuning { get; set; } = new();

    public Node3D Visual { get; private set; } = null!;
    public Skeleton3D Rig { get; private set; } = null!;
    public HeroMotion Motion { get; private set; } = null!;
    public Camera3D Camera { get; private set; } = null!;
    public Node3D Web { get; private set; } = null!;
    public HeroSounds? Sounds { get; private set; }
    internal SpiderSense? Senses { get; set; }
    internal Texture2D? Streak { get; set; }
    internal virtual SkillWheel? Wheel => null;
    public SwingMotion SwingMotion { get; private set; } = null!;
    public Swing Swing { get; } = new();
    public AirControl Air { get; } = new();
    public WebControls Controls { get; } = new();
    public WebZip WebZip { get; private set; } = new();

    public int Hand { get; protected set; } = -1;
    public Vector3 Spawn { get; set; }
    public Vector3 RootOffset { get; private set; }
    public WebLine Line { get; protected set; }
    public Vector3 Anchor { get; set; }
    public Vector3 Wall
    {
        get => _wall;
        set
        {
            _wall = value;
            if (value == Vector3.Zero) _corner = null;
        }
    }
    private Vector3 _wall;
    public Vector3 Facing { get; set; } = Vector3.Forward;
    public bool RaceLocked { get; set; }
    private static bool s_deaf;
    internal static bool Deaf { get => s_deaf || Frontend.ChatBox.Writes; set => s_deaf = value; }
    private protected bool Allows(string what) => !(Laden && Busy.Contains(what)) && Tuning.Flag("loco_allow_" + what, true);
    internal bool Frozen { get; set; }
    public bool Swinging => Line == WebLine.Swing;
    internal float Pace { get; set; } = 1f;
    public float RunSpeed { get; set; } = 8.3f;
    public float WalkSpeed { get; set; } = 2.62f;
    public string Action { get; protected set; } = "";
    public float ActionTime { get; set; }
    public int TunnelSaves { get; private set; }
    internal float Radius { get; private set; }
    internal CityWorld? City { get; private set; }
    internal bool Leaping => _wallLaunch > 0f;

    protected float Coyote, JumpBuffer, WallCooldown;
    private IHeroWeb _web = null!;
    private Shape3D _capsule = null!;
    private Vector3 _capsuleCenter, _takeoffFacing = Vector3.Forward, _leapNormal;
    private readonly KinematicCollision3D _stepContact = new();
    private RayCast3D? _rayCast;
    private readonly PhysicsRayQueryParameters3D _rayQuery = new();
    private bool _boostPressed;
    private Vector3 _lag, _push;
    private Vector3 _touched, _left, _perch;
    private float _offWeb, _sinceTouch, _wallLaunch, _stillTime, _peak;
    private string _hang = "", _nextFly = "";

    public override void _Ready()
    {
        Visual = GetNode<Node3D>("Visual");
        Camera = GetNode<Camera3D>("FollowCamera");
        (Camera.KeepAspect, Camera.Fov, Camera.Near) = (Camera3D.KeepAspectEnum.Width, HeroCamera.Wide, HeroCamera.Near);
        Web = GetNode<Node3D>("Web");
        _web = (IHeroWeb)Web;
        City = GetParent() as CityWorld;
        if (GetNodeOrNull<Skeleton3D>("Visual/Skeleton3D") is not { } rig)
        {
            ProcessMode = ProcessModeEnum.Disabled;
            GD.PushWarning("Run NYC.tscn or New Game to mount the playable character.");
            return;
        }
        Rig = rig;
        _rayCast = new RayCast3D { Enabled = false, ExcludeParent = false, TopLevel = true };
        AddChild(_rayCast);
        Motion = GetNode<HeroMotion>("Visual/AnimationTree");
        Sounds = GetNodeOrNull<HeroSounds>("Foley");
        Spawn = GlobalPosition;
        var collider = GetNode<CollisionShape3D>("Collider");
        _capsule = collider.Shape;
        _capsuleCenter = collider.Position;
        Radius = ((CapsuleShape3D)_capsule).Radius;
        RootOffset = Visual.Position;
        Hand = rig.FindBone("r_hand");
        SwingMotion = SwingRules == null ? new SwingMotion() : new SwingMotion(SwingRules);
        Motion.Configure(States, Transitions, SwingRules);
        RunSpeed = Motion.StrideSpeed("RUN", RunSpeed);
        WalkSpeed = Motion.StrideSpeed("Walk", WalkSpeed);
        (PlatformFloorLayers, PlatformWallLayers, PlatformOnLeave) = (0u, 0u, PlatformOnLeaveEnum.DoNothing);
    }

    internal void CaptureMouse()
    {
        if (GetWindow().HasFocus()) Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    internal void SetPlaying(bool enabled)
    {
        if (enabled)
        {
            Controls.Reset();
            Camera.MakeCurrent();
            CameraStep(0f);
            CaptureMouse();
        }
        else
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            ClearInput();
        }
    }

    public virtual void ClearInput()
    {
        JumpBuffer = 0f;
        WebZip.JumpQueued = false;
        (_next, _taps, _pressed) = (null, 0, 0);
        _boostPressed = false;
        Controls.Reset();
    }

    private HeroRole? _namedRole;

    internal HeroRole NamedRole
    {
        get
        {
            if (_namedRole != null) return _namedRole;
            var role = HeroRole.Named(Name) ?? HeroRole.Spider;
            if (IsInsideTree()) _namedRole = role;
            return role;
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPathRenamed || what == NotificationExitTree) _namedRole = null;
        if (what == NotificationPaused || what == NotificationWMWindowFocusOut) ClearInput();
    }

    private bool Race(string command) => City?.RaceInput(command) == true;

    public override void _Input(InputEvent input)
    {
        if (Frontend.ChatBox.Writes) return;
        input = Binds.Read(input);
        var key = input is InputEventKey { Pressed: true, Echo: false } k ? k.PhysicalKeycode : Key.None;
        var button = input is InputEventJoypadButton { Pressed: true } b ? b.ButtonIndex : JoyButton.Invalid;
        if (key == Key.Home) Race("cancel");
        else if ((key == Key.Backspace || button == JoyButton.Back) && Race("cancel")) return;
        else if (key == Key.R && Race("retry")) return;
        if (RaceLocked)
        {
            if (key is Key.Q or Key.Ctrl or Key.Enter || button == JoyButton.X) Race("accept");
            else if (key is Key.E or Key.Alt || button == JoyButton.Y) Race("decline");
            return;
        }
        if (Deaf || Frozen) return;
        Controls.Event(input);
        if (input is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured) _mouse += motion.ScreenRelative;
        if (_led) return;
        if ((key is Key.F or Key.Shift || button == JoyButton.B) && (City?.Helps(this) == true || Use?.Invoke() == true || PicksUp())) return;
        if (!Allows("swing") && !Allows("super_jump")) Controls.Pending = false;
        if (!Allows("web_zip")) Controls.Zip = false;
        if (!Allows("web_tie") && !Allows("web_splat")) Controls.ThrowWeb = false;
        if (input is InputEventMouseButton { Pressed: true }) CaptureMouse();
        if (key == Key.Space || button == JoyButton.A)
        {
            JumpBuffer = Allows("jump") ? 0.14f : 0f;
            if (Allows("dodge")) Tap(MoveTree.Jump);
        }
        else if (key is Key.F or Key.Shift || button == JoyButton.B) PressGrab();
        else if (key is Key.Q or Key.Ctrl || button == JoyButton.X) PressAttack("Punch");
        else if (key is Key.E or Key.Alt || button == JoyButton.Y) PressAttack("Kick");
        else if (key == Key.B || button == JoyButton.RightStick) CenterCamera();
        else if (key == Key.Home) Respawn();
    }

    protected static bool Held(Key primary, Key alternate) =>
        !Deaf && (Binds.Down(primary) || Binds.Down(alternate));

    private static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);

    internal Vector2 Movement()
    {
        if (!Allows("walk_run")) return Vector2.Zero;
        var move = Deaf ? Vector2.Zero : Pads.Left;
        move.X += Axis(Held(Key.D, Key.Right), Held(Key.A, Key.Left));
        move.Y += Axis(Held(Key.S, Key.Down), Held(Key.W, Key.Up));
        return move.LimitLength();
    }

    protected Vector3 Pushed => Movement() is var move && move.Length() >= RestStick ? new Vector3(move.X, 0f, move.Y).Rotated(Up, Yaw) : Vector3.Zero;

    internal Hit? Ray(Vector3 from, Vector3 to, uint mask = 0)
    {
        mask = mask == 0 ? CollisionMask : mask;
        var step = to - from;
        if (_rayCast != null && step != Vector3.Zero && from + step == to)
        {
            _rayCast.Transform = new Transform3D(Basis.Identity, from);
            _rayCast.TargetPosition = step;
            _rayCast.CollisionMask = mask;
            _rayCast.ForceRaycastUpdate();
            if (!_rayCast.IsColliding()) return null;
            return new Hit(_rayCast.GetCollisionPoint(), _rayCast.GetCollisionNormal(), _rayCast.GetCollider(),
                _rayCast.GetCollisionFaceIndex(), _rayCast.GetColliderShape());
        }
        _rayQuery.From = from;
        _rayQuery.To = to;
        _rayQuery.CollisionMask = mask;
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(_rayQuery);
        if (hit.Count == 0) return null;
        return Hit.FromRay(hit);
    }

    internal GodotObject? WebMeets(uint mask)
    {
        var origin = GlobalPosition + RootOffset;
        return Ray(origin, Swing.Pivot.Lerp(origin, 0.001f), mask)?.Collider;
    }

    public bool CanExitSwing() => Swing.Elapsed + 0.000001f >= Tuning.Get("web_swing_timer", 0.2f);

    protected void Release()
    {
        if (Line != WebLine.None) _web.Release();
        if (Line == WebLine.Swing)
        {
            Air.Begin(JumpType.FastSwing);
            _hang = "";
            ActionTime = _offWeb = 0f;
        }
        Line = WebLine.None;
    }

    private void LeaveSwing()
    {
        string exit = SwingMotion.ExitPose(Visual.GlobalPosition.Y, Swing.Elapsed);
        float height = Tuning.Get("jump_fast_swing_height", 1.75f), rise = Rise(height, Tuning.Get("physics_gravity_normal", 3.75f));
        var frame = SwingMotion.Frame;
        Velocity = Swing.JumpVelocity(Velocity);
        Launch(frame.Y * rise - frame.Z * (Tuning.Get("jump_fast_swing_distance", 4.6f) * rise / (4f * height)));
        Release();
        if (Motion.Selected != exit) PlayOnce(exit);
    }

    private void Launch(Vector3 push)
    {
        Velocity += push;
        _push += push;
    }

    internal void Turned(Vector3 way)
    {
        Facing = way;
        if (Wall == Vector3.Zero && MathF.Abs(way.Y) < 0.99f) Visual.Basis = Basis.LookingAt(way, Up);
    }

    internal void RaceStart(Vector3 at, Vector3 target)
    {
        Respawn();
        GlobalPosition = at;
        var heading = (target - at).Slide(Up).Normalized();
        if (!heading.IsZeroApprox()) Facing = heading;
        Yaw = MathF.Atan2(-Facing.X, -Facing.Z);
        Visual.Basis = Basis.LookingAt(Facing, Up);
        Animate(0.016f, Vector2.Zero, false);
        ResetPhysicsInterpolation();
    }

    public void Respawn()
    {
        Renew();
        Facing = Vector3.Forward;
        GlobalPosition = Spawn;
        Yaw = 0f;
        _peak = Spawn.Y;
        Visual.Transform = new Transform3D(Basis.Identity, RootOffset);
        ResetPhysicsInterpolation();
    }

    internal void Revive()
    {
        Renew();
        var ahead = Facing.Slide(Up);
        Facing = ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
        Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Up), RootOffset);
        ResetPhysicsInterpolation();
    }

    private protected virtual void Renew()
    {
        if (_under > 0f) (_under, Visible, Underwater) = (0f, true, false);
        ClearInput();
        Release();
        Air.Begin();
        _web.Reset();
        Sounds?.Stop();
        _offWeb = 1f;
        _lag = _push = Vector3.Zero;
        _wallLaunch = _stillTime = 0f;
        Swing.Cooldown = WallCooldown = Coyote = ActionTime = 0f;
        Action = _nextFly = "";
        LeaveWall();
        _ride = null;
        Velocity = Vector3.Zero;
        Recover();
        Desist();
    }

    public void PlayOnce(string state) => PlayOnce(state, float.PositiveInfinity);

    protected void PlayOnce(string state, float limit)
    {
        if (Motion.Selected == state) Motion.Restart(state);
        Action = state;
        ActionTime = MathF.Min(limit, Motion.Duration(state));
    }

    private float FirstAction(string state) => Motion.ActionTimes(state) is [var time, ..] ? time : 0f;

    protected float Rise(float height, float gravity = 0f) =>
        MathF.Sqrt(2f * 9.8f * (gravity > 0f ? gravity : Tuning.Get("jump_gravity_initial", 3f)) * height);

    public Vector3 Turn(Vector3 from, Vector3 to, Vector3 up, float dt, float gain, float deadzone) =>
        from.Dot(to) > deadzone ? from
            : from.Rotated(up, from.SignedAngleTo(to, up) * MathF.Min(gain * dt, 1f)).Normalized();

    public void WallRunPush(Vector3 direction)
    {
        var away = Wall.Slide(Up).Normalized();
        var push = MathF.Abs(Wall.Y) >= Upright ? Facing.Slide(Up).Normalized() : direction.IsZeroApprox() ? away : (away + direction * 5f).Slide(Up).Normalized();
        if (push.IsZeroApprox()) push = away;
        Velocity = push * Tuning.Get("jump_wall_run_distance", 15f)
            + Up * Tuning.Get("jump_wall_run_height", 8f) * (1f + MathF.Min(Facing.Y, 0f));
        Facing = push;
    }

    public void WallRunLaunch()
    {
        float height = Tuning.Get("jump_wall_run_height", 8f), rise = Rise(height);
        var flat = Velocity.Slide(Up);
        var heading = flat.IsZeroApprox() ? Facing : flat.Normalized();
        Velocity = flat + heading * (Tuning.Get("jump_wall_run_distance", 15f) * rise / (4f * height)) + Up * rise;
    }

    protected virtual string WallClip(float side)
    {
        if (Air.Type != JumpType.OffWall || GD.Randf() < 0.4f) return "Jump_Off_Wall_Flip_State";
        return side > 0f ? "Jump_Off_Wall_Right_State" : "Jump_Off_Wall_Left_State";
    }

    private void WallJump(Vector3 direction, bool toSwing = false)
    {
        bool ceiling = WallCorner.Along(Wall, Up), running = !toSwing && WallState is "Wall_Run" or "Wall_Run_To_Crawl";
        if (running)
        {
            Air.Begin(JumpType.WallRun);
            string clip = Logic.Asked(GameAssets.Hash(WallState), Crawling, Leaves, Grips) ?? "Wall_Run_Jump_Off_Wall_Up_State";
            WallRunPush(direction);
            BeginLeap(Wall, clip);
        }
        else if (ceiling || !toSwing && Facing.Y <= -0.70710677f) LetWallGo();
        else
        {
            Air.Begin(toSwing || direction.IsZeroApprox() ? JumpType.WallIdle : JumpType.WallCrawl);
            Velocity = Vector3.Zero;
            Facing = Wall.Slide(Up).Normalized();
            BeginLeap(Wall, WallClip(Movement().X));
        }
    }

    private void LetWallGo()
    {
        Air.Begin(JumpType.WallRelease);
        Velocity = Vector3.Zero;
        bool ceiling = WallCorner.Along(Wall, Up);
        var ahead = (ceiling ? Facing : Wall).Slide(Up);
        Facing = ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
        BeginLeap(Wall, ceiling && Motion.Has("Jump_Off_Ceiling_Fly_State") ? "Jump_Off_Ceiling_Fly_State" : "JumpRelease");
    }

    private void BeginLeap(Vector3 normal, string clip)
    {
        _leapNormal = normal.Slide(Up).Normalized();
        LeaveWall();
        WallCooldown = 0.3f;
        City?.RaceWallJump(GlobalPosition + RootOffset);
        if (City is { Visiting: true } theirs) theirs.Press(100);
        else City?.Story?.WallJumped();
        PlayOnce(clip);
        _wallLaunch = FirstAction(clip);
        if (_wallLaunch <= 0f) FinishLeap();
    }

    private void FinishLeap()
    {
        _wallLaunch = 0f;
        if (_nextFly != "")
        {
            string fly = _nextFly;
            _nextFly = "";
            Facing = -Facing;
            Visual.Basis = Basis.LookingAt(Facing, Up);
            PlayOnce(fly);
            _wallLaunch = FirstAction(fly);
            if (_wallLaunch > 0f) return;
        }
        Air.Launch();
        if (Air.Type == JumpType.WallRun)
        {
            WallRunLaunch();
            return;
        }
        string type = Air.Type switch
        {
            JumpType.WallIdle => "jump_wall_idle",
            JumpType.WallCrawl => "jump_wall_crawl",
            JumpType.WallRelease => "jump_wall_release",
            _ => "jump_off_wall"
        };
        bool drop = Air.Type == JumpType.WallRelease;
        float height = Tuning.Get(type + "_height", drop ? -1f : 3f);
        float reach = Tuning.Get(type + "_distance", drop ? 0f : 12f);
        var up = height < 0f ? -Up : Up;
        height = MathF.Max(MathF.Abs(height), 0.01f);
        float rise = Rise(height);
        Velocity = up * rise + _leapNormal * (reach * rise / (4f * height));
    }

    private bool TryAirWall(Vector3 direction)
    {
        if (direction.IsZeroApprox() || !Air.AllowsWallJump || Tuning.Flag("loco_allow_super_jump")) return false;
        var stick = direction.Normalized();
        if (Nearest() is not { } wall || stick.Dot(wall.Normal) > -MathF.Cos(Mathf.DegToRad(Tuning.Get("jump_off_wall_facing_arc", 90f)) * 0.5f)) return false;
        float side = Facing.Cross(Up).Dot(stick);
        Air.Begin(JumpType.OffWall);
        Velocity = Vector3.Zero;
        _perch = wall.Point + wall.Normal;
        var away = wall.Normal.Slide(Up).Normalized();
        string fly = WallClip(side), entry = fly.Replace("_State", "_Pre_State");
        if (Motion.Has(entry)) (_nextFly, away) = (fly, -away);
        if (!away.IsZeroApprox()) (Facing, Visual.Basis) = (away, Basis.LookingAt(away, Up));
        BeginLeap(wall.Normal, Motion.Has(entry) ? entry : fly);
        return true;
    }

    private void GroundJump(Vector3 direction)
    {
        Air.Begin(JumpType.Run);
        Spring("jump_run", direction, 6f, 16f);
        Coyote = 0f;
    }

    private void DoubleJump(Vector3 direction)
    {
        bool idle = direction.IsZeroApprox();
        float height = Tuning.Get(idle ? "jump_double_idle_height" : "jump_double_height", 6.75f);
        float reach = Tuning.Get(idle ? "jump_double_idle_distance" : "jump_double_distance", idle ? 0f : 7f);
        float rise = Rise(height, Air.GravityScale);
        var heading = Facing.Slide(Up).Normalized();
        if (heading.IsZeroApprox()) heading = direction.Normalized();
        if (Air.Stops || Velocity.Y < 0f) Velocity = Velocity with { Y = 0f };
        Launch(heading * (reach * rise / MathF.Max(4f * height, 0.01f)) + Up * rise);
        Air.Begin(idle ? JumpType.DoubleIdle : JumpType.Double);
    }

    protected virtual bool JumpsTwice => true;
    internal Func<string, string>? Tricks { get; set; }
    private string Trick(string state) => Tricks?.Invoke(state) ?? state;

    protected virtual void Jump(Vector3 direction)
    {
        if (Leaping || Rounding) return;
        if (Line == WebLine.Swing)
        {
            JumpBuffer = 0f;
            return;
        }
        if (Line == WebLine.Zip)
        {
            if (WebZip.Crawling || WebZip.Elapsed + 0.00001f < WebZip.ReleaseTime)
            {
                WebZip.JumpQueued = true;
                JumpBuffer = 0f;
                return;
            }
            WebZip.JumpQueued = false;
            if (WebZip.Travel == 0f) Velocity = WebZip.LaunchVelocity(this);
        }
        if (Wall != Vector3.Zero) WallJump(direction);
        else if (Line == WebLine.Zip)
        {
            string exit = Trick("LaunchDoubleJump");
            if (WebZip.Grounded)
            {
                Air.Begin(JumpType.Run);
                Velocity = Velocity with { Y = Rise(Tuning.Get("jump_run_height", 6f)) };
                exit = "IdleZipLineToFly";
            }
            else DoubleJump(direction);
            Release();
            if (Motion.Selected != exit) PlayOnce(exit);
        }
        else if (Coyote > 0f)
        {
            PlayOnce("JumpLaunch");
            Motion.Snap(Action);
            GroundJump(direction);
        }
        else if (TryAirWall(direction)) { }
        else if (JumpsTwice && Air.AllowsDouble && !Tuning.Flag("loco_allow_super_jump"))
        {
            DoubleJump(direction);
            bool reverse = ActionTime > 0f && Transitions.TryGetValue(Action, out var next)
                && Array.IndexOf(next, "LaunchDoubleJumpRev") >= 0;
            PlayOnce(Trick(reverse ? "LaunchDoubleJumpRev" : "LaunchDoubleJump"));
        }
        else return;
        JumpBuffer = Coyote = 0f;
        _peak = GlobalPosition.Y;
    }

    protected virtual void PressGrab()
    {
        if (Allows("grab")) Tap(MoveTree.Grab);
    }

    protected virtual void PressAttack(string button)
    {
        if (button == "Punch" && Race("accept")) return;
        if (Line == WebLine.Swing) _boostPressed |= button == "Punch";
        else if (Allows("punch")) Tap(button == "Kick" ? MoveTree.Kick : MoveTree.Punch);
    }

    protected virtual void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        if (_wallLaunch > 0f && Air.Type != JumpType.WallRun)
        {
            Velocity = _nextFly != "" ? (_perch - Middle) / MathF.Max(_wallLaunch, dt) : Vector3.Zero;
            return;
        }
        if (!IsOnFloor() || Velocity.Y > 0f)
        {
            Velocity = Air.Step(this, Velocity, direction, dt, out _lag);
            return;
        }
        var heading = Facing.Slide(Up).Normalized();
        float target = 0f;
        if (!direction.IsZeroApprox())
        {
            var want = direction.Normalized();
            heading = Turn(heading.IsZeroApprox() ? want : heading, want, Up, dt, TurnGain, TurnDeadzone);
            Facing = heading;
            target = speed;
        }
        float blend = MathF.Max(Motion.BlendTime(target == 0f ? "idle" : speed == WalkSpeed ? "Walk" : "RUN"), 0.05f);
        var flat = Velocity.Slide(Up);
        float current = flat.Dot(heading) > 0f ? flat.Length() : 0f;
        Velocity = heading * Mathf.MoveToward(current, target, RunSpeed / blend * dt) - Up * 0.7f;
    }

    private void BeginSwing(Vector3 direction, Vector3 forward)
    {
        bool fromGround = Action == "JumpToSwing" && Motion.Selected == "JumpToSwing";
        if (_offWeb <= 0.2f || _wallLaunch > 0f || (fromGround && ActionTime > 0.000001f)) return;
        var heading = direction.IsZeroApprox() ? Facing.Slide(Up).Normalized() : direction.Normalized();
        if (heading.IsZeroApprox()) heading = forward;
        if (!Swing.Cast(this, GlobalPosition + RootOffset, heading, -Eye.Pose.Basis.Z)) return;
        if (IsOnFloor())
        {
            Air.Begin(JumpType.ToSwing);
            _takeoffFacing = WebZip.ActorAim(this);
            Spring("jump_to_swing", direction, 2f, 20f);
            PlayOnce("JumpToSwing");
            return;
        }
        Line = WebLine.Swing;
        Anchor = Swing.Contact;
        _sinceTouch = 100f;
        _web.Fire(this);
        string entry = SwingMotion.Launch(Facing, Velocity, Swing.Pivot - GlobalPosition - RootOffset, fromGround);
        if (MathF.Abs(SwingMotion.LaunchYaw) > 120f) Velocity = Vector3.Down;
        PlayOnce(entry, Motion.TimeToCycle(entry));
    }

    private void Spring(string kind, Vector3 direction, float height, float distance)
    {
        height = Tuning.Get(kind + "_height", height);
        float rise = Rise(height, Tuning.Get("physics_gravity_normal", 3.75f));
        var way = direction.LengthSquared() > 0.01f ? direction.Normalized() : Facing.Slide(Up).Normalized() * 0.01f;
        Velocity = Vector3.Zero;
        Launch(Up * rise + way * (Tuning.Get(kind + "_distance", distance) * rise / (4f * height)));
    }

    protected void Zip(Vector3 direction)
    {
        if (Line == WebLine.Swing || (Line == WebLine.Zip && !WebZip.CanRecast(Velocity))) return;
        bool takeoff = Action == "JumpToSwing" && Motion.Duration(Action) - ActionTime < 0.1f;
        var aim = takeoff ? _takeoffFacing : WebZip.ActorAim(this);
        if (!direction.IsZeroApprox()) aim = direction.Normalized();
        var next = new WebZip();
        if (!next.Begin(this, aim, takeoff)) return;
        if (Line == WebLine.Zip) Release();
        WebZip = next;
        if (!next.Crawling) Air.Begin(next.Grounded ? JumpType.ZipGround : JumpType.ZipAir);
        _wallLaunch = Coyote = 0f;
        _nextFly = "";
        Facing = next.Crawling ? next.Direction : aim;
        Velocity = Vector3.Zero;
        Anchor = next.Contact;
        (Wall, WallState, _corner) = (Vector3.Zero, "", null);
        Line = WebLine.Zip;
        _web.Fire(this);
        PlayOnce(next.State);
        Motion.Snap(Action);
    }

    private void ZipFinish()
    {
        var zip = WebZip;
        if (zip.Travel <= 0f) return;
        bool done = zip.Travel >= zip.Duration;
        if (zip.Crawling)
        {
            if (!done && (zip.RoofExit || Middle.DistanceTo(zip.Contact + zip.Normal * WallPlant) >= Close)) return;
        }
        else if (!done && !IsOnWall() && !IsOnCeiling() && !(IsOnFloor() && Velocity.Y <= 0f)) return;
        if (zip.JumpQueued)
        {
            JumpBuffer = 0.14f;
            zip.JumpQueued = false;
        }
        if (zip.Crawling && Ray(Middle + zip.Normal * 0.5f, Middle - zip.Normal * Below) is { } hit)
        {
            Attach(hit);
            if (zip.RoofExit) _moved = Facing * 0.01f;
            return;
        }
        Release();
        if (IsOnWall() || IsOnFloor() || IsOnCeiling()) ActionTime = 0f;
        else
        {
            Velocity = zip.Crawling ? Vector3.Zero : zip.FlightVelocity;
            if (zip.Grounded && Action != "IdleZipLineToFly") PlayOnce("IdleZipLineToFly");
        }
    }

    private const float Close = 1.3f;

    protected virtual bool Braces => true;

    private void SwingWall(Vector3 normal, float speed)
    {
        if (!Braces || _hang != "" || (ActionTime > 0f && (Action.StartsWith("SwingBounce") || Action.EndsWith("PushOff")))) return;
        if (Motion.Selected != "Swing_Cycle_A" || MathF.Abs(normal.Y) >= 0.2f) return;
        string state = SwingMotion.WallPose(normal, (Swing.Pivot - GlobalPosition).Slide(Up).Length(), speed);
        if (state == "") return;
        if (state.StartsWith("SwingBounce"))
        {
            PlayOnce(state, Motion.TimeToCycle(state));
            return;
        }
        _hang = state == "SwingToStickyHangLeft" ? "SwingStickyHangLeft" : "SwingStickyHangRight";
        var along = Up.Cross(normal).Normalized();
        if (along.Dot(-SwingMotion.Frame.Z) < 0f) along = -along;
        SwingMotion.Frame = Basis.LookingAt(along, Up);
        Velocity = Vector3.Zero;
        MoveAndCollide(normal * (0.58f - Radius));
        PlayOnce(state);
    }

    private void SwingStep(Vector3 direction, float dt)
    {
        var origin = GlobalPosition + RootOffset;
        bool boost = _boostPressed;
        _boostPressed = false;
        _sinceTouch += dt;
        if (_hang != "")
        {
            if (direction.LengthSquared() <= 0.01f)
            {
                Swing.Elapsed += dt;
                Velocity = Vector3.Zero;
                return;
            }
            bool braced = Motion.Selected == _hang;
            Velocity = -SwingMotion.Frame.Z * (braced ? 5f : 1f);
            if (braced) PlayOnce(_hang + "PushOff");
            else ActionTime = 0f;
            _hang = "";
        }
        SwingMotion.Orient(Swing.Contact - origin, Velocity, Swing.Elapsed);
        if (Ray(origin, Swing.Pivot.Lerp(origin, 0.001f), Swing.AnchorMask) is { } obstruction)
        {
            float gap = origin.DistanceTo(obstruction.Position);
            if (gap < 5f && CanExitSwing())
            {
                LeaveSwing();
                return;
            }
            if (gap is >= 5f and < 10f)
            {
                Swing.Wrap(obstruction.Position, gap);
                Anchor = Swing.Contact;
            }
        }
        Velocity = Swing.Advance(this, origin, Velocity, direction, boost, Controls.Reel != 0, dt, out _lag);
        if (Swing.Reeling) ActionTime = 0f;
        if (origin.DistanceTo(Swing.Pivot) <= 5f) Arrives();
    }

    protected virtual void Arrives()
    {
        if (Spot() is { } spot) Attach(spot);
    }

    protected virtual void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        bool held = Controls.Swing != 0 && Allows("swing");
        if (Controls.Zip) Zip(direction);
        else if (held && Controls.Shot == 0 && Line == WebLine.None)
        {
            if (Wall == Vector3.Zero) BeginSwing(direction, forward);
            else if (Controls.Pending) WallJump(Vector3.Zero, true);
        }
        if (Line != WebLine.None || Wall != Vector3.Zero) Controls.Pending = false;
        if (!held && Line == WebLine.Swing && CanExitSwing()) LeaveSwing();
        if (Line == WebLine.None && Wall == Vector3.Zero && !Controls.Zip && !held && Controls.ThrowWeb && _next == null) PlayOnce("AirWeb");
        Controls.Zip = Controls.ThrowWeb = false;
    }

    protected virtual string FallPose()
    {
        if (Velocity.Y >= 0f || !Tuning.Flag("has_dive_fall")) return "JumpToFly";
        if (Motion.Selected is "DiveFall" or "DiveFallCycle") return "DiveFallCycle";
        var root = Visual.GlobalPosition;
        if (Ray(root, root - Up * 15f) != null) return "JumpToFly";
        PlayOnce("DiveFall");
        return Action;
    }

    private string IdlePose(float dt)
    {
        _stillTime += dt;
        if (_stillTime <= 3f) return "idle";
        _stillTime = 0f;
        float choice = GD.Randf();
        foreach (var (next, weight) in IdleWeights)
        {
            choice -= weight;
            if (choice > 0f) continue;
            if (next == "idle") break;
            PlayOnce(next);
            return Action;
        }
        return "idle";
    }

    internal virtual bool Huge => false;
    internal virtual bool Bulky => Huge;
    internal virtual bool Feared => Huge;
    internal virtual bool KeepsHealth => Huge;
    internal virtual bool Withstands => false;
    internal virtual float Breadth => Bulky ? 1.07f : 0.72f;
    internal virtual float Slimness => Combat.Detour.Slim;
    private protected virtual float Framed => Bulky ? 1.15f : 0.75f;
    private protected virtual float Closest => 0.57f;
    private protected virtual string Poses(string state) => state;
    private protected virtual float Tempo(string state) => 1f;

    protected virtual void Animate(float dt, Vector2 move, bool walk)
    {
        if (Line == WebLine.Zip && WebZip.Crawling)
        {
            Visual.Transform = new Transform3D(WebZip.WallFrame(), RootOffset);
            Motion.Step(WebZip.State, dt);
            return;
        }
        if (Wall != Vector3.Zero)
        {
            _stillTime = 0f;
            Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Wall), RootOffset);
            Motion.Step(WallState, MathF.Max(0f, _clung - _seen), 1f, 2f * Bank(), true);
            if (Rounding && _clung - Motion.Position is > 0.001f and < 0.1f and var missed) Motion.Advance(missed);
            _seen = _clung;
            return;
        }
        var horizontal = Velocity.Slide(Up);
        bool floor = IsOnFloor();
        string state;
        float blend = 0f;
        if (Line == WebLine.Swing && horizontal.Length() > 0.7f) Facing = horizontal.Normalized();
        else if (!floor && _wallLaunch <= 0f && (Line == WebLine.None || WebZip.Travel > 0f))
        {
            if (Air.OffWall && horizontal.Length() > 0.7f) Facing = horizontal.Normalized();
            else if (!move.IsZeroApprox()) Facing = new Vector3(move.X, 0f, move.Y).Rotated(Up, Yaw).Normalized();
        }
        if (MathF.Abs(Facing.Y) > 0.01f) Facing = Vector3.Forward.Rotated(Up, Yaw);
        if (!floor && ActionTime > 0f && (Action.StartsWith("StdJumpLand") || Action == "DiveToRoll")) ActionTime = 0f;
        if (ActionTime <= 0.000001f && Action == "ZipJumpPull" && Line == WebLine.Zip) PlayOnce("IdleZipLineToFly");
        if (ActionTime > 0.000001f) state = Action;
        else if (_hang != "") state = _hang;
        else if (Line == WebLine.Swing && Swing.Reeling) state = "SwingReelUp";
        else if (Line == WebLine.Swing)
        {
            state = "Swing_Cycle_A";
            blend = SwingMotion.Pose(SwingMotion.Sample(SwingMotion.Angle(), dt, Motion.Selected != state));
        }
        else if (Line == WebLine.Zip) state = WebZip.Grounded ? "IdleZipLineToFly" : "JumpToFly";
        else if (!floor) state = FallPose();
        else if (horizontal.Length() > 0.45f && move.Length() >= RestStick) state = walk ? "Walk" : "RUN";
        else state = IdlePose(dt);
        if (state != "idle") _stillTime = 0f;
        Visual.Position = Visual.Position.Lerp(RootOffset, 1f - MathF.Exp(-20f * dt));
        var pose = Poses(state);
        Motion.Step(pose, dt, Tempo(pose), blend);
        var orientation = Basis.LookingAt(Facing, Up);
        if (Line == WebLine.Swing) Visual.Basis = SwingMotion.Frame;
        else if (floor && Visual.Basis.Y.Dot(Up) > 0.999f) Visual.Basis = orientation;
        else
        {
            float gain = floor ? 1f - MathF.Exp(-18f * dt) : MathF.Min(TurnGain * dt, 1f);
            Visual.Basis = Visual.Basis.Orthonormalized().Slerp(orientation, gain).Orthonormalized();
        }
    }

    private void StepUp(float dt)
    {
        var stride = Velocity.Slide(Up) * dt;
        if (stride.LengthSquared() < 0.000001f || !TestMove(GlobalTransform, stride, _stepContact)) return;
        var normal = _stepContact.GetNormal();
        if (normal.Y is < -0.01f or > 0.91f || stride.Dot(normal) >= 0f) return;
        var contact = _stepContact.GetPosition();
        var across = -normal.Slide(Up).Normalized();
        var probe = (contact + across * 0.04f) with { Y = GlobalPosition.Y };
        float level = MathF.Cos(FloorMaxAngle);
        if (Ray(probe + Up * (StepHeight + 0.01f), probe) is not { } tread
            || tread.Normal.Y < level || tread.Normal.Dot(normal) > 0.98f) return;
        float height = tread.Position.Y - GlobalPosition.Y;
        if (height is < 0.012f or > StepHeight) return;
        var lift = Up * (height + 0.008f);
        var raised = GlobalTransform.Translated(lift);
        float reach = Radius * MathF.Sin(FloorMaxAngle) * 0.86f;
        var assist = across * MathF.Max(0f, (contact - GlobalPosition - stride).Dot(across) - reach);
        if (TestMove(GlobalTransform, lift) || (!assist.IsZeroApprox() && TestMove(raised, assist))) return;
        if (TestMove(raised.Translated(assist), stride)) return;
        if (!TestMove(raised.Translated(stride + assist), -lift, _stepContact) || _stepContact.GetNormal().Y < level) return;
        GlobalPosition += lift + assist;
    }

    internal bool Fits(Vector3 feet)
    {
        using var query = new PhysicsShapeQueryParameters3D
        {
            Shape = _capsule, CollisionMask = CollisionMask,
            Transform = new Transform3D(Basis.Identity, feet + _capsuleCenter + Up * 0.025f)
        };
        using var contacts = (Godot.Collections.Array)GetWorld3D().DirectSpaceState.IntersectShape(query, 1);
        return contacts.Count == 0;
    }

    private readonly PhysicsPointQueryParameters3D _buried = new() { CollisionMask = BoxWorld.Solid };
    private Vector3? _open;

    private void Unbury()
    {
        const float Near = 4f;
        var centre = GlobalPosition + _capsuleCenter;
        _buried.Position = centre;
        using var overlaps = (Godot.Collections.Array)GetWorld3D().DirectSpaceState.IntersectPoint(_buried, 1);
        if (overlaps.Count == 0)
        {
            _open = GlobalPosition;
            return;
        }
        if (City?.Boxes?.Escape(centre, Radius, _capsuleCenter.Y) is { } free) GlobalPosition = free - _capsuleCenter;
        else if (_open is { } open && open.DistanceTo(GlobalPosition) < Near) GlobalPosition = open;
        else return;
        Velocity = Vector3.Zero;
        TunnelSaves++;
    }

    public void GuardTunnel(Vector3 before)
    {
        var after = GlobalPosition + _capsuleCenter;
        if (before.DistanceSquaredTo(after) < 0.0004f) return;
        if (after.Y < before.Y && !IsOnFloor()
            && Ray(before - _capsuleCenter + Up * 0.025f, GlobalPosition) is { } foot
            && foot.Normal.Y > 0.73f && foot.Position.Y > GlobalPosition.Y && Fits(foot.Position + Up * 0.012f))
        {
            GlobalPosition = foot.Position + Up * 0.012f;
            Velocity = Velocity.Slide(foot.Normal);
            ApplyFloorSnap();
            TunnelSaves++;
            return;
        }
        if (Ray(before, after) is not { } hit) return;
        var n = hit.Normal.Dot(after - before) > 0f ? -hit.Normal : hit.Normal;
        float reach = MathF.Abs(n.Y) * _capsuleCenter.Y + (1f - MathF.Abs(n.Y)) * Radius + 0.03f;
        GlobalPosition = hit.Position + n * reach - _capsuleCenter;
        if (Velocity.Dot(n) < 0f) Velocity = Velocity.Slide(n);
        TunnelSaves++;
    }

    private string SurfaceAlong(Vector3 way)
    {
        var root = GlobalPosition + RootOffset;
        return Ray(root, root + way * 1.6f)?.Surface() ?? "DEFAULT";
    }

    private protected virtual float Stomps => 1f;

    private void Footstep(ClipSignal signal)
    {
        string kind = Visual.Basis.Y.Y > 0.8f ? "GROUND_FOOTSTEP"
            : Motion.Selected.StartsWith("Wall_Run") ? "WALL_FOOTSTEP" : "WALL_CRAWLSTEP";
        float volume = signal.Arg(0).Equals("Walk", StringComparison.OrdinalIgnoreCase) ? 0.5f : 1f;
        Sounds?.Foley(kind + (signal.Is("FOOTSTEP_L") ? "_L" : "_R"), SurfaceAlong(-Visual.Basis.Y), volume * Stomps, "FOOTSTEP");
    }

    public void FireSignals()
    {
        var signals = Motion.TakeSignals();
        foreach (var signal in signals)
        {
            Heeds(signal);
            if (signal.Is("FOOTSTEP_L") || signal.Is("FOOTSTEP_R")) Footstep(signal);
            else if (signal.Is("SOUND_GROUP") && signal.Arg(0).Equals("ATTACH_TO_WALL", StringComparison.OrdinalIgnoreCase)
                && Sounds?.Has("ATTACH_TO_WALL") == false)
                Sounds.Foley("ATTACH_TO_WALL", SurfaceAlong(-Visual.Basis.Y), 1f);
            else if (signal.Is("SOUND_GROUP") || signal.Is("ATTACK_WHOOSH_SOUND")) Sounds?.Play(signal.Arg(0), 1f);
            else if (signal.Is("SAY_SOUND_GROUP")) Sounds?.Say(signal.Arg(0), signal.Arg(1), signal.Arg(2));
            else if (signal.Is("MO_START") && Streak is { } art && Rig.FindBone(signal.Bone) is >= 0 and var limb)
                MotionTrail.Leave(GetParent(), art, () => IsInstanceValid(Rig) ? (Rig.GlobalTransform * Rig.GetBoneGlobalPose(limb)).Origin : null, () => GlobalPosition + Chest);
        }
        _web.Signals(this, signals);
    }

    private protected virtual void Heeds(ClipSignal signal) { }

    protected virtual void Land(float impact, Vector2 move)
    {
        LandSound();
        if (Motion.Selected is "DiveFall" or "DiveFallCycle") PlayOnce("DiveToRoll");
        else PlayOnce(move.IsZeroApprox() ? "StdJumpLandToIdl" : "StdJumpLandToRun", 0.33f);
    }

    protected void LandSound() =>
        Sounds?.Foley("JUMP_LAND", SurfaceAlong(-Up), Math.Clamp((_peak - GlobalPosition.Y) / 10f, 0f, 1f));

    private void WallLeap(float dt)
    {
        if (_wallLaunch <= 0f) return;
        if (Line != WebLine.None || Wall != Vector3.Zero || !Air.OffWall)
        {
            _wallLaunch = 0f;
            _nextFly = "";
        }
        else if ((_wallLaunch -= dt) <= 0.00001f) FinishLeap();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (RaceLocked || Frozen || Pace < 0.01f || Dives(dt))
        {
            CameraStep(dt);
            return;
        }
        var move = Movement();
        if (move.Length() < RestStick) move = Vector2.Zero;
        var forward = Vector3.Forward.Rotated(Up, Yaw);
        var direction = Course(move);
        Controls.Step(dt);
        ReadButtons(dt);
        RideOn();
        bool walk = !move.IsZeroApprox() && move.Length() < RunStick;
        bool grounded = IsOnFloor();
        if (_wallLaunch > 0f) Coyote = 0f;
        else if (grounded || Wall != Vector3.Zero)
        {
            if (Line == WebLine.None) Air.Begin();
            Coyote = 0.11f;
        }
        else Coyote -= dt;
        WallCooldown -= dt;
        if (Line == WebLine.None && Wall == Vector3.Zero) _offWeb += dt;
        Swing.Cooldown = MathF.Max(0f, Swing.Cooldown - dt);
        ActionTime -= dt;
        if (!move.IsZeroApprox() && (Action.StartsWith("Fidget") || Action == "StdJumpLandToIdl")) ActionTime = 0f;
        if (_led)
        {
            Controls.Zip = Controls.Pending = Controls.ThrowWeb = false;
            LeadOn(dt);
            CameraStep(dt);
            _web.UpdateStrand(this, GlobalPosition + Chest, dt);
            return;
        }
        if (Rounding)
        {
            JumpBuffer = 0f;
            Controls.Zip = Controls.Pending = Controls.ThrowWeb = false;
            WallStep(direction, dt);
            Travel(dt, move, walk, grounded);
            CameraStep(dt);
            _web.UpdateStrand(this, GlobalPosition + Chest, dt);
            return;
        }
        if (MountStep(move, dt))
        {
            CameraStep(dt);
            _web.UpdateStrand(this, GlobalPosition + Chest, dt);
            return;
        }
        if (AssaultStep(direction, dt))
        {
            CameraStep(dt);
            _web.UpdateStrand(this, GlobalPosition + Chest, dt);
            return;
        }
        if (PlightStep(dt))
        {
            if (_doll is { } doll) Tumble(doll, dt);
            else if (_drawn is { } from) DrawnStep(from, dt);
            else Travel(dt, Vector2.Zero, false, grounded);
            CameraStep(dt);
            _web.UpdateStrand(this, GlobalPosition + Chest, dt);
            return;
        }
        StayInside(dt);
        if (Clings && (Line != WebLine.Zip || !WebZip.Crawling && WebZip.Travel > 0f) && WallCooldown <= 0f && _wallLaunch <= 0f) TryWall(direction);
        WebInput(direction, forward, dt);
        if (Line != WebLine.Swing) _boostPressed = false;
        WallLeap(dt);
        if (JumpBuffer > 0f || (Line == WebLine.Zip && !WebZip.Crawling && WebZip.JumpQueued
            && WebZip.Elapsed + 0.00001f >= WebZip.ReleaseTime))
        {
            Jump(direction);
            JumpBuffer -= dt;
        }
        if (Line == WebLine.Swing) SwingStep(direction, dt);
        else
        {
            if (Line == WebLine.Zip) Velocity = WebZip.Advance(this, direction, dt);
            else if (Wall != Vector3.Zero) WallStep(direction, dt);
            else GroundAirStep(direction, walk ? WalkSpeed : RunSpeed, dt);
        }
        Travel(dt, move, walk, grounded);
        CameraStep(dt);
        var origin = GlobalPosition + Chest;
        if (Line != WebLine.None && Hand >= 0) origin = Rig.ToGlobal(Rig.GetBoneGlobalPose(Hand) * _web.Grip);
        _web.UpdateStrand(this, origin, dt);
    }

    private void CatchUp(float dt)
    {
        if (_lag != Vector3.Zero)
        {
            for (int i = 0; i < GetSlideCollisionCount(); ++i)
            {
                using var touch = GetSlideCollision(i);
                if (touch.GetNormal() is var normal && _lag.Dot(normal) < 0f) _lag = _lag.Slide(normal);
            }
            Velocity += _lag;
            _lag = Vector3.Zero;
        }
        if (Line == WebLine.Swing) Velocity = Swing.Drag(Velocity, dt);
        else if (Line == WebLine.None && Wall == Vector3.Zero && !IsOnFloor()) Velocity = AirControl.Drag(this, Velocity, dt);
    }

    private void Travel(float dt, Vector2 move, bool walk, bool grounded)
    {
        float speed = Velocity.Length(), impact = Velocity.Y;
        if (GlobalPosition.DistanceSquaredTo(_left) > 1f) _peak = GlobalPosition.Y;
        var center = GlobalPosition + _capsuleCenter;
        if (Wall != Vector3.Zero || Line == WebLine.Zip && WebZip.Crawling)
        {
            uint solid = CollisionMask;
            CollisionMask = 0;
            MoveAndSlide();
            CollisionMask = solid;
        }
        else
        {
            if (_plight != Plight.Held) Unbury();
            if (grounded && Line == WebLine.None && Velocity.Y <= 0f) StepUp(dt);
            SweptAlong(dt);
            _lag += _push * 0.5f;
            _push = Vector3.Zero;
            Velocity -= _lag;
            MoveAndSlide();
            GuardTunnel(center);
            CatchUp(dt);
            Stands();
        }
        if (Line == WebLine.Zip) ZipFinish();
        if (Drowned())
        {
            GoesUnder();
            grounded = true;
        }
        bool exiting = ActionTime > 0f && Action.StartsWith("JumpFromSwing");
        if (IsOnFloor() && !grounded && (impact < -2f || exiting) && Wall == Vector3.Zero && Line == WebLine.None)
        {
            HardLanding(_peak - GlobalPosition.Y);
            if (!Stricken) Land(impact, move);
        }
        else if (IsOnFloor() && Action is "CrawlToAir" or "CombatFall" or "JumpToFly" or "DiveFall") ActionTime = MathF.Min(ActionTime, 0f);
        _peak = IsOnFloor() || Wall != Vector3.Zero || Line != WebLine.None
            ? GlobalPosition.Y : MathF.Max(_peak, GlobalPosition.Y);
        _left = GlobalPosition;
        if (Line == WebLine.Swing && IsOnWall())
        {
            _sinceTouch = 0f;
            _touched = GetWallNormal();
            SwingWall(_touched, speed);
        }
        Animate(dt, move, walk);
        FireSignals();
        if (!_cut) return;
        _cut = false;
        ResetPhysicsInterpolation();
    }
}
