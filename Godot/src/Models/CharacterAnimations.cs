using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using SpiderBrowser.Archive;

namespace SpiderBrowser.Models;

internal sealed class CharacterAnimations(GameAssets assets, GameMount mount)
{
	public const string Home = "home";
	private sealed record Container(GameEntry Entry, uint[] Rigs);
	private readonly Dictionary<(string, bool, string?), WeakReference<AnimationLibrary>> _cache = new();
	private static readonly ConditionalWeakTable<GameMount, Lazy<Container[]>> All = new();
	private readonly Lazy<Container[]> _catalog = All.GetValue(mount, static source =>
		new Lazy<Container[]>(() => source.Resources.Where(e => e.Type == 1).Select(e => new Container(e, References(e))).ToArray()));

	internal CharacterAnimations Fork() => new(assets, mount);

	internal AnimationLibrary? Prepare(GameEntry model, bool shared, string? extra = null)
	{
		var bind = new PcmReader(model, assets).BindPoses;
		if (bind.Length == 0) return null;
		var rig = CharacterRig.Create(assets, model, bind, out var logical, out _);
		try { return Load(model, rig, logical, bind, shared, extra); }
		finally { rig.Free(); }
	}

	internal sealed class Pending(CharacterAnimations owner, GameEntry model) : IDisposable
	{
		private readonly Task<AnimationLibrary?> _work = Task.Run(() => owner.Fork().Prepare(model, true));

		public void Complete()
		{
			try
			{
				if (_work.GetAwaiter().GetResult() is { } library)
					owner._cache[(model.Path, true, null)] = new(library);
			}
			catch (Exception e) { GD.PushWarning($"Preparing {model.Name}: {e.Message}"); }
		}

		public void Dispose()
		{
			((Task)_work).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
		}
	}

	private static readonly uint[] Heroes = [GameAssets.Hash("ULTIMATE_SPIDERMAN"), GameAssets.Hash("VENOM")];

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

