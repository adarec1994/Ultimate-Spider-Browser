using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private static readonly HashSet<string> Busy = ["punch", "kick", "grab", "crawl", "web_splat", "web_tie", "web_yank"];
    private const string CarryClip = "usmcarry";
    private bool _led;
    private CarryPose? _arm;
    private Dictionary<uint, string>? _clipNames;

    internal Func<bool>? Use { get; set; }
    internal bool Led => _led;
    internal bool Laden { get; private set; }
    internal virtual bool MayUse => !_led && !Laden && !Deaf && !Frozen && !RaceLocked && Idle;
    private bool Idle => !Mounted && !Stricken && !Down && _assault == null && !Rounding && Line == WebLine.None;
    protected virtual bool PicksUp() => false;
    protected virtual void LeadOn(float dt) { }
    internal bool MaySetDown => Laden && !_led && !Deaf && Idle && Wall == Vector3.Zero && IsOnFloor();

    internal bool KeepsHold => !Deaf && (Held(Key.F, Key.Shift) || Input.IsJoyButtonPressed(0, JoyButton.B));

    internal string? ClipOf(uint hash)
    {
        if (_clipNames == null)
        {
            _clipNames = [];
            foreach (var name in Motion.Graph.GetNodeList()) _clipNames.TryAdd(GameAssets.Hash(name.ToString()), name.ToString());
        }
        return _clipNames.GetValueOrDefault(hash);
    }

    internal void Follow()
    {
        Detach();
        _led = true;
        Velocity = Vector3.Zero;
        JumpBuffer = 0f;
    }

    internal void Lead(Transform3D frame, string clip, float dt, float? still = null, bool fresh = false)
    {
        GlobalPosition = frame.Origin - RootOffset;
        Velocity = Vector3.Zero;
        _peak = GlobalPosition.Y;
        Visual.GlobalTransform = frame.Orthonormalized();
        if (fresh) PlayOnce(clip);
        ActionTime = float.PositiveInfinity;
        if (still is { } moment)
        {
            Motion.Snap(clip);
            Motion.Advance(moment);
        }
        else Motion.Step(clip, dt);
        FireSignals();
    }

    internal void Unlead(bool settle = true)
    {
        if (!_led) return;
        _led = false;
        if (_plight != Plight.None) return;
        var ahead = (-Visual.GlobalBasis.Z).Slide(Up);
        if (!ahead.IsZeroApprox()) Facing = ahead.Normalized();
        Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Up), RootOffset);
        ActionTime = 0f;
        Velocity = Vector3.Zero;
        var hips = GlobalPosition + RootOffset;
        if (settle && Ray(hips, hips + Vector3.Down * (RootOffset.Y + 0.5f)) is { } ground) GlobalPosition = GlobalPosition with { Y = ground.Position.Y + 0.01f };
        _peak = GlobalPosition.Y;
        Air.Begin();
        Motion.Snap("idle");
    }

    private float? _hips;
    internal float Hips => _hips ??= Motion.Path("idle")?.Floor(0f) ?? RootOffset.Y;

    internal void Lowers()
    {
        _arm?.LetGo();
        Follow();
    }

    internal Transform3D? HoldsAt => CarryPose.Palm(Rig, _arm);

    internal void Shoulder(bool laden)
    {
        if (Laden == laden) return;
        Laden = laden;
        if (laden && Motion.ClipFor(CarryClip) is { } clip)
        {
            if (_arm == null) Rig.AddChild(_arm = new CarryPose());
            _arm.Hold(Rig, clip);
        }
        else _arm?.LetGo();
    }

    private bool _strainLeft, _strainRight;

    internal float Strain(bool begins = false)
    {
        bool left = Controls.Shot != 0, right = Controls.Swing != 0;
        if (begins) (_tug, _strainLeft, _strainRight) = (0, left, right);
        float sum = 0f;
        if (left && !_strainLeft) sum += Pull(1);
        if (right && !_strainRight) sum += Pull(2);
        (_strainLeft, _strainRight) = (left, right);
        sum += _strain;
        _strain = 0f;
        return sum;

        float Pull(int side)
        {
            float pull = _tug == side ? -0.1f : 0.1f;
            _tug = side;
            return pull;
        }
    }

    private float _strain;
    public void Heave(bool right)
    {
        int side = right ? 2 : 1;
        _strain += _tug == side ? -0.1f : 0.1f;
        _tug = side;
    }
}
