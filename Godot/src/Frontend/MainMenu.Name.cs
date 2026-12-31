using Godot;
using SpiderBrowser.Frontend.Ui;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 ";
    private readonly NamePage _namePage = new() { Name = "NamePage", Visible = false, MouseFilter = MouseFilterEnum.Ignore };
    private string _letters = "";
    private int _letter;
    private bool _touched, _nameOnline;

    private string UsualName => _panel.Local("DEFAULT_PLAYER", "SPIDEY");

    private void NameNew()
    {
        _nameOnline = Online;
        (_letters, _letter, _touched) = (UsualName.PadRight(NamePage.Letters)[..NamePage.Letters], 0, false);
        Enter(Screen.Name);
        Sound("FE_PLYR_DROP");
    }

    private void FillName() => _namePage.Show(_panel, _letters, _letter, _panel.Text(299), _panel.Text(150));

    private static readonly string Blank = new(' ', NamePage.Letters);

    private void Put(char letter) => (_letters, _touched) = (_letters[.._letter] + letter + _letters[(_letter + 1)..], true);

    private void TurnLetter(int by)
    {
        int now = Math.Max(0, Alphabet.IndexOf(_letters[_letter]));
        Put(Alphabet[Mathf.PosMod(now + by, Alphabet.Length)]);
        Sound("FE_PF_UDSCROLL");
    }

    private void NextLetter(int by)
    {
        (_letter, _touched) = (Mathf.PosMod(_letter + by, NamePage.Letters), true);
        Sound("FE_PF_LRSCROLL");
    }

    private void DropLetter()
    {
        Put(' ');
        _letter = Math.Max(0, _letter - 1);
        Sound("FE_PF_BACKSPACE");
    }

    private void Unwrite()
    {
        if (!_touched) _letter = Math.Max(0, _letters.TrimEnd().Length - 1);
        else if (_letters[_letter] == ' ' && _letter > 0) --_letter;
        Put(' ');
        Sound("FE_PF_BACKSPACE");
    }

    private void DropLetters()
    {
        (_letters, _letter, _touched) = (Blank, 0, true);
        Sound("FE_PF_CLEAR");
    }

    private void TypeLetter(char letter)
    {
        letter = char.ToUpperInvariant(letter);
        if (!Alphabet.Contains(letter)) return;
        if (!_touched) _letters = Blank;
        Put(letter);
        _letter = Math.Min(_letter + 1, NamePage.Letters - 1);
        Sound("FE_PF_LRSCROLL");
    }

    private void TakeName()
    {
        Sound("FE_PF_ACCEPT");
        string name = _letters.Trim();
        Begin(null, name.Length > 0 ? name : UsualName);
    }

    private void LeaveName()
    {
        Sound("FE_PF_BACK");
        if (_nameOnline) OpenOnline();
        else Enter(Screen.Menu, At(Entry.NewGame));
    }

    private bool WriteName(InputEvent e)
    {
        if (_screen != Screen.Name) return false;
        switch (e)
        {
            case InputEventKey { Pressed: true } key:
                switch (key.Keycode)
                {
                    case Key.Enter or Key.KpEnter when !key.Echo: TakeName(); break;
                    case Key.Escape when !key.Echo: LeaveName(); break;
                    case Key.Up: TurnLetter(-1); break;
                    case Key.Down: TurnLetter(1); break;
                    case Key.Left: NextLetter(-1); break;
                    case Key.Right: NextLetter(1); break;
                    case Key.Backspace: Unwrite(); break;
                    case Key.Delete when !key.Echo: DropLetters(); break;
                    default:
                        if (!key.CtrlPressed && key.Unicode is >= 32 and < 127) TypeLetter((char)key.Unicode);
                        break;
                }
                break;
            case InputEventJoypadButton { Pressed: true } button:
                switch (button.ButtonIndex)
                {
                    case JoyButton.A or JoyButton.Start: TakeName(); break;
                    case JoyButton.B: DropLetter(); break;
                    case JoyButton.X: DropLetters(); break;
                    case JoyButton.Y or JoyButton.Back: LeaveName(); break;
                    default: Steer(e); break;
                }
                break;
            case InputEventMouseButton { Pressed: true } mouse:
                switch (mouse.ButtonIndex)
                {
                    case MouseButton.Right: LeaveName(); break;
                    case MouseButton.WheelUp or MouseButton.WheelDown when Notches(mouse) is not 0 and var by: TurnLetter(Math.Sign(by)); break;
                    case MouseButton.Left:
                        int hit = _namePage.Hit(mouse.Position);
                        if (hit == NamePage.Accept) TakeName();
                        else if (hit >= 0 && hit != _letter) NextLetter(hit - _letter);
                        break;
                }
                break;
            case InputEventJoypadMotion when Pads.Stale: break;
            case InputEventAction or InputEventJoypadMotion: Steer(e); break;
        }
        if (_screen == Screen.Name) Refresh();
        return true;
    }

    private void Steer(InputEvent e)
    {
        if (e.IsActionPressed("ui_up")) TurnLetter(-1);
        else if (e.IsActionPressed("ui_down")) TurnLetter(1);
        else if (e.IsActionPressed("ui_left") || Shoulder(e) < 0) NextLetter(-1);
        else if (e.IsActionPressed("ui_right") || Shoulder(e) > 0) NextLetter(1);
    }
}
