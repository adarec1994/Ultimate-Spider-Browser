using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

internal sealed class StoryCar : StoryEntity
{
    public required Ride Ride { get; init; }
    public required CityLife Life { get; init; }
    public bool Asleep { get; set; }
    public bool Borrowed { get; init; }
    public bool Invulnerable
    {
        get => Ride.Invulnerable;
        set => Ride.Invulnerable = value;
    }
    public override bool Rooted
    {
        get => Ride.Rooted;
        set => Ride.Rooted = value;
    }
    public override Handle? Handle(GameAssets assets) => Ride.View.Model.Handle;
    public bool Flung => Ride.Flight != null;
    public bool Kept { get; set; }
    public Transform3D? Wreck { get; set; }

    public int Index => Life.NumberOf(Ride);
    public override Node3D? Body => Ride.View;
    public override bool Valid => !Gone && GodotObject.IsInstanceValid(Ride.View);

    public override Transform3D Pose
    {
        get
        {
            if (Wreck is { } rest) return rest;
            if (Ride.Loose is { } loose) return GameSpace.ToGodot(loose);
            var ahead = Ride.Car.Forward;
            return new Transform3D(new Vector3(ahead.Z, 0f, -ahead.X), Vector3.Up, ahead, Ride.Car.Position);
        }
        set
        {
            if (Wreck == null) Life.Stand(Ride, value.Origin, value.Basis.Z);
            else Wreck = value;
        }
    }

    public override bool Visible
    {
        get => Valid && Ride.Car.Active;
        set
        {
            if (Valid) Ride.View.Visible = value;
        }
    }

    public override float Number(string name) => name.ToUpperInvariant() switch
    {
        "HIT_POINTS" => Math.Max(0, Ride.Car.Health - Ride.Car.Hurt),
        "MAX_HIT_POINTS" => Ride.Car.Health,
        _ => base.Number(name)
    };

    public override void SetNumber(string name, float value)
    {
        switch (name.ToUpperInvariant())
        {
            case "HIT_POINTS": Ride.Car.Repair((int)value); break;
            case "MAX_HIT_POINTS": Ride.Car.SetHealth((int)value); break;
            default: base.SetNumber(name, value); break;
        }
    }

    public override Vector3 Vector(string name) => name.Equals("VELOCITY", StringComparison.OrdinalIgnoreCase)
        ? Ride.Flight is { } flight ? GameSpace.ToGodot(flight.Speed) : Ride.Car.Forward * Ride.Car.Speed : base.Vector(name);

    public void Tell(string name, object value)
    {
        if (name.Equals("car_combat_enabled", StringComparison.OrdinalIgnoreCase) && Ride.Combat is { } combat) combat.Enabled = value is float and not 0f;
        else SetNumber(name, value as float? ?? 0f);
    }

    public void Suffer(in Blow blow)
    {
        if (!Invulnerable) Life.HurtCar(Ride, blow.Amount);
    }

    public void Throw(Vector3 speed, float gravity, float stray) => Life.Toss(Ride, speed, stray, gravity);

    protected override Node3D? Part(string name) => Valid ? Ride.View.Spot(name) : null;
    public override void Film(int? picture)
    {
        if (Valid) Ride.View.Picture(picture);
    }
    public override void Attach(StoryEntity? parent, Node3D world, bool stay) { }
    public override Scenes.SceneFigure? Puppet(GameAssets assets) => Scenes.SceneFigure.Spot();

    public override void Destroy()
    {
        if (Gone) return;
        Gone = true;
        if (Borrowed) return;
        Life.TakeAway(Ride);
    }
}

public partial class Story
{
    private StoryEntity? Garage(ScriptModule? owner, GameEntry pack, string path, string file, string name)
    {
        if (_city.Life is not { } life || life.Bring(pack, file) is not { } ride) return null;
        Listen(life);
        ride.Told = true;
        var car = new StoryCar { Name = name, File = path, Owner = owner, Ride = ride, Life = life };
        life.Stand(ride, new Vector3(0f, -500f, 0f), Vector3.Back);
        return car;
    }

    private void Listen(CityLife life)
    {
        life.Heard -= HearCar;
        life.Heard += HearCar;
    }

    internal StoryEntity? Park(string name, bool police)
    {
        if (Pack(Arena) is not { } pack || Garage(null, pack, "vehicles\\entities\\vcl_modcar", "VCL_MODCAR", name) is not StoryCar car) return null;
        if (police) car.Ride.View.Wear(CarStyle.PoliceCar);
        _entities.Add(car);
        return car;
    }

