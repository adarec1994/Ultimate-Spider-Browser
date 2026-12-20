using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Player;

internal static class VenomData
{
    internal static string? Signal(string type, IReadOnlyDictionary<uint, string> names, byte[] data, int pos, int end)
    {
        string bone = names.GetValueOrDefault(BitConverter.ToUInt32(data, pos + 8), "");
        switch (type)
        {
            case "SOUND_GROUP":
            case "SAY_SOUND_GROUP":
            case "ATTACK_WHOOSH_SOUND":
                if (end < pos + 16) return null;
                uint key = BitConverter.ToUInt32(data, pos + 12);
                return names.GetValueOrDefault(key)?.ToLowerInvariant() ?? (key == 0xd9993676 ? "jump_land_default" : null);
            case "FOOTSTEP_L": case "FOOTSTEP_R":
                return type.ToLowerInvariant();
            case "TERRAIN_FX": return "landing_fx/" + bone;
            case "FX_SMALL": return "debris/" + bone;
            case "ATTACK_BEGIN": case "ATTACK_END":
                return bone.EndsWith(" HAND", StringComparison.OrdinalIgnoreCase) ? type + "/" + bone : null;
            default: return null;
        }
    }

    internal static void Configure(CharacterBody3D body, GameAssets assets, GameEntry model, byte[] entity)
    {
        var effects = body.GetNode("Web");
        foreach (var name in new[] { "FX_DECAL_LAND", "FX_VENOMCLAW" })
        {
            if (assets.Find(model, 21, GameAssets.Hash(name)) is not { } entry) continue;
            var node = assets.Build(entry, out _, out _, animate: false);
            if (node is MeshInstance3D { Mesh: ArrayMesh mesh } decal)
            {
                for (int i = mesh.GetSurfaceCount() - 1; i >= 0; --i)
                {
                    if (mesh.SurfaceGetName(i) is "bounding_box" or "1cap")
                    {
                        mesh.SurfaceRemove(i);
                        continue;
                    }
                    if (mesh.SurfaceGetMaterial(i) is ShaderMaterial source)
                    {
                        var diffuse = source.GetShaderParameter("diffuse").As<Texture2D>();
                        var pass = new PcmPass(2, 0, 1, Vector2.Zero, false, false, 0);
                        mesh.SurfaceSetMaterial(i, assets.Materials.Create(name, mesh.SurfaceGetName(i),
                            "us_decal3d", diffuse, null, pass: pass));
                    }
                }
                decal.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            node.Name = name;
            node.Visible = false;
            effects.AddChild(node);
        }
        var foley = new Node { Name = "Foley" };
        body.AddChild(foley);
        LoadSounds(foley, assets.Mount, entity, "zip");
        foreach (var (effect, group) in new[] { ("FX_VNM_WALLCRAWLDEBRIS", "walldebri"), ("FX_VNM_JUMPIMPACT", "landing") })
            if (assets.Find(model, 4, GameAssets.Hash(effect)) is { } entry)
            {
                byte[] data = entry.ReadBytes(1 << 20);
                LoadSounds(foley, assets.Mount, data, group);
                VenomParticles.Attach(effects, assets, model, data, group == "walldebri");
            }
    }

    private static void LoadSounds(Node parent, GameMount mount, byte[] entity, string firstGroup)
    {
        var cache = new Dictionary<string, AudioStreamWav?>(StringComparer.OrdinalIgnoreCase);
        AudioStreamWav? Sample(string name)
        {
            if (!cache.TryGetValue(name, out var wav))
            {
                wav = MenuAudio.Read(mount, "VENOM", name) ?? MenuAudio.Read(mount, "VENOM_EN", name)
                    ?? MenuAudio.Read(mount, "STREAMS_SFX", name)
                    ?? MenuAudio.Read(mount, "STREAMS_VOICE_EN", name)
                    ?? MenuAudio.Read(mount, "STREAMS_MISC_EN", name);
                cache[name] = wav;
            }
            return wav;
        }

        uint Word(int i) => BitConverter.ToUInt32(entity, i);
        int Count(int i) => BitConverter.ToUInt16(entity, i);
        for (int header = 0; header <= entity.Length - 48; header += 8)
        {
            int count = Count(header + 12);
            if (count is < 1 or > 256 || (Word(header + 12) >> 16) != 0x0101) continue;
            int groups = header + 48;
            if (groups + count * 24 > entity.Length - 16 || Word(groups) != GameAssets.Hash(firstGroup)) continue;
            int choice = groups + count * 24 + 16;
            for (int i = 0; i < count; ++i)
            {
                int at = groups + i * 24;
                int size = Count(at + 16);
                if (size > 128 || choice > entity.Length - size * 20)
                    throw new InvalidDataException("Invalid Venom sound group.");
                string name = mount.HashNames.GetValueOrDefault(Word(at), "").ToLowerInvariant();
                var rng = new AudioStreamRandomizer { PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.Random };
                float gain = 0f, pitch = 0f;
                for (int j = 0; j < size; ++j, choice += 20)
                {
                    if (!mount.HashNames.TryGetValue(Word(choice), out string? sample)) continue;
                    var wav = Sample(sample);
                    if (wav == null && name is "vn_bigjumpwhoosh" or "vn_smalljumpwhoosh")
                        wav = Sample("VEN_JUMP_LAUNCH");
                    if (wav == null) continue;
                    float weight = BitConverter.ToSingle(entity, choice + 4);
                    rng.AddStream(-1, wav, Mathf.Clamp(weight, 0.001f, 1f));
                    gain = Math.Max(gain, BitConverter.ToSingle(entity, choice + 8));
                    pitch = Math.Max(pitch, BitConverter.ToSingle(entity, choice + 12));
                }
                choice = ((choice + 7) & ~7) + 16;
                if (name.Length == 0 || rng.StreamsCount == 0) continue;
                rng.RandomPitch = 1f + Mathf.Clamp(pitch, 0, 0.5f);
                float volume = Mathf.Clamp(gain, 0.01f, 1f) * (name.StartsWith("vox_") ? 0.18f : 0.48f);
                var player = new AudioStreamPlayer { Name = name, Stream = rng, MaxPolyphony = 3, VolumeDb = Mathf.LinearToDb(volume) };
                player.SetMeta("gain", volume);
                parent.AddChild(player);
            }
            break;
        }
        if (parent.GetChildCount() == 0) GD.PushWarning("[Venom] No playable sounds found in the mounted banks.");
    }
}
