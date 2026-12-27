using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal enum Gene { Health, Feed, Speed, Leap, Combo, Muscle, Tendril, Power, Thrift, Rifle, Launcher, LaunchPower, LaunchThrift, Sniper, SnipePower, SnipeThrift, Pulse, PulsePower, PulseThrift }

internal sealed record Trait(Gene Gene, string Name, string Branch, string Art, string Told, Func<float, string> Shows, float Price, float[] Values, Gene? Needs = null)
{
    private static readonly int[] Prices = [40, 90, 180, 320, 550];
    private Texture2D? _icon;
    internal Texture2D? Icon => _icon ??= ResourceLoader.Exists(Evolution.Art + Art + ".res") ? GD.Load<Texture2D>(Evolution.Art + Art + ".res") : null;
    internal int Most => Values.Length - 1;
    internal int Cost(int level) => level >= Most ? 0 : (int)MathF.Round(Prices[Math.Min(level, Prices.Length - 1)] * Price / 5f) * 5;
}

internal sealed class Evolution
{
    internal const string Art = "res://characters/agent_venom/skill_";
    private const string File = "user://evolution.cfg", Section = "agent_venom";
    private const float Settles = 1.5f;

    private static string Share(float value) => $"{MathF.Round(100f * value)}%";
    internal static readonly Trait[] Traits =
    [
        new(Gene.Health, "VITALITY", "BODY", "health", "MORE HEALTH", v => $"{v:0} HEALTH", 1f, [60f, 85f, 115f, 150f, 190f, 240f]),
        new(Gene.Feed, "APPETITE", "BODY", "feed", "HEAL MORE WHEN YOU CONSUME", v => $"+{v:0} PER MEAL", 0.8f, [10f, 16f, 24f, 33f, 43f, 55f]),
        new(Gene.Speed, "SPEED", "MOVEMENT", "speed", "SPRINT FASTER", v => $"{v * 3.6f:0} KM/H", 0.8f, [11.8f, 13f, 14.3f, 15.6f, 17f, 19.5f]),
        new(Gene.Leap, "LEAP", "MOVEMENT", "leap", "JUMP HIGHER", v => $"{34f * v:0} M LEAP", 0.8f, [0.45f, 0.55f, 0.68f, 0.84f, 1f, 1.2f]),
        new(Gene.Combo, "COMBO", "SKILLS", "fists", "PUNCHES HIT HARDER", Share, 1.2f, [0.35f, 0.5f, 0.65f, 0.82f, 1f, 1.3f]),
        new(Gene.Muscle, "BRUTE", "SKILLS", "brute", "BRUTE HITS HARDER, THROWS GO FURTHER", Share, 1.2f, [0.4f, 0.55f, 0.7f, 0.85f, 1f, 1.3f]),
        new(Gene.Tendril, "TENDRIL", "SKILLS", "tendril", "WHIP AND WHIP GRAB REACH FURTHER", v => $"{14f * v:0} M GRAB", 1f, [0.45f, 0.58f, 0.72f, 0.86f, 1f, 1.25f]),
        new(Gene.Power, "DAMAGE", "RIFLE", "power", "EACH SHOT HITS HARDER", v => $"{v:0.0} DAMAGE", 1f, [1.2f, 1.7f, 2.3f, 3f, 3.9f, 5.2f]),
        new(Gene.Thrift, "BLOOD PRICE", "RIFLE", "thrift", "EACH SHOT COSTS LESS HEALTH", v => $"-{v:0.0} HP A SHOT", 1f, [1.6f, 1.3f, 1f, 0.75f, 0.5f, 0.3f]),
        new(Gene.Rifle, "RIFLE", "RIFLE", "rifle", "RAPID FIRE. HOLD AIM TO LOCK ON", _ => "UNLOCKED", 0f, [1f]),
        new(Gene.Launcher, "LAUNCHER", "LAUNCHER", "launcher", "LOBS GRENADES THAT BLOW UP CROWDS", v => v > 0f ? "UNLOCKED" : "LOCKED", 10f, [0f, 1f]),
        new(Gene.LaunchPower, "DAMAGE", "LAUNCHER", "power", "BIGGER BOOMS", v => $"{v:0} DAMAGE", 1.2f, [11f, 15f, 20f, 27f, 36f, 48f], Gene.Launcher),
        new(Gene.LaunchThrift, "BLOOD PRICE", "LAUNCHER", "thrift", "EACH GRENADE COSTS LESS HEALTH", v => $"-{v:0.0} HP A SHOT", 1.2f, [9f, 7.5f, 6f, 4.8f, 3.6f, 2.5f], Gene.Launcher),
        new(Gene.Sniper, "SNIPER", "SNIPER", "sniper", "HOLD AIM FOR THE SCOPE. HUGE RANGE", v => v > 0f ? "UNLOCKED" : "LOCKED", 15f, [0f, 1f]),
        new(Gene.SnipePower, "DAMAGE", "SNIPER", "power", "EACH ROUND HITS HARDER", v => $"{v:0} DAMAGE", 1.3f, [12f, 17f, 24f, 34f, 46f, 62f], Gene.Sniper),
        new(Gene.SnipeThrift, "BLOOD PRICE", "SNIPER", "thrift", "EACH ROUND COSTS LESS HEALTH", v => $"-{v:0.0} HP A SHOT", 1.3f, [8f, 6.5f, 5.2f, 4f, 3f, 2f], Gene.Sniper),
        new(Gene.Pulse, "PULSE", "PULSE", "pulse", "HOLD TO CHARGE A HOMING PULSE", v => v > 0f ? "UNLOCKED" : "LOCKED", 20f, [0f, 1f]),
        new(Gene.PulsePower, "DAMAGE", "PULSE", "power", "A FULL CHARGE HITS HARDER", v => $"{v:0} DAMAGE", 1.4f, [18f, 25f, 34f, 46f, 62f, 82f], Gene.Pulse),
        new(Gene.PulseThrift, "BLOOD PRICE", "PULSE", "thrift", "EACH PULSE COSTS LESS HEALTH", v => $"-{v:0.0} HP A SHOT", 1.4f, [10f, 8.2f, 6.6f, 5.2f, 3.9f, 2.7f], Gene.Pulse)
    ];

