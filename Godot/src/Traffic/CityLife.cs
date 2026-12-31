using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace SpiderBrowser.Traffic;

public partial class CityLife : Node3D, ITrafficWorld, IWalkerWorld, IPersonWorld
{
    private const int CarPool = 60, WalkerPool = 20, VisibleCars = 30, Original = 30;
    private const float LaneStep = 20f;
    private readonly Random _random = new();
    private readonly TrafficSignals _signals = new();
    private readonly PointsOfInterest _interests = new();
    private readonly List<Threat> _threats = [];
    private readonly List<Ride> _cars = [];
    private readonly HashSet<Vector3> _taken = [];
    private readonly List<Walker> _walkers = [];
    private readonly List<WalkerModel> _bodies = [];
    private readonly Wardrobe.Palette _clothes = new();
    private readonly PhysicsRayQueryParameters3D _ray = new() { CollisionMask = BoxWorld.Solid };
    private readonly RayCast3D _probe = new() { Enabled = false, ExcludeParent = false, TopLevel = true, CollisionMask = BoxWorld.Solid };
    private RoadGraph? _graph;
    private WalkingMaps? _maps;
    private CityWorld _city = null!;
    private GameAssets _assets = null!;
    private Combat.MindGraphs _machines = null!;
    private SignalLamps? _lamps;
    private PcmReader? _tokenModel;
    private VoiceLines? _voices;
    private Lane[] _near = [], _sidewalks = [];
    private readonly HashSet<Lane> _footpaths = [];
    private Vector3 _scanned = new(float.MaxValue, 0, 0), _eye, _look = new(0, 0, 1);
    private float _minimum = 10f;
    private int _turn;

    public float Reach => MathF.Sqrt(_city.DetailScale);
    private float Crowd => MathF.Min(Reach, 2f) * 0.5f;
    private float Maximum => 90f * Reach;

    Random ITrafficWorld.Random => _random;
    Random IWalkerWorld.Random => _random;
    TrafficSignals ITrafficWorld.Signals => _signals;
    TrafficSignals IWalkerWorld.Signals => _signals;
    Vector3 ITrafficWorld.Eye => _eye;
    Vector3? ITrafficWorld.Hero => _hero;
    int ITrafficWorld.LaneChanges { get; set; }
    PointsOfInterest IWalkerWorld.Interests => _interests;
    IReadOnlyList<Threat> IWalkerWorld.Threats => _threats;
    IReadOnlyList<Walker> IWalkerWorld.Walkers => _walkers;

    public int LaneCount => _graph?.Lanes.Count ?? 0;
    public int CrossingCount => _graph?.Crossings.Length ?? 0;
    public string[] SignalColors() => [_signals.For(0).ToString(), _signals.For(1).ToString()];
    public int SignalPoles => _lamps?.Count ?? 0;
    public Vector3 SignalPosition(int pole) => _lamps!.Overhead(pole).Position;
    public string SignalColor(int pole) => _signals.For(_lamps!.Overhead(pole).Axis).ToString();
    public int ParkedCars => _cars.Count(c => c.Car.Parked);
    public int ActiveCars => _cars.Count(c => c.Car.Active);
    public int ActiveWalkers => _walkers.Count(w => w.Active);
    internal IEnumerable<Walker> Strolling => _walkers.Where(w => w.Active);

