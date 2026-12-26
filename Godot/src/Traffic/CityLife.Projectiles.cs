using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    internal sealed class Shot
    {
        public required Arm Arm { get; init; }
        public required CarPerson By { get; init; }
        public required Attack Attack { get; init; }
        public required Node3D Look { get; init; }
        public CarPerson? Target { get; init; }
        public Missile What => Arm.Missile!;
        public Vector3 Place, Speed, Goal;
        public Vector3 Stray { get; init; }
        public float Time, Life;
        public bool Gone;
        public int Aside;
        public int Tag { get; init; }
    }

    private const float MostLead = 0.75f, Thick = 0.25f;
    private readonly List<Shot> _shots = [];
    public int Shots => _shots.Count;

    private void Launch(CarPerson thrower, Attack attack, Arm arm, int number)
    {
        if (arm.Missile is not { } what || ((IBrawlWorld)this).FoeOf(thrower.Fight) is not { } foe) return;
        var from = GameSpace.ToGodot(thrower.Body.Muzzle(number) ?? GameSpace.ToGodot(thrower.Position + thrower.Forward));
        FightSound(thrower.Body, "THROW", from, arm);
        if (what.Flash != "") Burst(thrower.Body, what.Flash, GameSpace.ToGodot(from), thrower.Forward);
        var stray = Astray(what.Stray);
        var goal = Ahead(from, foe, what.Speed, what.Lead, stray);
        var look = Seen(thrower.Body, what.Look, arm.Name);
        AddChild(look);
        look.GlobalPosition = GameSpace.ToGodot(from);
        Hum(look, thrower.Body, arm);
        var shot = new Shot
        {
            Arm = arm, By = thrower, Attack = attack, Look = look, Target = thrower.Quarry as CarPerson ?? Meant(thrower), Place = from, Speed = what.Aim(from, goal), Goal = goal, Stray = stray,
            Life = what.Life + Swing(what.LifeStray), Aside = _aside, Tag = ++_tags
        };
        _shots.Add(shot);
        Turn(shot);
        thrower.Launched?.Invoke(shot);
    }

    private Vector3 Astray(float most)
    {
        var way = new Vector3(Swing(1f), Swing(1f), Swing(1f));
        return most > 0f && !way.IsZeroApprox() ? way.Normalized() * (_random.NextSingle() * most) : Vector3.Zero;
    }

    private Vector3 Ahead(Vector3 from, in Foe foe, float speed, float lead, Vector3 stray)
    {
        const float Weight = 9.81f, Deep = 2f;
        var at = foe.Position;
        if (lead > 0f)
        {
            float time = MathF.Min(MostLead, from.DistanceTo(at) / MathF.Max(speed, 0.1f));
            var soon = at + foe.Speed * time + 0.5f * Weight * time * time * Vector3.Down;
            soon.Y = foe.Stature + MathF.Max(soon.Y, MathF.Min(at.Y, Floor(at) ?? at.Y - Deep));
            at = at.Lerp(soon, lead);
        }
        return at + stray;
    }

    private Node3D Seen(PersonModel body, string look, string own)
    {
        var root = new Node3D { Name = "Shot" };
        string name = look != "" ? look : own;
        if (name == "" || !_assets.TryGet($"game://packs/pc/{body.Pack}.PCPACK", out var pack)) return root;
        uint hash = GameAssets.Hash(name);
        if (pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == hash) is { } mesh) root.AddChild(_assets.Build(mesh, out _));
        else if (look != "" && GameEffect.Create(_assets, _assets.Find(pack.Children[0], 4, hash)) is { } effect)
        {
            effect.Kept = true;
            root.AddChild(effect);
        }
        return root;
    }

    private void Hum(Node3D look, PersonModel body, Arm arm)
    {
        if (FightBank(body, arm).Pick(GameAssets.Hash("GRENADE_LOOP"), _random) is not { } sound) return;
        var speaker = new Speaker { Name = "Hum", Gain = _gain };
        look.AddChild(speaker);
        speaker.Play(sound.Wave, sound.Tone, sound.Pitch);
    }

    private static void Turn(Shot shot)
    {
        shot.Look.GlobalPosition = GameSpace.ToGodot(shot.Place);
        var way = GameSpace.ToGodot(shot.Speed);
        if (way.LengthSquared() > 1e-4f) shot.Look.GlobalBasis = Basis.LookingAt(way, MathF.Abs(way.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up);
    }

    private void AdvanceShots(float dt)
    {
        for (int i = _shots.Count - 1; i >= 0; --i)
        {
            var shot = _shots[i];
            if (!shot.Gone) Fly(shot, dt);
            _aside = 0;
            if (!shot.Gone) continue;
            shot.Look.QueueFree();
            _shots.RemoveAt(i);
        }
    }

    private void Fly(Shot shot, float dt)
    {
        var what = shot.What;
        _aside = Array.IndexOf(Sides, shot.Aside) >= 0 ? shot.Aside : 0;
        shot.Time += dt;
        Foe? meant = shot.Target is { } marked ? marked.Active ? Seen(marked) : null : Him is { Down: false } ? HeroFoe : null;
        Vector3? hips = meant?.Position;
        if (what.Flags.HasFlag(Manner.Driven))
        {
            float speed = shot.Speed.Length();
            var goal = what.Flags.HasFlag(Manner.Follows) ? meant is { } him ? Ahead(shot.Place, him, speed, what.Lead, shot.Stray) : null :
                what.Flags.HasFlag(Manner.Placed) ? shot.Goal : (Vector3?)null;
            if (shot.Time >= what.ThrustAfter && what.Thrust > 0f) speed += what.Thrust * dt;
            var way = shot.Speed.Normalized();
            if (goal is { } there && shot.Time >= what.SteerAfter && (there - shot.Place) is var gap && gap.Length() > speed * dt)
            {
                float angle = way.AngleTo(gap), most = what.Steering < 0f ? MathF.PI : what.Turn * dt;
                if (angle > 1e-3f) way = angle <= most ? gap.Normalized() : way.Slerp(gap.Normalized(), most / angle).Normalized();
            }
            shot.Speed = way * speed;
        }
        else shot.Speed += Vector3.Down * 9.8f * what.Weight * dt;
        var before = shot.Place;
        var next = before + shot.Speed * dt;
        bool armed = shot.Time >= what.Arming;
        if (armed && Touched(shot, before, next, hips) is var (victim, hero, at))
        {
            GoOff(shot, at, victim, hero);
            return;
        }
        if (Blocked(before, next) is var (point, normal))
        {
            if (what.Flags.HasFlag(Manner.Bounces) || what.Flags.HasFlag(Manner.Bounds))
            {
                var into = normal * shot.Speed.Dot(normal);
                shot.Speed = (shot.Speed - into) * what.Rub - into * what.Bounce;
                shot.Place = point + normal * 0.05f;
                Turn(shot);
                return;
            }
            GoOff(shot, point + normal * 0.05f, null, false);
            return;
        }
        shot.Place = next;
        Turn(shot);
        if (shot.Time < shot.Life && shot.Place.DistanceSquaredTo(shot.By.Position) < 40000f) return;
        if (what.Flags.HasFlag(Manner.Ends) && what.Radius > 0f) GoOff(shot, shot.Place, null, false);
        else shot.Gone = true;
    }

    private (CarPerson? Victim, bool Hero, Vector3 At)? Touched(Shot shot, Vector3 from, Vector3 to, Vector3? meant)
    {
        var what = shot.What;
        float reach = what.Flags.HasFlag(Manner.Wary) ? what.Near : 0f;
        if (reach > 0f && meant is { } hips && Geometry3D.GetClosestPointToSegment(hips, from, to) is var near && near.DistanceTo(hips) <= reach) return (shot.Target, shot.Target == null, near);
        if (!what.Flags.HasFlag(Manner.Struck)) return null;
        bool Runs(Vector3 body, float wide, out Vector3 at)
        {
            var points = Geometry3D.GetClosestPointsBetweenSegments(from, to, body - Vector3.Up * 0.5f, body + Vector3.Up * 0.5f);
            at = points[0];
            return points[0].DistanceTo(points[1]) <= wide + Thick;
        }
        Vector3 spot;
        int aside = _aside;
        foreach (int side in Sides)
        {
            _aside = side;
            if (_hero is { } he && Him is { Down: false } && Teams.Hostile(shot.By.Fight.Team, HeroTeam) && Runs(he, 0.45f, out spot))
            {
                shot.Aside = side;
                return (null, true, spot);
            }
        }
        _aside = aside;
        foreach (var other in _people)
            if (other != shot.By && other.Active && !other.Hidden && !other.InsideCar && other.Fight.Standing && !other.Fight.Asleep && Teams.Hostile(shot.By.Fight.Team, other.Fight.Team) &&
                Runs(other.Position, 0.5f, out spot)) return (other, false, spot);
        return null;
    }

    private (Vector3 Point, Vector3 Normal)? Blocked(Vector3 from, Vector3 to, CollisionObject3D? own = null)
    {
        if (!_city.BuildCollision) return null;
        (_ray.From, _ray.To) = (GameSpace.ToGodot(from), GameSpace.ToGodot(to));
        if (own != null) _ray.Exclude = [own.GetRid()];
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        if (own != null) _ray.Exclude = [];
        return hit.Count == 0 ? null : (GameSpace.ToGodot(hit["position"].AsVector3()), GameSpace.ToGodot(hit["normal"].AsVector3()));
    }

    private void GoOff(Shot shot, Vector3 at, CarPerson? victim, bool hero)
    {
        var (what, by, attack) = (shot.What, shot.By, shot.Attack);
        shot.Gone = true;
        shot.Place = at;
        Turn(shot);
        if (what.Burst != "") Burst(by.Body, what.Burst, GameSpace.ToGodot(at));
        FightSound(by.Body, "EXPLODE", at, shot.Arm);
        var kind = what.Flags.HasFlag(Manner.Blast) ? Harm.Blast : Harm.Directed;
        Blow Of(Vector3 place, bool direct)
        {
            var way = place - at;
            if (way.LengthSquared() < 0.01f) way = shot.Speed;
            return new Blow(what.Damage * (direct ? what.Direct : 1f), kind, way, attack.Reaction, attack.Dodge, what.Radius);
        }
        EachSide(() =>
        {
            bool direct = hero && _aside == shot.Aside;
            if (_hero is not { } he || Him is not { } him || !Teams.Hostile(by.Fight.Team, HeroTeam) || !direct && he.DistanceTo(at) > what.Radius) return;
            var blow = Of(he, direct);
            if (!him.Suffer(blow with { Way = GameSpace.ToGodot(blow.Way) })) return;
            LastAttacker = by;
            EmitSignal(SignalName.HeroHit, blow.Amount, GameSpace.ToGodot(at));
        });
        foreach (var other in _people.ToArray())
            if (other != by && other.Active && (other == victim || other.Position.DistanceTo(at) <= what.Radius && Teams.Hostile(by.Fight.Team, other.Fight.Team))) other.Hit(Of(other.Position, other == victim), attack.Name);
        if (what.Radius > 0f && what.Damage > 0f)
        {
            Knock(at, what.Radius);
            foreach (var ride in _cars.ToArray())
                if (ride.Car is { Active: true, Disabled: false } && at.DistanceTo(ride.Car.Position) <= what.Radius) Hurt(ride, (int)what.Damage, ride.Car.Position);
        }
        by.WentOff?.Invoke(shot, hero ? CarPerson.Hero : victim);
    }
}
