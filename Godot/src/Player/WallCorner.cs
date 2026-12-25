using Godot;
using System;

namespace SpiderBrowser.Player;

internal enum Bend { None, Inside, Outside, Fence, Leap, Thin, Foot, Brink }

internal readonly record struct Reaches(float Ahead, float Room, float Near, float Tight, float Down, float Ledge);

internal sealed record WallCorner(Bend Kind, Vector3 Normal, Vector3 Point, float Apart, float Angle = 90f, float Aslant = 0f, bool Tight = false)
{
    public const float Flat = 0.7324219f;
    private const float Same = 0.9848078f, Differs = 0.92f, Bevel = 0.3826834f, Folded = -0.1736482f, Oblique = 0.5f, Leaning = 0.08726647f;
    private const float Headroom = 2f, Cramped = 0.64f;
    private static readonly Vector3 Up = Vector3.Up;

    public bool Outer => Kind is Bend.Outside or Bend.Fence or Bend.Leap or Bend.Thin or Bend.Brink;
    public bool Floor => Normal.Y > Flat;

    public static bool Along(Vector3 a, Vector3 b) => MathF.Abs(a.Dot(b)) > 0.99f;

    public static WallCorner? Inside(SpiderMan body, Vector3 at, ref Vector3 ahead, out Vector3 against)
    {
        Vector3 up = body.Wall, right = ahead.Cross(up);
        var reach = body.Inwards;
        against = Vector3.Zero;
        if (body.Ray(at, at + ahead * reach.Ahead) is not { } face) return null;
        bool floor = false;
        if (face.Normal.Y > Flat)
        {
            var before = face.Normal;
            if (body.Ray(at, at - Up * reach.Ahead) is not { } under) return null;
            face = under;
            var foot = face.Position + face.Normal * 0.025f;
            if (body.Ray(foot, foot + Up * Headroom) is not { } lid) floor = true;
            else if (lid.Position.DistanceSquaredTo(foot) < Cramped)
            {
                against = -before;
                return null;
            }
        }
        var n = face.Normal;
        floor &= n.Y > Flat;
        if (!floor && !body.Holds(face.Position, n) || up.Dot(n) > Same || Along(up, n)) return null;
        var first = up.Slide(n).Normalized();
        float side = n.Dot(right);
        var way = MathF.Abs(side) < Oblique ? first : first.Rotated(n, side > 0f ? -Leaning : Leaning);
        bool tight = false;
        Hit? landing;
        while (true)
        {
            var over = at + way * (tight ? reach.Tight : floor ? 0.5f : reach.Room);
            landing = body.Ray(over, over - n * reach.Down);
            if (landing is { } found && body.Holds(found.Position, found.Normal)) break;
            if (tight)
            {
                against = n;
                return null;
            }
            tight = true;
        }
        var clear = landing.Value.Position + landing.Value.Normal * 0.1f;
        var beside = face.Position + n * (floor ? 1f : 0.5f);
        if (body.Ray(clear, clear + landing.Value.Normal * (floor ? 1.9f : 0.9f)) != null || body.Ray(beside, beside + first * ((tight ? reach.Tight : reach.Room) + 0.1f)) != null ||
            n.Dot(up) <= Folded || body.Bounds?.Invoke(face.Position) == false)
        {
            against = n;
            return null;
        }
        if (!floor) return new(Bend.Inside, n, face.Position, tight ? reach.Near : reach.Ahead, n.Dot(up) >= Bevel ? 135f : 90f, side <= -Oblique ? 45f : side >= Oblique ? -45f : 0f, tight);
        if ((-Up).Slide(up) is var down && down.LengthSquared() > 1e-4f) ahead = down.Normalized();
        return new(Bend.Inside, Up, face.Position, reach.Ledge, Tight: tight);
    }

