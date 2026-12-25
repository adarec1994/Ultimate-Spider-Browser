using Godot;

namespace SpiderBrowser.Frontend.Ui;

public partial class Backdrop : Page
{
    public bool Titled
    {
        set
        {
            GetNode<Control>("TitleBands").Visible = value;
            GetNode<Control>("MenuBands").Visible = !value;
        }
    }

    public override void Open() { }
}
