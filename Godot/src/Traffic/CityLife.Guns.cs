using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private sealed class Trigger
    {
        public required CarPerson By { get; init; }
        public required Arm Gun { get; init; }
        public required int Number { get; init; }
        public required Attack Attack;
        public float? Wait;
        public float Rest;
        public bool Runs;
        public GameEffect? Flash;
        public Speaker? Noise;
    }

    private sealed class Bullet
    {
        public required CarPerson By { get; init; }
        public required Arm Gun { get; init; }
        public required Attack Attack { get; init; }
        public required Vector3 Way { get; init; }
        public BulletLine? Line;
        public Vector3 Start, Place;
        public float Left;
        public int Still = 2;
    }

    internal Action<CarPerson, Arm, GunMoment, object?, Vector3, Vector3>? Shows { get; set; }
    private readonly List<Trigger> _triggers = [];
    private readonly List<Bullet> _bullets = [];
    private readonly List<(BulletLine Line, float Left)> _beams = [];
    public int Bullets => _bullets.Count;

    bool IBrawlWorld.Fires(Brawler who, Attack attack)
    {
        if (Whose(who) is not { } person) return false;
        bool landed = false;
        foreach (int number in attack.Arms)
        {
            if (number >= person.Body.Arms.Length) continue;
            if (person.Body.Arms[number] is { Gun: true } gun) landed |= Pull(person, attack, gun, number);
            else Launch(person, attack, person.Body.Arms[number], number);
        }
        return landed;
    }

    private bool Pull(CarPerson gunman, Attack attack, Arm gun, int number)
    {
        if (_triggers.Find(t => t.By == gunman && t.Number == number) is not { } trigger) _triggers.Add(trigger = new Trigger { By = gunman, Gun = gun, Number = number, Attack = attack });
        trigger.Attack = attack;
        if (trigger.Wait != null) return false;
        if (gun.Delay <= 0f) return Shoot(trigger);
        trigger.Wait = gun.Delay;
        return false;
    }

    private void AdvanceGuns(float dt)
    {
        AdvanceHeroShots(dt);
        for (int i = _triggers.Count - 1; i >= 0; --i)
        {
            var trigger = _triggers[i];
            var fight = trigger.By.Fight;
            if (!trigger.By.Active || fight.Stance != Stance.Striking || fight.Blow is not { } attack || Array.IndexOf(attack.Arms, trigger.Number) < 0)
            {
                if (trigger.Runs) Ceases(trigger);
                _triggers.RemoveAt(i);
                continue;
            }
            trigger.Rest -= dt;
            Carry(trigger.Noise, trigger.By.Body, trigger.Number);
            _aside = trigger.By.Aside;
            if (trigger.Wait is { } wait)
            {
                trigger.Wait = wait - dt;
                if (trigger.Wait > 0f) continue;
                trigger.Wait = null;
                Shoot(trigger);
            }
            else if (trigger.Runs && trigger.Rest <= 0f) Pull(trigger.By, trigger.Attack, trigger.Gun, trigger.Number);
        }
        _aside = 0;
        for (int i = _beams.Count - 1; i >= 0; --i)
        {
            _beams[i] = _beams[i] with { Left = _beams[i].Left - dt };
            if (_beams[i].Left > 0f) continue;
            _beams[i].Line.QueueFree();
            _beams.RemoveAt(i);
        }
        for (int i = _bullets.Count - 1; i >= 0; --i)
            if (Travels(_bullets[i], dt)) _aside = 0;
            else
            {
                _aside = 0;
                _bullets[i].Line?.QueueFree();
                _bullets.RemoveAt(i);
            }
    }

    private const string Firing = "FIRE";

    private static void Carry(Speaker? noise, PersonModel body, int arm)
    {
        if (noise != null && IsInstanceValid(noise) && body.Muzzle(arm) is { } muzzle) noise.GlobalPosition = muzzle;
    }

    private bool Shoot(Trigger trigger)
    {
        var (gunman, gun, attack) = (trigger.By, trigger.Gun, trigger.Attack);
        var fight = gunman.Fight;
        var muzzle = GameSpace.ToGodot(gunman.Body.Muzzle(trigger.Number) ?? GameSpace.ToGodot(fight.Position + fight.Forward * 0.75f + Vector3.Up * 0.42f));
        var barrel = gunman.Body.Barrel(trigger.Number) is { } along ? GameSpace.ToGodot(along) : fight.Forward;
        var way = barrel;
        if (((IBrawlWorld)this).FoeOf(fight) is { } foe && (foe.Position - muzzle).Normalized() is var straight &&
            (!gun.Pointed || gun.Give > 0f && straight.Dot(barrel) > MathF.Cos(gun.Give))) way = straight;
        trigger.Rest = gun.Refire;
        if (gun.Rounds > 0 && gunman.Fired.GetValueOrDefault(trigger.Number) >= gun.Rounds)
        {
            gunman.Fired[trigger.Number] = 0;
            FightSound(gunman.Body, "RELOAD", muzzle, gun);
            return false;
        }
        gunman.Fired[trigger.Number] = gunman.Fired.GetValueOrDefault(trigger.Number) + 1;
        if (!trigger.Runs) Begins(trigger, muzzle, barrel);
        trigger.Runs = gun.Automatic;
        bool landed = false;
        _volley.Clear();
        for (int i = 0; i < gun.Pellets; ++i)
        {
            var stray = way;
            if (gun.Spread > 0f)
            {
                var across = way.Cross(MathF.Abs(way.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
                stray = way.Rotated(across, (2f * _random.NextSingle() - 1f) * gun.Spread * 0.5f).Rotated(way, _random.NextSingle() * MathF.Tau).Normalized();
            }
            var line = gun.Streak is { } streak && Flat(muzzle - _eye) < 40000f ? new BulletLine(streak, streak.Art == "" ? null : _assets.ResolveTexture(gun.Item, streak.Art)) : null;
            if (line != null) AddChild(line);
            if (gun.Flying)
            {
                Trace(gunman, trigger.Number, muzzle, muzzle + stray * gun.Range);
                var bullet = new Bullet { By = gunman, Gun = gun, Attack = attack, Way = stray, Line = line, Start = muzzle, Place = muzzle, Left = gun.Range };
                Draw(bullet);
                _bullets.Add(bullet);
                continue;
            }
            var struck = Meets(gunman, muzzle, stray, gun.Range);
            Trace(gunman, trigger.Number, muzzle, struck.At);
            line?.Draw(null, GameSpace.ToGodot(muzzle), GameSpace.ToGodot(struck.At));
            if (line != null) _beams.Add((line, gun.Streak!.Value.Stays));
            if (gun.Automatic || gun.Pellets == 1 || struck.Wall || !struck.Hero && struck.Victim == null) landed |= Lands(gunman, gun, attack, stray, struck);
            else _volley.Add((struck, stray));
        }
        foreach (var volley in _volley.GroupBy(s => (s.Hit.Victim, s.Hit.Hero ? s.Hit.Aside : 0))) landed |= Lands(gunman, gun, attack, volley.Last().Way, [.. volley.Select(v => v.Hit)]);
        return landed;
    }

    private readonly List<(Hit Hit, Vector3 Way)> _volley = [];

    private readonly record struct Hit(Vector3 At, Vector3 Normal, bool Hero, CarPerson? Victim, bool Wall, int Aside);

    private Hit Meets(CarPerson gunman, Vector3 from, Vector3 way, float reach)
    {
        var wall = Blocked(from, from + way * reach, gunman.InsideCar ? gunman.Ride?.View : null);
        if (wall is { } there) reach = (there.Point - from).Dot(way);
        CarPerson? hit = null;
        Vector3? body = null;
        bool hero = false;
        int aside = _aside, struck = _aside;
        if (Meant(gunman) == null)
            foreach (int side in Sides)
            {
                _aside = side;
                if (Teams.Hostile(gunman.Fight.Team, HeroTeam) && _hero is { } him && Him is { Down: false } && Grazes(from, way, him, ref reach)) (hero, struck, body) = (true, side, him);
            }
        _aside = aside;
        foreach (var other in _people)
        {
            if (other == gunman || !other.Active || other.State != Step.Fighting || other.Hidden || other.Fight.Asleep || !other.Fight.Standing ||
                !Teams.Hostile(gunman.Fight.Team, other.Fight.Team) || !Grazes(from, way, other.Position, ref reach)) continue;
            (hit, hero, body) = (other, false, other.Position);
        }
        var at = from + way * reach;
        return new Hit(at, body is { } hips ? Skin(at, hips, -way) : wall?.Normal ?? -way, hero, hit, wall != null && body == null, struck);
    }

    private bool Lands(CarPerson gunman, Arm gun, Attack attack, Vector3 way, params Hit[] hits)
    {
        var struck = hits[^1];
        float damage = gun.Damage * hits.Length;
        var blow = new Blow(damage, Harm.Shot, way, attack.Reaction, attack.Dodge, attack.Radius);
        if (struck.Wall)
        {
            _city.Smash(GameSpace.ToGodot(struck.At), GameSpace.ToGodot(struck.At), GameSpace.ToGodot(struck.At), 0.1f, gun.Damage, []);
            Show(gunman, gun, GunMoment.Glances, null, struck.At, struck.Normal);
            FightSound(gunman.Body, "RICOCHET", struck.At, gun);
            return false;
        }
        if (struck.Hero) _aside = struck.Aside;
        if (struck.Hero ? !Him!.Suffer(blow with { Way = GameSpace.ToGodot(way) }) : struck.Victim?.Hit(blow, attack.Name) != true) return false;
        foreach (var hit in hits) Show(gunman, gun, GunMoment.Strikes, hit.Hero ? CarPerson.Hero : hit.Victim, hit.At, hit.Normal);
        if (!struck.Hero) return true;
        LastAttacker = gunman;
        FightSound(gunman.Body, Him is Player.Venom ? "bullet_hit_venom" : "bullet_hit_spidey", _hero!.Value, gun);
        EmitSignal(SignalName.HeroHit, damage, GameSpace.ToGodot(gunman.Position));
        return true;
    }

    private bool Travels(Bullet bullet, float dt)
    {
        _aside = bullet.By.Aside;
        if (bullet.Still > 0)
        {
            bullet.Still--;
            return true;
        }
        var (gun, streak) = (bullet.Gun, bullet.Gun.Streak ?? new Streak(Colors.White, 0.1f, 0.5f, 50f, 0f, 0f));
        float step = streak.Speed * dt;
        bullet.Left -= step;
        var struck = Meets(bullet.By, bullet.Place, bullet.Way, step + streak.Length);
        if (struck.Wall || struck.Hero || struck.Victim != null)
        {
            Lands(bullet.By, gun, bullet.Attack, bullet.Way, struck);
            return false;
        }
        bullet.Place += bullet.Way * step;
        Draw(bullet);
        return bullet.Left > 0f && bullet.Place.DistanceSquaredTo(_eye) < 90000f;
    }

    private static void Draw(Bullet bullet)
    {
        if (bullet.Line == null || bullet.Gun.Streak is not { } streak) return;
        var from = bullet.Place - bullet.Way * MathF.Min(streak.Trail, bullet.Place.DistanceTo(bullet.Start));
        bullet.Line.Draw(GameSpace.ToGodot(from), GameSpace.ToGodot(bullet.Place), GameSpace.ToGodot(bullet.Place + bullet.Way * streak.Length));
    }

    private void Begins(Trigger trigger, Vector3 muzzle, Vector3 barrel)
    {
        var (gunman, gun) = (trigger.By, trigger.Gun);
        trigger.Noise = FightSound(gunman.Body, Firing, muzzle, gun, runs: gun.Automatic);
        Shows?.Invoke(gunman, gun, GunMoment.Fires, null, muzzle, barrel);
        if (Burst(gunman.Body, gun.Flash.Name, GameSpace.ToGodot(muzzle), barrel, gun.Automatic ? 0.6f : gun.Flash.Time) is not { } flash) return;
        if (gunman.Body.Holding(gun) is { } model)
        {
            RemoveChild(flash);
            model.AddChild(flash);
            flash.Transform = new Transform3D(Basis.Identity, GameSpace.ToGodot(gun.FlashPlace));
        }
        if (gun.Automatic) (trigger.Flash, flash.Kept) = (flash, true);
        else flash.Left = gun.Flash.Time;
    }

    private void Ceases(Trigger trigger)
    {
        trigger.Runs = false;
        if (trigger.Flash is { } flash && IsInstanceValid(flash)) flash.QueueFree();
        if (trigger.Noise is { } noise && IsInstanceValid(noise)) noise.Stop();
        FightSound(trigger.By.Body, Firing, trigger.By.Position, trigger.Gun, loud: 0f);
        (trigger.Flash, trigger.Noise) = (null, null);
        Shows?.Invoke(trigger.By, trigger.Gun, GunMoment.Stops, null, Vector3.Zero, Vector3.Zero);
    }

    private void Show(CarPerson gunman, Arm gun, GunMoment moment, object? victim, Vector3 at, Vector3 way)
    {
        Shows?.Invoke(gunman, gun, moment, victim, at, way);
        var (name, time) = moment == GunMoment.Glances ? gun.Glance : gun.Struck;
        if (Burst(gunman.Body, name, GameSpace.ToGodot(at), way, time) is { } effect) effect.Left = time;
    }
}
