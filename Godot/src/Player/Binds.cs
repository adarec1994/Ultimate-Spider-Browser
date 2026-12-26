using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SpiderBrowser.Player;

internal enum Act { Forward, Backward, Left, Right, Jump, Swing, Shot, Punch, Kick, Grab, Absorb, Center, Map, Chat }

internal readonly record struct Knob(char Kind, int Code)
{
    internal const char Keys = 'k', Mouse = 'm', Pad = 'p', Trigger = 'a';
    internal bool There => Kind != default;
    internal bool OnPad => Kind is Pad or Trigger;

    internal static Knob Of(Key key) => key == Key.None ? default : new(Keys, (int)key);
    internal static Knob Of(MouseButton button) => new(Mouse, (int)button);
    internal static Knob Of(JoyButton button) => new(Pad, (int)button);
    internal static Knob Of(JoyAxis axis) => new(Trigger, (int)axis);

    internal static Knob Read(string text) => text.Length > 1 && text[0] is Keys or Mouse or Pad or Trigger && int.TryParse(text[1..], out int code) ? new(text[0], code) : default;
    public override string ToString() => There ? $"{Kind}{Code}" : "";

    internal bool Held => Kind switch
    {
        Keys => Input.IsPhysicalKeyPressed((Key)Code),
        Mouse => Input.IsMouseButtonPressed((MouseButton)Code),
        Pad => Pads.Pressed((JoyButton)Code) || (JoyButton)Code == JoyButton.LeftShoulder && Binds.Twin && Pads.Pressed(JoyButton.RightShoulder),
        Trigger => Pads.Pulled((JoyAxis)Code),
        _ => false
    };

    internal string Name => Kind switch
    {
        Keys => KeyName((Key)Code),
        Mouse => (MouseButton)Code switch
        {
            MouseButton.Left => "LEFT MOUSE", MouseButton.Right => "RIGHT MOUSE", MouseButton.Middle => "MIDDLE MOUSE", MouseButton.Xbutton1 => "MOUSE 4", MouseButton.Xbutton2 => "MOUSE 5", _ => $"MOUSE {Code}"
        },
        Pad or Trigger => Pads.SignOf(this) is { } sign ? Pads.Draw(sign) : $"BUTTON {Code}",
        _ => "NONE"
    };

    private static string KeyName(Key key)
    {
        var seen = DisplayServer.GetName() == "headless" ? key : DisplayServer.KeyboardGetKeycodeFromPhysical(key);
        string name = OS.GetKeycodeString(seen == Key.None ? key : seen).ToUpperInvariant();
        return name.Length > 0 ? name : $"KEY {(int)key}";
    }
}

internal static class Binds
{
    private const string FileName = "user://controls.cfg";
    internal const int Slots = 3, PadSlot = 2;

    private static readonly Dictionary<Act, Knob[]> Usual = new()
    {
        [Act.Forward] = [Knob.Of(Key.W), Knob.Of(Key.Up), default],
        [Act.Backward] = [Knob.Of(Key.S), Knob.Of(Key.Down), default],
        [Act.Left] = [Knob.Of(Key.A), Knob.Of(Key.Left), default],
        [Act.Right] = [Knob.Of(Key.D), Knob.Of(Key.Right), default],
        [Act.Jump] = [Knob.Of(Key.Space), default, Knob.Of(JoyButton.A)],
        [Act.Swing] = [Knob.Of(MouseButton.Right), Knob.Of(Key.C), Knob.Of(JoyAxis.TriggerRight)],
        [Act.Shot] = [Knob.Of(MouseButton.Left), Knob.Of(Key.V), Knob.Of(JoyAxis.TriggerLeft)],
        [Act.Punch] = [Knob.Of(Key.Q), Knob.Of(Key.Ctrl), Knob.Of(JoyButton.X)],
        [Act.Kick] = [Knob.Of(Key.E), Knob.Of(Key.Alt), Knob.Of(JoyButton.Y)],
        [Act.Grab] = [Knob.Of(Key.F), Knob.Of(Key.Shift), Knob.Of(JoyButton.B)],
        [Act.Absorb] = [Knob.Of(Key.G), default, Knob.Of(JoyButton.LeftShoulder)],
        [Act.Center] = [Knob.Of(Key.B), default, Knob.Of(JoyButton.RightStick)],
        [Act.Map] = [Knob.Of(Key.M), default, Knob.Of(JoyButton.Back)],
        [Act.Chat] = [Knob.Of(Key.T), default, default]
    };

