using Godot;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Frontend;

public partial class CombatHud
{
    private const float WheelIn = 46f, WheelOut = 118f, WheelGap = 3.2f, WheelPop = 9f, WheelIcon = 60f, WheelOpens = 0.11f;
    private static readonly Vector2 WheelAt = new(320f, 240f);
    private static readonly Color Slate = new("8fa6c4"), Unlit = new(0.62f, 0.62f, 0.66f);
    private Texture2D? _dull;
    private SkillWheel? _wheel;
    private float _wheelShare;
    private float[] _pops = [];

    private bool Wheels(float dt)
    {
        var wheel = _city.ActiveHero?.Wheel;
        if (wheel != _wheel)
        {
            if (_wheel != null) _wheel.Sounds -= Play;
            if (wheel != null) wheel.Sounds += Play;
            (_wheel, _wheelShare, _pops) = (wheel, 0f, new float[wheel?.Slots ?? 0]);
        }
        dt /= (float)Math.Max(0.05, Engine.TimeScale);
        _wheelShare = Mathf.MoveToward(_wheelShare, _wheel?.Shown == true ? 1f : 0f, dt / WheelOpens);
        for (int i = 0; i < _pops.Length; ++i) _pops[i] = Mathf.MoveToward(_pops[i], _wheel!.Open && _wheel.Aimed == i ? 1f : 0f, dt / 0.08f);
        return _wheelShare > 0f;
    }

    private Texture2D? Dull()
    {
        if (_dull != null || Panel("text_box_small")?.Picture("tb_small_gradient_text") is not { } bright) return _dull;
        using var image = bright.GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.Convert(Image.Format.Rgba8);
        image.AdjustBcs(0.8f, 1.15f, 0f);
        image.GenerateMipmaps();
        return _dull = ImageTexture.CreateFromImage(image);
    }

    private static Vector2 Spoke(float angle, float radius) => WheelAt + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;

    private void Slice(float middle, float width, float inner, float outer, float grown, Color color, Texture2D? art)
    {
        const int Steps = 14;
        inner -= grown;
        outer += grown;
        float half = width * 0.5f;
        float Trim(float radius) => half - (0.5f * WheelGap - grown) / radius;
        var points = new Vector2[2 * (Steps + 1)];
        var uvs = new Vector2[points.Length];
        for (int i = 0; i <= Steps; ++i)
        {
            float share = 2f * i / Steps - 1f;
            points[i] = Spoke(middle + share * Trim(outer), outer);
            points[^(i + 1)] = Spoke(middle + share * Trim(inner), inner);
        }
        for (int i = 0; i < points.Length; ++i)
        {
            var from = (points[i] - WheelAt) / (WheelOut + WheelPop);
            uvs[i] = new Vector2(0.5f + 0.49f * from.X, 0.06f + 0.92f * MathF.Abs(from.Y));
        }
        if (art == null) DrawColoredPolygon(points, color);
        else DrawColoredPolygon(points, color, uvs, art);
    }

    private void DrawWheel(Transform2D page)
    {
        if (_wheel is not { } wheel || _wheelShare <= 0f) return;
        float ease = 1f - MathF.Pow(1f - _wheelShare, 3f), size = Mathf.Lerp(0.6f, 1f, ease);
        DrawSetTransformMatrix(Transform2D.Identity);
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0f, 0f, 0f, 0.38f * ease));
        var zoom = new Transform2D(new Vector2(size, 0f), new Vector2(0f, size), WheelAt * (1f - size));
        DrawSetTransformMatrix(page * zoom);
        int slots = wheel.Slots;
        float width = Mathf.Tau / slots;
        var box = Panel("text_box_small");
        Texture2D? gold = box?.Picture("tb_small_gradient_text"), violet = box?.Picture("tb_small_gradient_reward"), dull = Dull();
        for (int pass = 0; pass < 2; ++pass)
            for (int i = 0; i < slots; ++i)
            {
                bool aimed = _pops[i] > 0f;
                if (aimed != (pass == 1)) continue;
                var skill = i < wheel.Skills.Count ? wheel.Skills[i] : null;
                float middle = SkillWheel.Angle(i, slots), pop = WheelPop * _pops[i], inner = WheelIn + 0.4f * pop, outer = WheelOut + pop;
                bool on = skill?.On() == true;
                Slice(middle, width, inner, outer, 5f, Colors.Black, null);
                Slice(middle, width, inner, outer, 2.6f, _pops[i] > 0.5f ? LinkColor : Rim, null);
                Slice(middle, width, inner, outer, 1f, Colors.Black, null);
                var tint = skill == null ? Slate * new Color(0.42f, 0.42f, 0.42f) : _pops[i] > 0.5f || on ? Colors.White : Slate;
                Slice(middle, width, inner, outer, 0f, tint with { A = 1f }, on ? violet : skill != null && _pops[i] > 0.5f ? gold : dull);
                if (skill == null) continue;
                float wide = WheelIcon * (1f + 0.16f * _pops[i]);
                if (skill.Icon is { } icon) DrawTextureRect(icon, new Rect2(Spoke(middle, 0.5f * (inner + outer) + 2f) - Vector2.One * (0.5f * wide), Vector2.One * wide), false, skill.Allowed ? Colors.White : Unlit);
                if (!skill.Allowed) _body?.Write(this, "LOCKED", Spoke(middle, 0.5f * (inner + outer)) - new Vector2(0f, 6f), 0.56f, TextColor, true);
                if (on) _body?.Write(this, "ON", Spoke(middle, outer - 13f) - new Vector2(0f, 7f), 0.6f, LinkColor, true);
            }
        DrawCircle(WheelAt, WheelIn - 7f, Colors.Black);
        DrawCircle(WheelAt, WheelIn - 9.4f, Rim);
        DrawCircle(WheelAt, WheelIn - 11f, Colors.Black);
        if (wheel.Cored) DrawCore();
        else if (Panel("text_box_small")?.Picture("tb_detail_01") is { } spider) DrawTextureRect(spider, new Rect2(WheelAt - new Vector2(29f, 14.5f), new Vector2(58f, 29f)), false, new Color(1f, 1f, 1f, 0.9f));
        string name = wheel.Aimed < 0 ? wheel.Cored ? Binds.Told("\"SPACE\"") + " EVOLVE" : "SKILLS" : wheel.Chosen?.Name ?? "EMPTY";
        if (_title is { } title)
        {
            float letters = 0.85f, wideText = title.Width(name) * letters, y = WheelAt.Y + WheelOut + 24f;
            var plate = new Rect2(WheelAt.X - 0.5f * wideText - 18f, y, wideText + 36f, 30f);
            DrawRect(plate.Grow(4f), Colors.Black);
            DrawRect(plate.Grow(2f), Rim);
            DrawRect(plate, Colors.Black);
            title.Write(this, name, new Vector2(WheelAt.X, y + 15f - 0.5f * TitleHeight * letters), letters, wheel.Chosen == null ? TextColor : LinkColor, true);
        }
        DrawSetTransformMatrix(Transform2D.Identity);
    }
}
