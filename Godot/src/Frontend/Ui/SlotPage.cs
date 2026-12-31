using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend.Ui;

public partial class SlotPage : Page
{
    private Label[] _rows = [], _stamps = [];
    private int _picked = -1;
    private float _age;
    private int _first, _count;
    private const int Held = 5;
    private const float Step = 30f;
    private readonly ScrollMark _mark = new() { Name = "ScrollMark", Visible = false, MouseFilter = MouseFilterEnum.Ignore };

    public override void _Ready()
    {
        (_rows, _stamps) = (Fill("Rows", "Row", 3, Held, Step), Fill("Stamps", "Stamp", 3, Held, Step));
        AddChild(_mark);
        (_mark.Position, _mark.Size) = (new Vector2(581f, 249f), new Vector2(ScrollMark.Wide, Held * Step));
    }

    public override IEnumerable<Control> Targets => _rows.Take(Math.Min(Held, _count));
    public override int Hit(Vector2 point) => _mark.Reads(point) == null && base.Hit(point) is >= 0 and var line ? _first + line : -1;
    internal override int? Drag(Vector2 point) => _mark.Reads(point) is { } share ? Mathf.RoundToInt(share * (_count - 1)) : null;

    public override void Open()
    {
        base.Open();
        Restart(Player("Logo"), "open");
        (_age, _picked, _first) = (0f, -1, 0);
        SetProcess(true);
        GetNode<Control>("Highlight").Visible = false;
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        if (_age < 0.35f) return;
        GetNode<Control>("Highlight").Visible = _count > 0;
        SetProcess(false);
    }

    public void Show(string header, string[] names, string[] stamps, int picked, string none)
    {
        Say(GetNode<Label>("Header"), header);
        _count = names.Length;
        int shown = Math.Min(Held, _count);
        _first = Window(_first, shown, _count, picked);
        for (int i = 0; i < _rows.Length; ++i)
        {
            _rows[i].Visible = i < Math.Max(1, shown);
            _stamps[i].Visible = i < shown;
            if (i >= shown) continue;
            var color = _first + i == picked ? MainMenu.Highlight : Colors.White;
            Say(_rows[i], names[_first + i], color);
            Say(_stamps[i], stamps[_first + i], color);
        }
        if (_count == 0) Say(_rows[0], none, Colors.White);
        _mark.Show(_count == 0 ? 1f : (float)Held / _count, _count <= Held ? 0f : (float)_first / (_count - Held));
        GetNode<Control>("Stamps").Position = new Vector2(_count > Held ? -14f : 0f, 0f);
        GetNode<Control>("Highlight").Position = new Vector2(0, Step * (picked - _first) - 10f);
        if (_picked != picked) Restart(Player("Pick"), "pick");
        _picked = picked;
    }
}