	public AnimationLibrary? Load(GameEntry model, Skeleton3D rig, int[] logical, Transform3D[] bind, bool shared, string? extra = null)
	{
		if (assets.Find(model, 2, model.Hash) is not { } target) return null;
		if (_cache.TryGetValue((model.Path, shared, extra), out var weak) && weak.TryGetTarget(out var found) &&
			GodotObject.IsInstanceValid(found)) return found;

		var containers = _catalog.Value;
		byte[] targetData = target.ReadBytes(16 << 20);
		bool pedestrian = targetData.Length >= 720 && BitConverter.ToUInt32(targetData, 4) == 0x500;
		var reader = new Tracks(rig, logical, bind, targetData);
		var tried = new HashSet<(GameEntry, uint)>();
		bool alone = false;
		void Read(Container container, bool exactOnly)
		{
			var entry = container.Entry;
			bool exact = !pedestrian && extra == null && container.Rigs.Contains(target.Hash);
			byte[]? bytes = null;
			foreach (uint hash in container.Rigs)
			{
				if ((exactOnly || exact) && hash != target.Hash) continue;
				if (extra == "" && !alone && hash != target.Hash && Heroes.Contains(hash)) continue;
				if (!tried.Add((entry, hash))) continue;
				var source = hash == target.Hash ? target : assets.Find(entry, 2, hash);
				if (source == null) continue;
				bytes ??= entry.ReadBytes(64 << 20);
				reader.Decode(bytes, hash, source == target ? null : source.ReadBytes(16 << 20), entry.Path);
			}
		}
		foreach (var c in containers.Where(c => c.Entry.Source == model.Source)) Read(c, false);
		alone = reader.Count == 0;
		foreach (var c in containers.Where(c => alone && c.Entry.Source == model.Source)) Read(c, false);
		foreach (var c in containers.Where(c => c.Entry.Hash == model.Hash && c.Rigs.Contains(target.Hash)))
			Read(c, true);

		foreach (string wanted in extra?.Split(';') ?? [])
		{
			string owner = wanted.Split(':')[0];
			reader.Only = wanted.Length > owner.Length ? wanted[(owner.Length + 1)..] : null;
			foreach (var c in containers.Where(c => Path.GetFileNameWithoutExtension(c.Entry.Source)
						 .Equals(owner, StringComparison.OrdinalIgnoreCase))) Read(c, false);
		}
		reader.Only = null;

		if (shared)
			foreach (var c in containers.Where(c => c.Rigs.Contains(target.Hash))
						 .OrderBy(c => c.Entry.Path, StringComparer.OrdinalIgnoreCase))
				Read(c, true);

		if (reader.Count == 0)
		{
			var related = mount.Resources.Where(e => e.Type == 21 && e.Hash == model.Hash)
				.Select(e => e.Source).ToHashSet();
			foreach (var c in containers.Where(c => related.Contains(c.Entry.Source))
						 .OrderByDescending(c => c.Entry.Size))
			{
				Read(c, false);
				if (reader.Count > 0) break;
			}
		}
		if (reader.Count == 0)
			foreach (var c in containers.Where(c => c.Rigs.Contains(target.Hash))
						 .OrderByDescending(c => c.Entry.Size))
				Read(c, true);

		string name = Path.GetFileNameWithoutExtension(model.Name);
		if (reader.Count == 0 && name.EndsWith("_IGC", StringComparison.OrdinalIgnoreCase))
		{
			uint hash = GameAssets.Hash(name[..^4]);
			foreach (var c in containers.Where(c => c.Rigs.Contains(hash)))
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
		_cache[(model.Path, shared, extra)] = new(library);
		return library;
	}

	internal (string Name, Animation Clip, byte[] Container)? Borrow(GameEntry model, uint clip)
	{
		if (assets.Find(model, 2, model.Hash) is not { } target) return null;
		byte[] mark = BitConverter.GetBytes(clip);
		foreach (var container in _catalog.Value.OrderBy(c => !c.Rigs.Contains(target.Hash)))
		{
			if (container.Rigs.Length == 0) continue;
			byte[] data = container.Entry.ReadBytes(64 << 20);
			if (data.AsSpan().IndexOf(mark) < 0) continue;
			var pcm = new PcmReader(model, assets);
			var rig = CharacterRig.Create(assets, model, pcm.BindPoses, out var logical, out _);
			try
			{
				foreach (uint hash in container.Rigs.OrderBy(r => r != target.Hash))
				{
					if ((hash == target.Hash ? target : assets.Find(container.Entry, 2, hash)) is not { } source) continue;
					var reader = new Tracks(rig, logical, pcm.BindPoses, target.ReadBytes(16 << 20)) { Wanted = clip };
					reader.Decode(data, hash, source == target ? null : source.ReadBytes(16 << 20), container.Entry.Path);
					if (reader.Count == 0) continue;
					var library = reader.Finish();
					string name = library.GetAnimationList().Select(n => n.ToString()).First(n => n != "RESET");
					return (name, library.GetAnimation(name), data);
				}
			}
			finally { rig.Free(); }
		}
		return null;
	}

	internal byte[]? Holder(uint clip, uint rig)
	{
		byte[] mark = BitConverter.GetBytes(clip);
		foreach (var container in _catalog.Value.Where(c => c.Rigs.Contains(rig)))
			if (container.Entry.ReadBytes(64 << 20) is var data && data.AsSpan().IndexOf(mark) >= 0) return data;
		return null;
	}

	internal static void AddSecondaryRig(GameAssets assets, GameEntry container, byte[] data,
		Skeleton3D target, AnimationLibrary library)
	{
		if (data.Length < 128 || BitConverter.ToInt32(data, 12) != 2) return;
		uint hash = BitConverter.ToUInt32(data, 104);
		if (assets.Find(container, 21, hash) is not { } model ||
			assets.Find(model, 2, hash) is not { } skel) return;
		var pcm = new PcmReader(model, assets);
		var source = CharacterRig.Create(assets, model, pcm.BindPoses, out var logical, out _);
		try
		{
			var reader = new Tracks(source, logical, pcm.BindPoses, skel.ReadBytes(16 << 20));
			reader.Decode(data, hash, null, container.Path);
			var clips = reader.Finish();
			foreach (string name in clips.GetAnimationList())
			{
				if (name == "RESET" || library.HasAnimation(name)) continue;
				var original = clips.GetAnimation(name);
				var result = new Animation { ResourceName = name, Length = original.Length,
					Step = original.Step, LoopMode = original.LoopMode };
				RootPath.Copy(original, result);
				for (int i = 0; i < target.GetBoneCount(); i++)
				{
					string bone = target.GetBoneName(i);
					int from = source.FindBone(bone);
					var rest = target.GetBoneRest(i);
					var path = new NodePath($"{target.Name}:{bone}");
					int p = result.AddTrack(Animation.TrackType.Position3D);
					int r = result.AddTrack(Animation.TrackType.Rotation3D);
					result.TrackSetPath(p, path);
					result.TrackSetPath(r, path);
					if (from < 0)
					{
						result.PositionTrackInsertKey(p, 0, rest.Origin);
						result.RotationTrackInsertKey(r, 0, rest.Basis.GetRotationQuaternion());
						continue;
					}
					var reference = source.GetBoneRest(from);
					var offset = rest.Basis.GetRotationQuaternion() * reference.Basis.GetRotationQuaternion().Inverse();
					for (int k = 0; k < original.TrackGetKeyCount(2 * from); k++)
					{
						double time = original.TrackGetKeyTime(2 * from, k);
						var delta = original.TrackGetKeyValue(2 * from, k).AsVector3() - reference.Origin;
						result.PositionTrackInsertKey(p, time, rest.Origin + delta);
					}
					for (int k = 0; k < original.TrackGetKeyCount(2 * from + 1); k++)
					{
						double time = original.TrackGetKeyTime(2 * from + 1, k);
						var rotation = original.TrackGetKeyValue(2 * from + 1, k).AsQuaternion();
						result.RotationTrackInsertKey(r, time, (offset * rotation).Normalized());
					}
				}
				library.AddAnimation(name, result);
			}
		}
		finally { source.Free(); }
	}

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int ClipSink(IntPtr name, int samples, int loop, float fps, IntPtr keys,
			int chainMask, IntPtr curves, IntPtr root, IntPtr eye);

	[DllImport("SpiderNal", CallingConvention = CallingConvention.Cdecl)]
	private static extern int usm_decode_clips_v4(byte[] data, int size, byte[] source, int sourceSize,
		uint hash, byte[] target, int targetSize, int count, int[] logical, int[] parents,
		float[] bind, ClipSink sink);

	private sealed class Tracks
	{
		private readonly AnimationLibrary _library = new();
		private readonly Dictionary<string, (int Frame, Vector3 Origin)> _sequences = new();
		private readonly int[] _logical, _parents;
		private readonly float[] _bind;
		private float[] _keys = [];
		private readonly byte[] _target;
		private readonly NodePath[] _paths;
		private readonly Animation _reset = new() { Length = 0.001f };
		private string _home = "";
		public int Count { get; private set; }
		public string? Only { get; set; }
		public uint? Wanted { get; init; }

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
			_home = path;
			Exception? failure = null;
			int Sink(IntPtr name, int samples, int loop, float fps, IntPtr keys,
			int chainMask, IntPtr curves, IntPtr rootKeys, IntPtr eyeKeys)
			{
				try
				{
					Add(Marshal.PtrToStringUTF8(name) ?? "", samples, loop != 0, fps, keys, sequence,
						chainMask, curves, rootKeys, eyeKeys);
					return 1;
				}
				catch (Exception e) { failure = e; return 0; }
			}
			int status = usm_decode_clips_v4(data, data.Length, source, source.Length, hash, _target,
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
			int chainMask, IntPtr curves, IntPtr rootKeys, IntPtr eyeKeys)
		{
			name = name.Trim().Replace('/', '_').Replace(':', '_').Replace(',', '_')
				.Replace('[', '_').Replace(']', '_').Replace('\\', '_');
			if (name.Length == 0 || name == "RESET") name = $"clip_{Count+1}";
			if (Only != null && !name.Equals(Only, StringComparison.OrdinalIgnoreCase) || Wanted is { } hash && GameAssets.Hash(name) != hash) return;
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
			int count = _logical.Length * stride;
			if (_keys.Length < count) _keys = new float[count];
			var buffer = _keys;
			Marshal.Copy(keys, buffer, 0, count);
			var (first, origin) = _sequences.GetValueOrDefault(name);
			if (sequence != null)
			{
				if (!append)
				{
					int root = Array.IndexOf(_parents, -1);
					int p = root * stride, b = root * 16 + 12;
					origin = new Vector3(buffer[p] - _bind[b], buffer[p+1] - _bind[b+1], buffer[p+2] - _bind[b+2]);
				}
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
			if (rootKeys != IntPtr.Zero && sequence == null) RootPath.Keep(clip, rootKeys, samples, fps, loop);
			if (eyeKeys != IntPtr.Zero && sequence == null) EyePath.Keep(clip, eyeKeys, samples, fps);
			if (append) return;
			clip.SetMeta(Home, _home);
			if (_library.AddAnimation(name, clip) == Error.Ok) ++Count;
		}

		private void AddCurves(Animation clip, bool append, IntPtr curves, int mask, int sourceCount,
			int samples, float fps, int first, Vector3 origin)
		{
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
