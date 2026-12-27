using Godot;
using System;

namespace SpiderBrowser.Player;

public partial class Tendrils : Node3D
{
    private const int Knots = 6, Most = 8, Coils = 3, Ties = 18, LashKnots = 18;
    private static readonly Color Suit = Models.SymbioteChain.Suit;

    private sealed class Arm
    {
        public required bool Right;
        public required Strand[] Coils;
        public required Strand Whip, Barb;
        public bool Lashes;
        public float Eased;
        public string Prefix => Right ? "r_" : "l_";
    }

    private readonly Strand[] _strands = new Strand[Most];
    private readonly Arm[] _arms = new Arm[2];
    private readonly Vector3[] _path = new Vector3[Knots];
    private Skeleton3D _rig = null!;
    private int _used;
    private static readonly string[] Roots = ["l_upperarm", "r_upperarm", "spine2", "l_calf", "r_calf"];
    private readonly Past[] _past = [.. Array.ConvertAll(Roots, _ => new Past(20))];
    private readonly Strand[] _stream = new Strand[8], _ties = new Strand[Ties];

    private static Vector2 Round(float along) => Vector2.One * (1f - 0.72f * along);
    private static Vector2 Coil(float along) => Vector2.One * MathF.Pow(MathF.Max(0f, 1f - MathF.Pow(2f * along - 1f, 6f)), 0.5f);
    private static Vector2 Sinew(float along) => Vector2.One * (1f - 0.55f * MathF.Sin(along * Mathf.Pi));

    internal static Tendrils Grow(Skeleton3D rig)
    {
        var made = new Tendrils { Name = "Tendrils", _rig = rig, _look = rig.GetNodeOrNull<Models.SymbioteChain>("UpLeftTent")?.MaterialOverride };
        Strand Add(Strand strand)
        {
            made.AddChild(strand);
            return strand;
        }
        for (int i = 0; i < Most; ++i) made._strands[i] = Add(Strand.Of("Strand" + i, 26, Suit, Round));
        for (int side = 0; side < 2; ++side)
        {
            string name = side == 0 ? "Right" : "Left";
            var coils = new Strand[Coils];
            for (int i = 0; i < Coils; ++i) coils[i] = Add(Strand.Of($"{name}Coil{i}", 30, Suit, Coil));
            made._arms[side] = new Arm
            {
                Right = side == 0, Coils = coils, Whip = Add(Strand.Of(name + "Whip", 64, Suit, Round)), Barb = Add(Strand.Of(name + "Barb", 40, Suit, Round))
            };
        }
        for (int i = 0; i < made._stream.Length; ++i) made._stream[i] = Add(Strand.Of("Stream" + i, 14, Suit, Round));
        for (int i = 0; i < made._ties.Length; ++i) made._ties[i] = Add(Strand.Of("Tie" + i, 12, Suit, Sinew));
        rig.AddChild(made);
        return made;
    }

    private Material? _look;
    private Material? Look => _look;
    private Transform3D Frame(string bone) => _rig.GlobalTransform * _rig.GetBoneGlobalPose(_rig.FindBone(bone));
    private Vector3 Bone(string bone) => Frame(bone).Origin;
    internal Vector3 Palm(bool right) => Bone(right ? "r_finger_2_0" : "l_finger_2_0");

    internal void Clear()
    {
        if (_used == 0) return;
        foreach (var strand in _strands) strand.Fold();
        _used = 0;
    }

    internal void Bare()
    {
        foreach (var arm in _arms)
        {
            foreach (var coil in arm.Coils) coil.Fold();
        }
    }

    private void Show(int number, float width)
    {
        _strands[number].Lay(_path, width, Look);
        _used = Math.Max(_used, number + 1);
    }

