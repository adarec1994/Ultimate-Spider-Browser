using Godot;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    private const string ControlsPage = "Controls", KeysPage = "Keyboard", PadPage = "Controller";
    private string _catching = "";
    private int _slot;

    private static bool Binding(string key, out Act act, out bool pad)
    {
        pad = key.StartsWith("pad:", StringComparison.Ordinal);
        act = default;
        return (pad || key.StartsWith("bind:", StringComparison.Ordinal)) && Enum.TryParse(key[(key.IndexOf(':') + 1)..], out act);
    }

    private (string Value, bool Open)? ReadControl(string key)
    {
        if (Binding(key, out var act, out bool pad))
        {
            if (_catching == key) return (pad ? "PRESS A BUTTON" : "PRESS A KEY", true);
            if (pad) return (Binds.At(act, Binds.PadSlot).Name, true);
            var (first, second) = (Binds.At(act, 0), Binds.At(act, 1));
            if (key == OptionKey) return ($"{_slot + 1}: {(_slot == 0 ? first : second).Name}", true);
            return (second.There ? first.There ? $"{first.Name} / {second.Name}" : second.Name : first.Name, true);
        }
        return key switch
        {
            "controls:sensitivity" => ($"{Binds.Sensitivity}%", true),
            "controls:invert_x" => (Binds.InvertX ? "ON" : "OFF", true),
            "controls:invert_y" => (Binds.InvertY ? "ON" : "OFF", true),
            "controls:rumble" => (Binds.Rumble ? "ON" : "OFF", true),
            "controls:prompts" => (Binds.Prompts == "AUTO" ? $"AUTO: {(Pads.InUse ? Pads.Title : "KEYBOARD")}" : Binds.Prompts, true),
            "controls:reset" => ("", !Binds.Usually),
            _ => null
        };
    }

    private string? ControlHint => _catching.Length > 0 ? Pads.InUse ? Pads.Draw(Sign.Start) + " TO CANCEL" : "ESC TO CANCEL"
        : Binding(OptionKey, out _, out bool pad) ? pad ? "ENTER TO CHANGE   DEL TO CLEAR" : "ENTER TO CHANGE   DEL TO CLEAR   LEFT / RIGHT FOR KEY 1 OR 2"
        : OptionKey switch
        {
            "controls:sensitivity" or "controls:invert_x" or "controls:invert_y" or "controls:rumble" => "LEFT / RIGHT TO ADJUST",
            "controls:prompts" => Binds.Prompts == "AUTO" ? "FOLLOWS THE CONTROLLER OR KEYBOARD IN USE" : "LEFT / RIGHT TO ADJUST",
            "controls:reset" => "PUTS EVERY KEY, BUTTON AND CAMERA SETTING BACK",
            _ => null
        };

    private bool AdjustControl(int by)
    {
        if (Binding(OptionKey, out _, out bool pad))
        {
            if (!pad) _slot = 1 - _slot;
            return true;
        }
        switch (OptionKey)
        {
            case "controls:sensitivity": Binds.Hasten(by * 5); return true;
            case "controls:invert_x": Binds.Turn(true); return true;
            case "controls:invert_y": Binds.Turn(false); return true;
            case "controls:rumble": Binds.Shake(); return true;
            case "controls:prompts": Binds.Prompt(by); return true;
            default: return false;
        }
    }

    private bool AcceptControl()
    {
        if (Binding(OptionKey, out _, out _))
        {
            Sound("FE_MM_ACCEPT");
            _catching = OptionKey;
            Refresh();
            return true;
        }
        if (OptionKey != "controls:reset") return false;
        Sound("FE_MM_ACCEPT");
        Binds.Restore();
        Refresh();
        return true;
    }

    private bool Rebind(InputEvent e)
    {
        if (_screen != Screen.Options || !Binding(OptionKey, out var act, out bool pad))
        {
            _catching = "";
            return false;
        }
        int slot = pad ? Binds.PadSlot : _slot;
        if (_catching.Length == 0)
        {
            if (_ask != Ask.None || e is not (InputEventKey { Pressed: true, Echo: false, Keycode: Key.Delete or Key.Backspace } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.X })) return false;
            Sound("FE_MM_BACK");
            Binds.Set(act, slot, default);
            Refresh();
            return true;
        }
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start }) _catching = "";
        else if (Binds.Caught(e, pad) is { } knob)
        {
            Sound("FE_MM_ACCEPT");
            Binds.Set(act, slot, knob);
            _catching = "";
        }
        Refresh();
        return true;
    }
}
