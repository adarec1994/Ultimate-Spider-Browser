using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class AgentVenom
{
    private const float MealFrom = 0.3f, MealTo = 1.3f, Gone = 0.95f, Fetches = 4.2f, Arm = 0.95f, Snatch = 0.34f;
    private const float Mighty = 1.42f, Usual = 26f, Farther = 46f;
    private float Might => (_brute ? Mighty : 1f) * (0.55f + 0.45f * Of(Gene.Muscle));
    private const float Tapped = 0.2f, WindUp = 1.1f, Tossed = 19f, Flung = 44f, Chucked = 24f, Hurled = 46f, Drops = 1.6f;

    private enum Deed { None, Grab, Consume, Throw, Lift, Hook }

    private sealed class Flier(IPrey prey, Transform3D from, Vector3 speed, float harm)
    {
        public IPrey Prey => prey;
        public Transform3D At = from;
        public Vector3 Speed = speed;
        public float Harm => harm;
        public float Time;
    }

    private readonly List<Flier> _fliers = [];
    private Deed _deed;
    private IPrey? _prey;
    private ILoad? _load;
    private CollisionObject3D? _body;
    private uint _layer;
    private float _deedTime, _wind = -1f, _power, _holding, _healed;
    private Vector3 _drive, _goal;
    private Transform3D _was;
    private float _turned;
    private bool _acted;

    private bool Rooted => _deed != Deed.None;
    private bool Burdened => _prey != null || _load != null;
    private bool Winding => _wind >= 0f;
    protected override bool Occupied => Burdened || Rooted || base.Occupied;
    public bool HoldsSomeone => _prey != null;
    public bool HoldsCar => _load != null;
    public bool Consuming => _deed == Deed.Consume;

    private Vector3 Level => Facing.Slide(Up).Normalized();

    private void Begin(Deed deed, string state)
    {
        (_deed, _deedTime, _acted, _drive, _wind) = (deed, 0f, false, Vector3.Zero, -1f);
        _charge = -1f;
        PlayOnce(state);
    }

    protected override void PressGrab()
    {
        if (_stance == Stance.Tendril && IsOnFloor()) Hooks();
        else Snatches(false);
    }

    private void Snatches(bool devours)
    {
        if (Free && !Rooted && !Burdened && !IsOnFloor() && Wall == Vector3.Zero) (_wish, _devours) = (0.2f, devours);
        if (!Allows("grab") || !Free || Rooted || Burdened || !IsOnFloor() || Wall != Vector3.Zero || City?.Life is not { } life) return;
        var way = Pushed is var push && push != Vector3.Zero ? push.Normalized() : Level;
        float run = Velocity.Slide(Up).Length(), far = _fast && run > Hurry ? Fetches + run * 0.2f : Fetches;
        IPrey? prey = life.Seek(Middle, way, false).Mark as IPrey;
        if (prey is not { Graspable: true } || Apart(prey) > far) prey = life.Passer(Middle, way).Mark as IPrey;
        if (prey is not { Graspable: true } || Apart(prey) > far) prey = null;
        if (devours && prey == null) return;
        Desist();
        _rush = _fast && run > Hurry ? run : 0f;
        Begin(Deed.Grab, _rush > 0f ? "agent_grabdash" : "agent_grab");
        if (_rush > 0f) (_drive, Facing) = (way.Slide(Up).Normalized() * run, way.Slide(Up).Normalized());
        (_prey, _devours) = (null, devours);
        _reached = prey;
        if (prey != null) Facing = Toward(prey) is var to && to != Vector3.Zero ? to : Facing;
    }

    private const float Hurry = 5f;
    private float _wish, _rush;
    private bool _devours;
    private IPrey? _reached;
    private static Vector3 Place(IPrey prey) => ((IMark)prey).Place;
    private float Apart(IPrey prey) => (Place(prey) - Middle).Slide(Up).Length() + MathF.Max(0f, MathF.Abs(Place(prey).Y - Middle.Y) - 1f) * 2f;
    private Vector3 Toward(IPrey prey) => (Place(prey) - Middle).Slide(Up) is var gap && gap.LengthSquared() > 0.001f ? gap.Normalized() : Vector3.Zero;

    protected override void PressAttack(string button)
    {
        if (button == "Kick")
        {
            if (_prey != null) Consume();
            else if (!Burdened && !Rooted) Snatches(true);
            return;
        }
        if (Burdened || Gunning) return;
        if (!Rooted) base.PressAttack(button);
    }

    private void PressThrow(bool pressed)
    {
        if (!Burdened || Rooted || !Free) return;
        if (pressed)
        {
            _wind = 0f;
            return;
        }
        if (_wind < 0f) return;
        bool tap = _wind < Tapped;
        _power = tap ? 0f : Math.Clamp((_wind - Tapped) / WindUp, 0.15f, 1f);
        Facing = Aimed();
        Begin(Deed.Throw, _load != null ? tap ? "agent_heave" : "agent_hurl" : tap ? "agent_throw" : "agent_fling");
    }

    public void Consume()
    {
        if (_prey is not { Active: true, Fed: true } || Rooted || !IsOnFloor()) return;
        _healed = 0f;
        _was = _prey.Held ?? HeldAt();
        Begin(Deed.Consume, "agent_consume");
        if (_prey is Walker) _prey.Seize("feed_loop", _was);
        Flash(AgentEffects.Eats, Middle + Level * 0.72f + Up * 0.12f);
        City?.Life?.Cry(_prey, "feed");
    }

    private Vector3 Aimed() => (-Camera.GlobalBasis.Z).Slide(Up) is var way && way.LengthSquared() > 0.001f ? way.Normalized() : Level;

    private Transform3D HeldAt()
    {
        var hand = _tendrils?.Palm(true) ?? Middle + Level;
        var ahead = Level;
        float lean = MathF.Acos(Math.Clamp((hand.Y - GlobalPosition.Y - 0.12f) / 1.62f, 0.3f, 1f));
        Vector3 tall = Up * MathF.Cos(lean) + ahead * MathF.Sin(lean), front = Up * MathF.Sin(lean) - ahead * MathF.Cos(lean);
        return new Transform3D(Basis.LookingAt(front, tall), hand + ahead * (0.26f * MathF.Cos(lean)) - tall * 0.72f);
    }

    private void Deeds(float dt)
    {
        if (_wish > 0f && (_wish -= dt) > 0f && IsOnFloor())
        {
            _wish = 0f;
            Snatches(_devours);
        }
        if (_deed == Deed.None && !Burdened)
        {
            _tendrils?.Clear();
            return;
        }
        if (Stricken || Down)
        {
            LetGo();
            return;
        }
        _deedTime += dt;
        float length = Motion.Duration(Action);
        switch (_deed)
        {
            case Deed.Grab: Reaches(dt); break;
            case Deed.Consume: Absorbs(dt); break;
            case Deed.Throw: Throws(); break;
            case Deed.Lift: Lifts(); break;
            case Deed.Hook: Reels(); break;
        }
        if (_deed != Deed.None && _deedTime >= length) (_deed, _drive, ActionTime) = (Deed.None, Vector3.Zero, 0f);
        if (_deed == Deed.None && Winding && Burdened)
        {
            _wind += dt;
            if (IsOnFloor()) Facing = Turn(Level, Aimed(), Up, dt, 9f, 0.999f);
        }
        bool keeps = _deed is Deed.None or Deed.Grab || _deed == Deed.Throw && !_acted;
        if (keeps) Holds(dt);
        if (keeps) Carries();
    }

    private void Reaches(float dt)
    {
        float snatch = _rush > 0f && Action == "agent_grabdash" ? Hits(Action) : Snatch;
        if (_rush > 0f && (_acted || _reached == null))
        {
            var push = Pushed;
            if (push != Vector3.Zero) Facing = Turn(Level, push.Normalized(), Up, dt, 7f, 0.999f);
            float speed = push != Vector3.Zero ? _rush : MathF.Max(0f, _drive.Length() - 30f * dt);
            _drive = Level * speed;
        }
        else if (!_acted && _reached is { } prey)
        {
            var way = Toward(prey);
            if (way != Vector3.Zero) Facing = way;
            float left = MathF.Max(snatch - _deedTime, dt), gap = (Place(prey) - Middle).Slide(Up).Length() - Arm;
            _drive = Level * Math.Clamp(gap / left, -4f, _rush > 0f ? 30f : 14f);
        }
        else _drive = _drive.MoveToward(Vector3.Zero, 60f * dt);
        if (_acted || Action == "agent_whipgrab" || _deedTime < snatch) return;
        _acted = true;
        if (_reached is not { Graspable: true } caught || Apart(caught) > 2.2f) return;
        caught = City?.Life?.Grasp(caught) ?? caught;
        _prey = caught;
        _reached = null;
        _holding = 0f;
        _was = new Transform3D(Basis.LookingAt(-Level, Up), Place(caught));
        caught.Seize(caught.Real is Walker ? "runscream" : "feed_loop", _was);
        City?.Life?.Cry(caught, "thug_hit");
        if (caught.Real is Walker) City?.Life?.Jolt();
        Input.StartJoyVibration(0, 0.3f, 0.5f, 0.12f);
        Flash(AgentEffects.Holds, Place(caught));
        if (_devours)
        {
            _deed = Deed.None;
            Consume();
            return;
        }
        City?.Hud?.Say("\"E\" CONSUME     \"F\" THROW - HOLD TO CHARGE", 3f);
    }

    private void Holds(float dt)
    {
        if (_prey is not { } prey) return;
        if (!prey.Active || !prey.Fed)
        {
            _prey = null;
            _wind = -1f;
            return;
        }
        if (prey.Spurns > 0f && _holding > 0.5f)
        {
            float cost = prey.Spurns;
            _prey = null;
            prey.Burst(HeldAt());
            LetGo();
            Suffer(new Blow(cost, Harm.Directed, -Facing, "Electro_Eject"));
            return;
        }
        _holding += dt;
        var at = _was.InterpolateWith(HeldAt(), Math.Clamp(_holding / 0.16f, 0f, 1f));
        prey.Carry(at);
        _tendrils?.Bind(at.Origin + at.Basis.Y * 0.5f, _holding, Math.Clamp(_holding / 0.3f, 0f, 1f));
    }

    private void Absorbs(float dt)
    {
        if (_prey is not { } prey)
        {
            _tendrils?.Absorb(Middle + Level * 0.6f, Middle + Up * 0.45f, MathF.Max(_deedTime, Gone));
            return;
        }
        if (!prey.Active || !prey.Fed)
        {
            LetGo();
            return;
        }
        var near = new Transform3D(Basis.LookingAt(-Level, Up), Middle + Level * 0.72f + Up * 0.12f);
        var at = _was.InterpolateWith(near, Math.Clamp(_deedTime / 0.35f, 0f, 1f));
        prey.Carry(at);
        _tendrils?.Absorb(at.Origin, Middle + Up * 0.45f, _deedTime, prey.Real is Walker ? 0.4f : 0.5f);
        Feeds();
        if (_deedTime < Gone) return;
        Gains(prey.Real is Walker ? Snack : Feast);
        prey.Swallowed = true;
        prey.Vanish();
        _prey = null;
        Ate();
        Input.StartJoyVibration(0, 0.6f, 0.8f, 0.2f);
    }

    private void Feeds()
    {
        float due = Of(Gene.Feed) * Math.Clamp((_deedTime - MealFrom) / (MealTo - MealFrom), 0f, 1f);
        if (due > _healed) Health.Add(due - _healed);
        _healed = MathF.Max(_healed, due);
    }

    private float Hits(string state) => Motion.Times(state, "attack_times") is [var at, ..] ? at : 0.3f;

    private void Throws()
    {
        float before = _deedTime - (float)GetPhysicsProcessDeltaTime();
        _drive = Motion.Path(Action) is { } path ? Level * (path.Between(MathF.Max(0f, before), _deedTime).Step.Z / MathF.Max(0.001f, _deedTime - before)) : Vector3.Zero;
        if (!_acted) Facing = Turn(Level, Aimed(), Up, 0.016f, 12f, 0.999f);
        if (_acted || _deedTime < Hits(Action)) return;
        _acted = true;
        City?.BeginPropAttack();
        Flash(AgentEffects.Frees, Middle);
        if (_load is { } load)
        {
            var from = GameSpace.ToGodot(load.Middle);
            Frees();
            load.Throw(GameSpace.ToGodot(Cast(from, Mathf.Lerp(Chucked, Hurled, _power) * Might, 9.8f * Weight)), new Vector3(GD.Randf() - 0.5f, GD.Randf() - 0.5f, GD.Randf() - 0.5f) * (1f + 2f * _power), Weight, null);
            City?.Life?.Heaves(load, true);
        }
        else if (_prey is { Active: true, Fed: true } prey)
        {
            var at = prey.Held ?? HeldAt();
            _prey = null;
            if (prey.Real is CarPerson) prey.Seize("feed_end", at);
            _fliers.Add(new Flier(prey, at, Cast(at.Origin, Mathf.Lerp(Tossed, Flung, _power) * Might, 9.8f * Drops), Mathf.Lerp(18f, 45f, _power) * Might));
            City?.Life?.Cry(prey, "spat");
        }
        _tendrils?.Clear();
        Input.StartJoyVibration(0, 0.3f + 0.5f * _power, 0.4f + 0.6f * _power, 0.15f);
    }

    private Vector3 Cast(Vector3 from, float speed, float gravity)
    {
        var look = -Camera.GlobalBasis.Z;
        var flat = Aimed();
        Vector3? foe = City?.Life?.Seek(Middle, flat, false) is ({ Around: true } mark, <= CityLife.Targeted) ? mark.Place : null;
        var goal = foe ?? from + (flat * (_brute ? Farther : Usual) + Up * Math.Clamp((_brute ? Farther : Usual) * (look.Y + 0.2f), -3f, _brute ? 26f : 14f));
        var way = goal - from;
        float time = MathF.Max(0.08f, way.Length() / speed);
        return way / time + Up * (0.5f * gravity * time);
    }

    protected override bool PicksUp()
    {
        bool hurdles = Hurdles, hurries = _fast && Velocity.Slide(Up).Length() > Hurry;
        if (Burdened || Rooted || !MayUse || !IsOnFloor() && !hurdles || Wall != Vector3.Zero || CurrentAttack != null || !Tuning.Flag("interact_throwable_enabled", true)) return false;
        Vector3 spot = GameSpace.ToGodot(Middle), ahead = GameSpace.ToGodot(Facing);
        ILoad? car = City?.Life?.Within(spot, ahead), thing = City?.Story?.Within(spot, ahead);
        if (car == null && (hurries || hurdles)) car = City?.Life?.Within(GameSpace.ToGodot(Middle + Level * (hurdles ? -1f : 2.2f)), ahead) ?? City?.Life?.Within(GameSpace.ToGodot(Middle + Level * 1.2f), ahead);
        var load = car == null || thing != null && thing.Pose.Origin.DistanceSquaredTo(spot) < car.Pose.Origin.DistanceSquaredTo(spot) ? thing : car;
        if (load == null) return false;
        if (!hurdles && City?.Life is { } life)
        {
            float gap = MathF.Max(2f, (GameSpace.ToGodot(load.Middle) - Middle).Slide(Up).Length());
            if (life.Seek(Middle, Level, false) is ({ } foe, <= 2) && foe is IPrey { Graspable: true } near && Apart(near) < gap) return false;
            if (life.Passer(Middle, Level) is ({ } passer, <= 2) && passer is IPrey { Graspable: true } by && Apart(by) < gap) return false;
        }
        var middle = GameSpace.ToGodot(load.Middle);
        var over = (hurries || hurdles) && CityLife.BodyOf(load) != null ? Beyond(load, middle, hurdles) : null;
        if (over == null && (hurdles || (middle - Middle).Slide(Up).Length() > 4.5f)) return false;
        Desist();
        Told?.Invoke("entity::INTERACTION_PRE_INTERACT_PHASE");
        Begin(Deed.Lift, over != null ? "agent_liftdash" : "agent_lift");
        load = City?.Life?.Grasp(load) ?? load;
        _load = load;
        Facing = (middle - Middle).Slide(Up) is var to && to.LengthSquared() > 0.01f ? to.Normalized() : Facing;
        if (over is { } far)
        {
            var leap = (far - GlobalPosition).Slide(Up);
            (Facing, _drive) = (leap.Normalized(), leap / Vaulted);
            Holding(load);
        }
        return true;
    }

    private const float Vaulted = 0.62f;

    private void Holding(ILoad load)
    {
        _body = CityLife.BodyOf(load);
        if (_body == null) return;
        _layer = _body.CollisionLayer;
        _body.CollisionLayer = 0;
    }

    private Vector3? Beyond(ILoad load, Vector3 middle, bool airs)
    {
        var way = Velocity.Slide(Up).Normalized();
        var frame = GameSpace.ToGodot(load.Pose).Basis;
        if (!airs && (middle - Middle).Slide(Up).Normalized().Dot(way) < 0.6f) return null;
        float ground = airs ? middle.Y - load.Half.Y : GlobalPosition.Y;
        float deep = MathF.Abs(frame.X.Dot(way)) * load.Half.X + MathF.Abs(frame.Z.Dot(way)) * load.Half.Z;
        var past = middle.Slide(Up) + Up * ground + way * (deep + 0.7f);
        float length = (past - GlobalPosition).Slide(Up).Dot(way);
        if (length is < 0.8f or > 9f) return null;
        var high = GlobalPosition.Slide(Up) + Up * (ground + 2.4f);
        if (Ray(high, high + (past - GlobalPosition).Slide(Up) + way * 1.2f, BoxWorld.Solid) != null) return null;
        return Ray(past + Up * 2.4f, past - Up * 0.6f, BoxWorld.Solid) is { } floor && MathF.Abs(floor.Position.Y - ground) < 0.7f ? past : null;
    }

    private (Transform3D Frame, Vector3 Offset) Overhead(ILoad load)
    {
        var hands = _tendrils == null ? Middle + Up : (_tendrils.Palm(true) + _tendrils.Palm(false)) * 0.5f;
        var over = new Vector3(GlobalPosition.X, hands.Y, GlobalPosition.Z) + Level * 0.1f;
        return (new Transform3D(Basis.LookingAt(Level, Up), over), Up * (load.Half.Y + 0.04f));
    }

    private Transform3D Loaded(ILoad load)
    {
        var (frame, lift) = Overhead(load);
        var turn = new Basis(Up, MathF.Atan2(-Level.X, -Level.Z) + _turned);
        return new Transform3D(turn, frame.Origin + lift - turn * _goal);
    }

    private void Lifts()
    {
        if (_load is not { } load) return;
        if (!load.Usable)
        {
            LetGo();
            return;
        }
        if (_deedTime >= Vaulted && _drive != Vector3.Zero) _drive = Vector3.Zero;
        float grips = Hits(Action);
        if (_deedTime < grips) return;
        if (!_acted)
        {
            _acted = true;
            _was = GameSpace.ToGodot(load.Pose);
            var ahead = _was.Basis.Z.Slide(Up).Normalized();
            float yaw = MathF.Atan2(ahead.X, ahead.Z) - MathF.Atan2(-Level.X, -Level.Z);
            _turned = MathF.Round(yaw / (Mathf.Pi / 2f)) * (Mathf.Pi / 2f);
            _goal = _was.Basis.Inverse() * (GameSpace.ToGodot(load.Middle) - _was.Origin);
            if (_body == null) Holding(load);
            Told?.Invoke("entity::INTERACTION_INTERACT_PHASE");
            City?.Life?.Heaves(load, false);
            Flash(AgentEffects.Heave, Foot);
            City?.Hud?.Say("\"F\" THROW - HOLD TO CHARGE", 3f);
        }
        float share = Math.Clamp((_deedTime - grips) / MathF.Max(0.05f, (Action == "agent_liftdash" ? 0.86f : Motion.Duration(Action)) - grips), 0f, 1f);
        share = share * share * (3f - 2f * share);
        load.Carry(GameSpace.ToGodot(_was.InterpolateWith(Loaded(load), share)));
    }

    private void Carries()
    {
        if (_load is not { } load) return;
        if (!load.Usable)
        {
            LetGo();
            return;
        }
        load.Carry(GameSpace.ToGodot(Loaded(load)));
    }

    private void Frees()
    {
        if (_body != null && IsInstanceValid(_body)) _body.CollisionLayer = _layer;
        (_body, _load) = (null, null);
    }

    private void LetGo()
    {
        if (_prey != null || _load != null) Flash(AgentEffects.Frees, Middle);
        if (_prey is { Active: true, Fed: true } prey) prey.Discard();
        if (_load is { } load)
        {
            bool raised = _body != null || _acted || _deed != Deed.Lift;
            Frees();
            if (raised && load.Usable) load.Drop();
        }
        (_prey, _reached, _deed, _wind, _drive, _hook, _hooks) = (null, null, Deed.None, -1f, Vector3.Zero, -1f, false);
        if (Action.StartsWith("agent_")) ActionTime = 0f;
        _tendrils?.Clear();
    }

    protected override void Interrupted()
    {
        base.Interrupted();
        LetGo();
    }

    public override void _ExitTree()
    {
        if (Growth is { } growth)
        {
            growth.Changed -= Matures;
            growth.Keep();
        }
        LetGo();
        foreach (var flier in _fliers) Lands(flier, false);
        _fliers.Clear();
        Shuts();
        base._ExitTree();
    }

    private void Flights(float dt)
    {
        for (int i = _fliers.Count - 1; i >= 0; --i)
        {
            var flier = _fliers[i];
            if (!flier.Prey.Active || !flier.Prey.Fed)
            {
                _fliers.RemoveAt(i);
                continue;
            }
            flier.Time += dt;
            Vector3 from = flier.At.Origin;
            flier.Speed += Vector3.Down * (9.8f * Drops * dt);
            var to = from + flier.Speed * dt;
            var hit = Ray(from, to + flier.Speed.Normalized() * 0.3f, BoxWorld.Solid);
            if (City?.Strike(from, from, to, 0.75f, flier.Harm) == true && City.Life?.Swept is { Count: > 0 } swept)
            {
                Sounds?.Foley("ATTACK_IMPACT", swept[0].Surface, 1f);
                flier.Speed *= 0.6f;
            }
            if (hit is { } wall) to = wall.Position + wall.Normal * 0.3f;
            var flat = flier.Speed.Slide(Up);
            var facing = flat.LengthSquared() > 0.01f ? Basis.LookingAt(-flat.Normalized(), Up) : flier.At.Basis;
            flier.At = new Transform3D(facing * new Basis(Vector3.Right, MathF.Min(1.35f, flier.Time * 5f)), to);
            flier.Prey.Carry(flier.At);
            if (hit == null && flier.Time < 6f) continue;
            _fliers.RemoveAt(i);
            Lands(flier, true);
        }
    }

    private void Lands(Flier flier, bool hard)
    {
        var prey = flier.Prey;
        if (!prey.Active || !prey.Fed) return;
        var at = flier.At.Origin;
        if (Ray(at + Up * 0.2f, at + Vector3.Down * 60f, BoxWorld.Solid) is { } ground) at.Y = ground.Position.Y + (prey.Real is Walker ? 0f : 0.9f);
        prey.Carry(new Transform3D(new Basis(Up, MathF.Atan2(flier.At.Basis.Z.X, flier.At.Basis.Z.Z)), at));
        if (!hard)
        {
            prey.Discard();
            return;
        }
        City?.Life?.HitGround(GameSpace.ToGodot(at));
        prey.Discard();
        if (prey.Active && !prey.Fed) ((IMark)prey).Struck(new Blow(flier.Harm, Harm.Directed, flier.Speed, "Knock_Down_Blow", ByHero: true));
    }
}
