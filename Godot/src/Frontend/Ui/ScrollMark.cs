using Godot;
using System;

namespace SpiderBrowser.Frontend.Ui;

public partial class ScrollMark : Control
{
    internal const float Wide = 18f;
    private static readonly Color Ink = Colors.Black, Paper = new("3a3a46"), Thumb = new("ffb52e");
    private float _seen = 1f, _at;
    private double _clock;

    internal bool Needed => _seen < 1f;

    internal void Show(float seen, float at)
    {
        (seen, at) = (Math.Clamp(seen, 0.05f, 1f), Math.Clamp(at, 0f, 1f));
        Visible = seen < 0.999f;
        if (seen == _seen && at == _at) return;
        (_seen, _at) = (Visible ? seen : 1f, at);
        QueueRedraw();
    }

    internal float? Reads(Vector2 point) => Needed && IsVisibleInTree() && GetGlobalRect() is var all && all.HasPoint(point)
        ? Math.Clamp(((point.Y - all.Position.Y) / all.Size.Y * Size.Y - Wide - Length / 2f) / Math.Max(1f, Room - Length), 0f, 1f) : null;

    private float Room => Size.Y - 2f * Wide;
    private float Length => Math.Max(24f, Room * _seen);

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        _clock += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float middle = Size.X / 2f, top = Wide + (Room - Length) * _at;
        DrawRect(new Rect2(middle - 4f, Wide, 8f, Room), Ink);
        DrawRect(new Rect2(middle - 2f, Wide + 2f, 4f, Room - 4f), Paper);
        DrawRect(new Rect2(middle - 6f, top, 12f, Length), Ink);
        DrawRect(new Rect2(middle - 4f, top + 2f, 8f, Length - 4f), Thumb);
        float beats = 1.5f * (0.5f + 0.5f * MathF.Sin((float)_clock * 5f));
        Arrow(-beats, _at > 0.001f, false);
        Arrow(Size.Y - Wide + beats, _at < 0.999f, true);

        void Arrow(float y, bool more, bool down)
        {
            if (!more) y = down ? Size.Y - Wide : 0f;
            var tint = new Color(1f, 1f, 1f, more ? 1f : 0.3f);
            var box = new Rect2(0f, y, Size.X, Wide).Grow(5f);
            if (GameArt.Picture("i_pm_arrow") is { } art) DrawTextureRect(art, down ? new Rect2(box.Position, new Vector2(box.Size.X, -box.Size.Y)) : box, false, tint);
            else DrawColoredPolygon(down ? [box.Position + new Vector2(8f, 5f), box.Position + new Vector2(15f, 5f), box.Position + new Vector2(9f, 14f)]
                : [box.Position + new Vector2(8f, 13f), box.Position + new Vector2(15f, 13f), box.Position + new Vector2(9f, 4f)], Thumb * tint);
        }
    }
}
