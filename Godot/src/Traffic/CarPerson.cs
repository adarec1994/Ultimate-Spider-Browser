using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Traffic;

internal enum Step { OnFoot, Searching, GoingToCar, GettingIn, Driving, Fleeing, GettingOut, Fighting, Down }

internal interface IPersonWorld : IBrawlWorld
{
    Ride? NearestCar(Vector3 position);
    Vector3 Refuge(Vector3 from);
    void Announce(string signal, CarPerson person);
}

internal sealed class Ride(TrafficCar car, CarView view)
{
    public void Deconstruct(out TrafficCar driven, out CarView drawn) => (driven, drawn) = (Car, View);
    public readonly TrafficCar Car = car;
    public readonly CarView View = view;
    public readonly CarPerson?[] Seats = new CarPerson?[5];
    public CarPerson? Person => Seats[0];
    public bool Occupied => Array.Exists(Seats, s => s != null);
    public bool Invulnerable;
    public bool Rooted;
    public bool Claimed;
    public CarCombat? Combat;
    public IMark? Target;
    public bool Told;
    public bool Scripted;
    public Transform3D? Loose;
    public Vector3? Spot;
    public ulong Rang;
    public ulong Bowled;
    public CityLife.Flight? Flight;
    public int Tag;
    public (string Pack, string Name)? Kind;
}

internal sealed class CarPerson(IPersonWorld world, PersonModel body) : IMark, IPrey
{
    private const float ApproachSpeed = 4f, DoorReach = 1f, RunSpeed = 6f;
    public const int Gun = 4;
    public readonly PersonModel Body = body;
    public bool Active { get; private set; }
    public Step State { get; private set; }
    public Vector3 Position { get; private set; }
    public Vector3 Forward { get; private set; } = new(0, 0, 1);
    public Ride? Ride { get; private set; }
    public int Seat { get; private set; }
    public string Clip { get; private set; } = "";
    public int ClipSerial { get; private set; }
    public float Health => Fight.Health.Points;
    public Brawler Fight { get; } = new(world, body.Moves);
    public bool InsideCar => State is Step.Driving or Step.Fleeing;
    public bool Guns => State == Step.Driving && Seat == Gun && Fight.Mind != null;
    public bool WantsOut { get; set; }
    public bool Dismissed { get; set; }
    public Action<CarPerson>? OnSeated { get; set; }
    public bool Scripted { get; init; }
    public Action<string>? Heard { get; set; }
    public Func<Ride, Vector3, bool>? Rammed { get; set; }
    public Func<Mind?>? Thinks { get; set; }
    public Action<string, object[]>? Asked { get; set; }
    public Func<string, (CarPerson? Person, Transform3D Pose, float Points)?>? Finds { get; set; }
    public Func<string, Vector3, bool>? Boxes { get; set; }
    public Action<Attack, float, float, float>? Acting { get; set; }
    public Func<string, IChore?>? Chores { get; set; }
    public Action<string, Vector3, float, float>? Hurls { get; set; }
    public Action<CityLife.Shot>? Launched { get; set; }
    public Action<CityLife.Shot, object?>? WentOff { get; set; }
    public object? Quarry { get; set; }
    public Meal? Meal { get; set; }
    public static readonly object Hero = new();
    public int Aside { get; set; }
    public int Tag { get; set; }
    public Func<Blow, bool>? Forwards { get; set; }
    public Action<Vector3, float>? Ties { get; set; }
    public readonly Regard Eye = new();
    public readonly System.Collections.Generic.Dictionary<int, int> Fired = [];
    public readonly System.Collections.Generic.HashSet<object> Spared = [];
    public readonly System.Collections.Generic.HashSet<object> Ignores = [];
    public readonly Godot.Collections.Array<Rid> Through = [];
    public float Pace { get => Body.Pace; set => Body.Pace = value; }
    public bool Overlooked { get; set; }
    public bool Marked { get; set; }
    public bool Hidden { get; set; }

    public Vector3 Nearest(Vector3 at)
    {
        if (Body.Hull is not { } hull) return Position;
        var pose = Body.Root.GlobalTransform;
        return GameSpace.ToGodot(pose * (pose.AffineInverse() * GameSpace.ToGodot(at)).Clamp(hull.Position, hull.End));
    }

