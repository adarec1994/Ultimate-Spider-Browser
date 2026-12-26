using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Frontend;

public partial class CombatHud
{
    private const float Overhead = 1.45f, SignHead = 0.95f, SignText = 0.7f, SignEdge = 34f, SignTop = 142f, Metres = 30f;

    private static readonly Vector2 AboveMap = new(90f, 285f);

    private void DrawSign(Transform2D page)
    {
        if (_mate is not { Shown: true, Staged: false } ally || GetViewport().GetCamera3D() is not { } camera) return;
        var place = ally.Place + Vector3.Up * Overhead;
        var inverse = page.AffineInverse();
        Vector2 low = inverse * Vector2.Zero + new Vector2(SignEdge, SignTop), high = inverse * Size - new Vector2(SignEdge, SignEdge), middle = (low + high) * 0.5f;
        var seen = camera.GlobalTransform.AffineInverse() * place;
        bool behind = camera.IsPositionBehind(place);
        var at = behind ? middle + new Vector2(seen.X, -seen.Y).Normalized() * 4000f : inverse * camera.UnprojectPosition(place);
        if (behind && MathF.Abs(seen.X) < 0.01f && MathF.Abs(seen.Y) < 0.01f) at = middle + Vector2.Down * 4000f;
        Vector2? way = null;
        if (at.X < low.X || at.X > high.X || at.Y < low.Y || at.Y > high.Y)
        {
            var off = at - middle;
            var half = (high - low) * 0.5f;
            at = middle + off * Math.Min(half.X / Math.Max(0.001f, MathF.Abs(off.X)), half.Y / Math.Max(0.001f, MathF.Abs(off.Y)));
            way = off.Normalized();
            if (at.X > high.X - AboveMap.X) at.Y = Math.Min(at.Y, AboveMap.Y);
        }
        bool down = _city.MateDown;
        var tint = down && _ticks % 20 < 12 ? Alarm : Tint(ally.Role);
        if (way is { } turn)
        {
            var side = new Vector2(-turn.Y, turn.X);
            var tip = at + turn * 31f;
            Vector2[] corners = [page * tip, page * (tip - turn * 9f + side * 6.5f), page * (tip - turn * 9f - side * 6.5f)];
            float line = 2.6f * page.X.Length();
            DrawPolyline([.. corners, corners[0]], Rim, 2f * line, true);
            foreach (var corner in corners) DrawCircle(corner, line, Rim, true, -1f, true);
            DrawColoredPolygon(corners, tint);
        }
        else at.Y -= 18f;
        Head(this, page, ally.Role, at, SignHead);
        if (_body == null) return;
        float far = (_city.ActiveHero is { } me ? me.GlobalPosition + me.RootOffset : camera.GlobalPosition).DistanceTo(ally.Place);
        string name = _city.MateTitle is { Length: > 0 } title ? title : ally.Role.Title;
        if (down) name += " IS DOWN!";
        if (far > Metres) name += $"  {far:F0}M";
        float wide = _body.Width(name) * SignText * 0.5f + 6f;
        var foot = new Vector2(Math.Clamp(at.X, low.X - SignEdge + wide, Math.Max(low.X - SignEdge + wide, high.X + SignEdge - wide)), at.Y < middle.Y && way != null ? at.Y + 16f : at.Y - 36f);
        DrawSetTransformMatrix(page);
        _body.Write(this, name, foot, SignText, tint, true);
        DrawSetTransformMatrix(Transform2D.Identity);
    }
}