    private IEnumerable<StoryCar> Cars => _entities.OfType<StoryCar>().Where(c => c.Valid);
    private StoryCar? CarOf(Ride? ride) => ride == null ? null : Cars.FirstOrDefault(c => c.Ride == ride);

    private readonly Dictionary<Ride, StoryCar> _strangers = [];

    private StoryCar Stranger(Ride ride, CityLife life)
    {
        if (CarOf(ride) is { } known) return known;
        if (!_strangers.TryGetValue(ride, out var car)) _strangers[ride] = car = new StoryCar { Name = $"traffic_{++_count}", File = "", Ride = ride, Life = life };
        return car;
    }

    private readonly Dictionary<IMark, StoryPasser> _passers = [];

    private StoryPasser Passer(IMark mark)
    {
        if (!_passers.TryGetValue(mark, out var passer)) _passers[mark] = passer = new StoryPasser { Name = $"passer_{++_count}", Mark = mark };
        return passer;
    }

    private void HearCar(string signal, Ride? ride)
    {
        var car = CarOf(ride);
        if (signal is "CAR_COMBAT_ENGAGED" or "CAR_COMBAT_DISENGAGED") return;
        if (signal != "A_CAR_HAS_EXPLODED")
        {
            if (car != null) _machine.Raise("entity::" + signal, car);
            return;
        }
        _machine.Raise(signal, null);
        if (car == null) return;
        if (car.Kept) car.Wreck = car.Pose;
        else car.Destroy();
    }

    private static readonly int[] Berths = [0, 4, 1, 2, 3];
    private const int Settling = 3;
    private readonly List<(StoryPerson Who, string Signal, int Frames)> _aboard = [];
    private readonly List<StoryPerson> _stowed = [];

    private void Seat(StoryPerson person)
    {
        if (person.Set.GetValueOrDefault("assigned_car") is not StoryCar { Valid: true } car) return;
        bool Free(int berth) => car.Ride.View.Model.Takes(berth) && (car.Ride.Seats[berth] is not { } there || there == person.Person);
        int asked = (int)(person.Set.GetValueOrDefault("assigned_seat") as float? ?? Berths.Length);
        int seat = asked >= 0 && asked < Berths.Length ? Berths[asked] : Array.FindIndex(Berths, Free) is >= 0 and var first ? Berths[first] : 0;
        _aboard.RemoveAll(a => a.Who == person);
        _aboard.Add((person, "AI_GET_IN_CAR_FINISHED", Settling));
        if (!Free(seat))
        {
            person.Person.Hidden = true;
            person.Attach(car, _things, false);
            if (!_stowed.Contains(person)) _stowed.Add(person);
            return;
        }
        person.Person.Board(car.Ride, seat);
        car.Ride.Car.Take();
    }

    private void Arm(StoryPerson person)
    {
        if (person.Person is not { InsideCar: true, Seat: CarPerson.Gun } || Graph("hummer_gunner") is not { } graph) return;
        person.Fight.Peaceful = false;
        person.Fight.Mind = new Mind(person.Fight, person.Life, graph, person.Set, Graph);
    }

    private void Unseat(StoryPerson person)
    {
        _aboard.RemoveAll(a => a.Who == person && a.Signal == "AI_GET_IN_CAR_FINISHED");
        if (_stowed.Remove(person) && person.Person.Hidden && person.Parent is StoryCar { Valid: true } car)
        {
            person.Person.Hidden = false;
            person.Attach(null, _things, false);
            person.Person.Put(GameSpace.ToGodot(car.Ride.View.Door(1).Origin), person.Person.Forward);
        }
        person.Person.Leave();
    }

    private void AdvanceCars()
    {
        for (int i = 0; i < _aboard.Count; ++i)
        {
            var (who, signal, frames) = _aboard[i];
            if (frames > 0)
            {
                _aboard[i] = (who, signal, frames - 1);
                continue;
            }
            _aboard.RemoveAt(i--);
            if (who.Valid) Hears(who, signal);
        }
        for (int i = _stowed.Count - 1; i >= 0; --i)
        {
            var person = _stowed[i];
            if (person.Valid && person.Person.Hidden && person.Parent is StoryCar { Valid: true } car)
            {
                if (!person.Person.WantsOut || car.Ride.Car.Speed > 0.1f) continue;
                person.Person.WantsOut = false;
                person.Person.Hidden = false;
                person.Attach(null, _things, false);
                person.Person.Put(GameSpace.ToGodot(car.Ride.View.Door(_stowed.Count % 2).Origin), person.Person.Forward);
                _aboard.Add((person, "AI_GET_OUT_OF_CAR_FINISHED", Settling));
            }
            _stowed.RemoveAt(i);
        }
    }

