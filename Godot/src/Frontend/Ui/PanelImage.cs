using Godot;
using SpiderBrowser.Models;

namespace SpiderBrowser.Frontend.Ui;

[Tool, GlobalClass]
public partial class PanelImage : TextureRect
{
    private string _art = "";
    private Rect2 _part = new(0, 0, 1, 1);

    [Export] public string Art { get => _art; set { _art = value; Refresh(); } }
    [Export] public Rect2 Part { get => _part; set { _part = value; Refresh(); } }

    public override void _EnterTree()
    {
        GameModel.Changed += Refresh;
        Refresh();
    }

    public override void _ExitTree() => GameModel.Changed -= Refresh;

    internal void Refresh()
    {
        if (!IsInsideTree()) return;
        if (Engine.IsEditorHint())
        {
            (GetThemeFont("font", "Label") as GameFont)?.Refresh();
            (GetThemeFont("font", "Title") as GameFont)?.Refresh();
        }
        var picture = GameArt.Picture(_art);
        if (picture == null || _part == new Rect2(0, 0, 1, 1))
        {
            Texture = picture;
            return;
        }
        var size = picture.GetSize();
        Texture = new AtlasTexture { Atlas = picture, Region = new Rect2(_part.Position * size, _part.Size * size), FilterClip = true };
    }

    public override void _ValidateProperty(Godot.Collections.Dictionary property)
    {
        if (property["name"].AsStringName() == "texture") property["usage"] = (int)PropertyUsageFlags.None;
    }
}
