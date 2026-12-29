using Godot;
using System;

namespace SpiderBrowser.Player;

public partial class WebControls : RefCounted
{
    private const int Mouse = 1, Keyboard = 2, Pad = 4, AltKey = 8;
    public int Swing { get; private set; }
    public int Shot { get; private set; }
    public int Reel { get; private set; }
    public bool LatchPress { get; set; }
    public bool Pending { get; set; }
    internal bool WaitingForSwing => _rightPull >= 0f;
    public bool Zip { get; set; }
    public bool ThrowWeb { get; set; }
    private const float Patience = 0.1f;
    private int _blockedTriggers, _tapped, _ripe;
    private float _rightPull = -1f, _leftPull = -1f;

    public void Reset()
    {
        Swing = Shot = Reel = _blockedTriggers = _tapped = _ripe = 0;
        Pending = Zip = ThrowWeb = false;
        _rightPull = _leftPull = -1f;
        if (Binds.Down(JoyAxis.TriggerRight)) _blockedTriggers |= 1;
        if (Binds.Down(JoyAxis.TriggerLeft)) _blockedTriggers |= 2;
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
            case InputEventJoypadButton { ButtonIndex: JoyButton.Y } button:
                SetReel(Pad, button.Pressed);
                break;
            case InputEventJoypadMotion { Axis: JoyAxis.TriggerLeft or JoyAxis.TriggerRight } trigger:
                bool right = trigger.Axis == JoyAxis.TriggerRight;
                int flag = right ? 1 : 2;
                if (trigger.AxisValue <= 0.35f)
                {
                    _blockedTriggers &= ~flag;
                    if (Pull(right) >= 0f)
                    {
                        Commit(right);
                        _tapped |= flag;
                    }
                    else if (((_tapped | _ripe) & flag) == 0) Button(right, Pad, false);
                }
                else if (trigger.AxisValue >= 0.65f && (_blockedTriggers & flag) == 0)
                {
                    (_tapped, _ripe) = (_tapped & ~flag, _ripe & ~flag);
                    Press(right);
                }
                break;
        }
    }

    private ref float Pull(bool right) => ref right ? ref _rightPull : ref _leftPull;

    private void Press(bool right)
    {
        if (((right ? Swing : Shot) & Pad) != 0 || Pull(right) >= 0f) return;
        Pull(right) = 0f;
        if (Pull(!right) < 0f && (right ? Shot : Swing) == 0) return;
        Commit(!right);
        Commit(right);
    }

    private void Commit(bool right)
    {
        if (Pull(right) < 0f) return;
        Pull(right) = -1f;
        Button(right, Pad, true);
    }

    internal void Step(float delta)
    {
        int over = _ripe;
        (_ripe, _tapped) = (_tapped, 0);
        foreach (bool right in (ReadOnlySpan<bool>)[true, false])
        {
            if ((over & (right ? 1 : 2)) != 0) Button(right, Pad, false);
            if (Pull(right) >= 0f && (Pull(right) += delta) >= Patience) Commit(right);
        }
    }

    private void SetReel(int source, bool pressed) => Reel = pressed ? Reel | source : Reel & ~source;
}
