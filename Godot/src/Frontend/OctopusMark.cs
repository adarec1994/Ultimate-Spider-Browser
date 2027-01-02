using Godot;
using System;

namespace SpiderBrowser.Frontend;

internal static class OctopusMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Green = "#3fbf62", Pale = "#d9ffe2", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c";
    private const string Arms = "M-3,3 C-8,9 -15,7 -14,0 M3,3 C8,9 15,7 14,0 M-3,-3 C-7,-12 -14,-12 -15,-7 M3,-3 C7,-12 14,-12 15,-7 M-2,4 C-5,13 -10,15 -12,12 M2,4 C5,13 10,15 12,12";
    private static Texture2D? _mark, _dot;
    internal static readonly Color Light = new(Green);

    internal static Texture2D Mark => _mark ??= Draw(Size, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Green));

    private static string Ring(float far, string color, float strong = 1f) => FormattableString.Invariant($"<circle r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Emblem()
    {
        static string Layer(string color, float wide, float round, float strong = 1f) => FormattableString.Invariant(
            $"<path d=\"{Arms}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"{wide}\" stroke-linecap=\"round\" stroke-opacity=\"{strong}\"/><circle r=\"{round}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");
        return Layer(Rim, 10f, 10.5f, 0.45f) + Layer(Edge, 8.4f, 9.6f) + Layer(Black, 5.6f, 8.2f) + Layer(Green, 2.7f, 6.4f) + $"<circle cx=\"-2.6\" cy=\"-0.6\" r=\"2.1\" fill=\"{Black}\"/><circle cx=\"2.6\" cy=\"-0.6\" r=\"2.1\" fill=\"{Black}\"/><circle cx=\"-2.6\" cy=\"-0.6\" r=\"1.1\" fill=\"{Pale}\"/><circle cx=\"2.6\" cy=\"-0.6\" r=\"1.1\" fill=\"{Pale}\"/>";
    }

    private static Texture2D Draw(int size, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * Scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