    public Godot.Collections.Array<Godot.Collections.Dictionary> Snapshot()
    {
        var result = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        for (int i = 0; i < _cars.Count; ++i)
            if (_cars[i].Car is { Active: true } car)
                result.Add(new()
                {
                    ["id"] = i, ["kind"] = "car", ["state"] = car.State.ToString(), ["speed"] = car.Speed, ["turn"] = car.Turn,
                    ["position"] = GameSpace.ToGodot(car.Position), ["forward"] = GameSpace.ToGodot(car.Forward),
                    ["driver"] = car.Driver.ToString(), ["health"] = car.Health - car.Hurt, ["model"] = car.Model,
                    ["damage"] = new Vector2I(car.NoseDamage, car.TailDamage), ["sounds"] = _cars[i].View.Sounds?.Playing ?? "",
                    ["occupied"] = _cars[i].Occupied, ["burning"] = _cars[i].View.Fire != null, ["lane"] = car.Lane?.Id ?? -1, ["target"] = GameSpace.ToGodot(car.Target),
                    ["light"] = car.Lane?.End is { } arm ? _signals.For(arm.Slot).ToString() : ""
                });
        foreach (var walker in _walkers)
            if (walker.Active)
                result.Add(new()
                {
                    ["id"] = walker.Index, ["kind"] = "walker", ["state"] = walker.Mood.ToString(), ["speed"] = walker.Speed,
                    ["position"] = GameSpace.ToGodot(walker.Position), ["forward"] = GameSpace.ToGodot(walker.Forward),
                    ["lane"] = walker.Lane?.Id ?? -1, ["clip"] = walker.Clip, ["health"] = walker.Health
                });
        return result;
    }

    private static int _prepared;

    private static void PrepareActors()
    {
        if (!RuntimeFeature.IsDynamicCodeCompiled || Interlocked.Exchange(ref _prepared, 1) != 0) return;
        const BindingFlags scope = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        Type[] types = [typeof(PersonModel), typeof(CarPerson), typeof(Combat.Arm), typeof(Combat.Brawler), typeof(Combat.MindGraph),
            typeof(Combat.MindGraphs), typeof(Combat.Mind), typeof(Story.StoryPerson), typeof(Story.Story), typeof(CityLife),
            typeof(CarView), typeof(Walker), typeof(TrafficCar), typeof(Player.SpiderMan), typeof(Physics.PoseFade),
            typeof(Physics.PoseAim), typeof(Combat.Hanging), typeof(Combat.MindState), typeof(Combat.MoveSet),
            typeof(Combat.Health), typeof(Story.StoryEntity), typeof(Story.StoryTracker), typeof(Wardrobe), typeof(PointsOfInterest),
            typeof(FlightSounds), typeof(Combat.Move), typeof(Combat.Teams), typeof(Combat.Coop), typeof(Combat.Regard),
            typeof(Combat.Course), typeof(Combat.Detour), typeof(Combat.AimedClip), typeof(Physics.Fall), typeof(Story.ScriptModule)];
        static void Prepare(Type type)
        {
            foreach (var member in type.GetMembers(scope))
                if (member is MethodBase { IsAbstract: false, ContainsGenericParameters: false } method &&
                    (!method.Name.StartsWith('<') || type.IsNested))
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
        foreach (var type in types) Prepare(type);
        foreach (var owner in new[] { typeof(PersonModel), typeof(Combat.Mind), typeof(Wardrobe) })
            foreach (var type in owner.GetNestedTypes(BindingFlags.NonPublic)) Prepare(type);
    }

    internal sealed record Streets(RoadGraph Graph, WalkingMaps Maps, List<WebPoles.Arm> Arms, List<(Vector3 Position, Vector3 Forward)> Parking);

    internal static CityPreparation.Pending<Streets>? PrepareStreets(GameAssets assets, WorldIndex world, byte[][] scenes, Func<string, int> look)
    {
        if (!world.Shared.TryGetValue(CarModel.Modular, out var modular) &&
            !world.Shared.TryGetValue(CarModel.Taxi, out modular)) return null;
        var source = assets.Resources.FirstOrDefault(e => e.Type == RoadGraph.ResourceType && e.Source == modular.Entry.Source);
        if (source == null) return null;
        return new(() =>
        {
            var streets = new Streets(new RoadGraph(source.ReadBytes(8 << 20)), new WalkingMaps(assets, look), WebPoles.Read(scenes), FindParking(scenes));
            try { PrepareActors(); }
            catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException)
            {
                GD.PushWarning($"[Traffic] Could not precompile actors: {e.Message}");
            }
            return streets;
        });
    }

