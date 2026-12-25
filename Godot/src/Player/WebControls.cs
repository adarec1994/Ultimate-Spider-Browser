using Godot;

namespace SpiderBrowser.Player;

public partial class WebControls : RefCounted
{
    private const int Mouse = 1, Keyboard = 2, Pad = 4, AltKey = 8;
    public int Swing { get; private set; }
    public int Shot { get; private set; }
    public int Reel { get; private set; }
    public bool LatchPress { get; set; }
    public bool Pending { get; set; }
    public bool Zip { get; set; }
    public bool ThrowWeb { get; set; }
    private int _blockedTriggers;

    public void Reset()
    {
        Swing = Shot = Reel = _blockedTriggers = 0;
        Pending = Zip = ThrowWeb = false;
        if (Input.GetJoyAxis(0, JoyAxis.TriggerRight) > 0.35f) _blockedTriggers |= 1;
        if (Input.GetJoyAxis(0, JoyAxis.TriggerLeft) > 0.35f) _blockedTriggers |= 2;
    }

    private void Button(bool right, int source, bool pressed)
    {
        int old = right ? Swing : Shot;
        int held = pressed ? old | source : old & ~source;
        if (right)
        {
            Swing = held;
            if (Swing == 0 && !LatchPress) Pending = false;
        }
        else Shot = held;
        if (old != 0 || held == 0) return;
        if (Swing != 0 && Shot != 0)
        {
            Zip = true;
            Pending = ThrowWeb = false;
        }
        else if (right) Pending = !Zip;
        else ThrowWeb = !Zip;
    }

    public void Event(InputEvent input)
    {
        switch (input)
        {
            case InputEventKey { Echo: false } key:
                if (key.PhysicalKeycode == Key.C) Button(true, Keyboard, key.Pressed);
                else if (key.PhysicalKeycode == Key.V) Button(false, Keyboard, key.Pressed);
                else if (key.PhysicalKeycode == Key.E) SetReel(Keyboard, key.Pressed);
                else if (key.PhysicalKeycode == Key.Alt) SetReel(AltKey, key.Pressed);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } click:
                Button(click.ButtonIndex == MouseButton.Right, Mouse, click.Pressed);
                break;
            case InputEventJoypadButton { Device: 0, ButtonIndex: JoyButton.Y } button:
                SetReel(Pad, button.Pressed);
                break;
            case InputEventJoypadMotion { Device: 0, Axis: JoyAxis.TriggerLeft or JoyAxis.TriggerRight } trigger:
                bool right = trigger.Axis == JoyAxis.TriggerRight;
                int flag = right ? 1 : 2;
                if (trigger.AxisValue <= 0.35f)
                {
                    _blockedTriggers &= ~flag;
                    Button(right, Pad, false);
                }
                else if (trigger.AxisValue >= 0.65f && (_blockedTriggers & flag) == 0) Button(right, Pad, true);
                break;
        }
    }

    private void SetReel(int source, bool pressed) => Reel = pressed ? Reel | source : Reel & ~source;
}
