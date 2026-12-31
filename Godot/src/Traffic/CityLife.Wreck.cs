using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const float Upward = 10f, Scatter = 10f, MostSpin = 20f, FlyTime = 5f, RestTime = 0.5f, RestSpeed = 0.1225f, FadeTime = 2f;
    private const float BlastRadius = 6f, BlastDamage = 15f, LightTime = 2.1f;
    private static readonly PhysicsMaterial Scrap = new() { Friction = 2f };

    private sealed class Wreck(Node3D heap)
    {
        public readonly Node3D Heap = heap;
        public readonly List<RigidBody3D> Pieces = [];
        public readonly HashSet<object> Hit = [];
        public GameEffect? Fire;
        public Node3D? Glow;
        public Vector3? Spot;
        public readonly List<ShaderMaterial> Paint = [];
        public float Time, Rest;
        public bool Settled;
    }

    private readonly List<Wreck> _wrecks = [];
    private readonly Dictionary<string, GameEntry?> _effects = [];
    private List<(ArrayMesh Mesh, Transform3D Pose)> _wreckage = [];
    private float _burn;
    public int Wrecks => _wrecks.Count;

    private GameEntry? Effects(string name)
    {
        if (!_effects.TryGetValue(name, out var entry))
            _effects[name] = entry = _assets.TryGet("game://packs/pc/CITY_ARENA.PCPACK", out var pack)
                ? pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(name)) : null;
        return entry;
    }

    private GameEffect? Effect(string name) => GameEffect.Create(_assets, Effects(name));

    private float Swing(float size) => (2f * _random.NextSingle() - 1f) * size;

    private void Explode(Ride ride)
    {
        Tell(News.Explode, to => to.Write((ushort)ride.Tag));
        var (car, view) = ride;
        var pose = view.GlobalTransform;
        Raise("A_CAR_HAS_EXPLODED", ride, car.Position);
        ReportDanger(pose.Origin);

        var heap = new Node3D { Name = "Wreckage" };
        AddChild(heap);
        var wreck = new Wreck(heap) { Spot = ride.Spot };
        foreach (var (mesh, part) in _wreckage)
        {
            var bounds = mesh.GetAabb();
            var piece = new RigidBody3D
            {
                CollisionLayer = 0, CollisionMask = 1, Mass = Math.Max(5f, bounds.Volume * 60f), PhysicsMaterialOverride = Scrap,
                LinearDamp = 0f, AngularDamp = 0f, LinearDampMode = RigidBody3D.DampMode.Replace, AngularDampMode = RigidBody3D.DampMode.Replace
            };
            piece.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = bounds.Size.Clamp(Vector3.One * 0.1f, Vector3.One * 6f) * 0.85f } });
            piece.AddChild(new MeshInstance3D { Mesh = mesh, Position = -bounds.GetCenter() });
            heap.AddChild(piece);
            piece.GlobalTransform = pose * part * new Transform3D(Basis.Identity, bounds.GetCenter());
            piece.LinearVelocity = new Vector3(Swing(Scatter), Upward + Swing(Scatter), Swing(Scatter));
            piece.AngularVelocity = new Vector3(Swing(Scatter), Swing(Scatter), Swing(Scatter)).LimitLength(MostSpin);
            wreck.Pieces.Add(piece);
        }
        var middle = pose.Origin + Vector3.Up * 0.5f;
        if ((wreck.Fire = Effect("fx_explo_groundmed")) != null)
        {
            AddChild(wreck.Fire);
            wreck.Fire.GlobalPosition = middle;
        }
        AddChild(wreck.Glow = new Node3D { Name = "Glow" });
        LampHolder.Hang(wreck.Glow, Effects("fx_explo_light"));
        wreck.Glow.GlobalPosition = middle;
        _wrecks.Add(wreck);

        var centre = car.Position + Vector3.Up * 0.5f;
        Withdraw(ride);
        if (wreck.Spot is { } kept) _taken.Add(kept);
        view.Show(car, 0f, false);
        view.Sounds?.Shot("EXPLODE", _gain, true);
        Blast(centre, BlastRadius, BlastDamage);
    }

    internal void Blast(Vector3 at, float radius, float damage, float inner = 0f, bool alone = false, bool spares = false)
    {
        bool Near(Vector3 place) => at.DistanceSquaredTo(place) is var apart && apart <= radius * radius && apart >= inner * inner;
        if (Mirrored)
        {
            _city.Shake(GameSpace.ToGodot(at), inner, radius, damage);
            return;
        }
        if (!spares)
            EachSide(() =>
            {
                if (Him is not { } hero || _hero is not { } target || !Near(target)) return;
                hero.Sounds?.Say("PAIN", "2", "1");
                if (hero.Suffer(new Blow(damage, Harm.Blast, GameSpace.ToGodot(target - at), "Wounded_Upper_Big", Radius: radius)))
                    EmitSignal(SignalName.HeroHit, damage, GameSpace.ToGodot(at));
            });
        if (alone) return;
        Knock(at, radius);
        _city.Shake(GameSpace.ToGodot(at), inner, radius, damage);
        foreach (var person in _people)
            if (person.Active && Near(person.Nearest(at)))
                person.Hit(new Blow(damage, Harm.Blast, person.Position - at, "Wounded_Upper_Big", Radius: radius));
        foreach (var other in _cars.ToArray())
            if (other.Car is { Active: true, Disabled: false } && Near(other.Car.Position))
                Hurt(other, (int)damage, other.Car.Position);
    }

    private void Knock(Vector3 at, float radius)
    {
        foreach (var walker in _walkers)
            if (walker.Active && at.DistanceSquaredTo(walker.Position) <= radius * radius) walker.Hit(Away(walker, at, 8f));
    }

    private void AdvanceWrecks(float dt)
    {
        for (int i = _wrecks.Count - 1; i >= 0; --i)
        {
            var wreck = _wrecks[i];
            wreck.Time += dt;
            if (wreck.Glow is { } glow)
            {
                foreach (var lamp in glow.GetChildren().OfType<LampHolder>())
                {
                    float share = Math.Min(1f, dt / Math.Max(dt, LightTime - wreck.Time + dt));
                    lamp.Range = (Mathf.Lerp(lamp.Range.Near, 0.01f, share), Mathf.Lerp(lamp.Range.Far, 0.01f, share));
                }
                if (wreck.Time >= LightTime)
                {
                    glow.QueueFree();
                    wreck.Glow = null;
                }
            }
            if (wreck.Settled)
            {
                float gone = (wreck.Time - wreck.Rest) / FadeTime;
                foreach (var paint in wreck.Paint) paint.SetShaderParameter("opacity", Math.Clamp(1f - gone, 0f, 1f));
                if (gone < 1f) continue;
                if (wreck.Spot is { } freed) _taken.Remove(freed);
                wreck.Heap.QueueFree();
                _wrecks.RemoveAt(i);
                continue;
            }
            bool still = wreck.Pieces.All(p => p.LinearVelocity.LengthSquared() + p.AngularVelocity.LengthSquared() <= RestSpeed);
            wreck.Rest = still ? wreck.Rest + dt : 0f;
            foreach (var piece in wreck.Pieces) Collide(wreck, piece);
            if (wreck.Rest < RestTime && wreck.Time < FlyTime) continue;
            wreck.Settled = true;
            wreck.Rest = wreck.Time;
            foreach (var piece in wreck.Pieces)
            {
                piece.Freeze = true;
                foreach (var child in piece.GetChildren())
                    if (child is MeshInstance3D shape)
                        for (int k = 0; k < shape.Mesh.GetSurfaceCount(); ++k)
                            if (shape.Mesh.SurfaceGetMaterial(k) is ShaderMaterial solid)
                            {
                                var paint = Debris.Fading(solid);
                                shape.SetSurfaceOverrideMaterial(k, paint);
                                wreck.Paint.Add(paint);
                            }
            }
            if (IsInstanceValid(wreck.Fire)) wreck.Fire.QueueFree();
            wreck.Glow?.QueueFree();
            (wreck.Fire, wreck.Glow) = (null, null);
        }
    }

    private void Collide(Wreck wreck, RigidBody3D piece)
    {
        if (Mirrored || piece.LinearVelocity.LengthSquared() < 1f) return;
        var box = ((BoxShape3D)piece.GetChild<CollisionShape3D>(0).Shape).Size * 0.5f + Vector3.One * 0.35f;
        var inverse = piece.GlobalTransform.AffineInverse();
        bool Touches(Vector3 at)
        {
            var local = (inverse * at).Abs();
            return local.X < box.X && local.Y < box.Y && local.Z < box.Z;
        }
        EachSide(() =>
        {
            if (Him is { } hero && _hero is { } spot && Touches(GameSpace.ToGodot(spot)) && wreck.Hit.Add(hero) &&
                hero.Suffer(new Blow(10f, Harm.Directed, piece.LinearVelocity, "Enter_Prop_Physics"), piece.LinearVelocity.LimitLength(10f)))
                EmitSignal(SignalName.HeroHit, 10f, piece.GlobalPosition);
        });
        foreach (var walker in _walkers)
            if (walker.Active && Touches(GameSpace.ToGodot(walker.Position)) && wreck.Hit.Add(walker)) walker.Ram(5f, GameSpace.ToGodot(piece.LinearVelocity));
        foreach (var person in _people)
            if (person.Active && !person.InsideCar && Touches(GameSpace.ToGodot(person.Position)) && wreck.Hit.Add(person))
                person.Hit(new Blow(person.Body.Role == Cast.Thug ? 20f : 5f, Harm.Directed, GameSpace.ToGodot(piece.LinearVelocity), "Wounded_Upper_Big"));
    }

    private void AdvanceFires(float dt)
    {
        if ((_burn -= dt) > 0f) return;
        EachSide(() =>
        {
            if (_hero is not { } hero || Him is not { } body) return;
            var at = GameSpace.ToGodot(hero);
            foreach (var ride in _cars)
            {
                if (!ride.Car.Active || ride.View.Fire is not { } fire || fire.DistanceSquaredTo(at) > 1f) continue;
                _burn = 0.1f;
                body.Suffer(new Blow(1f, Harm.Plain, Vector3.Zero));
                return;
            }
        });
    }
}
