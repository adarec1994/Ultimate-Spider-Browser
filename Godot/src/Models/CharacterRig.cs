using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using SpiderBrowser.Archive;

namespace SpiderBrowser.Models;

internal sealed class CharacterRig
{
    private readonly Dictionary<int, (string Name, int Parent)> _nodes = new();

    internal sealed record Layout(int[] Logical, (string Name, int Parent)[] Bones, bool Chains);

    private static Layout Describe(GameAssets assets, GameEntry model, int count, GameEntry? entity)
    {
        var rig = new CharacterRig();
        var skel = assets.Find(model, 2, model.Hash);
        entity ??= assets.Find(model, 4, model.Hash);
        var logical = Enumerable.Range(0, count).ToArray();
        if (skel != null)
        {
            if (entity != null)
                logical = MeshMapping(entity.ReadBytes(16 << 20), count) ?? logical;
            try { rig.Read(skel.ReadBytes(16 << 20)); }
            catch (ArgumentException) { GD.PushWarning($"Invalid skeleton table in {skel.Path}"); }
        }

        bool chains = rig._nodes.Values.Any(n => n.Name.Equals("tongue_1", StringComparison.OrdinalIgnoreCase) ||
            n.Name.Equals("uplefttent_1", StringComparison.OrdinalIgnoreCase));
        var bones = new (string Name, int Parent)[count];
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < count; ++i)
        {
            bool found = rig._nodes.TryGetValue(logical[i], out var node);
            string name = found ? node.Name.Replace(':', '_').Replace('/', '_').Replace(',', '_') : $"bone_{i}";
            if (name.Length == 0 || names.Contains(name)) name = $"bone_{i}";
            names.Add(name);
            int parent = found ? Array.IndexOf(logical, node.Parent) : -1;
            for (int p = parent; p >= 0 && p <= i; p = bones[p].Parent)
                if (p == i) { parent = -1; break; }
            bones[i] = (name, parent);
        }
        return new Layout(logical, bones, chains);
    }

    public static Skeleton3D Create(GameAssets assets, GameEntry model, Transform3D[] poses,
        out int[] logical, out bool hasChains, GameEntry? entity = null)
    {
        var layout = assets.Rigs.GetOrAdd((model, entity, poses.Length),
            static (key, source) => Describe(source, key.Model, key.Count, key.Entity), assets);
        logical = (int[])layout.Logical.Clone();
        hasChains = layout.Chains;
        var skeleton = new Skeleton3D { Name = "Skeleton3D" };
        foreach (var bone in layout.Bones) skeleton.AddBone(bone.Name);
        for (int i = 0; i < poses.Length; ++i)
        {
            int parent = layout.Bones[i].Parent;
            if (parent >= 0)
            {
                skeleton.SetBoneParent(i, parent);
                skeleton.SetBoneRest(i, GameSpace.ToGodot(poses[parent].AffineInverse() * poses[i]));
            }
            else skeleton.SetBoneRest(i, GameSpace.ToGodot(poses[i]));
        }
        skeleton.ResetBonePoses();
        return skeleton;
    }

    private static int[]? MeshMapping(byte[] data, int count)
    {
        if (data.Length < 0x154 || BitConverter.ToUInt16(data, 12) != 5 ||
            (data[14] & 0x40) == 0 || BitConverter.ToInt32(data, 0x150) != count) return null;
        int end = Math.Min(data.Length, BitConverter.ToInt32(data, 8));
        var entries = new List<(int Mesh, int Logical)>();
        for (int i = 16; i + 0x44 <= end; i += 16)
        {
            if (BitConverter.ToUInt32(data, i) != 0x7ACE5BAD || BitConverter.ToUInt16(data, i+60) != 0xFFFF)
                continue;
            int mesh = data[i+64], logical = data[i+66] - 1;
            if (mesh < count && logical >= 0) entries.Add((mesh, logical));
        }
        int[]? result = null;
        for (int start = 0; start + count <= entries.Count; start++)
        {
            var window = entries.GetRange(start, count);
            if (window.DistinctBy(e => e.Mesh).Count() != count ||
                window.DistinctBy(e => e.Logical).Count() != count) continue;
            var map = window.OrderBy(e => e.Mesh).Select(e => e.Logical).ToArray();
            if (result != null && !result.SequenceEqual(map)) return null;
            result = map;
        }
        return result;
    }

    private void Read(byte[] data)
    {
        int Int(int at) => BitConverter.ToInt32(data, at);
        string Name(int at) => Encoding.ASCII.GetString(data, at + 4, 28).Split('\0')[0];
        if (data.Length < 124) return;
        if (Int(4) == 0x500 && data.Length >= 720)
        {
            string[] names = ["pelvis", "spine", "spine1", "neck", "head",
                "l_clavicle", "l_upperarm", "l_forearm", "l_hand",
                "r_clavicle", "r_upperarm", "r_forearm", "r_hand",
                "l_thigh", "l_calf", "l_foot", "l_toe", "r_thigh", "r_calf", "r_foot", "r_toe"];
            int[] parents = [-1, 0, 1, 2, 3, 2, 5, 6, 7, 2, 9, 10, 11, 0, 13, 14, 15, 0, 17, 18, 19];
            for (int i = 0; i < names.Length; ++i)
                _nodes[Int(528 + i*4)] = (names[i], parents[i] < 0 ? -1 : Int(528 + parents[i]*4));
            return;
        }
        if (Int(4) == 0x10200 || Name(40).Contains("generic", StringComparison.OrdinalIgnoreCase))
        {
            int commands = Int(0x64), nodes = Int(0x74);
            int start = (0xE0 + commands + Int(0x6C) + 3) & ~3;
            if (nodes is < 0 or > 4096 || commands < 0 || commands > data.Length - 0xE0) return;
            var lookup = new Dictionary<int, int>();
            int[] cursors = [0, 0];
            for (int p = 0xE0; p < 0xE0 + commands - 1;)
            {
                byte raw = data[p++];
                int op = raw & 127;
                if (op == 12) { p += 2; continue; }
                if (op > 2) break;
                int end = cursors[raw >> 7] += op == 0 ? 12 : op == 1 ? 16 : 28;
                if (op != 0) lookup[end] = data[p];
                p++;
            }
            int Matrix(int n) => n < 0 || n >= nodes ? -1 : lookup.GetValueOrDefault(Int(start + 48*n + 40), -1);
            for (int i = 0; i < nodes; i++)
                if (Matrix(i) >= 0) _nodes[Matrix(i)] = (Name(start + i*48), Matrix(Int(start + i*48 + 44)));
            return;
        }

        int count = Int(100), table = Int(112), blocks = Int(116), b = 0;
        if (count is < 1 or > 256 || blocks <= 0 || table <= 0) return;
        for (int i = 0; i < count && b < Int(blocks); i++)
        {
            int meta = table + 12*i;
            if ((Int(meta+8) & 4) == 0) continue;
            uint kind = BitConverter.ToUInt32(data, meta+4);
            int block = blocks + Int(blocks + 4 + b++ * 4);
            int fields = block;
            int Bone(int slot) => slot < 0 ? -1 : Int(fields + slot*4);
            void Add(int slot, string role, int parent)
            {
                int index = Bone(slot);
                if (index >= 0) _nodes.TryAdd(index, (role, Bone(parent)));
            }
            switch (kind)
            {
                case 0xC5E45DCF:
                    int offset = block + Int(block+24);
                    for (int j = 0; j < Math.Min(Int(block), 256); j++)
                    {
                        int at = offset + 48*j;
                        int index = BitConverter.ToInt16(data, at+36);
                        if (index >= 0) _nodes[index] = (Name(at), BitConverter.ToInt16(data, at+38));
                    }
                    break;
                case 0x7E916D6A: case 0x70EA5DF2:
                    fields += 88;
                    Add(0,"pelvis",-1); Add(1,"spine",0); Add(2,"spine1",1);
                    Add(3,"spine2",2); Add(4,"neck",3); Add(5,"head",4);
                    if (kind == 0x7E916D6A) Add(6,"neck_aux",3);
                    break;
                case 0x47CBEBDB: case 0xA556994F:
                    bool ikLeg = kind == 0xA556994F;
                    fields += ikLeg ? 144 : 96;
                    for (int side = 0; side < 2; ++side)
                    {
                        string s = side == 0 ? "l_" : "r_";
                        int thigh = ikLeg ? 4 + side*2 : side*4;
                        int foot = ikLeg ? 2 + side : thigh + 2;
                        Add(thigh,s+"thigh",8); Add(thigh+1,s+"calf",thigh);
                        Add(foot,s+"foot",thigh+1); Add(ikLeg ? side : foot+1,s+"toe",foot);
                    }
                    break;
                case 0xE01F4F4D: case 0xF0AD5C8E:
                    bool ikArm = kind == 0xF0AD5C8E;
                    fields += ikArm ? 192 : 144;
                    for (int side = 0; side < 2; ++side)
                    {
                        string s = side == 0 ? "l_" : "r_";
                        int clav = ikArm ? side : side*4;
                        int upper = ikArm ? 4+side : clav+1, fore = ikArm ? 6+side : clav+2;
                        Add(clav,s+"clavicle",12); Add(upper,s+"upperarm",clav);
                        Add(fore,s+"forearm",upper); Add(ikArm ? 2+side : clav+3,s+"hand",fore);
                        Add(8+side*2,s+"fore_twist0",fore); Add(9+side*2,s+"fore_twist1",fore);
                    }
                    break;
                case 0xE7D9A8D3: case 0xE7A8F925: case 0xE78254B9: case 0xAFEB6A28:
                    fields += 360;
                    for (int finger = 0; finger < 10; finger++)
                    {
                        int parent = finger < 5 ? 30 : 31;
                        int baseSlot = finger switch { 0 => 0, 5 => 1, < 5 => finger+1, _ => finger };
                        for (int joint = 0; joint < 3; joint++)
                        {
                            int slot = kind is 0xAFEB6A28 or 0xE78254B9 ? finger*3+joint : baseSlot+10*joint;
                            Add(slot,(finger < 5 ? "l" : "r") + $"_finger_{finger%5}_{joint}",parent);
                            parent = slot;
                        }
                    }
                    break;
            }
        }
    }
}
