using Godot;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Scenes;

internal sealed class PanelKeys(string name, int[] facts, string[][] names, int[] words)
{
    public const int Kinds = 12, Stride = 84;
    public const int Base = 0, Scissor = 1, Gutter = 2, Art = 3, View = 5, Fill = 7, Effect = 9, Figure = 10;
    private static readonly int[] Start = [0, 12, 21, 26, 33, 40, 47, 54, 59, 64, 68, 76];

    public string Name => name;
    public int Frames => facts[0];
    public int Count => facts[3];
    public int Part(int i) => facts[4 + 2 * i];
    public bool Has(int part)
    {
        for (int i = 0; i < Count; ++i) if (Part(i) == part) return true;
        return false;
    }

    public int Frame(float share)
    {
        int now = (int)(Frames * share);
        return now < facts[1] || now > facts[2] ? -1 : Math.Clamp((int)((Frames - 1) * share), 0, Frames - 1);
    }

    public int Style(int part) => facts[5 + 2 * part];
    public string? Named(int part, int index) => (uint)index < (uint)names[part].Length ? names[part][index] : null;
    public int Whole(int frame, int part, int at) => words[frame * Stride + Start[part] + at];
    public float Number(int frame, int part, int at) => BitConverter.Int32BitsToSingle(Whole(frame, part, at));
    public Color Color(int frame, int part, int at, float alpha) => new(Number(frame, part, at), Number(frame, part, at + 1), Number(frame, part, at + 2), alpha);

    public Rect2 Sides(int frame, int part, int at)
    {
        var from = new Vector2(Number(frame, part, at), Number(frame, part, at + 1));
        return new Rect2(from, new Vector2(Number(frame, part, at + 2), Number(frame, part, at + 3)) - from);
    }

    public Transform3D Pose(int frame)
    {
        var turn = new Quaternion(Number(frame, Base, 0), Number(frame, Base, 1), Number(frame, Base, 2), Number(frame, Base, 3));
        return new Transform3D(new Basis(turn.Normalized()), new Vector3(Number(frame, Base, 4), Number(frame, Base, 5), Number(frame, Base, 6)));
    }

    public static PanelKeys Of(string name, Vector3 middle, Vector2 size, float edge, string ground, string eye)
    {
        const int gutter = 21, art = 26, view = 40;
        int[] words = new int[Stride];
        void Put(int at, params float[] numbers)
        {
            for (int i = 0; i < numbers.Length; ++i) words[at + i] = BitConverter.SingleToInt32Bits(numbers[i]);
        }
        Put(0, 0f, 0f, 0f, 1f, middle.X, middle.Y, middle.Z, size.X, size.Y, 1f);
        Put(gutter, -edge, -edge, edge, edge);
        words[gutter + 4] = 7;
        Put(art, 0f, 0f, 1f, 1f, 0f, 1f);
        words[art + 6] = 1;
        Put(view, 0f, 0f, 1f, 1f, 0f, 1f);
        words[view + 6] = 0x1FD;
        var names = new string[Kinds][];
        Array.Fill(names, []);
        (names[Art], names[View]) = ([ground], [eye]);
        return new PanelKeys(name, [1, 0, 1, 4, Base, 0, Gutter, 0, Art, 0, View, 0], names, words);
    }

    public Vector2 Size(int frame) => new(Number(frame, Base, 7), Number(frame, Base, 8));
    public float Alpha(int frame) => Number(frame, Base, 9);
}

internal readonly struct PageEye
{
    private readonly Transform3D _view;
    private readonly float _wide, _high;
    private readonly bool _flat;
    public readonly Color? Ground;

    private PageEye(Transform3D view, float wide, float high, bool flat, Color? ground) => (_view, _wide, _high, _flat, Ground) = (view, wide, high, flat, ground);

    public static readonly PageEye Plain = new(new Transform3D(Basis.Identity, new Vector3(-3.2f, -2.4f, 0f)), 3.2f, 2.4f, true, null);

    public static PageEye Read(ThingKeys keys, float share)
    {
        var at = new Between(keys.Frames, share);
        float N(int offset) => Mathf.Lerp(keys.Value(at.From, offset), keys.Value(at.To, offset), at.Way);
        var place = GameSpace.ToGodot(keys.Pose(share));
        float tangent = MathF.Tan(0.5f * N(28)), shape = MathF.Max(0.1f, N(32));
        bool flat = keys.Byte(at.From, 44) != 0;
        float wide = flat ? tangent * 0.5f * (N(36) + N(40)) * 0.01f : tangent;
        return new PageEye(place.AffineInverse() * Lying, wide, wide / shape, flat, new Color(N(48), N(52), N(56)));
    }

    private static readonly Transform3D Lying = new(GameSpace.ToGodot(new Vector3(-1f, 0f, 0f)), GameSpace.ToGodot(new Vector3(0f, 0f, -1f)), GameSpace.ToGodot(new Vector3(0f, 1f, 0f)), Vector3.Zero);

    private Vector3 Seen(Vector3 point) => _view * (point * 0.01f);

    public float Depth(Vector3 point) => -Seen(point).Z;

    public Vector2 See(Vector3 point)
    {
        var at = Seen(point);
        float far = _flat ? 1f : MathF.Max(0.0001f, -at.Z);
        return new Vector2(320f + 320f * at.X / (_wide * far), 240f - 240f * at.Y / (_high * far));
    }

    public bool Straight(Basis turn)
    {
        var basis = _view.Basis * turn;
        return MathF.Abs(basis.X.Y) + MathF.Abs(basis.X.Z) + MathF.Abs(basis.Y.X) + MathF.Abs(basis.Y.Z) < 0.004f && basis.X.X > 0f && basis.Y.Y > 0f;
    }
}
