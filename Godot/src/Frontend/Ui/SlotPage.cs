using Godot;
using System.Collections.Generic;

namespace SpiderBrowser.Frontend.Ui;

public partial class SlotPage : Page
{
    private Label[] _rows = [], _stamps = [];
    private int _picked = -1;
    private float _age;

    public override void _Ready() => (_rows, _stamps) = (Lines(GetNode("Rows")), Lines(GetNode("Stamps")));
    public override IEnumerable<Control> Targets => _rows;

    public override void Open()
    {
        base.Open();
        Restart(Player("Logo"), "open");
        (_age, _picked) = (0f, -1);
        SetProcess(true);
        GetNode<Control>("Highlight").Visible = false;
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        if (_age < 0.35f) return;
        GetNode<Control>("Highlight").Visible = true;
        SetProcess(false);
    }

    public void Show(string header, string[] names, string[] stamps, bool[] empty, int picked)
    {
        Say(GetNode<Label>("Header"), header);
        for (int i = 0; i < _rows.Length && i < stamps.Length; ++i)
        {
            var color = i == picked ? MainMenu.Highlight : empty[i] ? Colors.Gray : Colors.White;
            Say(_rows[i], names[i], color);
            Say(_stamps[i], stamps[i], color);
        }
        GetNode<Control>("Highlight").Position = new Vector2(0, 30f * picked - 10f);
        if (_picked != picked) Restart(Player("Pick"), "pick");
        _picked = picked;
    }
}
