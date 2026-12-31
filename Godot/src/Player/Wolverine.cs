using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Wolverine : SpiderMan
{
    internal const string Flung = "wounded_physics", Tumbles = "Wolverine_Tumbles";
    private const float Swift = 14.4f, Stride = 13.14f, Hastens = 34f, Skids = 11f, Plummets = 19f, Crashes = 27f, SafeDrop = 45f;
    private const float Softly = -4.6f, LeapHigh = 5.4f, LeapFast = 19f, HopHigh = 4.4f, PartHigh = 5f, PartFast = 15f;
    private bool _fast, _rushes, _mends, _raged;
    private float _clock, _skid;

    internal WolverineEffects? Effects { get; set; }
    public bool Sprints => _fast;
    internal bool Enraged => !Down && Health.Fraction < (_raged ? 0.5f : 1f / 3f);
    internal float Wrath => Enraged ? 1.25f : 1f;

    protected override bool Braces => false;
    internal override bool KeepsHealth => true;
    protected override bool JumpsTwice => false;
    protected override bool Lunges => true;
    protected override bool WebHeld => false;
    private protected override float Ties => 0.1f;
    private protected override float Rips => 1.5f * Wrath;
    internal override bool MayUse => false;
    protected override bool Occupied => Gripping || _dive != Dive.None;
    protected override bool Unmoved => base.Unmoved || Gripping || _dive != Dive.None || Enraged && CurrentAttack is { Damage: > 0f, Lasts: 0f };
    protected override bool Evades => _evading || _dive == Dive.Falls;
    private protected override uint Trigger => WolverineData.Blasts;
    private protected override bool Hurries(Attack next) => next.Damage <= 0f;
    private protected override IEnumerable<Attack> Arsenal => base.Arsenal.Append(WolverineData.Begins).Append(WolverineData.Mends).Append(WolverineData.Ceases);

    private bool Rushes => _rushes || !Deaf && (Controls.Swing != 0 || Binds.Down(Key.Shift));
    private Vector3 Onward => Facing.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    private Vector3 Gaze => Vector3.Forward.Rotated(Up, Yaw);

    public void HoldSprint(bool held) => _rushes = held;
    public void HoldHeal(bool held) => _mends = held;

    public override void _Ready()
    {
        base._Ready();
        if (Rig != null) ((VenomEffects)Web).Bind(this);
    }

    public override void _Input(InputEvent input)
    {
        if (Binds.Read(input) is InputEventKey { PhysicalKeycode: Key.Shift }) return;
        base._Input(input);
        Releases(input);
    }

    public override void ClearInput()
    {
        base.ClearInput();
        (_grabbing, _rushes, _mends, _asked) = (null, false, false, 0f);
    }

    private protected override void Renew()
    {
        Forgets();
        base.Renew();
    }

    protected override void Interrupted() => Forgets();

    private void Forgets()
    {
        LetsGo();
        (_dive, _guarding, _evading, _fast, _skid) = (Dive.None, false, false, false, 0f);
    }

    private protected override void ClimbOut(Transform3D mark)
    {
        var ahead = -mark.Basis.Z.Slide(Up).Normalized();
        Revive();
        GlobalPosition = (Quay(mark)?.Ledge ?? mark.Origin) + ahead * 0.95f + Up * 0.02f;
        Turned(ahead);
        ResetPhysicsInterpolation();
    }

    private protected override string Poses(string state) => state == "RUN" && _fast && Velocity.Slide(Up).Length() > RunSpeed + 0.8f ? WolverineData.Sprinting : state;

    private protected override float Tempo(string state) => state switch
    {
        "RUN" => Math.Clamp(Velocity.Slide(Up).Length() / RunSpeed, 0.6f, 1.15f),
        "Walk" => Math.Clamp(Velocity.Slide(Up).Length() / WalkSpeed, 0.6f, 1.2f),
        WolverineData.Sprinting => Math.Clamp(Velocity.Slide(Up).Length() / Stride, 0.7f, 1.15f),
        _ => 1f
    };

    private bool Skims => _dive == Dive.None && ActionTime <= 0f && Velocity.Y is < 0.5f and > Softly && Velocity.Slide(Up).LengthSquared() > 9f && Ray(GlobalPosition + Up * 0.1f, GlobalPosition + Vector3.Down * 0.45f) != null;
    protected override string FallPose() => Skims ? "RUN" : Velocity.Y < -Plummets ? WolverineData.Plunging : "JumpToFly";
    protected override string WallClip(float side) => WolverineData.Bounding;

    private protected override bool Clings => Rushes && Allows("crawl") && !Gripping && !_guarding && _dive == Dive.None;
    protected override bool Prefers(Vector3 direction) => false;

    protected override void TryWall(Vector3 direction)
    {
        if (Wall != Vector3.Zero || Leaping) return;
        if (!IsOnFloor()) base.TryWall(direction);
        else if (!direction.IsZeroApprox() && Ahead(out _) is { Kind: Bend.Foot } corner && direction.Normalized().Dot(corner.Normal) < -0.3f) Scales(corner, "Crawl_R");
    }

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        bool both = Controls.Zip;
        Controls.Zip = Controls.ThrowWeb = Controls.Pending = false;
        if (both) Pounces(direction);
        KeepGuard(direction, dt);
    }

    protected override void Jump(Vector3 direction)
    {
        if (Gripping || _dive != Dive.None || Rounding)
        {
            JumpBuffer = 0f;
            return;
        }
        if (Wall != Vector3.Zero && Wall.Slide(Up) is var off && off.LengthSquared() > 0.1f) Parts(off.Normalized());
        else if (Wall == Vector3.Zero && IsOnFloor() && !direction.IsZeroApprox() && Dodge(direction)) JumpBuffer = 0f;
        else if (Wall == Vector3.Zero && Coyote > 0f && Rushes && !direction.IsZeroApprox()) Leaps(direction.Slide(Up).Normalized() * LeapFast + Up * Rise(LeapHigh));
        else base.Jump(direction);
    }

    private void Parts(Vector3 off)
    {
        var way = Pushed;
        bool climbs = Facing.Y > 0.5f && way.Dot(off) < -0.4f;
        LeaveWall();
        WallCooldown = climbs ? 0.3f : 0.35f;
        City?.RaceWallJump(Middle);
        if (climbs)
        {
            Leaps(Up * Rise(HopHigh) - off * 0.5f);
            Facing = -off;
            return;
        }
        if (way.Dot(off) < 0.35f) way += off * (0.75f - way.Dot(off));
        Leaps(way.Normalized() * PartFast + Up * Rise(PartHigh));
    }

    private void Leaps(Vector3 speed)
    {
        if (speed.Slide(Up) is var flat && flat.LengthSquared() > 1f) Facing = flat.Normalized();
        Velocity = speed;
        (Coyote, JumpBuffer, _fast) = (0f, 0f, false);
        Air.Begin(JumpType.Charged);
        PlayOnce(WolverineData.Bounding);
        if (GD.Randf() < 0.4f) Sounds?.Say("exert_jump", "1", "0");
    }

    protected override void Land(float impact, Vector2 move)
    {
        if (_dive == Dive.Falls)
        {
            Impales();
            return;
        }
        bool still = move.IsZeroApprox();
        if (!still && impact > Softly && ActionTime <= 0f) return;
        LandSound();
        if (impact < -Crashes)
        {
            ((VenomEffects)Web).Crush(this, GlobalPosition);
            Pads.Shake(0.5f, 0.8f, 0.25f);
            if (still)
            {
                PlayOnce("BigJmpLand");
                return;
            }
        }
        PlayOnce(still ? "StdJumpLandToIdl" : "StdJumpLandToRun", 0.33f);
    }

    protected override void HardLanding(float drop)
    {
        if (drop < SafeDrop || Health.Points < 3f) return;
        Suffer(new Blow(MathF.Min((drop - SafeDrop) * 0.8f, Health.Points - 2f), Harm.Plain, Vector3.Zero));
        Pads.Shake(1f, 1f, 0.5f);
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        if (_dive == Dive.Falls)
        {
            Falls(direction, dt);
            return;
        }
        if (_dive == Dive.Lands || Rooted)
        {
            Stays(dt);
            return;
        }
        bool floor = IsOnFloor() && Velocity.Y <= 0f;
        float flat = Velocity.Slide(Up).Length();
        if (_guarding && floor)
        {
            _fast = false;
            Velocity = Velocity.Slide(Up).MoveToward(Vector3.Zero, 40f * dt) - Up * 0.7f;
            return;
        }
        if (_skid > 0f && floor && Action == WolverineData.Skidding && ActionTime > 0f && direction.IsZeroApprox())
        {
            float left = Math.Clamp(ActionTime / Motion.Duration(Action), 0f, 1f);
            Velocity = Onward * (_skid * left * left) - Up * 0.7f;
            return;
        }
        _skid = 0f;
        if (_fast && floor && direction.IsZeroApprox() && flat > Skids)
        {
            (_skid, _fast) = (flat, false);
            PlayOnce(WolverineData.Skidding);
            Sounds?.Play("jump_landing", 0.6f);
            return;
        }
        _fast = (floor || _fast && Skims) && Rushes && !direction.IsZeroApprox() && speed > WalkSpeed;
        if (_fast && ActionTime > 0f && Action is WolverineData.Skidding or "StdJumpLandToRun" or "BigJmpLand") ActionTime = 0f;
        base.GroundAirStep(direction, _fast ? MathF.Min(Swift, MathF.Max(speed, flat + Hastens * dt)) : speed, dt);
    }

    private void Stays(float dt)
    {
        var step = Vector3.Zero;
        if (Rooted && ActionTime > 0f && Motion.Selected == Action)
        {
            float now = Motion.Duration(Action) - ActionTime;
            step = Carry(Action, now - dt, now).Slide(Up) / dt;
        }
        if (_hold == Hold.Reaches) step = Closes(dt);
        Velocity = IsOnFloor() ? step - Up * 0.7f : step + Up * (Velocity.Y - 9.8f * 3f * dt);
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (_guarding && IsOnFloor())
        {
            if (Action is not (WolverineData.Guarding or WolverineData.Parrying) || ActionTime <= 0.000001f)
            {
                PlayOnce(WolverineData.Guarding);
                ActionTime = float.PositiveInfinity;
            }
        }
        else if (Action == WolverineData.Guarding && ActionTime > 0f) ActionTime = 0f;
        base.Animate(dt, move, walk);
    }

    private const float First = 20f, Later = 5f, Dose = 200f, Slowly = 1f, Calm = 3f, Asks = 0.1f;
    private float _asked, _grown, _mended;
    private WolverineEffects.Glow? _glow;
    public bool Mends => CurrentAttack?.Name is WolverineData.HealsIn or WolverineData.Heals;
    private bool Asked => _mends || !Deaf && (Binds.Down(Key.G) || Binds.Down(JoyButton.LeftShoulder));
    private bool Hale => Health.Points >= Health.Most;

    private void Regrows(float dt)
    {
        bool mends = Mends;
        Glows(mends);
        if (Down || Health.Gone || Hale) _grown = 0f;
        else
        {
            float rate = mends ? Mathf.Lerp(First, Later, MathF.Min(1f, _mended / Dose)) : Unhurt > Calm ? Slowly : 0f;
            _mended = mends ? _mended + rate * dt : 0f;
            if ((_grown += rate * dt) >= 1f)
            {
                Health.Add(MathF.Floor(_grown));
                _grown %= 1f;
            }
        }
        _asked = Asked && !Hale && CurrentAttack == null && !Occupied && !_guarding && !Stricken && !Down && IsOnFloor() && Wall == Vector3.Zero && Pushed == Vector3.Zero ? _asked + dt : 0f;
        if (_asked < Asks) return;
        _asked = 0f;
        if (Begin(WolverineData.Begins, null, Vector3.Zero)) Sounds?.Say("heal", "1", "2");
    }

    private void Glows(bool mends)
    {
        if (_glow != null && (!IsInstanceValid(_glow) || _glow.Ends)) _glow = null;
        if (mends) _glow ??= Effects?.Mends(Visual);
        else _glow?.End();
    }

    private void Healing(Attack attack, float now)
    {
        switch (attack.Name)
        {
            case WolverineData.HealsIn when !Asked: Desist(); break;
            case WolverineData.HealsIn when now >= Motion.Duration(WolverineData.HealsIn) - 0.01f: Begin(WolverineData.Mends, null, Vector3.Zero); break;
            case WolverineData.Heals when !Asked || Hale: Begin(WolverineData.Ceases, null, Vector3.Zero); break;
            case WolverineData.HealsOut when now > 0.3f && Pushed != Vector3.Zero: Desist(); break;
        }
    }

    private void Rages()
    {
        bool rages = Enraged && Health.Points > 0f;
        if (rages && !_raged) Sounds?.Say("rage", "1", "2");
        _raged = rages;
    }

    internal override void Shows(uint what, Vector3 at)
    {
        if (GetParent() is { } world) Effects?.Show(world, what, at);
    }

    internal override void Likens(float dt) => Glows(Mends);

    private const string Moveset = "\"C\" SPRINT, CLIMB     \"Q\" CLAWS     \"E\" FURY     \"F\" GRAB, BLOCK     \"V\" POUNCE     \"G\" HEAL";
    private static bool s_shown;

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        DiveStep(dt);
        Grips(dt);
        base._PhysicsProcess(delta);
        Regrows(dt);
        Carries(dt);
        Rages();
        if (s_shown || _clock < 1.5f || City is not { Hud: { } hud } city || city.ActiveHero != this) return;
        s_shown = true;
        hud.Say(Moveset, 8f, own: true);
    }
}
