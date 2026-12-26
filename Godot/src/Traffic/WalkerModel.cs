using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Traffic;

internal sealed class WalkerModel
{
    private static readonly string[] Wardrobe =
        ["ped_m_clothes", "ped_m_pants", "ped_m_heads", "ped_f_coat", "ped_f_pants", "ped_f_head"];
    private static readonly Dictionary<string, float> Strides = new()
    {
        ["pedtl_walk"] = 1.5f, ["pedtl_walkm2"] = 1.24f, ["pedtl_walkf1"] = 1.36f, ["pedtl_walkf2"] = 1.48f,
        ["pedtl_run"] = 6.44f, ["pedtl_runscream"] = 6.33f
    };
    private readonly AnimationPlayer _player;
    internal bool Rests { get; set; }
    private float _stride;
    private readonly MeshInstance3D _geometry;
    private readonly Texture2D[][] _outfits;
    private readonly Dictionary<string, string> _clips;
    private int _serial = -1, _look = -1;
    internal static readonly string[] Clips =
    [
        "idle", "walk", "walk2", "run", "runscream", "cower_in", "cower", "cower_out", "dodge_left", "dodge_right", "dodge_forward", "dodge_back", "cheer", "point", "spot",
        "knockdown", "feed_start", "feed_loop", "feed_end"
    ];
    public Node3D Root { get; } = new();
    public VoiceBox Voice { get; } = new() { Name = "Voice" };

    public WalkerModel(GameAssets assets, GameEntry entry, bool female)
    {
        var body = assets.Build(entry, out _, out var library);
        Root.AddChild(body);
        if (library == null) throw new InvalidOperationException("Pedestrian animations are missing.");
        _player = new AnimationPlayer { Name = "AnimationPlayer" };
        _player.AddAnimationLibrary("", library);
        Root.AddChild(_player);
        _geometry = body.GetNode<MeshInstance3D>("Geometry");
        Root.AddChild(Voice);

        var outfits = new List<Texture2D[]>();
        foreach (string name in Wardrobe)
        {
            if (assets.Find(entry, 8, GameAssets.Hash(name)) is not { } list) continue;
            outfits.Add(Encoding.ASCII.GetString(list.ReadPrefix(4096))
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(frame => assets.ResolveTexture(entry, frame)).OfType<Texture2D>().ToArray());
        }
        _outfits = [.. outfits];
        _clips = Pick(library, female);
    }

    private static Dictionary<string, string> Pick(AnimationLibrary library, bool female)
    {
        var names = library.GetAnimationList().ToDictionary(n => n.ToString(), n => n.ToString(), StringComparer.OrdinalIgnoreCase);
        var clips = new Dictionary<string, string>();
        void Use(string key, params string[] options)
        {
            foreach (string option in options)
                if (names.TryGetValue(option, out var found)) { clips[key] = found; return; }
        }
        Use("walk", female ? "pedtl_walkf1" : "pedtl_walk", "pedtl_walk");
        Use("walk2", female ? "pedtl_walkf2" : "pedtl_walkm2", "pedtl_walk");
        Use("idle", "pedtl_idl");
        Use("run", "pedtl_run");
        Use("runscream", "pedtl_runscream", "pedtl_run");
        Use("cower_in", "pedtl_cower1_in");
        Use("cower", "pedtl_cower1");
        Use("cower_out", "pedtl_cower1_out");
        Use("dodge_left", "pedtl_dodgelt");
        Use("dodge_right", "pedtl_dodgert");
        Use("dodge_forward", "pedtl_dodgefd");
        Use("dodge_back", "pedtl_dodgebk");
        Use("cheer", "pedtl_cheer1", "pedtl_clap");
        Use("point", "pedtl_pointfd");
        Use("spot", "pedtl_spot2", "pedtl_idl");
        Use("knockdown", "pedtl_knockdwfd");
        Use("feed_start", "pedtl_biteswallowven");
        Use("feed_loop", "pedtl_feedloopven");
        Use("feed_end", "pedtl_feedreleaseven");
        return clips;
    }

    public float Length(string clip) =>
        _clips.TryGetValue(clip, out var name) ? (float)_player.GetAnimation(name).Length : 0.5f;

    private void Dress(int look)
    {
        _look = look;
        for (int i = 0; i < _geometry.Mesh.GetSurfaceCount(); ++i)
        {
            if (_geometry.Mesh.SurfaceGetMaterial(i) is not ShaderMaterial source ||
                source.GetShaderParameter("diffuse").AsGodotObject() is not Texture2D current) continue;
            var choices = Array.Find(_outfits, o => o.Length > 1 && o[0].ResourceName == current.ResourceName);
            if (choices == null) continue;
            var material = _geometry.GetSurfaceOverrideMaterial(i) as ShaderMaterial ?? (ShaderMaterial)source.Duplicate();
            material.SetShaderParameter("diffuse", choices[look % choices.Length]);
            _geometry.SetSurfaceOverrideMaterial(i, material);
        }
    }

    public void Show(Walker walker)
    {
        Root.Visible = walker is { Active: true, Swallowed: false };
        _player.Active = walker.Active && !Rests;
        if (!walker.Active) return;
        if (_look != walker.Look) Dress(walker.Look);
        if (_serial != walker.ClipSerial)
        {
            _serial = walker.ClipSerial;
            string key = walker.Clip == "walk" && walker.Look % 2 == 1 ? "walk2" : walker.Clip;
            if (!_clips.TryGetValue(key, out var name)) name = _clips.GetValueOrDefault("idle", "RESET");
            _player.Play(name, walker.Mood == Mood.Fed ? 0.05 : 0.2);
            _stride = Strides.GetValueOrDefault(name.ToLowerInvariant());
        }
        _player.SpeedScale = _stride > 0f ? walker.Speed / _stride : 1f;
        Root.Transform = walker.Held ?? GameSpace.ToGodot(new Transform3D(
            new Vector3(walker.Forward.Z, 0f, -walker.Forward.X), Vector3.Up, walker.Forward, walker.Position));
    }
}
