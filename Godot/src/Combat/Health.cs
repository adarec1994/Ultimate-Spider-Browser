using Godot;
using System;

namespace SpiderBrowser.Combat;

internal enum Harm { Plain = 1, Directed = 2, Web = 4, Shot = 5, Blast = 6, Forced = 7, Crushed = 9 }

internal readonly record struct Blow(float Amount, Harm Kind, Vector3 Way, string Reaction = "", string Dodge = "", float Radius = 0f, bool ByHero = false,
    Attack? By = null, Vector3? Spot = null)
{
    public Vector3 Push { get; init; }
    public bool Paired { get; init; }
    public float Binds { get; init; }
    public int Count { get; init; }
    private static int _count;
    public static int Next() => ++_count;
}

internal sealed class Health(float most)
{
    internal readonly record struct Record(float Points, float Tied, float MostTied, float Wears);

    public float Points { get; private set; } = most;
    public float Most { get; private set; } = most;
    public float Armour { get; set; }
    public float Scale { get; set; } = 1f;
    public bool Invulnerable { get; set; }
    public float Least { get; set; }
    public float LastBlow { get; private set; }

    public static Record? Find(byte[] entity)
    {
        const uint Unset = 0xCDCDCDCD;
        for (int at = 40; at <= entity.Length - 32; at += 4)
        {
            if (BitConverter.ToSingle(entity, at + 24) != 1000f) continue;
            float F(int i) => BitConverter.ToSingle(entity, at + 4 * i);
            if (F(0) is >= 1f and <= 10000f && F(0) == F(2) && F(1) == 0f && F(3) == 0f && F(4) == 0f && F(5) == 0f && F(7) == 0f && F(-10) == 1f)
                return at <= entity.Length - 48 && BitConverter.ToUInt32(entity, at + 40) != Unset ? new Record(F(0), F(8), F(10), F(11)) : new Record(F(0), 0f, 0f, 0f);
        }
        return null;
    }
    public float Fraction => Most > 0f ? Math.Clamp(Points / Most, 0f, 1f) : 0f;
    public bool Gone => Points <= 0f;

    public event Action? Emptied;

    public void Refill(float most)
    {
        Most = most;
        Points = most;
    }

    public void Mirror(float points, float most, bool tied) => (Points, Most, _tied) = (points, most, tied ? 1f : 0f);

    public void Refill(Record record)
    {
        Refill(record.Points);
        (_tied, _mostTied, _wears) = (record.Tied, record.MostTied, record.Wears);
    }

    private float _tied, _mostTied, _wears;
    public bool Bound => _tied > 0.001f;
    public float Tied => _tied;
    public void Bind(float points) => _tied = Math.Clamp(_tied + points, 0f, _mostTied);

    public void Advance(float dt)
    {
        if (Points > 0.001f) Bind(_wears * dt);
        if (_mends <= 0f) return;
        float share = MathF.Max(0f, 1f - _mends / _mending), more = dt * Mathf.Lerp(_first, _then, share);
        _mends -= more;
        if (Points + more >= Most) _mends = 0f;
        Add(more);
    }

    private float _mends, _mending, _first, _then;
    public void Mend(float points, float first, float then) => (_mends, _mending, _first, _then) = (points, points, first, then);
    public bool Mends => _mends > 0f;

    public void Widen(float most) => (Most, Points) = (most, Math.Min(Points, most));
    public void Set(float points) => Points = Math.Clamp(points, 0f, Most);
    public void Add(float points) => Set(Points + points);

    public float Take(in Blow blow)
    {
        if (Invulnerable || blow.Amount <= 0f) return LastBlow = 0f;
        float damage = Scale * blow.Amount + 0.5f;
        if (Scale > 0f) damage = MathF.Max(1f, damage);
        LastBlow = damage;
        float rest = damage - Armour;
        Armour = MathF.Max(0f, Armour - damage);
        if (rest > 0f) Lose(rest);
        return damage;
    }

    public void Lose(float points)
    {
        if (Gone) return;
        Points = MathF.Max(MathF.Min(Least, Points), Points - points);
        if (Gone) Emptied?.Invoke();
    }
}
