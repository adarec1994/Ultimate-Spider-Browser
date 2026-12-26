using Godot;
using System;

namespace SpiderBrowser.Frontend;

public partial class CombatHud
{
    private const float CrownTime = 6f, CrownIn = 0.25f, CrownOut = 0.6f;
    private string _crown = "";
    private float _crownAge = float.MaxValue;

    public string Crowned => _wins && _crownAge < CrownTime * 3f ? _crown : "";

    private bool _wins;

    internal void Crown(string text, bool wins = true)
    {
        (_crown, _crownAge, _wins) = (text, 0f, wins);
        Play("FE_MD_IN");
        QueueRedraw();
    }

    private bool Crowns(float dt)
    {
        if (_crownAge < float.MaxValue) _crownAge += dt;
        return _crownAge < CrownTime;
    }

    private void DrawCrown(Transform2D page)
    {
        if (_crownAge >= CrownTime || _title == null) return;
        float grow = Math.Clamp(_crownAge / CrownIn, 0f, 1f), fade = Math.Clamp((CrownTime - _crownAge) / CrownOut, 0f, 1f);
        float size = Math.Min(1.15f, 560f / Math.Max(1f, _title.Width(_crown))) * Mathf.Lerp(1.7f, 1f, grow);
        DrawSetTransformMatrix(page);
        if (_frame != null) DrawTextureRect(_frame, new Rect2(24f, 150f, 592f, 64f), false, new Color(1f, 1f, 1f, fade * grow));
        _title.Write(this, _crown, new Vector2(320f, 182f - 0.5f * TitleHeight * size), size, new Color(LinkColor, fade * grow), true);
        DrawSetTransformMatrix(Transform2D.Identity);
    }
}