    internal static CityLife? Create(CityWorld city, GameAssets assets, WorldIndex world, CityPreparation.Pending<Streets> streets, SignalLamps lamps, bool cars, bool people)
    {
        var life = new CityLife { Name = "CityLife", _city = city, _assets = assets, _machines = new Combat.MindGraphs(assets), _lamps = lamps, _tokenModel = world.Shared.GetValueOrDefault("TOKENS") };
        try
        {
            life._tokenModel?.Preserve();
            life.AddChild(life._probe);
            (life._graph, life._maps, life._arms, life._parking) = streets.Complete();
            life._voices = VoiceLines.Load(assets, life._random);
            if (cars) life.BuildCars(assets, world);
            if (people) life.BuildWalkers(assets, world);
            return life;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or OverflowException)
        {
            GD.PushWarning($"[Traffic] {e.Message}");
            life.Free();
            return null;
        }
    }

    private void BuildCars(GameAssets assets, WorldIndex world)
    {
        int detail = (int)_city.Detail;
        var sources = new[] { world.Shared.GetValueOrDefault(CarModel.Taxi), world.Shared.GetValueOrDefault(CarModel.Modular) };
        var models = sources.Select(pcm => CarModel.Load(assets, pcm, detail)).ToArray();
        if (models.All(m => m == null)) return;
        foreach (var model in models) model?.PrepareStyles();
        _wreckage = CarModel.Wreckage(assets, world.Shared.GetValueOrDefault("CHECKERCAB_PHYS"), detail);
        var banks = sources.Select(pcm =>
        {
            var bank = new SoundBank(assets, "CITY_ARENA", "STREAMS_SFX");
            if (pcm != null) bank.Read(assets.Find(pcm.Entry, 4, pcm.Entry.Hash)?.ReadBytes(1 << 20));
            return bank;
        }).ToArray();
        for (int i = 0; i < sources.Length; ++i)
            if (sources[i] is { Indoors: false } source && models[i] is { } prepared)
                _fleet[source.Entry] = (prepared, banks[i]);
        for (int i = 0; i < CarPool; ++i)
        {
            int kind = 4f * (i % Original) / Original < 1f ? 0 : 1;
            var model = models[kind] ?? models[1 - kind]!;
            var car = new TrafficCar(this, kind)
            {
                WheelBase = model.WheelBase, Radius = model.Bounds.Size.Z * 0.5f
            };
            var view = new CarView(model) { Name = $"Vehicle{i}" };
            view.Fit(new CarSounds(banks[kind], _voices, _random));
            AddChild(view);
            _cars.Add(new Ride(car, view) { Tag = i });
        }
    }

    private void BuildWalkers(GameAssets assets, WorldIndex world)
    {
        _feeding = new SoundBank(assets, "CITY_ARENA", "STREAMS_SFX");
        for (int i = 0; i < WalkerPool; ++i)
        {
            bool female = _random.Next(2) == 0;
            if (!world.Shared.TryGetValue(female ? "PED_FEM" : "PED_MALE", out var pcm)) return;
            _pedestrians[female ? 1 : 0] = pcm.Entry;
            if (i == 0) _feeding.Read(assets.Find(pcm.Entry, 4, pcm.Entry.Hash)?.ReadBytes(1 << 20));
            var body = new WalkerModel(assets, pcm.Entry, female, _clothes);
            body.Root.Name = $"Ped{i}";
            body.Root.Visible = false;
            AddChild(body.Root);
            _bodies.Add(body);
            _walkers.Add(new Walker(this, i, female));
        }
    }

    List<Lane>? ITrafficWorld.Route(Lane from, Vector3 goal) =>
        _graph!.OnRoad(goal) is { } road ? _graph.Route(from, road.Lane) : null;

    bool ITrafficWorld.DangerAt(TrafficCar car) =>
        _interests.DangerAt(car.Position, (Points: _attached, Car: car), static (source, id) =>
            source.Points.TryGetValue(id, out var point) && point.Owner is CarPerson { Ride: { } ride } && ride.Car == source.Car);

    float? ITrafficWorld.Ground(Vector3 position) => Ground(position);

    internal float? Footing(Vector3 position) => Ground(position);

    private float? Ground(Vector3 position) => Under(position, 3f);

