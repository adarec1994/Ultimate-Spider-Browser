using Godot;

namespace SpiderBrowser.Frontend.Ui;

public partial class OptionsPage : Page
{
    internal OptionsList List => GetNode<OptionsList>("List");
    public override int Hit(Vector2 point) => List.Hit(point);

    public void Show(string header, string hint)
    {
        Say(GetNode<Label>("Header"), header);
        Say(GetNode<Label>("Hint"), hint);
    }
}