    private bool Fights => Scripted || Body.Role is Cast.Thug or Cast.Cop && Body.Moves.Attacks.Length > 0;
    Vector3 IMark.Place => GameSpace.ToGodot(Position);
    Vector3 IMark.Chest => Body.Bones is { } bones && bones.FindBone("spine1") is >= 0 and var spine ? bones.GlobalTransform * bones.GetBoneGlobalPose(spine).Origin : GameSpace.ToGodot(Position);
    Vector3 IMark.Ahead => GameSpace.ToGodot(Forward);
    bool IMark.Around => Active && State == Step.Fighting && !Fight.Finished && !Fight.Asleep && !Hidden && Fight.Stance is not (Stance.Eaten or Stance.Cuffed);
    bool IMark.Standing => ((IMark)this).Around && Fight.Standing;
    void IMark.Hang(Vector3 from, float length, Material? web)
    {
        Body.Web = web;
        if (Ties != null)
        {
            Ties(from, length);
            return;
        }
        Fight.Hang(GameSpace.ToGodot(from), length);
    }
    bool IMark.Alive => !Fight.Health.Gone;
    string IMark.Surface => Body.Moves.Impacts?.Surface ?? "DEFAULT";
    private static Blow Here(in Blow blow) => blow with { Way = GameSpace.ToGodot(blow.Way), Spot = blow.Spot is { } spot ? GameSpace.ToGodot(spot) : null };
    bool IMark.Expects(in Blow blow, float soon) => Forwards == null && ((IMark)this).Around && Fight.Expects(Here(blow), soon);

    bool IMark.Struck(in Blow blow)
    {
        if (!((IMark)this).Around) return false;
        if (Forwards != null) return Forwards(blow);
        if (blow.ByHero) Aside = 0;
        return Fight.Suffer(Here(blow), blow.By?.Name ?? "");
    }
    public bool Edible => Active && !InsideCar && !Hidden && !Overlooked && (State is Step.Fighting or Step.OnFoot) && !Fight.Asleep && Fight is { Beaten: false, Tasty: true, Stance: not (Stance.Eaten or Stance.Cuffed) };
    private const float Heaviest = 150f;
    bool IPrey.Graspable => Active && !InsideCar && !Hidden && !Overlooked && (State is Step.Fighting or Step.OnFoot) && !Fight.Asleep && Fight.Health.Most <= Heaviest &&
        Fight is { Beaten: false, Stance: not (Stance.Eaten or Stance.Cuffed) };
    bool IPrey.Fed => Fight.Stance == Stance.Eaten;
    Transform3D? IPrey.Held => Fight.Stance == Stance.Eaten && Fight.Led is { } led ? GameSpace.ToGodot(led) : null;
    bool IPrey.Swallowed { get => Fight.Swallowed; set => Fight.Swallowed = value; }
    void IPrey.Seize(string clip, Transform3D at)
    {
        if (State != Step.Fighting) Brawl();
        Fight.Seize(clip == "feed_loop", GameSpace.ToGodot(at));
    }
    void IPrey.Carry(Transform3D at) => Fight.Hold(GameSpace.ToGodot(at));
    bool IPrey.Bite(float damage) => Fight.Drain(damage);
    float IPrey.Points => Fight.Health.Points;
    void IPrey.Fling(Transform3D from) => Fight.Spit(GameSpace.ToGodot(from));
    void IPrey.Discard() => Fight.Waste();
    void IPrey.Vanish()
    {
        Fight.Drain(Fight.Health.Points);
        Hidden = true;
        Fight.Waste();
    }
    float IPrey.Spurns => Fight.Spurns;
    void IPrey.Burst(Transform3D from) => Fight.Burst(GameSpace.ToGodot(from));

    private const float SettleTime = 0.2f;
    private float _time, _length = 1f, _side = 1f, _stuck, _wait;
    private Transform3D _from;
    private bool _bail, _borrowed;
    private float _swung;

    private static Vector3 Level(Vector3 v) => new(v.X, 0f, v.Z);

    public int Lives { get; private set; }
    public bool Told { get; set; }

    private void Come()
    {
        if (!Active) (Lives, Told, Hidden) = (Lives + 1, false, false);
        Active = true;
    }

    public void Spawn(Vector3 position, Vector3 forward)
    {
        Come();
        Position = position;
        Forward = Level(forward).IsZeroApprox() ? new Vector3(0, 0, 1) : Level(forward).Normalized();
        Fight.Stature = Body.Stature;
        Fight.Place(position, Forward);
        WantsOut = Dismissed = Marked = _bail = false;
        OnSeated = null;
        _stuck = _time = _wait = 0f;
        Enter(Step.OnFoot, "idle");
        Stand();
    }

    public void Mirror(PersonGlimpse seen, Vector3 position, Vector3 forward)
    {
        (Active, Position, State) = (true, position, seen.Is(Looks.Fights) ? Step.Fighting : seen.Is(Looks.Inside) ? Step.Driving : Step.OnFoot);
        if (!Level(forward).IsZeroApprox()) Forward = Level(forward).Normalized();
        (Hidden, Marked, Overlooked) = (seen.Is(Looks.Hidden), seen.Is(Looks.Marked), seen.Is(Looks.Overlooked));
        Fight.Stature = Body.Stature;
        Fight.Mirror((Stance)Math.Min(seen.Stance, (byte)Stance.Led), position, Forward, seen.Is(Looks.Rounds), seen.Is(Looks.Webbed), seen.Is(Looks.Tied), seen.Is(Looks.Asleep), seen.Is(Looks.Warns), seen.Left, seen.Most);
    }

