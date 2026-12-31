using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Frontend;

internal sealed class MenuPanel
{
    internal readonly PanelLayout Main, Pause;
    internal readonly PanelLayout? Costumes;
    internal readonly Dictionary<string, Texture2D> CostumeIcons = [];
    private readonly byte[] _strings;
    private readonly Dictionary<string, string> _pc = new(StringComparer.OrdinalIgnoreCase);
    internal readonly MenuFont Title, Body;
    internal readonly string Legal;
    internal readonly string[] Credits;
    internal readonly GameAssets Assets;

    internal MenuPanel(GameMount mount)
    {
        var assets = Assets = new GameAssets(mount) { ExpandDxt1 = true };
        GameEntry Resource(uint type, string name) =>
            assets.Resources.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name))
            ?? throw new InvalidDataException("Missing menu resource " + name);
        string FileText(string path) => mount.TryGet("game://" + path, out var file)
            ? Encoding.Latin1.GetString(file.ReadBytes(1024 * 1024)).TrimEnd('\0') : "";
        _strings = Resource(48, "GLOBALTEXT_ENGLISH_PS2").ReadBytes(1024 * 1024);
        foreach (var line in FileText("usm_lte.usm").Split('\n'))
        {
            int sep = line.IndexOf('=');
            if (sep > 0) _pc[line[..sep]] = line[(sep + 1)..].Trim().Replace("\\n", "\n");
        }
        Legal = Encoding.Latin1.GetString(Resource(19, "LEGAL_ENGLISH_PS2").ReadBytes(8192))
            .TrimEnd('\0').Replace("~copy_right", "(c)");
        Credits = FileText("packs/bcfusm.dat").Replace("\r", "").Split('\n');
        Title = new MenuFont(assets, Resource(17, "DAMNNOISYKIDS"), "DAMNNOISYKIDS");
        Body = new MenuFont(assets, Resource(17, "I_UPUPANDAWAY"), "I_UPUPANDAWAY");

        Main = new PanelLayout(assets, Resource(18, "MAIN_MENU"), 58, 31);
        Pause = new PanelLayout(assets, Resource(18, "PAUSE_MENU_INTERFACE"), 175, 6);
        var outfits = assets.Resources.FirstOrDefault(e => e.Type == 18 && e.Hash == GameAssets.Hash("unlock_costumes"));
        if (outfits != null)
        {
            try
            {
                Costumes = new PanelLayout(assets, outfits, 22, 0);
                foreach (var suit in Player.HeroCostume.Spider.Concat(Player.HeroCostume.Venom))
                    if (assets.ResolveTexture(outfits, suit.Icon) is { } icon) CostumeIcons[suit.Icon] = icon;
            }
            catch (InvalidDataException e) { GD.PushWarning($"[Costumes] {e.Message}"); }
        }
    }

    internal string Local(string key, string fallback) => _pc.GetValueOrDefault(key, fallback);
    internal string Text(int id)
    {
        if (_pc.TryGetValue($"{id}", out var own)) return own.Replace("~start", "\"ENTER\"");
        int start = BitConverter.ToInt32(_strings, 8) + BitConverter.ToInt32(_strings, 16 + id * 4);
        int end = Array.IndexOf(_strings, (byte)0, start);
        return Encoding.Latin1.GetString(_strings, start, end - start);
    }
}

internal sealed class PanelLayout
{
    internal readonly record struct Pose(Vector2 Center, Vector2 Scale, float Angle, float Alpha);
    private readonly record struct Quad(Texture2D? Texture, Rect2 Source, Rect2 Bounds, Color Tint);
    private record Sprite(Quad[] Parts, float Depth)
    {
        public Vector2 Center => Parts[0].Bounds.GetCenter();
    }
    private record Track(int Target, bool Sprite, (float Time, Pose Value)[] Keys);
    private record Clip(float Duration, Track[] Tracks);
    internal readonly record struct Text(Vector2 Rest, Vector2 Offset, float Scale, bool Title, int Side, int Up, float Width, float Step);
    private readonly List<Text> _labels = [];
    private readonly List<Sprite> _sprites = [];
    private readonly List<Clip> _clips = [];
    private readonly Dictionary<int, Pose> _active = [];
    private readonly Dictionary<int, Pose> _text = [];
    private readonly int[] _order;

