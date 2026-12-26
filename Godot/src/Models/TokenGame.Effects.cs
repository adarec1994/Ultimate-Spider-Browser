using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

public partial class TokenGame
{
    private readonly Dictionary<string, Texture2D?> _art = [];
    private Texture2D? Art(string name)
    {
        if (!_art.TryGetValue(name, out var image))
            _art[name] = image = _assets.ResolveTexture(_source, name);
        return image;
    }

    private static Color GateColor(GateKind kind) => new(kind switch
    {
        GateKind.WallJump => "ffde2c", GateKind.Grab => "ff3e35",
        GateKind.Land or GateKind.Platform => "60ff54", _ => "3cadff"
    });

    private Sprite3D Sprite(string name, float width, Color tint)
    {
        var tex = Art(name);
        return new Sprite3D { Texture = tex, Shaded = false, Modulate = tint,
            PixelSize = width / Math.Max(1, tex?.GetWidth() ?? 1),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    private ShaderMaterial? _burst;

    private ShaderMaterial BurstMaterial()
    {
        if (_burst != null) return _burst;
        _burst = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, blend_add, depth_draw_never, cull_disabled;
            uniform sampler2D rays : source_color;
            void vertex() {
                float scale = length(MODEL_MATRIX[0].xyz);
                MODELVIEW_MATRIX = mat4(vec4(scale,0.,0.,0.),vec4(0.,scale,0.,0.),
                    vec4(0.,0.,scale,0.),VIEW_MATRIX * MODEL_MATRIX[3]);
            }
            void fragment() {
                vec2 offset = UV - vec2(0.5);
                float falloff = 1.0 - smoothstep(0.08, 0.5, length(offset));
                vec4 tex = texture(rays, UV);
                ALBEDO = tex.rgb * COLOR.rgb;
                ALPHA = falloff * COLOR.a * tex.a;
            }
            """ } };
        if (Art("GRAD_BURST03") is { } rays) _burst.SetShaderParameter("rays", rays);
        return _burst;
    }

    private void Burst(Vector3 position, Color tint)
    {
        var flash = Sprite("GRAD_BURST03", 2.6f, new Color(tint, 0.94f));
        flash.MaterialOverride = BurstMaterial();
        flash.Position = position;
        AddChild(flash);
        flash.Scale = Vector3.One * 0.1f;
        var fx = flash.CreateTween();
        fx.TweenProperty(flash, "scale", Vector3.One, 0.14).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        fx.Parallel().TweenProperty(flash, "modulate:a", 0f, 0.36);
        fx.TweenCallback(Callable.From(flash.QueueFree));
    }

    private Node3D? Model(string name, out Aabb box)
    {
        box = default;
        if (_assets.Find(_source, 21, GameAssets.Hash(name)) is not { } entry) return null;
        try { return _assets.Build(entry, out box, out _, animate: false); }
        catch (Exception e)
        {
            GD.PushWarning($"Could not mount {name}: {e.Message}");
            return null;
        }
    }

    private void ShowGate()
    {
        _marker?.QueueFree();
        Gate g = _race!.Gates[_gate];
        _marker = new Node3D { Name = $"Gate_{_gate}", Position = g.Center };
        AddChild(_marker);
        if (g.Kind == GateKind.Hoop)
        {
            Vector3 up = Math.Abs(g.Normal.Y) > 0.99f ? Vector3.Right : Vector3.Up;
            _marker.Basis = Basis.LookingAt(g.Normal, up);
            if (Model("ITM_MARKTRICK_HOOPA", out var box) is { } ring)
            {
                int axis = (int)box.Size.MinAxisIndex();
                if (axis == 1) ring.RotateX(Mathf.Pi / 2);
                if (axis == 0) ring.RotateY(Mathf.Pi / 2);
                ring.Scale = Vector3.One * (2 * g.Radius / box.Size[(int)box.Size.MaxAxisIndex()]);
                ring.Position = -(ring.Basis * box.GetCenter());
                _marker.AddChild(ring);
            }
            if (Look != null) WebHoop(_marker, g.Radius);
            return;
        }
        if (g.Kind == GateKind.Platform)
        {
            var floor = new StaticBody3D();
            _marker.AddChild(floor);
            Vector3 size = new(g.Radius, 0.35f, g.Radius);
            if (Model("ITM_MARKTRICK_PLATA", out var box) is { } platform)
            {
                platform.Position = -new Vector3(box.GetCenter().X, box.End.Y, box.GetCenter().Z);
                floor.AddChild(platform);
                size = box.Size;
                size.Y = Math.Max(0.2f, size.Y);
            }
            floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size },
                Position = Vector3.Down * (size.Y / 2) });
        }

        var tint = _race.Storm ? new Color("ff392e") : GateColor(g.Kind);
        if (Look is { } look)
        {
            WebBubble(_marker, g.Radius, _race.Storm ? new Color(look.Storm) : tint);
            return;
        }
        var bubble = Model("FX_TMSPHERE", out var bounds) as MeshInstance3D;
        if (bubble != null)
        {
            bubble.Scale = Vector3.One * (g.Radius * 2 / bounds.Size[(int)bounds.Size.MaxAxisIndex()]);
            bubble.Position = -(bubble.Basis * bounds.GetCenter());
        }
        else
        {
            bubble = new MeshInstance3D { Mesh = new SphereMesh { Radius = g.Radius, Height = g.Radius * 2 } };
        }
        bubble.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        bubble.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = new Color(tint, 0.32f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, BlendMode = BaseMaterial3D.BlendModeEnum.Mix
        };
        _marker.AddChild(bubble);
        foreach (bool left in new[] { false, true })
        {
            var half = Sprite("FX_TRICKSPIDER", Math.Min(3, g.Radius * 0.37f), Colors.White);
            half.FlipH = left;
            half.Offset = new Vector2(left ? -32 : 32, 0);
            _marker.AddChild(half);
        }
    }

    private float _rivalDistance, _rivalLength;

    private void SpawnRival(Course race)
    {
        _rivalIndex = 1;
        _rival = new Node3D { Name = "Storm", Position = race.Rival[0] };
        AddChild(_rival);
        _rivalDistance = _rivalLength = 0;
        for (int i = 1; i < race.Rival.Length; i++)
            _rivalLength += race.Rival[i-1].DistanceTo(race.Rival[i]);

        if (_assets.Find(_source, 21, GameAssets.Hash("JOHNNY_STORM")) is { } entry)
        {
            var model = _assets.Build(entry, out var box, out var clips);
            model.Position = -box.GetCenter();
            _rival.AddChild(model);
            if (clips != null)
            {
                var player = new AnimationPlayer { Name = "AnimationPlayer" };
                _rival.AddChild(player);
                player.AddAnimationLibrary("", clips);
                foreach (string name in clips.GetAnimationList())
                {
                    if (!name.Contains("js_flyfd", StringComparison.OrdinalIgnoreCase)) continue;
                    clips.GetAnimation(name).LoopMode = Animation.LoopModeEnum.Linear;
                    player.Play(name);
                    break;
                }
            }
        }
        var glow = Sprite("GRAD_BURST03", 4, new Color(1, 0.4f, 0.05f, 0.85f));
        glow.MaterialOverride = BurstMaterial();
        _rival.AddChild(glow);
        _rival.AddChild(new CpuParticles3D {
            Amount = 52, Lifetime = 0.42, LocalCoords = false, Gravity = Vector3.Up * 2,
            Direction = Vector3.Back, InitialVelocityMin = 2, InitialVelocityMax = 4,
            ScaleAmountMin = 0.5f, ScaleAmountMax = 1.25f,
            ColorRamp = new Gradient { Colors = [new Color("ffde86"), new Color("ee310000")] },
            Mesh = new QuadMesh { Material = new StandardMaterial3D {
                VertexColorUseAsAlbedo = true, AlbedoTexture = Art("FX_JSTORM_FLAMES"),
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            }}
        });
    }

    private bool AdvanceRival(Course race, float dt)
    {
        float left = dt * race.RivalSpeed;
        _rivalDistance += left;
        while (_rivalIndex < race.Rival.Length)
        {
            Vector3 target = race.Rival[_rivalIndex];
            Vector3 dir = target - _rival!.Position;
            if (dir.Length() > left)
            {
                _rival.Position = _rival.Position.MoveToward(target, left);
                if (dir.X != 0 || dir.Z != 0) _rival.Basis = Basis.LookingAt(dir, Vector3.Up);
                return false;
            }
            left -= dir.Length();
            _rival.Position = target;
            _rivalIndex++;
        }
        return true;
    }
}
