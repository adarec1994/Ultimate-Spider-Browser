using Godot;
using System;

namespace SpiderBrowser.Frontend;

internal static class ShockerMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Violet = "#a08cff", Pale = "#f0ecff", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c";
    private const string Star = "M0.0,-16.0 L3.6,-8.7 L11.3,-11.3 L8.7,-3.6 L16.0,-0.0 L8.7,3.6 L11.3,11.3 L3.6,8.7 L0.0,16.0 L-3.6,8.7 L-11.3,11.3 L-8.7,3.6 L-16.0,0.0 L-8.7,-3.6 L-11.3,-11.3 L-3.6,-8.7 Z";
    private const string Shine = "M1.7,-8.2 L2.8,-4.1 L7.0,-4.6 L4.9,-1.0 L8.2,1.7 L4.1,2.8 L4.6,7.0 L1.0,4.9 L-1.7,8.2 L-2.8,4.1 L-7.0,4.6 L-4.9,1.0 L-8.2,-1.7 L-4.1,-2.8 L-4.6,-7.0 L-1.0,-4.9 Z";
    private static Texture2D? _mark, _dot;
    internal static readonly Color Light = new(Violet);

    internal static Texture2D Mark => _mark ??= Draw(Size, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Violet));

    private static string Ring(float far, string color, float strong = 1f) => FormattableString.Invariant($"<circle r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Emblem()
    {
        static string Layer(string color, float wide, float strong = 1f) => FormattableString.Invariant(
            $"<path d=\"{Star}\" fill=\"{color}\" stroke=\"{color}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\"/>");
        return Layer(Rim, 10f, 0.45f) + Layer(Edge, 8f) + Layer(Black, 4.4f) + $"<path d=\"{Star}\" fill=\"{Violet}\" stroke=\"{Violet}\" stroke-width=\"0.8\" stroke-linejoin=\"round\"/><path d=\"{Shine}\" fill=\"{Pale}\"/>";
    }

    private static Texture2D Draw(int size, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * Scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
