using Godot;
using System;

namespace SpiderBrowser.Frontend;

internal static class ElectroMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Blue = "#4fb8ff", Pale = "#e6f7ff", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c";
    private const string Bolt = "M4.5,-16 L-9.5,2.2 L-1.6,2.2 L-5.5,16 L9.5,-3.4 L1.6,-3.4 Z";
    private const string Shine = "M2,-10.4 L-5,-0.6 L0.8,-0.6 L-1.6,7.6 L5,-1 L-0.8,-1 Z";
    private static Texture2D? _mark, _dot;
    internal static readonly Color Light = new(Blue);

    internal static Texture2D Mark => _mark ??= Draw(Size, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Blue));

    private static string Ring(float far, string color, float strong = 1f) => FormattableString.Invariant($"<circle r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Emblem()
    {
        static string Layer(string color, float wide, float strong = 1f) => FormattableString.Invariant(
            $"<path d=\"{Bolt}\" fill=\"{color}\" stroke=\"{color}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\"/>");
        return Layer(Rim, 10f, 0.45f) + Layer(Edge, 8f) + Layer(Black, 4.4f) + $"<path d=\"{Bolt}\" fill=\"{Blue}\" stroke=\"{Blue}\" stroke-width=\"0.8\" stroke-linejoin=\"round\"/><path d=\"{Shine}\" fill=\"{Pale}\"/>";
    }

    private static Texture2D Draw(int size, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * Scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
