using Godot;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend;

internal static class GangMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Plum = "#d8486e", Pale = "#ffe3ea", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c", Grey = "#a8a6aa", Skin = "#d9a273", Shade = "#a8714a", Hair = "#17130f", Gold = "#e0a92e";
    private static readonly Texture2D?[] s_marks = new Texture2D?[2], s_dots = new Texture2D?[2];
    private static readonly Dictionary<(bool, int), Texture2D> s_faces = [];
    private static readonly Color Plums = new(Plum), Golds = new(Gold);

    private static int Gang(HeroRole role) => role.Rolls ? 1 : 0;
    internal static Color Light(HeroRole role) => role.Rolls ? Golds : Plums;

    private static readonly string[] Heads = ["M-12,-10 L12,-10 C13,5 11,16 6,23 C3,26 -3,26 -6,23 C-11,16 -13,5 -12,-10 Z", "M-15,-10 L15,-10 C19,4 18,18 9,24 C4,27 -4,27 -9,24 C-18,18 -19,4 -15,-10 Z", "M-11.5,-10 L11.5,-10 C12.5,4 9,16 4,23 C2,25.5 -2,25.5 -4,23 C-9,16 -12.5,4 -11.5,-10 Z",
        "M-12.5,-10 L12.5,-10 C13.5,5 11,16 6,23 C3,25.5 -3,25.5 -6,23 C-11,16 -13.5,5 -12.5,-10 Z", "M-14,-10 L14,-10 C16,5 14,17 8,23.5 C4,26 -4,26 -8,23.5 C-14,17 -16,5 -14,-10 Z", "M-13,-10 L13,-10 C15,5 12,17 7,23 C4,26 -4,26 -7,23 C-12,17 -15,5 -13,-10 Z"];
    private static readonly string[] Tops =
    [
        "M-13.5,-2 C-17,-20 -9,-27 2,-26 C13,-25 16,-16 13.5,-2 L10.5,-11 L4,-13 L-1,-5 L-5,-13 L-11,-9 Z",
        "M-15.5,-6 C-17,-18 -10,-23 -4,-23 C-7,-31 7,-31 4,-23 C10,-23 17,-18 15.5,-6 L11,-14 L-11,-14 Z",
        "M-13,-1 C-16,-17 -10,-22 -4,-22 C-10,-32 10,-32 4,-22 C10,-22 16,-17 13,-1 L10,-10 L1,-15 L-10,-9 Z",
        "M-14,0 C-18,-19 -9,-27 2,-26 C14,-26 17,-14 14,0 L11,-8 C6,-9 3,-12 1,-16 C-1,-10 -6,-8 -11,-8 Z",
        "M-14.5,-3 L-15.5,-16 L-12,-26 L-8,-19 L-5,-29 L-1,-20 L4,-30 L6,-20 L12,-27 L12,-18 L16,-15 L14.5,-3 L11,-12 L-11,-12 Z",
        "M-14,1 C-18,-18 -10,-26 1,-26 C13,-26 17,-15 14,1 L11.5,-9 C7,-10 5,-13 4,-17 C0,-11 -6,-9 -11.5,-9 Z"
    ];

    internal static Texture2D Mark(HeroRole role) => s_marks[Gang(role)] ??= Draw(Size, Scale, Ring(18.5f, Rim, 0.45f) + Ring(17.5f, Edge) + Ring(15.8f, Black) + (role.Rolls ? Die : Blossom(1f, Plum) + Ring(2.6f, Gold)));
    internal static Texture2D Dot(HeroRole role) => s_dots[Gang(role)] ??= Draw(Small, Scale, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, role.Rolls ? Gold : Plum));

    private static string Die => $"<g transform=\"rotate(14)\"><rect x=\"-8.8\" y=\"-8.8\" width=\"17.6\" height=\"17.6\" rx=\"3.6\" fill=\"{Gold}\" stroke=\"#fff1c4\" stroke-width=\"1.3\"/>"
        + string.Concat(new[] { (-4.7f, -4.7f), (4.7f, -4.7f), (0f, 0f), (-4.7f, 4.7f), (4.7f, 4.7f) }.Select(pip => Ring(1.9f, Black, 1f, pip.Item1, pip.Item2))) + "</g>";

    private static string Ring(float far, string color, float strong = 1f, float x = 0f, float y = 0f) => FormattableString.Invariant($"<circle cx=\"{x}\" cy=\"{y}\" r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Blossom(float size, string color) => string.Concat(Enumerable.Range(0, 5).Select(i => FormattableString.Invariant(
        $"<g transform=\"rotate({i * 72}) scale({size})\"><circle cx=\"0\" cy=\"-8\" r=\"5.6\" fill=\"{Pale}\"/><circle cx=\"0\" cy=\"-8\" r=\"4.5\" fill=\"{color}\"/></g>"))) + string.Concat(Enumerable.Range(0, 5).Select(i => FormattableString.Invariant(
        $"<path d=\"M0,-2 L0,-7.5\" transform=\"rotate({i * 72})\" stroke=\"{Pale}\" stroke-width=\"1.1\" stroke-linecap=\"round\"/>")));

    internal static Texture2D Face(bool plain, HeroRole role)
    {
        int who = role.Rolls ? 3 + Math.Max(0, Array.IndexOf(HeroRole.Rollers, role)) : Math.Max(0, Array.IndexOf(HeroRole.MeiHua, role));
        if (s_faces.TryGetValue((plain, who), out var known)) return known;
        static string Shape(string path, string fill, float wide, string line) => FormattableString.Invariant($"<path d=\"{path}\" fill=\"{fill}\" stroke=\"{line}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\"/>");
        static string Line(string path, float wide = 1.9f) => FormattableString.Invariant($"<path d=\"{path}\" fill=\"none\" stroke=\"{Black}\" stroke-width=\"{wide}\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>");
        string whole = Shape(Heads[who], Grey, plain ? 0f : 6f, Grey) + Shape(Tops[who], Grey, plain ? 0f : 6f, Grey);
        if (plain) return s_faces[(plain, who)] = Draw(64, 1f, whole);
        string extra = who switch
        {
            0 => Line("M-9,-3 L-3,0 M3,0 L9,-3 M-8,3 L-4,3 M4,3 L8,3 M-4,17 L4,17 M0,5 L-2,11 L2,11"),
            1 => Line("M-12,-3 L-4,0 M4,0 L12,-3 M-10,4 L-5,4 M5,4 L10,4 M0,5 L-3,11 L3,11") + Shape("M-7,16 C-4,13 4,13 7,16 C6,17 5,20 3,25 L-3,25 C-5,20 -6,17 -7,16 Z", Hair, 1f, Black) + $"<path d=\"M-3,18 L3,18\" stroke=\"{Shade}\" stroke-width=\"1.6\"/>",
            3 => Line("M-9,-3 L-3,-1 M3,-1 L9,-3 M-8,3 L-4,3 M4,3 L8,3 M0,5 L-2,11 L2,11 M-4,17 C-1,18.5 3,18 5,15.5"),
            4 => Line("M-10,-4 L-3,-1 M3,-1 L10,-4 M-9,3 L-4,3 M4,3 L9,3 M0,5 L-2.5,11.5 L2.5,11.5 M-5,18 L5,17"),
            5 => $"<path d=\"M-12,-2 L12,-2 L11,6 L-11,6 Z\" fill=\"#e07a2a\" stroke=\"{Black}\" stroke-width=\"1.9\" stroke-linejoin=\"round\"/>" + Line("M0,7 L-2,12 L2,12 M-5,18 L5,18") + $"<rect x=\"-17\" y=\"-2\" width=\"5\" height=\"10\" rx=\"2\" fill=\"#3c4148\" stroke=\"{Black}\" stroke-width=\"1.5\"/><rect x=\"12\" y=\"-2\" width=\"5\" height=\"10\" rx=\"2\" fill=\"#3c4148\" stroke=\"{Black}\" stroke-width=\"1.5\"/>",
            _ => Line("M-9,-3 L-3,-1.5 M3,-1.5 L9,-3", 1.5f) + Line("M-9,2.5 L-4,3 M4,3 L9,2.5", 2.4f) + Line("M0,6 L-1.5,10.5 L1,10.5", 1.3f) + $"<path d=\"M-3.5,16 C-1,14.5 1,14.5 3.5,16 C1,18.5 -1,18.5 -3.5,16 Z\" fill=\"#a83444\"/>"
        };
        return s_faces[(plain, who)] = Draw(64, 1f, whole + Shape(Heads[who], who > 2 ? "#e8b48c" : Skin, 2f, Black) + $"<path d=\"M5,-8 L11,-8 C12,5 10,16 5,23 C4,24.5 3,25 2,25 C7,15 8,4 5,-8 Z\" fill=\"{Shade}\"/>" + extra + Shape(Tops[who], who switch { 3 or 4 => "#d9b04a", 5 => "#c0924c", _ => Hair }, 2f, Black)
            + (who == 2 ? $"<path d=\"M-4.5,-22 L4.5,-22\" stroke=\"{Gold}\" stroke-width=\"2.4\" stroke-linecap=\"round\"/>" : ""));
    }

    private static Texture2D Draw(int size, float scale, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
