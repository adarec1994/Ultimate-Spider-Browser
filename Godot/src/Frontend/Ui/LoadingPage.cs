using Godot;

namespace SpiderBrowser.Frontend.Ui;

public partial class LoadingPage : Page
{
    private float _width;

    public override void _Ready() => _width = GetNode<Control>("LoadingBarGauge").Size.X;

    public override void Open()
    {
        var slide = Player("Slide")!;
        slide.Stop();
        slide.PlayBackwards("slide");
        slide.Advance(0);
    }

    public void Leave() => Restart(Player("Slide"), "slide");
    public override float Length => (float)Player("Slide")!.GetAnimation("slide").Length;

    public void Show(string text, float progress)
    {
        Say(GetNode<Label>("Text"), text);
        var gauge = GetNode<Control>("LoadingBarGauge");
        gauge.Size = new Vector2(_width * Mathf.Clamp(progress, 0f, 1f), gauge.Size.Y);
    }
}
