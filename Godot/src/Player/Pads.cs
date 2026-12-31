using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal enum PadKind { PlayStation5, PlayStation4, PlayStation3, Xbox, Xbox360, Switch }

internal enum Sign { South, East, West, North, L1, R1, L2, R2, L3, R3, Select, Start, Cross, Up, Down, Left, Right, LeftStick, RightStick }

internal static class Pads
{
    internal const string Sheet = "res://ui/Buttons.png";
    internal const char FirstSign = '\uE000';
    internal const int Row = 32, Signs = 19, Kinds = 6, Cell = 64;
    private const float Rest = 50f, Reach = 78f, Push = 0.5f, Again = 0.4f, Nudge = 4f, Wakes = 8f;

    private static readonly Dictionary<(int Device, JoyAxis Axis), int> Leans = [];
    private static bool s_watched;
    private static Vector2I s_turn;
    private static float s_wait;
    private static Vector2? s_rest;

    internal static int Device { get; private set; }
    internal static bool There { get; private set; }
    internal static bool InUse { get; private set; }
    internal static bool Stale { get; private set; }
    internal static bool Pointing { get; private set; } = true;
    internal static PadKind Found { get; private set; } = PadKind.Xbox;
    internal static event Action? Changed;
    internal static event Action? Lost;

    internal static PadKind Kind => Binds.Prompts switch { "PLAYSTATION" => Found <= PadKind.PlayStation3 ? Found : PadKind.PlayStation5, "XBOX" => Found is PadKind.Xbox360 ? Found : PadKind.Xbox, "SWITCH" => PadKind.Switch, _ => Found };
    private static readonly Lazy<Texture2D?> Loaded = new(() => ResourceLoader.Exists(Sheet) ? ResourceLoader.Load(Sheet) as Texture2D : null);
    internal static Texture2D? Picture => Loaded.Value;
    internal static bool Drawn => Picture != null;

    internal static void Watch(Window window)
    {
        if (s_watched) return;
        s_watched = true;
        window.WindowInput += Notice;
        Input.JoyConnectionChanged += Plugged;
        if (Input.GetConnectedJoypads() is { Count: > 0 } pads) Use(pads[0], true);
    }

    internal static void Redraw() => Changed?.Invoke();

    private static void Use(int device, bool pad)
    {
        var kind = pad ? Tell(device) : Found;
        bool same = InUse == pad && Found == kind;
        (Device, InUse, Found, There) = (pad ? device : Device, pad, kind, pad || There);
        if (!same) Changed?.Invoke();
    }

    private static void Plugged(long device, bool connected)
    {
        if (connected)
        {
            if (!There) Use((int)device, true);
            return;
        }
        if (device != Device) return;
        bool used = InUse;
        foreach (var key in Leans.Keys.Where(k => k.Device == device).ToArray()) Leans.Remove(key);
        var left = Input.GetConnectedJoypads();
        There = left.Count > 0;
        Use(There ? left[0] : 0, There);
        if (used) Lost?.Invoke();
    }

    internal static void Show()
    {
        (Pointing, s_rest) = (false, null);
        Input.MouseMode = InUse ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;
    }

    private static void Point(bool on)
    {
        Pointing = on;
        var wanted = InUse && !on ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;
        if (Input.MouseMode is Input.MouseModeEnum.Visible or Input.MouseModeEnum.Hidden && Input.MouseMode != wanted) Input.MouseMode = wanted;
    }

    private static void Moved(InputEventMouseMotion move)
    {
        if (Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            s_rest = null;
            if (move.ScreenRelative.Length() > Nudge) Use(0, false);
            return;
        }
        if (Pointing) s_rest = move.Position;
        else if (s_rest is not { } rest) s_rest = move.Position;
        else if (rest.DistanceTo(move.Position) > Wakes)
        {
            s_rest = move.Position;
            Use(0, false);
            Point(true);
        }
    }

