using System;
using System.Collections.Generic;

namespace SpiderBrowser.Combat;

internal static class Teams
{
    public static IEnumerable<string> All => Names;
    private static readonly string[] Names =
    [
        "SPIDERMAN", "VENOM", "BOSS", "NONATTACK_BOSS", "SHIELD", "POLICE", "GANG_SKULLS", "GANG_HELLIONS", "GANG_FTB", "GANG_SKINHEAD", "GANG_MERC",
        "GANG_SRK", "TRASK", "CIVILIAN", "PEDESTRIAN"
    ];
    private const int Good = 1 << 0 | 1 << 4 | 1 << 5, Venom = 1 << 1, Dull = 1 << 3, Street = 1 << 13 | 1 << 14, Everybody = (1 << 15) - 1, Bad = Everybody & ~Good & ~Street,
        Gangs = 1 << 8 | 1 << 9 | 1 << 10 | 1 << 11;
    private static readonly int[] Foes =
    [
        Bad & ~Dull, Everybody & ~Venom, 1 << 0 | 1 << 4 | Venom, 1 << 0 | 1 << 4 | Venom, Bad, Bad, Good | Venom | 1 << 7, Good | Venom | 1 << 6,
        Good | Venom | Gangs & ~(1 << 8), Good | Venom | Gangs & ~(1 << 9), Good | Venom | Gangs & ~(1 << 10), Good | Venom | Gangs & ~(1 << 11), Good, Bad, Bad,
        Good
    ];

    private const int Wicked = Bad & ~Venom;
    private static readonly int[] Friends =
    [
        Good, 0, Wicked, Wicked, Good, Good, Wicked & ~(1 << 7), Wicked & ~(1 << 6), Wicked & ~Gangs | 1 << 8, Wicked & ~Gangs | 1 << 9, Wicked & ~Gangs | 1 << 10, Wicked & ~Gangs | 1 << 11,
        Bad, Good | Street, Good | Street, 0
    ];

    private static int Index(string team)
    {
        int index = Array.FindIndex(Names, n => n.Equals(team, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? Names.Length : index;
    }

    public static bool Hostile(string one, string other)
    {
        int them = Index(other);
        return them < Names.Length ? (Foes[Index(one)] & 1 << them) != 0 : (Good & 1 << Index(one)) != 0;
    }

    public static bool Friendly(string one, string other) => Index(other) is var them && them < Names.Length && (Friends[Index(one)] & 1 << them) != 0;

    public static bool Bystander(string team) => (Street & 1 << Index(team)) != 0;
}
