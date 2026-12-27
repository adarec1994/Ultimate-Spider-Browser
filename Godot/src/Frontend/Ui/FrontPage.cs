using Godot;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend.Ui;

public partial class FrontPage : Page
{
    private const float Written = 0.28f, Marked = 0.35f, Step = 26f;
    private Label[] _rows = [];
    private int _picked = -1, _count;
    private float _age;

    public override void _Ready() => _rows = Lines(GetNode("Rows"));
    public override IEnumerable<Control> Targets => _rows.Take(_count);

    public override void Open()
    {
        base.Open();
        Restart(Player("Logo"), "open");
        (_age, _picked) = (0f, -1);
        SetProcess(true);
        Reveal();
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        Reveal();
        if (_age >= Marked) SetProcess(false);
    }

    private void Reveal()
    {
        GetNode<Control>("Rows").Visible = GetNode<Control>("Message").Visible = _age >= Written;
        GetNode<Control>("Highlight").Visible = _age >= Marked && _count > 0;
    }

    public void Show(string header, string message, string[] choices, int picked, bool firstClosed)
    {
        if (_count != choices.Length)
        {
            _count = choices.Length;
            Reveal();
        }
        Say(GetNode<Label>("Header"), header);
        Say(GetNode<Label>("Message"), message);
        float down = message.Length != 0 ? 57f : choices.Length > 6 ? -12f - 22f * (choices.Length - 7) : 0f;
        GetNode<Control>("Rows").Position = new Vector2(0, down);
        for (int i = 0; i < _rows.Length; ++i)
        {
            _rows[i].Visible = i < choices.Length;
            if (i < choices.Length) Say(_rows[i], choices[i], i == 0 && firstClosed ? Colors.Gray : i == picked ? MainMenu.Highlight : Colors.White);
        }
        GetNode<Control>("Highlight").Position = new Vector2(0, down + Step * picked);
        if (_picked != picked) Restart(Player("Pick"), "pick");
        _picked = picked;
    }
}
