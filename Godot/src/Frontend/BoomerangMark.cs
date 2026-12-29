using Godot;
using SpiderBrowser.Frontend.Ui;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Frontend;

internal static class BoomerangMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Gold = "#ffc23d", Pale = "#fff2c4", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c";
    private const string Wing = "M-15.5,9.5 C-14,0 -8,-11.5 -1.5,-14 Q0,-14.6 1.5,-14 C8,-11.5 14,0 15.5,9.5 Q12.8,13.6 9.2,10.6 C7.6,4.4 4.4,-1.6 0,-4.6 C-4.4,-1.6 -7.6,4.4 -9.2,10.6 Q-12.8,13.6 -15.5,9.5 Z";
    private const string Shine = "M-12.6,8 C-11,0.6 -6.6,-8.4 -0.6,-11.4 C-6,-6 -9.6,1.4 -11,8.6 Z";
    private static Texture2D? _mark, _dot;
    internal static readonly Color Light = new(Gold);

    internal static Texture2D Mark => _mark ??= Draw(Size, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Gold));

    private static string Ring(float far, string color, float strong = 1f) => FormattableString.Invariant($"<circle r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Emblem()
    {
        static string Layer(string color, float wide, float strong = 1f) => FormattableString.Invariant(
            $"<path d=\"{Wing}\" fill=\"{color}\" stroke=\"{color}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\"/>");
        return Layer(Rim, 10f, 0.45f) + Layer(Edge, 8f) + Layer(Black, 4.4f) + $"<path d=\"{Wing}\" fill=\"{Gold}\" stroke=\"{Gold}\" stroke-width=\"0.8\" stroke-linejoin=\"round\"/><path d=\"{Shine}\" fill=\"{Pale}\"/>";
    }

    private const string Photo = "U_I_BIG_BOMMERANG";
    private static readonly Dictionary<bool, Texture2D?> s_faces = [];

    internal static Texture2D? Face(bool plain)
    {
        if (s_faces.TryGetValue(plain, out var known)) return known;
        var photo = GameArt.Picture(Photo)?.GetImage();
        if (photo == null || photo.IsEmpty()) return s_faces[plain] = null;
        if (photo.IsCompressed()) photo.Decompress();
        photo.ClearMipmaps();
        photo.Convert(Image.Format.Rgba8);
        const int Wide = 128;
        if (photo.GetWidth() != Wide || photo.GetHeight() != Wide) photo.Resize(Wide, Wide);
        return s_faces[plain] = Bust(photo, plain);
    }

    private static Texture2D Bust(Image photo, bool plain)
    {
        const int Wide = 128, Whole = 64, Broad = 34, High = 47, Left = 15, Floor = 61, Halo = 40;
        const float Ink = 0.17f, Alike = 0.055f, Bright = 0.6f;
        float Light(int x, int y) => photo.GetPixel(x, y) is var c ? MathF.Max(c.R, MathF.Max(c.G, c.B)) : 0f;
        var around = new bool[Wide, Wide];
        var next = new Queue<(int X, int Y)>();
        for (int i = 0; i < Wide; ++i)
        {
            next.Enqueue((i, 0));
            next.Enqueue((Wide - 1, i));
            if (i < 108) next.Enqueue((0, i));
        }
        while (next.TryDequeue(out var at))
        {
            if (around[at.X, at.Y] || Light(at.X, at.Y) < Ink) continue;
            around[at.X, at.Y] = true;
            foreach (var (x, y) in new[] { (at.X + 1, at.Y), (at.X - 1, at.Y), (at.X, at.Y + 1), (at.X, at.Y - 1) })
                if (x is >= 0 and < Wide && y is >= 0 and < Wide && MathF.Abs(Light(x, y) - Light(at.X, at.Y)) < Alike) next.Enqueue((x, y));
        }
        using var bust = Image.CreateEmpty(88, 122, false, Image.Format.Rgba8);
        for (int y = 0; y < 122; ++y)
            for (int i = 0; i < 88; ++i)
            {
                int x = i + 34;
                if (around[x, y] || x > 108 && y < 30) continue;
                float light = Light(x, y), brow = x >= 52 ? 32f + (x - 52) * 0.42f : 40f - (52 - x) * 0.1f;
                var tint = light > Bright && y > brow - 3f && x > 50 ? new Vector3(1.12f, 0.87f, 0.34f) : y < brow ? new Vector3(1.55f, 0.85f, 0.42f) : new Vector3(0.95f, 0.82f, 1.35f);
                tint *= light;
                bust.SetPixel(i, y, new Color(MathF.Min(1f, tint.X), MathF.Min(1f, tint.Y), MathF.Min(1f, tint.Z)));
            }
        bust.Resize(Broad, High, Image.Interpolation.Lanczos);
        var face = Image.CreateEmpty(Whole, Whole, false, Image.Format.Rgba8);
        var grey = Color.Color8(168, 166, 170);
        bool Solid(int x, int y) => x is >= Left and < Left + Broad && y is >= Floor - High and < Floor && bust.GetPixel(x - Left, y - Floor + High).A > 0.43f;
        for (int y = 0; y < Whole; ++y)
            for (int x = 0; x < Whole; ++x)
            {
                if (plain)
                {
                    if (Solid(x, y)) face.SetPixel(x, y, grey);
                    continue;
                }
                bool near = false;
                for (int j = -3; j <= 3 && y < Halo && !near; ++j)
                    for (int i = -3; i <= 3 && !near; ++i) near = i * i + j * j <= 10 && Solid(x + i, y + j);
                var under = near ? grey : new Color(grey, 0f);
                var over = x is >= Left and < Left + Broad && y is >= Floor - High and < Floor ? bust.GetPixel(x - Left, y - Floor + High) : new Color(grey, 0f);
                face.SetPixel(x, y, under.Blend(over));
            }
        return ImageTexture.CreateFromImage(face);
    }

    private static Texture2D Draw(int size, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * Scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
