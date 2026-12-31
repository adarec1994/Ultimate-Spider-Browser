using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

public partial class Rhino : Venom
{
    private protected enum Rush { None, Charges, Skids, Crashes, Soars, Lands, Dives, Slams, Winds }

    private const float Fastest = 23.4f, Gains = 17f, Setoff = 9f, Skidded = 13f, Burdened = 0.75f, Quickens = 26f, Brakes = 34f;
    private const float Soft = 1.5f, Mends = 4f, Mending = 8f;
    private protected Rush _rush;
    private protected float _speed, _since;
    private protected float _top;
    private float _blocked, _swept, _shoves, _mended, _clock, _nudge;
    private protected bool _spent;
    private bool _stood;
    private int _beat;

    internal RhinoEffects? Effects { get; set; }
    public string Rushing => _rush.ToString();
    public float Speed => _speed;
    internal override bool Withstands => true;
    internal override float Breadth => 1.9f;
    internal override float Slimness => 1.3f;
    private protected override float Framed => 2.3f;
    private protected override float Closest => 1.6f;
    protected override bool Lunges => true;
    protected override bool Occupied => base.Occupied || Gripping || _rush != Rush.None;
    protected override bool Unmoved => base.Unmoved || Gripping || _rush != Rush.None || Attacking != "";
    private protected override bool Clings => false;
    private protected override bool Starves => false;
    private protected override uint Trigger => RhinoData.Blasts;
    private protected override bool Catches(in Blow blow, bool lands) => !lands && !(blow.Reaction is "Enter_Prop_Physics" or "Car_Combat_Damage_Physics" or "Electro_Eject" && blow.Amount >= Heavy);
    private protected override string? Otherwise(string category) => RhinoData.Reeling;
    private const float Heavy = 9f;

    private protected Vector3 Onward => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    private protected Vector3 Gaze => Vector3.Forward.Rotated(Up, Yaw);
    private protected Vector3 Foot => GlobalPosition + Up * 0.05f;
    private protected bool Triggered => Controls.Swing != 0;
    private Hit? Ground(Vector3 at) => Ray(at + Up * 1.2f, at + Vector3.Down * 2.5f, BoxWorld.Solid);

    private protected void Flash(uint what, Vector3 at) => City?.Life?.Flash(Impacts, what, at);

    internal override void Shows(uint what, Vector3 at)
    {
        if (GetParent() is { } world) Effects?.Show(world, what, at, Ground);
    }

    private protected override float Tempo(string state) => state switch
    {
        "RUN" => Math.Clamp(Velocity.Slide(Up).Length() / RunSpeed, 0.55f, 1.1f),
        "Walk" => Math.Clamp(Velocity.Slide(Up).Length() / WalkSpeed, 0.6f, 1.1f),
        RhinoData.Charging => Math.Clamp(_speed / Fastest, 0.6f, 1.1f),
        _ => 1f
    };

    private protected override string Poses(string state) => state == "idle" && HoldsSomeone ? RhinoData.Holding : state;

    private protected void Enters(Rush rush, string state, bool stays = false)
    {
        (_rush, _since) = (rush, 0f);
        PlayOnce(state);
        if (stays) ActionTime = float.PositiveInfinity;
    }

    private protected void Halts()
    {
        if (_rush == Rush.None) return;
        _rush = Rush.None;
        ActionTime = 0f;
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        bool both = Controls.Zip;
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
        if (!Triggered) _spent = false;
        if (Gripping) return;
        if (both && _rush is Rush.None or Rush.Charges && IsOnFloor())
        {
            Halts();
            _spent = true;
            Unleashes(direction);
            return;
        }
        if (_rush == Rush.None && Triggered && !_spent && IsOnFloor() && Allows("super_jump")) Charges(MathF.Max(Velocity.Slide(Up).Length(), Setoff));
        else if (_rush == Rush.Charges && !Triggered) Skids();
    }

    private protected virtual void Unleashes(Vector3 direction) => Begin(RhinoData.Waving, null, direction);

    private protected void Swings(Vector3 want, float most) =>
        Facing = Onward.Rotated(Up, Math.Clamp(Onward.SignedAngleTo(want, Up), -most, most)).Normalized();

