using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;

namespace SpiderBrowser.Player;

public partial class AgentVenom : Venom
{
    private const float Dashing = 31f, DashTime = 0.3f, HopUp = 4.6f, Patience = 0.22f, FullCharge = 1f, Lowest = 9f, Highest = 34f, WallPush = 10f;
    private const float Sees = 0.9f, Tallest = 2.7f, Shortest = 0.36f;
    private const int Dashes = 2;
    private float _sprint = 17f, _charge = -1f, _leap = -1f, _dash, _skid;
    private int _dashed;
    private const float Grace = 0.14f, Settling = 13f, Popped = 7f;
    private float _aloft;
    private string _tread = "";
    private Vector3 _slip, _stood;
    private bool _pulled, _fast, _holds;
    private float _held, _leapLeft, _smoke;
    private Vector3 _dashWay;
    private float _paused = 1f;
    internal Action? Arming { get; set; }
    private Basis _tilt = Basis.Identity;
    private Tendrils? _tendrils;

    internal override bool Huge => false;
    internal override bool Feared => true;
    internal override Reaches Inwards => new(1.7f, 1.6f, 1f, 0.5f, 1.8f, 1.1f);
    internal override Reaches Outwards => new(1.1f, 1.3f, 1f, 0.4f, 1.4f, 1f);
    internal override float Takeoffs => 0.6f;
    private protected override bool Starves => City is { VenomHungers: true };
    private protected override bool Sated => _deed == Deed.Consume;
    private protected override string Pleads => "CONSUME SOMEONE WITH \"E\"!";
    protected override (float Back, float Down) Clinging => (0.2f, 0.4f);

    public bool Dashed => _dash > 0f;
    public int DashesLeft => Dashes - _dashed;
    public bool Sprints => _fast;
    public float Charge => MathF.Max(0f, _charge);

    public override void _Ready()
    {
        base._Ready();
        if (Rig == null) return;
        Controls.LatchPress = false;
        ((VenomEffects)Web).Claws = false;
        _tendrils = Tendrils.Grow(Rig);
        Outfits();
        Arming?.Invoke();
        Sprouts();
    }

    private static bool SprintHeld => !Deaf && !s_sights && (Binds.Down(Key.Shift) || Binds.Down(JoyAxis.TriggerRight));
    private bool Free => !Deaf && !Frozen && !RaceLocked && !Led && !Stricken && !Down && !Mounted;