    internal PanelLayout(GameAssets assets, GameEntry panel, int minSprites, int minClips)
    {
        var bytes = panel.ReadBytes(4 * 1024 * 1024);
        int Word(int pos) => BitConverter.ToInt32(bytes, pos);
        float F(int pos) => BitConverter.ToSingle(bytes, pos);
        Vector2 V(int pos) => new(F(pos), F(pos + 4));
        int Count(int pos, int max)
        {
            int n = Word(pos);
            return n >= 0 && n <= max ? n : throw new InvalidDataException("Invalid panel count.");
        }
        int quadCount = Count(4, 512), labels = Count(24, 512), clips = Count(44, 128);
        if (quadCount < minSprites || clips < minClips) throw new InvalidDataException("Incomplete panel " + panel.Name);
        int at = 60 + 4 * quadCount;
        string Name()
        {
            int end = Array.IndexOf(bytes, (byte)0, at);
            if (end < at || end - at > 256) throw new InvalidDataException("Invalid panel name.");
            string value = Encoding.ASCII.GetString(bytes, at, end - at);
            at = (end + 4) & ~3;
            return value;
        }
        for (int i = 0; i < quadCount; ++i)
        {
            if (Word(at) != 0x21d) throw new InvalidDataException($"Invalid menu quad {i}.");
            int pieces = Count(at + 32, 512);
            if (pieces == 0) throw new InvalidDataException("Empty menu sprite.");
            float depth = F(at + 8);
            at += 76 + pieces * 4;
            var parts = new Quad[pieces];
            for (int j = 0; j < pieces; j++)
            {
                int a = at + 20, b = a + 60;
                at += 140;
                var texture = Word(at - 12) > 0 ? assets.ResolveTexture(panel, Name()) : null;
                Vector2 size = texture?.GetSize() ?? Vector2.One;
                var bounds = new Rect2(V(a), V(b) - V(a));
                uint argb = (uint)Word(a + 16);
                var tint = new Color((argb << 8) | (argb >> 24));
                Vector2 start = V(a + 8) * size, end = V(b + 8) * size;
                var source = new Rect2(start.Min(end), end - start);
                parts[j] = new Quad(texture, source, bounds.Abs(), tint);
            }
            Name();
            _sprites.Add(new Sprite(parts, depth));
        }
        _order = Enumerable.Range(0, quadCount).OrderByDescending(i => _sprites[i].Depth).ToArray();
        at += 4 * labels;
        for (int i = 0; i < labels; ++i)
        {
            int kind = Word(at), anchor = bytes[at + 100];
            if (kind is not (0x220 or 0x21f)) throw new InvalidDataException("Invalid menu label.");
            _labels.Add(new Text(V(at + 52), V(at + 44), F(at + 60), Word(at + 24) == 4, (anchor & 0x10) != 0 ? -1 : (anchor & 0x20) != 0 ? 1 : 0,
                (anchor & 0x40) != 0 ? -1 : (anchor & 0x80) != 0 ? 1 : 0, kind == 0x21f ? Word(at + 124) : 0f, kind == 0x21f ? F(at + 112) : 0f));
            at += kind == 0x220 ? 104 : 160;
            Name();
        }

        at += 4 * clips;
        for (int i = 0; i < clips; ++i)
        {
            var tracks = new Track[Count(at + 4, 512)];
            float duration = F(at + 20);
            at += 48 + 4 * tracks.Length;
            for (int j = 0; j < tracks.Length; ++j)
            {
                int count = Count(at + 4, 4096);
                int target = Word(at + 20);
                bool sprite = bytes[at + 24] == 1;
                at += 28 + count * 4;
                var keys = new (float, Pose)[count];
                for (int k = 0; k < count; ++k, at += 28)
                    keys[k] = (F(at + 20), new Pose(V(at), V(at + 8), F(at + 16), F(at + 24)));
                tracks[j] = new Track(target, sprite, keys);
            }
            _clips.Add(new Clip(duration, tracks));
        }
    }