    private protected override (IMark? Mark, int Zone) Seeks(CityLife life, Vector3 way, bool web) =>
        base.Seeks(life, way, web) is var found && found.Zone > CityLife.Targeted && Pushed == Vector3.Zero && IsOnFloor() && base.Seeks(life, Gaze, web) is { Zone: <= CityLife.Targeted } seen ? seen : found;

    private void Charges(float speed)
    {
        (_speed, _blocked, _swept, _nudge, _stood) = (speed, 0f, 0f, 0f, Velocity.Slide(Up).LengthSquared() < 4f);
        Enters(Rush.Charges, RhinoData.Charging, true);
        City?.BeginPropAttack();
        if (GD.Randf() < 0.3f) Sounds?.Say("attack_leap", "2", "1");
    }

    private void Skids()
    {
        if (_speed < Skidded)
        {
            Halts();
            return;
        }
        Enters(Rush.Skids, RhinoData.Skidding);
        Sounds?.Play("rhi_arm_down_generic", 0.6f);
    }

    protected override void PressAttack(string button)
    {
        if (Gripping)
        {
            if (button == "Punch") Smash();
            else Grind();
            return;
        }
        switch (_rush)
        {
            case Rush.Charges:
                float speed = _speed;
                Halts();
                if (Begin(button == "Punch" ? RhinoData.Bashing : RhinoData.Ramming, null, Vector3.Zero)) _speed = speed;
                return;
            case Rush.Soars:
                Plunges();
                return;
            case Rush.Dives or Rush.Crashes or Rush.Winds: return;
            case Rush.Skids or Rush.Lands or Rush.Slams:
                if (_since < Regains) return;
                Halts();
                break;
            case Rush.None when !IsOnFloor() && !Stricken && !Down && CurrentAttack == null:
                Plunges();
                return;
        }
        base.PressAttack(button);
    }

    private const float Regains = 0.4f, Again = 14f, Weighty = 24f, Launches = 14f, Swoops = 18f, Hangs = 0.12f, Plummets = 150f, Deepest = 52f;

    protected override void Jump(Vector3 direction)
    {
        if (_rush == Rush.Charges)
        {
            JumpBuffer = 0f;
            Soars();
            return;
        }
        if (Gripping && !HoldsSomeone || _rush != Rush.None && (_since < Regains || _rush is Rush.Soars or Rush.Dives or Rush.Crashes or Rush.Winds))
        {
            JumpBuffer = 0f;
            return;
        }
        Halts();
        base.Jump(direction);
        if (Action == "JumpLaunch" && !IsOnFloor() | Velocity.Y > 0f) Flash(RhinoEffects.Treads, Foot);
    }

    private void Soars()
    {
        float speed = MathF.Max(_speed, Swoops);
        Enters(Rush.Soars, RhinoData.Leaping);
        _speed = speed;
        Coyote = 0f;
        Air.Begin(JumpType.Run);
        Velocity = Onward * speed + Up * Launches;
        _top = GlobalPosition.Y;
        Flash(RhinoEffects.Lands, Foot);
        Sounds?.Play("rhi_dashpch", 1f);
        if (GD.Randf() < 0.5f) Sounds?.Say("attack_leap", "2", "1");
    }

    private protected void Plunges()
    {
        Enters(Rush.Dives, RhinoData.Diving, true);
        _top = GlobalPosition.Y;
        Coyote = 0f;
        Sounds?.Play("rhi_doublefistslam", 1f);
        if (GD.Randf() < 0.4f) Sounds?.Say("attack_smash", "2", "1");
    }

    private protected float Dropped => Math.Clamp((_top - GlobalPosition.Y) / 25f, 0f, 1f);

    protected override void Land(float impact, Vector2 move)
    {
        switch (_rush)
        {
            case Rush.Charges: return;
            case Rush.Soars:
                float speed = _speed;
                Enters(Rush.Lands, RhinoData.Touching);
                _speed = speed;
                Motion.Snap(Action);
                Quake(Reached(2.6f), 4.2f + 1.5f * Dropped, 22f, "RHINO_LEAP");
                return;
            case Rush.Dives:
                Enters(Rush.Slams, RhinoData.Slamming);
                Motion.Snap(Action);
                Quake(Reached(2.4f), 4.2f + 2.6f * Dropped, 24f + 16f * Dropped, "RHINO_SLAM");
                return;
        }
        Halts();
        bool big = impact < -19f;
        Sounds?.Play("rhi_fist_punch_ground", Math.Clamp(-impact / 26f, 0.15f, 1f));
        if (big) Quake(Foot, 3.4f, 14f, "RHINO_LAND");
        else Flash(RhinoEffects.Lands, Foot);
        PlayOnce(big && move.IsZeroApprox() ? "BigJmpLand" : "SoftJmpLand");
        Motion.Snap(Action);
    }

