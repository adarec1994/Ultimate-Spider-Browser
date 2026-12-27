using Godot;

namespace SpiderBrowser.Player;

internal static class MilesData
{
    internal static readonly GuestKit Kit = new("miles", "res://characters/miles_morales")
    {
        Punches = ["BIP01 R HAND", "BIP01 L FOOT", "BIP01 R HAND", "BIP01 R FOOT", "BIP01 R HAND"],
        Kicks = ["BIP01 L FOOT", "BIP01 R FOOT", "BIP01 L FOOT", "BIP01 R FOOT", "BIP01 R FOOT"],
        Dives = new() { ["airpunch0"] = "BIP01 R HAND", ["airpunch1"] = "BIP01 R HAND", ["airpunch2"] = "BIP01 R HAND", ["airkick0"] = "BIP01 R FOOT", ["airkick1"] = "BIP01 R FOOT", ["airkick2"] = "BIP01 R FOOT" },
        Air = new()
        {
            ["JumpFromSwingNormal1"] = ["let1", "let2", "let3", "let4"], ["JumpFromSwingFlail"] = ["let5", "let6", "let7", "let1"], ["JumpFromSwingNormal2"] = ["low1", "low2", "low3", "low4"],
            ["JumpFromSwingFlip2"] = ["mid1", "mid2", "mid3"], ["JumpFromSwingFlip3"] = ["up1", "up2", "up3"], ["JumpFromSwingFlip1"] = ["high1", "high2", "high3", "high4", "high5"],
            ["ForwardToSwing"] = ["web1", "web2", "web3", "web4", "web5", "web6"], ["FrontRightSideToSwing"] = ["web1", "web2", "web3", "web4", "web5", "web6"], ["FrontLeftSideToSwing"] = ["web1", "web2", "web3", "web4", "web5", "web6"],
            ["RightSideToSwing"] = ["side1", "side2", "side3", "side4", "side5", "side6"], ["LeftSideToSwing"] = ["side1", "side2", "side3", "side4", "side5", "side6"],
            ["BackRightSideToSwing"] = ["turn1", "side2", "side4"], ["BackLeftSideToSwing"] = ["turn1", "side1", "side5"], ["BackToSwing"] = ["turn1", "side3"],
            ["JumpToSwing"] = ["leap"], ["JumpToSwingLaunch"] = ["leapgrab"],
            ["LaunchDoubleJump"] = ["flip", "flip2", "flip3"], ["LaunchDoubleJumpRev"] = ["fliprev", "fliprev2"], ["DiveFall"] = ["dive"], ["DiveFallCycle"] = ["divehold"],
            ["FallZipJump"] = ["zip"], ["ZipJumpPull"] = ["zipup"], ["IdleZipLineToFly"] = ["zipfly"]
        },
        Cast = MilesVoice.Cast,
        Tint = Color.Color8(0xF0, 0x4A, 0x48), Bubble = new("0b090f", "e8202c", "ff3038", "ffd21f", "ff3038", 1f), Shocks = true, TwinZip = true
    };
}
