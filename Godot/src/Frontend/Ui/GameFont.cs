using Godot;

namespace SpiderBrowser.Frontend.Ui;

[Tool, GlobalClass]
public partial class GameFont : FontVariation
{
    private string _face = "";

    [Export]
    public string Face
    {
        get => _face;
        set
        {
            _face = value;
            Refresh();
        }
    }

    internal void Refresh()
    {
        var letters = GameArt.Font(_face);
        if (BaseFont != letters) BaseFont = letters;
    }

    public override void _ValidateProperty(Godot.Collections.Dictionary property)
    {
        if (property["name"].AsStringName() == "base_font") property["usage"] = (int)PropertyUsageFlags.None;
    }
}
