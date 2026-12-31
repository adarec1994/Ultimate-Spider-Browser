using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private enum Plight { None, Reeling, Thrown, Beaten, Held }

    private const float SafeDrop = 60f, HardDrop = 90f;
    private const float Skid = 14f;

    [Signal] public delegate void HurtEventHandler(float damage);
    [Signal] public delegate void BeatenEventHandler();

    private Plight _plight;
    private float _sinceBlow = float.MaxValue;
    private Harm _lastHarm;
    internal float Unhurt => Afar?.Unhurt ?? _sinceBlow;
    private Fall? _fall;
    private Ragdoll? _doll;
    private PoseFade? _fade;

    internal Health Health { get; } = new(100f);
    internal Impacts? Impacts { get; set; }
    internal IReadOnlyDictionary<string, uint> Kinds { get; set; } = new Dictionary<string, uint>();
    internal Dictionary<uint, Attack> Moves { get; } = [];
    internal IReadOnlySet<uint> Unfelt { get; set; } = new HashSet<uint>();
    internal IReadOnlyDictionary<string, Fall> Limps { get; set; } = new Dictionary<string, Fall>();
    internal Attack? CurrentAttack => Afar != null ? Afar.Blow : Sweeping ?? _assault?.Attack;
    private protected virtual bool Floats => false;
    public float HitPoints => Health.Points;
    public float MostHitPoints => Health.Most;
    public bool Stricken => _plight != Plight.None;
    public bool Down => _plight == Plight.Beaten;
    public bool Limp => _doll != null;
    public string Reaction => Stricken ? Action : "";
    private static readonly uint FedOn = GameAssets.Hash("Feed_Loop_By_Venom"), FedOnAgain = GameAssets.Hash("Feed_Loop_By_Venom_Hack");
    private bool Drained => Kinds.TryGetValue(Action, out uint kind) && (kind == FedOn || kind == FedOnAgain);
    private static readonly uint HauledIn = GameAssets.Hash("Fd_Feed_Close_By_Ven");
    private Vector3 _inside;
    private const float Outside = 0.6f;
    internal bool Taken => _plight == Plight.Held || Stricken && (_drawn != null || Drained);
    public bool Swallowed => Stricken && Drained && (_plight == Plight.Held || GlobalPosition.DistanceTo(_inside) < Outside);

    private string[] Answers(string category)
    {
        uint kind = GameAssets.Hash(category);
        return [.. Kinds.Where(k => k.Value == kind && Motion.Has(k.Key)).Select(k => k.Key)];
    }

    private string Showing(string clip) =>
        Kinds.Keys.FirstOrDefault(s => Motion.Clips.TryGetValue(s, out var c) && c.AsString().EndsWith(clip, StringComparison.OrdinalIgnoreCase)) ?? "";

    public void ApplyDamage(float amount) => Suffer(new Blow(amount, Harm.Plain, Vector3.Zero));

    public bool KnockDown(Vector3 way, string category = "Enter_Prop_Physics") => Suffer(new Blow(1f, Harm.Directed, way, category));

    public void Allow(string what, bool yes) => Tuning.Set("loco_allow_" + what, yes ? 1f : 0f);

    public void SetHitPoints(float points) => Health.Set(points);

    public void SetMostHitPoints(float points) => Health.Refill(points);

    internal bool Suffer(in Blow blow, Vector3 momentum = default, PhysicsBody3D? off = null)
    {
        if (Down || RaceLocked || Health.Gone || _safe > 0f) return false;
        if (Afar is { } far) return far.Struck?.Invoke(blow, momentum) == true;
        if (Avoids(blow) || Catches(blow, true)) return false;
        bool felt = blow.Count != 0 && _felt == blow.Count;
        float damage = Health.Take(blow.Kind == Harm.Plain ? blow : blow with { Amount = blow.Amount * Coop.Fierce });
        if (blow.Amount > 0f && damage <= 0f) return false;
        (_sinceBlow, _lastHarm) = (0f, blow.Kind);
        if (damage > 0f)
        {
            float strength = MathF.Min(1f, damage / 20f + 0.5f);
            Pads.Shake(strength, strength, MathF.Min(1f, damage / 20f + 0.1f));
            EmitSignal(SignalName.Hurt, damage);
        }
        if (Riding && !Health.Gone && damage > 0f) _jolt = (blow.Way, off);
        else if (Health.Gone && !blow.Paired && _plight is Plight.None or Plight.Reeling && _drawn == null && Ragdolls.Takes(Rig))
        {
            Collapse(blow.Way, momentum == Vector3.Zero ? blow.Push : momentum);
            return true;
        }
        else if (!felt) Gives(blow, off);
        if (Health.Gone && _plight is not (Plight.Reeling or Plight.Thrown or Plight.Held)) Collapse(blow.Way, momentum);
        return true;
    }

    private bool Gives(in Blow blow, PhysicsBody3D? off = null)
    {
        if (blow.Reaction == "" || Catches(blow, false) || Unfelt.Contains(GameAssets.Hash(blow.Reaction)) || !blow.Paired && (_drawn != null || Unmoved || Slips())) return false;
        if (_plight == Plight.Held && GameAssets.Hash(blow.Reaction) is var kind && kind != HauledIn && kind != FedOn && kind != FedOnAgain) return false;
        React(blow.Reaction, blow.Way, off, blow.Push);
        return true;
    }

    protected virtual bool Evades => false;
    private protected virtual bool Catches(in Blow blow, bool lands) => false;

    private bool Avoids(in Blow blow) => Evades || blow.Dodge != "" && Kinds.GetValueOrDefault(Motion.Selected) == GameAssets.Hash(blow.Dodge);

    private int _felt;

    internal bool Expects(in Blow blow, float soon)
    {
        if (Afar != null || soon > Committed || Down || RaceLocked || Health.Gone || _safe > 0f || _felt == blow.Count) return false;
        if (Avoids(blow)) return true;
        if (Gives(blow)) _felt = blow.Count;
        return false;
    }

    private const uint ByGrab = 0x10;
    private bool FlinchesAloft => Tuning.Flag("loco_allow_aerial_hit_react");

    protected virtual bool Unmoved
    {
        get
        {
            if (Mounted || Stricken) return false;
            if (_assault != null) return CurrentAttack?.Cue.Button == ByGrab;
            return Line != WebLine.None || Rounding || Wall == Vector3.Zero && !IsOnFloor() && !FlinchesAloft;
        }
    }

    protected virtual bool Slips()
    {
        if (Wall == Vector3.Zero || Stricken) return false;
        LetWallGo();
        return !FlinchesAloft;
    }

    private void Detach()
    {
        Dismount();
        EndAssault();
        if (Line != WebLine.None) Release();
        if (Wall != Vector3.Zero)
        {
            Velocity = Wall * 3f;
            Righted();
            LeaveWall();
            WallCooldown = 0.38f;
        }
        ClearInput();
        Interrupted();
    }

    internal void Hush()
    {
        if (Stricken || Down) return;
        Desist();
        ClearInput();
    }

    protected virtual void Interrupted() { }

    private const float Endures = 4.5f;
    private const uint Squared = 0x204;
    private static readonly uint Recovering = GameAssets.Hash("Reaction_Recover"), Knocked = GameAssets.Hash("Knock_Down_Blow");
    private float _reeled, _shaken;
    private Vector3 _struck, _thrust;

    private float Feels(uint what)
    {
        float length = Motion.Duration(Action);
        return what switch
        {
            MoveRules.Plight => Health.Gone ? 2f : _shaken >= Endures ? 0f : 3f,
            MoveRules.Since or MoveRules.Moment => _reeled,
            MoveRules.Share => length > 0f ? _reeled / length : 1f,
            MoveRules.Left => 30f * (length - _reeled),
            MoveRules.Height => Ray(Middle, Middle + Vector3.Down * 20f) is { } ground ? Middle.Y - ground.Position.Y - Hips : 20f,
            MoveRules.Upward => Velocity.Y,
            _ => 0f
        };
    }

    private bool Stubborn => _plight == Plight.Reeling && (Motion.Flags.GetValueOrDefault(Action) & 3) != 0 && _reeled < Motion.Duration(Action);

    private void React(string category, Vector3 way, PhysicsBody3D? off, Vector3 push = default)
    {
        if (Limp || Stubborn) return;
        uint kind = GameAssets.Hash(category);
        (_shaken, _reeled) = (0f, 0f);
        string? state = Logic.Asked(GameAssets.Hash(Motion.Selected), Kinds.GetValueOrDefault(Motion.Selected), kind, Feels) ?? Logic.First(kind, Feels);
        if (state == null || !Motion.Has(state) && !Limps.ContainsKey(state)) state = Answers(category).FirstOrDefault() ?? Otherwise(category);
        if (state == null) return;
        if (_plight == Plight.Held)
        {
            Endure(state);
            return;
        }
        (_struck, _thrust) = (way, push);
        if (Limps.TryGetValue(state, out var fall))
        {
            GoLimp(fall, way, off, push);
            return;
        }
        if (_drawn == null && Ragdolls.Floors(kind) && Ragdolls.Takes(Rig))
        {
            GoLimp(Ragdolls.Topple, way, off, push);
            return;
        }
        bool held = _drawn != null;
        var stood = GameSpace.ToGodot(Visual.GlobalTransform.Orthonormalized());
        Detach();
        if (!held && Ways.GetValueOrDefault(state) == Squared && !way.Slide(Up).IsZeroApprox()) Facing = -way.Slide(Up).Normalized();
        _drawn = !Leads(state) ? null : held ? stood : GameSpace.ToGodot(new Transform3D(Basis.LookingAt(Facing, Up), GlobalPosition + RootOffset));
        _plight = Plight.Reeling;
        Endure(state);
    }

    private void Endure(string state)
    {
        _reeled = 0f;
        PlayOnce(state);
        ActionTime = float.PositiveInfinity;
    }

    private bool Reel(float dt)
    {
        _reeled += dt;
        _shaken += dt;
        uint kind = Kinds.GetValueOrDefault(Action);
        string? to = Logic.Next(GameAssets.Hash(Action), kind, Feels);
        if (to == null) return _reeled < Motion.Duration(Action) + FrameTime;
        if (Kinds.GetValueOrDefault(to) is var next && next != kind && next != Recovering && next != Knocked) return false;
        if (Limps.TryGetValue(to, out var fall)) GoLimp(fall, _struck, null, _thrust);
        else if (to != Action)
        {
            if (!Leads(to)) Undraw();
            Endure(to);
        }
        return true;
    }

    private protected virtual string? Otherwise(string category) => null;

    private bool Leads(string state) => (Motion.Flags.GetValueOrDefault(state) & 0x4000) != 0;
    private Transform3D? _drawn;

    private void DrawnStep(Transform3D from, float dt)
    {
        var frame = GameSpace.ToGodot(Motion.Path(Action) is { } path ? from * path.Frame(_reeled) : from).Orthonormalized();
        GlobalPosition = _left = frame.Origin - RootOffset;
        _peak = _left.Y;
        Velocity = Vector3.Zero;
        Visual.GlobalTransform = frame;
        Motion.Step(Action, dt);
        FireSignals();
    }

    private void Undraw()
    {
        if (_drawn is not { } from) return;
        _drawn = null;
        var ahead = (-Visual.GlobalBasis.Z).Slide(Up);
        if (!ahead.IsZeroApprox()) Facing = ahead.Normalized();
        Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Up), RootOffset);
        GuardTunnel(GameSpace.ToGodot(from).Origin);
        var hips = GlobalPosition + RootOffset;
        if (Ray(hips + Up * 0.5f, hips + Vector3.Down * (RootOffset.Y + 0.4f)) is { } ground) GlobalPosition = GlobalPosition with { Y = ground.Position.Y + 0.01f };
        _peak = GlobalPosition.Y;
    }

    private void GoLimp(Fall fall, Vector3 way, PhysicsBody3D? off, Vector3 push = default)
    {
        Detach();
        _plight = Plight.Thrown;
        (_fall, _limped) = (fall, 0f);
        _drawn = null;
        _fade?.Stop();
        Sounds?.Say("biped_physics_start", "2", "1");
        PlayOnce(Motion.Has(fall.State) ? fall.State : "idle");
        ActionTime = float.PositiveInfinity;
        var world = new Surroundings(GetWorld3D().DirectSpaceState) { Ignored = off?.GetRid() ?? default };
        _doll = new Ragdoll(Rig, Bulky ? RagdollParts.Venom : RagdollParts.Man, world, Vector3.Zero, fall.Cold ? null : Motion.ClipFor(fall.State));
        if (push != Vector3.Zero) _doll.SetSpeed(GameSpace.ToGodot(push));
        if (fall.Keep != 1f) _doll.SetSpeed(_doll.Speed * fall.Keep);
        _doll.Kick(fall.Push(GameSpace.ToGodot(way)));
    }

    private void Tumble(Ragdoll doll, float dt)
    {
        if (doll.Age > 0f && GlobalPosition.DistanceSquaredTo(_left) > 1f)
        {
            bool lies = Down;
            Recover();
            if (!lies) return;
            _plight = Plight.Beaten;
            Endure(Lying);
            return;
        }
        if (!Down || !doll.Rests) doll.Advance(dt);
        if (City?.Life?.Bulk(doll.Hips, doll.Speed) is { } shoved) doll.SetSpeed(shoved);
        var hips = GameSpace.ToGodot(doll.Hips);
        GlobalPosition = _left = hips - RootOffset;
        _peak = _left.Y;
        Velocity = GameSpace.ToGodot(doll.Speed);
        Facing = GameSpace.ToGodot(doll.Facing);
        Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Up), RootOffset);
        doll.Pose();
        if (Drowned())
        {
            GoesUnder();
            return;
        }
        if (Down) return;
        float height = Ray(hips, hips + Vector3.Down * 20f) is { } ground ? hips.Y - ground.Position.Y : float.PositiveInfinity;
        if (_fall!.Next(new(doll.Age - _limped, height, doll.Rests, Health.Gone ? 2f : 3f)) is not { } to) return;
        uint kind = _fall.Category;
        if (Limps.TryGetValue(to, out var further))
        {
            if (further != _fall && further.Category == kind) (_fall, _limped) = (further, doll.Age);
            return;
        }
        if (Health.Gone && Ragdolls.Takes(Rig))
        {
            Lies();
            return;
        }
        Recover();
        if (height < RootOffset.Y + 0.25f)
        {
            GlobalPosition = hips with { Y = hips.Y - height };
            Velocity = Vector3.Zero;
        }
        if (Kinds.GetValueOrDefault(to) == kind && Motion.Has(to))
        {
            _plight = Plight.Reeling;
            Endure(to);
            return;
        }
        Motion.Snap("idle");
        if (Health.Gone) Collapse(Vector3.Zero, Vector3.Zero, true);
    }

    private float _limped;

    private const string Falling = "fall_subdued", Lying = "lie_subdued";

    private void Lies()
    {
        _plight = Plight.Beaten;
        Sounds?.Say("ko", "2", "1");
        EmitSignal(SignalName.Beaten);
    }

    private void Collapse(Vector3 way, Vector3 momentum, bool lies = false)
    {
        if (Ragdolls.Takes(Rig))
        {
            if (!lies && momentum == Vector3.Zero) momentum = Velocity;
            GoLimp(Ragdolls.Drop, way, null, momentum);
            Lies();
            return;
        }
        Detach();
        _plight = Plight.Beaten;
        _reeled = 0f;
        if (momentum != Vector3.Zero) Velocity = momentum;
        if (!way.Slide(Up).IsZeroApprox()) Facing = -way.Slide(Up).Normalized();
        Sounds?.Say("ko", "2", "1");
        if (IsOnFloor()) Endure(lies ? Lying : Falling);
        else
        {
            string fly = Showing("Physics_Fly");
            Endure(fly == "" ? "JumpToFly" : fly);
        }
        EmitSignal(SignalName.Beaten);
    }

    private const float HeldTime = 23f / 30f;
    private Func<Transform3D?>? _spot;
    private Action? _freed;
    private Transform3D _caught;
    private float _heldTime, _effort, _difficulty;
    private int _tug;
    private bool _tugLeft, _tugRight;

    internal float? Effort => _plight == Plight.Held ? _effort : null;

    internal bool Grip(Func<Transform3D?> spot, float difficulty, Action freed)
    {
        if (Afar != null || Down || _plight != Plight.Held && !Drained && Kinds.GetValueOrDefault(Action) != HauledIn) return false;
        (_spot, _difficulty, _freed) = (spot, difficulty, freed);
        if (_plight == Plight.Held) return true;
        _caught = new Transform3D(Basis.LookingAt(Facing.Slide(Up).Normalized(), Up), GlobalPosition + RootOffset);
        _plight = Plight.Held;
        (_heldTime, _effort, _tug) = (0f, 0f, 0);
        (_tugLeft, _tugRight) = (Controls.Shot != 0, Controls.Swing != 0);
        return true;
    }

    public void Tug(bool right)
    {
        int side = right ? 2 : 1;
        _effort = Math.Clamp(_effort + (_tug == side ? -0.1f : 0.1f), 0f, 1f);
        _tug = side;
    }

    private void Struggle(float dt)
    {
        _heldTime += dt;
        Velocity = Vector3.Zero;
        if (Health.Gone && Drained)
        {
            Loosen();
            return;
        }
        _effort = MathF.Max(0f, _effort - 0.1f * _difficulty * dt);
        bool left = Controls.Shot != 0, right = Controls.Swing != 0;
        if (left && !_tugLeft) Tug(false);
        if (right && !_tugRight) Tug(true);
        (_tugLeft, _tugRight) = (left, right);
        if (_effort > 0.9f)
        {
            var freed = _freed;
            Loosen();
            freed?.Invoke();
            return;
        }
        if (_spot?.Invoke() is not { } spot)
        {
            Loosen();
            return;
        }
        var at = _caught.InterpolateWith(spot, Math.Clamp(_heldTime / HeldTime, 0f, 1f));
        GlobalPosition = at.Origin - RootOffset;
        Facing = -at.Basis.Z;
        _peak = GlobalPosition.Y;
    }

    private void Loosen()
    {
        (_spot, _freed, _inside) = (null, null, GlobalPosition);
        (_plight, _shaken) = (Plight.Reeling, 0f);
        if (Answers("Feed_Loop_By_Venom").ElementAtOrDefault(Health.Gone ? 2 : 1) is { } way) Endure(way);
        else if (Health.Gone) Collapse(Vector3.Zero, Vector3.Zero);
        else Recover();
    }

    internal void Recover()
    {
        Dismount();
        Undraw();
        (_spot, _freed) = (null, null);
        if (Down) Gathers();
        _plight = Plight.None;
        Stiffen();
        if (ActionTime > 0f) ActionTime = 0f;
    }

    private void Gathers()
    {
        if (_doll == null) return;
        var hips = GlobalPosition + RootOffset;
        if (Ray(hips + Up * 0.5f, hips + Vector3.Down * 2f) is { } ground) GlobalPosition = GlobalPosition with { Y = ground.Position.Y + 0.01f };
        _peak = GlobalPosition.Y;
    }

    private void Stiffen()
    {
        if (_doll == null) return;
        _doll.Release();
        _doll = null;
        if (_fade == null) Rig.AddChild(_fade = new PoseFade());
        _fade.Start(Rig, Motion.BlendTime("idle"));
    }

    protected Vector3 Carried(float dt)
    {
        float left = MathF.Max(0f, ActionTime), now = Motion.Duration(Action) - left;
        return Carry(Action, now - dt, now).Slide(Up) / dt;
    }

    private Vector3 Spat(float dt, Vector3 fall)
    {
        var way = Carry(Action, _reeled - dt, _reeled) / dt;
        return way.Y is <= 0f and > -0.05f && _reeled > 0.5f ? way + fall : way;
    }

    private Vector3 Borne(float dt) => Carry(Action, _reeled - dt, _reeled).Slide(Up) / dt;

    private bool PlightStep(float dt)
    {
        _sinceBlow += dt;
        _safe -= dt;
        if (_plight == Plight.None) return false;
        JumpBuffer = 0f;
        Controls.Zip = Controls.Pending = Controls.ThrowWeb = false;
        bool grounded = IsOnFloor();
        var fall = Floats ? Vector3.Zero : grounded ? Up * -0.7f : Up * (Velocity.Y - 9.8f * 3f * dt);
        switch (_plight)
        {
            case Plight.Reeling:
                if (!Reel(dt))
                {
                    if (Health.Gone)
                    {
                        Undraw();
                        Collapse(Vector3.Zero, Vector3.Zero, true);
                        break;
                    }
                    Recover();
                    return false;
                }
                if (_plight == Plight.Reeling) Velocity = _drawn != null ? Vector3.Zero : Drained ? Spat(dt, fall) : Borne(dt) + fall;
                break;
            case Plight.Held:
                Struggle(dt);
                break;
            case Plight.Beaten:
                if (_doll != null) break;
                _reeled += dt;
                if (Action == Falling ? _reeled >= Motion.Duration(Falling) : grounded && Action != Lying) Endure(Action == Falling ? Lying : Falling);
                Velocity = (Action == Lying || !grounded ? Velocity.Slide(Up).MoveToward(Vector3.Zero, Skid * dt) : Borne(dt)) + fall;
                break;
        }
        return true;
    }

    protected virtual void HardLanding(float drop)
    {
        if (drop < SafeDrop) return;
        Suffer(new Blow(drop - SafeDrop, Harm.Plain, Vector3.Zero));
        if (drop >= HardDrop) Pads.Shake(1f, 1f, 0.5f);
    }

    private bool Dazed => _lastHarm == Harm.Blast && _sinceBlow < 4f;
}