    private float? Floor(Vector3 position, float reach = 10f) => Under(position, 0.1f, reach) ?? Under(position, 3f, reach);

    private bool ProbeSolid(Vector3 start, Vector3 step)
    {
        _probe.Position = start;
        _probe.TargetPosition = step;
        _probe.ForceRaycastUpdate();
        return _probe.IsColliding();
    }

    private float? Under(Vector3 position, float above, float reach = 10f)
    {
        if (!_city.BuildCollision) return null;
        var start = GameSpace.ToGodot(position) + Vector3.Up * above;
        return ProbeSolid(start, Vector3.Down * (reach + above)) ? _probe.GetCollisionPoint().Y : null;
    }

    bool IWalkerWorld.Obstructed(Vector3 from, Vector3 to) => Obstructed(from, to);
    (Vector3 Point, Vector3 Normal)? IWalkerWorld.Meets(Vector3 from, Vector3 to) => ((Combat.IBrawlWorld)this).Meets(from, to);

    private bool Obstructed(Vector3 from, Vector3 to)
    {
        if (!_city.BuildCollision) return false;
        var start = GameSpace.ToGodot(from);
        var end = GameSpace.ToGodot(to);
        var step = end - start;
        if (step != Vector3.Zero && start + step == end) return ProbeSolid(start, step);
        _ray.From = start;
        _ray.To = end;
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        return hit.Count != 0;
    }

    IEnumerable<Lane> IWalkerWorld.LanesNear(Vector3 position, float radius) =>
        _graph!.Near(position, radius, LaneKind.Pedestrian);

    float IWalkerWorld.ClipLength(Walker walker, string clip) => _bodies[walker.Index].Length(clip);

    public override void _PhysicsProcess(double delta)
    {
        if (_graph == null || !_city.Loaded || GetViewport().GetCamera3D() is not { } camera) return;
        float dt = Math.Min((float)delta, 0.1f);
        _eye = GameSpace.ToGodot(camera.GlobalPosition);
        var look = -camera.GlobalBasis.Z;
        if (new Vector2(look.X, look.Z).LengthSquared() > 1e-4f)
            _look = GameSpace.ToGodot(new Vector3(look.X, 0f, look.Z).Normalized());
        var hero = _city.ActiveHero;
        _ours = hero == null ? null : GameSpace.ToGodot(hero.GlobalPosition + Vector3.Up);
        MeetSides();

        _gain = _city.EffectsGain;
        Story.Speaker.Follow(hero?.Velocity ?? Vector3.Zero);
        if (Mirrored)
        {
            MirrorOn(dt);
            return;
        }
        KeepLoans(dt);
        _signals.Advance(dt);
        _lamps?.Show(_signals);
        _voices?.Advance(dt);
        _chatting -= dt;
        _interests.Advance(dt);
        Dread(hero);
        CalmDown(dt);
        FollowInterests();
        if (_eye.DistanceSquaredTo(_scanned) > LaneStep * LaneStep)
        {
            _scanned = _eye;
            _near = [.. _graph.Near(_eye, Maximum, LaneKind.Traffic)];
        }
        ((ITrafficWorld)this).LaneChanges = 0;
        AdvanceCars(dt, _trafficOn && _carless.Count == 0 && Beside(SpawnCar));
        AdvancePeople(dt);
        AdvanceChase(dt);
        AdvanceBrawl();
        AdvanceCombat(dt, hero);
        AdvanceFlights(dt);
        AdvanceShots(dt);
        AdvanceGuns(dt);
        AdvanceWrecks(dt);
        AdvanceFires(dt);

        _threats.Clear();
        if (hero != null) _threats.Add(new(_hero!.Value, GameSpace.ToGodot(hero.Velocity)));
        foreach (var (car, _) in _cars)
            if (car.Active && car.Speed > 0.5f) _threats.Add(new(car.Position, car.Forward * car.Speed));
        foreach (var flank in _flanks) _threats.Add(new(flank.Place, GameSpace.ToGodot(flank.Body.Velocity)));
        if (_peopleOn && _peopleless.Count == 0) Beside(SpawnWalkers);
        AdvanceWalkers(dt);
        Greet(dt, hero);
    }

