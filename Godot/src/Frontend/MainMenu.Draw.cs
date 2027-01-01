using Godot;
using SpiderBrowser.Frontend.Ui;
using System;
using System.Linq;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    internal static readonly Color Highlight = new("ffc8c8");
    private static readonly Vector2 PageSize = new(640, 480);
    private float Zoom => Math.Max(0.001f, Math.Min(Size.X / PageSize.X, Size.Y / PageSize.Y));
    private Vector2 Origin => (Size - PageSize * Zoom) / 2;

    private float Wide => MathF.Max(PageSize.X, Size.X / Zoom);

    private Control _stage = null!, _overlay = null!;
    private ColorRect _shade = null!, _firstBar = null!, _secondBar = null!;
    private TextureRect _frozen = null!;
    private Backdrop _backdrop = null!;
    private Page _reveal = null!, _title = null!, _legal = null!, _filmPage = null!, _failure = null!, _credits = null!;
    private FrontPage _front = null!;
    private SlotPage _load = null!;
    private LoadingPage _loading = null!;
    private OptionsPage _optionsPage = null!;
    private PauseMenu _pause = null!;
    private PausePage _desk = null!;
    private readonly Portrait _portrait = new();
    private Question _question = null!;
    private FpsCounter _counter = null!;
    private Page[] _pages = [];
    private bool _turned, _drewTokenHud;

    private void FindPages()
    {
        (_shade, _frozen, _stage) = (GetNode<ColorRect>("Shade"), GetNode<TextureRect>("Frozen"), GetNode<Control>("Stage"));
        (_firstBar, _secondBar) = (GetNode<ColorRect>("FirstBar"), GetNode<ColorRect>("SecondBar"));
        _counter = GetNode<FpsCounter>("FpsCounter");
        T On<T>(string name) where T : Node => _stage.GetNode<T>(name);
        _backdrop = On<Backdrop>("Backdrop");
        (_reveal, _title, _legal) = (On<Page>("Reveal"), On<Page>("Title"), On<Page>("Legal"));
        (_filmPage, _failure, _credits) = (On<Page>("Film"), On<Page>("Failure"), On<Page>("Credits"));
        (_front, _load, _loading) = (On<FrontPage>("FrontPage"), On<SlotPage>("LoadPage"), On<LoadingPage>("Loading"));
        (_optionsPage, _pause, _desk) = (On<OptionsPage>("Options"), On<PauseMenu>("PauseMenu"), On<PausePage>("PausePage"));
        (_question, _overlay) = (On<Question>("Question"), On<Control>("Overlay"));
        _stage.AddChild(_namePage);
        _stage.MoveChild(_namePage, _load.GetIndex() + 1);
        _pages = [_reveal, _title, _legal, _filmPage, _failure, _credits, _front, _load, _namePage, _loading, _optionsPage, _pause, _desk];
        _overlay.Draw += DrawMessage;
        AddChild(_portrait);
        Resized += Fit;
        Fit();
    }

    private void Fit()
    {
        var (origin, page) = (Origin, PageSize * Zoom);
        (_stage.Position, _stage.Scale) = (origin, Vector2.One * Zoom);
        _backdrop.Widen(Wide);
        foreach (var each in _pages) each.Widen(Wide);
        (_firstBar.Position, _firstBar.Size) = (Vector2.Zero, new Vector2(Size.X, origin.Y));
        (_secondBar.Position, _secondBar.Size) = (new Vector2(0, origin.Y + page.Y), _firstBar.Size);
        QueueRedraw();
    }

    private void Dress()
    {
        if (Theme?.DefaultFont is GameFont body) body.Refresh();
        if (Theme?.GetFont("font", "Title") is GameFont title) title.Refresh();
        foreach (var picture in _stage.FindChildren("*", nameof(TextureRect), true, false).OfType<PanelImage>()) picture.Refresh();
    }

    private bool ByHand => _screen is Screen.City or Screen.Characters or Screen.Collection or Screen.Unlockables or Screen.Gallery or Screen.Art;

    private Page? Current => _screen switch
    {
        Screen.Error => _failure, Screen.Legal => _legal, Screen.Film => _filmPage, Screen.Reveal => _reveal, Screen.Title => _title,
        Screen.Loading => _loading, Screen.Credits => _credits, Screen.Pause => _pause,
        Screen.Goals or Screen.Save or Screen.Messages or Screen.Message => _desk,
        Screen.Load or Screen.Options when _inPause => _desk,
        Screen.Load => _load, Screen.Name => _namePage, Screen.Options => _optionsPage,
        _ when ByHand => null, _ => _front
    };

    private void Refresh()
    {
        var page = Current;
        _stage.Visible = !ByHand;
        _shade.Visible = _firstBar.Visible = _secondBar.Visible = !ByHand;
        _shade.Color = new Color(Colors.Black, _screen == Screen.Pause ? 0.45f : 1f);
        _frozen.Visible = _screen == Screen.Pause && _pausedFrame != null;
        _frozen.Texture = _pausedFrame;
        foreach (var other in _pages) other.Visible = other == page;
        _backdrop.Visible = _screen is Screen.Title || page == _loading || page == _front || page == _load || page == _namePage || page == _optionsPage;
        _backdrop.Titled = _screen is Screen.Title or Screen.Loading;
        _overlay.Visible = _screen == Screen.Message;
        if (_overlay.Visible) _overlay.QueueRedraw();
        QueueRedraw();
        if (_turned) page?.Open();
        _turned = false;

        if (_panel != null || page == _failure) Fill(page);
        bool boxed = page != null && _ask != Ask.None && Boxed;
        if (boxed && _asked) _question.Open();
        _asked = false;
        _question.Visible = boxed;
        if (boxed) _question.Show(QuestionText, _panel!.Text(Telling ? 54 : 148), _panel.Text(149), _askSecond, Telling);
    }

    private string QuestionText => _ask switch { Ask.Overwrite => _panel.Text(468), Ask.LoadOver => _panel.Text(47), Ask.NewGame => _panel.Text(46), _ => _told };

    private void Fill(Page? page)
    {
        if (page == _failure) Page.Say(_failure.GetNode<Label>("Text"), "Could not open mounted data\n" + _error);
        else if (page == _legal) Page.Say(_legal.GetNode<Label>("Text"), string.Join(' ', _panel.Legal.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
        else if (page == _filmPage) _filmPage.GetNode<TextureRect>("Picture").Texture = _film?.Picture;
        else if (page == _loading) _loading.Show(_panel.Text(293), _city?.LoadProgress ?? 0f);
        else if (page == _credits) FillCredits();
        else if (page == _front) FillFront();
        else if (page == _namePage) FillName();
        else if (page == _load) _load.Show(_panel.Text(298), _choices, Array.ConvertAll(_slots, Stamp), _selection, NoSaves);
        else if (page == _optionsPage)
        {
            _optionsPage.Show(OptionHeader, OptionHint);
            Options.Show(_selection, ReadOption);
        }
        else if (page == _pause) FillPause();
        else if (page == _desk) FillDesk();
    }

    private string NoSaves => _panel.Local("LOAD_NO_SAVE", "NO SAVED GAME DATA FOUND.");

    private void FillFront()
    {
        var (header, message) = _screen switch
        {
            Screen.Quit => (_panel.Local("CONFIRMQUIT_TITLE", "QUIT GAME"), _panel.Local("CONFIRMQUIT_MSG", "QUIT THE GAME?")),
            Screen.ConfirmDisplay => ("DISPLAY", $"KEEP THESE DISPLAY SETTINGS?\nREVERTING IN {SecondsLeft} SECONDS"),
            _ => (_panel.Text(295), "")
        };
        _front.Show(header, message, _choices, _selection, _screen == Screen.Menu && !HasCity);
    }

    private void FillCredits()
    {
        var lines = _credits.GetNode<Control>("Lines");
        if (_roll == null) return;
        if (lines.GetChildCount() == 0)
        {
            float y = 0;
            foreach (var (words, size) in _roll.Lines)
            {
                var line = new Label { Text = words, HorizontalAlignment = HorizontalAlignment.Center, Position = new Vector2(0, y), Size = new Vector2(PageSize.X, 20), SelfModulate = Plain };
                if (size != 1f) line.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(24 * size));
                if (words.Length > 0) lines.AddChild(line);
                y += 20;
            }
        }
        lines.Position = new Vector2(0, _roll.Top);
    }

    private void FillPause()
    {
        var guest = _city?.Role is { Guest: true } role ? Models.GuestFigure.Art(role.Figure, "pause") : null;
        var (head, figure) = _portrait.Of(_city?.Role, _city is { } city ? city.Worn(city.Role) : null);
        bool venom = _city?.IsVenom == true && head == null;
        _pause.Star(head, figure);
        if (Tale != null)
        {
            _pause.Show(_panel.Text(253), _choices[..^1], Array.ConvertAll(_rows[..^1], Closed), _selection, ResumeText, venom, true, guest);
            bool asks = _ask != Ask.None && !Boxed;
            _pause.Ask(asks ? _panel.Text(_ask == Ask.LeaveMission ? 267 : 270) : null, _panel.Text(255), _panel.Text(254), _askSecond);
            return;
        }
        string hint = _city?.Tokens != null ? "U / Y  TOKENS     " : "";
        _pause.Show(_panel.Text(253), _choices, new bool[_choices.Length], _selection, SpiderBrowser.Player.Binds.Hint(hint + "ESC  RESUME"), venom, false, guest);
        _pause.Ask(null, "", "", false);
    }

    private void FillDesk()
    {
        switch (_screen)
        {
            case Screen.Options:
                _desk.ShowOptions(OptionHeader, OptionHint + SpiderBrowser.Player.Binds.Hint("     ESC  BACK"));
                Options.Show(_selection, ReadOption);
                break;
            case Screen.Messages: case Screen.Message:
                _desk.ShowMessages(_panel.Text(273), _choices[..^1], _selection, ResumeText);
                break;
            case Screen.Goals when Tale is { } story:
                var goals = story.Goals();
                var lines = goals.Select((goal, i) => new PausePage.Line(_panel.Text(276 + i), $"{goal.Have} / {goal.Need}",
                    goal.Met ? Shut : i == _selection ? Lit : Idle, i == _selection && !goal.Met)).ToArray();
                string left = OnBar ? "" : goals[_selection].Left switch
                {
                    <= 0 => _panel.Text(288 + _selection), 1 => _panel.Text(284 + _selection), var many => _panel.Text(280 + _selection).Replace("%d", $"{many}")
                };
                _desk.ShowGoals(_panel.Text(275), lines, _selection, left, story.StoryWaits ? _panel.Text(292) : null, ResumeText);
                break;
            case Screen.Save: case Screen.Load:
                var slots = _slots.Select((slot, i) => new PausePage.Line(_choices[i], slot == null ? "" : Stamp(slot), i == _selection ? Lit : Idle, i == _selection)).ToArray();
                _desk.ShowSlots(_panel.Text(_screen == Screen.Save ? 260 : 258), slots, _selection, ResumeText, NoSaves);
                break;
        }
    }

    private void DrawMessage()
    {
        if (_screen == Screen.Message && _selection < _messages.Length)
            _city?.Hud?.Paint(_overlay, Transform2D.Identity, _messages[_selection].Title, _messages[_selection].Text);
    }

    private int HitTest(Vector2 point)
    {
        if (_ask != Ask.None && Boxed) return _question.Hit(point);
        if (ByHand)
        {
            point = (point - Origin) / Zoom;
            return _screen == Screen.Characters ? CharacterHit(point) : GalleryHit(point);
        }
        if (_screen == Screen.Message) return _selection;
        if (_screen is Screen.Legal or Screen.Film or Screen.Reveal or Screen.Title or Screen.Error) return -1;
        return Current?.Hit(point) is int.MaxValue ? _choices.Length - 1 : Current?.Hit(point) ?? -1;
    }

    public override void _Draw()
    {
        _drewTokenHud = false;
        if (!ByHand || _panel == null) return;
        if (_screen != Screen.City) DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        DrawSetTransform(Origin, 0, Vector2.One * Zoom);
        switch (_screen)
        {
            case Screen.City:
                if (_city is not { Map: not { Up: true }, Tokens: { ShowingHud: true } tokens }) return;
                _drewTokenHud = true;
                tokens.DrawHud(this, _panel, new Transform2D(new Vector2(Zoom, 0f), new Vector2(0f, Zoom), Origin));
                return;
            case Screen.Characters: DrawCharacters(); break;
            case Screen.Collection: _city?.Tokens?.DrawCollection(this, _panel); break;
            case Screen.Unlockables: DrawUnlockables(); break;
            case Screen.Gallery: DrawGallery(); break;
            case Screen.Art: DrawArt(); break;
        }
        DrawSetTransform(Vector2.Zero);
        DrawRect(new Rect2(_firstBar.Position, _firstBar.Size), Colors.Black);
        DrawRect(new Rect2(_secondBar.Position, _secondBar.Size), Colors.Black);
    }
}
