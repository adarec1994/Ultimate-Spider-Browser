using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    internal virtual Reaches Inwards => new(1.1f, 1.6f, 0.9f, 0.4f, 1.2f, 1f);
    internal virtual Reaches Outwards => new(1f, 1.2f, 1f, 0.4f, 1.2f, 1f);
    internal virtual float Takeoffs => 0.5f;

    private const float Upright = 0.8f, Nudge = 0.1f;
    private const float Above = 1.5f, Below = 6f, Loosely = 0.55f, Anyhow = 100f;
    internal const float Gap = 0.3f;
    private const float Shuffle = 5f, Lingers = 0.45f;
    private const uint Sprint = 0x1F6, Swept = 0x207;
    private static readonly uint Transit = GameAssets.Hash("crawl_transition"), Leaves = GameAssets.Hash("Jump_Off_Wall_Fly"), Zips = GameAssets.Hash("WEB_ZIP"), Swings = GameAssets.Hash("SWING");

    private WallCorner? _corner;
    private Vector3 _square;
    private float _clung, _seen, _since, _wallTime, _slack;
    private float _stickSize, _strayed;
    private Vector3 _ranOff, _moved;
    private bool _firm, _cut;

    public bool Rounding => _corner != null;
    internal Vector3? Onto => _corner?.Normal;
    public string WallState { get; private set; } = "";

    public float WallPlant => _plant ??= Motion.Path("Crawl_R")?.Floor(0f) ?? 0.42f;
    private float? _plant;

    public bool Sprinting
    {
        get => Wall != Vector3.Zero && WallState == "Wall_Run";
        set
        {
            Clasp(value ? "Wall_Run" : "Crawl_Crouch");
            (_held, _heldFor, _wallTime, _firm) = (WallPlant, 0f, 0f, false);
        }
    }

    private protected virtual bool Clings => !Deaf && Allows("crawl") && (Held(Key.F, Key.Shift) || Binds.Down(JoyButton.B));

    internal bool Holds(Vector3 point, Vector3 normal) => Ray(point + normal * 0.1f, point - normal * 0.1f, BoxWorld.Smooth) == null;

    private (Vector3 Point, Vector3 Normal)? Nearest() =>
        Touching(Middle + Up * 0.5f, 2f, BoxWorld.Solid) is var (point, normal) && normal.Y <= WallCorner.Flat && Holds(point, normal) ? (point, normal) : null;

    private Hit? Spot()
    {
        if (Nearest() is not { } touch) return null;
        var n = touch.Normal;
        if (Ray(Middle + Up * 0.5f, touch.Point - n * 0.1f) is not { } hit || hit.Normal.Dot(n) < 0.9f) return null;
        var along = Up.Slide(n).Normalized();
        var side = along.Cross(n);
        foreach (var way in new[] { along, -along, side, -side })
            if (Ray(touch.Point + way + n, touch.Point + way - n) is not { } around || around.Normal.Dot(n) < 0.9f) return null;
        return Air.Type is JumpType.SuperWall or JumpType.InstantSuperWall || Facing.Dot(n) < -0.1f && n.Y > -0.2f || -n.Y > Upright ? hit : null;
    }

    private void Attach(in Hit surface)
    {
        var n = surface.Normal;
        bool swung = Line == WebLine.Swing, zipped = Line == WebLine.Zip, runs = Tuning.Flag("loco_allow_wallrun", true);
        var at = Middle;
        var ahead = Facing;
        if (!zipped && MathF.Abs(ahead.Dot(n)) > Upright && !WallCorner.Along(n, Up))
        {
            var way = Velocity.Slide(n).Normalized();
            if (!runs || swung || way.IsZeroApprox() || way.Y <= -0.8f) way = Up;
            ahead = way * 0.6f + Up * 0.4f;
            if (WallCorner.Along(ahead.Normalized(), n)) ahead = Up;
        }
        uint from = zipped ? Zips : swung ? Swings : Kinds.GetValueOrDefault(Motion.Selected);
        Release();
        (Wall, Facing) = (n, Laid(ahead, n));
        Velocity = _lag = _push = Vector3.Zero;
        (_wallTime, _slack, _strayed, _wallLaunch, ActionTime, _nextFly) = (0f, 0f, 0f, 0f, 0f, "");
        Grasp(from, n, surface.Position);
        Settle(ref at, Anyhow);
        (GlobalPosition, _moved, _firm, _cut) = (at - RootOffset, Vector3.Zero, true, true);
        if (runs) (_course, _courseUp) = (Facing, Wall);
        Sounds?.Foley("ATTACH_TO_WALL", surface.Surface(), 1f);
    }

    private void Grasp(uint from, Vector3 n, Vector3 point)
    {
        _corner = new(Bend.None, n, point, 0f);
        string? state = Logic.First(Transit, from, Grips);
        _corner = null;
        Clasp(state != null && Motion.Has(state) ? state : "Air_To_Crawl");
        _heldFor = 0f;
    }

    private static Vector3 Laid(Vector3 ahead, Vector3 up)
    {
        ahead = ahead.Slide(up);
        if (ahead.LengthSquared() < 1e-4f) ahead = (WallCorner.Along(up, Up) ? Vector3.Forward : Up).Slide(up);
        return ahead.Normalized();
    }

    protected virtual void TryWall(Vector3 direction)
    {
        if (Wall != Vector3.Zero) return;
        if (Line == WebLine.Swing)
        {
            if (_sinceTouch < 0.2f && _touched.Y <= WallCorner.Flat && Ray(Middle, Middle - _touched * 2f) is { } side && side.Normal.Dot(_touched) > 0.9f && Holds(side.Position, side.Normal)) Attach(side);
            return;
        }
        if (!IsOnFloor())
        {
            if (Spot() is { } spot) Attach(spot);
            return;
        }
        if (direction.IsZeroApprox() || Ahead(out var ahead) is not { } corner) return;
        Release();
        (Wall, Facing, _held, _firm) = (Up, ahead, Hips, true);
        Velocity = _lag = Vector3.Zero;
        (_wallTime, _slack, _strayed, ActionTime) = (0f, 0f, 0f, 0f);
        Round(corner);
        if (corner.Kind == Bend.Foot) Sounds?.Foley("ATTACH_TO_WALL", SurfaceAlong(-corner.Normal), 1f);
    }

    private protected WallCorner? Ahead(out Vector3 ahead)
    {
        ahead = Facing.Slide(Up).Normalized();
        if (ahead.IsZeroApprox()) return null;
        return WallCorner.Foot(this, GlobalPosition, ahead) ?? WallCorner.Brink(this, GlobalPosition, Middle, ref ahead);
    }

    private protected void Clasp(string state)
    {
        if (Motion.Selected == state) Motion.Restart(state);
        (WallState, _clung, _seen, _since) = (state, Skips.GetValueOrDefault(state), 0f, 0f);
        (_heldFrom, _heldFor) = (_held, Motion.BlendTime(state));
    }

    private float Height()
    {
        float height = Motion.Path(WallState)?.Floor(_clung) ?? WallPlant;
        if (height < 0f) height += 1f;
        return _held = _since < _heldFor ? Mathf.Lerp(_heldFrom, height, _since / _heldFor) : height;
    }

    private float Grips(uint what) => what switch
    {
        MoveRules.Speed => _stickSize,
        6 => _corner is { Tight: true } ? 0f : 1f,
        7 => (float)(_corner?.Kind ?? Bend.None),
        8 => _corner?.Aslant ?? 0f,
        9 => _corner?.Angle ?? 0f,
        0x2B => _corner?.Normal.Y ?? Wall.Y,
        0x12 => Bank(),
        0x48 => _strayed,
        MoveRules.Since => _since,
        MoveRules.Left => 30f * ((Motion.ClipFor(WallState) is { } clip ? RootPath.Once(clip) : 0f) - _clung),
        _ => 0f
    };

    private float Bank() => 0.5f - Math.Clamp(MathF.Atan2(Facing.Cross(Wall).Y, Facing.Y) / (Mathf.Pi / 2f), -0.5f, 0.5f);

    private void Stray()
    {
        if (_wallTime < 0.1f) (_ranOff, _strayed) = (Facing, 0f);
        else _strayed = 1f - MathF.Abs(_ranOff.Dot(Facing));
        float down = MathF.Max(0f, -Facing.Y);
        _strayed += down * down;
        if (Clings && _wallTime > 0.12f) _strayed = 1f;
    }

    public virtual void WallStep(Vector3 way, float dt)
    {
        var at = Middle;
        if (MathF.Abs(Facing.Dot(Wall)) > 0.01f) Facing = Laid(Facing, Wall);
        if (_corner == null && Kinds.GetValueOrDefault(WallState) != Crawling)
        {
            Sprinting = false;
            (_slack, _strayed, _moved) = (0f, 0f, Vector3.Zero);
            _firm = Settle(ref at, Anyhow);
        }
        _stickSize = way.Length();
        _wallTime += dt;
        if (_corner != null) RoundStep(ref at, dt);
        else
        {
            _slack = _stickSize < Nudge ? _slack + dt : 0f;
            Stray();
            if (!_firm && !Settle(ref at, Loosely))
            {
                Falls();
                return;
            }
            _washed &= _wallTime <= 1f;
            if ((_washed || (_slack < Lingers || Ways.GetValueOrDefault(WallState) == Sprint) && _moved.LengthSquared() > 1e-6f) && Corner(ref at) is { } corner)
            {
                if (!Flows(corner, ref at)) Round(corner);
            }
            else Crawls(ref at, way, dt);
        }
        if (Wall != Vector3.Zero) Velocity = (at - Middle) / dt;
    }

    private void Crawls(ref Vector3 at, Vector3 way, float dt)
    {
        if (Paces(way) is { } pace)
        {
            if (WallState != pace) Clasp(pace);
        }
        else for (int i = 0; i < 4 && Logic.Next(GameAssets.Hash(WallState), Crawling, Grips) is { } next && Motion.Has(next); ++i) Clasp(next);
        var wanted = way.Slide(Wall).Normalized();
        if (_stickSize >= Nudge && !wanted.IsZeroApprox())
        {
            bool sprints = Ways.GetValueOrDefault(WallState) == Sprint;
            float gain = sprints && WallState is "Wall_Run" or "Wall_Run_To_Crawl" or "Wall_Run_To_Crawl_Slow" ? WallRunTurnGain : TurnGain;
            Facing = Turn(Facing, wanted, Wall, dt, gain, sprints ? 1f : TurnDeadzone);
        }
        Creeps(ref at, dt * (WallState == "Wall_Run" ? Mathf.Lerp(1f, 0.7f, MathF.Min(_wallTime / 2f, 1f)) : 1f), dt);
    }

    private protected virtual bool Flows(WallCorner corner, ref Vector3 at) => false;
    private protected virtual string? Paces(Vector3 way) => null;

    private protected void Bends(WallCorner corner, Vector3 ahead, ref Vector3 at)
    {
        (Wall, Facing) = (corner.Normal, Laid(ahead, corner.Normal));
        at = corner.Point + Wall * WallPlant + Facing * 0.35f;
        (_moved, _strayed, _slack) = (Facing * 0.01f, 0f, 0f);
        _firm = Settle(ref at, Anyhow);
    }

    private protected void Scales(WallCorner corner, string state)
    {
        Release();
        var at = Middle;
        (_wallTime, ActionTime, _held) = (0f, 0f, WallPlant);
        Clasp(state);
        Bends(corner, Up, ref at);
        GlobalPosition = at - RootOffset;
        Velocity = _lag = _push = Vector3.Zero;
        Sounds?.Foley("ATTACH_TO_WALL", SurfaceAlong(-corner.Normal), 1f);
    }

    private protected void Gathers(string state, float dt)
    {
        var at = Middle;
        if (state != "")
        {
            if (WallState != state) Clasp(state);
            Creeps(ref at, dt, dt);
        }
        Velocity = (at - Middle) / dt;
    }

    private protected virtual float WallPace(string state) => 1f;

    private void Creeps(ref Vector3 at, float played, float dt)
    {
        var from = at;
        var step = Stride(WallState, _clung, _clung + played) * WallPace(WallState);
        _clung += played;
        _since += dt;
        at += Facing.Cross(Wall) * step.X + Wall * step.Y + Facing * step.Z;
        _firm = Settle(ref at, Loosely);
        _moved = at - from;
    }

    private Vector3 Stride(string state, float from, float to)
    {
        if (Motion.Path(state) is not { } path || Motion.ClipFor(state) is not { } clip) return Vector3.Zero;
        float whole = (float)clip.Length;
        if (clip.LoopMode == Animation.LoopModeEnum.None || whole <= 0f) return path.Between(MathF.Min(from, whole), MathF.Min(to, whole)).Step;
        (from, to) = (from % whole, to % whole);
        return from <= to ? path.Between(from, to).Step : path.Between(from, whole).Step + path.Between(0f, to).Step;
    }

    private bool Settle(ref Vector3 at, float loose)
    {
        float height = Height();
        if (Under(at, height, loose) is not { } hit) return false;
        var up = hit.Normal.Normalized();
        if (up.Dot(Wall) < 0.9999f)
        {
            var ahead = Facing.Slide(up);
            Facing = ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : (Wall * (Facing.Dot(up) > 0f ? -1f : 1f)).Slide(up).Normalized();
            Wall = up;
        }
        at = hit.Position + Wall * height;
        Rides(hit.Collider);
        return true;
    }

    private Hit? Under(Vector3 at, float height, float loose)
    {
        var top = at + Wall * Above;
        if (Ray(top, top - Wall * Below) is { } hit && at.DistanceTo(hit.Position) - height < loose) return hit;
        if (Ray(at, at - Wall * (height + MathF.Min(loose, Below))) is { } near) return near;
        if (Ray(top + Facing * Gap, at + Facing * Gap - Wall * (height + 0.1f)) is not { } ahead || ahead.Normal.Dot(Wall) < 0.99f) return null;
        if (Ray(top - Facing * Gap, at - Facing * Gap - Wall * (height + 0.1f)) is not { } behind || behind.Normal.Dot(Wall) < 0.99f) return null;
        return behind with { Position = behind.Position + Facing * Gap };
    }

    private void Falls()
    {
        Righted();
        LeaveWall();
        Velocity = Vector3.Zero;
        Air.Begin();
        PlayOnce("CrawlToAir");
    }

    private void Righted()
    {
        var ahead = Wall.Y < -0.99f ? Facing : new Quaternion(Wall, Up) * Facing;
        ahead = ahead.Slide(Up);
        Facing = ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
    }

    private protected void LeaveWall()
    {
        if (MathF.Abs(Wall.Y) > 0.2f && Rig != null) Unwedge(Wall);
        (Wall, WallState, _corner, _moved, _firm, _washed) = (Vector3.Zero, "", null, Vector3.Zero, false, false);
        _peak = GlobalPosition.Y;
    }

    private void Unwedge(Vector3 n)
    {
        float half = ((CapsuleShape3D)_capsule).Height * 0.5f - Radius;
        var centre = GlobalPosition + _capsuleCenter - (Middle - n * _held);
        float lack = Radius + 0.02f - (centre.Dot(n) - MathF.Abs(n.Y) * half);
        if (lack <= 0f) return;
        GlobalPosition += n * lack;
        Visual.Position -= n * lack;
    }

    private void SweptAlong(float dt)
    {
        if (ActionTime <= 0f || Wall != Vector3.Zero || Line != WebLine.None || Motion.Selected != Action || Ways.GetValueOrDefault(Action) != Swept || IsOnFloor()) return;
        float now = Motion.Duration(Action) - ActionTime;
        MoveAndCollide(Carry(Action, now - dt, now));
    }

    private void Halt(ref Vector3 at, Vector3 against)
    {
        if (against == Vector3.Zero) return;
        float along = _moved.Dot(against);
        var back = along > 0f ? _moved : against * along;
        at -= back;
        _moved -= back;
    }

    private WallCorner? Corner(ref Vector3 at)
    {
        var ahead = Facing;
        var corner = WallCorner.Inside(this, at, ref ahead, out var against);
        if (corner == null)
        {
            Halt(ref at, against);
            corner = WallCorner.Outside(this, at, Wall, Height(), ref ahead, out against);
            Halt(ref at, against);
        }
        if (corner != null) Facing = ahead;
        return corner;
    }

    private void Round(WallCorner corner)
    {
        _corner = corner;
        Clasp(Logic.First(Transit, Kinds.GetValueOrDefault(WallState), Grips) is { } state && Motion.Has(state) ? state : corner.Outer ? "Crawl_Ext_Trans" : "Crawl_Int_Trans");
        _square = (corner.Outer ? corner.Normal : -corner.Normal).Slide(Wall);
        _square = (_square.LengthSquared() > 1e-4f ? _square.Normalized() : Facing).Rotated(Wall, Mathf.DegToRad(corner.Aslant));
        _moved = Vector3.Zero;
    }

    private void RoundStep(ref Vector3 at, float dt)
    {
        var corner = _corner!;
        float length = Motion.Duration(WallState);
        _clung += dt;
        _since += dt;
        at = at.MoveToward(at + (corner.Point - _square * corner.Apart - at).Slide(Wall), Shuffle * dt);
        var square = Laid(_square, Wall);
        Facing = Facing.Rotated(Wall, Math.Clamp(Facing.SignedAngleTo(square, Wall), -Swiftest * dt, Swiftest * dt)).Normalized();
        if (!corner.Floor) Settle(ref at, Loosely);
        if (_clung < length) return;

        var frame = new Transform3D(Basis.LookingAt(Facing, Wall), at) * Rig.Transform;
        string state = WallState;
        Vector3 up = corner.Normal, ahead;
        if (MathF.Abs(Facing.Dot(up)) > Upright && corner.Kind != Bend.Leap) (at, ahead) = (frame * Motion.EndRoot(state), corner.Outer ? -Wall : Wall);
        else if (corner.Kind <= Bend.Thin && EyePath.Of(Motion.ClipFor(state)) is { } eye)
        {
            var end = frame * eye.Root(length);
            (at, up, ahead) = (end.Origin, end.Basis.Y.Normalized(), -end.Basis.Z);
        }
        else (at, ahead) = (frame * Motion.EndRoot(state), Facing);
        (_corner, _moved, _wallTime, _strayed, _cut) = (null, Vector3.Zero, 0f, 0f, true);
        if (corner.Floor || up.Y > Upright)
        {
            GetsUp(at, ahead, corner.Kind == Bend.Leap);
            return;
        }
        (Wall, Facing) = (up, Laid(ahead, up));
        Clasp(Logic.Asked(GameAssets.Hash(state), Transit, Crawling, Grips) is { } next && Motion.Has(next) ? next : _stickSize >= Nudge ? "Crawl_R" : "Crawl_Crouch");
        _heldFor = 0f;
        _firm = Settle(ref at, Anyhow);
        GlobalPosition = at - RootOffset;
        _moved = Facing * 0.01f;
    }

    private void GetsUp(Vector3 at, Vector3 ahead, bool leaps)
    {
        ahead = ahead.Slide(Up);
        LeaveWall();
        Facing = ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward.Rotated(Up, Yaw);
        GlobalPosition = at - RootOffset;
        Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Up), RootOffset);
        Velocity = Vector3.Zero;
        (_peak, _left) = (GlobalPosition.Y, GlobalPosition);
        if (leaps)
        {
            Air.Begin();
            PlayOnce("JumpToFlyNoBlend");
            Motion.Snap(Action);
            return;
        }
        var top = at + Up * Above;
        if (Ray(top, top - Up * Below) is { } floor && floor.Normal.Y > 0.5f) GlobalPosition = _left = floor.Position + Up * 0.012f;
        Velocity = -Up * 0.7f;
        ApplyFloorSnap();
        Action = "Idle_No_Blend";
        ActionTime = 0f;
        Motion.Snap(Action);
    }
}