    private static float Flat(Vector3 v) => v.X * v.X + v.Z * v.Z;

    private bool InView(Vector3 point)
    {
        var to = new Vector3(point.X - _eye.X, 0f, point.Z - _eye.Z);
        return to.Dot(_look) >= 0.8660254f * to.Length();
    }

    private void AdvanceCars(float dt, bool refilled)
    {
        int visible = 0;
        _racers.Clear();
        foreach (var (car, _) in _cars)
        {
            if (car.Active && !car.Parked && (car.Visible = InView(car.Position))) visible++;
            if (car.Active && car.Driver is Driver.Pursuer or Driver.Getaway) _racers.Add(car);
        }
        foreach (var ride in _cars)
        {
            var (car, view) = ride;
            if (!car.Active) continue;
            float distance = Flat(car.Position - _eye), apart = Apart(car.Position);
            if (!car.Recyclable) { }
            else if (car.Parked)
            {
                if (apart > ParkRange * ParkRange * 1.1025f) Withdraw(ride);
            }
            else if (apart > Maximum * Maximum * 1.21f) Withdraw(ride);
            else if (refilled && !car.Visible && visible < 16 * Crowd && car.Chaser == null && apart > _minimum * _minimum && !Watches(car.Position) && car.State != Drive.Spawned)
            {
                Withdraw(ride);
                refilled = false;
            }
            if (car.Active && !car.Parked) car.Advance(dt);
            view.Show(car, dt, _city.IsNight, !_city.Rests(view));
            if (ride.Loose is { } pose && car.Active) view.GlobalTransform = pose;
            if (car.Active) view.Sounds?.Advance(car, MathF.Sqrt(distance), _gain, dt);
        }
    }

    private bool SpawnCar()
    {
        int visible = 0;
        foreach (var (car, _) in _cars) if (car.Active && !car.Parked && car.Visible) visible++;
        if (visible >= VisibleCars * Crowd * TrafficDensity || ActiveCars >= CarPool * Crowd * TrafficDensity || Crowds(_cars.Count(c => c.Car.Active && Flat(c.Car.Position - _eye) < Maximum * Maximum * 1.21f), CarPool)) return false;
        bool first = true, checkedParking = false;
        foreach (var ride in _cars)
        {
            var (car, view) = ride;
            if (car.Active || ride.Claimed || _usage[car.Model] <= 0f) continue;
            if (car.Model == 1 && !checkedParking)
            {
                if (Park(ride)) return first;
                checkedParking = true;
            }
            if (_near.Length == 0 || ParkingDensity >= 1f) continue;
            if (FindSpawn() is { } place)
            {
                if (_minimum < 40f * Reach) _minimum += 1f;
                view.Restyle(_random);
                car.Spawn(place.Lane, place.Position, place.Segment, place.InFront, _hitPoints);
                return first;
            }
            first = false;
        }
        return false;
    }

    private (Lane Lane, Vector3 Position, int Segment, bool InFront)? FindSpawn()
    {
        if (_near.Length == 0) return null;
        int offset = _random.Next(_near.Length);
        for (int n = 0, tries = 0; n < _near.Length; ++n)
        {
            var lane = _near[(offset + n) % _near.Length];
            if (lane.Cars.Count > 5 || lane.Blocked(true) || Escaping && Raced(lane)) continue;
            bool toward = (lane.Last - lane.First).Normalized().Dot((_eye - lane.First).Normalized()) > 0.7071f;
            int segments = lane.Nodes.Length - 1, first = _random.Next(segments);
            for (int k = 0; k < segments; ++k)
            {
                if (++tries > 12) return null;
                int i = (first + k) % segments;
                if (Place(lane, i, !toward) is not { } point) continue;
                if (_interests.DangerAt(point) || Occupied(point)) continue;
                return (lane, point, i, !toward && lane.Cars.Count > 0);
            }
        }
        return null;
    }

