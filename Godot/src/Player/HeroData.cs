using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

internal static class HeroData
{
    internal static SpiderMan Create(GameAssets assets, HeroRole role)
    {
        if (role == HeroRole.Sable) return SableData.Create(assets);
        if (role == HeroRole.Carnage) return CarnageData.Create(assets);
        if (role == HeroRole.Rhino) return RhinoData.Create(assets);
        if (role == HeroRole.Goblin) return GoblinData.Create(assets);
        if (role == HeroRole.Wolverine) return WolverineData.Create(assets);
        if (role == HeroRole.Beetle) return BeetleData.Create(assets);
        if (role == HeroRole.Electro) return ElectroData.Create(assets);
        if (role == HeroRole.Octopus) return OctopusData.Create(assets);
        if (role == HeroRole.Boomerang) return BoomerangData.Create(assets);
        if (role == HeroRole.Shocker) return ShockerData.Create(assets);
        if (role == HeroRole.Torch) return TorchData.Create(assets);
        if (role == HeroRole.Agent) return ShieldData.Create(assets);
        if (role == HeroRole.Officer) return OfficerData.Create(assets);
        if (role.Hired) return MercData.Create(assets, role);
        if (role.Rolls) return RollerData.Create(assets, role);
        if (role.Ganged) return GangData.Create(assets, role);
        bool venom = role.Symbiote;
        string name = role.Pack;
        string pack = $"game://packs/pc/{name}.PCPACK";
        if (!assets.TryGet(pack, out var actor)) throw new InvalidDataException("Missing " + pack);
        GameEntry Resource(uint type, string name) =>
            actor.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name))
            ?? throw new InvalidDataException($"Missing {name} (type {type}).");

        var scene = GD.Load<PackedScene>(role.Scene);
        var body = scene.Instantiate<SpiderMan>();
        try
        {
            var model = Resource(21, name);
            var visual = body.GetNode<Node3D>("Visual");
            var rig = assets.Build(model, out _, out var library, shared: true);
            visual.AddChild(rig);
            if (rig is not Skeleton3D || library == null || !library.HasAnimation(venom ? "venidl" : "usmidl"))
                throw new InvalidDataException("Missing gameplay rig or animation library.");
            if (role.Kit is { } kit) library = GuestMoves.Own(kit, library);
            visual.GetNode<AnimationPlayer>("AnimationPlayer").AddAnimationLibrary("", library);
            var data = Resource(3, name).ReadBytes(4 << 20);
            var container = Resource(1, name);
            byte[] motion = container.ReadBytes(16 << 20);
            if (venom) CharacterAnimations.AddSecondaryRig(assets, container, motion, (Skeleton3D)rig, library);
            var clips = library.GetAnimationList().Where(n => n != "RESET")
                .ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            var hero = visual.GetNode<HeroMotion>("AnimationTree");
            var signals = ReadMotion(motion, library, clips, assets.Mount.HashNames);
            if (!venom && assets.TryGet("game://packs/pc/CITY_CAR_COMBAT_PACK.PCPACK", out var cars))
                foreach (var pages in cars.Children.Where(e => e.Type == 1))
                {
                    hero.Homes.Add(pages.Path);
                    foreach (var (clip, found) in ReadMotion(pages.ReadBytes(1 << 20), library, clips, assets.Mount.HashNames)) signals.TryAdd(clip, found);
                }
            hero.ClipSignals = signals;
            hero.Homes.Add(container.Path);
            hero.Learn = home => assets.TryGet(home, out var pages) ? ReadMotion(pages.ReadBytes(64 << 20), library, clips, assets.Mount.HashNames) : new Dictionary<string, ClipSignal[]>();
            var tuning = Resource(56, venom ? name : "Spidey").ReadBytes(1 << 20);
            var attacks = new Dictionary<string, Vector2>();
            var transitions = new Dictionary<string, string[]>();
            var idleWeights = new Dictionary<string, float>();
            var flags = new Dictionary<string, uint>();
            var kinds = new Dictionary<string, uint>();
            var states = ReadStates(data, assets.Mount.HashNames, clips, ReadAttacks(tuning), attacks, transitions, idleWeights, flags, kinds);
            if (role == HeroRole.Venom)
            {
                states["FallZipJump"] = states["ZipJumpPull"];
                transitions["FallZipJump"] = transitions["ZipJumpPull"];
            }
            if (!venom)
                foreach (string clip in SpiderMan.CarCombatClips)
                    if (library.HasAnimation(clip)) states[clip] = clip;
            body.Transitions = transitions;
            body.IdleWeights = idleWeights;
            body.States = states;
            body.Attacks = attacks;
            body.Kinds = kinds;
            body.Limps = Fall.States(data, assets.Mount.HashNames);
            body.Repertoire = Attack.Read(tuning, assets.Mount.HashNames);
            body.Unfelt = Attack.Unfelt(tuning, assets.Mount.HashNames);
            foreach (var move in body.Repertoire) body.Moves.TryAdd(move.Category, move);
            body.Logic = new(data, assets.Mount.HashNames);
            (body.Ways, body.Skips) = ReadWays(data, assets.Mount.HashNames);
            body.Tuning = ReadTuning(tuning, assets.Mount.HashNames);
            hero.Flags = flags;
            if (role.Kit is { } moves) GuestMoves.Teach(moves, body, hero, library);
            byte[] entity = Resource(4, name).ReadBytes(16 << 20);
            if (Health.Find(entity) is { } most) body.Health.Refill(most);
            body.Impacts = new(Resource(4, name), entity);
            var sounds = new SoundTable(assets, venom
                ? ["VENOM", "VENOM_EN", "STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]
                : ["ULTIMATE_SPIDERMAN", "ULTIMATE_SPIDERMAN_EN", "STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
            sounds.Read(entity);
            if (role.Kit is { } voice) GuestVoice.Teach(voice, assets, sounds);
            if (role.Kit is { Holds: { } holds } owner) body.Keepsake = Keepsake.Give(body, (Skeleton3D)rig, assets, owner, holds);
            if (role.Kit is { Shocks: true }) body.Volts = VenomShock.Create(assets, sounds);
            body.AddChild(new HeroSounds { Name = "Foley", Table = sounds });
            if (venom)
            {
                VenomData.Configure(body, assets, model, sounds);
                Preload();
                GD.Print($"[Player] {model.Name}, {clips.Count} clips, {states.Count} animation states.");
                return body;
            }
            if ((body.Senses = SpiderSense.Create(assets, actor)) is { } sense)
            {
                rig.AddChild(sense);
                sense.Begins = () => body.Sounds?.Play("SPI_sense", 1f);
            }
            body.Streak = assets.ResolveTexture(model, "fx_m_trail");
            if (!states.ContainsKey("Swing_Cycle_A")) throw new InvalidDataException("Missing swing poses.");
            body.SwingRules = SwingRules.Read(data, assets.Mount.HashNames, states);
            if (role.Kit is { } flier) GuestMoves.Vary(flier, body);
            var web = body.GetNode<WebStrand>("Web");
            if (assets.ResolveTexture(model, "SPIDEYWEBSTRING") is { } strand)
                web.Texture = strand;
            else
                GD.PushWarning("[Player] SPIDEYWEBSTRING is missing.");
            web.Grip = WebGrip((Skeleton3D)rig, entity);
            if (role.Kit is { TwinZip: true }) web.Spare = OtherGrip((Skeleton3D)rig, web.Grip);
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
            Preload();
            GD.Print($"[Player] {model.Name}, {clips.Count} clips, {states.Count} animation states.");
            return body;

            void Preload() => sounds.Preload(hero.ClipSignals.Values.SelectMany(c => c)
                .Where(e => e.Is("SOUND_GROUP") || e.Is("SAY_SOUND_GROUP") || e.Is("ATTACK_WHOOSH_SOUND"))
                .Select(e => e.Arg(0)).Where(n => n != ""));
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    private static Vector3? OtherGrip(Skeleton3D skeleton, Vector3 grip)
    {
        int right = skeleton.FindBone("r_hand"), left = skeleton.FindBone("l_hand");
        if (right < 0 || left < 0) return null;
        var spot = skeleton.GetBoneGlobalRest(right) * grip;
        return skeleton.GetBoneGlobalRest(left).AffineInverse() * (spot with { X = -spot.X });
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

    private static Map ReadStates(byte[] data, IReadOnlyDictionary<uint, string> names, Dictionary<uint, string> clips,
        Dictionary<uint, Vector2> moves, Dictionary<string, Vector2> attacks, Dictionary<string, string[]> transitions,
        Dictionary<string, float> idleWeights, Dictionary<string, uint> flags, Dictionary<string, uint> kinds)
    {
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        var result = new Map();
        var blends = new Dictionary<uint, string[]>();
        var records = new List<(int Offset, string State)>();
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
            flags[state] = Word(at + 12) & 0xffff;
            kinds[state] = Word(at + 8);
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

    internal static (Dictionary<string, uint> Ways, Dictionary<string, float> Skips) ReadWays(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        var ways = new Dictionary<string, uint>();
        var skips = new Dictionary<string, float>();
        var numbers = new MoveNumbers(data, names);
        for (int at = 0; at <= data.Length - 88; at += 4)
        {
            if (BitConverter.ToUInt32(data, at) != 0x212 || !names.TryGetValue(BitConverter.ToUInt32(data, at + 4), out var state)) continue;
            ways.TryAdd(state, BitConverter.ToUInt32(data, at + 84));
            if (numbers.Find(at, "anim_start_frame") is > 0f and var frame) skips.TryAdd(state, frame / 30f);
        }
        return (ways, skips);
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

    internal static Dictionary<string, ClipSignal[]> ReadMotion(byte[] data, AnimationLibrary library,
        Dictionary<uint, string> clips, IReadOnlyDictionary<uint, string> names)
    {
        var result = new Dictionary<string, ClipSignal[]>();
        foreach (var (clip, distance, _, signals) in Clips(data, names))
        {
            if (!clips.TryGetValue(clip, out string? name)) continue;
            var anim = library.GetAnimation(name);
            if (distance is > 0 and < 100) anim.SetMeta("forward_distance", distance);
            if (signals.Count > 0) result[name] = [.. signals.OrderBy(e => e.Time)];
            foreach (var (type, key) in new[] { ("ANIM_ACTION", "action_times"), ("ATTACK", "attack_times"), ("CMBT_CHAIN", "chain_times") })
            {
                float[] times = [.. signals.Where(e => e.Is(type)).Select(e => e.Time).Distinct()];
                if (times.Length > 0) anim.SetMeta(key, times);
            }
        }
        return result;
    }

    internal static Dictionary<uint, ClipSignal[]> Shares(byte[] data, IReadOnlyDictionary<uint, string> names, string type) =>
        Clips(data, names).Where(c => c.Length > 0f && c.Signals.Exists(s => s.Is(type))).DistinctBy(c => c.Clip)
            .ToDictionary(c => c.Clip, c => c.Signals.Where(s => s.Is(type)).Select(s => s with { Time = Math.Clamp(s.Time / c.Length, 0f, 1f) }).ToArray());

    private static IEnumerable<(uint Clip, float Distance, float Length, List<ClipSignal> Signals)> Clips(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        int I(int at) => BitConverter.ToInt32(data, at);
        string Name(int at) => names.GetValueOrDefault(BitConverter.ToUInt32(data, at), "");
        if (data.Length < 120 || I(0) != 0x10101 || I(12) is < 1 or > 256) yield break;
        int table = I(52);
        if (table < 64 + 32 * I(12) || table > data.Length - 8) yield break;
        for (int clip = table + 8; clip <= data.Length - 200;)
        {
            int size = I(clip - 4);
            if (size != 0 && (size < 64 || size > data.Length - clip + 16)) break;
            int end = size == 0 ? data.Length : clip + size - 16;
            bool usual = I(clip + 36) == 0x10003 && I(clip + 56) == 96, other = I(clip + 36) == 0x10200 && BitConverter.ToSingle(data, clip + 56) == 30f;
            if (end - clip >= 200 && (usual || other))
            {
                var (count, pos) = usual ? (I(clip + 184), clip + 200) : Marks(clip, end);
                var signals = new List<ClipSignal>();
                for (int j = 0; j < count && pos <= end - 12; ++j)
                {
                    int extra = data[pos + 3], next = pos + 12 + extra * 4;
                    if (next > end) break;
                    string type = Name(pos + 4);
                    if (type != "")
                    {
                        var args = new string[extra];
                        for (int k = 0; k < extra; k++) args[k] = Name(pos + 12 + 4 * k);
                        signals.Add(new ClipSignal(BitConverter.ToUInt16(data, pos) / 30f, type, Name(pos + 8), args));
                    }
                    pos = next;
                }
                yield return (BitConverter.ToUInt32(data, clip), BitConverter.ToSingle(data, clip + 176), usual ? BitConverter.ToSingle(data, clip + 48) : 0f, signals);
            }
            if (size == 0) break;
            clip += size;
        }

        (int Count, int Place) Marks(int clip, int end)
        {
            int frames = I(clip + 60) + (I(clip + 44) == 1 ? 1 : 0);
            for (int at = clip + 120; at <= end - 16; at += 4)
                if (BitConverter.ToUInt16(data, at) == frames && BitConverter.ToUInt16(data, at + 2) is > 0 and <= 64 and var many && Name(at + 8) is { Length: > 0 } type &&
                    type == type.ToUpperInvariant()) return (many, at + 4);
            return (0, end);
        }
    }

    internal static Tuning ReadTuning(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        var result = new Tuning();
        if (data.Length < 96) return result;
        int count = BitConverter.ToInt32(data, 76);
        if (count is < 1 or > 1024 || 96 + 16 * count > data.Length) return result;
        for (int i = 0; i < count; i++)
        {
            int at = 96 + 4 * count + 12 * i;
            if (!names.TryGetValue(BitConverter.ToUInt32(data, at + 8), out var name)) continue;
            int type = BitConverter.ToInt32(data, at + 4);
            if (type == 1)
                result[name] = BitConverter.ToInt32(data, at) != 0 ? 1f : 0f;
            else if (type == 0)
            {
                float value = BitConverter.ToSingle(data, at);
                if (float.IsFinite(value)) result[name] = value;
            }
        }
        return result;
    }
}
