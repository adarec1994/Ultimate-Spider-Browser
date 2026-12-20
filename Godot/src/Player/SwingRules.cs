using System;
using System.Collections.Generic;
using System.IO;
using Godot.Collections;
using SpiderBrowser.Models;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

internal static class SwingRules
{
    internal static Map Read(byte[] data, IReadOnlyDictionary<uint, string> names, Map states)
    {
        var groups = new Map();
        var lead = new Map();
        uint launch = GameAssets.Hash("Swing_Launch");
        uint exit = GameAssets.Hash("Jump_From_Swing");
        uint cycle = GameAssets.Hash("SWING");
        uint cycleState = GameAssets.Hash("Swing_Cycle_A");
        uint Word(int p) => BitConverter.ToUInt32(data, p);
        float Scalar(int p) => BitConverter.ToSingle(data, p);
        string Name(int p) => names.GetValueOrDefault(Word(p), "");
        bool IsVector(int p, int limit) => p >= 0 && p <= data.Length - 16 &&
            Word(p) <= limit && Word(p) == Word(p + 8) && data[p + 12] == 1;

        var groupOf = new System.Collections.Generic.Dictionary<uint, uint>();
        for (int p = 0; p <= data.Length - 144; p += 4)
        {
            if (Word(p) != 0x212) continue;
            groupOf[Word(p + 4)] = Word(p + 8);
            if (IsVector(p + 96, 1) && Word(p + 96) == 1 && Word(p + 132) == 104 &&
                (Word(p + 120) == cycle || Word(p + 120) == cycleState))
                lead[Name(p + 4)] = Scalar(p + 140);
        }

        for (int p = 0; p <= data.Length - 164; p += 4)
        {
            if (Word(p) != 0x213 || !IsVector(p + 104, 32)) continue;
            uint group = Word(p + 4);
            if (group != launch && group != exit) continue;
            int cursor = p + 124;
            while (cursor <= data.Length - 44 && cursor < p + 1024 &&
                !(IsVector(cursor, 16) && groupOf.GetValueOrDefault(Word(cursor + 24)) == group))
                cursor += 4;
            if (cursor >= p + 1024 || cursor > data.Length - 44) continue;
            if (group == launch && Word(cursor - 56) == 104)
                lead["Swing_Launch"] = Scalar(cursor - 48);

            var rules = new Array<Map>();
            for (int i = 0; i < Word(p + 104); i++)
            {
                if (!IsVector(cursor, 16)) break;
                int n = (int)Word(cursor);
                if (cursor + 40 + n * 16 > data.Length) break;
                var parameters = new int[n];
                var bounds = new float[n * 2];
                for (int j = 0; j < n; ++j)
                {
                    int cond = cursor + 40 + n * 4 + j * 12;
                    parameters[j] = (int)Word(cond);
                    bounds[2 * j] = Scalar(cond + 4);
                    bounds[2 * j + 1] = Scalar(cond + 8);
                }
                var choices = new Map();
                string previous = Word(cursor + 32) == 0 ? "" : Name(cursor + 32);
                string target = Name(cursor + 24);
                bool weighted = Word(cursor + 20) != 0;
                cursor += 44 + 16 * n;
                if (weighted)
                {
                    if (!IsVector(cursor, 16)) break;
                    int count = (int)Word(cursor);
                    if (cursor + 16 + 12 * count > data.Length) break;
                    for (int j = 0; j < count; ++j)
                    {
                        int pair = cursor + 16 + count * 4 + j * 8;
                        string state = Name(pair);
                        if (states.ContainsKey(state)) choices[state] = Scalar(pair + 4);
                    }
                    cursor += 20 + count * 12;
                }
                else if (states.ContainsKey(target)) choices[target] = 1f;
                if (choices.Count > 0)
                    rules.Add(new Map { ["previous"] = previous, ["parameters"] = parameters,
                        ["bounds"] = bounds, ["choices"] = choices });
            }
            if (rules.Count == Word(p + 104))
                groups[group == launch ? "Swing_Launch" : "Jump_From_Swing"] = rules;
        }
        if (groups.Count != 2 || !lead.ContainsKey("Swing_Launch"))
            throw new InvalidDataException("Incomplete Spider-Man swing selectors.");
        groups["lead_frames"] = lead;
        return groups;
    }
}