    private bool Occupied(Vector3 point)
    {
        foreach (var (car, _) in _cars)
            if (car.Active && Flat(car.Position - point) < 100f) return true;
        return false;
    }

    private Vector3? Place(Lane lane, int segment, bool inFront)
    {
        Vector3 a = lane.Nodes[segment], b = lane.Nodes[segment + 1], along = b - a;
        float length = along.Length(), minimum = _minimum * _minimum, maximum = Maximum * Maximum;
        if (length < 1f) return null;
        along /= length;
        if (lane.Cars.Count > 0)
        {
            float spacing = _cars.Exists(r => r.Car is { Active: true, Driver: Driver.Getaway }) ? 2f : 1f;
            var other = (inFront ? lane.Cars[0] : lane.Cars[^1]).Position;
            float at = (other - a).Dot(along);
            if (at < 0f || at > length) return null;
            float gap = (1.5f + 0.5f * _random.NextSingle()) * spacing * 10f;
            at += inFront ? gap : -gap;
            if (at < 0f || at > length || (inFront ? length - at : at) < 10f) return null;
            var spot = a + along * at;
            float away = Flat(spot - _eye);
            return away >= minimum && away <= maximum ? spot : null;
        }
        bool near = Flat(a - _eye) <= maximum, far = Flat(b - _eye) <= maximum;
        if (near && far)
        {
            var spot = b - along * Math.Min(5f, length * 0.5f);
            return InView(spot) && Flat(spot - _eye) >= minimum ? spot : null;
        }
        var from = new Vector2(a.X - _eye.X, a.Z - _eye.Z);
        var way = new Vector2(along.X, along.Z);
        float half = from.Dot(way), root = half * half - from.LengthSquared() + maximum;
        if (root < 0f) return null;
        root = MathF.Sqrt(root);
        float t = -half - root;
        if (t > 10f && t < length - 10f) return a + along * t;
        t = -half + root;
        return t > 10f && t < length - 10f ? a + along * t : null;
    }

    private void SpawnWalkers()
    {
        int limit = 0, close = 0;
        foreach (var walker in _walkers)
            if (!walker.Active) ++limit;
            else if (Flat(walker.Position - _eye) < 3025f * Reach * Reach) ++close;
        limit -= WalkerPool - (int)MathF.Round(WalkerPool * Crowd * PedestrianDensity);
        if (limit <= 0 || Crowds(close, WalkerPool)) return;
        float near = 25f, far = 50f * Reach, sight = 35f * Reach;
        int budget = 2;
        var found = _graph!.Near(_eye, far, LaneKind.Pedestrian, _footpaths);
        if (_sidewalks.Length < found.Count) _sidewalks = new Lane[Math.Max(found.Count, _sidewalks.Length * 2)];
        found.CopyTo(_sidewalks);
        var lanes = _sidewalks.AsSpan(0, found.Count);
        _random.Shuffle(lanes);
        foreach (var lane in lanes)
        {
            for (int i = 0; i + 1 < lane.Nodes.Length; ++i)
            {
                Vector3 a = lane.Nodes[i], b = lane.Nodes[i + 1];
                var point = a.Lerp(b, _random.NextSingle());
                var to = point - _eye;
                float distance = Flat(to), facing = new Vector3(to.X, 0f, to.Z).Normalized().Dot(_look);
                if (distance < near * near || distance > far * far || facing < 0.5f) continue;
                if (distance < sight * sight && facing > 0.65f) continue;
                if (_interests.DangerAt(point) || Crowded(point)) continue;
                bool pair = limit > 1 && budget > 1 && _random.Next(100) < 10;
                float side = (0.3f + 0.25f * (2f * _random.NextSingle() - 1f)) * (_random.Next(2) == 0 ? 1f : -1f);
                bool reverse = _random.Next(2) == 0;
                for (int n = 0; n < (pair ? 2 : 1); ++n)
                {
                    var walker = _walkers.Find(w => !w.Active)!;
                    float shift = pair ? n - 0.5f : side;
                    var along = (b - a).Normalized();
                    var spot = point + new Vector3(along.Z, 0f, -along.X) * shift;
                    walker.Spawn(lane, spot, i, reverse, shift);
                    Stand(walker, true);
                    limit--;
                    if (--budget == 0 || limit == 0) return;
                }
            }
        }
    }