    public void Remove()
    {
        Release();
        Active = false;
    }

    public void Board(Ride ride, int seat = 0)
    {
        Release();
        (Ride, Seat) = (ride, seat);
        ride.Seats[seat] = this;
        Come();
        WantsOut = Dismissed = _bail = false;
        Fight.Place(ride.Car.Position, ride.Car.Forward);
        _swung = 0f;
        if (seat == 0)
        {
            ride.Claimed = true;
            ride.Car.OpenToDrivers = false;
            Drive();
        }
        else Enter(Step.Driving, Named("drive"));
    }

    public void StealCar() => Enter(Step.Searching, "idle");

    public void Flee()
    {
        if (!InsideCar) return;
        State = Step.Fleeing;
        _time = 0f;
    }

    private string Named(string act) => Ride is { View.Model.Tall: true } && Body.Has($"{act}B{Seat}") ? $"{act}B{Seat}" : act + Math.Min(Seat, 1);

    private void Enter(Step state, string clip)
    {
        State = state;
        Clip = clip;
        ClipSerial++;
    }

    private void Release()
    {
        if (Ride == null) return;
        if (State == Step.GoingToCar) Ride.Car.Unhold();
        if (Ride.Seats[Seat] == this) Ride.Seats[Seat] = null;
        if (Seat == 0)
        {
            Ride.Claimed = false;
            if (_borrowed) Ride.Car.Recyclable = true;
        }
        _borrowed = false;
        Ride = null;
        Seat = 0;
        Fight.Rooted = false;
    }

    public void Leave()
    {
        if (Ride == null || !InsideCar) return;
        var seat = GameSpace.ToGodot(Ride.View.Seat(Seat).Orthonormalized());
        Release();
        Position = seat.Origin + Body.Stature * Vector3.Up;
        if (!Level(seat.Basis.Z).IsZeroApprox()) Forward = Level(seat.Basis.Z).Normalized();
        Enter(Step.OnFoot, "idle");
        Brawl();
    }

    private void Drive()
    {
        Enter(Step.Driving, Named("drive"));
        Ride!.Seats[0] = this;
        _borrowed = Ride.Car.Recyclable;
        Ride.Car.Take();
        Ride.Car.Resume();
        if (!Scripted) world.Announce("AI_GET_IN_CAR_FINISHED", this);
        OnSeated?.Invoke(this);
    }

    public Transform3D Pose
    {
        get
        {
            if (Ride is { View: var car })
            {
                var seat = car.Seat(Seat);
                float gone = _length - _time;
                switch (State)
                {
                    case Step.Driving or Step.Fleeing: return Guns ? seat * new Transform3D(new Basis(Vector3.Up, _swung), Vector3.Zero) : seat;
                    case Step.GettingOut: return seat * Body.Carried(Clip, gone / _length);
                    case Step.GettingIn:
                        var path = seat * Body.Carried(Clip, 1f).AffineInverse() * Body.Carried(Clip, gone / _length);
                        return gone < SettleTime ? _from.InterpolateWith(path, gone / SettleTime) : path;
                }
            }
            return GameSpace.ToGodot(Fight.Wall != null ? new Transform3D(Fight.Attitude, Position) : new Transform3D(new Vector3(Forward.Z, 0f, -Forward.X), Vector3.Up, Forward, Position));
        }
    }

    private void Stand()
    {
        if (world.Ground(Position) is not { } ground) return;
        var at = Position;
        at.Y = ground + Body.Stature;
        Position = at;
    }

    private void Aim(float dt)
    {
        var place = GameSpace.ToGodot(Ride!.View.Seat(Gun).Origin) + Body.Stature * Vector3.Up;
        Fight.Rooted = true;
        Fight.Put(place, Forward.Rotated(Vector3.Up, -_swung));
        Fight.Advance(dt);
        _swung = -Forward.SignedAngleTo(Fight.Forward, Vector3.Up);
        Position = place;
    }

    private bool Walk(Vector3 target, float speed, float radius, float dt)
    {
        var way = Level(target - Position);
        float distance = way.Length();
        if (distance <= radius) return true;
        way /= distance;
        if (world.Obstructed(Position, Position + way * 0.5f))
        {
            var slide = new Vector3(way.Z, 0f, -way.X) * _side;
            if (world.Obstructed(Position, Position + slide * 0.5f)) _side = -_side;
            else way = slide;
            _stuck += dt;
        }
        else _stuck = Math.Max(0f, _stuck - dt);
        Forward = Brawler.Turned(Forward, way, Math.Min(1f, 8f * dt));
        Position += way * Math.Min(speed * dt, distance);
        return false;
    }

