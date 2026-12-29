using Godot;
using SpiderBrowser.Frontend.Ui;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.Linq;

namespace SpiderBrowser.Frontend;

internal sealed partial class ChatBox : CanvasLayer
{
    private const float PanelWidth = 300f, PanelHeight = 172f, TabWidth = 78f, TabHeight = 22f, Edge = 12f, LineHeight = 24f, Margin = 8f, OverHints = 158f, Crowded = 150f;
    private const float FadeTime = 0.12f, Lingers = 0.4f, ShowsNew = 9f, NewFades = 1.5f, LeastMove = 4f;
    private const int LetterSize = 13, MostNew = 5;
    private const string File = "user://online.cfg";
    private static readonly Color Words = Color.Color8(0xE0, 0xE0, 0xE0), Names = Color.Color8(0x7C, 0xC4, 0xF0), OwnName = CombatHud.LinkColor, Faint = Color.Color8(0x8C, 0x8C, 0x8C);

    private readonly Control _whole = new() { Name = "Whole", MouseFilter = Control.MouseFilterEnum.Ignore }, _panel = new(), _tab = new();
    private readonly RichTextLabel _all = new(), _new = new();
    private readonly LineEdit _line = new() { Name = "Line" };
    private readonly Label _tabText = new();
    private ChatLog? _log;
    private int _shown = -1, _firstNew, _seen;
    private float _open, _since = float.PositiveInfinity, _away;
    private bool _writes, _hovers, _moves, _wrote, _playing;
    private int _spells;
    private Vector2 _pressed, _mouse;
    private Vector2? _held, _spot;

    internal static bool Writes { get; private set; }
    internal bool Crowd { get; set; }
    internal Func<string, bool>? Send { get; set; }
    internal Func<bool, bool>? MayBegin { get; set; }

    public string Written => _log == null ? "" : string.Join('\n', _log.Lines.Select(l => $"{l.Writer}: {l.Text}"));
    public bool Open => _open > 0f;

