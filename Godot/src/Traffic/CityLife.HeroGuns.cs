using Godot;
using SpiderBrowser.Archive;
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
    private sealed class Tracer
    {
        public required Arm Gun { get; init; }
        public required GameEntry Home { get; init; }
        public required Vector3 Way { get; init; }
        public required Blow Blow { get; init; }
        public required Streak Streak { get; init; }
        public float Blast;
        public bool Passes, Feigned;
        public BulletLine? Line;
        public Vector3 Start, Place;
        public float Left;
        public int Lingers;
    }

    private sealed class Target(CityLife life, Ride ride) : IMark
    {
        public Ride Ride => ride;
        public Vector3 Place => ride.View.GlobalTransform * ride.View.Bounds.GetCenter();
        public Vector3 Ahead => GameSpace.ToGodot(ride.Car.Forward);
        public bool Around => ride.Car is { Active: true, Disabled: false } && !ride.Invulnerable;
        public bool Standing => Around;
        public bool Alive => Around;
        public string Surface => "DEFAULT";
        public bool Expects(in Blow blow, float soon) => false;
        public bool Struck(in Blow blow)
        {
            if (Around) life.Hurt(ride, (int)(Dent * blow.Amount), ride.Car.Position, true);
            return Around;
        }
        public void Hang(Vector3 from, float length, Material? web) { }
    }

    private const float Dent = 4f;
    private readonly PhysicsRayQueryParameters3D _shotRay = new() { CollisionMask = BoxWorld.Solid | BoxWorld.Fixture };
    private readonly List<Tracer> _fired = [];
    public int HeroShots => _fired.Count;

    internal Vector3 Drift(IMark mark) => mark switch
    {
        Target { Ride.Car: var car } => GameSpace.ToGodot(car.Forward * car.Speed),
        CarPerson person => GameSpace.ToGodot(person.Fight.Speed),
        _ => Vector3.Zero
    };

    private (Vector3 Point, Vector3 Normal, Ride? Car)? Meets(Vector3 from, Vector3 to, bool passes)
    {
        if (passes) return Blocked(from, to) is { } wall ? (wall.Point, wall.Normal, null) : null;
        if (!_city.BuildCollision) return null;
        (_shotRay.From, _shotRay.To) = (GameSpace.ToGodot(from), GameSpace.ToGodot(to));
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(_shotRay);
        if (hit.Count == 0) return null;
        var view = hit["collider"].As<GodotObject>() as CarView;
        return (GameSpace.ToGodot(hit["position"].AsVector3()), GameSpace.ToGodot(hit["normal"].AsVector3()), view == null ? null : _cars.Find(r => r.View == view));
    }

    internal bool Rumbles(Vector3 place, float near)
    {
        var at = GameSpace.ToGodot(place);
        foreach (var ride in _cars)
            if (ride is { Combat.Fought: true, Car: { Active: true, Disabled: false } } && ride.Car.Position.DistanceTo(at) < near + 1.5f) return true;
        return false;
    }

    internal IMark? InSight(Vector3 from, Vector3 look, float reach, IMark? last = null)
    {
        const float Widest = 0.35f, Beside = 8f, Loyal = 0.2f, Further = 1.6f;
        IMark? best = null;
        float most = float.NegativeInfinity;
        foreach (var ride in _cars)
        {
            if (ride.Combat is not { Fought: true } || (ride.Target ??= new Target(this, ride)) is not { Around: true } mark) continue;
            var gap = mark.Place - from;
            float far = gap.Length(), along = far > 0.01f ? gap.Dot(look) / far : 1f;
            if (far > reach * Further || along < Widest) continue;
            float score = along - 0.6f * far / (reach * Further) + (mark == last ? Loyal : 0f);
            if (score <= most || Obstructed(GameSpace.ToGodot(from), GameSpace.ToGodot(mark.Place))) continue;
            (best, most) = (mark, score);
        }
        foreach (var person in _people)
        {
            if (!Foul(person) || person is not IMark { Standing: true, Alive: true } mark || person.Fight.Beaten) continue;
            var gap = mark.Place - from;
            float far = gap.Length(), along = far > 0.01f ? gap.Dot(look) / far : 1f;
            if (far > reach || along < (far < Beside ? -0.3f : Widest)) continue;
            float score = along - 0.6f * far / reach + (mark == last ? Loyal : 0f);
            if (score <= most || Obstructed(GameSpace.ToGodot(from), person.Position + Vector3.Up * 0.3f)) continue;
            (best, most) = (mark, score);
        }
        return best;
    }

    internal IMark? Vehicle(Vector3 from, Vector3 look, float reach)
    {
        const float Across = 0.16f, Upright = 0.75f;
        IMark? best = null;
        float nearest = reach;
        var level = new Vector3(look.X, 0f, look.Z).Normalized();
        foreach (var ride in _cars)
        {
            if (!ride.Car.Active || (ride.Target ??= new Target(this, ride)) is not { Around: true } mark) continue;
            var gap = mark.Place - from;
            var flat = new Vector3(gap.X, 0f, gap.Z);
            float far = gap.Length(), ahead = flat.Dot(level);
            if (far >= nearest || ahead < 1f || (flat - level * ahead).Length() > MathF.Max(1f, Across * ahead) || MathF.Abs(gap.Y / far - look.Y) > Upright) continue;
            (best, nearest) = (mark, far);
        }
        return best;
    }

    internal void HeroFires(Arm gun, GameEntry home, Node3D? holder, Vector3 muzzle, Vector3 way, in Blow blow, float blast, IMark? mark, float? feigned = null, bool quiet = false)
    {
        var streak = gun.Streak ?? new Streak(Colors.Transparent, 0.001f, 0.5f, 80f, 0f, 0f);
        if (blast > 0f) streak = streak with { Width = streak.Width * (1.5f + blast), Length = streak.Length * 1.6f };
        var shot = new Tracer
        {
            Gun = gun, Home = home, Way = GameSpace.ToGodot(way).Normalized(), Blow = blow, Blast = blast, Passes = mark is CarPerson, Feigned = feigned != null, Streak = streak, Start = GameSpace.ToGodot(muzzle), Place = GameSpace.ToGodot(muzzle),
            Left = feigned ?? MathF.Min(gun.Range, 150f), Line = new BulletLine(streak, streak.Art == "" ? null : _assets.ResolveTexture(gun.Item, streak.Art))
        };
        AddChild(shot.Line);
        _fired.Add(shot);
        if (quiet) return;
        GunSound(gun, "FIRE", shot.Start);
        if (Burst(home, gun.Flash.Name, muzzle, shot.Way) is not { } flash) return;
        flash.Left = gun.Flash.Time;
        flash.ProcessMode = ProcessModeEnum.Pausable;
        if (holder == null) return;
        RemoveChild(flash);
        holder.AddChild(flash);
        flash.Transform = new Transform3D(Basis.Identity, GameSpace.ToGodot(gun.FlashPlace));
    }

    private Speaker? GunSound(Arm gun, string group, Vector3 at)
    {
        string key = "hero/" + gun.Name;
        if (!_fightSounds.TryGetValue(key, out var bank))
        {
            _fightSounds[key] = bank = new SoundBank(_assets, "CITY_ARENA", "STREAMS_SFX");
            bank.Read(gun.Item.ReadBytes(1 << 20));
        }
        return bank.Pick(group, _random, false) is { } sound ? Emit(sound, at) : null;
    }

    private void AdvanceHeroShots(float dt)
    {
        for (int i = _fired.Count - 1; i >= 0; --i)
        {
            var shot = _fired[i];
            if (shot.Lingers > 0)
            {
                if (--shot.Lingers > 0) continue;
                shot.Line?.QueueFree();
                _fired.RemoveAt(i);
                continue;
            }
            if (Flies(shot, dt) || shot.Lingers > 0) continue;
            shot.Line?.QueueFree();
            _fired.RemoveAt(i);
        }
    }

    private bool Flies(Tracer shot, float dt)
    {
        float reach = shot.Streak.Speed * dt;
        var wall = Meets(shot.Place, shot.Place + shot.Way * (reach + shot.Streak.Length), shot.Passes);
        float free = wall is { } there ? (there.Point - shot.Place).Dot(shot.Way) : reach + shot.Streak.Length;
        CarPerson? victim = null;
        foreach (var other in _people)
            if (other is IMark { Around: true } && !other.InsideCar && !other.Fight.Beaten && Foul(other) && Grazes(shot.Place, shot.Way, other.Position, ref free)) victim = other;
        if (victim == null && wall == null)
        {
            shot.Place += shot.Way * reach;
            shot.Left -= reach;
            var from = shot.Place - shot.Way * MathF.Min(shot.Streak.Trail, shot.Place.DistanceTo(shot.Start));
            shot.Line?.Draw(GameSpace.ToGodot(from), GameSpace.ToGodot(shot.Place), GameSpace.ToGodot(shot.Place + shot.Way * shot.Streak.Length));
            return shot.Left > 0f;
        }
        var at = shot.Place + shot.Way * free;
        if (shot.Place == shot.Start && free > 0.2f)
        {
            shot.Line?.Draw(null, GameSpace.ToGodot(shot.Start), GameSpace.ToGodot(at));
            shot.Lingers = 3;
        }
        if (shot.Feigned)
        {
            if (victim == null) GunSound(shot.Gun, "RICOCHET", at);
        }
        else if (victim != null) ((IMark)victim).Struck(shot.Blow with { Count = Blow.Next() });
        else
        {
            var place = GameSpace.ToGodot(at);
            if (wall?.Car is { } car) Hurt(car, (int)(Dent * shot.Blow.Amount), at, true);
            else _city.Smash(place, place, place, 0.1f, shot.Blow.Amount);
            GunSound(shot.Gun, "RICOCHET", at);
        }
        var (name, time) = victim != null ? shot.Gun.Struck : shot.Gun.Glance;
        if (Burst(shot.Home, name, GameSpace.ToGodot(at), victim != null ? Skin(at, victim.Position, -shot.Way) : wall?.Normal ?? -shot.Way) is { } effect) effect.Left = time;
        if (shot.Blast > 0f) Bursts(shot, at, victim, wall?.Car);
        return false;
    }

    private void Bursts(Tracer shot, Vector3 at, CarPerson? victim, Ride? car)
    {
        const float Share = 0.6f;
        float harm = Share * shot.Blow.Amount;
        Burst(shot.Home, "FX_SABLE_CHRGBLAST", GameSpace.ToGodot(at), -shot.Way);
        if (shot.Feigned) return;
        Knock(at, 0.5f * shot.Blast);
        _city.Shake(GameSpace.ToGodot(at), 0f, shot.Blast, harm);
        foreach (var other in _people.ToArray())
            if (other != victim && other is IMark { Around: true } mark && Foul(other) && other.Nearest(at).DistanceTo(at) <= shot.Blast)
                mark.Struck(shot.Blow with { Amount = harm, Way = GameSpace.ToGodot(other.Position - at), Reaction = "Knock_Down_Blow", Count = Blow.Next() });
        foreach (var ride in _cars.ToArray())
            if (ride != car && ride.Car is { Active: true, Disabled: false } && at.DistanceTo(ride.Car.Position) <= shot.Blast + 1.5f) Hurt(ride, (int)(Dent * harm), ride.Car.Position);
    }
}
