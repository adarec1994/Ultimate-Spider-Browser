using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Traffic;

internal enum Cast { Thug, Cop, Civilian }

internal sealed partial class PersonModel
{
    public const string ArrestClip = "gmu_ctarrestbk", ArrestedClip = "gss_arrestbk";
    private const string GangClips = "CITY_CARA_ANIM_PACK;CITY_CARB_ANIM_PACK;CITY_COVER_PACK;CITY_THIN_COP:" + ArrestedClip;
    private const string CopClips = "CITY_CARA_COP_ANIM_PACK;CITY_COVER_COP_PACK";
    private const string CivilClips = "CITY_CARA_GMUM_ANIM_PACK;CITY_CARA_GMUW_ANIM_PACK;ROAD_RAGE_GMUM_ANIM_PACK;ROAD_RAGE_GMUW_ANIM_PACK;MEDICAL_GMUM_ANIM_PACK;MEDICAL_GMUW_ANIM_PACK";
    private static readonly (Cast Role, string Pack, string Clips, string Voice)[] Bodies =
    [
        (Cast.Thug, "CITY_SKINHEAD_THUG", GangClips, "SL1"),
        (Cast.Thug, "CITY_FTB_THUG", GangClips, "FL1"),
        (Cast.Thug, "CITY_SRK_THUG", GangClips, "RL1"),
        (Cast.Thug, "CITY_MERC_THUG", GangClips, "ML1"),
        (Cast.Cop, "CITY_THIN_COP", CopClips, "PM1"),
        (Cast.Civilian, "CITY_GMU_MAN", "CITY_CARA_GMUM_ANIM_PACK", "MW2")
    ];
    private static readonly (string Key, string[] Endings)[] Wanted =
    [
        ("idle", ["_idl", "_ctidl"]), ("run", ["_run", "_ctrun"]), ("getup", ["_getupb", "_getupbk", "_ctgetupb"]),
        ("getin0", ["cara_getin_df"]), ("getout0", ["cara_getout_df"]), ("drive0", ["cara_idl_df"]),
        ("getout1", ["cara_getout_pf"]), ("drive1", ["cara_idl_pf"])
    ];
    private static readonly (string Key, string State)[] Riding =
    [
        ("drive0", "Inside_CarA_Front_Left_State"), ("drive1", "Inside_CarA_Front_Right_State"), ("driveB0", "Inside_CarB_Front_Left_State"),
        ("driveB1", "Inside_CarB_Front_Right_State"), ("driveB2", "Inside_Car_Rear_Right_State"), ("driveB3", "Inside_Car_Rear_Left_State"), ("driveB4", "Inside_Car_Turret_State"),
        ("getin0", "Enter_CarA_Front_Left_State"), ("getin1", "Enter_CarA_Front_Right_State"), ("getinB0", "Enter_CarB_Front_Left_State"),
        ("getinB1", "Enter_CarB_Front_Right_State"), ("getinB2", "Enter_Car_Rear_Right_State"), ("getinB3", "Enter_Car_Rear_Left_State"), ("getinB4", "Enter_Car_Turret_State"),
        ("getout0", "Exit_CarA_Front_Left_State"), ("getout1", "Exit_CarA_Front_Right_State"), ("getoutB0", "Exit_CarB_Front_Left_State"),
        ("getoutB1", "Exit_CarB_Front_Right_State"), ("getoutB2", "Exit_Car_Rear_Right_State"), ("getoutB3", "Exit_Car_Rear_Left_State"), ("getoutB4", "Exit_Car_Turret_State")
    ];

