using Godot;
using System;

namespace SpiderBrowser.Player;

internal sealed partial class Reticle : CanvasLayer
{
    private sealed partial class Cross : Control
    {
        internal float Strength;
        internal bool Hot;

        public override void _Draw()
        {
            if (Strength <= 0f) return;
            var middle = Size * 0.5f;
            float scale = Size.Y / 720f;
            var ink = new Color(Hot ? new Color("ff3b30") : Colors.White, Strength);
            var rim = new Color(0f, 0f, 0f, 0.65f * Strength);
            for (int i = 0; i < 4; ++i)
            {
                var way = Vector2.Right.Rotated(i * MathF.PI / 2f);
                DrawLine(middle + way * 7f * scale, middle + way * 18f * scale, rim, 5f * scale);
                DrawLine(middle + way * 8f * scale, middle + way * 17f * scale, ink, 2.4f * scale);
            }
            DrawCircle(middle, 2.8f * scale, rim);
            DrawCircle(middle, 1.7f * scale, ink);
        }
    }

    private readonly Cross _cross = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private bool _on;

    public Reticle() => (Name, Layer) = ("Reticle", 1);

    public override void _Ready()
    {
        AddChild(_cross);
        _cross.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    internal void Show(bool on, bool hot)
    {
        if (_on == on && _cross.Hot == hot && _cross.Strength == (on ? 1f : 0f)) return;
        (_on, _cross.Hot) = (on, hot);
        _cross.Strength = Mathf.MoveToward(_cross.Strength, on ? 1f : 0f, 0.15f);
        _cross.QueueRedraw();
    }
}
