using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const float ArrivalRadius = 25f;
    private bool _trafficOn = true, _peopleOn = true;
    private readonly System.Collections.Generic.HashSet<object> _carless = [], _peopleless = [];

    internal void Still(object scene, bool cars, bool people)
    {
        if (cars && _carless.Add(scene)) ClearTraffic();
        if (people && _peopleless.Add(scene)) ClearCivilians();
    }

    internal void Resume(object scene)
    {
        _carless.Remove(scene);
        _peopleless.Remove(scene);
    }
    private readonly Dictionary<int, (Func<Vector3?> Where, object Owner, Interest Kind)> _attached = [];
    public float TrafficDensity { get; private set; } = 1f;
    public float ParkingDensity { get; private set; } = 0.5f;
    public float PedestrianDensity { get; private set; } = 1f;

    private int CarIndex(Ride ride) => _cars.IndexOf(ride);
    private Ride? CarAt(int car) => car >= 0 && car < _cars.Count ? _cars[car] : null;

    private Ride Mine(int car)
    {
        var ride = CarAt(car) ?? throw new ArgumentOutOfRangeException(nameof(car), $"There is no car {car}.");
        if (ride.Car.Parked && _graph?.OnRoad(ride.Car.Position, ride.Car.Forward) is { } road)
        {
            Vacate(ride);
            ride.Car.Drop(road.Lane, road.Point, road.Segment, false);
        }
        return ride;
    }

    public int NearestCar(Vector3 position, bool parked = false)
    {
        var at = GameSpace.ToGodot(position);
        int best = -1;
        float nearest = float.MaxValue;
        for (int i = 0; i < _cars.Count; ++i)
        {
            if (!_cars[i].Car.Active || _cars[i].Car.Parked != parked) continue;
            float distance = Flat(_cars[i].Car.Position - at);
            if (distance < nearest) (nearest, best) = (distance, i);
        }
        return best;
    }

    public Node3D? CarNode(int car) => CarAt(car)?.View;

    private const int Foreign = 7;
    private readonly Dictionary<GameEntry, (CarModel Model, SoundBank Sounds)> _fleet = [];
    private readonly Dictionary<string, (CarModel? Model, SoundBank Sounds)> _garage = new(StringComparer.OrdinalIgnoreCase);

    private (CarModel? Model, SoundBank Sounds) LoadCar(GameEntry pack, string name)
    {
        uint hash = GameAssets.Hash(name);
        var mesh = pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == hash);
        if (mesh != null && _fleet.TryGetValue(mesh, out var prepared)) return prepared;
        CarModel? made = null;
        var bank = new SoundBank(_assets, "CITY_ARENA", "STREAMS_SFX");
        if (mesh != null)
        {
            try
            {
                made = CarModel.Load(_assets, new PcmReader(mesh, _assets, true) { Rides = true }, (int)_city.Detail);
                bank.Read(_assets.Find(mesh, 4, hash)?.ReadBytes(1 << 20));
            }
            catch (System.IO.InvalidDataException e) { GD.PushWarning($"[Traffic] {name}: {e.Message}"); }
        }
        return (made, bank);
    }

    internal Ride? Bring(GameEntry pack, string name)
    {
        if (!_garage.TryGetValue(name, out var known)) _garage[name] = known = LoadCar(pack, name);
        if (known.Model is not { } model) return null;
        var car = new TrafficCar(this, Foreign) { WheelBase = model.WheelBase, Radius = model.Bounds.Size.Z * 0.5f };
        var view = new CarView(model) { Name = $"{name}{_cars.Count}" };
        view.Fit(new CarSounds(known.Sounds, _voices, _random));
        AddChild(view);
        view.Restyle(_random);
        var ride = new Ride(car, view) { Tag = ++_tags, Kind = (System.IO.Path.GetFileNameWithoutExtension(pack.Name).ToUpperInvariant(), name) };
        _cars.Add(ride);
        return ride;
    }

    internal void TakeAway(Ride ride)
    {
        foreach (var person in ride.Seats)
            if (person is { Scripted: false }) person.Remove();
        Withdraw(ride);
        if (Unlearn(ride.Tag)) Parts(ride.Tag);
        _cars.Remove(ride);
        ride.View.QueueFree();
    }

    internal void Stand(Ride ride, Vector3 position, Vector3 forward)
    {
        int points = ride.Car.Active ? ride.Car.Health - ride.Car.Hurt : _hitPoints;
        ride.Car.Park(position, forward, ride.Car.Active && ride.Car.Health > 0 ? ride.Car.Health : _hitPoints);
        if (points > 0) ride.Car.Repair(points);
        ride.Car.Take();
        ride.Car.OpenToDrivers = false;
    }

    internal void Stand(Ride ride, Transform3D pose)
    {
        pose = pose.Orthonormalized();
        var ahead = pose.Basis.Z.Slide(Vector3.Up);
        Stand(ride, pose.Origin, ahead.LengthSquared() > 0.0001f ? ahead : ride.Car.Forward);
        if (ride.Flight != null) return;
        ride.Loose = pose.Basis.Y.Y > 0.9998f ? null : GameSpace.ToGodot(pose);
        if (ride.Loose is { } lies) ride.View.GlobalTransform = lies;
    }

    internal int NumberOf(Ride ride) => _cars.IndexOf(ride);
    internal IEnumerable<Ride> CarsAround(Vector3 at, float radius) => _cars.Where(c => c.Car.Active && c.Car.Position.DistanceTo(at) <= radius);
    internal IEnumerable<IMark> PeopleAround(Vector3 at, float radius) =>
        _walkers.Where(w => w.Edible && w.Position.DistanceTo(at) <= radius).Concat<IMark>(_people.Where(p => !p.Scripted && ((IMark)p).Around && p.Position.DistanceTo(at) <= radius));
    internal void HurtCar(Ride ride, float damage) => Hurt(ride, (int)MathF.Ceiling(damage), ride.Car.Position);
    internal float HeightOf(Ride ride) => -ride.View.Bounds.Position.Y;

    internal VoiceLines? Lines => _voices;

    internal bool Speak(CarPerson person, string cue, Cuts cuts, int rank) => Talk(person.Body, cue, cuts, rank);

    internal bool Dress(CarPerson person, uint outfit)
    {
        if (!person.Body.Wear(_assets, outfit)) return false;
        Unlearn(person.Tag);
        return true;
    }

    internal void Fix(CarPerson? target) => _fixed = target;
    private CarPerson? _fixed;

    internal CarPerson? Carried { get; set; }

    public bool IsACar(Node? node) => node is CarView;

    public void EnableTraffic(bool on)
    {
        _trafficOn = on;
        if (!on) ClearTraffic();
    }

    private void ClearTraffic()
    {
        foreach (var ride in _cars)
            if (ride.Car.Active && ride.Car.Recyclable) Withdraw(ride);
    }

    public void EnableCivilians(bool on)
    {
        _peopleOn = on;
        if (!on) ClearCivilians();
    }

    private void ClearCivilians()
    {
        foreach (var walker in _walkers)
            if (walker.Mood != Mood.Fed) walker.Remove();
    }

    public void SetTrafficDensity(float density) => TrafficDensity = Math.Max(0f, density);
    public void SetParkingDensity(float density) => ParkingDensity = Math.Max(0f, density);
    public void SetPedestrianDensity(float density) => PedestrianDensity = Math.Clamp(density, 0f, 1f);
    public void SetDefaultTrafficHitpoints(int points) => _hitPoints = Math.Max(1, points);

    public void ClearTrafficWithinRadius(Vector3 position, float radius)
    {
        var at = GameSpace.ToGodot(position);
        foreach (var ride in _cars)
            if (ride.Car is { Active: true, Recyclable: true } && Flat(ride.Car.Position - at) <= radius * radius) Withdraw(ride);
    }

    public void ClearCiviliansWithinRadius(Vector3 position, float radius) { }

    private readonly float[] _usage = [1f, 3f, 0f, 0f, 0f, 0f, 0f, 0f];

    public bool AddTrafficModel(int slot, string name)
    {
        if (slot is < 0 or > 7) return false;
        bool known = name.EndsWith("vcl_modcar", StringComparison.OrdinalIgnoreCase) ? slot == 1
            : name.EndsWith("vcl_checkercab", StringComparison.OrdinalIgnoreCase) && slot == 0;
        if (!known) GD.PushWarning($"[Traffic] add_traffic_model({slot}, {name}): only vcl_checkercab (0) and vcl_modcar (1) are built.");
        else if (_usage[slot] <= 0f) _usage[slot] = 1f;
        return known;
    }

    public void RemoveTrafficModel(int slot) => SetTrafficModelUsage(slot, 0f);

    public void SetTrafficModelUsage(int slot, float usage)
    {
        if (slot is < 0 or > 7) return;
        _usage[slot] = Math.Max(0f, usage);
        if (_usage[slot] > 0f) return;
        foreach (var ride in _cars)
            if (ride.Car.Model == slot && ride.Car is { Active: true, Recyclable: true }) Withdraw(ride);
    }

    public void CarRandomBodyAndColor(int car) => CarAt(car)?.View.Restyle(_random);

    public void AddVehicleToTrafficSystem(int car, float unused = 0f)
    {
        var ride = Mine(car);
        ride.Car.Take();
        ride.Car.OpenToDrivers = false;
    }

    public void RemoveVehicleFromTrafficSystem(int car)
    {
        if (CarAt(car) is not { } ride || !ride.Car.Active) return;
        ride.Car.Retire();
    }

    public float AiTrafficGetValue(int car, int id)
    {
        if (CarAt(car)?.Car is not { } c) return 0f;
        return id switch
        {
            0 => c.Health, 1 => c.SpeedScale, 2 => c.State == Drive.PulledUp ? 1f : 0f, 3 => c.State == Drive.Crippled ? 1f : 0f,
            4 => (int)c.Driver, 5 => c.OpenToDrivers ? 1f : 0f, 6 => c.Siren ? 1f : 0f, 7 => c.SwerveFrames, 8 => (int)c.OnArrival,
            9 => c.Recyclable ? 1f : 0f, 10 => c.NoseDamage, 11 => c.TailDamage, _ => 0f
        };
    }

    public void AiTrafficSetValue(int car, int id, float value)
    {
        if (CarAt(car) is not { } ride) return;
        var c = ride.Car;
        bool on = value > 1e-4f;
        switch (id)
        {
            case 0: c.SetHealth((int)value); break;
            case 1: c.SpeedScale = value; break;
            case 2: if (on) c.PullUp(); else c.Resume(); break;
            case 3: if (on) c.Cripple(); else c.Resume(); break;
            case 4: c.SetDriver((Driver)Math.Clamp((int)value, -1, 3)); break;
            case 5: c.OpenToDrivers = on; break;
            case 6: c.Siren = on; break;
            case 7: c.SetSwerve(value); break;
            case 8: c.OnArrival = (Arrival)(int)value; break;
            case 9: c.Recyclable = on; break;
            case 10: c.SetNoseDamage((int)value); break;
            case 11: c.SetTailDamage((int)value); break;
        }
    }

    public void AiTrafficGoto(int car, Vector3 position, float radius, float mode = 0f, float turns = 0f) =>
        Mine(car).Car.Goto(GameSpace.ToGodot(position), radius);

    private bool Place(int car, Vector3 at, Vector3? facing, Vector3 goal, float radius)
    {
        var ride = Mine(car);
        if (_graph?.OnRoad(at, facing) is not { } road) return false;
        if (!ride.Car.Active)
        {
            ride.View.Restyle(_random);
            ride.Car.Spawn(road.Lane, road.Point, road.Segment, false, _hitPoints);
            ride.Car.Take();
        }
        else ride.Car.Drop(road.Lane, road.Point, road.Segment);
        ride.Car.Goto(goal, radius);
        return true;
    }

    public bool AiTrafficSpawnNear(int car, Vector3 position)
    {
        var at = GameSpace.ToGodot(position);
        return Place(car, at, null, at, ArrivalRadius);
    }

    public bool AiTrafficSpawnAwayFrom(int car, Vector3 position, float distance)
    {
        var at = GameSpace.ToGodot(position);
        var right = new Vector3(_look.Z, 0f, -_look.X);
        Vector3? last = null;
        foreach (var way in new[] { -_look, -right, right, _look })
        {
            if (_graph?.OnRoad(at + way * distance) is not { } road) continue;
            last = road.Point;
            float away = MathF.Sqrt(Flat(road.Point - at));
            if (away <= 2f * distance && away >= 0.5f * distance) break;
        }
        return last is { } spot && Place(car, spot, null, at, ArrivalRadius);
    }

    public bool AiTrafficSpawnBehind(int car, int leader)
    {
        if (CarAt(leader) is not { Car.Active: true } ahead) return false;
        var ride = Mine(car);
        if (!ride.Car.Active) ride.View.Restyle(_random);
        return SpawnBehind(ride, ahead);
    }

    public bool AiTrafficComeOnCamera(int car, Vector3 goal, float radius) =>
        Place(car, _eye, _look, GameSpace.ToGodot(goal), radius);

    public bool AiTrafficComeOnCameraFrom(int car, Vector3 from, Vector3 goal, float radius) =>
        Place(car, GameSpace.ToGodot(from), null, GameSpace.ToGodot(goal), radius);

    public void AiTrafficFollowEntity(int car, Node3D target, float radius)
    {
        for (int i = 0; i < _cars.Count; ++i)
            if (_cars[i].View == target)
            {
                Mine(car).Car.Follow(_cars[i].Car, null, radius);
                return;
            }
        Mine(car).Car.Follow(null, () => IsInstanceValid(target) ? GameSpace.ToGodot(target.GlobalPosition) : null, radius);
    }

    public void AiTrafficFollowVehicle(int car, int leader)
    {
        if (CarAt(leader) is { } ahead) Mine(car).Car.Follow(ahead.Car, null, 20f);
    }

    public void SetCarCombatInfo(int car, int zone, int hitPoints, float interval, int shots, float reload, float damage, float dodgeWindow, float unused = 0f)
    {
        if (CarAt(car) is not { } ride || zone is < 0 or > 2) return;
        ride.Combat ??= new CarCombat();
        int total = ride.Combat.Set(zone, hitPoints, interval, shots, reload, damage, dodgeWindow, _random);
        if (total > 0) ride.Car.Repair(total);
    }

    public bool StealCar(Vector3 position, int role = 0)
    {
        if (NewPerson((Cast)Math.Clamp(role, 0, 2)) is not { } person) return false;
        person.Spawn(GameSpace.ToGodot(position), _look);
        person.StealCar();
        return true;
    }

    public bool PutDriverInCar(int car, int role = 0)
    {
        var ride = Mine(car);
        if (!ride.Car.Active || ride.Person != null || NewPerson((Cast)Math.Clamp(role, 0, 2)) is not { } person) return false;
        person.Board(ride);
        return true;
    }

    public void GetOutOfCar(int car)
    {
        foreach (var person in CarAt(car)?.Seats ?? [])
            if (person != null) person.WantsOut = true;
    }

    public void DriverFlees(int car) => CarAt(car)?.Person?.Flee();

    public Godot.Collections.Array<Godot.Collections.Dictionary> Drivers()
    {
        var result = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        foreach (var person in _people)
            if (person.Active)
                result.Add(new()
                {
                    ["state"] = person.State.ToString(), ["role"] = person.Body.Role.ToString(), ["pack"] = person.Body.Pack,
                    ["clip"] = person.State == Step.Fighting ? person.Fight.Move?.State ?? "" : person.Clip, ["seat"] = person.Seat,
                    ["position"] = person.Pose.Origin, ["car"] = person.Ride == null ? -1 : CarIndex(person.Ride),
                    ["stance"] = person.State != Step.Fighting ? "" : person.Fight.Laced ? "Tied" : person.Fight.Stance.ToString(), ["health"] = person.Health,
                    ["webbed"] = person.Fight.Webbed, ["limp"] = person.Fight.Falling != null || person.Fight.Slump != null, ["arrested"] = person.Fight.Arrested, ["mind"] = person.Fight.Mind?.State ?? ""
                });
        return result;
    }

    public bool KnockDown(Vector3 position, Vector3 way, float damage = 5f) => KnockDown(position, way, damage, "Enter_Prop_Physics");

    public bool KnockDown(Vector3 position, Vector3 way, float damage, string reaction)
    {
        var at = GameSpace.ToGodot(position);
        return _people.Where(p => p.Active && !p.InsideCar).MinBy(p => p.Position.DistanceSquaredTo(at)) is { } person &&
            person.Hit(new Blow(damage, Harm.Blast, GameSpace.ToGodot(way), reaction));
    }

    public int AddCivilianInfo(Vector3 position, int kind, float radius, float priority) =>
        _interests.Place(GameSpace.ToGodot(position), (Interest)kind, radius, priority);

    public int AddCivilianInfoEntity(Node3D entity, int kind, float radius, float priority)
    {
        foreach (var (_, owner, known) in _attached.Values) if (owner == entity && known == (Interest)kind) return -1;
        int id = _interests.Place(GameSpace.ToGodot(entity.GlobalPosition), (Interest)kind, radius, priority);
        if (id >= 0)
            _attached[id] = (() => IsInstanceValid(entity) && entity.IsInsideTree() ? GameSpace.ToGodot(entity.GlobalPosition) : null, entity, (Interest)kind);
        return id;
    }

    private void Frightens(CarPerson person)
    {
        if (person.Told) return;
        person.Told = true;
        if (person.Fight.Moves.Number("civilians_fear_me", 0f) == 0f) return;
        Sticks(Traffic.Interest.Danger, 15f, 1f);
        Sticks(Traffic.Interest.Curiosity, 20f, 0.3f);

        void Sticks(Interest kind, float radius, float priority)
        {
            int id = _interests.Place(person.Position, kind, radius, priority);
            int life = person.Lives;
            if (id >= 0) _attached[id] = (() => person.Active && person.Lives == life ? person.Position : null, person, kind);
        }
    }

    public int RemoveCivilianInfo(int id)
    {
        _attached.Remove(id);
        return _interests.Remove(id) ? id : -1;
    }

    public int RemoveCivilianInfoEntity(Node3D entity, int kind)
    {
        foreach (var (id, (_, owner, known)) in _attached)
            if (owner == entity && known == (Interest)kind) return RemoveCivilianInfo(id);
        return -1;
    }

    private void FollowInterests()
    {
        List<int>? gone = null;
        foreach (var (id, (where, _, _)) in _attached)
            if (where() is not { } at || !_interests.Move(id, at)) (gone ??= []).Add(id);
        if (gone != null) foreach (int id in gone) RemoveCivilianInfo(id);
    }

    public Vector3[] GetTrafficSpawnPointNearCamera() => RoadPoint(_eye, true);

    public Vector3[] GetClosestPointOnLaneWithFacing(bool trafficLane, Vector3 position) =>
        RoadPoint(GameSpace.ToGodot(position), trafficLane);

    private Vector3[] RoadPoint(Vector3 at, bool traffic)
    {
        if (_graph == null) return [];
        Lane? lane;
        Vector3 point;
        int segment;
        if (traffic)
        {
            if (_graph.OnRoad(at) is not { } road) return [];
            (lane, point, segment) = road;
        }
        else
        {
            lane = RoadGraph.Closest(_graph.Near(at, 200f, LaneKind.Pedestrian), at);
            if (lane == null) return [];
            point = RoadGraph.Nearest(lane, at, out segment);
        }
        return [GameSpace.ToGodot(point), GameSpace.ToGodot((lane.Node(segment + 1) - lane.Node(segment)).Normalized())];
    }

    private static readonly Dictionary<string, string> Overloads = new() { ["ai_traffic_come_on_camera/4"] = "AiTrafficComeOnCameraFrom" };

    public Variant Command(string name, Godot.Collections.Array arguments)
    {
        name = name.ToLowerInvariant();
        string method = Overloads.GetValueOrDefault($"{name}/{arguments.Count}") ??
            string.Concat(Array.ConvertAll(name.Split('_'), w => w.Length == 0 ? "" : char.ToUpperInvariant(w[0]) + w[1..]));
        if (Known.Contains(name) && HasMethod(method)) return Callv(method, arguments);
        GD.PushWarning($"[Traffic] Unknown command {name}.");
        return default;
    }

    internal static readonly HashSet<string> Known =
    [
        "is_a_car", "set_car_combat_info", "car_random_body_and_color", "ai_traffic_get_value", "ai_traffic_set_value",
        "ai_traffic_goto", "ai_traffic_spawn_near", "ai_traffic_spawn_away_from", "ai_traffic_spawn_behind",
        "ai_traffic_come_on_camera", "ai_traffic_follow_entity", "ai_traffic_follow_vehicle", "add_vehicle_to_traffic_system",
        "remove_vehicle_from_traffic_system", "add_traffic_model", "remove_traffic_model", "set_traffic_model_usage",
        "remove_civilian_info", "clear_traffic_within_radius", "clear_civilians_within_radius", "enable_civilians",
        "set_pedestrian_density", "enable_traffic", "set_traffic_density", "set_parking_density", "set_default_traffic_hitpoints",
        "add_civilian_info", "add_civilian_info_entity", "remove_civilian_info_entity", "get_traffic_spawn_point_near_camera",
        "get_closest_point_on_lane_with_facing"
    ];
    public string[] Commands() => [.. Known];
}