    private static float Smooth(float from, float to, float at)
    {
        float t = Math.Clamp((at - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    internal void Swell(float share, float time)
    {
        var look = Look;
        Span<Vector3> path = stackalloc Vector3[12];
        foreach (var arm in _arms)
        {
            Vector3 elbow = Bone(arm.Prefix + "forearm"), wrist = Bone(arm.Prefix + "hand"), shoulder = Bone(arm.Prefix + "upperarm");
            var way = (wrist - elbow).Normalized();
            var side = Frame(arm.Prefix + "hand").Basis.Y.Slide(way).Normalized();
            if (side.IsZeroApprox()) side = way.Cross(Vector3.Up).Normalized();
            var over = way.Cross(side);
            float beat = 1f + 0.06f * MathF.Sin(time * 5.5f + (arm.Right ? 0f : 1.7f));
            for (int coil = 0; coil < Coils; ++coil)
            {
                for (int i = 0; i < path.Length; ++i)
                {
                    float along = (float)i / (path.Length - 1), place = 1.04f - 1.12f * along * share;
                    float turn = coil * Mathf.Tau / Coils + along * 7f + time * 1.1f;
                    float wide = Mathf.Lerp(0.075f, 0.11f, MathF.Sin(along * Mathf.Pi)) * share * beat;
                    var at = place >= 0f ? elbow.Lerp(wrist, place) : elbow.Lerp(shoulder, -place);
                    path[i] = at + (side * MathF.Cos(turn) + over * MathF.Sin(turn)) * wide;
                }
                arm.Coils[coil].Lay(path, (0.085f + 0.01f * MathF.Sin(time * 7f + coil * 2f)) * share, look);
            }
        }
    }

    internal void Clasp(float grown, float time, Vector3 ahead)
    {
        if (grown <= 0.01f)
        {
            foreach (var strand in _ties) strand.Fold();
            return;
        }
        var look = Look;
        var aside = ahead.Cross(Vector3.Up);
        Span<Vector3> path = stackalloc Vector3[6];
        int each = _ties.Length / _arms.Length;
        for (int side = 0; side < _arms.Length; ++side)
        {
            var arm = _arms[side];
            Vector3 hand = Bone(arm.Prefix + "hand"), elbow = Bone(arm.Prefix + "forearm");
            for (int i = 0; i < each; ++i)
            {
                float number = i * 2.39996f + side * 1.3f, wide = 0.3f + 0.75f * ((i * 7 % each) / (each - 1f));
                var root = elbow.Lerp(hand, 0.25f + 0.75f * (i * 5 % each) / (each - 1f));
                var out_ = aside * MathF.Cos(number) + ahead * MathF.Sin(number);
                var end = hand + out_ * wide + Vector3.Up * (0.2f + 0.1f * MathF.Sin(number * 3f));
                float reach = Math.Clamp(grown * 1.6f - 0.6f * i / each, 0f, 1f);
                for (int k = 0; k < path.Length; ++k)
                {
                    float along = (float)k / (path.Length - 1), part = along * reach, bow = MathF.Sin(part * Mathf.Pi);
                    path[k] = root.Lerp(end, part) + out_ * (0.13f * bow) + Vector3.Down * (0.1f * bow * ((i & 1) == 0 ? 1f : -0.4f))
                        + (aside * MathF.Sin(time * 4.3f + i * 1.9f + part * 8f) + ahead * MathF.Cos(time * 3.7f + i + part * 7f)) * (0.022f * bow);
                }
                _ties[side * each + i].Lay(path, (i % 3 == 0 ? 0.075f : 0.042f) * MathF.Min(1f, reach * 2f), look);
            }
        }
    }

    internal void Stream(float share, float length, float time)
    {
        for (int i = 0; i < Roots.Length; ++i) _past[i].Note(Bone(Roots[i]));
        if (share <= 0.01f)
        {
            foreach (var strand in _stream) strand.Fold();
            return;
        }
        var look = Look;
        Span<Vector3> path = stackalloc Vector3[9];
        for (int i = 0; i < _stream.Length; ++i)
        {
            int root = i % Roots.Length;
            float reach = length * (i < Roots.Length ? 1f : 0.62f);
            if (_past[root].Read(path, reach) == 0)
            {
                _stream[i].Fold();
                continue;
            }
            var way = (path[0] - path[^1]).Normalized();
            var side = way.Cross(MathF.Abs(way.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
            var over = way.Cross(side);
            for (int k = 1; k < path.Length; ++k)
            {
                float along = (float)k / (path.Length - 1), turn = along * 6.5f - time * 13f + i * 2.3f;
                path[k] += (side * MathF.Sin(turn) + over * MathF.Cos(turn * 0.8f + i)) * (0.11f * along * (1.2f - 0.4f * along)) + over * (0.1f * along * (i % 2 == 0 ? 1f : -1f));
            }
            _stream[i].Lay(path, (i < Roots.Length ? 0.105f : 0.07f) * share, look);
        }
    }

    internal void Winds(float share, float dt, float time)
    {
        var arm = _arms[0];
        arm.Eased = arm.Lashes ? 1f : MathF.Max(0f, arm.Eased - dt / 0.12f);
        if (arm.Lashes) return;
        var hand = Palm(true);
        if (arm.Eased > 0f)
        {
            for (int i = 0; i < Path.Length; ++i) Path[i] = hand.Lerp(Path[i], 0.72f);
            arm.Whip.Lay(Path, 0.15f * arm.Eased, Look);
        }
        else arm.Whip.Fold();
        Wrap(arm, Bone("r_forearm"), hand, share, time);
    }

    internal void Cast(Vector3 end, float grown, float slack, float bound, float time, float girth)
    {
        var arm = _arms[0];
        arm.Lashes = grown > 0f && girth > 0f;
        if (!arm.Lashes) return;
        var hand = Palm(true);
        var way = end - hand;
        float length = way.Length();
        way = length > 0.01f ? way / length : Vector3.Forward;
        var side = way.Cross(MathF.Abs(way.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
        var over = side.Cross(way);
        for (int i = 0; i < LashKnots; ++i)
        {
            float along = (float)i / (LashKnots - 1), bow = MathF.Sin(along * Mathf.Pi);
            Path[i] = hand.Lerp(end, along) + (over * MathF.Sin(along * 10f - time * 18f) + side * MathF.Cos(along * 8f - time * 15f)) * (bow * length * (0.012f + 0.075f * slack));
        }
        arm.Whip.Lay(Path, 0.17f * girth, Look);
        Span<Vector3> twine = stackalloc Vector3[LashKnots];
        for (int i = 0; i < LashKnots; ++i)
        {
            float along = (float)i / (LashKnots - 1), turn = along * (bound > 0f ? 13f : 26f) + time * 5f;
            twine[i] = bound > 0f
                ? end.Lerp(end + new Vector3(MathF.Cos(turn) * 0.27f, 0.32f - 0.62f * along, MathF.Sin(turn) * 0.27f), bound)
                : Path[i] + (side * MathF.Cos(turn) + over * MathF.Sin(turn)) * (0.1f * (1f - along));
        }
        arm.Barb.Lay(twine, 0.085f * girth, Look);
    }

    internal void Slack()
    {
        foreach (var arm in _arms)
        {
            arm.Whip.Fold();
            arm.Barb.Fold();
            (arm.Lashes, arm.Eased) = (false, 0f);
        }
    }

    internal void Rests()
    {
        foreach (var arm in _arms) arm.Lashes = false;
    }

    private void Wrap(Arm arm, Vector3 elbow, Vector3 hand, float share, float time)
    {
        var way = (hand - elbow).Normalized();
        var side = way.Cross(MathF.Abs(way.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
        var over = way.Cross(side);
        Span<Vector3> coil = stackalloc Vector3[16];
        for (int i = 0; i < coil.Length; ++i)
        {
            float along = (float)i / (coil.Length - 1), turn = along * 15f + time * 0.8f;
            coil[i] = hand.Lerp(elbow, along * 0.85f * share) + (side * MathF.Cos(turn) + over * MathF.Sin(turn)) * (0.075f * share);
        }
        arm.Barb.Lay(coil, 0.055f * share, Look);
    }

    internal readonly Vector3[] Path = new Vector3[LashKnots];

    internal void Lash(bool right, WhipArc swing, Vector3 centre, Basis stance, float share, float reach = 1f)
    {
        var arm = _arms[right ? 0 : 1];
        arm.Lashes = true;
        var hand = Palm(right);
        float stretch = Smooth(0f, 0.22f, share) * (1f - 0.82f * Smooth(0.84f, 1f, share));
        for (int i = 0; i < LashKnots; ++i)
        {
            float along = (float)i / (LashKnots - 1), when = share + swing.Lag * (1f - along) * (1f - share);
            var tip = swing.At(when, right != swing.Right) * new Vector3(reach, Mathf.Lerp(1f, reach, 0.5f), reach);
            var place = centre + stance * new Vector3(tip.X, tip.Y, -tip.Z) * MathF.Pow(along, 0.9f);
            float crest = along - 1.25f * share, wave = MathF.Exp(-crest * crest * 34f) * (1f - share) * 1.1f + 0.16f * MathF.Sin(along * 11f - share * 22f) * along * (1f - along);
            place += stance * swing.Crack * (wave * reach);
            Path[i] = hand.Lerp(place, stretch * MathF.Min(1f, along * 2.6f));
        }
        arm.Whip.Lay(Path, 0.19f * (0.6f + 0.4f * stretch), Look);
        Span<Vector3> twine = stackalloc Vector3[LashKnots];
        for (int i = 0; i < LashKnots; ++i)
        {
            float along = (float)i / (LashKnots - 1), turn = along * 26f + share * 14f;
            twine[i] = Path[i] + new Vector3(MathF.Cos(turn), MathF.Sin(turn), MathF.Sin(turn + 1.3f)) * (0.1f * (1f - along));
        }
        arm.Barb.Lay(twine, 0.075f, Look);
    }

    internal void Bind(Vector3 throat, float time, float grown)
    {
        var hand = Palm(true);
        for (int strand = 0; strand < 2; ++strand)
        {
            for (int i = 0; i < Knots; ++i)
            {
                float along = (float)i / (Knots - 1), turn = along * 5.4f + strand * Mathf.Pi + 0.25f * MathF.Sin(time * 3f + strand);
                var round = throat + new Vector3(MathF.Cos(turn) * 0.23f, -0.05f - 0.3f * along + 0.02f * MathF.Sin(time * 5f + i), MathF.Sin(turn) * 0.23f);
                _path[i] = hand.Lerp(round, Math.Clamp(grown * 6f - i, 0f, 1f) * MathF.Min(1f, along * 4f));
            }
            Show(strand, 0.085f * MathF.Min(1f, grown * 2f));
        }
    }

    internal void Absorb(Vector3 victim, Vector3 chest, float time, float girth = 0.4f)
    {
        float grown = Smooth(0.05f, 0.75f, time), drawn = Smooth(0.95f, 1.32f, time);
        var middle = victim.Lerp(chest, drawn);
        for (int strand = 0; strand < Most; ++strand)
        {
            var from = strand % 2 == 0 ? Palm(true) : Palm(false);
            from = from.Lerp(chest, drawn);
            float lift = strand < 4 ? 1f : -1f;
            for (int i = 0; i < Knots; ++i)
            {
                float along = (float)i / (Knots - 1), turn = strand * Mathf.Tau / Most + lift * along * 4.6f + time * 4f;
                float wide = (girth + 0.05f * MathF.Sin(time * 11f + strand * 2f + i)) * (1f - drawn) * (1f - 0.35f * MathF.Abs(2f * along - 1f));
                float tall = lift * (1.75f * along - 0.9f) * (1f - drawn);
                var round = middle + new Vector3(MathF.Cos(turn) * wide, tall, MathF.Sin(turn) * wide);
                _path[i] = from.Lerp(round, Math.Clamp(grown * 7f - i, 0f, 1f) * MathF.Min(1f, along * 5f));
            }
            Show(strand, (0.09f + 0.13f * grown) * (1f - Smooth(1.2f, 1.42f, time)));
        }
    }
}

internal sealed record WhipArc(bool Right, float From, float To, float Lag, Vector3 Crack, Vector3[] Keys)
{
    internal Vector3 At(float share, bool mirrored)
    {
        float place = Math.Clamp(share, 0f, 1f) * (Keys.Length - 1);
        int i = Math.Min((int)place, Keys.Length - 2);
        var tip = Keys[i].CubicInterpolate(Keys[i + 1], Keys[Math.Max(i - 1, 0)], Keys[Math.Min(i + 2, Keys.Length - 1)], place - i);
        return mirrored ? new Vector3(-tip.X, tip.Y, -tip.Z) : tip;
    }
}