    protected override void HardLanding(float drop)
    {
        if (drop > 90f) base.HardLanding(drop - 30f);
    }

    private protected Vector3 Reached(float ahead) => Ground(GlobalPosition + Onward * ahead) is { } ground ? ground.Position : GlobalPosition + Onward * ahead;

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        switch (_rush)
        {
            case Rush.Charges when IsOnFloor() || _since < 0.1f || Ray(GlobalPosition + Up * 0.5f, GlobalPosition + Vector3.Down * 0.9f) != null: Gallops(direction, dt); return;
            case Rush.Charges:
                Enters(Rush.Soars, RhinoData.Soaring, true);
                _top = GlobalPosition.Y;
                Flies(direction, dt);
                return;
            case Rush.Soars: Flies(direction, dt); return;
            case Rush.Dives: Falls(direction, dt); return;
            case Rush.Crashes:
                Velocity = -Onward * MathF.Max(0f, 5f - 14f * _since) - Up * (IsOnFloor() ? 0.7f : 9f);
                return;
            case Rush.Skids or Rush.Lands or Rush.Slams:
                Slides(dt);
                return;
        }
        if (Rooted)
        {
            Slides(dt);
            return;
        }
        if (!IsOnFloor() || Velocity.Y > 0f) base.GroundAirStep(direction, speed, dt);
        else Strides(direction, HoldsSomeone ? speed * Burdened : speed, dt);
    }

    private void Strides(Vector3 direction, float speed, float dt)
    {
        var heading = Onward;
        float target = 0f;
        if (!direction.IsZeroApprox())
        {
            var want = direction.Normalized();
            heading = Turn(heading, want, Up, dt, 8f, 0.9999f);
            Facing = heading;
            target = speed * MathF.Max(0.25f, heading.Dot(want));
        }
        float now = MathF.Max(0f, Velocity.Slide(Up).Dot(heading));
        Velocity = heading * Mathf.MoveToward(now, target, (target > now ? Quickens : Brakes) * dt) - Up * 0.7f;
    }

    private protected virtual void Slides(float dt)
    {
        var step = Vector3.Zero;
        if (ActionTime > 0f && !float.IsInfinity(ActionTime) && Motion.Selected == Action)
        {
            float now = Motion.Duration(Action) - ActionTime;
            step = Carry(Action, now - dt, now).Slide(Up) / dt * (_rush is Rush.Skids or Rush.Lands ? Math.Clamp(_speed / Fastest, 0.4f, 1.1f) : 1f);
        }
        if (_hold == Hold.Reaches) step = Closes(dt);
        Velocity = IsOnFloor() ? step - Up * 0.7f : step + Up * (Velocity.Y - 9.8f * 3f * dt);
    }

    private void Gallops(Vector3 direction, float dt)
    {
        if (_stood && direction.IsZeroApprox() && _since < 0.4f) direction = Gaze;
        var heading = Onward;
        if (!direction.IsZeroApprox())
        {
            float most = Mathf.Lerp(7f, 1.9f, Math.Clamp((_speed - 8f) / 12f, 0f, 1f)) * dt;
            heading = heading.Rotated(Up, Math.Clamp(heading.SignedAngleTo(direction.Normalized(), Up), -most, most)).Normalized();
        }
        Facing = heading;
        _speed = Mathf.MoveToward(_speed, Fastest, Gains * dt);
        Velocity = heading * _speed + heading.Cross(Up) * _nudge - Up * (IsOnFloor() ? 0.7f : 7f);
        _nudge = Mathf.MoveToward(_nudge, 0f, 60f * dt);
    }

    private void Flies(Vector3 direction, float dt)
    {
        if (Action == RhinoData.Leaping && ActionTime <= 0.02f)
        {
            PlayOnce(RhinoData.Soaring);
            ActionTime = float.PositiveInfinity;
        }
        _top = MathF.Max(_top, GlobalPosition.Y);
        var flat = Velocity.Slide(Up);
        if (!direction.IsZeroApprox()) flat = flat.Lerp(direction.Normalized() * MathF.Max(8f, flat.Length()), 1f - MathF.Exp(-1.6f * dt));
        if (flat.LengthSquared() > 4f) Facing = flat.Normalized();
        Velocity = flat + Up * (Velocity.Y - Weighty * dt);
    }

    private void Falls(Vector3 direction, float dt)
    {
        _top = MathF.Max(_top, GlobalPosition.Y);
        var flat = Velocity.Slide(Up).Lerp(direction * 7f, 1f - MathF.Exp(-4f * dt));
        Velocity = flat + Up * (_since < Hangs ? MathF.Max(Velocity.Y, 0f) * 0.8f : MathF.Max(Velocity.Y - Plummets * dt, -Deepest));
    }

    private protected override void Renew()
    {
        Forgets();
        base.Renew();
    }

    protected override void Interrupted()
    {
        base.Interrupted();
        Forgets();
    }

    private protected virtual void Forgets()
    {
        LetsGo();
        _rush = Rush.None;
        _speed = 0f;
    }

    private protected override void ClimbOut(Transform3D mark)
    {
        var ahead = -mark.Basis.Z.Slide(Up).Normalized();
        Revive();
        GlobalPosition = (Quay(mark)?.Ledge ?? mark.Origin) + ahead * 1.4f + Up * 0.05f;
        Turned(ahead);
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        _since += dt;
        if (Stricken || Down || Underwater) _rush = Rush.None;
        Settles(dt);
        Grips(dt);
        var before = GlobalPosition;
        base._PhysicsProcess(delta);
        if (_rush == Rush.Charges) Bulldozes(before, dt);
        else Shoulders(dt);
        Rolls(dt);
        Carries(dt);
        Heals(dt);
        Tells();
    }

    private void Settles(float dt)
    {
        switch (_rush)
        {
            case Rush.Skids or Rush.Lands or Rush.Slams or Rush.Crashes:
                bool free = _since > (_rush == Rush.Crashes ? 0.7f : Regains);
                if (free && _rush == Rush.Lands && Triggered && !_spent) Charges(Again);
                else if (ActionTime <= dt || free && (Pushed != Vector3.Zero || Triggered && !_spent) || !IsOnFloor() && _since > 0.3f) Halts();
                break;
        }
    }

    private void Heals(float dt)
    {
        if (Down || Health.Gone || Health.Points >= Health.Most || Unhurt < Mends) _mended = 0f;
        else if ((_mended += Mending * dt) >= 1f)
        {
            Health.Add(MathF.Floor(_mended));
            _mended %= 1f;
        }
    }

    private protected virtual string Moveset => "\"C\" CHARGE     \"Q\" FISTS     \"E\" HORN     \"F\" GRAB     \"V\" SHOCKWAVE     \"G\" ROAR";
    private static readonly System.Collections.Generic.HashSet<System.Type> s_shown = [];

    private void Tells()
    {
        if (s_shown.Contains(GetType()) || _clock < 1.5f || City is not { Hud: { } hud } city || city.ActiveHero != this) return;
        s_shown.Add(GetType());
        hud.Say(Moveset, 8f, own: true);
    }

    private protected override float Stomps => Motion.Selected == RhinoData.Charging ? 2.8f : Velocity.Slide(Up).Length() > 7f ? 2.2f : 1.5f;

    private protected override void Heeds(ClipSignal signal)
    {
        string limb = signal.Is("FOOTSTEP_L") ? "BIP01 L FOOT" : signal.Is("FOOTSTEP_R") ? "BIP01 R FOOT" : signal.Is("ANIM_ACTION") && Motion.Selected == RhinoData.Charging ? (++_beat & 1) == 0 ? "BIP01 L FOOT" : "BIP01 R FOOT" : "";
        if (limb == "" || !IsOnFloor() || Tip(limb) is not { } foot) return;
        bool gallops = signal.Is("ANIM_ACTION");
        if (gallops || Velocity.Slide(Up).Length() > 7f) Flash(gallops ? RhinoEffects.Gallops : RhinoEffects.Treads, foot with { Y = GlobalPosition.Y + 0.05f });
    }
}
