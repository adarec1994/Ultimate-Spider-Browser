using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend.Ui;

public partial class Page : Control
{
    private readonly Dictionary<Label, int> _sizes = [];

    protected AnimationPlayer? Player(string name) => GetNodeOrNull<AnimationPlayer>(name);

    protected static void Restart(AnimationPlayer? player, string clip)
    {
        if (player == null || !player.HasAnimation(clip)) return;
        player.Stop();
        player.Play(clip);
        player.Advance(0);
    }

    internal const float Usual = 640f;

    protected static void Stretch(Control? part, float wide)
    {
        if (part == null) return;
        (part.Scale, part.Position) = (new Vector2(wide / Usual, 1f), new Vector2((Usual - wide) / 2f, 0f));
    }

    internal virtual void Widen(float wide)
    {
        foreach (string name in new[] { "Back", "Front", "Bar" }) Stretch(GetNodeOrNull<Control>(name), wide);
    }

    public virtual void Open() => Restart(Player("Open"), "open");

    public virtual float Length => (float)(Player("Open")?.GetAnimation("open").Length ?? 0);

    public virtual IEnumerable<Control> Targets => [];

    public virtual int Hit(Vector2 point)
    {
        int index = 0;
        foreach (var target in Targets)
        {
            if (target.IsVisibleInTree() && target.GetGlobalRect().HasPoint(point)) return index;
            ++index;
        }
        return -1;
    }

    internal static Label[] Lines(Node parent) => [.. parent.GetChildren().OfType<Label>()];

    internal static void Say(Label label, string text)
    {
        text = SpiderBrowser.Player.Binds.Told(text).Replace("\\n", "\n");
        if (label.Text != text) label.Text = text;
    }

    protected void Say(Label label, string text, Color color, float size = 1f)
    {
        Say(label, text);
        label.SelfModulate = color;
        if (!_sizes.TryGetValue(label, out int own)) _sizes[label] = own = label.GetThemeFontSize("font_size");
        int wanted = Mathf.RoundToInt(own * size);
        if (label.GetThemeFontSize("font_size") != wanted) label.AddThemeFontSizeOverride("font_size", wanted);
    }
}
