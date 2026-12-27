using System;
using System.Linq;

namespace SpiderBrowser.Story;

internal sealed record Chapter(int Number, string Script, string Title);

internal static class Chapters
{
    private static readonly Chapter[] All =
    [
        new(1, "S01_FATHERS_PRIDE", "Father's Pride"), new(2, "S02_WORKOUT", "Workout"), new(3, "V01_FEEDING_TIME", "Feeding Time"),
        new(4, "V02_WOLVERINE", "Venom vs. Wolverine"), new(5, "S03_RHINO_RAMPAGE_ENC", "Rhino Rampage"), new(6, "S04_RHINO_BEATDOWN", "Rhino Beatdown"),
        new(7, "V03_THROW_DOWN", "Throw Down"), new(8, "S05_SKY_CHASE", "Sky Chase"), new(9, "S06_SKYSCRAPER_BATTLE", "Skyscraper Battle"),
        new(10, "S07_GG_VS_SPIDEY", "Spider-Man vs. Green Goblin"), new(11, "S08_CLASS_TRIP", "Class Trip"), new(15, "V07_ELECTRO_CHASE", "Electro Chase"),
        new(16, "V08_ELECTRO_FINALE", "Electro Finale"), new(17, "V09_GREAT_ESCAPE", "The Great Escape"), new(18, "V10_BEETLE_BATTLE", "Beetle Battle"),
        new(19, "S10_SPIDEY_VS_SABLE", "Spider-Man vs. Silver Sable"), new(20, "S11_DEFEND_SABLE", "Defend Silver Sable"),
        new(23, "V12_VENVSCAR", "Venom vs. Carnage"), new(22, "S13_FINAL_BATTLE", "The Final Battle")
    ];

    public static int Count => All.Length;

    public static Chapter? Of(string script) => Array.Find(All, c => c.Script.Equals(script, StringComparison.OrdinalIgnoreCase));

    public static int Place(Chapter chapter) => Array.IndexOf(All, chapter) + 1;

    public static string Cover(Chapter chapter) => $"chapter_{Place(chapter):00}";

    public static int Reached(int story) => Array.FindIndex(All, c => c.Number == story) + 1;

    private static readonly (string Start, string Doing, string Picture)[] Deeds =
    [
        ("VMG_HOT_PURSUIT", "Playing Hot Pursuit", "pursuit"), ("TRICK_RACE", "Racing for a medal", "race"), ("VENOM_TRICK_RACE", "Racing for a medal", "race"),
        ("LM_STORM_RACES", "Racing the Human Torch", "torch"), ("SH01_", "Breaking up a gang war", "fight"), ("SH02_", "Stopping a break-in", "fight"), ("SH03_", "Chasing a purse snatcher", "fight"),
        ("SH07_", "Stopping a road rager", "fight"), ("SH09_", "Chasing a thief on foot", "fight"), ("PN01_", "Saving someone from a fall", "city"), ("PN04_", "Stopping a mugging", "fight"),
        ("PN05_", "Stopping a robbery", "fight"), ("PN06_", "Joining a police chase", "city"), ("PN07_", "Helping the police in a shootout", "fight"), ("PN11_", "Chasing a getaway car", "city"),
        ("PN12_", "Rushing someone to hospital", "city"), ("PN17_", "Stopping a robbery", "fight"), ("BOSS_ENCOUNTER", "Fighting a boss", "fight"), ("CREDITS", "Watching the credits", "")
    ];

    public static (string Doing, string Picture)? Deed(string script)
    {
        int tour = script.IndexOf("_COMBAT_TOUR", StringComparison.OrdinalIgnoreCase);
        if (tour > 0)
        {
            string level = script[(tour + "_COMBAT_TOUR".Length)..];
            return ($"{char.ToUpperInvariant(script[0])}{script[1..tour].ToLowerInvariant()} combat tour {(level.Length == 0 ? "1" : level)}", "fight");
        }
        foreach (var (start, doing, picture) in Deeds)
            if (script.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return (doing, picture);
        return null;
    }
}
