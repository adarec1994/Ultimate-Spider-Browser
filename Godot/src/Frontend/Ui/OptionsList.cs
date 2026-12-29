using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend.Ui;

public partial class OptionsList : Control
{
    private Control _pages = null!, _highlight = null!;
    private OptionRow[] _rows = [];

    private readonly ScrollMark _mark = new() { Name = "ScrollMark", Visible = false, MouseFilter = MouseFilterEnum.Ignore };

    public override void _Ready()
    {
        (_pages, _highlight) = (GetNode<Control>("Pages"), GetNode<Control>("Pages/Highlight"));
        const float beside = 493f;
        Size = new Vector2(beside + ScrollMark.Wide, Size.Y);
        AddChild(_mark);
        (_mark.Position, _mark.Size) = (new Vector2(beside, 0f), new Vector2(ScrollMark.Wide, Size.Y));
    }

    private float Step => _rows.Length == 0 ? 25f : _rows[0].CustomMinimumSize.Y;
    private float Spare => Math.Max(0f, _rows.Length * Step - Size.Y);
    internal int First => Mathf.CeilToInt((-_pages.Position.Y - 0.5f) / Step);
    internal int Last => Math.Min(_rows.Length - 1, First + Mathf.FloorToInt((Size.Y + 0.5f) / Step) - 1);
    internal bool Scrolls => Spare > 0.5f;

    private void Lift(float up)
    {
        up = Math.Clamp(up, 0f, Spare);
        _pages.Position = new Vector2(0, -up);
        _mark.Show(_rows.Length == 0 ? 1f : Size.Y / (_rows.Length * Step), Spare <= 0f ? 0f : up / Spare);
    }

    internal bool Wheel(int by)
    {
        if (!Scrolls) return false;
        Lift(MathF.Round((-_pages.Position.Y + by * 2 * Step) / Step) * Step);
        return true;
    }

    internal int? Drag(Vector2 point)
    {
        if (_mark.Reads(point) is not { } share) return null;
        Lift(MathF.Round(share * Spare / Step) * Step);
        return Math.Clamp(Mathf.RoundToInt((-_pages.Position.Y + share * Size.Y) / Step), 0, _rows.Length - 1);
    }

    internal IReadOnlyList<OptionRow> Rows => _rows;

    internal OptionRow[] Turn(string page)
    {
        foreach (var box in _pages.GetChildren().OfType<BoxContainer>()) box.Visible = box.Name == page;
        return _rows = [.. _pages.GetNode(page).GetChildren().OfType<OptionRow>().Where(r => r.Visible)];
    }

    internal IEnumerable<OptionRow> All(string page) => _pages.GetNode(page).GetChildren().OfType<OptionRow>();

    internal void Show(int picked, Func<string, (string Value, bool Open)> read)
    {
        for (int i = 0; i < _rows.Length; ++i)
        {
            var (value, open) = read(_rows[i].Option);
            _rows[i].Show(value, open, i == picked);
        }
        if (picked < 0 || picked >= _rows.Length)
        {
            Lift(-_pages.Position.Y);
            return;
        }
        float step = _rows[0].CustomMinimumSize.Y, top = picked * step;
        _highlight.Position = new Vector2(0, top);
        float up = Math.Clamp(-_pages.Position.Y, Math.Max(0f, top + step - Size.Y), top);
        Lift(up);
    }

    internal int Hit(Vector2 point) => !GetGlobalRect().HasPoint(point) || _mark.Reads(point) != null ? -1 : Array.FindIndex(_rows, r => r.GetGlobalRect().HasPoint(point));
}
