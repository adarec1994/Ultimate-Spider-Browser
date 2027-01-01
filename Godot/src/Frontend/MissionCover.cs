using Godot;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Frontend;

internal sealed partial class MissionCover : CanvasLayer
{
    private const float Stays = 3.2f, Fades = 0.35f;
    private const string Art = "title_cover", Sketches = "res://places/sketch_covers.res";
    private readonly HudPanel _panel;
    private readonly Control _sheet = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private float _time;
    public bool Over { get; private set; }
    public string Title { get; }

    private MissionCover(HudPanel panel, string title) => (_panel, Title) = (panel, title);

    internal static MissionCover? Show(Node place, GameAssets assets, string title)
    {
        if (DisplayServer.GetName() == "headless" || HudPanel.Load(assets, "title_" + title) is not { } panel) return null;
        if (GameOptions.Sketches && Sketch(title) is { } sketch) panel.Refit(Art, sketch);
        var cover = new MissionCover(panel, title) { Name = "Cover", Layer = 50, ProcessMode = ProcessModeEnum.Always };
        place.AddChild(cover);
        cover.GetTree().Paused = true;
        return cover;
    }

    private static Texture2D? Sketch(string title)
    {
        if (title.Length < 3 || GD.Load<Resource>(Sketches) is not { } book) return null;
        return book.GetMeta("covers").AsGodotDictionary().TryGetValue(title[..3].ToUpperInvariant(), out var found) ? found.AsGodotObject() as Texture2D : null;
    }

    public override void _Ready()
    {
        AddChild(_sheet);
        _sheet.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _sheet.Draw += Paint;
    }

    private void Paint()
    {
        var size = _sheet.Size;
        var page = new Vector2(640f, 480f);
        float fits = MathF.Min(size.X / page.X, size.Y / page.Y), fills = MathF.Max(size.X / page.X, size.Y / page.Y);
        Transform2D Laid(float scale) => new Transform2D(0f, new Vector2(scale, scale), 0f, 0.5f * (size - page * scale));
        _sheet.DrawRect(new Rect2(Vector2.Zero, size), Colors.Black);
        _panel.Draw(_sheet, Laid(fills), 0, 0f, shown: name => !name.Equals(Art, StringComparison.OrdinalIgnoreCase));
        _panel.Draw(_sheet, Laid(fits), 0, 0f, shown: name => name.Equals(Art, StringComparison.OrdinalIgnoreCase));
        _sheet.DrawSetTransformMatrix(Transform2D.Identity);
        float dark = 1f - Math.Clamp(MathF.Min(_time, Stays - _time) / Fades, 0f, 1f);
        if (dark > 0f) _sheet.DrawRect(new Rect2(Vector2.Zero, size), new Color(0f, 0f, 0f, dark));
    }

    public override void _Process(double delta)
    {
        if (Over) return;
        _time += MathF.Min((float)delta, 0.05f);
        _sheet.QueueRedraw();
        if (_time >= Stays) End();
    }

    public override void _Input(InputEvent input)
    {
        if (ChatBox.Writes || Over) return;
        GetViewport().SetInputAsHandled();
        if (_time > Fades && _time < Stays - Fades && StoryFilm.Ends(input)) _time = Stays - Fades;
    }

    internal void End()
    {
        if (Over) return;
        Over = true;
        if (IsInsideTree()) GetTree().Paused = false;
        QueueFree();
    }

    public override void _ExitTree()
    {
        if (!Over) GetTree().Paused = false;
        Over = true;
    }
}