    public void Put(Vector3 position, Vector3 forward)
    {
        Position = position;
        if (!Level(forward).IsZeroApprox()) Forward = Level(forward).Normalized();
        Fight.Put(position, Forward);
    }

    public bool Hit(in Blow blow, string attack = "")
    {
        if (!Active || InsideCar || State is Step.GettingIn or Step.GettingOut or Step.Down) return false;
        if (Forwards != null) return Forwards(blow with { Way = GameSpace.ToGodot(blow.Way), Spot = blow.Spot is { } spot ? GameSpace.ToGodot(spot) : null });
        if (State != Step.Fighting) Brawl();
        return Fight.Suffer(blow, attack);
    }

    public void Brawl()
    {
        Release();
        var health = Fight.Health.Points;
        Fight.Place(Position, Forward);
        Fight.Health.Set(health);
        if (Thinks != null) Fight.Mind = Thinks();
        State = Step.Fighting;
    }

    public void Advance(float dt)
    {
        if (!Active) return;
        if (Ride is { Car.Active: false })
        {
            Position = GameSpace.ToGodot(Ride.View.Door(Seat).Origin);
            Release();
            Stand();
            _bail = true;
            Enter(Step.OnFoot, "run");
            if (Fights) Brawl();
        }
        switch (State)
        {
            case Step.Fighting:
                Fight.Advance(dt);
                (Position, Forward) = (Fight.Position, Fight.Forward);
                break;
            case Step.Searching:
                if ((_wait -= dt) > 0f) break;
                _wait = 0.5f;
                if (world.NearestCar(Position) is not { } found) break;
                Ride = found;
                found.Claimed = true;
                found.Car.Hold();
                _stuck = 0f;
                Enter(Step.GoingToCar, "run");
                world.Announce("going_to_steal_car", this);
                break;
            case Step.GoingToCar:
                if (_stuck > 4f || Position.DistanceSquaredTo(Ride!.Car.Position) > 10000f)
                {
                    Release();
                    Enter(Step.Searching, "idle");
                    break;
                }
                bool there = Walk(GameSpace.ToGodot(Ride.View.Door(0).Origin), ApproachSpeed, DoorReach, dt);
                Stand();
                if (!there || Ride.Car.Speed > 0.2f) break;
                Ride.Car.OpenToDrivers = false;
                _from = Pose;
                Enter(Step.GettingIn, Named("getin"));
                Ride.View.OpenDoor(0, true);
                _time = _length = Body.Length(Clip);
                break;
            case Step.GettingIn:
                if ((_time -= dt) > 0f) break;
                Ride!.Car.Unhold();
                Drive();
                break;
            case Step.Driving:
            case Step.Fleeing:
                Position = Ride!.Car.Position;
                Forward = Ride.Car.Forward;
                if (Guns) Aim(dt);
                if (WantsOut && Seat == 0) Ride.Car.PullUp();
                if ((WantsOut || Ride.Car.Spent) && Ride.Car.Speed < 0.1f)
                {
                    _bail = Ride.Car.Spent;
                    WantsOut = false;
                    if (Guns) Fight.Reset();
                    Enter(Step.GettingOut, Named("getout"));
                    Ride.View.OpenDoor(Seat, false);
                    _time = _length = Body.Length(Clip);
                    break;
                }
                if (State != Step.Fleeing || Seat != 0 || (_time -= dt) > 0f) break;
                _time = 12f;
                Ride.Car.Goto(world.Refuge(world.Hero ?? Position), 5f);
                break;
            case Step.GettingOut:
                if ((_time -= dt) > 0f) break;
                _time = 0f;
                var stood = GameSpace.ToGodot(Pose);
                (Position, Forward) = (stood.Origin, Level(stood.Basis.Z).Normalized());
                if (Seat == 0)
                {
                    Ride!.Car.SetDriver(Driver.Ambient);
                    Ride.Car.Siren = false;
                }
                Release();
                Stand();
                world.Announce("AI_GET_OUT_OF_CAR_FINISHED", this);
                Enter(Step.OnFoot, _bail ? "run" : "idle");
                if (Fights) Brawl();
                break;
            case Step.OnFoot when _bail:
                var away = Level(Position - (world.Hero ?? Position - Forward));
                if (away.IsZeroApprox()) away = Forward;
                Walk(Position + away.Normalized() * 10f, RunSpeed, 0.5f, dt);
                Stand();
                break;
        }
    }
}
