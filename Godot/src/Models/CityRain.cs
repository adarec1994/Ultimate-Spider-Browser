using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed class CityRain
{
    private const int Side = 19, Drops = 3;
    private const float Cell = 2.25f, NoFloor = -10000f;
    private readonly Node3D _root;
    private readonly MultiMesh? _drops;
    private readonly MultiMesh? _splashes;
    private Vector2I? _center;

    public bool Visible
    {
        get => _root.Visible;
        set => _root.Visible = value;
    }

    internal CityRain(Node3D root, GameAssets assets)
    {
        _root = root;
        var entries = assets.Resources.Where(e => e.Type is 4 or 6 &&
            (e.Hash == GameAssets.Hash("fx_rainfall") || e.Hash == GameAssets.Hash("fx_rainsplash"))).ToArray();
        Texture2D? Texture(string name)
        {
            var entry = entries.FirstOrDefault(e => e.Type == 6 && e.Hash == GameAssets.Hash(name));
            return entry == null ? null : assets.Texture(entry);
        }

		var fx = entries.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash("fx_rainfall"));
		byte[] data = fx?.ReadPrefix(1840) ?? [];
		float Sample(int at, float fallback)
		{
			if (data.Length < 1840 || BitConverter.ToInt32(data, 372) != 2) return fallback;
			float v = Mathf.Abs(BitConverter.ToSingle(data, at));
			return float.IsFinite(v) && v > 0 && v <= 100 ? v : fallback;
		}
		var shader = GD.Load<Shader>("res://src/World/Rain.gdshader");
		MultiMesh Field(string name, Texture2D? image, int count, bool splash)
		{
			var material = new ShaderMaterial { Shader = shader, ResourceName = name, RenderPriority = 10 };
			if (image != null) material.SetShaderParameter("sprite", image);
			material.SetShaderParameter("splash", splash);
			material.SetShaderParameter("speed", new Vector2(Sample(1828, 20), Sample(1796, 30)));
			material.SetShaderParameter("min_size", new Vector2(Sample(1088, 0.01f), Sample(1092, 2)));
			material.SetShaderParameter("max_size", new Vector2(Sample(1200, 0.03f), Sample(1204, 5)));
			var instances = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				Mesh = new QuadMesh { Material = material }, InstanceCount = Side * Side * count
			};
			root.AddChild(new MultiMeshInstance3D
			{
				Name = name, Multimesh = instances, IgnoreOcclusionCulling = true,
				CustomAabb = new Aabb(new Vector3(-6000, -6000, -6000), Vector3.One * 12000),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
			});
			return instances;
		}

		var streak = Texture("fx_rainfall");
		if (streak == null)
		{
			GD.PushWarning("[NYC] Missing FX_RAINFALL in the mounted packs. Rain effects are unavailable.");
			return;
		}
		_drops = Field("Rainfall", streak, Drops, false);
		if (Texture("fx_rainsplash") is { } spray) _splashes = Field("Splashes", spray, 1, true);
	}

	internal void Follow(Vector3 eye, PhysicsDirectSpaceState3D? space)
	{
		var center = new Vector2I(Mathf.FloorToInt(eye.X / Cell), Mathf.FloorToInt(eye.Z / Cell));
		if (_drops == null || _center == center) return;
        using var query = new PhysicsRayQueryParameters3D { HitBackFaces = true };
        int radius = Side / 2;
        for (int z = center.Y - radius; z <= center.Y + radius; ++z)
        for (int x = center.X - radius; x <= center.X + radius; ++x)
        {
            if (_center is { } old && Math.Abs(x - old.X) <= radius && Math.Abs(z - old.Y) <= radius) continue;
            int slot = Mathf.PosMod(x, Side) + Side * Mathf.PosMod(z, Side);
            float px = (x + 0.5f) * Cell, pz = (z + 0.5f) * Cell;
            float floor = NoFloor;
            bool splash = false;
            if (space != null)
            {
                query.From = new Vector3(px, 900, pz);
                query.To = new Vector3(px, -100, pz);
                using var hit = space.IntersectRay(query);
                if (hit.Count != 0 && hit["collider"].AsGodotObject() is StaticBody3D)
                {
                    floor = hit["position"].AsVector3().Y;
                    splash = hit["normal"].AsVector3().Y > 0.8f;
                }
            }
            var origin = new Vector3(px, floor, pz);
            for (int i = 0; i < Drops; ++i)
                _drops.SetInstanceTransform(slot * Drops + i, new Transform3D(Basis.Identity, origin));
            if (!splash) origin.Y = NoFloor;
            _splashes?.SetInstanceTransform(slot, new Transform3D(Basis.Identity, origin));
        }
        _center = center;
    }
}