    private readonly AnimationPlayer _player;
    private readonly Dictionary<string, string> _clips;
    private readonly Dictionary<string, RootPath?> _paths = [];
    private readonly Skeleton3D? _bones;
    private readonly int _head;
    private readonly BoneAttachment3D?[] _held = [];
    private readonly Vector3[] _muzzles = [];
    private readonly MeshInstance3D? _webs;
    private int _serial = -1, _blow = -1;
    private readonly PoseFade _fade = new();
    private readonly PoseAim? _sight;
    private bool _limp;
    private readonly Hanging _line = new();
    public Material? Web { get => _line.Look; set => _line.Look = value; }
    public MoveSet Moves { get; }
    public VoiceBox Mouth { get; } = new() { Name = "Voice" };
    public FlightSounds? Hum { get; }
    public Node3D Root { get; } = new();
    public Cast Role { get; }
    public string Pack { get; }
    private readonly Archive.GameEntry _pack;
    public string Voice { get; }
    public float Stature { get; }
    public float Pace { get; set; } = 1f;
    public Vector3 Head => _bones != null && _head >= 0
        ? (_bones.GlobalTransform * _bones.GetBoneGlobalPose(_head)).Origin : Root.GlobalPosition + Vector3.Up * 0.7f;

    public Vector3? Limb(string name)
    {
        if (_bones == null || !GodotObject.IsInstanceValid(_bones) || !_bones.IsInsideTree()) return null;
        int cut = name.LastIndexOf('_');
        if (cut > 0 && SymbioteChain.Names.FirstOrDefault(n => n.Equals(name[..cut], StringComparison.OrdinalIgnoreCase)) is { } chain)
            return _bones.GetNodeOrNull<SymbioteChain>(chain) is { } tentacle ? tentacle.GlobalTransform * tentacle.Get("Point" + name[(cut + 1)..]).AsVector3() : null;
        if (name.Equals("FAKEROOT", StringComparison.OrdinalIgnoreCase)) return Root.GlobalPosition;
        int bone = Joint(name);
        return bone < 0 ? null : (_bones.GlobalTransform * _bones.GetBoneGlobalPose(bone)).Origin;
    }

    public Transform3D? Bone(string name)
    {
        if (_bones == null || !GodotObject.IsInstanceValid(_bones) || !_bones.IsInsideTree() || Joint(name) is not (>= 0 and var bone)) return null;
        return _bones.GlobalTransform * _bones.GetBoneGlobalPose(bone);
    }

    public Texture2D? Streak { get; }

    public Arm[] Arms { get; } = [];
    public Vector3? Muzzle(int arm)
    {
        if (arm < 0 || arm >= Arms.Length) return null;
        return _held[arm] is { } gun ? gun.IsInsideTree() ? gun.GlobalTransform * (Arms[arm].Gun ? GameSpace.ToGodot(Arms[arm].Start) : _muzzles[arm]) : null : Limb(Arms[arm].Bone);
    }

    public Vector3? Barrel(int arm) => arm >= 0 && arm < Arms.Length && _held[arm] is { } gun && gun.IsInsideTree() ? (gun.GlobalBasis * Vector3.Forward).Normalized() : null;

    internal Node3D? Holding(Arm arm) => Array.IndexOf(Arms, arm) is >= 0 and var number ? _held[number] : null;

