using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Frontend;

internal static class CopMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Blue = "#4f93ff", Pale = "#dcebff", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c", Navy = "#22335f", Dusk = "#141f3d", Grey = "#a8a6aa", Skin = "#d9a07c", Shadow = "#a9714f", Brown = "#9a6a48", Dark = "#6f4830", Gold = "#f2c84b";
    private const string Shield = "M0,-16 C4,-13 9,-13 13,-14.5 C14.5,-4 13,8 0,17 C-13,8 -14.5,-4 -13,-14.5 C-9,-13 -4,-13 0,-16 Z";
    private const string Star = "M0,-8.5 L2.3,-2.9 L8.3,-2.5 L3.7,1.4 L5.2,7.3 L0,4.1 L-5.2,7.3 L-3.7,1.4 L-8.3,-2.5 L-2.3,-2.9 Z";
    private const string Head = "M-13,-8 L13,-8 C14,6 10,20 0,26 C-10,20 -14,6 -13,-8 Z";
    private const string Broad = "M-14,-8 L14,-8 C17,3 16,16 10,22 C6,26 -6,26 -10,22 C-16,16 -17,3 -14,-8 Z";
    private const string Hat = "M-20,-16 C-20,-27 -9,-29 0,-29 C9,-29 20,-27 20,-16 L15,-9 L-15,-9 Z";
    private static Texture2D? _mark, _dot;
    private static readonly Dictionary<(bool, bool), Texture2D> s_faces = [];
    internal static readonly Color Light = new(Blue);

    internal static Texture2D Mark => _mark ??= Draw(Size, Scale, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Scale, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Blue));

    private static string Ring(float far, string color, float strong = 1f, float x = 0f, float y = 0f) => FormattableString.Invariant($"<circle cx=\"{x}\" cy=\"{y}\" r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Emblem()
    {
        static string Layer(string color, float wide, float strong = 1f) => FormattableString.Invariant(
            $"<path d=\"{Shield}\" fill=\"{color}\" stroke=\"{color}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\"/>");
        return Layer(Rim, 9f, 0.45f) + Layer(Edge, 7f) + Layer(Black, 3.6f) + Layer(Blue, 0f) + $"<path d=\"{Star}\" fill=\"{Pale}\"/>";
    }

    internal static Texture2D Face(bool plain, bool stout)
    {
        if (s_faces.TryGetValue((plain, stout), out var known)) return known;
        static string Shape(string path, string fill, float wide, string line) => FormattableString.Invariant($"<path d=\"{path}\" fill=\"{fill}\" stroke=\"{line}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\"/>");
        string head = stout ? Broad : Head;
        string whole = Shape(head, Grey, plain ? 0f : 6f, Grey) + Shape(Hat, Grey, plain ? 0f : 6f, Grey);
        if (plain) return s_faces[(plain, stout)] = Draw(64, 1f, whole);
        return s_faces[(plain, stout)] = Draw(64, 1f, whole + Shape(head, stout ? Brown : Skin, 2f, Black) + $"<path d=\"M4,-8 L13,-8 C14,6 10,20 0,26 C7,16 8,4 4,-8 Z\" fill=\"{(stout ? Dark : Shadow)}\"/>"
            + $"<path d=\"M-9,2 L-3,1 M3,1 L9,2 M-4,16 L5,16 M0,3 L-2,10 L2,10\" fill=\"none\" stroke=\"{Black}\" stroke-width=\"1.8\" stroke-linecap=\"round\"/>"
            + Shape(Hat, Navy, 2f, Black) + $"<path d=\"M6,-28.5 C15,-27.5 20,-24 20,-16 L15,-9 L8,-9 Z\" fill=\"{Dusk}\"/>" + Shape("M-16,-10 C-9,-4 9,-4 16,-10 L14,-14 L-14,-14 Z", Black, 1f, Black)
            + $"<g transform=\"translate(0,-20) scale(0.62)\"><path d=\"{Star}\" fill=\"{Gold}\" stroke=\"{Black}\" stroke-width=\"1.5\"/></g>");
    }

    private static Texture2D Draw(int size, float scale, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