    private void AddCars()
    {
        var add = _library.Add;
        void On(string name, Action<StoryCar, CityLife, ScriptCall> action) => add("entity." + name, c =>
        {
            if (c.Thing<StoryEntity>() is StoryCar { Valid: true } car && _city.Life is { } life) action(car, life, c);
        });
        void Ask(string name, Func<StoryCar, CityLife, ScriptCall, float> answer) => add("entity." + name, c =>
            c.Return(c.Thing<StoryEntity>() is StoryCar { Valid: true } car && _city.Life is { } life ? answer(car, life, c) : 0f));
        static Vector3 G(Vector3 point) => GameSpace.ToGodot(point);

        add("entity.is_a_car()", c => c.Return(c.Thing<StoryEntity>() is StoryCar));
        On("add_vehicle_to_traffic_system(num)", (car, life, c) => life.AddVehicleToTrafficSystem(car.Index, c.Number()));
        On("set_kill_ent_on_destroy(num)", (car, _, c) => car.Kept = !c.Flag());
        On("remove_vehicle_from_traffic_system()", (car, life, _) => life.RemoveVehicleFromTrafficSystem(car.Index));
        Ask("ai_traffic_get_value(num)", (car, life, c) => life.AiTrafficGetValue(car.Index, c.Whole()));
        On("ai_traffic_set_value(num,num)", (car, life, c) =>
        {
            int id = c.Whole();
            life.AiTrafficSetValue(car.Index, id, c.Number());
        });
        On("ai_traffic_goto(vector3d,num,num,num)", (car, life, c) =>
        {
            var to = c.Point();
            float radius = c.Number(), mode = c.Number();
            life.AiTrafficGoto(car.Index, G(to), radius, mode, c.Number());
        });
        Ask("ai_traffic_spawn_near(vector3d)", (car, life, c) => life.AiTrafficSpawnNear(car.Index, G(c.Point())) ? 1f : 0f);
        Ask("ai_traffic_spawn_behind(entity)", (car, life, c) => c.Thing<StoryEntity>() is StoryCar leader && life.AiTrafficSpawnBehind(car.Index, leader.Index) ? 1f : 0f);
        Ask("ai_traffic_spawn_away_from(vector3d,num)", (car, life, c) =>
        {
            var at = c.Point();
            return life.AiTrafficSpawnAwayFrom(car.Index, G(at), c.Number()) ? 1f : 0f;
        });
        On("ai_traffic_follow_vehicle(entity)", (car, life, c) =>
        {
            if (c.Thing<StoryEntity>() is StoryCar leader) life.AiTrafficFollowVehicle(car.Index, leader.Index);
        });
        On("ai_traffic_follow_entity(entity,num)", (car, life, c) =>
        {
            var target = c.Thing<StoryEntity>();
            float radius = c.Number();
            if (target is StoryCar leader) life.AiTrafficFollowVehicle(car.Index, leader.Index);
            else if (target is { Valid: true }) car.Ride.Car.Follow(null, () => target.Valid ? target.Place : null, radius);
        });
        Ask("ai_traffic_come_on_camera(vector3d,vector3d,num)", (car, life, c) =>
        {
            Vector3 from = c.Point(), to = c.Point();
            return life.AiTrafficComeOnCameraFrom(car.Index, G(from), G(to), c.Number()) ? 1f : 0f;
        });
        add("get_closest_point_on_lane_with_facing(num,vector3d,vector3d_list)", c =>
        {
            bool cars = c.Number() > 0f;
            var at = c.Point();
            var found = _city.Life?.GetClosestPointOnLaneWithFacing(cars, G(at)) ?? [];
            if (c.Thing<StoryList<Vector3>>() is not { } list) return;
            list.Items.Add(found.Length == 2 ? G(found[0]) : at);
            list.Items.Add(found.Length == 2 ? G(found[1]) : Vector3.Back);
        });
        On("set_car_combat_info(num,num,num,num,num,num,num,num)", (car, life, c) =>
        {
            int zone = c.Whole(), points = c.Whole();
            float interval = c.Number();
            int shots = c.Whole();
            float reload = c.Number(), damage = c.Number(), window = c.Number();
            life.SetCarCombatInfo(car.Index, zone, points, interval, shots, reload, damage, window, c.Number());
        });
    }
}
