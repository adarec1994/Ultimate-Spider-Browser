using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Traffic;

internal sealed class WalkerModel
{
    private static readonly string[] Clothes =
        ["ped_m_clothes", "ped_m_pants", "ped_m_heads", "ped_f_coat", "ped_f_pants", "ped_f_head"];
    private static readonly Dictionary<string, float> Strides = new()
    {
        ["pedtl_walk"] = 1.5f, ["pedtl_walkm2"] = 1.24f, ["pedtl_walkf1"] = 1.36f, ["pedtl_walkf2"] = 1.48f,
        ["pedtl_run"] = 6.44f, ["pedtl_runscream"] = 6.33f
    };
    private readonly AnimationPlayer _player;
    private readonly Skeleton3D? _bones;
    private Ragdoll? _doll;
    internal bool Rests { get; set; }
    private float _stride;
    private readonly Wardrobe.Palette _palette;
    private readonly MeshInstance3D _geometry;
    private readonly Wardrobe? _wardrobe;
    private readonly ArrayMesh[] _shapes = [];
    private readonly Texture2D[][] _pictures;
    private readonly Dictionary<string, string> _clips;
    private int _serial = -1, _look = -1;
    internal static readonly string[] Clips =
    [
        "idle", "walk", "walk2", "run", "runscream", "cower_in", "cower", "cower_out", "dodge_left", "dodge_right", "dodge_forward", "dodge_back", "cheer", "point", "spot",
        "knockdown", "feed_start", "feed_loop", "feed_end"
    ];
    public Node3D Root { get; } = new();
    public VoiceBox Voice { get; } = new() { Name = "Voice" };

    public WalkerModel(GameAssets assets, GameEntry entry, bool female, Wardrobe.Palette palette)
    {
        var body = assets.Build(entry, out _, out var library);
        Root.AddChild(body);
        _bones = body as Skeleton3D;
        if (library == null) throw new InvalidOperationException("Pedestrian animations are missing.");
        _player = new AnimationPlayer { Name = "AnimationPlayer" };
        _player.AddAnimationLibrary("", library);
        Root.AddChild(_player);
        _geometry = body.GetNode<MeshInstance3D>("Geometry");
        Root.AddChild(Voice);

        _palette = palette;
        _wardrobe = assets.Find(entry, 4, entry.Hash) is { } entity ? Wardrobe.Read(entity.ReadBytes(1 << 20), assets.Mount.HashNames) : null;
        if (_wardrobe != null) _shapes = [.. _wardrobe.Outfits.Select(o => assets.Shape(entry, o.Parts))];
        _pictures = [.. Clothes.Select(name => assets.Find(entry, 8, GameAssets.Hash(name))).OfType<GameEntry>().Select(list => Wardrobe.Pictures(assets, list, entry)).Where(p => p.Length > 1)];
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
        if (_wardrobe is not { } wardrobe) return;
        var random = new Random(look);
        int index = random.Next(wardrobe.Outfits.Count);
        var outfit = wardrobe.Outfits[index];
        int number = Wardrobe.Number(random);
        Voice.Speaker = wardrobe.Speaker(outfit, number, random) ?? "";
        _geometry.Mesh = _shapes[index];
        Wardrobe.Dress(_geometry, _pictures, outfit, number, _palette);
    }

    private bool Tumbles(Walker walker, float dt)
    {
        if (walker is { Active: true, Mood: Mood.Down } && _bones is { } bones && _doll == null && _serial != walker.ClipSerial && _serial >= 0 && Root.Visible && Ragdolls.Takes(bones))
        {
            _serial = walker.ClipSerial;
            _player.Stop(true);
            _doll = new Ragdoll(bones, RagdollParts.Man, new Surroundings(Root.GetWorld3D().DirectSpaceState), walker.Toss, null);
        }
        if (_doll is not { } doll) return false;
        if (!walker.Active || walker.Mood != Mood.Down)
        {
            _doll = null;
            _bones!.ResetBonePoses();
            return false;
        }
        if (!doll.Rests && doll.Age < 8f) doll.Advance(dt);
        walker.Slides(doll.Hips, doll.Facing);
        _player.Active = false;
        Stand(walker);
        doll.Pose();
        return true;
    }

    private void Stand(Walker walker) => Root.Transform = walker.Held ?? GameSpace.ToGodot(new Transform3D(
        new Vector3(walker.Forward.Z, 0f, -walker.Forward.X), Vector3.Up, walker.Forward, walker.Position));

    public void Show(Walker walker, float dt = 0f)
    {
        if (Tumbles(walker, dt)) return;
        Root.Visible = walker is { Active: true, Swallowed: false };
        _player.Active = walker.Active && !Rests;
        if (!walker.Active)
        {
            if (Voice.Busy) Voice.Silence();
            _look = -1;
            return;
        }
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
        Stand(walker);
    }
}
