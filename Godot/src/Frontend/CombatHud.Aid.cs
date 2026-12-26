using Godot;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Frontend;

public partial class CombatHud
{
    private static readonly Rect2 AidPlace = new(160f, 420f, 306f, 54f);
    private static readonly Color AidBack = new(0.05f, 0.06f, 0.09f, 0.78f), AidFill = new("7ed321"), AidDark = new("3f7d12"), Alarm = new("ff4a3a");

    private bool Falls => _city.HeroDown && _city.Paired || _city.MateDown;
    private string MateName => _city.MateTitle is { Length: > 0 } title ? title.ToUpperInvariant() : _mate?.Role.Title ?? "";

    private void DrawAid(Transform2D page)
    {
        string text;
        float share;
        if (_city.HeroDown && _city.Paired)
        {
            if (_city.MateDown) return;
            share = _city.Aided;
            text = share > 0f ? $"{MateName} IS HELPING YOU UP!" : $"YOU'RE DOWN! {MateName} CAN HELP YOU UP";
        }
        else if (_city.MayAid || _city.Aiding)
        {
            share = _city.Aid;
            text = _city.Aiding ? $"HELPING {MateName} UP..." : $"{Binds.Told("HOLD ~circle TO HELP")} {MateName} UP";
        }
        else return;
        DrawSetTransformMatrix(page);
        DrawRect(AidPlace.Grow(-4f), AidBack);
        if (_frame != null) DrawTextureRect(_frame, AidPlace, false);
        if (_body is { } body)
        {
            float size = Math.Min(0.8f, (AidPlace.Size.X - 24f) / Math.Max(1f, body.Width(text)));
            body.Write(this, text, new Vector2(AidPlace.GetCenter().X, AidPlace.Position.Y + 17f - 0.5f * FontHeight * size), size, TextColor, true);
        }
        var bar = new Rect2(AidPlace.Position + new Vector2(18f, 32f), new Vector2(AidPlace.Size.X - 36f, 11f));
        DrawRect(bar.Grow(2f), Rim);
        DrawRect(bar, Colors.Black);
        if (share > 0f)
        {
            var full = bar with { Size = new Vector2(bar.Size.X * Math.Min(1f, share), bar.Size.Y) };
            Vector2 low = full.Position + new Vector2(0f, full.Size.Y), right = new(full.Size.X, 0f);
            DrawPolygon([full.Position, full.Position + right, low + right, low], [AidFill, AidFill, AidDark, AidDark]);
        }
        for (int i = 1; i < 5; i++) DrawRect(new Rect2(bar.Position + new Vector2(bar.Size.X * i / 5f - 0.75f, 0f), new Vector2(1.5f, bar.Size.Y)), Rim);
        DrawSetTransformMatrix(Transform2D.Identity);
    }
}
