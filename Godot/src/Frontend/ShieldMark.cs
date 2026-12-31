using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Frontend;

internal static class ShieldMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Teal = "#4fd0c4", Pale = "#d8fffa", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c", Olive = "#6f7350", Shade = "#3d4030", Grey = "#a8a6aa", Steel = "#8f949c", Glass = "#2f9aa0";
    private const string Goggles = "M-16,0 A7.4,7.4 0 1 1 -1.6,-2.4 L1.6,-2.4 A7.4,7.4 0 1 1 1.6,2.4 L-1.6,2.4 A7.4,7.4 0 0 1 -16,0 Z";
    private const string Hood = "M0,-27 C13,-27 18,-17 18,-6 C18,5 15,14 10,21 L9,29 L-9,29 L-10,21 C-15,14 -18,5 -18,-6 C-18,-17 -13,-27 0,-27 Z";
    private static Texture2D? _mark, _dot;
    private static readonly Dictionary<bool, Texture2D> s_faces = [];
    internal static readonly Color Light = new(Teal);

    internal static Texture2D Mark => _mark ??= Draw(Size, Scale, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Scale, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Teal));

    private static string Ring(float far, string color, float strong = 1f, float x = 0f, float y = 0f) => FormattableString.Invariant($"<circle cx=\"{x}\" cy=\"{y}\" r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Emblem()
    {
        static string Layer(string color, float wide, float strong = 1f) => FormattableString.Invariant(
            $"<path d=\"{Goggles}\" fill=\"{color}\" stroke=\"{color}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\"/>");
        string lenses = "";
        foreach (float side in new[] { -8.6f, 8.6f }) lenses += Ring(6f, Teal, 1f, side) + Ring(1.9f, Pale, 1f, side - 1.8f, -2.2f);
        return Layer(Rim, 9f, 0.45f) + Layer(Edge, 7f) + Layer(Black, 3.6f) + lenses;
    }

    internal static Texture2D Face(bool plain)
    {
        if (s_faces.TryGetValue(plain, out var known)) return known;
        string Shape(string fill, float wide, string line) => FormattableString.Invariant($"<path d=\"{Hood}\" fill=\"{fill}\" stroke=\"{line}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\"/>");
        string shapes = plain ? Shape(Grey, 0f, Grey) : Shape(Grey, 6f, Grey) + Shape(Olive, 2f, Black)
            + $"<path d=\"M18,-6 C18,5 15,14 10,21 L9,29 L-2,29 C6,20 11,8 11,-6 C11,-16 8,-23 2,-27 C13,-27 18,-17 18,-6 Z\" fill=\"{Shade}\"/><path d=\"M0,-27 L0,-9 M-6.5,9 L-4.5,20 M6.5,9 L4.5,20 M-3,17 L3,17\" fill=\"none\" stroke=\"{Black}\" stroke-width=\"1.5\" stroke-linecap=\"round\"/>"
            + $"<path d=\"M-17,-4 L17,-4\" stroke=\"{Black}\" stroke-width=\"3.4\"/>" + Eye(-7f) + Eye(7f);
        return s_faces[plain] = Draw(64, 1f, shapes);
    }

    private static string Eye(float side) => Ring(7f, Black, 1f, side, -2f) + Ring(6f, Steel, 1f, side, -2f) + Ring(4.2f, Black, 1f, side, -2f) + Ring(3.6f, Glass, 1f, side, -2f) + Ring(1f, Pale, 1f, side - 1.2f, -3.2f);

    private static Texture2D Draw(int size, float scale, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
