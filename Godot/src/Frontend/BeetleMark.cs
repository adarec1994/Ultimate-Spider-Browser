using Godot;
using System;

namespace SpiderBrowser.Frontend;

internal static class BeetleMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Gold = "#ffd92e", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c";
    private const string Shell = "M0,-4 C6,-9 15,-5 14.5,5 C14,12 7,15.5 1.6,16 L1.6,-2 Z M0,-4 C-6,-9 -15,-5 -14.5,5 C-14,12 -7,15.5 -1.6,16 L-1.6,-2 Z";
    private const string Head = "M-5.4,-7.4 C-5,-13.4 5,-13.4 5.4,-7.4 C3,-8.8 1.4,-8 0,-6.4 C-1.4,-8 -3,-8.8 -5.4,-7.4 Z M-3.4,-12 C-5,-14.5 -7.6,-15.6 -9.4,-15 L-9,-13.2 C-7.4,-13.6 -5.6,-12.8 -4.6,-10.8 Z M3.4,-12 C5,-14.5 7.6,-15.6 9.4,-15 L9,-13.2 C7.4,-13.6 5.6,-12.8 4.6,-10.8 Z";
    private static Texture2D? _mark, _dot;
    internal static readonly Color Light = new(Gold);

    internal static Texture2D Mark => _mark ??= Draw(Size, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Gold));

    private static string Ring(float far, string color, float strong = 1f) => FormattableString.Invariant($"<circle r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Emblem()
    {
        static string Layer(string color, float wide, float strong = 1f) => FormattableString.Invariant(
            $"<path d=\"{Shell} {Head}\" fill=\"{color}\" stroke=\"{color}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\"/>");
        return Layer(Rim, 9f, 0.45f) + Layer(Edge, 7f) + Layer(Black, 3.4f) + $"<path d=\"{Shell} {Head}\" fill=\"{Gold}\"/>";
    }

    private static Texture2D Draw(int size, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * Scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
