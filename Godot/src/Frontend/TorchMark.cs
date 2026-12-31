using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Frontend;

internal static class TorchMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Orange = "#ff8a1e", Red = "#d9330d", Yellow = "#ffe04a", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c", Grey = "#a8a6aa", Dark = "#7a1c08";
    private const string Flame = "M0,16 C-9,16 -13,10 -12,3 C-11.4,-1.6 -8,-4 -7.6,-9 C-4.6,-7.4 -3.6,-4.8 -3.6,-2.4 C-1,-6 0.4,-10.4 -1,-16 C6,-12.6 8.6,-7 8,-1.6 C9.4,-2.6 10,-4 10.2,-5.6 C12.6,-2 13,0.8 12.6,4.4 C12,11 7.6,16 0,16 Z";
    private const string Inner = "M0,13.4 C-5,13.4 -7,10 -6,6 C-5.2,3 -2.4,1.6 -1.6,-2.4 C2.4,0 3.4,3 3,5.4 C4,4.8 4.6,4 4.8,3 C6.8,6 6.6,13.4 0,13.4 Z";
    private const string Head = "M0,29 C-8,26 -13,16 -14,6 C-19,4 -20,-3 -16,-8 C-17,-13 -15,-17 -12,-20 C-12,-16 -10,-14 -8,-13 C-9,-20 -5,-26 1,-30 C1,-25 3,-22 6,-20 C7,-23 9,-25 12,-26 C11,-21 14,-17 16,-12 C17,-9 17,-7 16,-5 C19,-2 18,4 14,6 C13,16 8,26 0,29 Z";
    private const string Hair = "M-13,-2 C-12,-8 -8,-10 -4,-9 C1,-8 6,-11 9,-9 C12,-7 12,-4 13,-1 C16,-5 17,-9 16,-12 C14,-17 11,-21 12,-26 C9,-25 7,-23 6,-20 C3,-22 1,-25 1,-30 C-5,-26 -9,-20 -8,-13 C-10,-14 -12,-16 -12,-20 C-15,-17 -17,-13 -16,-8 C-15.6,-6 -14.6,-4 -13,-2 Z";
    private static Texture2D? _mark, _dot;
    private static readonly Dictionary<bool, Texture2D> s_faces = [];
    internal static readonly Color Light = new(Orange);

    internal static Texture2D Mark => _mark ??= Draw(Size, Scale, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Scale, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Orange));

    private static string Ring(float far, string color, float strong = 1f) => FormattableString.Invariant($"<circle r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");
    private static string Shape(string path, string fill, string line, float wide, float strong = 1f) => FormattableString.Invariant($"<path d=\"{path}\" fill=\"{fill}\" stroke=\"{line}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\"/>");

    private static string Emblem() => Shape(Flame, Rim, Rim, 9f, 0.45f) + Shape(Flame, Edge, Edge, 7f) + Shape(Flame, Black, Black, 3.8f) + Shape(Flame, Orange, Red, 0.8f) + Shape(Inner, Yellow, Yellow, 0f);

    internal static Texture2D Face(bool plain)
    {
        if (s_faces.TryGetValue(plain, out var known)) return known;
        string shapes = plain ? Shape(Head, Grey, Grey, 0f) : Shape(Head, Grey, Grey, 6f) + Shape(Head, Orange, Black, 2f) + Shape(Hair, Yellow, Red, 1.2f)
            + Shape("M14,6 C13,16 8,26 0,29 C6,20 8,10 8,0 L13,-1 Z", Red, Red, 0f)
            + Shape("M-10,-2 L-3,0.6 M10,-2 L3,0.6", "none", Dark, 2.2f) + Shape("M-9,3 L-3,4.4 L-8,6.4 Z M9,3 L3,4.4 L8,6.4 Z", "#fff6c8", "#fff6c8", 0.6f)
            + Shape("M-1.6,12 L1.6,12 M-5,18 C-2,20 3,20 6,16.6", "none", Dark, 1.8f);
        return s_faces[plain] = Draw(64, 1f, shapes);
    }

    private static Texture2D Draw(int size, float scale, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
