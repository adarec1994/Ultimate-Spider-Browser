using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const int MostPeople = 8;
    private const float Leaving = 60f;
    private readonly List<CarPerson> _people = [];
    public int ActiveDrivers => _people.Count(p => p.Active);
    internal IEnumerable<CarPerson> Afoot => _people.Where(p => p is { Active: true, InsideCar: false, Hidden: false });
    public bool Chasing => _cars.Exists(r => r.Car is { Active: true, Driver: Driver.Pursuer or Driver.Getaway });
    private readonly List<TrafficCar> _racers = [];
    bool ITrafficWorld.Chasing => _racers.Count > 0;
    private bool Escaping => _racers.Exists(c => c.Driver == Driver.Getaway);
    bool ITrafficWorld.Escaping => Escaping;
    bool ITrafficWorld.Raced(Lane lane) => Raced(lane);

    private bool Raced(Lane lane)
    {
        bool Continues(Lane? from) => from != null && (from == lane || from.End != null && from.End != lane.End &&
            lane.Start?.Crossing == from.End.Crossing && lane.End?.Crossing != from.Start?.Crossing);
        foreach (var car in _racers)
            if (Continues(car.Lane) || Continues(car.NextLane)) return true;
        return false;
    }

    void ITrafficWorld.Announce(string signal, TrafficCar car) => Raise(signal, _cars.Find(r => r.Car == car), car.Position);
    void IPersonWorld.Announce(string signal, CarPerson person)
    {
        Raise(signal, person.Ride, person.Position);
        person.Heard?.Invoke(signal);
    }

    void ITrafficWorld.DriverChanged(TrafficCar car)
    {
        if (car.Driver != Driver.Camera) return;
        foreach (var (other, _) in _cars)
            if (other != car && other.Driver == car.Driver) other.SetDriver(Driver.Ambient);
    }

    private CarPerson? NewPerson(Cast role, string? pack = null)
    {
        if (_people.Find(p => !p.Active && !p.Scripted && p.Body.Role == role && (pack == null || p.Body.Pack == pack)) is { } idle) return idle;
        if (_people.Count(p => !p.Scripted) >= MostPeople)
        {
            if ((_people.Find(p => !p.Active && !p.Scripted) ?? _people.Where(p => !p.Scripted && p.Fight.Finished && !p.InsideCar).MaxBy(p => Flat(p.Position - _eye))) is not { } spare) return null;
            spare.Remove();
            if (Unlearn(spare.Tag)) Parts(spare.Tag);
            spare.Body.Root.QueueFree();
            _people.Remove(spare);
        }
        if (PersonModel.Load(_assets, role, _random, pack) is not { } body) return null;
        body.Root.Name = $"{role}{_people.Count}";
        AddChild(body.Root);
        var person = new CarPerson(this, body) { Tag = body.Tag = ++_tags };
        if (role is Cast.Thug or Cast.Cop) person.Thinks = () => _machines.Find(body.Moves.Machine) is { } graph ? new Mind(person.Fight, this, graph, [], _machines.Find) : null;
        _people.Add(person);
        return person;
    }

    private readonly Dictionary<Brawler, (Lane Lane, bool Back, int Node)> _strolls = [];

    Vector3? IBrawlWorld.Stroll(Brawler who)
    {
        const float Search = 80f;
        if (!_strolls.TryGetValue(who, out var way) || who.Position.DistanceSquaredTo(way.Lane.Node(way.Node)) > Search * Search)
        {
            if (RoadGraph.Closest(_graph!.Near(who.Position, Search, LaneKind.Pedestrian), who.Position) is not { } lane) return null;
            RoadGraph.Nearest(lane, who.Position, out int segment);
            bool back = who.Forward.Dot(lane.Node(segment + 1) - lane.Node(segment)) < 0f;
            way = (lane, back, back ? segment : segment + 1);
        }
        else if (way.Node + (way.Back ? -1 : 1) is var next && next >= 0 && next < way.Lane.Nodes.Length) way.Node = next;
        else
        {
            var arm = way.Back ? way.Lane.Start : way.Lane.End;
            Lane? onward = null;
            for (int i = 0; arm != null && onward == null && i < 3; ++i)
                if (RoadGraph.ChooseTurn(arm, way.Lane, _random) is var turn and not 0 && RoadGraph.Next(arm, way.Lane, turn, who.Position) is { } found && found != way.Lane) onward = found;
            if (onward == null) way = (way.Lane, !way.Back, way.Back ? 1 : way.Lane.Nodes.Length - 2);
            else
            {
                bool back = who.Position.DistanceSquaredTo(onward.Last) < who.Position.DistanceSquaredTo(onward.First);
                way = (onward, back, back ? onward.Nodes.Length - 1 : 0);
            }
        }
        _strolls[who] = way;
        return way.Lane.Node(way.Node);
    }

    private readonly Dictionary<GameEntry, (CancellationTokenSource Stop, Task<PersonModel.Preparation> Work)> _arrivals = [];
    private readonly List<(CancellationTokenSource Stop, Task Work)> _departures = [];

    internal void PreparePeople(GameEntry pack)
    {
        FinishDepartures(false);
        if (_arrivals.ContainsKey(pack) || !pack.Name.StartsWith("CITY_", StringComparison.OrdinalIgnoreCase)) return;
        bool animated = pack.Children.Any(e => e.Type == 56) && pack.Children.Any(e => e.Type == 3);
        const int small = 1 << 20;
        if (!animated && (pack.Size > small || !pack.Children.Any(e => e.Type == 21))) return;
        var assets = _assets;
        var reader = animated ? assets.NewAnimationReader() : null;
        var stop = new CancellationTokenSource();
        var token = stop.Token;
        _arrivals[pack] = (stop, Task.Run(() => reader != null
            ? PersonModel.Prepare(assets, pack, reader, token)
            : new PersonModel.Preparation(token.IsCancellationRequested ? null : pack.Prefetch(small), [])));
    }

    internal bool WaitingForPeople(GameEntry pack)
    {
        if (!_arrivals.TryGetValue(pack, out var job)) return false;
        if (!job.Work.IsCompleted) return true;
        if (job.Work.IsCompletedSuccessfully) return job.Work.Result.Loading();
        if (job.Work.Exception is { } error)
        {
            GD.PushWarning($"[Traffic] {pack.Name}: {error.GetBaseException().Message}");
            ReleasePeople(pack);
        }
        return false;
    }

    internal void ReleasePeople(GameEntry pack)
    {
        if (!_arrivals.Remove(pack, out var job)) return;
        job.Stop.Cancel();
        _departures.Add(job);
        FinishDepartures(false);
    }

    private void FinishDepartures(bool wait)
    {
        for (int i = _departures.Count - 1; i >= 0; --i)
        {
            var (stop, work) = _departures[i];
            if (!wait && !work.IsCompleted) continue;
            work.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
            stop.Dispose();
            _departures.RemoveAt(i);
        }
    }

    public override void _ExitTree()
    {
        foreach (var job in _arrivals.Values)
        {
            job.Stop.Cancel();
            _departures.Add(job);
        }
        _arrivals.Clear();
        FinishDepartures(true);
    }

    internal CarPerson? Invite(GameEntry pack, string owner)
    {
        var prepared = _arrivals.TryGetValue(pack, out var job) && job.Work.IsCompletedSuccessfully
            ? job.Work.Result.People.GetValueOrDefault(GameAssets.Hash(owner)) : null;
        if (PersonModel.Of(_assets, pack, owner, _random, prepared: prepared) is not { } body) return null;
        body.Root.Name = $"{owner}{_people.Count}";
        AddChild(body.Root);
        var person = new CarPerson(this, body) { Scripted = true, Tag = body.Tag = ++_tags };
        _people.Add(person);
        return person;
    }

    internal void Dismiss(CarPerson person)
    {
        if (Unlearn(person.Tag)) Parts(person.Tag);
        person.Remove();
        _people.Remove(person);
        _strolls.Remove(person.Fight);
        person.Body.Root.QueueFree();
    }

    Ride? IPersonWorld.NearestCar(Vector3 position)
    {
        Ride? best = null;
        float nearest = 60f * 60f;
        foreach (var ride in _cars)
        {
            var car = ride.Car;
            if (!car.Active || ride.Claimed || !car.OpenToDrivers || car.Disabled || car.Model != 1 || car.State is Drive.TurningOut or Drive.TurningIn) continue;
            float distance = Flat(car.Position - position);
            if (distance >= nearest) continue;
            (nearest, best) = (distance, ride);
        }
        return best;
    }

    Vector3 IPersonWorld.Refuge(Vector3 from)
    {
        for (int i = 0; i < 24; ++i)
        {
            float angle = _random.NextSingle() * Mathf.Tau, distance = 250f + 250f * _random.NextSingle();
            var point = from + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * distance;
            foreach (var lane in _graph!.Near(point, 80f, LaneKind.Traffic)) return lane.First;
        }
        return from + new Vector3(0f, 0f, 300f);
    }

    private void AdvancePeople(float dt)
    {
        if (_departures.Count != 0) FinishDepartures(false);
        AdvanceTurns(dt);
        for (int i = 0; i < _people.Count; ++i)
        {
            var person = _people[i];
            if (person.Active)
            {
                Frightens(person);
                if (person.Through.Count > 0) _ray.Exclude = person.Through;
                Aims(person);
                person.Advance(dt * person.Pace);
                _aside = 0;
                if (person.Through.Count > 0) _ray.Exclude = [];
                Dine(person, dt * person.Pace);
                if (person.Scripted)
                {
                    person.Body.Show(person);
                    if (person.Body.Hum is { } hum) hum.Advance(person.Fight.Speed.Length(), person.Fight.Mind?.Hums != false && !person.Hidden && !person.Fight.Asleep, _gain, dt);
                    continue;
                }
                if (!person.InsideCar && person.State != Step.Searching && Apart(person.Position) > 120f * 120f * Reach * Reach) person.Remove();
                else if ((person.Dismissed || person.State == Step.Fighting && person.Fight.Finished) && _hero is { } hero && Nearness(person.Position, hero) >= Leaving * Leaving) person.Remove();
            }
            person.Body.Show(person);
        }
        foreach (var ride in _cars)
            if (ride.Car is { Parked: true, Scripted: true } && ride.Person?.InsideCar == true) PullOut(ride);
    }

    private void PullOut(Ride ride)
    {
        if (_graph!.OnRoad(ride.Car.Position, ride.Car.Forward) is not { } road) return;
        Vacate(ride);
        ride.Car.Drop(road.Lane, road.Point, road.Segment, false);
    }

    private bool StrikePeople(Vector3 from, Vector3 to, float radius, float damage)
    {
        bool struck = false;
        foreach (var person in _people)
        {
            if (!person.Active || person.InsideCar || person.State == Step.Down || person.Hidden || person.Fight.Stance == Stance.Eaten) continue;
            var spot = person.Nearest(0.5f * (from + to));
            var nearest = Geometry3D.GetClosestPointToSegment(spot, from, to);
            if (nearest.DistanceSquaredTo(spot) >= (radius + Girth) * (radius + Girth)) continue;
            if (!_beaten.Add(person)) continue;
            var blow = _heroAttack is { } attack
                ? new Blow(attack.Damage, Harm.Directed, person.Position - from, attack.Reaction, attack.Dodge, attack.Radius, true, attack)
                : new Blow(damage, Harm.Directed, person.Position - from, "Wounded_Upper", ByHero: true);
            if (_heroAttack is { Flings: > 0f and var force }) blow = blow with { Push = Level(person.Position - from).Normalized() * force + Vector3.Up * (0.45f * force) };
            if (!person.Hit(blow with { Binds = 0.1f }, _heroAttack?.Name ?? "")) continue;
            Swept.Add((((IMark)person).Surface, GameSpace.ToGodot(nearest)));
            struck = true;
        }
        return struck;
    }

    private Ride? Spare(Vector3 near) =>
        _cars.Find(r => !r.Car.Active && !r.Claimed && r.Car.Model == 1)
            ?? _cars.Where(r => r.Car is { Active: true, Recyclable: true, Model: 1 } && !r.Claimed && !InView(r.Car.Position))
                .OrderByDescending(r => Flat(r.Car.Position - near)).FirstOrDefault();

    private Ride? Requisition(Vector3 near, bool visible)
    {
        var ride = Spare(near);
        if (ride == null || _graph == null) return null;
        Withdraw(ride);
        var spots = new List<(Lane Lane, Vector3 Point, int Segment, float Score)>();
        foreach (var lane in _graph.Near(near, 110f, LaneKind.Traffic))
            for (int i = 0; i + 1 < lane.Nodes.Length; ++i)
            {
                Vector3 a = lane.Nodes[i], b = lane.Nodes[i + 1];
                float length = a.DistanceTo(b);
                for (float along = 5f; along < length - 15f; along += 10f)
                {
                    var point = a.Lerp(b, along / length);
                    float distance = MathF.Sqrt(Flat(point - near));
                    if (distance is < 25f or > 110f || Occupied(point)) continue;
                    spots.Add((lane, point, i, (InView(point) == visible ? distance : distance + 200f) + 80f * lane.Cars.Count));
                }
            }
        if (spots.Count == 0) return null;
        var spot = spots.MinBy(s => s.Score);
        ride.View.Restyle(_random);
        ride.Car.Spawn(spot.Lane, spot.Point, spot.Segment, false, _hitPoints);
        ride.Car.Take();
        return ride;
    }

    private bool SpawnBehind(Ride ride, Ride leader)
    {
        if (leader.Car.Lane is not { } lane || _graph == null) return false;
        var point = RoadGraph.Nearest(lane, leader.Car.Position - leader.Car.Forward * 15f, out int segment);
        if (Flat(point - leader.Car.Position) < 49f)
        {
            if (lane.Start?.Crossing.Roads.Where(r => r != null && r != lane.Start).SelectMany(r => r!.In)
                    .Where(l => l.Kind == LaneKind.Traffic).MinBy(l => Flat(l.Last - lane.First)) is not { } feeder) return false;
            (lane, segment) = (feeder, feeder.Nodes.Length - 2);
            point = feeder.Last - (feeder.Last - feeder.Node(segment)).Normalized() * 5f;
        }
        foreach (var (other, _) in _cars.ToArray())
            if (other is { Active: true, Recyclable: true } && Flat(other.Position - point) < 144f) ((ITrafficWorld)this).Discard(other);
        ride.Car.Drop(lane, point, segment);
        return true;
    }

    private bool DropAt(Ride ride, Vector3 at)
    {
        if (_graph?.OnRoad(at) is not { } road) return false;
        ride.Car.Drop(road.Lane, road.Point, road.Segment);
        return true;
    }
}
