using System;

namespace SpiderBrowser.Player;

internal sealed record ClipSignal(float Time, string Type, string Actor, string[] Args)
{
    internal string Arg(int i) => i < Args.Length ? Args[i] : "";
    internal bool Is(string type) => Type.Equals(type, StringComparison.OrdinalIgnoreCase);
    internal string Bone => BoneName(Actor);

    internal static string BoneName(string actor)
    {
        string name = actor.ToLowerInvariant();
        if (name.StartsWith("bip01 ")) name = name[6..];
        return name.Replace(' ', '_').Replace("toe0", "toe").Replace("foretwist", "fore_twist");
    }
}