    public static WallCorner? Outside(SpiderMan body, Vector3 at, Vector3 up, float height, ref Vector3 ahead, out Vector3 against)
    {
        var right = ahead.Cross(up);
        var reach = body.Outwards;
        against = Vector3.Zero;
        var brink = at + ahead * reach.Ahead;
        if (body.Ray(at, brink) != null) return null;
        var below = brink - up * (height + 0.1f);
        if (body.Ray(below, below - ahead * (reach.Ahead + 1f)) is not { } face || body.Ray(brink, below - up * 0.1f) != null || face.Normal.Dot(up) >= Differs) return null;
        var n = face.Normal;
        var across = brink + ahead * (2f * SpiderMan.Gap);
        if (body.Ray(across, across - up * (height + 0.1f)) is { } same && same.Normal.Dot(up) > Same && MathF.Abs((across - same.Position).Dot(up) - height) < 0.1f) return null;
        bool top = false;
        if (n.Y > Flat)
        {
            var over = face.Position + n * Headroom;
            if (body.Ray(over, over + Up * Headroom) is not { } lid) top = !Along(Up, up);
            else if (lid.Position.DistanceSquaredTo(over) < Cramped)
            {
                against = -n;
                return null;
            }
        }
        var first = Along(up, n) ? ahead : (-up).Slide(n).Normalized();
        float side = n.Dot(right);
        var way = top || MathF.Abs(side) < Oblique ? first : first.Rotated(n, side > 0f ? Leaning : -Leaning);
        bool tight = false;
        float Room() => tight ? reach.Tight : reach.Room;
        while (body.Ray(face.Position + n * 0.2f - way * 0.5f, face.Position + n * 0.2f + way * (Room() - 0.5f)) != null)
        {
            if (tight)
            {
                against = -n;
                return null;
            }
            tight = true;
        }
        bool hops = false, leaps = false;
        var spot = face.Position + n * 0.1f + way * Room();
        var landing = body.Ray(spot, spot - n * 0.6f);
        if (landing is not { } firm || !body.Holds(firm.Position, firm.Normal))
        {
            bool found = false;
            if (!tight)
            {
                tight = true;
                spot = face.Position + n * 0.1f + way * reach.Tight;
                landing = body.Ray(spot, spot - n * 0.3f);
                found = landing is { } narrow && body.Holds(narrow.Position, narrow.Normal);
            }
            if (!found)
            {
                tight = false;
                spot = face.Position + n * 0.1f + way * 0.5f;
                if (n.Y > Flat) landing = body.Ray(spot, spot - n * 0.9f);
                hops = n.Y > Flat && landing == null;
                leaps = hops && body.Ray(spot, spot - n * 1.1f) == null;
                if (!hops && (n.Y <= Flat || MathF.Abs(landing!.Value.Position.Y - face.Position.Y) > 0.1f))
                {
                    against = -n;
                    return null;
                }
            }
        }
        var (from, clear) = hops ? (spot - n * 1.1f, first * 0.7f) : (landing!.Value.Position + landing.Value.Normal * 0.5f, landing.Value.Normal * (top ? 1.9f : 0.9f));
        bool free = body.Ray(from, from + clear) == null;
        if (free)
        {
            from = face.Position + n * (hops ? 0.1f : top ? 1f : 0.5f);
            free = body.Ray(from, from + first * (hops ? 0.7f : Room() + 0.1f)) == null;
            if (!free && !tight)
            {
                tight = true;
                free = body.Ray(from, from + first * (hops ? 1.5f : Room() + 0.1f)) == null;
            }
        }
        if (!free || body.Bounds?.Invoke(face.Position) == false)
        {
            against = -n;
            return null;
        }
        if (!top) return new(Bend.Outside, n, face.Position, hops ? 1.25f : tight ? reach.Near : reach.Ahead, n.Dot(up) >= Bevel ? 135f : 90f, side <= -Oblique ? -45f : side >= Oblique ? 45f : 0f, tight);
        ahead = Up.Slide(up).Normalized();
        return new(leaps ? Bend.Leap : hops ? Bend.Fence : Bend.Outside, Up, face.Position, hops ? 1.25f : reach.Ledge, Tight: tight);
    }

    public static WallCorner? Foot(SpiderMan body, Vector3 feet, Vector3 ahead)
    {
        const float Reach = 2f, Shin = 0.2f, Head = 1.4f, Waist = 1.2f, Close = 0.8f, Upright = 0.8f;
        var aside = ahead.Cross(Up);
        var toe = feet + ahead * 0.5f;
        float nearest = float.PositiveInfinity;
        Hit? best = null;
        ReadOnlySpan<(float Ahead, float Aside)> ways = [(1f, 0f), (1f, -1f), (1f, 1f), (0f, -1f), (0f, 1f)];
        for (int i = 0; i < ways.Length; ++i)
        {
            var way = (ahead * ways[i].Ahead + aside * ways[i].Aside) * Reach;
            var low = feet + Up * Shin;
            if (body.Ray(low, low + way) is { } shin && body.Holds(shin.Position, shin.Normal) && body.Ray(feet + Up * Head, feet + Up * Head + way) == null) break;
            if (body.Ray(feet + Up * Waist, feet + Up * Waist + way) is not { } wall)
            {
                if (i == 0) break;
                continue;
            }
            if (!body.Holds(wall.Position, wall.Normal) || wall.Normal.Y >= Upright) continue;
            float slope = wall.Normal.Slide(Up).Length();
            if (slope < 0.01f) continue;
            float off = MathF.Abs((toe - wall.Position).Dot(wall.Normal)) / slope;
            if (off < nearest) (nearest, best) = (off, wall);
        }
        return best is { } hit && nearest < Close && hit.Normal.Dot(ahead) < 0f ? new(Bend.Foot, hit.Normal, hit.Position, body.Takeoffs) : null;
    }

    public static WallCorner? Brink(SpiderMan body, Vector3 feet, Vector3 at, ref Vector3 ahead)
    {
        const float Reach = 2f, Waist = 1.2f, Drop = 1.5f, Lip = 0.1f;
        Vector3 waist = feet + Up * Waist, beyond = waist + ahead * Reach, lip = feet - Up * Lip;
        if (body.Ray(waist, beyond) != null || body.Ray(beyond, beyond - Up * Drop) != null) return null;
        if (body.Ray(lip + ahead * Reach, lip) is not { } edge || !body.Holds(edge.Position, edge.Normal)) return null;
        return Outside(body, at, Up, at.Y - feet.Y, ref ahead, out _) is { Floor: false } corner ? corner with { Kind = Bend.Brink } : null;
    }
}
