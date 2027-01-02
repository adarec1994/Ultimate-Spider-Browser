using Godot;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class GirlData
{
    private static readonly string[] Wordless = ["ko", "hit", "grunt", "biped_physics_start", "breath", "kick_s", "exert_s", "exert_m", "exert_w", "exert_big", "kick_big", "kick_m", "pound", "jump_launch", "jump_double", "s07_the_hero"];

    internal static readonly GuestKit Kit = new("girl", "res://characters/spider_girl")
    {
        Punches = ["BIP01 R HAND", "BIP01 L HAND", "BIP01 L FOOT", "BIP01 R HAND", "BIP01 R FOOT"],
        Kicks = ["BIP01 R FOOT", "BIP01 L HAND", "BIP01 L FOOT", "BIP01 L FOOT", "BIP01 R HAND"],
        Dives = new() { ["airpunch0"] = "BIP01 R HAND", ["airpunch1"] = "BIP01 R HAND", ["airpunch2"] = "BIP01 L HAND", ["airkick0"] = "BIP01 R FOOT", ["airkick1"] = "BIP01 R FOOT", ["airkick2"] = "BIP01 R FOOT" },
        Air = new()
        {
            ["JumpFromSwingNormal1"] = ["let1", "let2", "let3", "let4"], ["JumpFromSwingFlail"] = ["flail1", "flail2"], ["JumpFromSwingNormal2"] = ["let1", "let2", "let3", "let4"],
            ["JumpFromSwingFlip2"] = ["spin1", "spin2"], ["JumpFromSwingFlip3"] = ["spin3", "flail1", "flail2"], ["JumpFromSwingFlip1"] = ["high1", "high2"],
            ["ForwardToSwing"] = ["web1", "web2", "web3", "web4"], ["FrontRightSideToSwing"] = ["web1", "web3", "web4"], ["FrontLeftSideToSwing"] = ["web2", "web3", "web4"],
            ["RightSideToSwing"] = ["side1", "side2"], ["LeftSideToSwing"] = ["side1", "side2"], ["BackRightSideToSwing"] = ["turn1", "turn2"], ["BackLeftSideToSwing"] = ["turn1", "turn2"], ["BackToSwing"] = ["turn1", "turn2"],
            ["JumpToSwing"] = ["leap"], ["JumpToSwingLaunch"] = ["leapgrab"],
            ["LaunchDoubleJump"] = ["flip", "flip2"], ["LaunchDoubleJumpRev"] = ["fliprev"], ["DiveFall"] = ["dive"], ["DiveFallCycle"] = ["divehold"],
            ["FallZipJump"] = ["zip"], ["ZipJumpPull"] = ["zipup"], ["IdleZipLineToFly"] = ["zipfly"],
            ["StdJumpLandToRun"] = ["landrun"], ["IdlJumpLandToRun"] = ["landrun"], ["BlowFGetU"] = ["rise"], ["DiveToRoll"] = ["roll"], ["BigFallHF"] = ["bigland"], ["SoftJmpLand"] = ["softland"], ["FdWebTieStart"] = ["tie"], ["FdWebYank"] = ["yank"]
        },
        Speaks = "res://characters/spider_gwen", Cast = GwenVoice.Cast.Where(c => Wordless.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value),
        Tint = Color.Color8(0x7C, 0x86, 0xFF), Bubble = new("2a2f9a", "e0342e", "ffffff", "7c86ff", "ffffff"), TwinZip = true, Earns = true
    };
}