    public static PersonModel? Load(GameAssets assets, Cast role, Random random, string? wanted = null, int? seed = null)
    {
        var bodies = Bodies.Where(b => b.Role == role && (wanted == null || b.Pack == wanted)).ToArray();
        random.Shuffle(bodies);
        foreach (var (_, pack, clips, voice) in bodies)
        {
            if (!assets.TryGet($"game://packs/pc/{pack}.PCPACK", out var file)) continue;
            var entry = file.Children.FirstOrDefault(e => e.Type == 21 && file.Children.Any(o => o.Type == 2 && o.Hash == e.Hash));
            if (entry == null) continue;
            try
            {
                var model = new PersonModel(assets, file, entry, role, clips, voice, seed ?? random.Next());
                if (model.Has("getin0") && model.Has("drive0") && model.Has("getout0")) return model;
                model.Root.Free();
            }
            catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException)
            {
                GD.PushWarning($"[Traffic] {pack}: {e.Message}");
            }
        }
        return null;
    }

    internal sealed record Profile(Archive.GameEntry Mesh, Cast Role, string Clips, string Voice, Archive.GameEntry Tuning);

    private static Profile? Describe(GameAssets assets, Archive.GameEntry pack, string owner)
    {
        if (MoveSet.Named(assets, pack, 21, owner) is not { } mesh || MoveSet.Named(assets, pack, 3, owner) == null ||
            MoveSet.Named(assets, pack, 56, owner) is not { } table) return null;
        var (team, _, voice) = Attack.Belongs(table.ReadBytes(1 << 20), assets.Mount.HashNames);
        var role = team.Equals("POLICE", StringComparison.OrdinalIgnoreCase) ? Cast.Cop : Teams.Bystander(team) ? Cast.Civilian : Cast.Thug;
        string clips = owner.Contains("_ftb_", StringComparison.OrdinalIgnoreCase) ? GangClips + ";CITY_CARA_FTB_ANIM_PACK;CITY_CARB_FTB_ANIM_PACK" :
            owner.StartsWith("gang_", StringComparison.OrdinalIgnoreCase) ? GangClips :
            role == Cast.Cop ? CopClips : role == Cast.Civilian ? CivilClips : "";
        return new Profile(mesh, role, clips, voice, table);
    }

    public static PersonModel? Of(GameAssets assets, Archive.GameEntry pack, string owner, Random random, int? seed = null, Prepared? prepared = null)
    {
        if ((prepared?.Who ?? Describe(assets, pack, owner)) is not { } who) return null;
        try { return new PersonModel(assets, pack, who.Mesh, who.Role, who.Clips, who.Voice, seed ?? random.Next(), owner, prepared); }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            GD.PushWarning($"[Traffic] {owner}: {e.Message}");
            return null;
        }
    }

    public static Node3D? Figure(GameAssets assets, string name)
    {
        if (!assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack)) return null;
        var entry = pack.Children.Where(e => e.Type == 21).MaxBy(e => e.Size);
        if (entry == null) return null;
        var outfits = pack.Children.Where(e => e.Type == 4).Select(e => Wardrobe.Read(e.ReadBytes(1 << 20), assets.Mount.HashNames)?.Outfits).FirstOrDefault(o => o is { Count: > 0 });
        var outfit = outfits?[Random.Shared.Next(outfits.Count)];
        var body = assets.Build(entry, out _, out var library, extraClips: "", parts: outfit?.Parts);
        Wardrobe.Dress(body.GetNode<MeshInstance3D>("Geometry"), Wardrobe.AllPictures(assets, pack, entry), outfit, Wardrobe.Number(Random.Shared));
        var root = new Node3D { Name = "Figure" };
        root.AddChild(body);
        root.SetMeta("reach", PcmReader.Reach(entry.ReadBytes(64 << 20)));
        if (library != null)
        {
            var player = new AnimationPlayer();
            player.AddAnimationLibrary("", library);
            root.AddChild(player);
            if (new MoveSet(assets, pack, library).State("idle")?.Clip is { } idle && player.HasAnimation(idle))
            {
                library.GetAnimation(idle).LoopMode = Animation.LoopModeEnum.Linear;
                root.Ready += () => player.Play(idle);
            }
        }
        return root;
    }

    private readonly Wardrobe? _wardrobe;
    private readonly MeshInstance3D? _geometry;
    private readonly Texture2D[][] _pictures = [];

    private (Outfit Outfit, int Number, string? Speaker)? Pick(Random random)
    {
        if (_wardrobe is not { } wardrobe) return null;
        var outfit = wardrobe.Outfits[random.Next(wardrobe.Outfits.Count)];
        int number = Wardrobe.Number(random);
        return (outfit, number, wardrobe.Speaker(outfit, number, random));
    }

    public bool Wear(GameAssets assets, uint outfit)
    {
        const int Tries = 100000;
        if (_geometry == null || _wardrobe?.Named(outfit) is not { } wanted) return false;
        for (int seed = Seed + 1; seed != Seed + Tries; ++seed)
        {
            if (Pick(new Random(seed)) is not { } worn || worn.Outfit != wanted) continue;
            Seed = seed;
            Wardrobe.Wear(assets, Model, _geometry, _pictures, worn.Outfit, worn.Number);
            if (worn.Speaker != null) Mouth.Speaker = worn.Speaker;
            return true;
        }
        return false;
    }

    private Player.CarryPose? _arm;

    public Transform3D? HoldsAt => _bones == null ? null : Player.CarryPose.Palm(_bones, _arm);

    public void Shoulder(Move? clip)
    {
        if (_bones == null) return;
        if (clip == null || !_player.HasAnimation(clip.Clip))
        {
            _arm?.LetGo();
            return;
        }
        if (_arm == null) _bones.AddChild(_arm = new Player.CarryPose());
        _arm.Hold(_bones, _player.GetAnimation(clip.Clip));
    }

    internal Archive.GameEntry Model { get; }

    internal Aabb? Hull { get; }

    private PersonModel(GameAssets assets, Archive.GameEntry pack, Archive.GameEntry entry, Cast role, string clips, string voice, int seed, string? owner = null, Prepared? prepared = null)
    {
        (Seed, Owner) = (seed, owner ?? "");
        var random = new Random(seed);
        (Role, Voice, _pack, Model) = (role, voice, pack, entry);
        Pack = Path.GetFileNameWithoutExtension(pack.Name).ToUpperInvariant();
        if (prepared != null) _wardrobe = prepared.Clothes;
        else foreach (var entity in pack.Children.Where(e => e.Type == 4 && (owner == null ? e.Size > 15000 : e.Hash == GameAssets.Hash(owner))))
        {
            if (Wardrobe.Read(entity.ReadBytes(1 << 20), assets.Mount.HashNames) is not { } wardrobe) continue;
            if (owner == null && role == Cast.Cop) wardrobe.Outfits.RemoveAll(o => !o.Name.StartsWith("cop", StringComparison.OrdinalIgnoreCase));
            if (wardrobe.Outfits.Count == 0) continue;
            _wardrobe = wardrobe;
            break;
        }
        var worn = Pick(random);
        Node3D body;
        if (assets.Frame(entry, out var box, out var library) is { } stiff) (body, Hull) = (stiff, box);
        else
        {
            body = assets.Build(entry, out box, out library, extraClips: clips == "" && owner == null ? null : clips, parts: worn?.Outfit.Parts, prepared: prepared?.Motion.Library, source: prepared?.Model);
            _geometry = body.GetNode<MeshInstance3D>("Geometry");
            _pictures = prepared?.Pictures ?? Wardrobe.AllPictures(assets, pack, entry);
            if (prepared != null) prepared.Pictures = _pictures;
            Wardrobe.Dress(_geometry, _pictures, worn?.Outfit, worn?.Number ?? Wardrobe.Number(random), prepared?.Palette);
        }
        Root.AddChild(body);
        if (library == null) throw new InvalidOperationException("no animations");
        _bones = body as Skeleton3D;
        _head = _bones?.FindBone("head") ?? -1;
        if (_bones != null && (_webs = Webbing(assets, pack, _bones, prepared)) != null) _bones.AddChild(_webs);
        _bones?.AddChild(_fade);
        if (_bones != null && (prepared?.Who.Tuning ?? (owner == null ? pack.Children.FirstOrDefault(e => e.Type == 56) : MoveSet.Named(assets, pack, 56, owner))) is { } tuning)
        {
            Arms = prepared?.Weapons ?? Arm.Read(pack, tuning.ReadBytes(1 << 20), assets.Mount.HashNames);
            (_held, _muzzles) = (new BoneAttachment3D?[Arms.Length], new Vector3[Arms.Length]);
            for (int i = 0; i < Arms.Length; ++i)
            {
                if (Joint(Arms[i].Bone) is not (>= 0 and var joint)) continue;
                if (Arms[i] is { Gun: true, Model: null })
                {
                    _bones.AddChild(_held[i] = new BoneAttachment3D { Name = $"Weapon{i}", BoneName = _bones.GetBoneName(joint) });
                    continue;
                }
                if (Arms[i].Model is not { } weapon || weapon == entry) continue;
                var held = _held[i] = new BoneAttachment3D { Name = $"Weapon{i}", BoneName = _bones.GetBoneName(joint), Visible = false };
                held.AddChild(assets.Build(weapon, out var size));
                _bones.AddChild(held);
                var muzzle = size.GetCenter();
                int along = (int)size.GetLongestAxisIndex();
                muzzle[along] = MathF.Abs(size.End[along]) > MathF.Abs(size.Position[along]) ? size.End[along] : size.Position[along];
                _muzzles[i] = muzzle;
            }
        }
        var motion = prepared?.Motion ?? ReadMotion(assets, pack, library, owner, clips);
        (Moves, _clips) = (motion.Moves, motion.Clips);
        Stature = Moves.State("idle")?.Path?.Floor(0f) ?? (-box.Position.Y is > 0.3f and < 5f and var tall ? tall : 0.88f);
        Streak = pack.Children.Any(e => e.Type == 6 && e.Hash == GameAssets.Hash("fx_m_trail")) ? assets.ResolveTexture(entry, "fx_m_trail") : null;
        Mouth.Speaker = worn?.Speaker ?? voice;
        Root.AddChild(Mouth);
        if (owner != null && (Hum = FlightSounds.Of(assets, Moves, prepared?.Entity ?? pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(owner))?.ReadBytes(1 << 20), random)) != null)
            Root.AddChild(Hum);
        Root.AddChild(_line);
        _player = new AnimationPlayer { Name = "AnimationPlayer" };
        _player.AddAnimationLibrary("", library);
        Root.AddChild(_player);
        if (_bones != null)
        {
            _bones.AddChild(_sight = new PoseAim(_player));
            _bones.MoveChild(_sight, _fade.GetIndex());
        }
    }

    internal sealed record Motion(AnimationLibrary Library, MoveSet Moves, Dictionary<string, string> Clips);

    private static Motion ReadMotion(GameAssets assets, Archive.GameEntry pack, AnimationLibrary library, string? owner, string clips)
    {
        var moves = new MoveSet(assets, pack, library, owner);
        var names = library.GetAnimationList().Select(n => n.ToString()).ToArray();
        var hashes = names.Where(n => n != "RESET").ToDictionary(GameAssets.Hash);
        foreach (string source in clips.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!assets.TryGet($"game://packs/pc/{source.Split(':')[0]}.PCPACK", out var rides)) continue;
            foreach (var container in rides.Children.Where(e => e.Type == 1))
                Player.HeroData.ReadMotion(container.ReadBytes(16 << 20), library, hashes, assets.Mount.HashNames);
        }
        var mapped = new Dictionary<string, string>();
        string rig = "";
        foreach (var (key, endings) in Wanted)
            foreach (string ending in endings)
                if (names.Where(n => n.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(n => !n.StartsWith(rig, StringComparison.OrdinalIgnoreCase)).ThenBy(n => n.Length).FirstOrDefault() is { } name)
                {
                    mapped[key] = name;
                    if (key == "idle") rig = name[..(name.IndexOf('_') + 1)];
                    break;
                }
        foreach (var (key, state) in Riding) if (moves.State(state) is { } move) mapped[key] = move.Clip;
        return new Motion(library, moves, mapped);
    }

    internal sealed record Prepared(Profile Who, Motion Motion, Arm[] Weapons, Wardrobe? Clothes, byte[] Entity)
    {
        internal PcmReader? Model, WebModel;
        internal Wardrobe.Palette? Palette;
        internal Texture2D[][]? Pictures;
        internal (Mesh Mesh, Skin Skin)? Web;
    }
    internal sealed record Preparation(byte[]? PackData, Dictionary<uint, Prepared> People)
    {
        private bool _ready;

        internal bool Loading()
        {
            if (_ready) return false;
            long start = Stopwatch.GetTimestamp();
            try
            {
                foreach (var actor in People.Values)
                    while (actor.WebModel?.PrepareMaterial() == true || actor.Model?.PrepareMaterial() == true)
                        if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 1.25) return true;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or ArgumentException)
            {
                GD.PushWarning($"[Traffic] Preparing materials: {e.Message}");
            }
            _ready = true;
            return false;
        }
    }

    internal static Preparation Prepare(GameAssets assets, Archive.GameEntry pack, CharacterAnimations reader, System.Threading.CancellationToken stop)
    {
        var data = pack.Prefetch(4 << 20);
        var people = new Dictionary<uint, Prepared>();
        foreach (var entity in pack.Children)
        {
            if (stop.IsCancellationRequested) break;
            if (entity.Type != 4) continue;
            string owner = Path.GetFileNameWithoutExtension(entity.Name);
            if (GameAssets.Hash(owner) != entity.Hash) continue;
            try
            {
                if (Describe(assets, pack, owner) is not { } who || who.Mesh.Name.StartsWith("VCL_", StringComparison.OrdinalIgnoreCase)) continue;
                if (reader.Prepare(who.Mesh, false, who.Clips) is not { } library) continue;
                if (stop.IsCancellationRequested) break;
                var motion = ReadMotion(assets, pack, library, owner, who.Clips);
                var weapons = Arm.Read(pack, who.Tuning.ReadBytes(1 << 20), assets.Mount.HashNames);
                var bytes = entity.ReadBytes(1 << 20);
                var clothes = Wardrobe.Read(bytes, assets.Mount.HashNames);
                people[entity.Hash] = new(who, motion, weapons, clothes is { Outfits.Count: > 0 } ? clothes : null, bytes);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or ArgumentException)
            {
                GD.PushWarning($"[Traffic] Preparing {owner}: {e.Message}");
            }
        }
        if (data != null && people.Count != 0 && !stop.IsCancellationRequested)
        {
            uint suit = GameAssets.Hash("fx_websuit");
            var web = pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == suit);
            var webModel = web == null ? null : PcmReader.PrepareModel(web, assets, null, stop);
            foreach (var group in people.Values.GroupBy(p => p.Who.Mesh))
            {
                if (stop.IsCancellationRequested) break;
                var parts = group.SelectMany(p => p.Clothes?.Outfits.SelectMany(o => o.Parts) ?? [0]).Distinct().ToArray();
                var model = PcmReader.PrepareModel(group.Key, assets, parts, stop);
                var palette = new Wardrobe.Palette();
                foreach (var who in group) (who.Model, who.WebModel, who.Palette) = (model, webModel, palette);
            }
        }
        return new Preparation(data, people);
    }

    private int Joint(string name) => _bones!.FindBone(name.ToLowerInvariant()) is >= 0 and var own ? own : _bones.FindBone(Player.ClipSignal.BoneName(name));

    private static MeshInstance3D? Webbing(GameAssets assets, Archive.GameEntry pack, Skeleton3D wearer, Prepared? prepared)
    {
        var web = prepared?.Web ?? FitWeb(assets, pack, wearer, prepared?.WebModel);
        if (web == null) return null;
        if (prepared != null) prepared.Web = web;
        return new MeshInstance3D { Name = "Webbing", Mesh = web.Value.Mesh, Skin = web.Value.Skin, Skeleton = new NodePath(".."), Visible = false };
    }

    private static (Mesh Mesh, Skin Skin)? FitWeb(GameAssets assets, Archive.GameEntry pack, Skeleton3D wearer, PcmReader? source)
    {
        uint wanted = GameAssets.Hash("fx_websuit");
        if (pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == wanted) is not { } mesh ||
            pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == wanted) is not { } entity) return null;
        var model = source ?? new PcmReader(mesh, assets);
        var data = entity.ReadBytes(1 << 20);
        var skin = new Skin();
        for (int at = 16; at <= data.Length - 68; at += 16)
        {
            if (BitConverter.ToUInt32(data, at) != 0x7ACE5BAD || BitConverter.ToUInt16(data, at + 60) != 0xFFFF || data[at + 64] >= model.BindPoses.Length ||
                !assets.Mount.HashNames.TryGetValue(BitConverter.ToUInt32(data, at + 16), out var bone) || !bone.StartsWith("BIP01 ", StringComparison.OrdinalIgnoreCase)) continue;
            int index = data[at + 64];
            while (skin.GetBindCount() <= index) skin.AddBind(-1, Transform3D.Identity);
            string name = bone[6..].ToLowerInvariant().Replace(' ', '_');
            if (wearer.FindBone(name) is var limb && limb < 0) return null;
            var stance = wearer.GetBoneGlobalRest(limb).Basis.Orthonormalized();
            skin.SetBindName(index, name);
            skin.SetBindPose(index, new Transform3D(stance, GameSpace.ToGodot(model.BindPoses[index]).Origin).AffineInverse());
        }
        if (skin.GetBindCount() != model.BindPoses.Length) return null;
        return (assets.Shape(model, mesh, null), skin);
    }

    public IEnumerable<byte[]> Entities() => _pack.Children.Where(e => e.Type == 4).OrderBy(e => e.Hash == GameAssets.Hash(Owner)).ThenByDescending(e => e.Size).Select(e => e.ReadBytes(1 << 20));

    public bool Has(string clip) => _clips.ContainsKey(clip);
    public Transform3D Carried(string clip, float share)
    {
        if (!_clips.TryGetValue(clip, out var name)) return Transform3D.Identity;
        if (!_paths.TryGetValue(name, out var path)) _paths[name] = path = RootPath.Of(_player.GetAnimation(name));
        if (path == null) return Transform3D.Identity;
        var (place, turn) = path.At(Length(clip) * Math.Clamp(share, 0f, 1f));
        return GameSpace.ToGodot(new Transform3D(new Basis(Vector3.Up, turn), place));
    }

    public float Length(string clip) => _clips.TryGetValue(clip, out var name) ? (float)_player.GetAnimation(name).Length : 0.5f;

    public bool Staged { get; set; }
    internal Skeleton3D? Bones => GodotObject.IsInstanceValid(_bones) ? _bones : null;

    public void Show(CarPerson person)
    {
        Root.Visible = person.Active && !person.Hidden && !person.Fight.Swallowed;
        if (Staged)
        {
            _player.Active = false;
            return;
        }
        _player.Active = person.Active && !person.Fight.Asleep;
        if (!person.Active)
        {
            _limp = false;
            _fade.Stop();
            _sight?.Stop();
            return;
        }
        _line.Visible = person.State == Step.Fighting && person.Fight.Perch != null;
        if (person.State == Step.Fighting || person.Guns)
        {
            Show(person.Fight);
            _serial = -1;
            if (person.Guns) Root.Transform = person.Pose;
            return;
        }
        _blow = -1;
        _sight?.Stop();
        foreach (var weapon in _held) weapon?.Hide();
        if (_webs != null) _webs.Visible = false;
        if (_serial != person.ClipSerial)
        {
            _serial = person.ClipSerial;
            if (person.Clip == "down" && _clips.TryGetValue("getup", out var lying))
            {
                _plays++;
                _player.Play(lying, 0.35, 0.0001f);
                Root.Transform = person.Pose;
                return;
            }
            string name = _clips.GetValueOrDefault(person.Clip) ?? _clips.GetValueOrDefault("idle", "RESET");
            bool loop = person.Clip is "idle" or "run" or "drive0" or "drive1";
            _player.GetAnimation(name).LoopMode = loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
            _plays++;
            _player.Play(name, person.Ride != null ? 0.1 : 0.2);
        }
        Root.Transform = person.Pose;
    }

    private static void Dye(MeshInstance3D webs, Color dye)
    {
        for (int i = 0; i < webs.Mesh.GetSurfaceCount(); ++i)
        {
            if (dye == Colors.White || webs.Mesh.SurfaceGetMaterial(i) is not ShaderMaterial plain)
            {
                webs.SetSurfaceOverrideMaterial(i, null);
                continue;
            }
            var dark = (ShaderMaterial)plain.Duplicate();
            dark.SetShaderParameter("render_color", dye);
            webs.SetSurfaceOverrideMaterial(i, dark);
        }
    }

    private void Show(Brawler fighter)
    {
        foreach (var weapon in _held)
            if (weapon != null) weapon.Visible = !(fighter.Webbed && fighter.Perch != null) && !fighter.Peaceful && (Role != Cast.Cop || fighter.Stance is Stance.Aiming or Stance.Striking);
        if (_webs != null && _webs.Visible != fighter.Webbed)
        {
            if (fighter.Webbed) Dye(_webs, Player.WebStrand.Dye);
            _webs.Visible = fighter.Webbed;
        }
        if (fighter.Falling is { } fall && _bones != null)
        {
            Tumble(fighter, fall, _bones);
            return;
        }
        if (fighter.Slump is { } slump && _limp)
        {
            _blow = fighter.Serial;
            Stand(fighter);
            slump.Pose();
            return;
        }
        if (_limp)
        {
            _limp = false;
            _fade.Start(_bones!, 2f / 15f);
        }
        if (_blow != fighter.Serial && fighter.Move is { } move && _player.HasAnimation(move.Clip))
        {
            _blow = fighter.Serial;
            _player.GetAnimation(move.Clip).LoopMode = fighter.Loops ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
            if (_bones != null) _fade.Start(_bones, move.Blend);
            _plays++;
            _player.Stop(true);
            _player.Play(move.Clip);
        }
        if (fighter.Still is { } moment) _player.Seek(moment, true);
        _player.SpeedScale = fighter.Still == null ? fighter.Move?.Rate ?? 1f : 0f;
        var aimed = fighter.Move is { } shown ? fighter.Moves.Aimed(shown.Clip) : null;
        var (across, up) = aimed?.Shares(fighter.AimsAt, fighter.Forward) ?? default;
        _sight?.Follow(aimed, across, up);
        Stand(fighter);
    }

    private void Stand(Brawler fighter)
    {
        if (fighter.Led is { } led)
        {
            Root.Transform = GameSpace.ToGodot(led.Orthonormalized());
            return;
        }
        Root.Transform = GameSpace.ToGodot(new Transform3D(fighter.Attitude, fighter.Position));
    }

    private void Tumble(Brawler fighter, Fall fall, Skeleton3D bones)
    {
        if (fighter.Doll == null)
        {
            _player.Stop(true);
            _fade.Stop();
            _sight?.Stop();
            _limp = true;
            var toward = _player.HasAnimation(fall.Clip) && !fall.Cold ? _player.GetAnimation(fall.Clip) : null;
            fighter.Drop(new Ragdoll(bones, RagdollParts.Man, new Surroundings(Root.GetWorld3D().DirectSpaceState), Vector3.Zero, toward));
        }
        Stand(fighter);
        fighter.Doll!.Pose();
        if (fighter.Perch is { } perch) _line.Stretch(GameSpace.ToGodot(perch), GameSpace.ToGodot(fighter.Doll.PartPosition(fighter.Doll.Held)));
    }
}