    private bool Crowded(Vector3 point)
    {
        foreach (var walker in _walkers)
            if (walker.Active && Flat(walker.Position - point) < 16f) return true;
        return false;
    }

    private void Stand(Walker walker, bool snap)
    {
        var floor = Floor(walker.Position);
        walker.Unheld = floor == null && _city.BuildCollision;
        if (floor is not { } ground) return;
        float height = ground + (walker.Female ? 0.95f : 1.08f);
        var position = walker.Position;
        if (!snap && height - position.Y > 2f) return;
        position.Y = snap ? height : Mathf.Lerp(position.Y, height, 0.25f);
        walker.Position = position;
    }

    private void AdvanceWalkers(float dt)
    {
        _turn = (_turn + 1) % 3;
        foreach (var walker in _walkers)
        {
            if (walker.Active)
            {
                var to = walker.Position - _eye;
                float distance = Flat(to), limit = 55f * Reach, apart = Apart(walker.Position);
                if (walker.Mood == Mood.Fed)
                {
                    if (walker.Fly(dt)) HitGround(walker.Position);
                }
                else if (apart > limit * limit || (distance > 400f && to.Dot(_look) < 0f && !Nears(walker.Position))) walker.Remove();
                else
                {
                    walker.Advance(dt);
                    if (walker.Index % 3 == _turn && walker.Mood != Mood.Fed && !walker.Limp) Stand(walker, false);
                }
            }
            _bodies[walker.Index].Rests = _city.Rests(_bodies[walker.Index].Root);
            _bodies[walker.Index].Show(walker, dt);
            Speak(walker);
        }
    }

    internal void Interest(Vector3 position, Interest kind, float radius, float priority, float time) =>
        _interests.Add(GameSpace.ToGodot(position), kind, radius, priority, time);

    public void ReportDanger(Vector3 position) => Interest(position, Traffic.Interest.Danger, 30f, 1f, 6f);
    public void ReportSpectacle(Vector3 position) => Interest(position, Traffic.Interest.Spectacle, 25f, 0.5f, 6f);

    internal List<(string Surface, Vector3 At)> Swept { get; } = [];

    internal void Flash(Impacts? impacts, uint when, Vector3 at, int tag = 0)
    {
        if (impacts != null) Tell(News.Flash, to =>
        {
            to.Write((ushort)tag);
            to.Write(when);
            to.Point(at);
        });
        if (impacts != null && _city.ActiveHero is { } hero && impacts == hero.Impacts) hero.Shows(when, at);
        foreach (var flash in impacts?.Effects(_assets, when) ?? [])
        {
            AddChild(flash);
            flash.GlobalPosition = at;
        }
    }

    private static Vector3 Away(Walker walker, Vector3 from, float speed = 5f) => (walker.Position - from).Slide(Vector3.Up).Normalized() * speed + Vector3.Up * (0.4f * speed);

    internal bool Strike(Vector3 from, Vector3 to, float radius, float damage)
    {
        bool struck = false;
        Swept.Clear();
        Vector3 a = GameSpace.ToGodot(from), b = GameSpace.ToGodot(to);
        foreach (var walker in _walkers)
        {
            if (!walker.Active || walker.Mood is Mood.Down or Mood.Fed) continue;
            var nearest = Geometry3D.GetClosestPointToSegment(walker.Position, a, b);
            if (nearest.DistanceSquaredTo(walker.Position) >= (radius + Bystander) * (radius + Bystander)) continue;
            if (_heroAttack is { Flings: > 0f and var force } && walker.Forwards == null) walker.Ram(force, walker.Position - a);
            else walker.Hit(Away(walker, a));
            Swept.Add(("DEFAULT", GameSpace.ToGodot(nearest)));
            struck = true;
        }
        struck |= StrikePeople(a, b, radius, damage);
        struck |= StrikeCars(a, b, radius, damage);
        return struck;
    }
}
