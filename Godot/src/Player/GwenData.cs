using Godot;

namespace SpiderBrowser.Player;

internal static class GwenData
{
    internal static readonly GuestKit Kit = new("gwen", "res://characters/spider_gwen")
    {
        Punches = ["BIP01 R HAND", "BIP01 L HAND", "BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT"],
        Kicks = ["BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT"],
        Dives = new() { ["airpunch0"] = "BIP01 R HAND", ["airpunch1"] = "BIP01 R HAND", ["airpunch2"] = "BIP01 L HAND", ["airkick0"] = "BIP01 R FOOT", ["airkick1"] = "BIP01 R FOOT", ["airkick2"] = "BIP01 R FOOT" },
        Cast = GwenVoice.Cast,
        Tint = Color.Color8(0xF0, 0x7A, 0xB8), Bubble = new("ff3f9e", "ff3f9e", "ffffff", "35e0d0", "ffffff")
    };
}
