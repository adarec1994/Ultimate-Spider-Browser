using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Godot;
using SpiderBrowser.Archive;

namespace SpiderBrowser.Models;

// Catalog only the skeleton references. PCANIM filenames usually identify a
// pack, and one container can hold clips for several unrelated characters.
internal sealed class CharacterAnimations(GameAssets assets, GameMount mount)
{
    private sealed record Container(GameEntry Entry, uint[] Rigs);
    private readonly Dictionary<string, WeakReference<AnimationLibrary>> _cache = new();
    private Container[]? _containers;

    private static uint[] References(GameEntry entry)
    {
        var header = entry.ReadPrefix(64);
        if (header.Length != 64 || BitConverter.ToUInt32(header) != 0x10101) return [];
        int count = BitConverter.ToInt32(header, 12);
        if (count is <= 0 or > 256 || entry.Size < 64 + count * 32) return [];
        var table = entry.ReadPrefix(64 + count * 32);
        return Enumerable.Range(0, count).Select(i => BitConverter.ToUInt32(table, 72 + 32*i))
            .Distinct().ToArray();
    }

    public AnimationLibrary? Load(GameEntry model, Skeleton3D rig, int[] logical, Transform3D[] bind)
    {
        if (assets.Find(model, 2, model.Hash) is not { } target) return null;
        if (_cache.TryGetValue(model.Path, out var weak) && weak.TryGetTarget(out var found) &&
            GodotObject.IsInstanceValid(found)) return found;

        _containers ??= mount.Resources.Where(e => e.Type == 1)
            .Select(e => new Container(e, References(e))).ToArray();
        byte[] targetData = target.ReadBytes(16 << 20);
        bool pedestrian = targetData.Length >= 720 && BitConverter.ToUInt32(targetData, 4) == 0x500;
        var reader = new Tracks(rig, logical, bind, targetData);
        var tried = new HashSet<(GameEntry, uint)>();
        void Read(Container container, bool exactOnly)
        {
            // Prefer exact matches. A costume pack may instead reference a
            // different skeleton, which the C++ component matcher must accept.
            var entry = container.Entry;
            bool exact = !pedestrian && container.Rigs.Contains(target.Hash);
            byte[]? bytes = null;
            foreach (uint hash in container.Rigs)
            {
                if ((exactOnly || exact) && hash != target.Hash) continue;
                if (!tried.Add((entry, hash))) continue;
                var source = hash == target.Hash ? target : assets.Find(entry, 2, hash);
                if (source == null) continue;
                bytes ??= entry.ReadBytes(64 << 20);
                reader.Decode(bytes, hash, source == target ? null : source.ReadBytes(16 << 20), entry.Path);
            }
        }
        foreach (var c in _containers.Where(c => c.Entry.Source == model.Source)) Read(c, false);
        // Viewer packs may supply just one idle clip. Include the actor's
        // namesake gameplay container when it explicitly targets the same
        // skeleton. The local clip wins when both have the same name.
        foreach (var c in _containers.Where(c => c.Entry.Hash == model.Hash && c.Rigs.Contains(target.Hash)))
            Read(c, true);

        // Cutscene packs often place the model without its animation file.
        // Look for a companion pack containing this same PCM, then the rig.
        if (reader.Count == 0)
        {
            var related = mount.Resources.Where(e => e.Type == 21 && e.Hash == model.Hash)
                .Select(e => e.Source).ToHashSet();
            foreach (var c in _containers.Where(c => related.Contains(c.Entry.Source))
                         .OrderByDescending(c => c.Entry.Size))
            {
                Read(c, false);
                if (reader.Count > 0) break;
            }
        }
        if (reader.Count == 0)
            foreach (var c in _containers.Where(c => c.Rigs.Contains(target.Hash))
                         .OrderByDescending(c => c.Entry.Size))
                Read(c, true);

        string name = Path.GetFileNameWithoutExtension(model.Name);
        if (reader.Count == 0 && name.EndsWith("_IGC", StringComparison.OrdinalIgnoreCase))
        {
            // In-game cinematic variants sometimes have a distinct skeleton
            // name but share their base actor's animation components.
            uint hash = GameAssets.Hash(name[..^4]);
            foreach (var c in _containers.Where(c => c.Rigs.Contains(hash)))
            {
                if (assets.Find(c.Entry, 2, hash) is not { } source || !tried.Add((c.Entry, hash))) continue;
                reader.Decode(c.Entry.ReadBytes(64 << 20), hash, source.ReadBytes(16 << 20), c.Entry.Path);
            }
        }
        if (mount.TryGet(model.Path[..model.Path.LastIndexOf('/')], out var pack))
            foreach (var scene in pack.Children.Where(e => e.Type == 26))
                SceneAnimation.Read(scene, target.Hash, (data, sequence) =>
                    reader.Decode(data, target.Hash, null, scene.Path, sequence));
        if (reader.Count == 0) return null;
        var library = reader.Finish();
        _cache[model.Path] = new(library);
        return library;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ClipSink(IntPtr name, int samples, int loop, float fps, IntPtr keys,
            int chainMask, IntPtr curves);

    [DllImport("SpiderNal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_decode_clips_v2(byte[] data, int size, byte[] source, int sourceSize,
        uint hash, byte[] target, int targetSize, int count, int[] logical, int[] parents,
        float[] bind, ClipSink sink);

    private sealed class Tracks
    {
        private readonly AnimationLibrary _library = new();
        private readonly Dictionary<string, (int Frame, Vector3 Origin)> _sequences = new();
        private readonly int[] _logical, _parents;
        private readonly float[] _bind;
        private readonly byte[] _target;
        private readonly NodePath[] _paths;
        private readonly Animation _reset = new() { Length = 0.001f };
        public int Count { get; private set; }

        public Tracks(Skeleton3D rig, int[] logical, Transform3D[] bind, byte[] target)
        {
            _logical = logical;
            _target = target;
            _bind = new float[bind.Length * 16];
            _parents = new int[bind.Length];
            _paths = new NodePath[bind.Length];
            for (int i = 0; i < bind.Length; ++i)
            {
                _parents[i] = rig.GetBoneParent(i);
                _paths[i] = new NodePath($"{rig.Name}:{rig.GetBoneName(i)}");
                for (int column = 0; column < 4; ++column)
                {
                    var v = bind[i][column];
                    int at = i * 16 + column * 4;
                    _bind[at] = v.X;
                    _bind[at+1] = v.Y;
                    _bind[at+2] = v.Z;
                }
                _bind[i*16+15] = 1;
                var rest = rig.GetBoneRest(i);
                _reset.PositionTrackInsertKey(Track(_reset, i, Animation.TrackType.Position3D), 0, rest.Origin);
                _reset.RotationTrackInsertKey(Track(_reset, i, Animation.TrackType.Rotation3D), 0,
                    rest.Basis.GetRotationQuaternion());
            }
        }

        public void Decode(byte[] data, uint hash, byte[]? source, string path, string? sequence = null)
        {
            source ??= _target;
            Exception? failure = null;
            int Sink(IntPtr name, int samples, int loop, float fps, IntPtr keys,
            int chainMask, IntPtr curves)
            {
                try
                {
                    Add(Marshal.PtrToStringUTF8(name) ?? "", samples, loop != 0, fps, keys, sequence,
                        chainMask, curves);
                    return 1;
                }
                catch (Exception e) { failure = e; return 0; }
            }
            int status = usm_decode_clips_v2(data, data.Length, source, source.Length, hash, _target,
                _target.Length, _logical.Length, _logical, _parents, _bind, Sink);
            if (failure != null) throw new InvalidDataException($"Cannot create tracks for {path}", failure);
            if (status < 0) GD.PushWarning($"Cannot decode {path}");
        }

        private int Track(Animation clip, int bone, Animation.TrackType type)
        {
            int index = clip.AddTrack(type);
            clip.TrackSetPath(index, _paths[bone]);
            return index;
        }

        private void Add(string name, int samples, bool loop, float fps, IntPtr keys, string? sequence,
            int chainMask, IntPtr curves)
        {
            name = name.Trim().Replace('/', '_').Replace(':', '_').Replace(',', '_')
                .Replace('[', '_').Replace(']', '_').Replace('\\', '_');
            if (name.Length == 0 || name == "RESET") name = $"clip_{Count+1}";
            int stride = samples * 7;
            if (sequence != null) name = $"{sequence} - {name}";
            bool append = _library.HasAnimation(name);
            if (append && sequence == null) return;
            var clip = append ? _library.GetAnimation(name) : new Animation
            {
                ResourceName = name,
                Step = 1 / fps,
                LoopMode = loop && sequence == null ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None
            };
            var buffer = new float[_logical.Length * stride];
            Marshal.Copy(keys, buffer, 0, buffer.Length);
            var (first, origin) = _sequences.GetValueOrDefault(name);
            if (sequence != null)
            {
                // Cinematics use world-space roots. Anchor the first frame
                // at the drop point and retain the actor's movement from it.
                if (!append)
                {
                    int root = Array.IndexOf(_parents, -1);
                    int p = root * stride, b = root * 16 + 12;
                    origin = new Vector3(buffer[p] - _bind[b], buffer[p+1] - _bind[b+1], buffer[p+2] - _bind[b+2]);
                }
                // Some scene blocks include a key on the next block boundary
                // (61 keys for two seconds). Reuse that time on the next block.
                if (loop) --samples;
                int overlap = samples > fps && samples % (int)fps == 1 ? 1 : 0;
                _sequences[name] = (first + samples - overlap, origin);
            }
            clip.Length = Math.Max(1, first + samples - 1) / fps;
            for (int bone = 0; bone < _logical.Length; ++bone)
            {
                int start = bone * stride;
                Vector3 offset = _parents[bone] < 0 ? origin : Vector3.Zero;
                int position = append ? bone*2 : Track(clip, bone, Animation.TrackType.Position3D);
                int rotation = append ? bone*2+1 : Track(clip, bone, Animation.TrackType.Rotation3D);
                // Skip interior keys on constant channels. This also resets
                // any leftover pose when switching between unrelated clips.
                for (int t = 0; t < samples; ++t)
                {
                    int p = start + t * 7;
                    bool endpoint = t == 0 || t == samples - 1;
                    if (endpoint || !Same(buffer, p, 3))
                        clip.PositionTrackInsertKey(position, (first+t) / fps,
                            GameSpace.ToGodot(new Vector3(buffer[p], buffer[p+1], buffer[p+2]) - offset));
                    if (endpoint || !Same(buffer, p+3, 4))
                        clip.RotationTrackInsertKey(rotation, (first+t) / fps,
                            GameSpace.ToGodot(new Quaternion(buffer[p+3], buffer[p+4], buffer[p+5], buffer[p+6])));
                }
            }
            if (chainMask != 0)
                AddCurves(clip, append, curves, chainMask, stride / 7, samples, fps, first, origin);
            if (!append && _library.AddAnimation(name, clip) == Error.Ok) ++Count;
        }

        private void AddCurves(Animation clip, bool append, IntPtr curves, int mask, int sourceCount,
            int samples, float fps, int first, Vector3 origin)
        {
            // The five channels each have a profile and six control points.
            // Use ordinary continuous tracks so editor seeks and blending
            // affect the procedural surfaces at the same time as the bones.
            bool addReset = !_library.HasMeta(SymbioteChain.MaskKey);
            if (addReset) _library.SetMeta(SymbioteChain.MaskKey, mask);
            var values = new float[sourceCount * 3];
            int nextTrack = 2 * _logical.Length;
            for (int chain = 0; chain < SymbioteChain.Names.Length; ++chain)
            {
                if ((mask & (1 << chain)) == 0) continue;
                for (int slot = 0; slot < SymbioteChain.Properties.Length; ++slot)
                {
                    int channel = chain * SymbioteChain.Properties.Length + slot;
                    Marshal.Copy(curves + channel * values.Length * sizeof(float), values, 0, values.Length);
                    int track = append ? nextTrack : clip.AddTrack(Animation.TrackType.Value);
                    ++nextTrack;
                    if (!append)
                    {
                        var path = new NodePath($"Skeleton3D/{SymbioteChain.Names[chain]}:{SymbioteChain.Properties[slot]}");
                        clip.TrackSetPath(track, path);
                        if (addReset)
                        {
                            int reset = _reset.AddTrack(Animation.TrackType.Value);
                            _reset.TrackSetPath(reset, path);
                            _reset.TrackInsertKey(reset, 0, Vector3.Zero);
                        }
                    }
                    for (int t = 0; t < samples; ++t)
                    {
                        int p = t * 3;
                        if (t > 0 && t + 1 < samples && Same(values, p, 3, 3)) continue;
                        var value = new Vector3(values[p], values[p+1], values[p+2]);
                        // Slot zero carries profile parameters. Only the six points are spatial.
                        if (slot != 0) value = GameSpace.ToGodot(value - origin);
                        clip.TrackInsertKey(track, (first + t) / fps, value);
                    }
                }
            }
        }

        private static bool Same(float[] data, int index, int size, int step = 7)
        {
            for (int i = index; i < index + size; ++i)
                if (Math.Abs(data[i] - data[i-step]) > 1e-6f ||
                    Math.Abs(data[i] - data[i+step]) > 1e-6f) return false;
            return true;
        }

        public AnimationLibrary Finish()
        {
            _library.AddAnimation("RESET", _reset);
            return _library;
        }
    }
}
