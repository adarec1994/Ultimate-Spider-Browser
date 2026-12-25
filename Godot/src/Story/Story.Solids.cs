using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const uint Tag = 0x7ACE5BAD;
    private const float Least = 7.5f;

    private sealed record Matter(ConcavePolygonShape3D? Shape, uint Layers, WorldIndex.DamageSource? Damage, GameEntry? Wreck, bool Heavy);

    private readonly Dictionary<GameEntry, Matter> _matters = [];

    private Matter MatterOf(GameEntry says)
    {
        const uint Solid = 2, Seen = 0x10, SeenThrough = 0x100, Slippery = 0x8000, Collision = 24, Weighty = 0x800000, HasWreck = 0x10000, Nothing = 0x40000;
        if (_matters.TryGetValue(says, out var known)) return known;
        byte[] data = says.ReadBytes(1 << 20);
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        float Real(int at) => BitConverter.ToSingle(data, at);
        ConcavePolygonShape3D? shape = null;
        uint layers = 0, shootThrough = GameAssets.Hash("SHOOT_THRU");
        int parts = 0;
        bool heavy = false;
        WorldIndex.DamageSource? damage = null;
        GameEntry? wreck = null;
        var home = HomeOf(says);
        var meshes = new HashSet<uint>();
        for (int at = 0; at <= data.Length - 8; at += 4)
        {
            if (at <= data.Length - 16 && Word(at) == Tag && Word(at + 8) == 0xCDCD0100 && (Word(at + 12) & Solid) != 0 && layers == 0)
                layers = BoxWorld.Fixture | BoxWorld.Made | ((Word(at + 12) & Seen) == 0 ? 0 : (Word(at + 12) & SeenThrough) != 0 ? BoxWorld.SeeThrough : BoxWorld.Camera);
            if (Word(at + 4) == Collision && Word(at) > 0xFFFF && home?.Children.FirstOrDefault(e => e.Type == Collision && e.Hash == Word(at)) is { } mesh && meshes.Add(mesh.Hash))
            {
                parts++;
                shape ??= CityWorld.ReadCollision(mesh.ReadBytes(16 << 20));
            }
            if (at >= 4 && Word(at) == Tag && Word(at - 4) == 0x6BADF00D && Word(at + 4) == 0) heavy = at + 16 <= data.Length && (Word(at + 12) & Weighty) != 0;
            int start = at - 388;
            if (Word(at) != shootThrough || start < 0 || start + 520 > data.Length || damage != null) continue;
            uint flags = Word(start + 504);
            float points = Real(start + 508);
            if (!(points > 0f) || (flags & Nothing) != 0) continue;
            damage = new WorldIndex.DamageSource(-1, points, Real(start + 468), 0, 0, flags, 0, Debris.Burst.Read(data, start));
            if ((flags & HasWreck) != 0) wreck = _assets.Find(says, 21, Word(start + 216));
        }
        if (layers != 0 && Word(16) == Tag && (Word(24) & Slippery) != 0) layers |= BoxWorld.Smooth;
        return _matters[says] = new Matter(parts == 1 ? shape : null, layers, damage, wreck, heavy || parts == 1 && shape != null && Volume(shape) >= Least);

        static float Volume(ConcavePolygonShape3D shape)
        {
            var points = shape.GetFaces();
            var box = new Aabb(points[0], Vector3.Zero);
            foreach (var point in points) box = box.Expand(point);
            return box.Volume;
        }
    }

    private const string SolidPart = "Solid";

    private StoryEntity Solidify(StoryEntity made, GameEntry says, ScriptModule? owner)
    {
        if (made.Body is not { } body || MatterOf(says) is not { } matter || matter.Shape == null && matter.Damage == null) return made;
        StaticBody3D? hull = null;
        if (matter is { Shape: { } shape, Layers: not 0 })
        {
            hull = new StaticBody3D { Name = SolidPart, CollisionLayer = matter.Layers, CollisionMask = 0 };
            hull.AddChild(new CollisionShape3D { Shape = shape });
            body.AddChild(hull);
        }
        if (matter.Damage is not { } damage) return made;
        if (_city.Guard(made.Name, body, hull, damage, matter.Wreck) is not { } ward) return made;
        float points = ward.Points;
        var thing = new StoryWard { Name = made.Name, File = made.File, Owner = owner, Body = body, Ward = ward, Heavy = matter.Heavy };
        ward.Told = what =>
        {
            if (Echoes)
            {
                float lost = points - ward.Points;
                points = ward.Points;
                if (what == "DAMAGED" && _echoed.FirstOrDefault(e => e.Value.Entity == thing) is { Value: not null, Key: var id }) _city.Wound(id, lost);
                return;
            }
            _machine.Raise("entity::" + what, thing);
            const uint Removed = 0x20000;
            if (what != "DESTROYED") return;
            Noise(thing.Groups(_assets)?.Find("EXPLODE"), thing.Place, 1f);
            if ((damage.Flags & Removed) != 0) thing.Until = _now;
        };
        return thing;
    }

    private static void Firm(StoryEntity thing, bool on)
    {
        if (thing is StoryPerson or StoryHero or StoryCar || !thing.Valid || thing.Body!.GetNodeOrNull<StaticBody3D>(SolidPart) is not { } hull) return;
        if (!hull.HasMeta("solid")) hull.SetMeta("solid", hull.CollisionLayer);
        hull.CollisionLayer = on ? hull.GetMeta("solid").AsUInt32() : 0;
    }

    private static void Slick(StoryEntity thing, bool on)
    {
        if (!thing.Valid || thing.Body!.GetNodeOrNull<StaticBody3D>(SolidPart) is not { } hull) return;
        uint Turned(uint layer) => on ? layer | BoxWorld.Smooth : layer & ~BoxWorld.Smooth;
        if (hull.HasMeta("solid")) hull.SetMeta("solid", Turned(hull.GetMeta("solid").AsUInt32()));
        if (hull.CollisionLayer != 0) hull.CollisionLayer = Turned(hull.CollisionLayer);
    }

    private void Hang(StoryEntity thing, StoryEntity? on, bool stay)
    {
        thing.Attach(on, _things, stay);
        if (on is null or StoryPerson or StoryHero || on is StoryMember { Whole: StoryPerson or StoryHero }) Firm(thing, on == null);
    }

    private sealed class Heap(Debris pieces, StoryEntity thing)
    {
        public Debris Pieces => pieces;
        public StoryEntity Thing => thing;
        public readonly HashSet<StoryPerson> Hit = [];
        public float Quiet;
    }

    private readonly List<Heap> _heaps = [];

    internal void Litter(Debris pieces, GameEntry model) => _heaps.Add(new Heap(pieces, new StoryEntity
    {
        Name = System.IO.Path.GetFileNameWithoutExtension(model.Name), File = System.IO.Path.GetFileNameWithoutExtension(model.Name), Body = pieces
    }));

    private void AdvanceHeaps(float step)
    {
        _heaps.RemoveAll(h => !h.Thing.Valid || h.Pieces.Flying.Count == 0);
        foreach (var heap in _heaps)
        {
            heap.Quiet -= step;
            foreach (var piece in heap.Pieces.Flying)
            {
                var (at, speed) = (GameSpace.ToGodot(piece.GlobalPosition), GameSpace.ToGodot(piece.LinearVelocity));
                if (piece.GetContactCount() > 0) Clank(heap.Thing, at, speed.Length(), ref heap.Quiet);
                foreach (var person in People)
                    if (Touches(piece, person.Person.Nearest(at)) && heap.Hit.Add(person)) Collides(heap.Thing, person, speed);
                if (Touches(piece, _hero.Place)) CollidesWithHero(heap.Thing);
            }
        }
    }

    private void Clank(StoryEntity thing, Vector3 at, float speed, ref float quiet)
    {
        const float Soft = 5f, Loud = 20f, Pause = 0.3f;
        float volume = Math.Min(1f, (speed - Soft) / (Loud - Soft));
        if (volume <= 0f || quiet > 0f || thing.Groups(_assets)?.Foley("PHYSICS_IMPACT", "DEFAULT") is not { } group) return;
        quiet = Pause;
        Noise(group, at, volume);
    }

    private void Noise(SoundTable.Group? group, Vector3 at, float volume)
    {
        if (group?.Pick(_random.NextSingle()) is not { } choice) return;
        var sound = Sound(_assets.Mount.HashNames.GetValueOrDefault(choice.Sample, ""), null);
        sound.Place = at;
        Start(sound, 0f);
        sound.Volume = volume;
    }

    private static void Bruise(StoryEntity thing, float speed)
    {
        const float Soft = 5f, Harder = 2f;
        if (thing is StoryWard { Valid: true, Heavy: true, Ward: { Points: > 0f } ward } && (int)((speed - Soft) * Harder) is > 0 and var points) ward.Suffer(points);
    }
}
