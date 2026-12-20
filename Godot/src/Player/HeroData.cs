using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

internal static class HeroData
{
    internal static CharacterBody3D Create(GameAssets assets, bool venom = false)
    {
        string name = venom ? "VENOM" : "ULTIMATE_SPIDERMAN";
        string pack = $"game://packs/pc/{name}.PCPACK";
        if (!assets.TryGet(pack, out var actor)) throw new InvalidDataException("Missing " + pack);
        GameEntry Resource(uint type, string name) =>
            actor.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name))
            ?? throw new InvalidDataException($"Missing {name} (type {type}).");

        var scene = GD.Load<PackedScene>(venom ? "res://src/Player/Venom.tscn" : "res://src/Player/SpiderMan.tscn");
        var body = scene.Instantiate<CharacterBody3D>();
        try
        {
            var model = Resource(21, name);
            var visual = body.GetNode<Node3D>("Visual");
            var rig = assets.Build(model, out _, out var library, shared: true);
            visual.AddChild(rig);
            if (rig is not Skeleton3D || library == null || !library.HasAnimation(venom ? "venidl" : "usmidl"))
                throw new InvalidDataException("Missing gameplay rig or animation library.");
            visual.GetNode<AnimationPlayer>("AnimationPlayer").AddAnimationLibrary("", library);
            var data = Resource(3, name).ReadBytes(4 << 20);
            var container = Resource(1, name);
            byte[] motion = container.ReadBytes(16 << 20);
            if (venom) CharacterAnimations.AddSecondaryRig(assets, container, motion, (Skeleton3D)rig, library);
            var clips = library.GetAnimationList().Where(n => n != "RESET")
                .ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            ReadMotion(motion, library, clips, assets.Mount.HashNames, venom);
            var tuning = Resource(56, venom ? name : "Spidey").ReadBytes(1 << 20);
            var attacks = new Map();
            var states = ReadStates(data, assets.Mount.HashNames, clips, ReadAttacks(tuning), attacks, out var transitions, out var idleWeights);
            body.Set("transitions", transitions);
            body.Set("idle_weights", idleWeights);
            body.Set("states", states);
            body.Set("attacks", attacks);
            body.Set("tuning", ReadTuning(tuning, assets.Mount.HashNames));
            if (venom)
            {
                VenomData.Configure(body, assets, model, Resource(4, name).ReadBytes(16 << 20));
                GD.Print($"[Player] {model.Name}, {clips.Count} clips, {states.Count} animation states.");
                return body;
            }
            if (!states.ContainsKey("Swing_Cycle_A")) throw new InvalidDataException("Missing swing poses.");
            body.Set("swing_rules", SwingRules.Read(data, assets.Mount.HashNames, states));
            var web = body.GetNode("Web");
            if (assets.ResolveTexture(model, "SPIDEYWEBSTRING") is { } strand)
                web.Set("texture", strand);
            else
                GD.PushWarning("[Player] SPIDEYWEBSTRING is missing.");
            web.Set("grip", WebGrip((Skeleton3D)rig, Resource(4, "ULTIMATE_SPIDERMAN").ReadBytes(16 << 20)));
            foreach (string effect in new[] { "SPDYWEBSPLATTER", "WEBSPLAT_CRNR" })
            {
                if (assets.Find(model, 21, GameAssets.Hash(effect)) is not { } entry) continue;
                try
                {
                    var splat = assets.Build(entry, out _, out _, animate: false);
                    string image = effect == "SPDYWEBSPLATTER" ? "FX_WEBSPLATB" : "FX_WEB_SHOT";
                    if (splat is MeshInstance3D geometry && assets.ResolveTexture(entry, image) is { } tex)
                    {
                        using var rgba = tex.GetImage();
                        if (rgba.IsCompressed() && rgba.Decompress() == Error.Ok)
                        {
                            rgba.GenerateMipmaps();
                            tex = ImageTexture.CreateFromImage(rgba);
                        }
                        geometry.MaterialOverride = new StandardMaterial3D
                        {
                            AlbedoTexture = tex,
                            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                            CullMode = BaseMaterial3D.CullModeEnum.Disabled
                        };
                        geometry.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    }
                    splat.Name = effect;
                    splat.Visible = false;
                    splat.TopLevel = true;
                    web.AddChild(splat);
                }
                catch (InvalidDataException e) { GD.PushWarning($"[Player] {effect}: {e.Message}"); }
            }
            LoadWebSounds(web, assets);
            LoadFoley(body, assets);
            GD.Print($"[Player] {model.Name}, {clips.Count} clips, {states.Count} animation states.");
            return body;
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    private static Vector3 WebGrip(Skeleton3D skeleton, byte[] entity)
    {
        int hand = skeleton.FindBone("r_hand");
        if (hand < 0) return Vector3.Zero;
        uint prop = GameAssets.Hash("BIP01_R_PROP_HAND");
        for (int at = 16; at + 68 <= entity.Length; at += 16)
        {
            if (BitConverter.ToUInt32(entity, at) != 0x7ACE5BAD ||
                BitConverter.ToUInt32(entity, at + 16) != prop ||
                BitConverter.ToUInt16(entity, at + 60) != 0xFFFF) continue;
            int slot = entity[at + 64];
            if (slot < skeleton.GetBoneCount())
                return skeleton.GetBoneGlobalRest(hand).AffineInverse() * skeleton.GetBoneGlobalRest(slot).Origin;
        }
        return Vector3.Zero;
    }

    private static void Cue(Node parent, GameAssets assets, string name, float variation, float volume, params string[] samples)
    {
        var sound = new AudioStreamRandomizer
        {
            PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.Random,
            RandomPitch = 1f + variation
        };
        foreach (var group in samples.GroupBy(s => s))
        {
            var clip = Frontend.MenuAudio.Read(assets.Mount, "ULTIMATE_SPIDERMAN", group.Key)
                ?? Frontend.MenuAudio.Read(assets.Mount, "ULTIMATE_SPIDERMAN_EN", group.Key);
            if (clip != null) sound.AddStream(-1, clip, group.Count());
        }
        if (sound.StreamsCount == 0)
        {
            GD.PushWarning($"[Player] No samples for the {name} cue.");
            return;
        }
        var player = new AudioStreamPlayer { Name = name, Stream = sound, VolumeDb = Mathf.LinearToDb(volume), MaxPolyphony = 3 };
        player.SetMeta("gain", volume);
        parent.AddChild(player);
    }

    private static void LoadFoley(Node body, GameAssets assets)
    {
        var foley = new Node { Name = "Foley" };
        body.AddChild(foley);
        Cue(foley, assets, "StepL", 0.08f, 0.3f, "FS_SM_L_1_Asphalt", "FS_SM_L_2_Asphalt", "FS_SM_L_3_Asphalt");
        Cue(foley, assets, "StepR", 0.08f, 0.3f, "FS_SM_R_1_Asphalt", "FS_SM_R_2_Asphalt", "FS_SM_R_3_Asphalt");
        Cue(foley, assets, "Land", 0.06f, 0.35f, "SM_JumpLand");
        Cue(foley, assets, "WallAttach", 0.06f, 0.3f, "SM_WallAttach");
        Cue(foley, assets, "Jump", 0f, 0.45f, "SPI_Jump1", "SPI_Jump2", "SPI_Jump3");
        Cue(foley, assets, "Leap", 0.1f, 0.48f, "SPI_Leap_Short_1", "SPI_Leap_Short_2", "SPI_Leap_Short_3");
        Cue(foley, assets, "LongLeap", 0.1f, 0.42f, "SPI_Leap_Long_1", "SPI_Leap_Long_2");
        Cue(foley, assets, "Spin", 0.1f, 0.45f, "SPI_Spin_2", "SPI_Spin_3");
        Cue(foley, assets, "Whoosh", 0.1f, 0.5f, "misco007", "misco008", "misco009", "misco010");
        Cue(foley, assets, "Exert", 0f, 0.38f, "SPI_ExertS1", "SPI_ExertS2", "SPI_ExertS3");
        Cue(foley, assets, "Impact", 0.08f, 0.34f, "IMP_Bodyfall_2", "IMP_Bodyfall_3");
    }

    private static void LoadWebSounds(Node web, GameAssets assets)
    {
        void Cue(string name, float variation, params string[] samples) =>
            HeroData.Cue(web, assets, name, variation, 0.2f, samples);

        Cue("Shot", 0.15f, "Web1TH", "Web2TH", "Web3TH");
        Cue("Swing", 0.10f, "Web1Wi", "Web2Wi", "Web2Wi");
        Cue("Impact", 0.10f, "Web1P", "Web2P", "Web3P");
        Cue("Zip", 0.15f, "WebZip_1", "WebZip_2", "WebZip_3");
    }

    private static Map ReadStates(byte[] data, IReadOnlyDictionary<uint, string> names, Dictionary<uint, string> clips,
        Dictionary<uint, Vector2> moves, Map attacks, out Map transitions, out Map idleWeights)
    {
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        var result = new Map();
        var blends = new Dictionary<uint, string[]>();
        var records = new List<(int Offset, string State)>();
        transitions = new Map();
        idleWeights = new Map();
        for (int at = 0; at <= data.Length - 64; at += 4)
        {
            uint tag = Word(at);
            if (tag is not (0x1e8 or 0x1e9)) continue;
            int count = (int)Word(at + 44);
            if (count is < 2 or > 32 || Word(at + 52) != count) continue;
            int first = at + (tag == 0x1e8 ? 160 : 76);
            if (first + count * 16 > data.Length) continue;
            var tracks = new string[count];
            for (int i = 0; i < count; i++)
                tracks[i] = clips.GetValueOrDefault(Word(first + 16 * i), "");
            if (Array.IndexOf(tracks, "") == -1) blends[Word(at + 8)] = tracks;
        }
        for (int at = 0; at <= data.Length - 24; at += 4)
        {
            if (Word(at) != 0x212 || !names.TryGetValue(Word(at + 4), out var state)) continue;
            records.Add((at, state));
            if (moves.TryGetValue(Word(at + 8), out var attack)) attacks[state] = attack;
            uint key = Word(at + 20);
            if (clips.TryGetValue(key, out var clip)) result[state] = clip;
            else if (blends.TryGetValue(key, out var tracks)) result[state] = tracks;
        }
        if (!result.ContainsKey("idle") || !result.ContainsKey("RUN"))
            throw new InvalidDataException("Missing idle or run state.");
        for (int i = 0; i < records.Count; i++)
        {
            var (at, state) = records[i];
            if (!result.ContainsKey(state)) continue;
            int end = i + 1 < records.Count ? records[i + 1].Offset : at + 84;
            var targets = new HashSet<string>();
            for (int p = at + 84 + 24; p <= end - 4; p += 4)
            {
                if (!names.TryGetValue(Word(p), out var target) || !result.ContainsKey(target)) continue;
                if (Word(p - 24) == Word(p - 16) && Word(p - 24) <= 32 && data[p - 12] == 1)
                    targets.Add(target);
                else if (state == "idle" && Word(at + 84) == 0x20d && p <= end - 8 &&
                         BitConverter.ToSingle(data, p + 4) is > 0f and <= 1f)
                {
                    idleWeights[target] = BitConverter.ToSingle(data, p + 4);
                    targets.Add(target);
                }
            }
            if (targets.Count > 0) transitions[state] = targets.ToArray();
        }
        return result;
    }

    private static Dictionary<uint, Vector2> ReadAttacks(byte[] data)
    {
        var moves = new Dictionary<uint, Vector2>();
        for (int at = 0; at <= data.Length - 64; at += 4)
        {
            if (BitConverter.ToUInt32(data, at + 24) != 0x15badbad) continue;
            uint group = BitConverter.ToUInt32(data, at + 4);
            float damage = BitConverter.ToSingle(data, at + 32);
            float radius = BitConverter.ToSingle(data, at + 60);
            if (group != 0 && damage is > 0 and <= 10000 && radius is > 0 and <= 10)
                moves.TryAdd(group, new(damage, radius));
        }
        return moves;
    }

    private static void ReadMotion(byte[] data, AnimationLibrary library, Dictionary<uint, string> clips,
        IReadOnlyDictionary<uint, string> signalNames, bool venom)
    {
        int I(int at) => BitConverter.ToInt32(data, at);
        if (data.Length < 120 || I(0) != 0x10101 || I(12) is < 1 or > 256) return;
        int table = I(52);
        if (table < 64 + 32 * I(12) || table > data.Length - 8) return;
        var events = new Dictionary<uint, string>
        {
            [GameAssets.Hash("ANIM_ACTION")] = "action_times",
            [GameAssets.Hash("ATTACK")] = "attack_times",
            [GameAssets.Hash("CMBT_CHAIN")] = "chain_times",
            [GameAssets.Hash("ATTACK_WHOOSH_SOUND")] = "whoosh_times",
            [GameAssets.Hash("SAY_SOUND_GROUP")] = "voice_times"
        };
        for (int clip = table + 8; clip <= data.Length - 200;)
        {
            int size = I(clip - 4);
            if (size != 0 && (size < 216 || size > data.Length - clip + 16)) break;
            int end = size == 0 ? data.Length : clip + size - 16;
            if (I(clip + 36) == 0x10003 && I(clip + 56) == 96 &&
                clips.TryGetValue(BitConverter.ToUInt32(data, clip), out string? name))
            {
                var anim = library.GetAnimation(name);
                float distance = BitConverter.ToSingle(data, clip + 176);
                if (distance is > 0 and < 100) anim.SetMeta("forward_distance", distance);
                int count = I(clip + 184);
                int pos = clip + 200;
                var signals = new Dictionary<string, List<float>>();
                var tags = new List<string>();
                var contacts = new List<float>();
                var cues = new List<string>();
                var timesOfCues = new List<float>();
                for (int j = 0; j < count && pos <= end - 12; ++j)
                {
                    int next = pos + 12 + data[pos + 3] * 4;
                    if (next > end) break;
                    uint id = BitConverter.ToUInt32(data, pos + 4);
                    if (signalNames.TryGetValue(id, out var type) &&
                        type is "ATTACK" or "ATTACK_BEGIN" or "ATTACK_END" &&
                        signalNames.TryGetValue(BitConverter.ToUInt32(data, pos + 8), out var bone))
                    {
                        tags.Add((type == "ATTACK" ? "!" : type == "ATTACK_BEGIN" ? "+" : "-") + bone);
                        contacts.Add(BitConverter.ToUInt16(data, pos) / 30f);
                    }
                    if (venom && type != null)
                    {
                        string? cue = VenomData.Signal(type, signalNames, data, pos, next);
                        if (cue != null)
                        {
                            cues.Add(cue);
                            timesOfCues.Add(BitConverter.ToUInt16(data, pos) / 30f);
                        }
                    }
                    if (events.TryGetValue(id, out var key))
                    {
                        if (!signals.TryGetValue(key, out var times))
                            signals[key] = times = new List<float>();
                        float time = BitConverter.ToUInt16(data, pos) / 30f;
                        if (times.Count == 0 || times[^1] != time) times.Add(time);
                    }
                    pos = next;
                }
                if (tags.Count != 0)
                {
                    anim.SetMeta("strike_tags", tags.ToArray());
                    anim.SetMeta("strike_times", contacts.ToArray());
                }
                if (cues.Count != 0)
                {
                    anim.SetMeta("cue_names", cues.ToArray());
                    anim.SetMeta("cue_times", timesOfCues.ToArray());
                }
                foreach (var (key, times) in signals) anim.SetMeta(key, times.ToArray());
            }
            if (size == 0) break;
            clip += size;
        }
    }

    private static Map ReadTuning(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        var result = new Map();
        if (data.Length < 96) return result;
        int count = BitConverter.ToInt32(data, 76);
        if (count is < 1 or > 1024 || 96 + 16 * count > data.Length) return result;
        for (int i = 0; i < count; i++)
        {
            int at = 96 + 4 * count + 12 * i;
            if (!names.TryGetValue(BitConverter.ToUInt32(data, at + 8), out var name)) continue;
            int type = BitConverter.ToInt32(data, at + 4);
            if (type == 1)
                result[name.ToLowerInvariant()] = BitConverter.ToInt32(data, at) != 0;
            else if (type == 0)
            {
                float value = BitConverter.ToSingle(data, at);
                if (float.IsFinite(value)) result[name.ToLowerInvariant()] = value;
            }
        }
        return result;
    }
}
