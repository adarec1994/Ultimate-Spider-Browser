using Godot;
using System;

namespace SpiderBrowser.Frontend;

internal static class WolverineMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f, Long = 12.5f, Thick = 4.4f, Lean = 0.38f, Bow = 0.2f, Apart = 8.6f, Shorter = 0.82f, Steps = 1.5f;
    private const string Amber = "#f29a2e", Black = "#000000", Edge = "#c3c3c8", Rim = "#20242c";
    private static Texture2D? _mark, _dot;
    internal static readonly Color Light = new(Amber);

    internal static Texture2D Mark => _mark ??= Draw(Size, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, Ring(6.7f, Rim, 0.45f) + Ring(5.7f, Edge) + Ring(4.2f, Black) + Ring(3.1f, Amber));

    private static string Ring(float far, string color, float strong = 1f) => FormattableString.Invariant($"<circle r=\"{far}\" fill=\"{color}\" fill-opacity=\"{strong}\"/>");

    private static string Slash(Vector2 middle, float length, float thick)
    {
        Vector2 half = new(-Lean * length, length), aside = new Vector2(-half.Y, half.X).Normalized();
        Vector2 top = middle - half, low = middle + half, far = middle + aside * (Bow * length + thick), near = middle + aside * (Bow * length - thick);
        return FormattableString.Invariant($"M{top.X:0.##},{top.Y:0.##} Q{far.X:0.##},{far.Y:0.##} {low.X:0.##},{low.Y:0.##} Q{near.X:0.##},{near.Y:0.##} {top.X:0.##},{top.Y:0.##} Z ");
    }

    private static string Emblem()
    {
        string claws = Slash(new(-Apart, Steps), Long * Shorter, Thick) + Slash(Vector2.Zero, Long, Thick * 1.08f) + Slash(new(Apart, -Steps), Long * Shorter, Thick);
        string Layer(string color, float wide, float strong = 1f) => FormattableString.Invariant(
            $"<path d=\"{claws}\" fill=\"{color}\" stroke=\"{color}\" stroke-width=\"{wide}\" stroke-linejoin=\"round\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\"/>");
        return Layer(Rim, 13.5f, 0.45f) + Layer(Edge, 11f) + Layer(Black, 5f) + $"<path d=\"{claws}\" fill=\"{Amber}\"/>";
    }

    private static Texture2D Draw(int size, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * Scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
