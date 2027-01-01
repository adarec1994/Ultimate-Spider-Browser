using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Frontend;

internal static class MercMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Olive = "#a8c04a", Pale = "#f0f5d8", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c", Grey = "#a8a6aa", Skin = "#8a5a3c", Shadow = "#5f3b27", Hair = "#17130f", Knit = "#2b2d30", Glass = "#3c4149";
    private const string Plate = "M-9,-16 L9,-16 C13,-16 15,-14 15,-10 L15,10 C15,14 13,16 9,16 L-9,16 C-13,16 -15,14 -15,10 L-15,-10 C-15,-14 -13,-16 -9,-16 Z";
    private const string Rounds = "M-9.5,10 L-9.5,-3 C-9.5,-7 -8,-10 -6.5,-11.5 C-5,-10 -3.5,-7 -3.5,-3 L-3.5,10 Z M-3,10 L-3,-3 C-3,-7 -1.5,-10 0,-11.5 C1.5,-10 3,-7 3,-3 L3,10 Z M3.5,10 L3.5,-3 C3.5,-7 5,-10 6.5,-11.5 C8,-10 9.5,-7 9.5,-3 L9.5,10 Z";
    private const string Head = "M-14,-10 L14,-10 C15,6 12,18 7,24 C3,27 -3,27 -7,24 C-12,18 -15,6 -14,-10 Z";
    private static readonly string[] Tops = ["M-15,-6 L-15,-20 C-13,-25 13,-25 15,-20 L15,-6 L12,-13 L-12,-13 Z", "M-16,-5 C-18,-20 -10,-27 0,-27 C10,-27 18,-20 16,-5 Z", "M-14,-7 C-17,-20 -10,-26 0,-26 C10,-26 17,-20 14,-7 Z", "M-15,-6 L-15,-20 C-13,-25 13,-25 15,-20 L15,-6 L12,-13 L-12,-13 Z"];
    private static Texture2D? _mark, _dot;
    private static readonly Dictionary<(bool, int), Texture2D> s_faces = [];
    internal static readonly Color Light = new(Olive);

    internal static Texture2D Mark => _mark ??= Draw(Size, Scale, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Scale, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Olive));

    private static string Ring(float far, string color, float strong = 1f, float x = 0f, float y = 0f) => FormattableString.Invariant($"<circle cx=\"{x}\" cy=\"{y}\" r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Emblem()
    {
        static string Layer(string color, float wide, float strong = 1f) => FormattableString.Invariant(
            $"<path d=\"{Plate}\" fill=\"{color}\" stroke=\"{color}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\"/>");
        return Layer(Rim, 9f, 0.45f) + Layer(Edge, 7f) + Layer(Black, 3.6f) + Layer(Olive, 0f) + $"<path d=\"{Rounds}\" fill=\"{Black}\"/><path d=\"{Rounds}\" fill=\"{Pale}\" transform=\"translate(0,-0.6) scale(0.86,0.9)\"/>";
    }

    internal static Texture2D Face(bool plain, int who)
    {
        if (s_faces.TryGetValue((plain, who), out var known)) return known;
        static string Shape(string path, string fill, float wide, string line) => FormattableString.Invariant($"<path d=\"{path}\" fill=\"{fill}\" stroke=\"{line}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\"/>");
        string whole = Shape(Head, Grey, plain ? 0f : 6f, Grey) + Shape(Tops[who], Grey, plain ? 0f : 6f, Grey);
        if (plain) return s_faces[(plain, who)] = Draw(64, 1f, whole);
        return s_faces[(plain, who)] = Draw(64, 1f, whole + Shape(Head, Skin, 2f, Black) + $"<path d=\"M5,-8 L14,-8 C15,6 12,18 7,24 C5,26 3,26 2,26 C8,16 9,4 5,-8 Z\" fill=\"{Shadow}\"/>"
            + $"<path d=\"M-11,-2 L-3,1 M3,1 L11,-2 M-9,4 L-4,4 M4,4 L9,4 M-5,18 L5,18 M0,4 L-3,12 L3,12\" fill=\"none\" stroke=\"{Black}\" stroke-width=\"1.9\" stroke-linecap=\"round\"/>"
            + Shape(Tops[who], who == 1 ? Knit : who == 2 ? Skin : Hair, 2f, Black) + (who == 2 ? $"<path d=\"M-12.9,-10 L12.9,-10 L12.9,-5 L-12.9,-5 Z\" fill=\"{Skin}\"/><path d=\"M-10,-4 L-3,-1 M3,-1 L10,-4\" fill=\"none\" stroke=\"{Black}\" stroke-width=\"1.9\" stroke-linecap=\"round\"/>" : ""));
    }

    private static Texture2D Draw(int size, float scale, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
