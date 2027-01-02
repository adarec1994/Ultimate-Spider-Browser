using Godot;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class Electro
{
    private const uint Tells = 520, TellsRight = 520, TellsLeft = 521, TellsZap = 522, TellsLink = 523, TellsLinked = 524, TellsSuited = 525, TellsBare = 526, TellsGlow = 527, TellsDark = 528, TellsDrains = 529, TellsFull = 530, TellsComes = 531, Told = 532;
    private const float Reminds = 3f, Longest = 5f;
    private Vector3 _linked;
    private float _reminds, _glowed, _drained;

    public bool Glowing => _glows[0] != null || _glows[1] != null;
    public bool Feeding => _feeds != null;
    public int Learnt { get; private set; }

    internal void Flash(uint what, Vector3 at) => City?.Life?.Flash(Impacts, what, at);

    private void Tell(uint what, Vector3 at)
    {
        if (Afar == null) Flash(what, at);
    }

    internal override void Shows(uint what, Vector3 at)
    {
        if (what is >= Shown and < ClassicLast)
        {
            if (Afar != null) ClassicLearns(what, at);
            return;
        }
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
                bool left = what == TellsLeft;
                Arcs(() => Hand(left), () => at, 0.14f);
                break;
            case TellsZap:
                Arcs(() => Hand(false), () => at, 0.2f, 0.8f);
                Arcs(() => Hand(true), () => at, 0.2f, 0.8f);
                break;
            case TellsLink: _linked = at; break;
            case TellsLinked:
                var start = _linked;
                Arcs(() => start, () => at, 0.2f, 0.7f);
                break;
            case TellsSuited: Wears(false); break;
            case TellsBare: Wears(true); break;
            case TellsGlow: Glow(true); break;
            case TellsDark: Glow(false); break;
            case TellsDrains:
                Drinkers();
                _drained = 0f;
                if (at.DistanceTo(Middle) < 1.5f) break;
                Arcs(() => at, () => Hand(true), DrainOften, 0.9f);
                Arcs(() => at, () => Hand(false), DrainOften, 0.9f);
                break;
            case TellsFull: Starves(); break;
        }
    }

    private void Glow(bool on)
    {
        if (Classic && on || on == Glowing) return;
        _glowed = 0f;
        for (int i = 0; i < 2; ++i)
        {
            if (on)
            {
                if ((_glows[i] = Effects?.Glow(_bare)) is not { } glow) continue;
                AddChild(glow);
                glow.TopLevel = true;
                continue;
            }
            if (_glows[i] is { } old && IsInstanceValid(old)) old.QueueFree();
            _glows[i] = null;
        }
        Tell(on ? TellsGlow : TellsDark, Middle);
    }

    private void Drinkers()
    {
        if (_feeds != null || (_feeds = Effects?.Feeds()) is not { } feeds) return;
        AddChild(feeds);
        feeds.TopLevel = true;
    }

    private void Starves()
    {
        if (_feeds is { } feeds && IsInstanceValid(feeds)) feeds.QueueFree();
        _feeds = null;
    }

    private void Clouds(bool on)
    {
        if (on == (_cloud != null)) return;
        if (!on)
        {
            foreach (var old in new[] { _cloud, _trail })
                if (old != null && IsInstanceValid(old)) old.QueueFree();
            _cloud = _trail = null;
            return;
        }
        if ((_cloud = Effects?.Cloud(_bare)) is not { } cloud) return;
        Visual.AddChild(cloud);
        cloud.Position = Vector3.Down * 1.2f;
        if (!_bare || (_trail = Effects?.Trail()) is not { } trail) return;
        trail.Emitting = false;
        Visual.AddChild(trail);
    }

    private void Glimmers()
    {
        if (Classic)
        {
            ClassicGlimmers();
            return;
        }
        Clouds(!Stricken && !Down && (_bare || !Grounded));
        if (_trail is { } trail && IsInstanceValid(trail)) trail.Emitting = _fast || Afar != null && Velocity.Length() > Setoff;
        for (int i = 0; i < 2; ++i)
            if (_glows[i] is { } glow && IsInstanceValid(glow)) glow.GlobalPosition = Hand(i == 0);
        if (_feeds is { } feeds && IsInstanceValid(feeds)) feeds.GlobalTransform = new Transform3D(Basis.LookingAt(-Onward, Up), (Hand(true) + Hand(false)) * 0.5f);
        if (Afar != null || !_bare) return;
        _reminds += 1f / Engine.PhysicsTicksPerSecond;
        if (_reminds < Reminds) return;
        _reminds = 0f;
        Tell(TellsBare, Middle);
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        _glowed += dt;
        _drained += dt;
        if (Classic && _heft > 0f && (_heft -= dt) <= 0f) Hands(false);
        if (Glowing && _glowed > Longest) Glow(false);
        if (Feeding && _drained > 1.5f) Starves();
        Glimmers();
    }
}