    public override void _Input(InputEvent input)
    {
        if (Frontend.ChatBox.Writes) return;
        var read = Binds.Read(input);
        switch (read)
        {
            case InputEventKey { PhysicalKeycode: Key.Space or Key.Enter } or InputEventJoypadButton { ButtonIndex: JoyButton.A } or InputEventMouseButton { ButtonIndex: MouseButton.Left } when _wheel is { Shown: true } wheel:
                if (read.IsPressed() && !read.IsEcho()) wheel.Enter();
                return;
            case InputEventKey { PhysicalKeycode: Key.R } or InputEventJoypadButton { ButtonIndex: JoyButton.RightStick } or InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } when Scoped:
                if (read.IsPressed() && !read.IsEcho()) Rezoom();
                return;
            case InputEventKey { PhysicalKeycode: Key.Shift } key when !RaceLocked:
                if (key is { Pressed: true, Echo: false }) PressSprint();
                return;
            case InputEventJoypadMotion { Axis: JoyAxis.TriggerRight } pull when !RaceLocked:
                bool pulled = pull.AxisValue > 0.5f;
                if (pulled && !_pulled) PressSprint();
                _pulled = pulled;
                return;
            case InputEventKey { PhysicalKeycode: Key.Space } key when !RaceLocked:
                if (!key.Echo) PressJump(key.Pressed);
                return;
            case InputEventJoypadButton { ButtonIndex: JoyButton.A } button when !RaceLocked:
                PressJump(button.Pressed);
                return;
            case InputEventKey { PhysicalKeycode: Key.F } key when Burdened:
                if (!key.Echo) PressThrow(key.Pressed);
                return;
            case InputEventJoypadButton { ButtonIndex: JoyButton.B } button when Burdened:
                PressThrow(button.Pressed);
                return;
            case InputEventKey { PhysicalKeycode: Key.G } key when !RaceLocked:
                if (!key.Echo) Choose(key.Pressed);
                return;
            case InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder } button when !RaceLocked:
                Choose(button.Pressed);
                return;
            case InputEventMouseMotion motion when _wheel is { Open: true } wheel:
                wheel.Move(motion.ScreenRelative);
                return;
        }
        base._Input(input);
        Controls.Pending = Controls.Zip = Controls.ThrowWeb = false;
    }

    public void PressSprint()
    {
        if (s_sights || !Free || IsOnFloor() || Wall != Vector3.Zero || _dashed >= Dashes || Burdened || CurrentAttack != null) return;
        var way = Pushed is var push && push != Vector3.Zero ? push.Normalized() : Facing.Slide(Up).Normalized();
        if (way.IsZeroApprox()) way = Vector3.Forward.Rotated(Up, Yaw);
        (_dash, _dashWay, Facing) = (DashTime, way, way);
        ++_dashed;
        Coyote = 0f;
        Air.Begin(JumpType.Charged);
        PlayOnce("agent_dash");
        Motion.Snap(Action);
        Flash(AgentEffects.Dash, Middle);
        Input.StartJoyVibration(0, 0.25f, 0.35f, 0.1f);
    }

    public void PressJump(bool pressed)
    {
        if (!pressed)
        {
            if (_charge >= Patience) (_leap, _leapLeft) = (Math.Clamp((_charge - Patience) / FullCharge, 0f, 1f), 0.35f);
            else if (_charge >= 0f || _holds && _held < Patience) JumpBuffer = 0.14f;
            (_charge, _holds) = (-1f, false);
            return;
        }
        if (!Free || !Allows("jump") || Rooted || _load != null) return;
        (_holds, _held) = (true, 0f);
        if (IsOnFloor() || Wall != Vector3.Zero || Coyote > 0f) _charge = 0f;
    }

    public override void ClearInput()
    {
        base.ClearInput();
        (_charge, _leap, _pulled, _holds) = (-1f, -1f, false, false);
        Shuts();
    }

    private protected override void Renew()
    {
        LetGo();
        _tendrils?.Clear();
        Shuts();
        (_dash, _dashed, _skid) = (0f, 0, 0f);
        base.Renew();
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
        bool based = IsOnFloor() || Wall != Vector3.Zero;
        if (based) _dashed = 0;
        _held += dt;
        if (Rooted || _load != null) (_charge, _holds) = (-1f, false);
        else if (_holds && based) _charge = _charge < 0f ? 0f : _charge + dt;
        if (_charge > Patience && based) Smokes(dt);
        if (_leap < 0f) return;
        bool springs = based || Coyote > 0f || ActionTime > 0f && (Action == "agent_top" || Hurdles);
        if (Rooted || !springs && (_leapLeft -= dt) <= 0f) _leap = -1f;
        if (_leap < 0f || !springs) return;
        float share = _leap;
        _leap = -1f;
        Flash(share > 0.35f && Wall == Vector3.Zero ? AgentEffects.Bound : AgentEffects.Hop, Wall != Vector3.Zero ? Middle : Foot);
        Bounds(Mathf.Lerp(Lowest, Highest, share) * Of(Gene.Leap), Mathf.Lerp(RunSpeed + 1f, 27f, share), direction, "SuperJumpLaunch");
        Input.StartJoyVibration(0, 0.4f * share, 0.6f * share, 0.15f);
    }

    private void Smokes(float dt)
    {
        float full = Math.Clamp((_charge - Patience) / FullCharge, 0f, 1f);
        if ((_smoke -= dt) > 0f) return;
        _smoke = Mathf.Lerp(0.13f, 0.07f, full);
        var up = Wall != Vector3.Zero ? Wall : Up;
        var aside = (Wall != Vector3.Zero ? Up.Slide(Wall) : Vector3.Right).Normalized().Rotated(up, GD.Randf() * Mathf.Tau);
        var from = Wall != Vector3.Zero ? Middle - Wall * 0.5f : Foot;
        Flash(AgentEffects.Smokes, from + aside * Mathf.Lerp(0.35f, 0.8f, full * GD.Randf()));
    }

    protected override void Jump(Vector3 direction)
    {
        if (!IsOnFloor() && Wall == Vector3.Zero && Coyote <= 0f || Rooted || _load != null) return;
        JumpBuffer = 0f;
        float flat = Velocity.Slide(Up).Length();
        Flash(AgentEffects.Hop, Wall != Vector3.Zero ? Middle : Foot);
        Bounds(HopUp * MathF.Sqrt(Of(Gene.Leap)), MathF.Max(RunSpeed, flat), direction, flat > RunSpeed + 1.5f ? "agent_vault" : "JumpLaunch");
    }

    private void Bounds(float height, float speed, Vector3 direction, string state)
    {
        float rise = Rise(height);
        var way = direction.Slide(Up);
        way = way.LengthSquared() > 0.01f ? way.Normalized() : Vector3.Zero;
        if (Wall != Vector3.Zero)
        {
            var off = Wall.Slide(Up).Normalized();
            if (off.IsZeroApprox()) off = Facing.Slide(Up).Normalized();
            bool climbs = Facing.Y > 0.5f && way == Vector3.Zero;
            LeaveWall();
            WallCooldown = 0.35f;
            Facing = climbs ? -off : off;
            Velocity = off * WallPush + Up * rise;
            City?.RaceWallJump(Middle);
        }
        else
        {
            if (way != Vector3.Zero) Facing = way;
            Velocity = way * speed + Up * rise;
        }
        (Coyote, JumpBuffer, _charge, _leap) = (0f, 0f, -1f, -1f);
        Air.Begin(JumpType.Charged);
        PlayOnce(state);
        Motion.Snap(Action);
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        if (Trains(direction, dt)) return;
        bool floor = IsOnFloor() && Velocity.Y <= 0f;
        _fast = SprintHeld && !direction.IsZeroApprox() && !Rooted;
        if (_dash > 0f && !floor)
        {
            _dash -= dt;
            float left = Math.Clamp(_dash / DashTime, 0f, 1f);
            Velocity = _dashWay * Mathf.Lerp(18f, Dashing, left) + Up * 0.6f;
            if (IsOnWall()) _dash = 0f;
            return;
        }
        _dash = 0f;
        if (Rooted && (floor || Action == "agent_liftdash"))
        {
            Velocity = _drive - Up * (floor ? 0.7f : 7f);
            return;
        }
        if (!floor)
        {
            base.GroundAirStep(direction, speed, dt);
            return;
        }
        float flat = Velocity.Slide(Up).Length();
        if (direction.IsZeroApprox())
        {
            _paused = flat < 0.5f ? _paused + dt : 0f;
            if (Action is "agent_start" or "agent_sprintstart") ActionTime = 0f;
        }
        else if (_paused > 0.08f)
        {
            _paused = 0f;
            if (!Burdened && ActionTime <= 0f && CurrentAttack == null && !Gunning) PlayOnce(_fast ? "agent_sprintstart" : "agent_start");
        }
        else _paused = 0f;
        if (_skid > 0f && Action == "agent_stop" && ActionTime > 0f && direction.IsZeroApprox())
        {
            float left = Math.Clamp(ActionTime / Motion.Duration(Action), 0f, 1f);
            Velocity = Facing.Slide(Up).Normalized() * (_skid * left * left) - Up * 0.7f;
            return;
        }
        _skid = 0f;
        if (direction.IsZeroApprox() && flat > RunSpeed + 3f && !Burdened)
        {
            _skid = flat;
            PlayOnce("agent_stop");
            return;
        }
        if (!direction.IsZeroApprox() && (Action is "agent_stop" or "agent_land" or "SoftJmpLand" or "BigJmpLand" || ActionTime < 100f && (Action is "agent_top" or "JumpLaunch" || Array.IndexOf(Low, Action) >= 0 || Array.IndexOf(Tall, Action) >= 0 || Action.StartsWith("agent_dash")))) ActionTime = 0f;
        if (Burdened) speed = _fast ? _sprint * (_load != null ? 0.65f : 0.82f) : MathF.Min(speed, 7f);
        else if (_fast) speed = _sprint;
        base.GroundAirStep(direction, speed, dt);
    }

    private protected override bool Clings => SprintHeld && !Burdened && !Rooted && Allows("crawl");
    protected override bool Prefers(Vector3 direction) => false;

    protected override void TryWall(Vector3 direction)
    {
        if (Wall != Vector3.Zero || Leaping) return;
        if (!IsOnFloor())
        {
            if (direction.IsZeroApprox() && _dash <= 0f) return;
            base.TryWall(direction);
            if (Wall == Vector3.Zero) return;
            _dash = 0f;
            Clasp(AgentData.WallRun);
            return;
        }
        if (direction.IsZeroApprox() || Vaults(direction.Normalized())) return;
        if (Ahead(out _) is not { Kind: Bend.Foot } corner || direction.Normalized().Dot(corner.Normal) > -0.3f) return;
        _tilt = Visual.Basis.Orthonormalized();
        Scales(corner, AgentData.WallRun);
    }

    private static readonly string[] Low = ["agent_hop1", "agent_hop2"], Tall = ["agent_vault", "agent_vault2", "agent_vault3", "agent_vault4"];

    private bool Vaults(Vector3 way)
    {
        float speed = Velocity.Slide(Up).Length(), reach = Radius + Sees + 0.07f * speed;
        var knee = GlobalPosition + Up * 0.5f;
        Hit? near = null;
        var aside = way.Cross(Up) * (0.92f * Radius);
        foreach (var from in new[] { knee, knee + aside, knee - aside })
            if (Ray(from, from + way * reach) is { } met && MathF.Abs(met.Normal.Y) <= 0.5f && way.Dot(met.Normal) <= -0.35f && (near == null || way.Dot(met.Position - near.Value.Position) < 0f)) near = met;
        if (near is not { } face) return false;
        float height = 0f;
        foreach (float deep in new[] { 0.08f, 0.25f, 0.5f })
        {
            var over = face.Position + way * deep;
            if (Ray(over with { Y = GlobalPosition.Y + Tallest + 0.6f }, over with { Y = GlobalPosition.Y }) is { } top && top.Normal.Y > 0.6f) height = MathF.Max(height, top.Position.Y - GlobalPosition.Y);
        }
        if (height is < Shortest or > Tallest) return false;
        var above = GlobalPosition + Up * (height + 0.5f);
        if (Ray(above, above + way * (reach + 0.6f)) != null) return false;
        Facing = way;
        Velocity = way * MathF.Max(speed * 0.9f, 10f) + Up * Rise(height + 0.55f);
        Coyote = 0f;
        Air.Begin(JumpType.Charged);
        PlayOnce(height < 0.75f ? Low[GD.RandRange(0, Low.Length - 1)] : height < 1.6f ? Tall[GD.RandRange(0, Tall.Length - 1)] : "agent_vault");
        Motion.Snap(Action);
        return true;
    }

    private protected override string? Paces(Vector3 way)
    {
        bool runs = SprintHeld && way.Length() > 0.1f;
        if (MathF.Abs(Wall.Y) > 0.7f) return runs ? AgentData.WallRun : Runs(WallState) || WallState.StartsWith(AgentData.WallWalk) ? "Crawl_Crouch" : null;
        var high = Up.Slide(Wall).Normalized();
        var left = high.Cross(Wall);
        if (runs)
        {
            float angle = Mathf.RadToDeg(MathF.Acos(Math.Clamp(Facing.Normalized().Dot(high), -1f, 1f)));
            string side = Facing.Dot(left) > 0f ? "L" : "R";
            int wanted = angle < 24f ? 0 : angle < 66f ? 1 : angle < 112f ? 2 : angle < 158f ? 3 : 4;
            int now = !Runs(WallState) ? -1 : WallState.Length == AgentData.WallRun.Length ? angle < 90f ? 0 : 4 : WallState[^2] == 'U' ? 1 : WallState[^2] == 'D' ? 3 : 2;
            float[] edges = [24f, 66f, 112f, 158f];
            if (Math.Abs(now - wanted) == 1 && now >= 0 && MathF.Abs(angle - edges[Math.Min(now, wanted)]) < 7f) wanted = now;
            return wanted switch { 1 => $"{AgentData.WallRun}_U{side}", 2 => $"{AgentData.WallRun}_{side}", 3 => $"{AgentData.WallRun}_D{side}", _ => AgentData.WallRun };
        }
        if (way.Length() < 0.1f) return AgentData.WallIdle;
        float up = way.Dot(high), aside = way.Dot(left);
        return AgentData.WallWalk + (MathF.Abs(up) >= MathF.Abs(aside) * 0.9f ? up > 0f ? "Up" : "Down" : aside > 0f ? "Left" : "Right");
    }

    private bool Hurdles => !IsOnFloor() && ActionTime > 0f && Array.IndexOf(Tall, Action) >= 0;

    private static bool Runs(string state) => state.StartsWith(AgentData.WallRun, StringComparison.Ordinal);

    private protected override bool Flows(WallCorner corner, ref Vector3 at)
    {
        if (!Runs(WallState) || !SprintHeld || corner.Kind is not (Bend.Inside or Bend.Outside or Bend.Fence or Bend.Thin or Bend.Leap)) return false;
        var ahead = corner.Outer ? -Wall : Wall;
        if (!corner.Floor)
        {
            if (corner.Kind is not (Bend.Inside or Bend.Outside)) return false;
            Bends(corner, ahead, ref at);
            return true;
        }
        ahead = ahead.Slide(Up).Normalized();
        if (ahead.IsZeroApprox()) return false;
        bool tops = corner.Outer;
        LeaveWall();
        Facing = ahead;
        GlobalPosition = corner.Point + Up * 0.12f + (tops ? ahead * 0.1f : ahead * (Radius + 0.1f));
        Velocity = tops ? ahead * 11f + Up * 7.5f : ahead * _sprint;
        WallCooldown = 0.4f;
        Air.Begin(JumpType.Charged);
        if (tops) PlayOnce("agent_top");
        return true;
    }

    protected override void Land(float impact, Vector2 move)
    {
        LandSound();
        (_dash, _dashed) = (0f, 0);
        if (impact < -34f) Flash(AgentEffects.Crash, Foot);
        else if (impact < -15f) Flash(AgentEffects.Lands, Foot);
        if (Burdened) return;
        bool still = move.IsZeroApprox();
        if (impact < -34f && still) PlayOnce("BigJmpLand");
        else if (still) PlayOnce("SoftJmpLand");
        else if (impact < -14f) PlayOnce("SoftJmpLandToRun", 0.3f);
        else return;
        Motion.Snap(Action);
    }

    private const float Plunges = -25f, Deep = 32f, Rights = 0.42f;
    private static readonly string[] Launches = ["SuperJumpLaunch", "JumpLaunch"];

    protected override string FallPose()
    {
        bool dives = Motion.Selected is "agent_dive" or "agent_diving";
        if (Velocity.Y > Plunges) return "JumpToFly";
        var from = Visual.GlobalPosition;
        if (dives)
        {
            if (Ray(from, from + Up * (Velocity.Y * Rights)) == null) return "agent_diving";
            PlayOnce("agent_undive");
            return Action;
        }
        if (Motion.Selected == "agent_undive" || Gunning || Rooted || Ray(from, from - Up * Deep) != null) return "JumpToFly";
        PlayOnce("agent_dive");
        return Action;
    }

    private void Plunge()
    {
        if (IsOnFloor() || Wall != Vector3.Zero || Rooted || Burdened) return;
        if (ActionTime > 0f && ActionTime < 100f && (Velocity.Y < -3f && Array.IndexOf(Launches, Action) >= 0 || Action is "agent_start" or "agent_sprintstart" or "agent_landrun" or "SoftJmpLandToRun")) ActionTime = 0f;
        else if (ActionTime > 0f && Action == "agent_dive")
        {
            var from = Visual.GlobalPosition;
            if (Ray(from, from + Up * (Velocity.Y * Rights)) != null) PlayOnce("agent_undive");
        }
    }

    private protected override string Poses(string state) => Drills(Postures(state), IsOnFloor());

    private string Postures(string state)
    {
        bool floor = IsOnFloor();
        if (Burdened && !Rooted)
        {
            if (ActionTime > 0f && ActionTime < 100f) ActionTime = 0f;
            bool car = _load != null;
            if (Winding && state is not ("RUN" or "Walk"))
            {
                string winds = car ? "agent_heavewind" : "agent_wind";
                return _wind < Motion.Duration(winds) - 0.02f ? winds : car ? "agent_heavehold" : "agent_windhold";
            }
            return !floor ? car ? "agent_carry" : "agent_hold" : state switch
            {
                "RUN" when _fast => car ? "agent_carrysprint" : "agent_holdsprint", "RUN" => car ? "agent_carryrun" : "agent_holdrun", "Walk" => car ? "agent_carrywalk" : "agent_holdwalk", _ => car ? "agent_carry" : "agent_hold"
            };
        }
        if (floor) (_aloft, _tread) = (0f, state == "RUN" && Velocity.Slide(Up).Length() > RunSpeed + 2.5f ? AgentData.Sprint : state is "RUN" or "Walk" ? state : state is "agent_start" or "agent_sprintstart" ? "RUN" : "");
        else if (_tread != "" && (ActionTime > 0f || Wall != Vector3.Zero || Velocity.Y >= 1f)) _tread = "";
        else if (_tread != "" && _aloft < Grace) return _tread;
        else if (_tread != "")
        {
            string trips = _tread == "Walk" ? "agent_ledge" : "agent_ledgerun";
            _tread = "";
            if (!Gunning && !Rooted)
            {
                PlayOnce(trips);
                return trips;
            }
        }
        if (floor && state == "RUN" && Velocity.Slide(Up).Length() > RunSpeed + 2.5f) return AgentData.Sprint;
        if (floor && _charge > 0.12f && state is not ("RUN" or "Walk"))
        {
            ActionTime = 0f;
            return "agent_charge";
        }
        return state;
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        Plunge();
        base.Animate(dt, _dash > 0f && !IsOnFloor() ? Vector2.Zero : move, walk);
        if (Wall != Vector3.Zero)
        {
            var stance = WallState.StartsWith(AgentData.WallWalk) ? Basis.LookingAt(Up.Slide(Wall).Normalized(), Wall) : Visual.Basis.Orthonormalized();
            _tilt = _tilt.Slerp(stance, 1f - MathF.Exp(-16f * dt)).Orthonormalized();
            if (Runs(WallState) || WallState.StartsWith(AgentData.WallWalk)) Visual.Basis = _tilt;
        }
        else _tilt = Visual.Basis.Orthonormalized();
    }

    private void Settles(float dt)
    {
        var at = Visual.GlobalPosition;
        var step = at - _stood;
        float most = MathF.Max(9f, MathF.Min(Velocity.Length(), Wall != Vector3.Zero ? 17f : 36f)) * dt * 1.35f + 0.03f, far = step.Length();
        _stood = at;
        if (far > Popped) _slip = Vector3.Zero;
        else if (far > most) _slip -= step * (1f - most / far);
        _slip *= MathF.Exp(-Settling * dt);
        if (_slip.LengthSquared() < 1e-5f) _slip = Vector3.Zero;
        else Visual.GlobalPosition = at + _slip;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_slip != Vector3.Zero) Visual.GlobalPosition -= _slip;
        _aloft += (float)delta;
        Aiming((float)delta);
        base._PhysicsProcess(delta);
        Settles((float)delta);
        Chooses((float)delta);
        Deeds((float)delta);
        Looks((float)delta);
        Flights((float)delta);
        Hunts((float)delta);
    }
}
