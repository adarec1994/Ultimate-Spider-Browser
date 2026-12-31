using Godot;
using System;

namespace SpiderBrowser.Frontend.Ui;

public partial class NamePage : Page
{
    internal const int Letters = 8, Accept = Letters;
    private const int Opening = 11, Pulse = 10, Burst = 38, Slot = 7, Header = 3, Logo = 8;
    private static readonly int[] Paper = [Logo, 11, 12, 13, 57, 39, 40];
    private const float Shown = 0.66f, Usually = 1.5f, Picked = 2f;
    private static readonly Rect2 Button = new(470f, 375f, 70f, 35f);
    private MenuPanel? _panel;
    private string _name = "", _header = "", _accept = "";
    private int _at;
    private float _age;

    public override float Length => _panel?.Main.Duration(Opening) ?? 0f;

    public override void Open()
    {
        _age = 0f;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _age += (float)delta;
        QueueRedraw();
    }

    internal void Show(MenuPanel panel, string name, int at, string header, string accept)
    {
        (_panel, _name, _at, _header, _accept) = (panel, name.PadRight(Letters), at, header, accept);
        QueueRedraw();
    }

    public override int Hit(Vector2 point)
    {
        point = GetGlobalTransform().AffineInverse() * point;
        if (Button.HasPoint(point)) return Accept;
        if (_panel == null || point.Y is < 245f or > 323f) return -1;
        for (int i = 0; i < Letters; ++i)
            if (Math.Abs(point.X - _panel.Main.Place(Slot + i).At.X) <= 23f) return i;
        return -1;
    }

    private void Write(string text, int label, float scale = 0f)
    {
        var (look, at, alpha) = _panel!.Main.Place(label);
        if (scale <= 0f) scale = look.Scale;
        Write(text, at, MainMenu.Plain with { A = alpha }, true, scale, look.Side);
    }

    private void Write(string text, Vector2 at, Color color, bool title, float scale, int side)
    {
        var font = title ? _panel!.Title : _panel!.Body;
        float wide = font.Width(text) * scale;
        at = new Vector2(side < 0 ? at.X : side > 0 ? at.X - wide : at.X - wide / 2f, at.Y - font.Tall * scale / 2f);
        font.Write(this, text, at, scale, color, false, 4096f);
    }

    public override void _Draw()
    {
        if (_panel is not { Main: var main }) return;
        main.Clear();
        float left = MathF.Min(_age, Length);
        main.Show(Logo);
        main.Animate(Opening, left);
        bool there = _age >= Length * Shown;
        if (there) main.Animate(Pulse, _age, true);
        float beside = main.Place(Slot + _at).At.X;
        if (there) main.Shift(Burst, beside);
        main.Keep(there ? [.. Paper, Burst] : Paper);
        main.Paint(this);
        Write(_header, Header);
        for (int i = 0; i < Letters; ++i) Write(_name[i].ToString(), Slot + i, i == _at ? Picked : Usually);
        if (_age >= Length) Write(_accept, Button.GetCenter(), MainMenu.Plain, false, 1.2f, 0);
        main.Clear();
    }
}