    private static readonly Dictionary<Act, Knob[]> Chosen = Usual.ToDictionary(u => u.Key, u => u.Value.ToArray());
    private static readonly InputEvent Nothing = new InputEventAction { Action = "", Pressed = false };
    private static readonly Dictionary<int, bool> Pulled = [];
    private static (ulong Id, InputEvent Read) s_last = (0, Nothing);

    internal static bool InvertX { get; private set; }
    internal static bool InvertY { get; private set; }
    internal static int Sensitivity { get; private set; } = 50;
    internal static bool Rumble { get; private set; } = true;
    internal static string Prompts { get; private set; } = Kinds[0];
    private static string[] Kinds => ["AUTO", "PLAYSTATION", "XBOX", "SWITCH"];
    private static readonly Knob R1 = Knob.Of(JoyButton.RightShoulder);
    internal static bool Twin => Means(R1) == null;

    static Binds()
    {
        using var file = new ConfigFile();
        if (file.Load(FileName) != Error.Ok) return;
        foreach (var (act, knobs) in Chosen)
            for (int i = 0; i < Slots; ++i)
                if (file.HasSectionKey("binds", $"{act}{i}"))
                    knobs[i] = Knob.Read(file.GetValue("binds", $"{act}{i}").AsString()) is var knob && knob.There && knob.OnPad == (i == PadSlot) ? knob : default;
        InvertX = file.GetValue("camera", "invert_x", false).AsBool();
        InvertY = file.GetValue("camera", "invert_y", false).AsBool();
        Sensitivity = Math.Clamp(file.GetValue("camera", "sensitivity", 50).AsInt32(), 0, 100);
        Rumble = file.GetValue("pad", "rumble", true).AsBool();
        Prompts = file.GetValue("pad", "prompts", Kinds[0]).AsString() is var kind && Kinds.Contains(kind) ? kind : Kinds[0];
    }

    private static void Save()
    {
        using var file = new ConfigFile();
        foreach (var (act, knobs) in Chosen)
            for (int i = 0; i < Slots; ++i)
                if (knobs[i] != Usual[act][i]) file.SetValue("binds", $"{act}{i}", knobs[i].ToString());
        file.SetValue("camera", "invert_x", InvertX);
        file.SetValue("camera", "invert_y", InvertY);
        file.SetValue("camera", "sensitivity", Sensitivity);
        file.SetValue("pad", "rumble", Rumble);
        file.SetValue("pad", "prompts", Prompts);
        if (file.Save(FileName) != Error.Ok) GD.PushWarning("Could not save the controls.");
    }

    internal static Knob At(Act act, int slot) => Chosen[act][slot];
    internal static string Name(Act act) => Chosen[act][0].There || !Chosen[act][1].There ? Chosen[act][0].Name : Chosen[act][1].Name;
    internal static bool Usually => Rumble && Prompts == Kinds[0] && !InvertX && !InvertY && Sensitivity == 50 && Chosen.All(c => c.Value.SequenceEqual(Usual[c.Key]));

    internal static void Set(Act act, int slot, Knob knob)
    {
        var before = Chosen[act][slot];
        if (knob.There)
            foreach (var knobs in Chosen.Values)
                for (int i = 0; i < Slots; ++i)
                    if (knobs[i] == knob) knobs[i] = before;
        Chosen[act][slot] = knob;
        Save();
    }

    internal static void Turn(bool x)
    {
        if (x) InvertX = !InvertX;
        else InvertY = !InvertY;
        Save();
    }

    internal static void Shake()
    {
        Rumble = !Rumble;
        Save();
        if (Rumble) Pads.Shake(0.6f, 0.6f, 0.25f);
        else Pads.Still();
    }

    internal static void Prompt(int by)
    {
        Prompts = Kinds[Mathf.PosMod(Array.IndexOf(Kinds, Prompts) + by, Kinds.Length)];
        Save();
        Pads.Redraw();
    }

