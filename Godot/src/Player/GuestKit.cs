using Godot;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

internal sealed record WebLook(string Glass, string Rim, string Thread, string Storm, string Emblem, float Bolts = 0f)
{
    internal Color Flare => new(Rim);
}

internal sealed record Handheld(string Art, string Clip, float From, float To);

internal sealed record GuestKit(string Prefix, string Home)
{
    internal required string[] Punches { get; init; }
    internal required string[] Kicks { get; init; }
    internal required Dictionary<string, string> Dives { get; init; }
    internal required Dictionary<string, (string Lines, float Gain)> Cast { get; init; }
    internal Dictionary<string, string[]> Air { get; init; } = [];
    internal required Color Tint { get; init; }
    internal required WebLook Bubble { get; init; }
    internal bool Shocks { get; init; }
    internal bool TwinZip { get; init; }
    internal bool Earns { get; init; }
    internal Handheld? Holds { get; init; }

    internal string Moves => Home + "/moves.res";
    internal string Speaks { get; init; } = "";
    internal string Voice => (Speaks.Length > 0 ? Speaks : Home) + "/voice.res";
    internal string Clip(string name) => $"{Prefix}_{name}";
}
