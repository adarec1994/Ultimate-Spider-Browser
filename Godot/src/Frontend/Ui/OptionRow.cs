using Godot;

namespace SpiderBrowser.Frontend.Ui;

[Tool]
public partial class OptionRow : Control
{
    private string _caption = "";

    [Export] public string Option { get; set; } = "";
    [Export] public bool Plain { get; set; }
    [Export] public string Caption { get => _caption; set { _caption = value; Write(); } }

    public override void _Ready() => Write();

    private void Write()
    {
        if (GetNodeOrNull<Label>("Caption") is { } label) label.Text = _caption;
    }

    internal int Arrow(Vector2 point) => Plain ? 0 : GetNode<Label>("Less").GetGlobalRect().HasPoint(point) ? -1 : GetNode<Label>("More").GetGlobalRect().HasPoint(point) ? 1 : 0;

    internal int Side(Vector2 point)
    {
        var value = GetNode<Label>("Value").GetGlobalRect();
        if (Plain || !GetNode<Label>("Value").Visible || point.X < GetNode<Label>("Less").GetGlobalRect().Position.X) return 0;
        return point.X < value.GetCenter().X ? -1 : 1;
    }

    internal void Show(string value, bool open, bool picked)
    {
        var tint = !open ? Colors.DarkGray : picked ? MainMenu.Highlight : Colors.White;
        foreach (var name in new[] { "Less", "Value", "More" }) GetNode<Label>(name).Visible = value.Length != 0 && (!Plain || name == "Value");
        SelfModulate = Colors.White;
        foreach (var child in GetChildren())
            if (child is Label label) label.SelfModulate = tint;
        var text = GetNode<Label>("Value");
        if (text.Text == value) return;
        text.Text = value;
        text.RemoveThemeFontSizeOverride("font_size");
        int size = text.GetThemeFontSize("font_size");
        float width = text.GetThemeFont("font").GetStringSize(value, fontSize: size).X, room = GetNode<Control>("More").Position.X - GetNode<Control>("Less").GetRect().End.X;
        if (width > room) text.AddThemeFontSizeOverride("font_size", Mathf.FloorToInt(size * room / width));
    }
}
