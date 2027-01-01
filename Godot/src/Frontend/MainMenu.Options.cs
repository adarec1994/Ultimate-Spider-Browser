using Godot;
using SpiderBrowser.Frontend.Ui;
using System;
using System.Linq;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    private const string TopPage = "Top";
    private string _page = TopPage;

    private OptionsList Options => _inPause ? _desk.Options : _optionsPage.List;
    private string OptionKey => _selection >= 0 && _selection < Options.Rows.Count ? Options.Rows[_selection].Option : "";
    private string OptionHeader => _page == TopPage ? _panel.Text(259) : _page == OnlinePage ? Together : _page.ToUpperInvariant();
    private int OptionAt(string key) => Math.Max(0, Array.FindIndex(Options.Turn(_page), r => r.Option == key));

    private string[] TurnOptions()
    {
        if (_page == OnlinePage) SetOnlineRows();
        return Array.ConvertAll(Options.Turn(_page), r => r.Caption);
    }

    private void OpenOptions()
    {
        _page = TopPage;
        Enter(Screen.Options);
    }

    private void TurnTo(string page, string key = "")
    {
        _page = page;
        _display.Begin();
        _choices = TurnOptions();
        _selection = key.Length == 0 ? 0 : OptionAt(key);
        Refresh();
    }

    private bool LeaveOptionPage()
    {
        if (_page is TopPage or OnlinePage) return false;
        if (_page is KeysPage or PadPage)
        {
            TurnTo(ControlsPage, "page:" + _page);
            return true;
        }
        TurnTo(TopPage, "page:" + _page);
        return true;
    }

    private (string Value, bool Open) ReadOption(string key) => _page == OnlinePage ? ReadOnline(key) : ReadControl(key) ?? key switch
    {
        "music" => ($"{_musicVolume * 10}%", true),
        "effects" => ($"{_effectsVolume * 10}%", true),
        "mode" => (_display.ModeLabel, true),
        "resolution" => (_display.Resolution, true),
        "apply" => ("", _display.Changed),
        "tips" => (Tips.Value, true),
        "ragdolls" => (SpiderBrowser.Physics.Ragdolls.On ? "ON" : "OFF", true),
        "discord" => (OnDiscord ? "ON" : "OFF", DiscordApplication.Length > 0),
        "sketches" => (GameOptions.Sketches ? "SKETCHES" : "FINISHED", true),
        "show_fps" => (_display.ShowFps ? "ON" : "OFF", true),
        _ when GraphicsOptions.Knows(key) => (_graphics.Value(key), _graphics.Open(key)),
        _ => ("", true)
    };

    private string OptionHint => SpiderBrowser.Player.Binds.Hint(OptionWords);

    private string OptionWords => _page == OnlinePage ? OnlineHint : ControlHint ?? OptionKey switch
    {
        "mode" or "resolution" or "apply" => _display.Hint,
        "tips" => Tips.Hint,
        "ragdolls" => "WHOEVER DIES OR IS KNOCKED OVER GOES LIMP",
        "discord" => DiscordHint,
        "sketches" => GameOptions.Sketches ? "THE PENCIL SKETCHES OF THE JUNE 2005 PROTOTYPE" : "THE COVERS OF THE FINISHED GAME",
        "music" or "effects" or "show_fps" => "LEFT / RIGHT TO ADJUST",
        var key when GraphicsOptions.Knows(key) => _graphics.Hint(key, _inPause),
        _ => "ENTER TO SELECT"
    };

    private bool AdjustOption(int by)
    {
        if (_page == OnlinePage) return AdjustOnline(by);
        if (AdjustControl(by)) return true;
        switch (OptionKey)
        {
            case "music": _musicVolume = Math.Clamp(_musicVolume + by, 0, 10); break;
            case "effects": _effectsVolume = Math.Clamp(_effectsVolume + by, 0, 10); break;
            case "mode": _display.CycleMode(by); return true;
            case "resolution": _display.CycleSize(by); return true;
            case "tips": Tips.Cycle(by); return true;
            case "ragdolls": SpiderBrowser.Physics.Ragdolls.Toggle(); return true;
            case "discord": OnDiscord = !OnDiscord; return true;
            case "sketches": GameOptions.TurnSketches(); return true;
            case "show_fps": _counter.Visible = _display.ShowFps = !_display.ShowFps; return true;
            case var key when GraphicsOptions.Knows(key):
                if (!_graphics.Adjust(key, by)) return false;
                RedrawBehind();
                return true;
            default: return false;
        }
        _graphics.SetVolumes(_musicVolume, _effectsVolume);
        ApplyVolume();
        return true;
    }

    private void AcceptOption()
    {
        switch (OptionKey)
        {
            case "back": Back(); break;
            case var _ when AcceptControl(): break;
            case var _ when _page == OnlinePage: AcceptOnline(); break;
            case "apply":
                if (!_display.Changed) return;
                _display.Preview();
                _confirmUntil = Time.GetTicksMsec() + 15000;
                Enter(Screen.ConfirmDisplay);
                break;
            case "renderer" when _graphics.CanRestart && !_inPause:
                GraphicsOptions.Restart(GetTree());
                break;
            case "music" when _musicVolume == 10: Adjust(-10); break;
            case "effects" when _effectsVolume == 10: Adjust(-10); break;
            case var key when key.StartsWith("page:", StringComparison.Ordinal):
                Sound("FE_MM_ACCEPT");
                TurnTo(key["page:".Length..]);
                break;
            default: Adjust(1); break;
        }
    }

    private void RedrawBehind()
    {
        if (_inPause && _world != null) _world.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private static bool Starts(InputEvent e) => e switch
    {
        InputEventKey { Pressed: true, AltPressed: false, MetaPressed: false } key => key.Keycode is not (Key.Alt or Key.Meta or Key.Print),
        InputEventJoypadButton { Pressed: true } => true,
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } => true,
        InputEventScreenTouch { Pressed: true } => true,
        _ => false
    };
}