    public override void _Ready()
    {
        (Name, Layer, ProcessMode, Visible) = ("Chat", 90, ProcessModeEnum.Always, false);
        Font letters = new FontVariation
        {
            BaseFont = GameArt.Font("I_UPUPANDAWAY"),
            Fallbacks = [new SystemFont { FontNames = ["Malgun Gothic", "Segoe UI", "Sans-Serif"], AllowSystemFallback = true }]
        };
        AddChild(_whole);
        _whole.Size = _panel.Size = new Vector2(PanelWidth, PanelHeight);
        _whole.AddChild(_new);
        _whole.AddChild(_tab);
        _whole.AddChild(_panel);
        _tab.Size = new Vector2(TabWidth, TabHeight);
        _panel.AddChild(Frame(_panel.Size, 0.86f));
        _tab.AddChild(Frame(_tab.Size, 0.7f));

        (_tabText.Size, _tabText.HorizontalAlignment, _tabText.VerticalAlignment, _tabText.MouseFilter) =
            (_tab.Size, HorizontalAlignment.Center, VerticalAlignment.Center, Control.MouseFilterEnum.Ignore);
        _tabText.AddThemeFontOverride("font", letters);
        _tabText.AddThemeFontSizeOverride("font_size", LetterSize);
        _tab.AddChild(_tabText);

        foreach (var text in (RichTextLabel[])[_all, _new])
        {
            text.AddThemeFontOverride("normal_font", letters);
            text.AddThemeFontSizeOverride("normal_font_size", LetterSize);
            (text.BbcodeEnabled, text.AutowrapMode, text.MouseFilter, text.FocusMode) = (false, TextServer.AutowrapMode.WordSmart, Control.MouseFilterEnum.Ignore, Control.FocusModeEnum.None);
        }
        float under = PanelHeight - LineHeight - 8f;
        (_all.Position, _all.Size, _all.ScrollFollowing) = (new Vector2(Edge, 8f), new Vector2(PanelWidth - Edge * 2f, under - 12f), true);
        var bar = _all.GetVScrollBar();
        bar.CustomMinimumSize = new Vector2(4f, 0f);
        foreach (string part in (string[])["scroll", "scroll_focus"]) bar.AddThemeStyleboxOverride(part, new StyleBoxEmpty());
        foreach (string part in (string[])["grabber", "grabber_highlight", "grabber_pressed"])
            bar.AddThemeStyleboxOverride(part, new StyleBoxFlat { BgColor = Faint, ContentMarginLeft = 2f, ContentMarginRight = 2f });
        _panel.AddChild(_all);

        (_new.ScrollActive, _new.FitContent, _new.Size) = (false, true, new Vector2(PanelWidth - Edge * 2f, 0f));
        _new.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.9f));
        _new.AddThemeConstantOverride("shadow_offset_x", 1);
        _new.AddThemeConstantOverride("shadow_offset_y", 1);

        (_line.Position, _line.Size) = (new Vector2(Edge - 4f, under), new Vector2(PanelWidth - Edge * 2f + 8f, LineHeight));
        (_line.MaxLength, _line.ContextMenuEnabled, _line.CaretBlink, _line.FocusMode) = (ChatLog.LongestLine, false, true, Control.FocusModeEnum.Click);
        _line.AddThemeFontOverride("font", letters);
        _line.AddThemeFontSizeOverride("font_size", LetterSize);
        foreach (string part in (string[])["font_color", "caret_color"]) _line.AddThemeColorOverride(part, Words);
        _line.AddThemeColorOverride("font_placeholder_color", Faint);
        _line.AddThemeColorOverride("selection_color", new Color(OwnName, 0.35f));
        _line.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(1f, 1f, 1f, 0.1f), ContentMarginLeft = 6f, ContentMarginRight = 6f });
        _line.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        _line.FocusEntered += Begin;
        _line.FocusExited += () => End(false);
        _panel.AddChild(_line);

        using var file = new ConfigFile();
        if (file.Load(File) == Error.Ok && file.HasSectionKey("online", "chat")) _spot = file.GetValue("online", "chat").AsVector2();
    }

    private static Control Frame(Vector2 size, float dark)
    {
        StyleBoxFlat Ring(Color line, int wide, Color inside) => new() { BgColor = inside, BorderColor = line, BorderWidthLeft = wide, BorderWidthTop = wide, BorderWidthRight = wide, BorderWidthBottom = wide };
        var outer = new Panel { Size = size, MouseFilter = Control.MouseFilterEnum.Ignore };
        outer.AddThemeStyleboxOverride("panel", Ring(Color.Color8(0xC8, 0xC8, 0xC8), 3, new Color(0f, 0f, 0f, dark)));
        var inner = new Panel { Position = Vector2.One * 3f, Size = size - Vector2.One * 6f, MouseFilter = Control.MouseFilterEnum.Ignore };
        inner.AddThemeStyleboxOverride("panel", Ring(Colors.Black, 1, Colors.Transparent));
        outer.AddChild(inner);
        return outer;
    }

    internal void Update(ChatLog? log, bool alone, bool playing, bool shown, float delta)
    {
        if (log != _log || log != null && log.Count < _shown)
        {
            (_log, _shown, _firstNew, _seen, _since) = (log, -1, 0, 0, float.PositiveInfinity);
            _line.Text = "";
        }
        _playing = playing;
        bool fits = log != null && shown;
        if (Visible != fits)
        {
            Visible = fits;
            if (!fits) Close();
        }
        if (GetParent() is { } parent && GetIndex() != parent.GetChildCount() - 1) parent.MoveChild(this, -1);
        if (!fits) return;
        _line.PlaceholderText = _writes ? "" : alone ? "NOBODY ELSE IS HERE YET" : playing && Binds.Free(Key.Enter) ? $"PRESS ENTER OR {Binds.Name(Act.Chat)} TO CHAT" : $"PRESS {Binds.Name(Act.Chat)} TO CHAT";
        if (_spells > 0 && CheatWord.Stale) Resume();
        Fill(delta);
        Place();
        Hover(delta);
    }

    private void Place()
    {
        var size = GetViewport().GetVisibleRect().Size;
        float zoom = Math.Max(0.001f, Math.Min(size.X / 640f, size.Y / 480f));
        var room = (size - _panel.Size * zoom).Max(Vector2.Zero);
        var corner = _spot is { } spot ? room * spot.Clamp(Vector2.Zero, Vector2.One) : new Vector2(Margin * zoom, Math.Max(0f, room.Y - (_playing ? Crowd ? Crowded : OverHints : Margin) * zoom));
        if (_held is { } held)
        {
            if (!_moves && _mouse.DistanceTo(_pressed) >= LeastMove)
            {
                _moves = true;
                if (!_wrote) End(false);
            }
            if (_moves) corner = (_mouse - held).Clamp(Vector2.Zero, room);
            if (!Input.IsMouseButtonPressed(MouseButton.Left)) Drop(corner, room);
        }
        (_whole.Position, _whole.Scale) = (corner, Vector2.One * zoom);
        var middle = corner + _panel.Size * zoom / 2f;
        bool right = middle.X > size.X / 2f, upper = middle.Y < size.Y / 2f;
        _tab.Position = new Vector2(right ? PanelWidth - TabWidth : 0f, upper ? 0f : PanelHeight - TabHeight);
        _new.Position = new Vector2(right ? Edge * 2f : 2f, upper ? TabHeight + 4f : PanelHeight - TabHeight - 4f - _new.GetContentHeight());
        _new.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    }

    private void Drop(Vector2 corner, Vector2 room)
    {
        if (_moves) Keep(new Vector2(room.X > 0f ? corner.X / room.X : 0f, room.Y > 0f ? corner.Y / room.Y : 0f));
        (_held, _moves) = (null, false);
    }

    private void Keep(Vector2? spot)
    {
        _spot = spot;
        using var file = new ConfigFile();
        file.Load(File);
        if (spot is { } place) file.SetValue("online", "chat", place);
        else if (file.HasSectionKey("online", "chat")) file.EraseSectionKey("online", "chat");
        file.Save(File);
    }

    private bool Within(Control part, Vector2 place) => part.GetGlobalRect().HasPoint(place);
    private bool Under(Vector2 place) => Pointing && Within(_open > 0f ? _panel : _tab, place);
    private static bool Pointing => Input.MouseMode != Input.MouseModeEnum.Captured;

    private void Hover(float delta)
    {
        bool busy = !_hovers && (Input.IsMouseButtonPressed(MouseButton.Left) || Input.IsMouseButtonPressed(MouseButton.Right));
        _hovers = _held != null || !busy && Under(_mouse);
        _away = _hovers || _writes ? 0f : _away + delta;
        _open = Mathf.MoveToward(_open, _away < Lingers && (_open > 0f || _hovers || _writes) ? 1f : 0f, delta / FadeTime);
        _panel.Visible = _open > 0f;
        _panel.Modulate = new Color(1f, 1f, 1f, _open);
        _tab.Modulate = new Color(1f, 1f, 1f, 1f - _open);
    }

    private void Fill(float delta)
    {
        _since += delta;
        if (_open > 0f) (_seen, _firstNew) = (_log!.Count, _log.Count);
        if (_shown != _log!.Count)
        {
            if (_since > ShowsNew + NewFades) _firstNew = Math.Max(_firstNew, Math.Max(_shown, 0));
            (_shown, _since) = (_log.Count, _log.Count == 0 ? float.PositiveInfinity : 0f);
            Write(_all, _log.Lines.Count);
            Write(_new, Math.Min(MostNew, _shown - _firstNew));
        }
        float left = Math.Clamp((ShowsNew + NewFades - _since) / NewFades, 0f, 1f);
        _new.Visible = left > 0f && _open < 1f && _firstNew < _shown;
        _new.Modulate = new Color(1f, 1f, 1f, left * (1f - _open));
        int unread = _log.Lines.TakeLast(_shown - _seen).Count(l => !l.Own);
        _tabText.Text = unread == 0 ? "CHAT" : $"CHAT ({unread})";
        _tabText.AddThemeColorOverride("font_color", unread == 0 ? Words : OwnName);
    }

    private void Write(RichTextLabel to, int lines)
    {
        to.Clear();
        bool first = true;
        foreach (var line in _log!.Lines.TakeLast(lines))
        {
            if (!first) to.Newline();
            first = false;
            to.PushColor(line.Own ? OwnName : Names);
            to.AddText(line.Writer + ": ");
            to.Pop();
            to.PushColor(Words);
            to.AddText(line.Text);
            to.Pop();
        }
    }

    public override void _Input(InputEvent happening)
    {
        if (happening is InputEventMouse mouse) _mouse = mouse.Position;
        if (Visible && Takes(happening)) GetViewport().SetInputAsHandled();
    }

    private bool Takes(InputEvent happening)
    {
        if (happening is InputEventKey key)
        {
            bool enter = key.Keycode is Key.Enter or Key.KpEnter;
            if (_writes)
            {
                if (!key.Pressed) return false;
                if (enter && _line.HasImeText()) return false;
                if (enter && !key.Echo) End(true);
                else if (key.Keycode == Key.Escape) End(false);
                else if (key.Keycode is Key.Pageup or Key.Pagedown) _all.GetVScrollBar().Value += _all.Size.Y * (key.Keycode == Key.Pageup ? -0.7f : 0.7f);
                else if (key.Keycode is not (Key.Tab or Key.Up or Key.Down) && !enter) return false;
                return true;
            }
            if (!key.Pressed || key.Echo) return false;
            bool spelled = CheatWord.Hear(key), asks = Binds.Keys(key) is InputEventKey { PhysicalKeycode: Key.T };
            if (spelled && CheatWord.Done)
            {
                _spells = 0;
                return asks;
            }
            if (_spells > 0) return !spelled && Resume() && (asks || enter);
            if (key.AltPressed || key.CtrlPressed || !(enter && Binds.Free(key.Keycode)) && !asks) return false;
            if (asks && spelled && CheatWord.Far > 1)
            {
                _spells = CheatWord.Far;
                return true;
            }
            if (MayBegin?.Invoke(enter) != true) return false;
            _panel.Visible = true;
            _line.GrabFocus();
            return true;
        }
        if (happening is InputEventMouseMotion) return _held != null || _hovers && Pointing;
        if (happening is not InputEventMouseButton button) return false;
        if (_held != null) return button.ButtonIndex == MouseButton.Left && !button.Pressed ? false : true;
        if (!Under(_mouse))
        {
            if (!button.Pressed || !_writes) return false;
            if (button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown) return Scroll(button);
            End(false);
            return true;
        }
        if (!button.Pressed) return false;
        if (button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown) return Scroll(button);
        if (button.ButtonIndex != MouseButton.Left) return true;
        bool onLine = _open > 0f && Within(_line, _mouse);
        if (button.DoubleClick && !onLine) Keep(null);
        else (_pressed, _held, _moves, _wrote) = (_mouse, _mouse - _whole.Position, false, _writes);
        if (onLine && !_writes && MayBegin?.Invoke(false) == true) _line.GrabFocus();
        return true;
    }

    private bool Resume()
    {
        string rest = CheatWord.Since(_spells);
        _spells = 0;
        if (_writes || MayBegin?.Invoke(false) != true) return false;
        _panel.Visible = true;
        _line.GrabFocus();
        _line.Text += rest;
        _line.CaretColumn = _line.Text.Length;
        return true;
    }

    private bool Scroll(InputEventMouseButton wheel)
    {
        _all.GetVScrollBar().Value += wheel.ButtonIndex == MouseButton.WheelUp ? -28 : 28;
        return true;
    }

    private void Begin()
    {
        if (_writes) return;
        _writes = Writes = true;
    }

    private void End(bool send)
    {
        if (!_writes) return;
        if (send && ChatLog.Clean(_line.Text).Length > 0)
        {
            if (Send?.Invoke(_line.Text) != true) return;
            _line.Text = "";
            (_away, _hovers) = (Lingers, false);
        }
        _writes = Writes = false;
        if (_line.HasFocus()) _line.ReleaseFocus();
    }

    private void Close()
    {
        End(false);
        (_held, _moves, _open, _hovers, _spells) = (null, false, 0f, false, 0);
    }

    public override void _ExitTree() => Close();
}
