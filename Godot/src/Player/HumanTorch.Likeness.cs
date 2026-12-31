using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class HumanTorch
{
    private const uint Tells = 620, TellsRight = 620, TellsLeft = 621, TellsStream = 622, TellsCease = 623, TellsCharge = 624, TellsCalm = 625, TellsWhirl = 626, Told = 627;
    private static readonly (string Bone, Vector3 Off, bool Head)[] Places =
    [
        ("BIP01 HEAD", new(0f, 0.1f, 0f), true), ("BIP01 SPINE2", new(0f, 0.12f, 0.06f), false), ("BIP01 SPINE", new(0f, 0f, 0.05f), false), ("BIP01 L FOREARM", new(0f, 0.02f, 0f), false), ("BIP01 R FOREARM", new(0f, 0.02f, 0f), false),
        ("BIP01 L UPPERARM", new(0f, 0.05f, 0f), false), ("BIP01 R UPPERARM", new(0f, 0.05f, 0f), false), ("BIP01 L CALF", new(0f, -0.1f, 0f), false), ("BIP01 R CALF", new(0f, -0.1f, 0f), false)
    ];
    private static readonly string[] Trailing = ["BIP01 HEAD", "BIP01 L FOOT", "BIP01 R FOOT", "BIP01 L HAND", "BIP01 R HAND", "BIP01 PELVIS"];

    private readonly List<(GameEffect Flame, int Bone, Vector3 Off)> _flames = [];
    private readonly List<(GameEffect Flame, int Bone)> _tails = [];
    private readonly GameEffect?[] _glows = new GameEffect?[2];
    private GameEffect? _jet;
    private float _jetted, _glowed;
    private Vector3 _jetWay = Vector3.Forward;

    public int Learnt { get; private set; }
    public bool Flaming => _jet != null;
    public bool Charged => _glows[0] != null;
    public int Flames => _flames.Count;

    internal void Flash(uint what, Vector3 at) => City?.Life?.Flash(Impacts, what, at);

    private void Tell(uint what, Vector3 at)
    {
        if (Afar == null) Flash(what, at);
    }

    private void Kindles(Skeleton3D rig)
    {
        foreach (var (bone, off, head) in Places)
            if (Joint(rig, bone) is >= 0 and var joint && Effects?.Flame(head) is { } flame)
            {
                AddChild(flame);
                flame.TopLevel = true;
                _flames.Add((flame, joint, off));
            }
        foreach (string bone in Trailing)
            if (Joint(rig, bone) is >= 0 and var joint && Effects?.Tail(bone == Trailing[0]) is { } tail)
            {
                AddChild(tail);
                (tail.TopLevel, tail.Emitting) = (true, false);
                _tails.Add((tail, joint));
            }
    }

    internal override void Shows(uint what, Vector3 at)
    {
        if (what is >= Tells and < Told)
        {
            Learns(what, at);
            return;
        }
        if (GetParent() is { } world) Effects?.Show(world, what, at);
    }

    private void Learns(uint what, Vector3 at)
    {
        if (Afar == null) return;
        Learnt++;
        switch (what)
        {
            case TellsRight or TellsLeft:
                var from = Hand(what == TellsLeft);
                if (!(at - from).IsZeroApprox()) GetParent()?.AddChild(new TorchFire(this, from, (at - from).Normalized(), null, at));
                break;
            case TellsStream:
                if (!(at - Palms).IsZeroApprox()) Streams(Palms, (at - Palms).Normalized());
                break;
            case TellsCease: Ceases(); break;
            case TellsCharge: Charges(true); break;
            case TellsCalm: Charges(false); break;
            case TellsWhirl: Whirls(); break;
        }
    }

    private void Streams(Vector3 from, Vector3 way)
    {
        (_jetted, _jetWay) = (0f, way);
        if (_jet != null || Effects?.Jet() is not { } jet) return;
        AddChild(_jet = jet);
        jet.TopLevel = true;
        jet.GlobalPosition = from;
    }

    private void Ceases()
    {
        if (_jet is not { } jet) return;
        _jet = null;
        if (IsInstanceValid(jet))
        {
            jet.Emitting = false;
            (jet.Kept, jet.Left) = (false, 0.8f);
        }
        Tell(TellsCease, Middle);
    }

    private void Charges(bool on)
    {
        if (on == Charged) return;
        _glowed = 0f;
        for (int i = 0; i < 2; ++i)
        {
            if (on)
            {
                if ((_glows[i] = Effects?.Handful()) is not { } glow) continue;
                AddChild(glow);
                glow.TopLevel = true;
                continue;
            }
            if (_glows[i] is { } old && IsInstanceValid(old)) old.QueueFree();
            _glows[i] = null;
        }
        Tell(on ? TellsCharge : TellsCalm, Middle);
    }

    private void Whirls()
    {
        GetParent()?.AddChild(new TorchWhirl(this, SpinTo - SpinFrom, SpinWide - 1.2f));
        Tell(TellsWhirl, Middle);
    }

    private void Glimmers()
    {
        bool doused = Underwater || Health.Gone && Down;
        float speed = Velocity.Length();
        bool streaks = speed > Setoff && !doused;
        var back = speed > 1f ? -Velocity / speed : -Onward;
        foreach (var (flame, bone, off) in _flames)
        {
            if (!IsInstanceValid(flame)) continue;
            flame.Emitting = !doused && !streaks;
            var pose = Rig.GlobalTransform * Rig.GetBoneGlobalPose(bone);
            flame.GlobalPosition = pose.Origin + off.X * Rig.GlobalBasis.X + off.Y * Vector3.Up + off.Z * Rig.GlobalBasis.Z;
        }
        foreach (var (tail, bone) in _tails)
        {
            if (!IsInstanceValid(tail)) continue;
            tail.Emitting = streaks;
            tail.GlobalTransform = new Transform3D(Basis.LookingAt(back, MathF.Abs(back.Y) > 0.97f ? Onward : Up), At(bone));
        }
        if (_jet is { } jet && IsInstanceValid(jet)) jet.GlobalTransform = new Transform3D(Basis.LookingAt(_jetWay, MathF.Abs(_jetWay.Y) > 0.97f ? Onward : Up).Scaled(Vector3.One * jet.Size), Palms + _jetWay * 0.25f);
        for (int i = 0; i < 2; ++i)
            if (_glows[i] is { } glow && IsInstanceValid(glow)) glow.GlobalPosition = Hand(i == 0);
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        _glowed += dt;
        _jetted += dt;
        if (Charged && _glowed > 4f) Charges(false);
        if (_jet != null && _jetted > 0.6f) Ceases();
        Glimmers();
    }
}
