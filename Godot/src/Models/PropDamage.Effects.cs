using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed partial class PropDamage
{
    private readonly GameEntry? _water;
    private readonly Dictionary<GameEntry, ArrayMesh?> _meshes = [];
    private readonly Dictionary<string, AudioStreamWav?> _sounds = [];

    private ArrayMesh? Model(GameEntry entry)
    {
        if (_meshes.TryGetValue(entry, out var mesh)) return mesh;
        try { mesh = new PcmReader(entry, _assets).ReadMesh(); }
        catch (InvalidDataException e) { GD.PushWarning($"[Destruction] {entry.Name}: {e.Message}"); }
        return _meshes[entry] = mesh;
    }

    private static void Expire(Node node, double seconds)
    {
        node.CreateTween().TweenCallback(Callable.From(node.QueueFree)).SetDelay(seconds);
    }

    private void Sound(Vector3 point, string bank, string name, bool loop = false)
    {
        if (!_sounds.TryGetValue(name, out var clip))
            _sounds[name] = clip = MenuAudio.Read(_assets.Mount, bank, name, loop);
        if (clip == null) return;
        var player = new Story.Speaker { Gain = _volume() };
        _root.AddChild(player);
        player.GlobalPosition = point;
        player.Play(clip, Story.SoundBanks.Of(_assets).About(name));
        Expire(player, loop ? 6 : clip.GetLength() + 0.1);
    }

    private void BreakSound(Prop prop, Vector3 point)
    {
        if (prop.Ward is { Own: true }) return;
        if (_assets.Mount.HashNames.TryGetValue(prop.Sound, out var cue) && cue.StartsWith("BR_"))
        {
            string bank = cue.StartsWith("BR_WOOD") ? "V02_WOLVERINE" : "V12_VENVSCAR";
            Sound(point, bank, cue);
            if (_sounds[cue] != null) return;
        }
        Sound(point, "STREAMS_SFX", "S03_03EF01_SFX_DebriSmall1");
    }

    private readonly Dictionary<ArrayMesh, ArrayMesh> _looseMeshes = [];
    private ArrayMesh LooseMesh(ArrayMesh source)
    {
        if (_looseMeshes.TryGetValue(source, out var cached)) return cached;
        var loose = new ArrayMesh { ResourceName = source.ResourceName };
        for (int i = 0; i < source.GetSurfaceCount(); ++i)
        {
            var name = source.SurfaceGetName(i).ToLowerInvariant();
            if (name.Contains("shadow") || name is "tree gate" or "grass edge") continue;
            using var arrays = source.SurfaceGetArrays(i);
            loose.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            loose.SurfaceSetMaterial(loose.GetSurfaceCount() - 1, source.SurfaceGetMaterial(i));
        }
        return _looseMeshes[source] = loose.GetSurfaceCount() > 0 ? loose : source;
    }

    private void ToppleTree(ArrayMesh mesh, Transform3D pose, Vector3 force)
    {
        var bounds = mesh.GetAabb();
        float half = bounds.Size.Y * 0.44f;
        float speed = MathF.Sqrt(8 / half);
        var center = new Vector3(0, bounds.Position.Y + half, 0);
        var tree = new RigidBody3D
        {
            CollisionLayer = 0, CollisionMask = 1, GravityScale = 2.4f,
            AngularVelocity = Vector3.Up.Cross(force) * speed,
            LinearVelocity = force * (speed * half)
        };
        tree.AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.32f, Height = 2 * half }
        });
        tree.AddChild(new MeshInstance3D { Mesh = mesh, Position = -center });
        _root.AddChild(tree);
        tree.GlobalTransform = pose.TranslatedLocal(center);
        Expire(tree, 3.5);
    }

    private const uint Wrecks = 0x10000;
    private const int MostHeaps = 10, MostPieces = 32;
    private readonly Random _random = new();
    private readonly List<Debris> _heaps = [];
    private readonly Dictionary<GameEntry, Debris.Kit> _kits = [];
    public Action<Debris, GameEntry>? Littered { get; set; }

    private void Litter(GameEntry model, Transform3D pose, Debris.Burst burst)
    {
        if (!_kits.TryGetValue(model, out var kit)) _kits[model] = kit = Debris.KitOf(_assets, model);
        if (kit.Pieces.Count is 0 or > MostPieces) return;
        _heaps.RemoveAll(h => !GodotObject.IsInstanceValid(h) || h.Flying.Count == 0);
        while (_heaps.Count >= MostHeaps || _heaps.Sum(h => h.Flying.Count) + kit.Pieces.Count > MostPieces)
        {
            var first = _heaps.MinBy(h => h.Left)!;
            first.Stop();
            _heaps.Remove(first);
        }
        var heap = Debris.Of(kit, pose, burst, _random);
        heap.Name = Path.GetFileNameWithoutExtension(model.Name);
        _root.AddChild(heap);
        _heaps.Add(heap);
        Littered?.Invoke(heap, model);
    }

    private void SpawnRemains(Prop prop, Transform3D pose, Vector3 force)
    {
        if (prop.Ward?.Wreck is { } wreck || (prop.Source.Flags & Wrecks) != 0 && _debris.TryGetValue(prop.Debris, out wreck))
        {
            Litter(wreck, pose.Orthonormalized(), prop.Source.Burst);
            return;
        }
        if (_variants.TryGetValue(prop.Name, out var entry) && Model(entry) is { } replacement)
        {
            var remains = new MeshInstance3D { Mesh = replacement, Name = Path.GetFileNameWithoutExtension(entry.Name) };
            _root.AddChild(remains);
            remains.GlobalTransform = pose;
            return;
        }
        if (!prop.Ours || prop.Mesh == null) return;
        var mesh = LooseMesh(prop.Mesh);
        if (prop.Name.StartsWith("TREE") && mesh.GetAabb().Size.Y > 4)
        {
            ToppleTree(mesh, pose, force.IsZeroApprox() ? Vector3.Forward : force);
            return;
        }
        var bounds = mesh.GetAabb();
        if (bounds.Size.Length() > 16) return;
        var body = new RigidBody3D
        {
            CollisionLayer = 0, CollisionMask = 1, GravityScale = 2.4f,
            LinearVelocity = force * 5 + Vector3.Up * 3.5f,
            AngularVelocity = Vector3.Up.Cross(force) * 5 + Vector3.Up * 1.4f
        };
        var size = bounds.Size.Clamp(Vector3.One * 0.08f, Vector3.One * 4);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size * 0.8f } });
        body.AddChild(new MeshInstance3D { Mesh = mesh, Position = -bounds.GetCenter() });
        _root.AddChild(body);
        body.GlobalTransform = pose.TranslatedLocal(bounds.GetCenter());
        Expire(body, 3.5);
    }

    private void Burst(Vector3 point, Vector3 direction, bool destroyed)
    {
        var bits = new CpuParticles3D
        {
            Emitting = false, OneShot = true, Explosiveness = 1,
            Amount = destroyed ? 32 : 8, Lifetime = destroyed ? 0.65 : 0.28,
            Mesh = new BoxMesh
            {
                Size = new Vector3(0.065f, 0.035f, 0.085f),
                Material = new StandardMaterial3D { AlbedoColor = new Color("918779") }
            },
            Direction = (direction.Normalized() + Vector3.Up * 1.5f).Normalized(),
            Spread = 70, InitialVelocityMin = 1, InitialVelocityMax = destroyed ? 6 : 3,
            Gravity = Vector3.Down * 17, ScaleAmountMin = 0.35f, ScaleAmountMax = 1.35f,
            AngularVelocityMin = -500, AngularVelocityMax = 500
        };
        _root.AddChild(bits);
        bits.GlobalPosition = point;
        bits.Emitting = true;
        Expire(bits, bits.Lifetime + 0.1);
    }

    private void Hydrant(Vector3 point)
    {
        if (_water == null || Model(_water) is not { } mesh) return;
        var spray = new MeshInstance3D { Mesh = mesh, Name = "HydrantSpray" };
        _root.AddChild(spray);
        spray.GlobalPosition = point;
        var low = new Vector3(1, 0.05f, 1);
        spray.Scale = low;
        var tween = spray.CreateTween();
        tween.TweenProperty(spray, "scale", new Vector3(1, 4, 1), 0.24);
        tween.TweenProperty(spray, "scale", low, 0.5).SetDelay(5.4);
        tween.TweenCallback(Callable.From(spray.QueueFree));
        Sound(point, "V08_ELECTRO_FINALE", "tam_firehydrant_break");
        Sound(point, "STREAMS_SFX", "tam_firehydrant_loop", true);
    }
}
