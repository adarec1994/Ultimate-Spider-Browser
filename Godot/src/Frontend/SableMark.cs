using Godot;
using System;
using System.Text;

namespace SpiderBrowser.Frontend;

internal static class SableMark
{
    private const int Size = 44, Small = 16;
    private const float Scale = 1.2f;
    private const string Silver = "#d3dae4", Shade = "#8f99a8", Edge = "#c3c3c8", Rim = "#20242c";
    private static Texture2D? _mark, _dot;
    internal static readonly Color Light = new(Silver);

    internal static Texture2D Mark => _mark ??= Draw(Size, Emblem());
    internal static Texture2D Dot => _dot ??= Draw(Small, $"{Plate(5.6f, Rim, 2.6f, 0.45f)}{Plate(4.7f, Edge, 1f)}{Plate(3.1f, "#000000", 1f)}{Plate(2.1f, Silver, 0.6f)}");

    private static Vector2[] Hexagon(float far) => Array.ConvertAll([0, 1, 2, 3, 4, 5], i => new Vector2(MathF.Sin(i * Mathf.Pi / 3f), -MathF.Cos(i * Mathf.Pi / 3f)) * far);

    private static string Points(ReadOnlySpan<Vector2> points)
    {
        var text = new StringBuilder();
        foreach (var point in points) text.Append(FormattableString.Invariant($"{point.X:0.##},{point.Y:0.##} "));
        return text.ToString();
    }

    private static string Plate(float far, string color, float round, float strong = 1f) => FormattableString.Invariant(
        $"<polygon points=\"{Points(Hexagon(far))}\" fill=\"{color}\" stroke=\"{color}\" fill-opacity=\"{strong}\" stroke-opacity=\"{strong}\" stroke-width=\"{round}\" stroke-linejoin=\"round\"/>");

    private static string Line(ReadOnlySpan<Vector2> points, string color, float thick) => FormattableString.Invariant(
        $"<polyline points=\"{Points(points)}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"{thick}\" stroke-linejoin=\"miter\" stroke-miterlimit=\"8\"/>");

    private static string Emblem()
    {
        const float Open = 0.62f;
        var ring = Hexagon(13.6f);
        Vector2[] half = [ring[1].Lerp(ring[2], Open), ring[1], ring[0], ring[5], ring[4].Lerp(ring[5], Open)], other = Array.ConvertAll(half, p => -p);
        Vector2[] top = [new(6.8f, -2.05f), new(6.8f, -4.1f), new(0f, -8f), new(-6.8f, -4.1f), new(-6.8f, -1.46f)], bottom = Array.ConvertAll(top, p => -p);
        Array.Reverse(bottom);
        return Plate(19.4f, Rim, 3f, 0.45f) + Plate(18.4f, Edge, 1.6f) + Plate(15.6f, "#000000", 1f) + Line(half, Shade, 2f) + Line(other, Shade, 2f) + Line([.. top, .. bottom], Silver, 3.3f);
    }

    private static Texture2D Draw(int size, string shapes)
    {
        using var image = new Image();
        int shown = Mathf.RoundToInt(size * Scale);
        image.LoadSvgFromString($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-{size / 2} -{size / 2} {size} {size}\" width=\"{shown}\" height=\"{shown}\">{shapes}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
}
