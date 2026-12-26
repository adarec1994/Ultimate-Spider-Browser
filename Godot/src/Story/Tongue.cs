using System;
using System.Collections.Generic;

namespace SpiderBrowser.Story;

internal enum Cuts { In, Level, Wait }

internal interface ILine
{
    bool Speaks { get; }
    bool Begin();
    void Stop();
}

internal sealed class Tongue
{
    public const int Low = 0, Medium = 1, High = 2;
    private static readonly List<Tongue> Talking = [];
    private readonly List<(ILine Line, Cuts Cuts, int Rank)> _queue = [];
    private ILine? _line;
    private int _rank;

    public Func<uint>? Team { get; set; }
    public HashSet<uint> Respects { get; } = [];
    public bool Busy => _line is { Speaks: true };

    public static Cuts How(string cuts) => cuts.ToUpperInvariant() switch { "WAIT" or "2" => Cuts.Wait, "INTERRUPT_LEQUAL" or "1" => Cuts.Level, _ => Cuts.In };
    public static int Worth(string rank) => rank.ToUpperInvariant() switch { "LOW" or "0" => Low, "MEDIUM" or "1" => Medium, "HIGH" or "2" => High, _ => -1 };

    public bool Ask(ILine line, Cuts cuts, int rank)
    {
        bool spoke = Busy;
        _queue.Add((line, cuts, rank));
        Advance();
        return !spoke && Busy;
    }

    public void Advance()
    {
        if (_queue.Count > 0 && Decide(_queue[0])) _queue.RemoveAt(0);
        if (!Busy) Talking.Remove(this);
        else if (!Talking.Contains(this)) Talking.Add(this);
    }

    public void Hush() => Forget(_ => true);

    public void Forget(Predicate<ILine> which)
    {
        _queue.RemoveAll(next => which(next.Line));
        if (_line == null || !which(_line)) return;
        _line.Stop();
        _line = null;
        Talking.Remove(this);
    }

    private bool Decide((ILine Line, Cuts Cuts, int Rank) next)
    {
        if (Respects.Count > 0 && Talking.Exists(t => t != this && t.Busy && t.Team?.Invoke() is { } team && Respects.Contains(team))) return next.Cuts != Cuts.Wait;
        if (Busy)
        {
            if (next.Cuts == Cuts.Wait || next.Rank == High && _rank == High) return false;
            if (next.Cuts == Cuts.In ? next.Rank <= _rank : next.Rank < _rank) return true;
            _line!.Stop();
        }
        _rank = next.Rank;
        _line = next.Line.Begin() ? next.Line : null;
        return true;
    }
}
