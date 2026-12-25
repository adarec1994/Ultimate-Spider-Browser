using System;
using System.Collections.Generic;

namespace SpiderBrowser.Combat;

internal static class Coop
{
    public const float Harder = 1.5f;

    private static readonly HashSet<string> Waits = new(StringComparer.OrdinalIgnoreCase)
    {
        "time_to_attack", "min_time_to_attack", "attack_timer_min", "attack_timer_max", "timer_attack_0", "timer_attack_1", "shot_interval", "jump_interval", "big_jump_interval",
        "ranged_delay", "chopper_min_time_between_attack", "engage_timer", "idle_time_min", "prop_throw_timeout"
    };

    public static bool On { get; set; }
    public static float Fierce => On ? Harder : 1f;
    public static float Sooner(string name, float value) => On && value > 0f && Waits.Contains(name) ? value / Harder : value;
    public static int More(int count) => On ? (int)MathF.Ceiling(count * Harder) : count;
}
