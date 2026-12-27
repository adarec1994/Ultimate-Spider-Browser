using Godot;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class ClipMarks
{
    internal static void Keep(Animation clip, ClipSignal[] signals)
    {
        foreach (var (type, key) in new[] { ("ANIM_ACTION", "action_times"), ("ATTACK", "attack_times"), ("CMBT_CHAIN", "chain_times") })
        {
            float[] times = [.. signals.Where(e => e.Is(type)).Select(e => e.Time).Distinct().Order()];
            if (times.Length > 0) clip.SetMeta(key, times);
            else if (clip.HasMeta(key)) clip.RemoveMeta(key);
        }
    }
}
