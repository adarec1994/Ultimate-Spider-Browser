using Godot;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend.Ui;

public partial class PauseMenu : Page
{
    private Label[] _rows = [];
    private int _count;
    private bool _barred;
    private float _aside;

    internal override void Widen(float wide)
    {
        base.Widen(wide);
        _aside = (wide - Usual) / 2f;
        GetNode<Control>("Left").Position = Vector2.Left * _aside;
        foreach (string name in new[] { "Right", "Rows" }) GetNode<Control>(name).Position = Vector2.Right * _aside;
        var mark = GetNode<Control>("Highlight");
        mark.Position = new Vector2(_aside, mark.Position.Y);
    }

    public override void _Ready() => _rows = Lines(GetNode("Rows"));

    public override IEnumerable<Control> Targets => _barred ? _rows.Take(_count).Append(GetNode<Control>("Resume")) : _rows.Take(_count);

    public override int Hit(Vector2 point)
    {
        var dialog = GetNode<Control>("Dialog");
        if (!dialog.Visible) return base.Hit(point);
        return dialog.GetNode<Control>("Yes").GetGlobalRect().HasPoint(point) ? 0 : dialog.GetNode<Control>("No").GetGlobalRect().HasPoint(point) ? 1 : -1;
    }

    public void Star(Texture2D? head, Texture2D? figure)
    {
        void Put(string name, Texture2D? own)
        {
            var picture = GetNode<PanelImage>(name);
            if (own == null && picture.HasMeta(Other))
            {
                picture.RemoveMeta(Other);
                picture.Refresh();
            }
            if (own == null || picture.Texture == own) return;
            picture.SetMeta(Other, true);
            picture.Texture = own;
        }
        Put("Left/SplashBack04", head);
        Put("SplashIcon", figure);
    }

    private const string Other = "other";

    public void Show(string header, string[] choices, bool[] closed, int picked, string bar, bool venom, bool barred, Texture2D? guest = null)
    {
        (_count, _barred) = (choices.Length, barred);
        Say(GetNode<Label>("Header"), header);
        GetNode<Control>("Left/SplashBack04").Visible = !venom && guest == null;
        GetNode<Control>("Left/SplashBackVenom").Visible = venom;
        var stand = GetNode<TextureRect>("Left/SplashBackGwen");
        stand.Visible = guest != null;
        if (guest != null) stand.Texture = guest;
        bool last = barred && picked == choices.Length;
        for (int i = 0; i < _rows.Length; ++i)
        {
            _rows[i].Visible = i < choices.Length;
            if (!_rows[i].Visible) continue;
            bool lit = i == picked && !closed[i];
            Say(_rows[i], choices[i], closed[i] ? MainMenu.Shut : lit ? MainMenu.Lit : MainMenu.Idle, lit ? 1.2f : 1f);
        }
        GetNode<Control>("Highlight").Visible = !last;
        GetNode<Control>("Highlight").Position = new Vector2(_aside, 24f * picked);
        Say(GetNode<Label>("Resume"), bar, last ? MainMenu.Lit : MainMenu.Plain, last ? 1.2f : 1f);
    }

    public void Ask(string? text, string yes, string no, bool second)
    {
        var dialog = GetNode<Control>("Dialog");
        if (text != null && !dialog.Visible) Restart(Player("Ask"), "open");
        dialog.Visible = text != null;
        if (text == null) return;
        Say(dialog.GetNode<Label>("Text"), text, MainMenu.Plain);
        Say(dialog.GetNode<Label>("Yes"), yes, second ? MainMenu.Idle : MainMenu.Lit, second ? 1f : 1.2f);
        Say(dialog.GetNode<Label>("No"), no, second ? MainMenu.Lit : MainMenu.Idle, second ? 1.2f : 1f);
    }
}
