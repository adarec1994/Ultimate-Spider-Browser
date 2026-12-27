using Godot;
using SpiderBrowser.Combat;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class AgentVenom
{
    private const float Smells = 30f, Sniffs = 0.1f, Normal = 17f;
    private const int Snack = 15, Feast = 35;
    private IReadOnlyList<Attack>[] _born = [[], [], [], [], [], [], []];
    private float _sniff;
    private float _reach = 1f;
    private static bool s_told;

    internal Vector3 Core => Middle;
    internal Evolution? Growth => Afar == null ? Evolution.Mine : null;
    private float Of(Gene gene) => Growth?.Value(gene) ?? 1f;

    public int Evo => Growth?.Evo ?? 0;
    public string[] Traits => [.. Evolution.Traits.Select(t => t.Gene.ToString())];
    public int GeneLevel(string gene) => Growth?.Level(Enum.Parse<Gene>(gene)) ?? 0;
    public bool Evolve(string gene) => Growth?.Buy(Enum.Parse<Gene>(gene)) == true;
    public void GainEvo(int points) => Gains(points);

    private void Sprouts()
    {
        if (Growth is not { } growth) return;
        growth.Changed += Matures;
        Health.Refill(growth.Value(Gene.Health));
        Matures();
    }

    private void Matures()
    {
        float most = Of(Gene.Health), before = Health.Most;
        if (most != before)
        {
            float points = Health.Points;
            Health.Widen(most);
            Health.Set(points + MathF.Max(0f, most - before));
        }
        _sprint = Of(Gene.Speed);
        _reach = Of(Gene.Tendril);
        float[] strength = [Of(Gene.Combo), Of(Gene.Muscle), _reach, Of(Gene.Combo), Of(Gene.Combo), Of(Gene.Combo), Of(Gene.Combo)];
        _arsenal = [.. _born.Select((attacks, i) => (IReadOnlyList<Attack>)[.. attacks.Select(a => a with { Damage = a.Damage * strength[i] })])];
        Repertoire = _arsenal[(int)_stance];
    }

    private void Gains(int points)
    {
        if (Growth is not { } growth || points <= 0) return;
        growth.Gain(points);
        City?.Hud?.Earns(points);
        if (s_told || !growth.Raw || !growth.Ready) return;
        s_told = true;
        City?.Hud?.Say("YOU CAN EVOLVE! HOLD \"G\" AND PRESS \"SPACE\"", 6f);
    }

    private void Hunts(float dt)
    {
        if (Growth is not { } growth) return;
        growth.Advance(dt);
        if ((_sniff -= dt) > 0f || City is not { Life: { } life } city) return;
        _sniff = Sniffs;
        life.Tally(Middle, Smells, (at, worth) => EvoDrop.Spill(city, this, at, worth));
    }

    private protected override float Starving => Health.Most / 200f;
    private protected override float WallPace(string state) => Runs(state) ? Math.Clamp(_sprint / Normal, 0.7f, 1.15f) : 1f;
    private protected override float Tempo(string state) => state switch
    {
        AgentData.Sprint => Math.Clamp(_sprint / Normal, 0.76f, 1.12f),
        "agent_holdsprint" or "agent_carrysprint" or "agent_gunsprint" or "agent_lansprint" or "agent_snisprint" or "agent_pulsprint" or "agent_gunsprintfire" or "agent_lansprintfire" or "agent_snisprintfire" or "agent_pulsprintfire" => Math.Clamp(_sprint / Normal, 0.76f, 1.12f),
        _ => 1f
    };
}
