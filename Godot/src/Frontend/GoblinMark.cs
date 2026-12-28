using Godot;
using System;

namespace SpiderBrowser.Frontend;

internal static class GoblinMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Green = "#6fd23a", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c", Fire = "#ffb02e";
    private const string Head = "M0,-13 C5,-14 9,-11 9.6,-6.4 L17,-10.5 C16.5,-3.5 13.8,0.6 9.6,1.8 C9.4,8 5.6,14.5 0,15.6 C-5.6,14.5 -9.4,8 -9.6,1.8 C-13.8,0.6 -16.5,-3.5 -17,-10.5 L-9.6,-6.4 C-9,-11 -5,-14 0,-13 Z";
    private const string Eyes = "M1.6,-1.2 L8,-4.4 C8,-0.6 5.4,1.4 2.4,1 Z M-1.6,-1.2 L-8,-4.4 C-8,-0.6 -5.4,1.4 -2.4,1 Z";
    private const string Mouth = "M-5.6,6 L-3.6,7.4 L-2,6.2 L0,7.8 L2,6.2 L3.6,7.4 L5.6,6 C4.6,10 2.6,11.6 0,11.8 C-2.6,11.6 -4.6,10 -5.6,6 Z";
    private static Texture2D? _mark, _dot;
    internal static readonly Color Light = new(Green);

    internal static Texture2D Mark => _mark ??= Draw(Size, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Green));

    private static string Ring(float far, string color, float strong = 1f) => FormattableString.Invariant($"<circle r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Emblem()
    {
        static string Layer(string color, float wide, float strong = 1f) => FormattableString.Invariant(
            $"<path d=\"{Head}\" fill=\"{color}\" stroke=\"{color}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\"/>");
        return Layer(Rim, 9f, 0.45f) + Layer(Edge, 7f) + Layer(Black, 3.4f) + $"<path d=\"{Head}\" fill=\"{Green}\"/><path d=\"{Eyes}\" fill=\"{Fire}\" stroke=\"{Black}\" stroke-width=\"1.4\"/><path d=\"{Mouth}\" fill=\"{Black}\"/>";
    }

    private static Texture2D Draw(int size, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * Scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
