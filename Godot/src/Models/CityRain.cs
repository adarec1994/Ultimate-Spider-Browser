using Godot;
using SpiderBrowser.Archive;
using System;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed class CityRain
{
	private const int Side = 19, Drops = 6, Flakes = 11, Width = Side * Side;
	private const float Cell = 2.25f, NoFloor = -10000f;
	private static readonly StringName AmountSlot = "amount", WindSlot = "wind", LightSlot = "light";

	private sealed class Field(MultiMeshInstance3D node, MultiMesh instances, ShaderMaterial material, int each)
	{
		public readonly MultiMesh Instances = instances;
		public readonly int Each = each;
		private float _amount = -1f;

		public void Leave()
		{
			node.Name = "Gone";
			node.QueueFree();
		}

		public void Set(float amount, Vector2 wind, Vector3 light)
		{
			node.Visible = amount > 0f;
			if (amount <= 0f) return;
			if (amount != _amount) material.SetShaderParameter(AmountSlot, _amount = amount);
			material.SetShaderParameter(WindSlot, wind);
			material.SetShaderParameter(LightSlot, light);
		}
	}

	private readonly Node3D _root;
	private readonly GameAssets _assets;
	private readonly Shader _shader = GD.Load<Shader>("res://src/World/Rain.gdshader");
	private readonly GameEntry[] _entries;
	private readonly byte[] _data;
	private readonly Field? _drops, _splashes;
	private readonly Texture2D?[] _pictures;
	private Field? _puddles;
	private CityPuddles? _pools;
	private Field? _flakes;
	private Vector2I? _center;

	public bool Visible
	{
		get => _root.Visible;
		set => _root.Visible = value;
	}

	private Texture2D? Picture(string name) => _entries.FirstOrDefault(e => e.Type == 6 && e.Hash == GameAssets.Hash(name)) is { } entry ? _assets.Texture(entry) : null;

	internal CityRain(Node3D root, GameAssets assets)
	{
		(_root, _assets) = (root, assets);
		string[] pools = ["fx_rainpuddle01", "fx_rainpuddle02", "fx_rainpuddle03", "fx_rainpuddle04"];
		var wanted = pools.Concat(["fx_rainfall", "fx_rainsplash"]).Select(GameAssets.Hash).ToHashSet();
		_entries = [.. assets.Resources.Where(e => e.Type is 4 or 6 && wanted.Contains(e.Hash))];
		_data = _entries.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash("fx_rainfall"))?.ReadPrefix(1840) ?? [];
		if (Picture("fx_rainfall") is { } streak) _drops = Lay("Rainfall", 0, Drops, 10, streak);
		else GD.PushWarning("[NYC] Missing FX_RAINFALL in the mounted packs. Rain effects are unavailable.");
		if (Picture("fx_rainsplash") is { } spray) _splashes = Lay("Splashes", 1, 1, 9, spray);
		_pictures = Array.ConvertAll(pools, Picture);
	}

	private float Sample(int at, float fallback)
	{
		if (_data.Length < 1840 || BitConverter.ToInt32(_data, 372) != 2) return fallback;
		float v = Mathf.Abs(BitConverter.ToSingle(_data, at));
		return float.IsFinite(v) && v > 0 && v <= 100 ? v : fallback;
	}

	private Field Lay(string name, int kind, int each, int priority, params Texture2D?[] pictures) => Lay(name, kind, each, priority, Width, 20f, pictures);

	private Field Lay(string name, int kind, int each, int priority, int cells, float reach, Texture2D?[] pictures)
	{
		var material = new ShaderMaterial { Shader = _shader, ResourceName = name, RenderPriority = priority };
		string[] slots = ["sprite", "second", "third", "fourth"];
		for (int i = 0; i < pictures.Length; ++i)
			if (pictures[i] is { } picture) material.SetShaderParameter(slots[i], picture);
		material.SetShaderParameter("kind", kind);
		material.SetShaderParameter("reach", reach);
		material.SetShaderParameter("speed", new Vector2(Sample(1828, 20), Sample(1796, 30)));
		material.SetShaderParameter("min_size", new Vector2(Sample(1088, 0.01f), Sample(1092, 2)));
		material.SetShaderParameter("max_size", new Vector2(Sample(1200, 0.03f), Sample(1204, 5)));
		var instances = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = new QuadMesh { Material = material }, InstanceCount = cells * each
		};
		for (int i = 0; i < instances.InstanceCount; ++i) instances.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(0f, NoFloor, 0f)));
		var node = new MultiMeshInstance3D
		{
			Name = name, Multimesh = instances, IgnoreOcclusionCulling = true, Visible = false, SortingOffset = kind == 3 ? 100000f : 0f, SortingUseAabbCenter = false,
			CustomAabb = new Aabb(new Vector3(-6000, -6000, -6000), Vector3.One * 12000),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		_root.AddChild(node);
		return new Field(node, instances, material, each);
	}

	internal void Reach(float scale)
	{
		float reach = CityPuddles.ReachOf(scale);
		if (_pools?.Reach == reach || !Array.TrueForAll(_pictures, p => p != null)) return;
		_puddles?.Leave();
		int side = CityPuddles.SideOf(reach);
		_puddles = Lay("Puddles", 3, 1, PcmShader.Overlay, side * side, reach, _pictures);
		_pools = new CityPuddles(_puddles.Instances, reach, side);
	}

	internal void Set(float rain, float snow, float wet, Vector2 wind, Vector3 light, Vector3 gloom)
	{
		if (snow > 0f && _flakes == null)
		{
			_flakes = Lay("Snowfall", 2, Flakes, 10);
			_center = null;
		}
		_drops?.Set(rain, wind, light);
		_splashes?.Set(rain, wind, light);
		_flakes?.Set(snow, wind, light.Max(Vector3.One * 0.5f));
		_puddles?.Set(wet, wind, light * gloom);
		_root.Visible = rain > 0f || snow > 0f || wet > 0f;
	}

	internal void Follow(Vector3 eye, PhysicsDirectSpaceState3D? space, bool pools = true)
	{
		if (pools) _pools?.Follow(eye, space);
		var center = new Vector2I(Mathf.FloorToInt(eye.X / Cell), Mathf.FloorToInt(eye.Z / Cell));
		if (_center == center) return;
		using var query = new PhysicsRayQueryParameters3D { HitBackFaces = true };
		(float Height, float Up)? Floor(float x, float z)
		{
			if (space == null) return null;
			query.From = new Vector3(x, 900, z);
			query.To = new Vector3(x, -100, z);
			using var hit = space.IntersectRay(query);
			return hit.Count != 0 && hit["collider"].AsGodotObject() is StaticBody3D ? (hit["position"].AsVector3().Y, hit["normal"].AsVector3().Y) : null;
		}

		int radius = Side / 2;
		for (int z = center.Y - radius; z <= center.Y + radius; ++z)
		for (int x = center.X - radius; x <= center.X + radius; ++x)
		{
			if (_center is { } old && Math.Abs(x - old.X) <= radius && Math.Abs(z - old.Y) <= radius) continue;
			int slot = Mathf.PosMod(x, Side) + Side * Mathf.PosMod(z, Side);
			float px = (x + 0.5f) * Cell, pz = (z + 0.5f) * Cell;
			var floor = Floor(px, pz);
			var origin = new Vector3(px, floor?.Height ?? NoFloor, pz);
			foreach (var field in new[] { _drops, _flakes })
				for (int i = 0; i < field?.Each; ++i) field.Instances.SetInstanceTransform(slot * field.Each + i, new Transform3D(Basis.Identity, origin));
			if (floor is not { Up: > 0.8f }) origin.Y = NoFloor;
			_splashes?.Instances.SetInstanceTransform(slot, new Transform3D(Basis.Identity, origin));
		}
		_center = center;
	}
}
