using System;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    [Flags]
    internal enum Verdict { Lands = 0, Lost = 1, Refused = 2, Floors = 4 }

    internal enum Timing { Early, Close, Struck }

    private const uint Beetles = 0x15, Carnages = 0x3F, Electros = 0x69, Goblins = 0x80, Rhinos = 0xC7, Sables = 0xE0, Shockers = 0xF5, Venoms = 0x1B3, Wolverines = 0x1CE;

    public string Falls { get; private set; } = "";

    public Verdict Judge(in Blow blow, Timing when)
    {
        uint brain = Body.Moves.Brain;
        if (blow.By is { } by && brain is not (0 or 0x15B or 0x156) && Body.Moves.Blocks(by))
        {
            if (brain is Goblins or Venoms or Rhinos) return Verdict.Lost;
            Body.Brace(by, blow.Way);
            return Verdict.Refused;
        }
        return brain switch
        {
            Beetles => _beetle?.Judge(blow, when),
            Carnages => _carnage?.Judge(blow, when),
            Electros => _electro?.Judge(blow, when),
            Goblins => _goblin?.Judge(),
            Rhinos => blow.By == null ? Verdict.Lands : when == Timing.Struck ? Counters("", blow, when) : Verdict.Lost,
            Sables => _sable?.Judge(blow, when),
            Shockers => Gloved(blow, when),
            Venoms => _venom?.Judge(blow, when),
            Wolverines => _wolverine?.Judge(blow, when),
            _ => null
        } ?? Verdict.Lands;
    }

    private Verdict Counters(string category, in Blow blow, Timing when)
    {
        Body.Counter(category, blow.Way, when == Timing.Struck);
        return Verdict.Refused;
    }

    private Verdict Topples(string category, Timing when)
    {
        if (when != Timing.Struck && Body.Stance == Stance.Reeling) return Verdict.Lands;
        Falls = category;
        return Verdict.Floors;
    }

    private static bool Grabs(string attack, string reaction) => attack is "Grab1" or "Grab2" or "Grab3" ||
        Array.Exists(["Grab3_Punch_By_Venom", "Grab3_Grab_By_Venom", "Fd_Grab_By_Venom"], n => n.Equals(reaction, StringComparison.OrdinalIgnoreCase));

    public bool Flinches => _venom?.Flinches ?? true;

    public void Reels()
    {
        if (Body.Standing) _electro?.Stagger();
    }
}
