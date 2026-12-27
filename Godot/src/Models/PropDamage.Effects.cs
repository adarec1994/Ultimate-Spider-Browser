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
        if (clip != null) Ring(point, clip, Story.SoundBanks.Of(_assets).About(name), 1f, loop);
    }

    private void Ring(Vector3 point, AudioStreamWav clip, Story.Tone tone, float pitch, bool loop = false)
    {
        var player = new Story.Speaker { Gain = _volume(), Once = !loop };
        _root.AddChild(player);
        player.GlobalPosition = point;
        player.Play(clip, tone, pitch);
        if (loop) Expire(player, 6);
    }

    private Player.SoundTable? _table;

    private void BreakSound(Prop prop, Vector3 point)
    {
        if (prop.Ward is { Own: true } || prop.Source.Sound == 0) return;
        _table ??= new Player.SoundTable(_assets, ["CITY_ARENA", "STREAMS_SFX"]);
        if (_table.Sample(prop.Source.Sound) is not { Wave: { } clip, Tone: var tone }) return;
        Ring(point, clip, tone, tone.Pitch * (1f + (2f * _random.NextSingle() - 1f) * prop.Source.Variation));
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

    private void SpawnRemains(Prop prop, Transform3D pose)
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
        }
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
