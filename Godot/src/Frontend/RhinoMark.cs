using Godot;
using System;

namespace SpiderBrowser.Frontend;

internal static class RhinoMark
{
    private const string Panel = "hg_boss_rhino", Head = "HG_boss_rhino_icon", Shape = "HG_boss_rhino_icon_white";
    private const int Tall = 50, Low = 20, Finer = 4;
    private const float Fills = 1.3f;
    private static Texture2D? _mark, _dot, _pin;
    internal static readonly Color Light = Color.Color8(0xB4, 0xC8, 0xD6);

    internal static Texture2D? Mark(Func<string, HudPanel?> panels) => _mark ??= Fitted(panels(Panel)?.Picture(Head), Tall);
    internal static Texture2D? Dot(Func<string, HudPanel?> panels) => _dot ??= Fitted(panels(Panel)?.Picture(Head), Low);

    internal static Texture2D? Pin(Func<string, HudPanel?> panels, Texture2D? like)
    {
        if (_pin != null || like == null || Drawn(panels(Panel)?.Picture(Shape)) is not { } shape || Drawn(like) is not { } old) return _pin;
        var room = old.GetUsedRect();
        var made = Image.CreateEmpty(old.GetWidth() * Finer, old.GetHeight() * Finer, false, Image.Format.Rgba8);
        shape.FlipX();
        shape = shape.GetRegion(shape.GetUsedRect());
        for (int y = 0; y < shape.GetHeight(); ++y)
            for (int x = 0; x < shape.GetWidth(); ++x) shape.SetPixel(x, y, new Color(1f, 1f, 1f, shape.GetPixel(x, y).A));
        float grow = Fills * Finer * Math.Min((float)room.Size.X / shape.GetWidth(), (float)room.Size.Y / shape.GetHeight());
        shape.Resize(Math.Max(1, Math.Min(made.GetWidth(), (int)(shape.GetWidth() * grow))), Math.Max(1, Math.Min(made.GetHeight(), (int)(shape.GetHeight() * grow))), Image.Interpolation.Cubic);
        made.BlitRect(shape, new Rect2I(Vector2I.Zero, shape.GetSize()), (made.GetSize() - shape.GetSize()) / 2);
        made.GenerateMipmaps();
        return _pin = ImageTexture.CreateFromImage(made);
    }

    internal static Texture2D? Facing(Texture2D? art)
    {
        if (Drawn(art) is not { } image) return art;
        image.FlipX();
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    private static Image? Drawn(Texture2D? art)
    {
        if (art?.GetImage()?.Duplicate() is not Image image || image.IsEmpty()) return null;
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        return image;
    }

    private static Texture2D? Fitted(Texture2D? art, int size)
    {
        if (Drawn(art) is not { } image) return null;
        image.FlipX();
        image = image.GetRegion(image.GetUsedRect());
        float grow = (float)size / image.GetHeight();
        image.Resize(Math.Max(1, (int)(image.GetWidth() * grow)), size, grow < 1f ? Image.Interpolation.Lanczos : Image.Interpolation.Cubic);
        for (int y = 0; y < image.GetHeight(); ++y)
            for (int x = 0; x < image.GetWidth(); ++x)
            {
                var ink = image.GetPixel(x, y);
                float bright = MathF.Pow(Math.Clamp(ink.Luminance, 0f, 1f), 0.75f) * 1.25f;
                if (ink.S < 0.4f) image.SetPixel(x, y, new Color(MathF.Min(1f, bright * 0.93f), MathF.Min(1f, bright), MathF.Min(1f, bright * 1.05f), ink.A));
            }
        return ImageTexture.CreateFromImage(image);
    }
}
