using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend.Ui;

public partial class OptionsList : Control
{
    private Control _pages = null!, _highlight = null!;
    private OptionRow[] _rows = [];

    public override void _Ready() => (_pages, _highlight) = (GetNode<Control>("Pages"), GetNode<Control>("Pages/Highlight"));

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
        if (picked < 0 || picked >= _rows.Length) return;
        float step = _rows[0].CustomMinimumSize.Y, top = picked * step, whole = _rows.Length * step;
        _highlight.Position = new Vector2(0, top);
        float up = Math.Clamp(-_pages.Position.Y, Math.Max(0f, top + step - Size.Y), top);
        _pages.Position = new Vector2(0, -Math.Clamp(up, 0f, Math.Max(0f, whole - Size.Y)));
    }

    internal int Hit(Vector2 point) => !GetGlobalRect().HasPoint(point) ? -1 : Array.FindIndex(_rows, r => r.GetGlobalRect().HasPoint(point));
}
