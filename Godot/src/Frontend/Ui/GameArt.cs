using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Frontend.Ui;

internal static class GameArt
{
    private static GameAssets? _running;
    private static GameAssets? _known;
    private static readonly Dictionary<string, Texture2D?> Pictures = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, FontFile?> Fonts = new(StringComparer.OrdinalIgnoreCase);

    internal static GameAssets? Assets
    {
        get
        {
            var assets = _running ?? GameModel.Assets;
            if (assets == _known) return assets;
            _known = assets;
            Pictures.Clear();
            Fonts.Clear();
            return assets;
        }
    }

    internal static void Use(GameAssets? assets) => _running = assets;

    private static GameEntry? Find(GameAssets assets, uint type, string name)
    {
        uint hash = GameAssets.Hash(name);
        return assets.Resources.FirstOrDefault(e => e.Type == type && e.Hash == hash);
    }

    internal static Texture2D? Picture(string name)
    {
        if (name.Length == 0 || Assets is not { } assets) return null;
        if (Pictures.TryGetValue(name, out var known)) return known;
        var entry = Find(assets, 6, name) ?? Find(assets, 6, name + ".dds");
        return Pictures[name] = entry == null ? null : assets.Texture(entry);
    }

    internal static FontFile? Font(string name)
    {
        if (name.Length == 0 || Assets is not { } assets) return null;
        if (Fonts.TryGetValue(name, out var known)) return known;
        try { return Fonts[name] = Read(assets, name); }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException)
        {
            GD.PushWarning($"[Frontend] {name}: {e.Message}");
            return Fonts[name] = null;
        }
    }

    private static FontFile? Read(GameAssets assets, string name)
    {
        if (Find(assets, 17, name) is not { } entry || assets.ResolveTexture(entry, name) is not { } atlas) return null;
        var image = atlas.GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);

        var rows = System.Text.Encoding.ASCII.GetString(entry.ReadBytes(65536)).Split('\n')
            .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToArray();
        var cell = rows.FirstOrDefault(c => c.Length == 4 && c[0] == "cellheight") ?? throw new InvalidDataException("the font has no height");
        int tall = int.Parse(cell[1]), ascent = int.Parse(cell[3]);
        var size = new Vector2I(tall, 0);
        var font = new FontFile
        {
            ResourceName = name, Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.None,
            SubpixelPositioning = TextServer.SubpixelPositioning.Disabled, AllowSystemFallback = false,
            FixedSize = tall, FixedSizeScaleMode = TextServer.FixedSizeScaleMode.Enabled
        };
        font.SetTextureImage(0, size, 0, image);
        font.SetCacheAscent(0, tall, ascent);
        font.SetCacheDescent(0, tall, tall - ascent);
        foreach (var c in rows)
        {
            if (c.Length != 15 || !int.TryParse(c[0], out int code)) continue;
            int N(int i) => int.Parse(c[i]);
            font.SetGlyphAdvance(0, tall, code, new Vector2(N(6), 0));
            font.SetGlyphOffset(0, size, code, new Vector2(N(8), N(10) - ascent));
            font.SetGlyphSize(0, size, code, new Vector2(N(12), N(14)));
            font.SetGlyphUVRect(0, size, code, new Rect2(N(2), N(4), N(12), N(14)));
            font.SetGlyphTextureIdx(0, size, code, code == ' ' ? -1 : 0);
        }
        Mark(font, size, tall, ascent);
        return font;
    }

    private static void Mark(FontFile font, Vector2I size, int tall, int ascent)
    {
        if (Pads.Picture?.GetImage() is not { } image) return;
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        font.SetTextureImage(0, size, 1, image);
        float wide = MathF.Round(tall * 1.16f);
        for (char sign = Pads.FirstSign; sign < Pads.FirstSign + Pads.Kinds * Pads.Row; ++sign)
        {
            if (!Pads.IsSign(sign)) continue;
            font.SetGlyphAdvance(0, tall, sign, new Vector2(wide, 0));
            font.SetGlyphOffset(0, size, sign, new Vector2(0, (tall - wide) / 2f - ascent));
            font.SetGlyphSize(0, size, sign, new Vector2(wide, wide));
            font.SetGlyphUVRect(0, size, sign, Pads.Part(sign));
            font.SetGlyphTextureIdx(0, size, sign, 1);
        }
    }
}