    private static void Notice(InputEvent input)
    {
        Stale = false;
        switch (input)
        {
            case InputEventJoypadButton { Pressed: true }:
                Use(input.Device, true);
                Point(false);
                break;
            case InputEventJoypadMotion motion:
                int lean = MathF.Abs(motion.AxisValue) < Push ? 0 : MathF.Sign(motion.AxisValue);
                Stale = Leans.GetValueOrDefault((motion.Device, motion.Axis)) == lean;
                Leans[(motion.Device, motion.Axis)] = lean;
                if (lean == 0) break;
                Use(motion.Device, true);
                Point(false);
                break;
            case InputEventKey { Pressed: true }:
                Use(0, false);
                Point(false);
                break;
            case InputEventMouseButton { Pressed: true } click:
                Use(0, false);
                s_rest = click.Position;
                Point(click.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight));
                break;
            case InputEventMouseMotion move: Moved(move); break;
        }
    }

    private static PadKind Tell(int device)
    {
        if (!Input.GetConnectedJoypads().Contains(device)) return Found;
        var about = Input.GetJoyInfo(device);
        int Number(string key) => about.TryGetValue(key, out var value) && int.TryParse(value.AsString(), out int number) ? number : 0;
        string name = $"{Input.GetJoyName(device)} {(about.TryGetValue("raw_name", out var raw) ? raw.AsString() : "")}";
        return Tell(name, Input.GetJoyGuid(device), Number("vendor_id"), Number("product_id"));
    }

    internal static PadKind Tell(string name, string guid, int maker, int model)
    {
        bool Says(params string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (maker == 0 && guid.Length == 32)
        {
            int Part(int at) => int.TryParse(guid.Substring(at + 2, 2) + guid.Substring(at, 2), System.Globalization.NumberStyles.HexNumber, null, out int part) ? part : 0;
            (maker, model) = (Part(8), Part(16));
        }
        return maker switch
        {
            0x054C when model == 0x0268 => PadKind.PlayStation3,
            0x054C when model is 0x05C4 or 0x09CC or 0x0BA0 => PadKind.PlayStation4,
            0x054C => PadKind.PlayStation5,
            0x057E => PadKind.Switch,
            0x045E when model is 0x028E or 0x028F or 0x0291 or 0x02A1 or 0x0719 && !Says("One", "Series") => PadKind.Xbox360,
            0x045E => PadKind.Xbox,
            _ when Says("PS5", "DualSense", "PlayStation 5") => PadKind.PlayStation5,
            _ when Says("PS4", "DualShock 4", "PlayStation 4") => PadKind.PlayStation4,
            _ when Says("PS3", "DualShock", "PlayStation") => PadKind.PlayStation3,
            _ when Says("Switch", "Nintendo", "Joy-Con") => PadKind.Switch,
            _ when Says("360") => PadKind.Xbox360,
            _ => PadKind.Xbox
        };
    }

    internal static string Title => Kind switch
    {
        PadKind.PlayStation5 => "PS5", PadKind.PlayStation4 => "PS4", PadKind.PlayStation3 => "PS3", PadKind.Xbox360 => "XBOX 360", PadKind.Switch => "SWITCH", _ => "XBOX"
    };

    private static float Lean(JoyAxis axis)
    {
        float raw = MathF.Truncate(Input.GetJoyAxis(Device, axis) * 128f);
        return MathF.CopySign(Math.Clamp((MathF.Abs(raw) - Rest) / Reach, 0f, 1f), raw);
    }

    internal static Vector2 Left
    {
        get
        {
            var raw = new Vector2(MathF.Truncate(Input.GetJoyAxis(Device, JoyAxis.LeftX) * 128f), MathF.Truncate(Input.GetJoyAxis(Device, JoyAxis.LeftY) * 128f));
            float share = Math.Clamp((raw.Length() - Rest) / Reach, 0f, 1f);
            if (share <= 0f) return Vector2.Zero;
            var way = new Vector2(Lean(JoyAxis.LeftX), Lean(JoyAxis.LeftY));
            return (way.IsZeroApprox() ? raw : way).Normalized() * share;
        }
    }
    internal static Vector2 Right => new(Lean(JoyAxis.RightX), Lean(JoyAxis.RightY));
    internal static bool Pressed(JoyButton button) => Input.IsJoyButtonPressed(Device, button);
    internal static bool Pulled(JoyAxis trigger) => Input.GetJoyAxis(Device, trigger) >= Push;

    internal static void Shake(float weak, float strong, float seconds)
    {
        if (InUse && Binds.Rumble) Input.StartJoyVibration(Device, weak, strong, seconds);
    }

    internal static void Still() => Input.StopJoyVibration(Device);

    internal static string? Repeat(float delta)
    {
        static int Way(bool more, bool less) => (more ? 1 : 0) - (less ? 1 : 0);
        var stick = Left;
        var turn = new Vector2I(Way(Pressed(JoyButton.DpadRight) || stick.X >= Push, Pressed(JoyButton.DpadLeft) || stick.X <= -Push),
            Way(Pressed(JoyButton.DpadDown) || stick.Y >= Push, Pressed(JoyButton.DpadUp) || stick.Y <= -Push));
        if (turn != s_turn) (s_turn, s_wait) = (turn, Again);
        if (turn == Vector2I.Zero || (s_wait -= delta) > 0f) return null;
        s_wait += Again;
        return turn.Y != 0 ? turn.Y > 0 ? "ui_down" : "ui_up" : turn.X > 0 ? "ui_right" : "ui_left";
    }

    internal static Sign? SignOf(Knob knob) => knob.Kind == Knob.Trigger ? (JoyAxis)knob.Code == JoyAxis.TriggerLeft ? Sign.L2 : Sign.R2 : knob.Kind != Knob.Pad ? null : (JoyButton)knob.Code switch
    {
        JoyButton.A => Sign.South, JoyButton.B => Sign.East, JoyButton.X => Sign.West, JoyButton.Y => Sign.North, JoyButton.LeftShoulder => Sign.L1, JoyButton.RightShoulder => Sign.R1,
        JoyButton.LeftStick => Sign.L3, JoyButton.RightStick => Sign.R3, JoyButton.Back => Sign.Select, JoyButton.Start => Sign.Start,
        JoyButton.DpadUp => Sign.Up, JoyButton.DpadDown => Sign.Down, JoyButton.DpadLeft => Sign.Left, JoyButton.DpadRight => Sign.Right, _ => null
    };

    private static readonly string[] Sony = ["CROSS", "CIRCLE", "SQUARE", "TRIANGLE", "L1", "R1", "L2", "R2", "L3", "R3", "SELECT", "START"];
    private static readonly string[] Microsoft = ["A", "B", "X", "Y", "LB", "RB", "LT", "RT", "L3", "R3", "BACK", "START"];
    private static readonly string[] Nintendo = ["B", "A", "Y", "X", "L", "R", "ZL", "ZR", "L3", "R3", "MINUS", "PLUS"];
    private static readonly string[] Others = ["D-PAD", "D-PAD UP", "D-PAD DOWN", "D-PAD LEFT", "D-PAD RIGHT", "LEFT STICK", "RIGHT STICK"];

    internal static string Named(Sign sign) => sign >= Sign.Cross ? Others[sign - Sign.Cross] : (Kind switch { PadKind.Switch => Nintendo, PadKind.Xbox or PadKind.Xbox360 => Microsoft, _ => Sony })[(int)sign];
    internal static string Draw(Sign sign) => Drawn ? ((char)(FirstSign + (int)Kind * Row + (int)sign)).ToString() : Named(sign);
    internal static bool IsSign(char letter) => letter >= FirstSign && letter < FirstSign + Kinds * Row && (letter - FirstSign) % Row < Signs;
    internal static Rect2 Part(char letter) => new((letter - FirstSign) % Row * Cell, (letter - FirstSign) / Row * Cell, Cell, Cell);
}
