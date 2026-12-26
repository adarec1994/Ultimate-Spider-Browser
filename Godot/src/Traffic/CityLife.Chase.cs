using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private static readonly (float Speed, float Reload, float Window)[] Difficulties = [(0.5f, 4.5f, 2f), (0.75f, 3.5f, 1.5f), (1f, 2.5f, 1f)];
    private const int QuarryHitPoints = 200;
    private const float Lost = 200f, PoliceStop = 20f, PoliceCare = 150f, Clearing = 25f, LandHint = 30f, HintTime = 1.5f;
    private static readonly (string Name, Vector3 At)[] CopLights =
    [
        ("fx_red_coplight_right", new(-0.6f, 0.75f, -1.48f)), ("fx_blue_coplight_left", new(0.6f, 0.75f, -1.48f)),
        ("fx_red_coplight_left", new(-0.3f, 0.75f, -1.48f)), ("fx_blue_coplight_right", new(0.3f, 0.75f, -1.48f))
    ];

    private sealed class Pursuit(Ride quarry)
    {
        public readonly Ride Quarry = quarry;
        public readonly List<CarPerson> Gang = [];
        public Ride? Patrol;
        public CarPerson? Cop;
        public float Fuse = float.PositiveInfinity;
        public int Difficulty;
        public Vector3 Site;
        public bool Wrecked, Gone, Caught;
        public readonly List<int> Notices = [];
    }

    private Pursuit? _pursuit;
    private Neighborhoods? _hoods;

    private string HoodGang(Vector3 at) => (_hoods ??= Neighborhoods.Load(_assets))?.At(at) switch
    {
        Neighborhood.Uptown => "CITY_MERC_THUG", Neighborhood.Midtown => "CITY_SRK_THUG", Neighborhood.Downtown => "CITY_FTB_THUG",
        _ => "CITY_SKINHEAD_THUG"
    };

    public int StartChase(bool police, int difficulty)
    {
        EndChase();
        if (Requisition(_eye, true) is not { } quarry) return -1;
        string gang = HoodGang(quarry.Car.Position);
        if ((NewPerson(Cast.Thug, gang) ?? NewPerson(Cast.Thug)) is not { } thief) return -1;
        var chase = _pursuit = new Pursuit(quarry);
        chase.Difficulty = Math.Clamp(difficulty, 0, 2);
        var (speed, reload, window) = Difficulties[chase.Difficulty];
        quarry.Car.Recyclable = true;
        thief.Board(quarry);
        chase.Gang.Add(thief);
        if (quarry.View.Model.Seats.Length > 1 && NewPerson(Cast.Thug, thief.Body.Pack) is { } mate && mate.Body.Has("drive1"))
        {
            mate.Board(quarry, 1);
            chase.Gang.Add(mate);
        }
        quarry.Car.SetHealth(QuarryHitPoints);
        quarry.Car.SpeedScale = speed;
        quarry.Car.SetDriver(Driver.Getaway);
        thief.Flee();
        int index = CarIndex(quarry);
        SetCarCombatInfo(index, 0, QuarryHitPoints, 3f, 1, reload - 0.5f, 5f, window - 0.5f, 0.5f);
        SetCarCombatInfo(index, 1, QuarryHitPoints, 3f, 1, reload, 5f, window, 0.5f);
        chase.Notices.Add(AddCivilianInfoEntity(quarry.View, 3, 10f, 1f));
        if (police) CallPolice(chase);
        _landShown = _attackShown = _dodgeShown = false;
        return index;
    }

    public int StartChase(bool police = true) => StartChase(police, 0);

    private void LightUp(CarView view)
    {
        if (_assets.TryGet("game://packs/pc/PK_PN06_COP_CHASE.PCPACK", out var pack))
            view.Beacons(CopLights.Select(l => (Light: GameEffect.Create(_assets, pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(l.Name))), At: GameSpace.ToGodot(l.At)))
                .Where(l => l.Light != null).Select(l => (l.Light!, l.At)));
    }

    private void CallPolice(Pursuit chase)
    {
        var quarry = chase.Quarry;
        if (Spare(quarry.Car.Position) is not { } patrol || NewPerson(Cast.Cop) is not { } cop) return;
        Withdraw(patrol);
        ClearTrafficWithinRadius(GameSpace.ToGodot(quarry.Car.Position), Clearing);
        if (!SpawnBehind(patrol, quarry) && !DropAt(patrol, quarry.Car.Position - quarry.Car.Forward * 50f)) return;
        patrol.View.Wear(CarStyle.PoliceCar);
        patrol.Car.Recyclable = true;
        cop.Board(patrol);
        patrol.Invulnerable = true;
        patrol.Car.SpeedScale = 1f;
        patrol.Car.Follow(quarry.Car, null, 20f);
        patrol.Car.SetDriver(Driver.Pursuer);
        patrol.Car.Siren = true;
        LightUp(patrol.View);
        Talk(cop.Body, "pn06_copradio");
        chase.Notices.Add(AddCivilianInfoEntity(patrol.View, 3, 10f, 0.8f));
        (chase.Patrol, chase.Cop) = (patrol, cop);
    }

    public void EndChase()
    {
        if (_pursuit is { } chase)
        {
            foreach (int notice in chase.Notices) RemoveCivilianInfo(notice);
            foreach (var thug in chase.Gang)
                if (thug.InsideCar) thug.Remove();
            if (chase.Cop is { InsideCar: true } cop) cop.Remove();
            _pursuit = null;
            foreach (var ride in new[] { chase.Gone ? null : chase.Quarry, chase.Patrol })
            {
                if (ride == null) continue;
                (ride.Combat, ride.Invulnerable, ride.Car.Recyclable, ride.Car.Siren) = (null, false, true, false);
                ride.View.Beacons([]);
            }
        }
        foreach (var ride in _cars)
        {
            if (ride.Car.Driver is not (Driver.Pursuer or Driver.Getaway)) continue;
            foreach (var seat in ride.Seats) seat?.Remove();
            ride.Car.SetDriver(Driver.Ambient);
            ride.Car.Siren = false;
            ride.Car.Recyclable = true;
            ride.Combat = null;
            ride.Invulnerable = false;
            ride.View.Beacons([]);
        }
    }

    private void AdvanceChase(float dt)
    {
        if (_pursuit is not { } chase) return;
        var (car, _) = chase.Quarry;
        if (!chase.Gone)
        {
            if (!car.Active)
            {
                EndChase();
                return;
            }
            car.Recyclable = false;
            chase.Site = car.Position;
        }
        else if (chase.Caught && chase.Cop is not { Active: true, Ride: not null } || chase.Patrol is not { Car.Active: true } ||
                 _hero is { } away && Flat(away - chase.Site) > Lost * Lost)
        {
            EndChase();
            return;
        }
        if (chase.Patrol is { } escort) escort.Car.Recyclable = chase.Caught && !escort.Occupied && chase.Cop is not { Active: true };
        if (!chase.Wrecked)
        {
            if (_hero is { } hero && Flat(hero - car.Position) > Lost * Lost)
            {
                Raise("MAX_DISTANCE_EXCEEDED", chase.Quarry, car.Position);
                EndChase();
                return;
            }
            if (!car.Disabled) return;
            chase.Wrecked = chase.Quarry.Invulnerable = true;
            chase.Fuse = 7f + 2f * _random.NextSingle();
            foreach (var thug in chase.Gang) thug.WantsOut = true;
            if (chase.Patrol != null) chase.Patrol.Car.Siren = false;
            _gang.Clear();
            _gang.AddRange(chase.Gang);
            _prize = chase.Difficulty;
        }
        if (chase.Patrol is { Car.Active: true } patrol && !chase.Caught && Flat(patrol.Car.Position - chase.Site) <= PoliceStop * PoliceStop)
        {
            chase.Caught = true;
            patrol.Car.Cripple();
            if (_hero is { } near && Flat(patrol.Car.Position - near) < PoliceCare * PoliceCare && chase.Cop != null) chase.Cop.WantsOut = true;
        }
        if ((chase.Fuse -= dt) > 0f) return;
        chase.Fuse = float.PositiveInfinity;
        chase.Quarry.Invulnerable = false;
        foreach (var seat in chase.Quarry.Seats) seat?.Remove();
        Explode(chase.Quarry);
        chase.Gone = true;
        var site = chase.Site;
        if (!chase.Caught) chase.Patrol?.Car.Follow(null, () => site, PoliceStop);
    }

    private void Succeed(int difficulty)
    {
        Teach(740);
        if (_city.ActiveHero is { } hero) HealthDrop.Create(_city, _assets, _tokenModel, hero, 75 - 25 * difficulty);
        foreach (var person in _people)
            if (person.Active && person.Body.Role == Cast.Cop && person.State == Step.Fighting) person.Dismissed = person.Fight.Grateful = true;
    }

    private Ride? _arena;
    private int _zone = -1, _lessons;
    private bool _landShown, _attackShown, _dodgeShown;
    private sealed class Deck(CityLife life, Ride ride) : ICarDeck
    {
        public Ride Ride => ride;
        public bool Usable => ride.Car is { Active: true, Disabled: false } && ride.Combat is { Fought: true };
        public Rid Body => ride.View.GetRid();
        public Vector3 Velocity => GameSpace.ToGodot(ride.Car.Forward * ride.Car.Speed);
        public Saddle Saddle => ride.View.Model.High ? Saddle.High : Saddle.Car;
        public Transform3D Spot(bool bonnet) => ride.View.Perch(bonnet);
        public void Pound(float damage) => life.Hurt(ride, (int)damage, ride.Car.Position);
    }

    private sealed class CombatEvents(CityLife life, Ride ride) : ICarCombatEvents
    {
        public void Warn(bool fromLeft)
        {
            life.Raise(fromLeft ? "CAR_COMBAT_LEFT_ATTACK" : "CAR_COMBAT_RIGHT_ATTACK", ride, ride.Car.Position);
            if (ride.Told) return;
            life._city.Hud?.Warn(fromLeft);
            if (life._lessons < 4 && !life._dodgeShown)
            {
                life.Teach(616);
                life._dodgeShown = true;
            }
            life._lessons++;
        }

        public void Dodged(bool toRight) { }

        public void Shot(bool fromLeft, bool missed, float damage)
        {
            if (missed)
            {
                ride.View.Sounds?.Shot("CAR_COMBAT_SHOOT_MISS", life._gain);
                life.Raise("CAR_COMBAT_DODGED", ride, ride.Car.Position);
                return;
            }
            ride.View.Sounds?.Shot("CAR_COMBAT_SHOOT", life._gain);
            life.HeroShot(ride, damage);
        }
    }

    [Signal] public delegate void HeroHitEventHandler(float damage, Vector3 from);

    private void HeroShot(Ride ride, float damage)
    {
        if (_city.ActiveHero is not { } hero) return;
        var way = hero.GlobalPosition + Vector3.Up - ride.View.GlobalPosition;
        if (hero.Shot(damage, way, GameSpace.ToGodot(ride.Car.Forward * ride.Car.Speed), ride.View))
            EmitSignal(SignalName.HeroHit, damage, ride.View.GlobalPosition);
    }

    private void Teach(int text) => _city.Hud?.Say(_city.Hud.Words(text), HintTime);

    private bool Aboard(Ride ride, Vector3 feet)
    {
        var local = ride.View.GlobalTransform.AffineInverse() * feet;
        var box = ride.View.Bounds.Grow(0.35f);
        return local.X > box.Position.X && local.X < box.End.X && local.Z > box.Position.Z && local.Z < box.End.Z &&
            local.Y > ride.View.Bounds.GetCenter().Y - 0.3f && local.Y < box.End.Y + 1.2f;
    }

    private Ride? _held;
    private bool _settled;

    private void HoldOn(SpiderMan? hero)
    {
        if (_held is not { } ride) return;
        if (hero is not { Mounted: true })
        {
            _held = null;
            if (ride.Combat is { } left) left.Rest = CarCombat.Pause;
            Raise("ATTACH_POST_INTERACT_PHASE", ride, ride.Car.Position);
        }
        else if (!_settled && hero.Settled)
        {
            _settled = true;
            Raise("ATTACH_INTERACT_PHASE", ride, ride.Car.Position);
        }
    }

    private void AdvanceCombat(float dt, SpiderMan? hero)
    {
        Ride? stage = null;
        HoldOn(hero);
        if (hero != null && !hero.IsQueuedForDeletion() && _hero is { } at)
        {
            if (hero.Riding) stage = _arena;
            foreach (var ride in _cars)
            {
                if (ride.Combat is not { } combat) continue;
                combat.Rest = MathF.Max(0f, combat.Rest - dt);
                if (stage != null || !combat.Fought || ride.Car is not { Active: true, Disabled: false }) continue;
                if (!ride.Told && !_landShown && _lessons < 4 && Flat(ride.Car.Position - at) < LandHint * LandHint)
                {
                    _landShown = true;
                    Teach(614);
                }
                if (hero.CanMount && combat.Reaches(ride.Car, at, ride.View.Bounds.End.Y, ride.Told))
                {
                    stage = ride;
                    var here = GameSpace.ToGodot(at);
                    hero.Mount(new Deck(this, ride), ride.View.Perch(true).Origin.DistanceSquaredTo(here) < ride.View.Perch(false).Origin.DistanceSquaredTo(here));
                    (_held, _settled) = (ride, false);
                    Raise("ATTACH_PRE_ANIMS_PHASE", ride, ride.Car.Position);
                    Raise("ATTACH_PRE_INTERACT_PHASE", ride, ride.Car.Position);
                }
                else if (hero is Venom && Aboard(ride, hero.GlobalPosition)) stage = ride;
            }
        }
        if (stage != _arena)
        {
            if (_arena != null) Raise("CAR_COMBAT_DISENGAGED", _arena, _arena.Car.Position);
            if (stage != null)
            {
                Raise("CAR_COMBAT_ENGAGED", stage, stage.Car.Position);
                if (!stage.Told && !_attackShown && _city.Hud is { } hud)
                {
                    if (_lessons == 0 && Frontend.Tips.Boxes) hud.Ask(hud.Words(612, "CAR COMBAT!"), hud.Words(613), hold: true);
                    else if (_lessons < 4) Teach(615);
                    _attackShown = true;
                }
            }
            _arena = stage;
            _zone = -1;
        }
        if (stage == null || hero == null) return;
        stage.Combat!.Advance(stage.Car, _hero!.Value, dt, hero.Lean, _random, new CombatEvents(this, stage));
        if (stage.Combat.Sensed) hero.Senses?.Warn();
        if (stage.Combat.Zone == _zone) return;
        _zone = stage.Combat.Zone;
        Raise("CAR_COMBAT_NODE_CHANGED", stage, stage.Car.Position);
    }
}
