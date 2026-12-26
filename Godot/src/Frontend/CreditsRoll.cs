using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SpiderBrowser.Frontend;

internal sealed class CreditsRoll(string[] text)
{
    private const float Below = 480f, Middle = 320f, Step = 20f, Pace = 75f, Haste = 350f, Push = 0.3f;
    private static readonly Color Ink = Color.Color8(200, 200, 200);

    private readonly (string Words, float Size)[] _lines = [.. (text.Length > 0 && text[^1] == "" ? text[..^1] : text).Select(line =>
        (Regex.Replace(line, @"\\[f2]\[[^\]]*\]", ""), Regex.Match(line, @"\\2\[([\d.]+)\]") is { Success: true } size ? float.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture) : 1f))];
    private float _top = Below;

    internal IEnumerable<(string Words, float Size)> Lines => _lines;
    internal float Top => _top;
    private float Tall => _lines.Length * Step;
    public float Age { get; private set; }
    public bool Over => _top <= -Tall;

    public void Advance(float dt, float push)
    {
        Age += dt;
        _top = Math.Clamp(_top + (push > Push ? -Haste : push < -Push ? Haste : -Pace) * dt, -Tall - 2f * Below, Below);
    }

    public static float Pushed()
    {
        float stick = SpiderBrowser.Player.Pads.Left.Y;
        if (Math.Abs(stick) >= 0.1f) return stick;
        static bool Held(params Key[] keys) => keys.Any(Input.IsPhysicalKeyPressed);
        return (Held(Key.Down, Key.S) || SpiderBrowser.Player.Pads.Pressed(JoyButton.DpadDown) ? 1f : 0f) - (Held(Key.Up, Key.W) || SpiderBrowser.Player.Pads.Pressed(JoyButton.DpadUp) ? 1f : 0f);
    }

    public void Draw(Control canvas, MenuFont font)
    {
        for (int i = Math.Max(0, (int)(-(_top + 2f * Step) / Step)); i < _lines.Length && _top + i * Step < Below; ++i)
            font.Write(canvas, _lines[i].Words, new Vector2(Middle, _top + i * Step), _lines[i].Size, Ink, true);
    }
}
