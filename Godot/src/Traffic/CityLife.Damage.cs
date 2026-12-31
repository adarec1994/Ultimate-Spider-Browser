using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    [Signal] public delegate void EventRaisedEventHandler(string name, int car, Vector3 position);

    private readonly HashSet<Ride> _struck = [];
    private readonly HashSet<CarPerson> _beaten = [];
    private int _hitPoints = 50;
    private float _gain = 0.7f;

    internal void BeginAttack()
    {
        _heroAttack = _city.ActiveHero?.CurrentAttack;
        LookDangerous(_city.ActiveHero);
        _struck.Clear();
        _beaten.Clear();
    }

    internal void Wields(Attack attack) => _heroAttack = attack;

    internal bool Beaten(IMark mark) => mark is CarPerson person && !_beaten.Add(person);

    private float _danger;
    private int _dangerId = -1, _more;

    private void LookDangerous(SpiderMan? hero)
    {
        if (hero is null or Venom) return;
        if (_dangerId >= 0)
        {
            _more += _more > 6 ? 1 : 2;
            return;
        }
        _dangerId = AddCivilianInfoEntity(hero, (int)Traffic.Interest.Danger, 15f, 0.5f);
        (_danger, _more) = (6f, 0);
    }

    private void CalmDown(float dt)
    {
        if (_dangerId < 0 || (_danger -= dt) > 0f) return;
        if (_more-- > 0)
        {
            _danger = 1f;
            return;
        }
        RemoveCivilianInfo(_dangerId);
        _dangerId = -1;
    }

    private readonly List<SpiderMan> _monsters = [];

    private bool Villain(SpiderMan? him) => him is { Huge: true } || him is { Feared: true } &&
        (_city.IsVenom || _city.Story is { Hunts: true } || _flanks.Exists(f => f.Body.Huge) || _city.Story is not { Missions.Active: true } && _city.EchoedMission == "");

    private void Dread(SpiderMan? hero)
    {
        for (int i = _monsters.Count - 1; i >= 0; --i)
        {
            var old = _monsters[i];
            if (IsInstanceValid(old) && old.Feared && (old == hero || _flanks.Exists(f => f.Body == old))) continue;
            if (IsInstanceValid(old))
            {
                RemoveCivilianInfoEntity(old, (int)Traffic.Interest.Danger);
                RemoveCivilianInfoEntity(old, (int)Traffic.Interest.Curiosity);
            }
            _monsters.RemoveAt(i);
        }
        Dreads(hero);
        foreach (var flank in _flanks) Dreads(flank.Body);

        void Dreads(SpiderMan? him)
        {
            if (him is not { Feared: true }) return;
            if (!_monsters.Contains(him)) _monsters.Add(him);
            AddCivilianInfoEntity(him, (int)Traffic.Interest.Danger, 35f, 1f);
            AddCivilianInfoEntity(him, (int)Traffic.Interest.Curiosity, 35f, 0.5f);
        }
    }

    internal event Action<string, Ride?>? Heard;

    private void Raise(string name, Ride? ride, Vector3 at)
    {
        Heard?.Invoke(name, ride);
        EmitSignal(SignalName.EventRaised, name, ride == null ? -1 : _cars.IndexOf(ride), GameSpace.ToGodot(at));
    }

    private bool StrikeCars(Vector3 from, Vector3 to, float radius, float damage)
    {
        bool struck = false;
        foreach (var ride in _cars)
        {
            var (car, view) = ride;
            if (!car.Active || Flat(car.Position - to) > 64f) continue;
            var box = view.Bounds.Grow(radius);
            var inverse = view.GlobalTransform.AffineInverse();
            Vector3 a = inverse * GameSpace.ToGodot(from), b = inverse * GameSpace.ToGodot(to);
            if (!box.HasPoint(b) && !box.IntersectsSegment(a, b)) continue;
            if (!_struck.Add(ride)) continue;
            struck = true;
            Swept.Add(("CAR", GameSpace.ToGodot(to)));
            Hurt(ride, (int)(damage + 0.5f), to);
        }
        return struck;
    }

    private void Hurt(Ride ride, int damage, Vector3 at, bool shot = false)
    {
        if (Mirrored)
        {
            Tell(News.Car, to =>
            {
                to.Write((ushort)ride.Tag);
                to.Write((ushort)Math.Clamp(damage, 0, 1000));
                to.Point(at);
                to.Write(shot);
            });
            return;
        }
        if (ride.Invulnerable) return;
        var (car, view) = ride;
        bool killed = car.Damage(damage);
        Raise("DAMAGED", ride, at);
        if (!killed) return;
        bool blows = !ride.Occupied;
        Raise("DESTROYED", ride, at);
        Raise("TRAFFIC_CAR_KILLED", ride, at);
        Knock(car.Position, 5f);
        if (blows) Explode(ride);
        else if (!ride.Scripted && view.Model.Embers != null) view.Ignite(Effect("fx_fire_1m"), _random);
    }

    void ITrafficWorld.Discard(TrafficCar car)
    {
        if (_cars.Find(r => r.Car == car) is { } ride) Withdraw(ride);
    }

    void ITrafficWorld.Ram(TrafficCar car, Vector3 nose, float reach, float force)
    {
        bool Ahead(Vector3 point)
        {
            var to = point - nose;
            return Math.Abs(to.Y) < 3f && Flat(to) <= reach * reach && new Vector3(to.X, 0f, to.Z).Normalized().Dot(car.Forward) > 0.8f;
        }
        foreach (var walker in _walkers)
            if (walker.Active && Ahead(walker.Position)) walker.Ram(force, car.Forward);
        foreach (var person in _people)
            if (person.Active && Ahead(person.Position)) person.Hit(new Blow(force, Harm.Blast, person.Position - nose, force < 2.5f ? "Wounded_Upper" : "Enter_Prop_Physics"));
        EachSide(() =>
        {
            if (_hero is not { } hero || !Ahead(hero)) return;
            if (Him is not { Withstands: true }) Him?.Shove(GameSpace.ToGodot((hero - nose).Normalized()), force);
            else if (_cars.Find(r => r.Car == car) is { } ride) Bowl(ride, (Level(car.Position - hero).Normalized() + 0.5f * Vector3.Up) * MathF.Min(12f, 2f + 0.6f * force), 2f, 20 + (int)force, Him);
        });
        _city.RamProps(GameSpace.ToGodot(nose), GameSpace.ToGodot(nose + car.Forward * 1.5f), 1.1f, force);
    }

    private float _greeting;
    private SoundBank? _feeding;
    public int Voices { get; private set; }

    private void Speak(Walker walker)
    {
        if (walker.Cry is not { } cue) return;
        walker.Cry = null;
        if (!walker.Active || Apart(walker.Position) > Hearing * Hearing) return;
        if (cue == Walker.Chat)
        {
            if (_chatting > 0f) return;
            _chatting = 0.5f;
        }
        Say(walker, cue, cue switch { "bump" => Tongue.Medium, "thug_hit" => Tongue.High, _ => Tongue.Low });
    }

    private const float Hearing = 150f;
    private float _chatting;

    private void Say(Walker walker, string cue, int rank = Tongue.Low)
    {
        var voice = _bodies[walker.Index].Voice;
        voice.Gain = _gain;
        voice.Say(_voices, cue, Cuts.In, rank, () => Quote(walker.Index, cue));
    }

    private void Greet(float dt, SpiderMan? hero)
    {
        if ((_greeting -= dt) > 0f || hero == null || !hero.IsOnFloor()) return;
        foreach (var walker in _walkers)
        {
            if (!walker.Active || walker.Mood is not (Mood.Walking or Mood.WaitingToCross) || _random.Next(3) != 0) continue;
            var to = _ours!.Value - walker.Position;
            float distance = to.LengthSquared();
            if (distance >= 144f) continue;
            Say(walker, distance < 25f && to.Dot(walker.Forward) > 0f ? "greet" : "thug_idle");
            _greeting = 3f + 2f * _random.NextSingle();
            return;
        }
    }

    internal (IMark? Mark, int Zone) Passer(Vector3 from, Vector3 facing)
    {
        Vector3 at = GameSpace.ToGodot(from), way = GameSpace.ToGodot(facing).Normalized();
        IMark? best = null;
        int zone = Targeted;
        float nearest = float.MaxValue;
        foreach (var walker in _walkers)
            if (walker.Edible) Weigh(walker, walker.Position);
        foreach (var person in _people)
            if (!Foul(person) && person.Edible) Weigh(person, person.Position);
        return (best, zone);

        void Weigh(IMark mark, Vector3 place)
        {
            var gap = place - at;
            float distance = gap.Length();
            int seen = Sighted(gap, distance, distance > 0.01f ? gap.Dot(way) / distance : 1f, way);
            if (seen > zone || seen == zone && distance >= nearest || Obstructed(at, place)) return;
            (zone, nearest, best) = (seen, distance, mark);
        }
    }

    internal void Cry(IPrey prey, string cue)
    {
        prey = prey.Real;
        if (prey is Walker walker) Say(walker, cue, Tongue.High);
        else if (prey is CarPerson person) Talk(person.Body, cue, Cuts.In, Tongue.High);
    }

    internal void HitGround(Vector3 at)
    {
        if (_feeding?.Pick("ven_feed_ped_hit_ground", _random, false) is { } sound) Emit(sound, at);
    }

    void IBrawlWorld.Dropped(Brawler who) => HitGround(who.Position);
}