    internal void Clear() { _active.Clear(); _text.Clear(); }
    internal float Duration(int index) => _clips[index].Duration;
    internal Pose Label(int id) => _text[id];

    internal void Animate(int index, float seconds, bool repeat = false, float offsetY = 0)
    {
        var clip = _clips[index];
        if (repeat && clip.Duration > 0) seconds %= clip.Duration;
        foreach (var track in clip.Tracks)
        {
            var keys = track.Keys;
            if (keys.Length == 0) continue;
            int k = 0;
            while (k + 1 < keys.Length && keys[k + 1].Time <= seconds) ++k;
            var (time, value) = keys[k];
            if (k + 1 < keys.Length)
            {
                var (next, b) = keys[k + 1];
                float t = Mathf.Clamp((seconds - time) / Math.Max(0.0001f, next - time), 0, 1);
                value = new Pose(value.Center.Lerp(b.Center, t), value.Scale.Lerp(b.Scale, t),
                    Mathf.Lerp(value.Angle, b.Angle, t), Mathf.Lerp(value.Alpha, b.Alpha, t));
            }
            (track.Sprite ? _active : _text)[track.Target] =
                value with { Center = value.Center + Vector2.Down * offsetY };
        }
    }

    internal void Show(int index, float offsetY = 0) =>
        _active[index] = new Pose(_sprites[index].Center + Vector2.Down * offsetY, Vector2.One, 0, 1);

    internal void Hide(int index) => _active.Remove(index);

    internal void Keep(ReadOnlySpan<int> wanted)
    {
        foreach (int index in _active.Keys.ToArray())
            if (!wanted.Contains(index)) _active.Remove(index);
    }

    internal (Text Look, Vector2 At, float Alpha) Place(int id)
    {
        var look = _labels[id];
        return _text.TryGetValue(id, out var pose) ? (look with { Scale = look.Scale * pose.Scale.X }, pose.Center + (look.Offset + new Vector2(0f, 1.328f)) * pose.Scale, pose.Alpha) : (look, look.Rest, 1f);
    }

    internal void Move(int index, float offsetY)
    {
        var pose = _active[index];
        _active[index] = pose with { Center = pose.Center + Vector2.Down * offsetY };
    }

    internal void Shift(int index, float x)
    {
        if (_active.TryGetValue(index, out var pose)) _active[index] = pose with { Center = new Vector2(x, pose.Center.Y) };
    }

    internal void FillFromLeft(int index, float fraction)
    {
        var pose = _active[index];
        float scale = Mathf.Clamp(fraction, 0, 1);
        float width = _sprites[index].Parts[0].Bounds.Size.X * pose.Scale.X;
        _active[index] = pose with
        {
            Center = pose.Center - Vector2.Right * (width * (1 - scale) / 2),
            Scale = new Vector2(pose.Scale.X * scale, pose.Scale.Y)
        };
    }

    private static bool Spans(Rect2 bounds) => bounds.Position.X <= 4f && bounds.End.X >= 636f;

