using Godot;

namespace SpiderBrowser.Player;

internal static class MilesData
{
    internal static readonly GuestKit Kit = new("miles", "res://characters/miles_morales")
    {
        Punches = ["BIP01 R HAND", "BIP01 L FOOT", "BIP01 R HAND", "BIP01 R FOOT", "BIP01 R HAND"],
        Kicks = ["BIP01 L FOOT", "BIP01 R FOOT", "BIP01 L FOOT", "BIP01 R FOOT", "BIP01 R FOOT"],
        Dives = new() { ["airpunch0"] = "BIP01 R HAND", ["airpunch1"] = "BIP01 R HAND", ["airpunch2"] = "BIP01 R HAND", ["airkick0"] = "BIP01 R FOOT", ["airkick1"] = "BIP01 R FOOT", ["airkick2"] = "BIP01 R FOOT" },
        Cast = MilesVoice.Cast,
        Tint = Color.Color8(0xF0, 0x4A, 0x48), Bubble = new("0b090f", "e8202c", "ff3038", "ffd21f", "ff3038", 1f), Shocks = true
    };
}
