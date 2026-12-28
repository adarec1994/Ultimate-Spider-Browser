using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Frontend;

internal static class CarnageMark
{
    private const float Blood = 0.008f, Plain = 0.12f, Richer = 1.45f;
    private static readonly Dictionary<Texture2D, Texture2D> Made = [];
    internal static readonly Color Light = Color.Color8(0xE4, 0x34, 0x2C);

    internal static Texture2D? Red(Texture2D? art) => Painted(art, _ => true, Blood, Richer);
    internal static Texture2D? Greened(Texture2D? art) => Painted(art, hue => hue is > 0.58f and < 0.92f, 0.27f, 1.1f);
    internal static Texture2D? Stained(Texture2D? art) => Painted(art, hue => hue is > 0.58f and < 0.92f, Blood, Richer);
    internal static Texture2D? Steeled(Texture2D? art) => Painted(art, hue => hue is > 0.58f and < 0.92f, 0.56f, 0.35f);

    private static Texture2D? Painted(Texture2D? art, Func<float, bool> takes, float into, float richer) => Remade(art, image =>
    {
        byte[] data = image.GetData();
        for (int at = 0; at < data.Length; at += 4)
        {
            Color.Color8(data[at], data[at + 1], data[at + 2]).ToHsv(out float hue, out float rich, out float bright);
            if (rich <= Plain || !takes(hue)) continue;
            var red = Color.FromHsv(into, MathF.Min(1f, rich * richer), bright);
            (data[at], data[at + 1], data[at + 2]) = ((byte)red.R8, (byte)red.G8, (byte)red.B8);
        }
        return Image.CreateFromData(image.GetWidth(), image.GetHeight(), false, Image.Format.Rgba8, data);
    });

    internal static Texture2D? Mirrored(Texture2D? art) => Remade(art, image =>
    {
        image.FlipX();
        return image;
    });

    private static Texture2D? Remade(Texture2D? art, Func<Image, Image> change)
    {
        if (art == null) return null;
        if (Made.TryGetValue(art, out var known)) return known;
        var image = art.GetImage();
        if (image == null || image.IsEmpty()) return art;
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        var made = change(image);
        made.GenerateMipmaps();
        return Made[art] = ImageTexture.CreateFromImage(made);
    }
}
