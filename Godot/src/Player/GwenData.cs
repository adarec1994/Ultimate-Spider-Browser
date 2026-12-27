using Godot;

namespace SpiderBrowser.Player;

internal static class GwenData
{
    internal static readonly GuestKit Kit = new("gwen", "res://characters/spider_gwen")
    {
        Punches = ["BIP01 R HAND", "BIP01 L HAND", "BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT"],
        Kicks = ["BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT", "BIP01 R FOOT"],
        Dives = new() { ["airpunch0"] = "BIP01 R HAND", ["airpunch1"] = "BIP01 R HAND", ["airpunch2"] = "BIP01 L HAND", ["airkick0"] = "BIP01 R FOOT", ["airkick1"] = "BIP01 R FOOT", ["airkick2"] = "BIP01 R FOOT" },
        Air = new()
        {
            ["JumpFromSwingNormal1"] = ["exit1", "flair4"], ["JumpFromSwingFlail"] = ["flair1", "flair2", "flair3"], ["JumpFromSwingNormal2"] = ["exit2", "exit3", "exit4", "exit5"],
            ["JumpFromSwingFlip2"] = ["exit6", "exit7", "exit8", "exit9"], ["JumpFromSwingFlip3"] = ["exit11", "exit12", "exit15"], ["JumpFromSwingFlip1"] = ["exit10", "exit13", "exit14"],
            ["ForwardToSwing"] = ["grab"], ["BackToSwing"] = ["grab"],
            ["FrontRightSideToSwing"] = ["grabr"], ["RightSideToSwing"] = ["grabr"], ["BackRightSideToSwing"] = ["grabr"],
            ["FrontLeftSideToSwing"] = ["grabl"], ["LeftSideToSwing"] = ["grabl"], ["BackLeftSideToSwing"] = ["grabl"],
            ["JumpToSwing"] = ["leap"], ["JumpToSwingLaunch"] = ["leapgrab"],
            ["LaunchDoubleJumpRev"] = ["fliprev"], ["DiveFall"] = ["dive"], ["DiveFallCycle"] = ["divehold"],
            ["FallZipJump"] = ["zip"], ["ZipJumpPull"] = ["zipup"], ["IdleZipLineToFly"] = ["zipfly"]
        },
        Cast = GwenVoice.Cast,
        Tint = Color.Color8(0xF0, 0x7A, 0xB8), Bubble = new("ff3f9e", "ff3f9e", "ffffff", "35e0d0", "ffffff"), TwinZip = true, Holds = new("phone", "twitch1", 0.1f, 10.1f)
    };
}
