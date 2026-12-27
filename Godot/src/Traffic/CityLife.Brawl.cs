using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const float BarRange = 40f;
    private const float EllipseLength = 7f, EllipseWidth = 4f, CloseRange = 3f, CloseCosine = 0.5f, SightRange = 20f, SightCosine = 0.70710677f,
        TouchRange = 1f, ViableRange = 8f, AwareRange = 20f;
    internal const int Targeted = 3;
    private const int Unseen = 7;
    private sealed class Go(CarPerson holder, object against)
    {
        public readonly CarPerson Holder = holder;
        public readonly object Against = against;
        public float Left = 15f;
        public bool Begun;
    }

    private readonly List<Go> _turns = [];
    private readonly Dictionary<string, SoundBank> _fightSounds = [];
    private Attack? _heroAttack;

    Random IBrawlWorld.Random => _random;
    Vector3? IBrawlWorld.Hero => _hero;
    (Vector3 Eye, Vector3 Look) IBrawlWorld.Camera => (_eye, GetViewport().GetCamera3D() is { } camera ? GameSpace.ToGodot(-camera.GlobalBasis.Z) : _look);
    float? IBrawlWorld.Ground(Vector3 position, float reach) => Floor(position, reach);
    bool IBrawlWorld.Solid => _city.BuildCollision;
    Vector3? IBrawlWorld.InWay(Brawler who, Vector3 goal) =>
        _city.InWay(GameSpace.ToGodot(who.Position), GameSpace.ToGodot(goal), GameSpace.ToGodot(who.Forward)) is { } thing ? GameSpace.ToGodot(thing) : null;
    (Transform3D Pose, Aabb Box)? IBrawlWorld.Stands(string thing) =>
        _city.Standing(thing) is var (pose, box) ? (GameSpace.ToGodot(pose), new Aabb(box.Position with { Z = -box.End.Z }, box.Size)) : null;
    bool IBrawlWorld.Obstructed(Vector3 from, Vector3 to) => Obstructed(from, to);
    (Vector3 Point, Vector3 Normal)? IBrawlWorld.Meets(Vector3 from, Vector3 to)
    {
        if (!_city.BuildCollision) return null;
        (_ray.From, _ray.To) = (GameSpace.ToGodot(from), GameSpace.ToGodot(to));
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        return hit.Count == 0 ? null : (GameSpace.ToGodot(hit[Player.Hit.PositionKey].AsVector3()), GameSpace.ToGodot(hit[Player.Hit.NormalKey].AsVector3()));
    }
    Vector3[]? IBrawlWorld.Route(Vector3 from, Vector3 to) => _maps is { Count: > 0 } maps ? maps.Route(from, to) : [];
    bool IBrawlWorld.Straight(Vector3 from, Vector3 to) => _maps?.Straight(from, to) == true;
    internal float? Walked(Vector3 at, float slack) => _maps?.Under(at, slack)?.Middle.Y;
    private CarPerson? Whose(Brawler who) => _people.Find(p => p.Fight == who);

    public int StartBrawl(Vector3 position) => StartBrawl(position, 3);

    public int StartBrawl(Vector3 position, int count)
    {
        var at = GameSpace.ToGodot(position);
        string gang = HoodGang(at);
        int found = 0;
        for (int i = 0; i < count; ++i)
        {
            if ((NewPerson(Cast.Thug, gang) ?? NewPerson(Cast.Thug)) is not { } thug) break;
            float angle = Mathf.Tau * i / Math.Max(1, count);
            thug.Spawn(at + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * (count > 1 ? 1.5f : 0f), -_look);
            thug.Brawl();
            _gang.Add(thug);
            found++;
        }
        _prize = 0;
        return found;
    }

    private readonly List<CarPerson> _gang = [];
    private int _prize;

    private void AdvanceBrawl()
    {
        Notice();
        if (_city.ActiveHero?.Senses is { } sense && _people.Exists(p => p.Active && p.Aside == 0 && p.State == Step.Fighting && p.Fight.Warns && !p.Spared.Contains(CarPerson.Hero) &&
            (p.Quarry == CarPerson.Hero || p.Quarry == null && Teams.Hostile(p.Fight.Team, HeroTeam)))) sense.Warn();
        if (_gang.Count == 0 || _gang.Exists(t => t.Active && !t.Fight.Finished && t.Fight.Stance != Stance.Eaten)) return;
        bool won = _gang.Exists(t => t.Active);
        _gang.Clear();
        if (won) Succeed(_prize);
    }

    public int Brawling => _people.Count(p => p.Active && p.State == Step.Fighting && p.Fight.Standing);

    internal CarPerson? LastAttacker { get; private set; }
    private string HeroTeam => Villain(Him) ? "VENOM" : "SPIDERMAN";
    private Foe? HeroFoe => _hero is { } hero && Him is { Down: var down } player
        ? new Foe(hero, !down, GameSpace.ToGodot(player.Facing), GameSpace.ToGodot(player.Velocity), player.Wall != Vector3.Zero || player.Line == WebLine.Swing,
            player.Wall == Vector3.Zero && !player.Aboard && !player.Grounded, player.Stricken) { Played = true, Blow = player.CurrentAttack, Limp = player.Limp, Unhurt = player.Unhurt, Points = player.HitPoints, Stature = player.RootOffset.Y, Swings = player.Line == WebLine.Swing } : null;

    private const string Played = "HERO";

    Foe? IBrawlWorld.Known(Brawler who, string name)
    {
        if (name.Equals(Played, StringComparison.OrdinalIgnoreCase)) return HeroFoe;
        return Whose(who)?.Finds?.Invoke(name)?.Person is { Active: true } other ? Seen(other) : null;
    }

    private static Foe Seen(CarPerson other) => new(other.Position, other.Fight.Standing, other.Forward, other.Fight.Speed) { Stature = other.Fight.Stature, Points = other.Fight.Health.Points };

    void IBrawlWorld.Pursues(Brawler who, string name)
    {
        if (Whose(who) is not { } person) return;
        if (name.Equals(Played, StringComparison.OrdinalIgnoreCase)) person.Quarry = CarPerson.Hero;
        else if (person.Finds?.Invoke(name)?.Person is { } other) person.Quarry = other;
    }

    (Transform3D Pose, float Points)? IBrawlWorld.Thing(Brawler who, string name) => Whose(who)?.Finds?.Invoke(name) is var (_, pose, points) ? (pose, points) : null;

    bool IBrawlWorld.Boxes(Brawler who, string name, Vector3 at) => Whose(who)?.Boxes?.Invoke(name, at) == true;

    private (int Count, ILoad? Load, bool Flies) _heaved;
    internal void Heaves(ILoad load, bool flies) => _heaved = (_heaved.Count + 1, load, flies);
    void IBrawlWorld.Heaves(ILoad load, bool flies) => Heaves(load, flies);
    (int Count, ILoad? Load, bool Flies) IBrawlWorld.Heaved => _heaved;

    Foe? IBrawlWorld.FoeOf(Brawler who)
    {
        if (Whose(who) is not { } person) return null;
        if (person.Quarry == CarPerson.Hero) return HeroFoe;
        if (person.Quarry is CarPerson { Active: true } set) return Seen(set);
        if (person.Quarry is Walker { Active: true } prey) return Seen(prey);
        if (who.Mind is { Soldier: true }) return Chosen(person);
        float nearest = Sight(who) * Sight(who);
        var hero = Teams.Hostile(who.Team, HeroTeam) && !person.Spared.Contains(CarPerson.Hero) ? HeroFoe : null;
        if (hero is { } he) nearest = MathF.Min(nearest, 0.5f * Flat(he.Position - who.Position));
        return Rival(person, ref nearest) is { } other ? Against(person, other) : hero;
    }

    private static float Sight(Brawler who) => MathF.Max(BarRange, MathF.Max(who.Moves.Number("vision_range", 0f), who.Moves.Number("aware_radius", 0f)));

    private Foe Against(CarPerson person, CarPerson other)
    {
        if (!other.Fight.Standing && (person.Fight.Stance == Stance.Closing || person.Fight.Mind is { Arresting: true })) other.Fight.Watch();
        return Seen(other);
    }

    private CarPerson? Rival(CarPerson person, ref float nearest)
    {
        CarPerson? best = null;
        bool cop = person.Body.Role == Cast.Cop;
        foreach (var other in _people)
        {
            if (other == person || !other.Active || other.Hidden || other.Overlooked || other.State != Step.Fighting || other.Fight.Asleep || other.Fight.Stance == Stance.Eaten ||
                !Teams.Hostile(person.Fight.Team, other.Fight.Team) || person.Spared.Contains(other)) continue;
            if (!other.Fight.Standing && (!cop || other.Fight.Stance != Stance.Out) || other.Fight.Done) continue;
            float flat = Flat(other.Position - person.Position), distance = flat + (other.Fight.Standing ? 0f : 10000f);
            if (best != null ? distance >= nearest : other.Fight.Standing && distance >= nearest || flat > Sight(person.Fight) * Sight(person.Fight)) continue;
            (nearest, best) = (distance, other);
        }
        return best;
    }

    void IBrawlWorld.Tells(Brawler who, string signal) => Whose(who)?.Heard?.Invoke(signal);
    void IBrawlWorld.Trails(Brawler who, string limb)
    {
        if (Whose(who) is { Body: { Streak: { } art } body }) MotionTrail.Leave(this, art, () => body.Limb(limb), () => body.Root.GlobalPosition);
    }

    void IBrawlWorld.Calls(Brawler who, string function, params object[] with) => Whose(who)?.Asked?.Invoke(function, with);

    void IBrawlWorld.Stomps(Brawler who, string limb)
    {
        const float Near = 0.5f;
        if (!_city.BuildCollision || Whose(who) is not { Asked: { } asked } person || person.Body.Limb(limb) is not { } place) return;
        (_ray.From, _ray.To) = (place + Near * Vector3.Up, place + Near * Vector3.Down);
        using var found = GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        if (found.Count == 0) return;
        var hit = Player.Hit.FromRay(found);
        asked("terrain_fx_event", [GameSpace.ToGodot(hit.Position), new Stuff(hit.Surface())]);
    }

    void IBrawlWorld.Holds(Brawler who, bool held)
    {
        if (_aside != 0) return;
        SpiderMan.Deaf = held;
        if (held) _city.ActiveHero?.Hush();
    }

    void IBrawlWorld.Acts(Brawler who, Attack attack, float time, float dt, float lands)
    {
        if (attack.Script != "" || time < 0f) Whose(who)?.Acting?.Invoke(attack, time, dt, lands);
    }

    private bool Foul(CarPerson person) => !person.Hidden && !person.Overlooked && (person.Scripted ? Teams.Hostile(HeroTeam, person.Fight.Team) && !Teams.Bystander(person.Fight.Team) :
        person.Body.Role == Cast.Thug || person.Body.Role == Cast.Cop && HeroTeam == "VENOM");

    bool IBrawlWorld.Arrests(Brawler who)
    {
        var caught = _people.Find(p => p.Active && p.State == Step.Fighting && p.Body.Role == Cast.Thug && p.Fight is { Stance: Stance.Out, Done: false } &&
            Flat(p.Position - who.Position) < 9f);
        if (caught == null) return false;
        who.Arrest(who.Moves.Clip(PersonModel.ArrestClip), caught.Position, caught.Forward);
        caught.Fight.Cuff(caught.Body.Moves.Clip(PersonModel.ArrestedClip));
        return true;
    }

    void IBrawlWorld.Subdued(Brawler who)
    {
        Raise("SUBDUED", null, who.Position);
        Whose(who)?.Heard?.Invoke("SUBDUED");
    }

    private object Prey(CarPerson person) => person.Quarry as CarPerson ?? Meant(person) ?? Token;
    private Vector3 PlaceOf(object prey) => prey is CarPerson person ? person.Position : _hero ?? Vector3.Zero;

    bool IBrawlWorld.MayAttack(Brawler who)
    {
        const float Nearer = 3f;
        if (Whose(who) is not { } person || person.Body.Role == Cast.Cop && who.Mind == null || _turns.Exists(t => t.Holder == person)) return true;
        var prey = Prey(person);
        if (_turns.Count(t => t.Begun && t.Against == prey) >= Coop.More((int)who.Moves.Number("max_redeemed_attack_tokens", 1f))) return false;
        var place = PlaceOf(prey);
        int most = Coop.More(Math.Max(1, (int)who.Moves.Number("max_acquired_attack_tokens", 1f)));
        var waiting = _turns.Where(t => !t.Begun && t.Against == prey).OrderBy(t => t.Holder.Position.DistanceSquaredTo(place)).ToArray();
        if (waiting.Length >= most)
        {
            if (person.Position.DistanceTo(place) + Nearer >= waiting[most - 1].Holder.Position.DistanceTo(place)) return false;
            foreach (var turn in waiting[(most - 1)..]) _turns.Remove(turn);
        }
        _turns.Add(new Go(person, prey));
        return true;
    }

    bool IBrawlWorld.HasTurn(Brawler who) => _turns.Exists(t => t.Holder.Fight == who);

    void IBrawlWorld.Begins(Brawler who)
    {
        if (_turns.Find(t => t.Holder.Fight == who) is not { Begun: false } mine) return;
        (mine.Begun, mine.Left) = (true, who.Moves.Number("attack_token_release_time", 6f) / Coop.Fierce);
        _turns.RemoveAll(t => !t.Begun && t.Against == mine.Against);
    }

    void IBrawlWorld.Yields(Brawler who) => _turns.RemoveAll(t => t.Holder.Fight == who);

    private void AdvanceTurns(float dt)
    {
        _turns.RemoveAll(t => (t.Left -= dt) <= 0f || !t.Holder.Active || !t.Holder.Fight.Standing);
        AdvanceScolds(dt);
    }

    Vector3 IBrawlWorld.Crowding(Brawler who)
    {
        var push = Vector3.Zero;
        var me = Whose(who);
        bool first = true;
        foreach (var other in _people)
        {
            if (other.Fight == who) first = false;
            if (!other.Active || other.Fight == who || other.InsideCar || other.Fight.Falling != null || me?.Ignores.Contains(other) == true || other.Ignores.Contains(me!)) continue;
            var gap = new Vector3(who.Position.X - other.Position.X, 0f, who.Position.Z - other.Position.Z);
            float distance = gap.Length();
            if (distance < 0.9f) push += (distance > 0.01f ? gap / distance : new Vector3(1f, 0f, 0f) * (first ? 1f : -1f)) * (0.9f - distance) * 0.2f;
        }
        int aside = _aside;
        foreach (int side in Sides)
        {
            _aside = side;
            if (_hero is not { } hero || me?.Ignores.Contains(CarPerson.Hero) == true || Him is not { Aboard: false, Taken: false } || MathF.Abs(hero.Y - who.Position.Y) >= 1.6f) continue;
            var gap = new Vector3(who.Position.X - hero.X, 0f, who.Position.Z - hero.Z);
            float distance = gap.Length();
            if (distance < 0.8f) push += (distance > 0.01f ? gap / distance : -who.Forward) * (0.8f - distance) * 0.5f;
        }
        _aside = aside;
        return push;
    }

    void IBrawlWorld.Says(Brawler who, string cue, Cuts cuts, int rank)
    {
        if (Whose(who) is { } person && Apart(who.Position) <= Hearing * Hearing) Talk(person.Body, cue, cuts, rank);
    }

    void IBrawlWorld.Cries(Brawler who, string group, Cuts cuts, int rank)
    {
        if (Whose(who) is { } person) Cry(person.Body, group, cuts, rank);
    }

    void IBrawlWorld.Daunts(Brawler who, Fright what, float share)
    {
        foreach (var other in _people)
            if (other.Active && other.Fight != who && Teams.Friendly(who.Team, other.Fight.Team)) other.Fight.Mind?.Daunt(what, share);
    }

    Foe? IBrawlWorld.Runaway(Brawler who, float within) =>
        _people.Where(p => p.Active && p.Fight != who && p.Fight.Mind is { Runs: true } && Teams.Friendly(who.Team, p.Fight.Team) && p.Position.DistanceTo(who.Position) <= within)
            .MinBy(p => p.Position.DistanceSquaredTo(who.Position)) is { } runs ? Seen(runs) : null;

    private readonly List<Brawler> _scolding = [];
    private float _scolded = 5f;
    bool IBrawlWorld.MayScold(Brawler who) => _scolding.Count < 2 && _scolded <= 0f;

    void IBrawlWorld.Scolds(Brawler who)
    {
        _scolding.Add(who);
        _scolded = 5f + 2f * (2f * _random.NextSingle() - 1f);
    }

    private void AdvanceScolds(float dt)
    {
        if (_scolding.Count < 2) _scolded = MathF.Max(0f, _scolded - dt);
        _scolding.RemoveAll(b => b.Mind is not { Scolding: true });
    }

    private sealed class Nook(Ride ride, int number) : INook
    {
        private Transform3D Pose => GameSpace.ToGodot(ride.View.GlobalTransform * ride.View.Model.Nooks[number]);
        public Vector3 Place => Pose.Origin;
        public Vector3 Ahead => Level(Pose.Basis.Z).Normalized();
        public bool Stands => ride.Car is { Active: true, Speed: < 0.001f } car && (car.Parked || car.Halted) && ride.Loose == null;
        public Brawler? Holder { get; set; }
    }

    private readonly Dictionary<Ride, Nook[]> _nooks = [];
    IEnumerable<INook> IBrawlWorld.Nooks => _cars.SelectMany(ride => _nooks.TryGetValue(ride, out var known) ? known :
        _nooks[ride] = [.. Enumerable.Range(0, ride.View.Model.Nooks.Length).Select(i => new Nook(ride, i))]);

    Foe? IBrawlWorld.Sees(Brawler other) => Whose(other) is { Active: true } person ? Seen(person) : null;

    void IBrawlWorld.Sounds(Brawler who, string group)
    {
        if (Whose(who) is { } person) FightSound(person.Body, group, who.Position);
    }

    private Speaker? FightSound(PersonModel body, string group, Vector3 at, Arm? with = null, string surface = "", float loud = 1f, bool runs = false)
    {
        var bank = FightBank(body, with);
        var sound = loud <= 0f ? null : surface != "" ? bank.Foley(group, surface, _random) : runs ? bank.Pick(GameAssets.Hash(group), _random) : bank.Pick(group, _random, false);
        if (loud > 0f && (sound is not { Tone: var tone } || !runs && tone.Placed && Apart(at) >= tone.Far * tone.Far)) return null;
        Tell(News.Noise, to =>
        {
            to.Write((ushort)body.Tag);
            to.Write(group);
            to.Point(at);
            to.Write((sbyte)(with == null ? -1 : Array.IndexOf(body.Arms, with)));
            to.Write(surface);
            to.Small(loud);
        });
        return sound is { } heard ? Emit(heard, at, loud, runs || group is "RICOCHET" or "EXPLODE" || group.StartsWith("bullet_hit") ? null : body) : null;
    }

    private SoundBank FightBank(PersonModel body, Arm? with)
    {
        string key = with == null ? $"{body.Pack}/{body.Owner}" : $"{body.Pack}/{body.Owner}/{with.Name}";
        if (_fightSounds.TryGetValue(key, out var bank)) return bank;
        _fightSounds[key] = bank = new SoundBank(_assets, "CITY_ARENA", "STREAMS_SFX");
        foreach (byte[] entity in with == null ? body.Entities() : [with.Item.ReadBytes(1 << 20)]) bank.Read(entity);
        return bank;
    }

    private Speaker Emit((AudioStreamWav Wave, Tone Tone, float Pitch) sound, Vector3 at, float loud = 1f, PersonModel? by = null)
    {
        var speaker = new Speaker { Gain = _gain * loud, Once = true, On = by?.Root, Beat = by == null ? null : () => by.Pace };
        AddChild(speaker);
        speaker.GlobalPosition = GameSpace.ToGodot(at);
        speaker.Play(sound.Wave, sound.Tone, sound.Pitch);
        return speaker;
    }

    void IBrawlWorld.Jolts() => Jolt();
    internal void Jolt() => _city.Jolt();

    private const float Committed = 1f / 15f;

    bool IBrawlWorld.Allowed(Vector3 place) => _city.Story?.Allowed(place) != false;

    bool IBrawlWorld.Threatens(Brawler who, Attack attack, float soon)
    {
        if (Whose(who) is not { Quarry: not Walker } person || ((IBrawlWorld)this).FoeOf(who) is not { } foe) return false;
        var way = foe.Position - who.Position;
        if (soon <= Committed && !who.Clasps && attack.Approach is Approach.Step or Approach.Leap or Approach.Bounce &&
            (MathF.Abs(MathF.Sqrt(Flat(way)) - attack.Apart) >= attack.Slack || MathF.Abs(way.Y) >= attack.Slack)) return true;
        var blow = new Blow(attack.Damage, Harm.Directed, way, attack.Reaction, attack.Dodge, attack.Radius, By: attack) { Count = who.Count };
        if ((person.Quarry as CarPerson ?? Meant(person)) is { } other) return ((IMark)other).Around && other.Fight.Expects(blow, soon);
        return Him is { } hero && _hero != null && hero.Expects(blow with { Way = GameSpace.ToGodot(way) }, soon);
    }

    bool IBrawlWorld.Strikes(Brawler who, Attack attack, HashSet<object> touched)
    {
        if (Whose(who) is not { } person || !attack.Harms) return false;
        if (((IBrawlWorld)this).FoeOf(who) is not { } foe) return false;
        var way = foe.Position - who.Position;
        bool held = who.Clasps || attack.Grips && Him is { Effort: not null };
        float apart = MathF.Sqrt(Flat(way));
        bool aimed = attack.Approach is Approach.Step or Approach.Leap or Approach.Bounce;
        if (held) { }
        else if (aimed ? MathF.Abs(apart - attack.Apart) >= attack.Slack || MathF.Abs(way.Y) >= attack.Slack
            : apart > attack.Apart + attack.Slack + attack.Radius || MathF.Abs(way.Y) > 2f + attack.Slack || apart > 1f && Level(way).Dot(who.Forward) < 0.3f * apart) return false;
        if (person.Quarry is Walker prey) return Bites(person, attack, prey);
        var victim = person.Quarry as CarPerson ?? Meant(person);
        if (!Lands(person, attack, foe.Position, victim, who.Count)) return false;
        touched.Add(victim ?? Token);
        return true;
    }

    private const float Lifted = 1.8f;
    private Transform3D? Clutches(CarPerson person)
    {
        var who = person.Fight;
        return !person.Active || who.Blow is not { Grips: true } ? null : Lap(person);
    }

    private static Transform3D Lap(CarPerson person)
    {
        var who = person.Fight;
        return new Transform3D(Basis.LookingAt(GameSpace.ToGodot(-who.Forward), Vector3.Up), GameSpace.ToGodot(who.Position + Vector3.Up * (Lifted - who.Stature)));
    }

    private static Vector3 Level(Vector3 way) => new(way.X, 0f, way.Z);

    private bool Hurt(CarPerson person, Attack attack, Vector3 way) => Hurt(person, attack, way, person.Quarry as CarPerson ?? Meant(person));

    private bool Hurt(CarPerson person, Attack attack, Vector3 way, CarPerson? victim, int count = 0)
    {
        var who = person.Fight;
        var blow = new Blow(count != 0 ? MathF.Truncate(attack.Damage) : attack.Damage, Harm.Directed, way, attack.Reaction, attack.Dodge, attack.Radius) { Count = count };
        if (victim is { } other) return other.Hit(blow with { By = count != 0 ? attack : null }, attack.Name);
        if (Him is not { } hero || _hero == null || !hero.Suffer(blow with { Way = GameSpace.ToGodot(way) })) return false;
        LastAttacker = person;
        EmitSignal(SignalName.HeroHit, attack.Damage, GameSpace.ToGodot(who.Position));
        return !attack.Grips || hero.Down || hero.Grip(() => Clutches(person), person.Fight.Moves.Number("feed_test_difficulty", 1f), who.LoseGrip);
    }

    private const float Girth = 0.72f, Stout = 1.07f, Bystander = 0.75f;

    bool IBrawlWorld.Sweeps(Brawler who, Attack attack, Dictionary<string, Vector3?> limbs, HashSet<object> touched)
    {
        if (Whose(who) is not { } person) return false;
        var points = new List<Vector3>(2 * limbs.Count);
        foreach (string limb in limbs.Keys.ToArray())
        {
            if (person.Body.Limb(limb) is not { } place) continue;
            var now = GameSpace.ToGodot(place);
            points.Add(now);
            if (limbs[limb] is { } before && before.DistanceSquaredTo(now) > 0.01f) points.Add(0.5f * (now + before));
            _city.Smash(GameSpace.ToGodot(person.Position), GameSpace.ToGodot(limbs[limb] ?? now), place, attack.Radius, attack.Damage, touched);
            limbs[limb] = now;
        }
        bool Touches(Vector3 at, float girth = Girth) => points.Exists(p => p.DistanceSquaredTo(at) < (attack.Radius + girth) * (attack.Radius + girth));
        bool landed = false;
        int aside = _aside;
        object prey = Prey(person);
        foreach (int side in Sides)
        {
            _aside = side;
            if (_hero is not { } hero || touched.Contains(Token) || !Teams.Hostile(who.Team, HeroTeam) || person.Spared.Contains(CarPerson.Hero) ||
                Him is not { Down: false, Aboard: false } struck || !Touches(hero, struck.Bulky ? Stout : Girth)) continue;
            touched.Add(Token);
            if (prey == Token) who.Meets();
            landed |= Lands(person, attack, hero, null);
        }
        _aside = aside;
        foreach (var other in _people)
        {
            if (other == person || !other.Active || other.Hidden || other.State != Step.Fighting || other.Fight.Asleep || other.Fight.Stance == Stance.Eaten ||
                touched.Contains(other) || !Teams.Hostile(who.Team, other.Fight.Team) || person.Spared.Contains(other) || !Touches(other.Nearest(points.FirstOrDefault()))) continue;
            touched.Add(other);
            if (Prey(person) == other) who.Meets();
            landed |= Lands(person, attack, other.Position, other);
        }
        foreach (var walker in _walkers)
        {
            if (!walker.Active || walker.Mood is Mood.Down or Mood.Fed || touched.Contains(walker)) continue;
            if (!points.Exists(p => p.DistanceSquaredTo(walker.Position) < (attack.Radius + Bystander) * (attack.Radius + Bystander))) continue;
            touched.Add(walker);
            walker.Hit();
        }
        return landed;
    }

    private bool Lands(CarPerson person, Attack attack, Vector3 at, CarPerson? victim, int count = 0)
    {
        if (!Hurt(person, attack, at - person.Position, victim, count)) return false;
        if (person.Fight.Move?.Signals.LastOrDefault(s => s.Is("ATTACK_IMPACT_SOUND")) is { } sound)
        {
            FightSound(person.Body, sound.Arg(0), at);
            string surface = victim != null ? ((IMark)victim).Surface : Him?.Impacts?.Surface ?? "DEFAULT";
            FightSound(person.Body, "ATTACK_IMPACT", at, surface: surface, loud: Impacts.Loudness(sound.Arg(1)));
        }
        Flash(person.Body.Moves.Impacts, Impacts.Lands, person.Body.Limb(person.Fight.Limb) ?? GameSpace.ToGodot(at), person.Body.Tag);
        return true;
    }

    private CarPerson? Meant(CarPerson person)
    {
        if (person.Quarry == CarPerson.Hero) return null;
        if (person.Fight.Mind is { Soldier: true }) return Picked(person);
        float nearest = Sight(person.Fight) * Sight(person.Fight);
        if (Teams.Hostile(person.Fight.Team, HeroTeam) && !person.Spared.Contains(CarPerson.Hero) && HeroFoe is { } hero)
            nearest = MathF.Min(nearest, 0.5f * Flat(hero.Position - person.Position));
        return Rival(person, ref nearest);
    }

    private static bool Grazes(Vector3 from, Vector3 way, Vector3 hips, ref float reach)
    {
        var points = Geometry3D.GetClosestPointsBetweenSegments(from, from + way * reach, hips - Vector3.Up * Tall, hips + Vector3.Up * Tall);
        float along = (points[0] - from).Dot(way), apart = points[0].DistanceTo(points[1]);
        if (along < 0f || apart > Wide) return false;
        reach = MathF.Max(0f, along - MathF.Sqrt(Wide * Wide - apart * apart));
        return true;
    }

    private const float Wide = 0.45f, Tall = 0.5f;

    private static Vector3 Skin(Vector3 at, Vector3 hips, Vector3 otherwise)
    {
        var away = at - Geometry3D.GetClosestPointToSegment(at, hips - Vector3.Up * Tall, hips + Vector3.Up * Tall);
        return away.IsZeroApprox() ? otherwise : away.Normalized();
    }

    private GameEffect? Burst(PersonModel body, string name, Vector3 at, Vector3? way = null, float left = 0f)
    {
        if (name != "") Tell(News.Burst, to =>
        {
            to.Write((ushort)body.Tag);
            to.Write(name);
            to.Point(at);
            to.Way(way ?? Vector3.Zero);
            to.Small(left);
        });
        return name != "" && _assets.TryGet($"game://packs/pc/{body.Pack}.PCPACK", out var pack) ? Burst(pack, name, at, way) : null;
    }

    private GameEffect? Burst(Archive.GameEntry pack, string name, Vector3 at, Vector3? way = null)
    {
        if (name == "" || pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(name)) is not { } entry || GameEffect.Create(_assets, entry, quiet: true) is not { } burst) return null;
        AddChild(burst);
        burst.GlobalPosition = at;
        if (way is { } ahead && !ahead.IsZeroApprox())
            burst.GlobalBasis = Basis.LookingAt(GameSpace.ToGodot(ahead), MathF.Abs(ahead.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up);
        return burst;
    }

    private void Notice()
    {
        if (_ours is not { } hero) return;
        foreach (var person in _people)
            if (person is { Active: true, Scripted: false, Marked: false, Body.Role: Cast.Thug } && Nearness(person.Position, hero) < BarRange * BarRange) person.Marked = true;
    }

    private IEnumerable<CarPerson> Noted => _people.Where(p => p is { Active: true, Scripted: false, Marked: true, Hidden: false, Fight: { Finished: false, Stance: not (Stance.Eaten or Stance.Cuffed) } });

    internal IEnumerable<Vector3> Marked => Noted.Select(p => p.Position);

    internal IEnumerable<EnemyBar> Bars() => Noted.Select(Bar);

    internal static EnemyBar Bar(CarPerson person) => new(person.Body.Head, GameSpace.ToGodot(person.Position), person.Fight.Health.Fraction, person.Fight.Webbed, person.Fight.Slept);

    private const float PoleReach = 10f, PoleHeight = 20f;
    private List<WebPoles.Arm> _arms = [];

    public int PoleCount => _arms.Count;
    public Vector3 PolePosition(int pole) => _arms[pole].Tip;

    internal Vector3? Pole(Vector3 from, Vector3 speed)
    {
        Vector3? best = null;
        float nearest = PoleReach * PoleReach;
        foreach (var arm in _arms)
        {
            var point = Geometry3D.GetClosestPointToSegment(from, arm.Tip, arm.Stem);
            float distance = point.DistanceSquaredTo(from);
            if (distance > nearest || speed.Dot(point - from) < 0f || MathF.Abs(point.Y - from.Y) > PoleHeight) continue;
            if (Obstructed(GameSpace.ToGodot(from), GameSpace.ToGodot(point)) || _city.Fallen(arm.Foot)) continue;
            (nearest, best) = (distance, arm.Tip);
        }
        return best;
    }

    internal (IMark? Mark, int Zone) Seek(Vector3 from, Vector3 way, bool beaten)
    {
        IMark? best = null;
        int zone = Unseen;
        float nearest = float.MaxValue;
        way = way.Normalized();
        foreach (var person in _people)
        {
            if (!Foul(person) || person is not IMark { Around: true } mark || (beaten ? person.Fight.Done : person.Fight.Beaten)) continue;
            var gap = mark.Place - from;
            float distance = gap.Length(), along = distance > 0.01f ? gap.Dot(way) / distance : 1f;
            if (person.Fight.Beaten && distance < SightRange) (distance, along, gap) = (0.75f * distance, along + 0.1f, 0.9f * gap);
            int seen = Sighted(gap, distance, along, way);
            if (person == _fixed && distance < AwareRange) seen = Math.Min(seen, 1);
            if (seen < Unseen && Obstructed(GameSpace.ToGodot(from), person.Position)) seen = Unseen;
            if (seen == Unseen && distance < AwareRange) seen = 5;
            if (seen > zone || seen == zone && distance >= nearest || seen == Unseen) continue;
            (best, zone, nearest) = (mark, seen, distance);
        }
        return (best, zone);
    }

    internal void Threats(Vector3 at, float range, List<(Vector3 Place, float Radius)> into)
    {
        foreach (var person in _people)
            if (Foul(person) && person is IMark { Standing: true } mark && mark.Place.DistanceTo(at) < range) into.Add((mark.Place, 1.1f));
    }

    private static int Sighted(Vector3 gap, float distance, float along, Vector3 way)
    {
        if (distance >= SightRange) return Unseen;
        float ahead = gap.Dot(way), aside = (gap - ahead * way).Length();
        float length = (ahead - 0.5f * EllipseLength) / (0.5f * EllipseLength), width = aside / (0.5f * EllipseWidth);
        return length * length + width * width < 1f ? 0 : along > CloseCosine && distance < CloseRange ? 1 :
            along > SightCosine ? 2 : distance < TouchRange ? 3 : distance < ViableRange ? 4 : Unseen;
    }
}