    internal static void Hasten(int by)
    {
        Sensitivity = Math.Clamp(Sensitivity + by, 0, 100);
        Save();
    }

    internal static void Restore()
    {
        foreach (var (act, knobs) in Usual) knobs.CopyTo(Chosen[act], 0);
        (InvertX, InvertY, Sensitivity, Rumble, Prompts) = (false, false, 50, true, Kinds[0]);
        Save();
    }

    internal static Knob? Caught(InputEvent input, bool pad) => input switch
    {
        InputEventKey { Pressed: true, Echo: false } key when !pad => Code(key) is Key.None or Key.Escape or Key.Meta or Key.F2 or Key.Print ? null : Knob.Of(Code(key)),
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right or MouseButton.Middle or MouseButton.Xbutton1 or MouseButton.Xbutton2 } click when !pad => Knob.Of(click.ButtonIndex),
        InputEventJoypadButton { Pressed: true, ButtonIndex: not (JoyButton.Start or JoyButton.Guide) } button when pad => Knob.Of(button.ButtonIndex),
        InputEventJoypadMotion { Axis: JoyAxis.TriggerLeft or JoyAxis.TriggerRight, AxisValue: > 0.6f } pull when pad => Knob.Of(pull.Axis),
        _ => null
    };

    private static Key Code(InputEventKey key) => key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;

    private static Knob Known(Act act, int slot) => Usual[act][slot] is { There: true } own ? own : slot == PadSlot ? default : Usual[act][0];

    private static Knob? Means(Knob knob)
    {
        foreach (var (act, knobs) in Chosen)
            for (int i = 0; i < Slots; ++i)
                if (knobs[i] == knob) return Known(act, i);
        return null;
    }

    private static bool IsUsual(Knob knob) => Usual.Values.Any(knobs => knobs.Contains(knob));

    internal static InputEvent Read(InputEvent input)
    {
        Knob knob = input switch
        {
            InputEventKey key => Knob.Of(Code(key)),
            InputEventMouseButton click => Knob.Of(click.ButtonIndex),
            InputEventJoypadButton button => Knob.Of(button.ButtonIndex),
            InputEventJoypadMotion { Axis: JoyAxis.TriggerLeft or JoyAxis.TriggerRight } pull => Knob.Of(pull.Axis),
            _ => default
        };
        if (!knob.There) return input;
        if ((knob == R1 && Twin ? Means(Knob.Of(JoyButton.LeftShoulder)) : Means(knob)) is not { } meant) return IsUsual(knob) ? Nothing : input;
        if (meant == knob) return input;
        if (!meant.There) return Nothing;
        ulong id = input.GetInstanceId();
        if (s_last.Id == id) return s_last.Read;
        s_last = (id, Make(meant, knob, input));
        return s_last.Read;
    }

    private static InputEvent Make(Knob to, Knob from, InputEvent input)
    {
        bool pressed = input.IsPressed(), echo = input.IsEcho();
        float pull = pressed ? 1f : 0f;
        if (input is InputEventJoypadMotion motion)
        {
            pull = motion.AxisValue;
            pressed = pull > 0.5f;
            if (to.Kind != Knob.Trigger)
            {
                if (Pulled.GetValueOrDefault(from.Code) == pressed) return Nothing;
                Pulled[from.Code] = pressed;
            }
        }
        if (echo && to.Kind != Knob.Keys) return Nothing;
        return to.Kind switch
        {
            Knob.Keys => new InputEventKey { PhysicalKeycode = (Key)to.Code, Keycode = (Key)to.Code, Pressed = pressed, Echo = echo },
            Knob.Mouse => new InputEventMouseButton { ButtonIndex = (MouseButton)to.Code, Pressed = pressed },
            Knob.Pad => new InputEventJoypadButton { ButtonIndex = (JoyButton)to.Code, Pressed = pressed },
            _ => new InputEventJoypadMotion { Axis = (JoyAxis)to.Code, AxisValue = pull }
        };
    }

    internal static InputEvent Keys(InputEvent input) => input is InputEventMouse || Read(input) is not { } read || read is InputEventMouse ? input : read;

    private static bool Down(Knob knob)
    {
        bool known = false;
        foreach (var (act, knobs) in Chosen)
            for (int i = 0; i < Slots; ++i)
            {
                if (Known(act, i) != knob) continue;
                known = true;
                if (knobs[i].Held) return true;
            }
        return !known && Means(knob) == null && knob.Held;
    }

    internal static bool Down(Key key) => Down(Knob.Of(key));
    internal static bool Down(JoyButton button) => Down(Knob.Of(button));
    internal static bool Down(JoyAxis trigger) => Down(Knob.Of(trigger));
    internal static bool Free(Key key) => Means(Knob.Of(key)) == null;

    private static readonly Dictionary<string, Act> Written = Usual.SelectMany(u => u.Value.Take(PadSlot).Where(k => k.There).Select(k => (Name: k.Kind == Knob.Mouse ? k.Name : OS.GetKeycodeString((Key)k.Code).ToUpperInvariant(), u.Key)))
        .ToDictionary(p => p.Name, p => p.Key);

    private static readonly Dictionary<string, string> Marks = new()
    {
        ["square"] = "Q", ["circle"] = "F", ["triangle"] = "E", ["cross"] = "SPACE", ["l2"] = "LEFT MOUSE", ["r2"] = "RIGHT MOUSE", ["r3"] = "B", ["select"] = "M", ["start"] = "ESC"
    };

    private static readonly Dictionary<string, Sign[]> Signs = new()
    {
        ["ENTER"] = [Sign.Start], ["ESC"] = [Sign.Start], ["W"] = [Sign.LeftStick], ["A"] = [Sign.LeftStick], ["S"] = [Sign.LeftStick], ["D"] = [Sign.LeftStick],
        ["UP & DOWN"] = [Sign.Up, Sign.Down], ["LEFT MOUSE & RIGHT MOUSE"] = [Sign.L2, Sign.R2]
    };

    private static readonly (Regex Words, Sign[] Signs, string Key)[] Hints =
    [
        (new(@"\bF2 / X\b"), [Sign.West], "F2"), (new(@"\bU / Y\b"), [Sign.North], "U"), (new(@"\bQ / X\b"), [Sign.West], "Q"), (new(@"\bE / Y\b"), [Sign.North], "E"),
        (new(@"\bENTER( / A)?\b"), [Sign.South], "ENTER"), (new(@"\bESC( / B)?\b"), [Sign.East], "ESC"), (new(@"\bDEL\b"), [Sign.West], "DEL"),
        (new(@"\bUP / DOWN\b"), [Sign.Up, Sign.Down], "UP / DOWN"), (new(@"\bLEFT / RIGHT\b"), [Sign.Left, Sign.Right], "LEFT / RIGHT")
    ];

    private static string Drawn(IEnumerable<Sign> signs) => string.Concat(signs.Select(Pads.Draw));

    private static string? OnPad(string key)
    {
        if (Signs.TryGetValue(key, out var signs)) return Drawn(signs);
        return Written.TryGetValue(key, out var act) && At(act, PadSlot) is { There: true } knob ? knob.Name : null;
    }

    internal static string Hint(string text)
    {
        if (text.StartsWith("TYPE", StringComparison.Ordinal)) return text;
        foreach (var (words, signs, key) in Hints) text = words.Replace(text, Pads.InUse ? Drawn(signs) : key);
        return text;
    }

    internal static bool Teaches(string text) => text.Contains('"') && Regex.Matches(text, "\"([^\"\\\\]+)\\\\?\"").Any(m => Written.ContainsKey(m.Groups[1].Value.Trim().ToUpperInvariant()));

    internal static string Told(string text)
    {
        if (text.Contains('~')) text = Regex.Replace(text, "~(square|circle|triangle|cross|l2|r2|r3|select|start)", found => $"\"{Marks[found.Groups[1].Value]}\"");
        return !text.Contains('"') ? text : Regex.Replace(text, "\"([^\"\\\\]+)(\\\\?)\"", found =>
        {
            string key = found.Groups[1].Value.Trim().ToUpperInvariant();
            if (Pads.InUse && OnPad(key) is { } sign) return sign;
            return Written.TryGetValue(key, out var act) && !Chosen[act].Take(PadSlot).SequenceEqual(Usual[act].Take(PadSlot)) ? $"\"{Name(act)}{found.Groups[2].Value}\"" : found.Value;
        });
    }
}