    internal void Paint(Control canvas, float wide = 640f)
    {
        int behind = Array.FindLastIndex(_order, i => _active.ContainsKey(i) && Spans(_sprites[i].Parts[0].Bounds)), at = 0;
        foreach (int i in _order)
        {
            float grown = at++ <= behind ? wide / 640f : 1f;
            if (!_active.TryGetValue(i, out var pose) || pose.Alpha <= 0) continue;
            var sprite = _sprites[i];
            foreach (var q in sprite.Parts)
            {
                var bounds = new Rect2(pose.Center + (q.Bounds.Position - sprite.Center) * pose.Scale,
                    q.Bounds.Size * pose.Scale);
                if (grown != 1f) bounds = new Rect2(new Vector2(320f + (bounds.Position.X - 320f) * grown, bounds.Position.Y), new Vector2(bounds.Size.X * grown, bounds.Size.Y));
                Color color = q.Tint;
                color.A *= pose.Alpha;
                if (q.Texture != null) canvas.DrawTextureRectRegion(q.Texture, bounds, q.Source, color);
                else canvas.DrawRect(bounds, color);
            }
        }
    }
}

internal sealed class MenuFont
{
    private record Glyph(Rect2 Source, Vector2 Offset, float Advance);
    private readonly Texture2D _atlas;
    private readonly Dictionary<char, Glyph> _glyphs = [];
    private readonly float _tall = 24f;
    internal float Tall => _tall;

    internal MenuFont(GameAssets assets, GameEntry metrics, string name)
    {
        _atlas = assets.ResolveTexture(metrics, name) ?? throw new InvalidDataException("Missing font " + name);
        foreach (string line in Encoding.ASCII.GetString(metrics.ReadBytes(65536)).Split('\n'))
        {
            var col = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (col.Length == 4 && col[0] == "cellheight") _tall = int.Parse(col[1]);
            if (col.Length != 15 || !int.TryParse(col[0], out var code)) continue;
            int N(int i) => int.Parse(col[i]);
            _glyphs[(char)code] = new Glyph(new Rect2(N(2), N(4), N(12), N(14)), new Vector2(N(8), N(10)), N(6));
        }
    }

    private const float SignSize = 1.16f;

    internal float Width(string text) => text.Sum(c => _glyphs.GetValueOrDefault(c)?.Advance ?? (Pads.IsSign(c) ? _tall * SignSize : 0f));

    internal List<string> Lines(string text, float width)
    {
        var lines = new List<string>();
        foreach (string part in text.Split("\\n"))
        {
            string line = "";
            foreach (string word in part.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && width > 0f && Width(longer) > width)
                {
                    lines.Add(line);
                    longer = word;
                }
                line = longer;
            }
            lines.Add(line);
        }
        return lines;
    }

    internal void Write(Control canvas, string text, Vector2 at, float scale, Color color,
        bool centered = false, float maxWidth = 620, Vector2? between = null)
    {
        float width = Width(text);
        if (width <= 0) return;
        scale = Math.Min(scale, maxWidth / width);
        if (centered) at.X -= width * scale / 2;
        foreach (char c in text)
        {
            bool sign = Pads.IsSign(c);
            if (!_glyphs.TryGetValue(c, out var glyph) && !sign) continue;
            glyph ??= new Glyph(Pads.Part(c), new Vector2(0f, _tall * (1f - SignSize) / 2f), _tall * SignSize);
            var (place, part) = (new Rect2(at + glyph.Offset * scale, (sign ? new Vector2(glyph.Advance, glyph.Advance) : glyph.Source.Size) * scale), glyph.Source);
            float grain = sign ? glyph.Advance * scale / Pads.Cell : scale;
            if (between is { } window && part.Size.Y > 0f)
            {
                float top = Math.Clamp(window.X - place.Position.Y, 0f, place.Size.Y), bottom = Math.Clamp(place.End.Y - window.Y, 0f, place.Size.Y - top);
                place = place.GrowIndividual(0f, -top, 0f, -bottom);
                part = part.GrowIndividual(0f, -top / grain, 0f, -bottom / grain);
            }
            if (sign && part.Size.Y > 0.01f && color.Luminance > 0.2f && Pads.Picture is { } signs) canvas.DrawTextureRectRegion(signs, place, part, new Color(Colors.White, color.A));
            else if (!sign && c != ' ' && part.Size.Y > 0.01f) canvas.DrawTextureRectRegion(_atlas, place, part, color);
            at.X += glyph.Advance * scale;
        }
    }
}