    private static Evolution? s_mine;
    internal static Evolution Mine => s_mine ??= new Evolution().Fill(Old());
    private Action? _keeper;

    private readonly int[] _levels = new int[Traits.Length];
    private float _unkept = -1f;

    internal int Evo { get; private set; }
    internal int Earned { get; private set; }
    internal event Action? Changed;

    internal int Level(Gene gene) => _levels[(int)gene];
    internal float Value(Gene gene) => Traits[(int)gene].Values[_levels[(int)gene]];
    internal int Cost(Gene gene) => Traits[(int)gene].Cost(_levels[(int)gene]);
    internal bool Barred(Gene gene) => Traits[(int)gene].Needs is { } needs && Level(needs) == 0;
    internal bool Full(Gene gene) => _levels[(int)gene] >= Traits[(int)gene].Most;
    internal bool Affords(Gene gene) => !Barred(gene) && !Full(gene) && Evo >= Cost(gene);
    internal bool Ready => Traits.Any(t => Affords(t.Gene));
    internal bool Raw => _levels.All(l => l == 0);

    internal void Gain(int points)
    {
        if (points <= 0) return;
        (Evo, Earned, _unkept) = (Evo + points, Earned + points, Settles);
    }

    internal bool Buy(Gene gene)
    {
        if (!Affords(gene)) return false;
        Evo -= Cost(gene);
        ++_levels[(int)gene];
        Keep();
        Changed?.Invoke();
        return true;
    }

    internal void Advance(float dt)
    {
        if (_unkept >= 0f && (_unkept -= dt) < 0f) Keep();
    }

    internal void Keep()
    {
        _unkept = -1f;
        if (_keeper != null)
        {
            _keeper();
            return;
        }
        using var file = new ConfigFile();
        foreach (var (name, value) in Give()) file.SetValue(Section, name, value);
        if (file.Save(File) != Error.Ok) GD.PushWarning("[Evolution] Could not save " + File);
    }

    internal Dictionary<string, int> Give()
    {
        var told = Traits.ToDictionary(t => t.Gene.ToString().ToLowerInvariant(), t => Level(t.Gene));
        (told["evo"], told["earned"]) = (Evo, Earned);
        return told;
    }

    internal void Take(Dictionary<string, int> told, Action keeper)
    {
        (_keeper, _unkept) = (keeper, -1f);
        Fill(told);
        Changed?.Invoke();
    }

    internal void LetGo(Action keeper)
    {
        if (_keeper != keeper) return;
        _keeper = null;
        Fill(Old());
    }

    private Evolution Fill(Dictionary<string, int> told)
    {
        (Evo, Earned) = (Math.Max(0, told.GetValueOrDefault("evo")), Math.Max(0, told.GetValueOrDefault("earned")));
        foreach (var trait in Traits) _levels[(int)trait.Gene] = Math.Clamp(told.GetValueOrDefault(trait.Gene.ToString().ToLowerInvariant()), 0, trait.Most);
        return this;
    }

    internal static Dictionary<string, int> Old()
    {
        using var file = new ConfigFile();
        return FileAccess.FileExists(File) && file.Load(File) == Error.Ok && file.HasSection(Section)
            ? file.GetSectionKeys(Section).ToDictionary(k => k, k => file.GetValue(Section, k, 0).AsInt32()) : [];
    }
}
