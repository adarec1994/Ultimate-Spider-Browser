using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend.Ui;

public partial class PausePage : Page
{
    internal readonly record struct Line(string Left, string Right, Color Color, bool Large);

    private const float Step = 30f;
    private Label[] _left = [], _right = [], _names = [], _stamps = [];
    private int _shown, _first;
    private bool _bar;
    private int _count;
    private const int Held = 7;
    private readonly ScrollMark _mark = new() { Name = "ScrollMark", Visible = false, MouseFilter = MouseFilterEnum.Ignore };

    private bool Unfolded => !Player("Fold")!.IsPlaying();
    internal OptionsList Options => GetNode<OptionsList>("Options");

    public override void _Ready()
    {
        (_left, _right) = (Lines(GetNode("List/Left")), Lines(GetNode("List/Right")));
        (_names, _stamps) = (Fill("Slots/Left", "Row", 3, Held, Step), Fill("Slots/Right", "Row", 3, Held, Step));
        GetNode("Slots").AddChild(_mark);
        (_mark.Position, _mark.Size) = (new Vector2(572f, 190f), new Vector2(ScrollMark.Wide, Held * Step));
        Player("Fold")!.AnimationChanged += (_, _) => Player("Band")!.Play("loop");
    }

    public override void Open()
    {
        Player("Band")!.Stop();
        Restart(Player("Fold"), "rise");
        Player("Fold")!.Queue("open");
        _first = 0;
    }

    private void Turn(string body, string header, string bar, bool onBar)
    {
        _bar = onBar;
        foreach (var name in new[] { "List", "Slots", "Options" }) GetNode<Control>(name).Visible = name == body;
        if (body == "Options") GetNode<Control>("Options").Modulate = new Color(Colors.White, GetNode<Control>("AllBox03").Modulate.A * (Player("Fold")!.CurrentAnimation == "rise" ? 0f : 1f));
        Say(GetNode<Label>("Header"), header);
        Say(GetNode<Label>("Resume"), bar, onBar ? MainMenu.Lit : MainMenu.Plain, onBar ? 1.2f : 1f);
    }

    private static void Write(PausePage page, Label[] left, Label[] right, ReadOnlySpan<Line> lines)
    {
        for (int i = 0; i < left.Length; ++i)
        {
            left[i].Visible = i < lines.Length;
            if (i < right.Length) right[i].Visible = i < lines.Length;
            if (i >= lines.Length) continue;
            float size = lines[i].Large ? 1.2f : 1f;
            page.Say(left[i], lines[i].Left, lines[i].Color, size);
            if (i < right.Length) page.Say(right[i], lines[i].Right, lines[i].Color, size);
        }
    }

    internal void ShowGoals(string header, Line[] goals, int picked, string explanation, string? notice, string bar)
    {
        bool onBar = picked >= goals.Length;
        Turn("List", header, bar, onBar);
        (_shown, _first) = (goals.Length, 0);
        Write(this, _left, _right, goals);
        Mark("List", onBar ? -1 : picked);
        GetNode<Control>("List/Scroll").Visible = false;
        GetNode<Control>("List/Explain").Visible = true;
        Say(GetNode<Label>("List/Explain/Text"), explanation);
        GetNode<Control>("List/Notice").Visible = Unfolded && notice != null;
        if (notice != null) Say(GetNode<Label>("List/Notice/Text"), notice);
    }

    internal void ShowMessages(string header, string[] titles, int picked, string bar)
    {
        bool onBar = picked >= titles.Length, scrolls = titles.Length > _left.Length;
        Turn("List", header, bar, onBar);
        int at = Math.Min(picked, Math.Max(0, titles.Length - 1));
        _shown = Math.Min(_left.Length, titles.Length);
        _first = Math.Clamp(_first, Math.Max(0, at - _left.Length + 1), Math.Max(0, Math.Min(at, titles.Length - _shown)));
        var lines = new Line[_shown];
        for (int i = 0; i < _shown; ++i)
        {
            bool lit = _first + i == picked;
            lines[i] = new Line(titles[_first + i], "", lit ? MainMenu.Lit : MainMenu.Idle, lit);
        }
        Write(this, _left, _right, lines);
        Mark("List", onBar ? -1 : at - _first);
        GetNode<Control>("List/Explain").Visible = GetNode<Control>("List/Notice").Visible = false;
        GetNode<Control>("List/Scroll").Visible = scrolls;
        if (!scrolls || !Unfolded) return;
        var spider = GetNode<Control>("List/Scroll/ScrollSpiderIcon01");
        spider.Position = new Vector2(spider.Position.X, 172f + 184f * at / (titles.Length - 1f));
    }

    internal void ShowSlots(string header, Line[] slots, int picked, string bar, string none)
    {
        bool onBar = picked >= slots.Length;
        Turn("Slots", header, bar, onBar);
        (_shown, _count) = (Math.Min(Held, slots.Length), slots.Length);
        if (!onBar) _first = Window(_first, _shown, _count, picked);
        for (int i = 0; i < _names.Length; ++i)
        {
            _names[i].Visible = i < Math.Max(1, _shown);
            _stamps[i].Visible = i < _shown;
            if (i >= _shown) continue;
            var line = slots[_first + i];
            Say(_names[i], line.Left, line.Color, line.Large ? 1.2f : 1f);
            Say(_stamps[i], line.Right, line.Color);
        }
        if (_count == 0) Say(_names[0], none, MainMenu.Plain);
        _mark.Show(_count == 0 ? 1f : (float)Held / _count, _count <= Held ? 0f : (float)_first / (_count - Held));
        Mark("Slots", onBar ? -1 : picked - _first);
    }

    internal void ShowOptions(string header, string hint)
    {
        Turn("Options", header, hint, false);
        _shown = 0;
    }

    internal override int? Drag(Vector2 point) => GetNode<Control>("Slots").Visible && _mark.Reads(point) is { } share ? Mathf.RoundToInt(share * (_count - 1)) : null;

    private void Mark(string body, int line)
    {
        var mark = GetNode<Control>(body + "/Highlight");
        mark.Visible = Unfolded && line >= 0;
        mark.Position = new Vector2(0, Step * line);
    }

    public override int Hit(Vector2 point)
    {
        if (Options.Visible) return Options.Hit(point);
        if (GetNode<Control>("Slots").Visible && _mark.Reads(point) != null) return -1;
        if (GetNode<Control>("Resume").GetGlobalRect().HasPoint(point)) return int.MaxValue;
        var lines = GetNode<Control>("Slots").Visible ? _names : _left;
        for (int i = 0; i < _shown && i < lines.Length; ++i)
        {
            Rect2 line = lines[i].GetGlobalRect(), paper = GetNode<Control>("AllBox03").GetGlobalRect();
            var row = new Rect2(paper.Position.X, line.Position.Y, paper.Size.X, line.Size.Y);
            if (row.HasPoint(point)) return _first + i;
        }
        return -1;
    }
}
