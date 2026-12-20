using Godot;
using System;
using System.Text.RegularExpressions;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    private float Zoom => Math.Max(0.001f, Math.Min(Size.X / 640, Size.Y / 480));
    private Vector2 Origin => (Size - new Vector2(640, 480) * Zoom) / 2;
    private static readonly Color Highlight = new("ffc8c8");
    private bool PauseOptions => _inPause && _screen == Screen.Options;
    private int FirstRow => _screen switch
    {
        Screen.Pause => 178, Screen.Quit or Screen.ConfirmDisplay => 331, Screen.Load => 380,
        Screen.Options when _inPause => 226, _ => 274
    };
    private int Step => _screen == Screen.Pause ? 24 : PauseOptions ? 32 : 26;
    private int OptionCenter => PauseOptions ? 459 : 481;
    private int OptionWidth => PauseOptions ? 244 : 210;

    private int HitTest(Vector2 point)
    {
        if (_screen == Screen.Costumes) return CostumeHit(point);
        var (left, right) = _screen == Screen.Pause ? (380, 630) : PauseOptions ? (60, 630) : (172, 598);
        if (point.X < left || point.X > right) return -1;
        int row = Mathf.FloorToInt((point.Y - FirstRow + Step / 2) / Step);
        return row >= 0 && row < _choices.Length ? row : -1;
    }

    private bool _drewTokenHud;

    public override void _Draw()
    {
        _drewTokenHud = false;
        if (_screen == Screen.City)
        {
            DrawSetTransform(Origin, 0, Vector2.One * Zoom);
            if (_city?.Tokens is { ShowingHud: true } tokens)
            {
                _drewTokenHud = true;
                tokens.DrawHud(this, _panel);
            }
            return;
        }
        if (_screen == Screen.Pause && _pausedFrame != null)
            DrawTextureRect(_pausedFrame, new Rect2(Vector2.Zero, Size), false);
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(Colors.Black, _screen == Screen.Pause ? 0.45f : 1f));
        DrawSetTransform(Origin, 0, Vector2.One * Zoom);
        switch (_screen)
        {
            case Screen.Error:
                DrawMultilineString(ThemeDB.FallbackFont, new Vector2(50, 190),
                    "Could not open mounted data\n" + _error, HorizontalAlignment.Center, 540, 17);
                break;
            case Screen.Legal:
                DrawLegal();
                break;
            case Screen.Film:
                if (_film?.Picture is { } image)
                {
                    float h = 640f * image.GetHeight() / image.GetWidth();
                    DrawTextureRect(image, new Rect2(0, (480 - h) / 2, 640, h), false);
                }
                break;
            case Screen.Reveal:
                _panel.Main.Clear();
                _panel.Main.Animate(5, _age);
                _panel.Main.Paint(this);
                break;
            case Screen.Title:
                Backdrop(true);
                _panel.Main.Show(5);
                _panel.Main.Animate(15, _age);
                _panel.Main.Paint(this);
                var prompt = _panel.Main.Label(0);
                _panel.Body.Write(this, _panel.Text(294), prompt.Center, prompt.Scale.X,
                    new Color(Highlight, prompt.Alpha), true);
                break;
            case Screen.Loading:
                DrawLoading();
                break;
            case Screen.Costumes:
                DrawCostumes();
                break;
            case Screen.Collection:
                _city?.Tokens?.DrawCollection(this, _panel);
                break;
            case Screen.Pause:
                DrawPause();
                break;
            case Screen.Options when _inPause:
                DrawPauseOptions();
                break;
            case Screen.Credits:
                DrawCredits();
                break;
            default:
                DrawOptions();
                break;
        }
        DrawSetTransform(Vector2.Zero);
        if (Origin.X > 0)
        {
            DrawRect(new Rect2(0, 0, Origin.X, Size.Y), Colors.Black);
            DrawRect(new Rect2(Size.X - Origin.X, 0, Origin.X, Size.Y), Colors.Black);
        }
        if (Origin.Y > 0)
        {
            DrawRect(new Rect2(0, 0, Size.X, Origin.Y), Colors.Black);
            DrawRect(new Rect2(0, Size.Y - Origin.Y, Size.X, Origin.Y), Colors.Black);
        }
    }

    private void Backdrop(bool title)
    {
        _panel.Main.Clear();
        _panel.Main.Animate(0, _backgroundTime, true);
        _panel.Main.Animate(title ? 3 : 4, _backgroundTime, true);
        _panel.Main.Animate(title ? 1 : 2, _backgroundTime, true);
        for (int i = 19; i <= 30; ++i) _panel.Main.Animate(i, _backgroundTime, true);
    }

    private void DrawLoading()
    {
        Backdrop(true);
        var panel = _panel.Main;
        panel.Show(5);
        float time = _loadingExit >= 0 ? _loadingExit : Math.Max(0, panel.Duration(6) - _age);
        panel.Animate(6, time);
        panel.FillFromLeft(7, _city!.LoadProgress);
        panel.Paint(this);
        var label = panel.Label(1);
        _panel.Body.Write(this, _panel.Text(293), label.Center - Vector2.Down * 10,
            label.Scale.X, new Color("b42828"), true);
    }

    private void DrawLegal()
    {
        const float scale = 0.78f;
        string line = "";
        float y = 133;
        foreach (string word in _panel.Legal.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (_panel.Body.Width(line + word) * scale > 480)
            {
                _panel.Body.Write(this, line.Trim(), new Vector2(320, y), scale, Highlight, true);
                line = "";
                y += 20;
            }
            line += word + " ";
        }
        _panel.Body.Write(this, line.Trim(), new Vector2(320, y), scale, Highlight, true);
    }

    private void DrawCredits()
    {
        float y = 480 - _age * 46;
        foreach (string raw in _panel.Credits)
        {
            if (y > 490) break;
            if (y > -32)
            {
                string line = Regex.Replace(raw, @"\\\w\[[^\]]*\]", "").Trim();
                bool heading = raw.Contains(@"\f[1]");
                _panel.Body.Write(this, line, new Vector2(320, y), heading ? 1.05f : 0.88f,
                    heading ? Highlight : Colors.White, true, 574);
            }
            y += 24;
        }
    }

    private void DrawOptions()
    {
        Backdrop(false);
        _panel.Main.Animate(9, _age);
        _panel.Main.Animate(13, _age);
        if (_age >= 0.35f) _panel.Main.Animate(12, Math.Min(_selectionTime, _age - 0.35f),
            offsetY: FirstRow - 274 + 26 * _selection);
        _panel.Main.Paint(this);
        if (_age < 0.28f) return;
        var header = _panel.Main.Label(17);
        var caption = _screen switch
        {
            Screen.Load => _panel.Text(298), Screen.Quit => _panel.Local("CONFIRMQUIT_TITLE", "QUIT GAME"),
            Screen.Options => _panel.Text(259), Screen.ConfirmDisplay => "DISPLAY", _ => _panel.Text(295)
        };
        _panel.Title.Write(this, caption, header.Center + new Vector2(170, -13), 0.88f, Colors.White, true, 308);
        if (_screen == Screen.Quit)
        {
            float y = 258;
            foreach (var line in _panel.Local("CONFIRMQUIT_MSG", "QUIT THE GAME?").Split('\n'))
            {
                _panel.Body.Write(this, line, new Vector2(380, y), 1, Colors.White, true, 388);
                y += 24;
            }
        }
        if (_screen == Screen.ConfirmDisplay)
        {
            _panel.Body.Write(this, "KEEP THESE DISPLAY SETTINGS?", new Vector2(380, 258), 1, Colors.White, true, 380);
            _panel.Body.Write(this, $"REVERTING IN {SecondsLeft} SECONDS", new Vector2(380, 284), 0.88f, Highlight, true);
        }
        if (_screen == Screen.Load)
        {
            _panel.Body.Write(this, "GAME SAVES ARE UNAVAILABLE", new Vector2(380, 276), 1, Colors.White, true, 390);
            _panel.Body.Write(this, "IN THE CITY PREVIEW.", new Vector2(380, 302), 1, Colors.White, true, 390);
        }
        DrawChoices();
        if (_screen == Screen.Options)
            _panel.Body.Write(this, _display.Hint, new Vector2(390, 418), 0.65f, Colors.White, true, 425);
    }

    private void DrawChoices()
    {
        for (int i = 0; i < _choices.Length; ++i)
        {
            Color tint = i == _selection ? Highlight : Colors.White;
            if (i == 0 && _screen == Screen.Menu && !HasCity) tint = Colors.Gray;
            if (i == 4 && _screen == Screen.Options && !_display.Changed) tint = Colors.LightGray;
            var at = new Vector2(PauseOptions ? 118 : 199, FirstRow - 10 + Step * i);
            _panel.Body.Write(this, _choices[i], at, 1, tint);
            if (_screen != Screen.Options || i >= 4) continue;
            string option = i switch
            {
                0 => $"{_musicVolume * 10}%", 1 => $"{_effectsVolume * 10}%",
                2 => _display.ModeLabel, _ => _display.Resolution
            };
            _panel.Body.Write(this, "<", new Vector2(OptionCenter - OptionWidth / 2 + 7, at.Y), 1, tint, true);
            _panel.Body.Write(this, ">", new Vector2(OptionCenter + OptionWidth / 2 - 7, at.Y), 1, tint, true);
            float scale = Math.Min(1f, (OptionWidth - 34) / _panel.Body.Width(option));
            _panel.Body.Write(this, option, new Vector2(OptionCenter, at.Y + 10 * (1 - scale)), scale, tint, true);
        }
    }

    private void DrawPause()
    {
        var pause = _panel.Pause;
        pause.Clear();
        pause.Animate(0, _age);
        pause.Hide(_city?.IsVenom == true ? 43 : 95);
        pause.Move(79, Step * _selection);
        pause.Move(80, Step * _selection);
        pause.Paint(this);
        var heading = pause.Label(54);
        _panel.Title.Write(this, _panel.Text(253), heading.Center - Vector2.Down * 14, 0.83f * heading.Scale.X,
            new Color(Colors.White, heading.Alpha), true, 265);
        for (int i = 0; i < _choices.Length; i++)
        {
            var label = pause.Label(158 + Math.Min(i, 5));
            var color = new Color(i == _selection ? Highlight : Colors.White, label.Alpha);
            var at = label.Center + new Vector2(19, -10 + Math.Max(i - 5, 0) * Step);
            _panel.Body.Write(this, _choices[i], at, 1, color, true, 230);
        }
        var bar = pause.Label(55);
        string hint = _city?.CanSwitchHero == true ? "F2 / X  " + (_city.IsVenom ? "SPIDER-MAN" : "VENOM") + "       " : "";
        if (_city?.Tokens != null) hint += "U / Y  TOKENS       ";
        _panel.Body.Write(this, hint + "ENTER  SELECT       ESC  RESUME", bar.Center - Vector2.Down * 7,
            0.7f, Colors.White, true);
    }

    private void DrawPauseOptions()
    {
        var pause = _panel.Pause;
        pause.Clear();
        pause.Animate(3, _backgroundTime, true);
        pause.Show(155);
        pause.Show(156);
        pause.Show(60);
        pause.Show(61);
        pause.Show(65);
        pause.Show(66);
        pause.Show(67);
        pause.Show(58);
        float highlightOffset = FirstRow - 205 + Step * _selection;
        pause.Show(91, highlightOffset);
        pause.Show(92, highlightOffset);
        pause.Show(44);
        pause.Show(45);
        pause.Paint(this);
        _panel.Title.Write(this, _panel.Text(236), new Vector2(124, 103), 0.92f, Colors.White, true, 210);
        DrawChoices();
        _panel.Body.Write(this, _display.Hint + "     ESC  BACK", new Vector2(320, 423), 0.7f, Colors.White, true, 563);
    }
}
