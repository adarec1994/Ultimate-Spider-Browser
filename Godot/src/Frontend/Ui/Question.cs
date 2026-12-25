using Godot;

namespace SpiderBrowser.Frontend.Ui;

public partial class Question : Page
{
    public override int Hit(Vector2 point)
    {
        bool On(string name) => GetNode<Control>(name).Visible && GetNode<Control>(name).GetGlobalRect().HasPoint(point);
        return On("Done") || On("Yes") ? 0 : On("No") ? 1 : -1;
    }

    public void Show(string text, string yes, string no, bool second, bool done)
    {
        Say(GetNode<Label>("Text"), text, MainMenu.Plain);
        GetNode<Label>("Done").Visible = done;
        GetNode<Label>("Yes").Visible = GetNode<Label>("No").Visible = !done;
        Say(GetNode<Label>("Done"), yes, MainMenu.Lit, 1.2f);
        Say(GetNode<Label>("Yes"), yes, second ? MainMenu.Idle : MainMenu.Lit, second ? 1f : 1.2f);
        Say(GetNode<Label>("No"), no, second ? MainMenu.Lit : MainMenu.Idle, second ? 1.2f : 1f);
    }
}
