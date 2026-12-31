using Godot;
using SpiderBrowser.Models;

namespace SpiderBrowser.Player;

public partial class Shocker
{
    private const uint Tells = 560, TellsFires = 560, TellsOverloads = 561, TellsGathers = 562, TellsBursts = 563, TellsDrops = 564, TellsWave = 565, TellsBig = 566, TellsShove = 567, Told = 568;
    private const float Longest = 6f;
    private float _glowed;

    public int Learnt { get; private set; }

    private void Tell(uint what, Vector3 at)
    {
        if (what == TellsShove) Muzzles(at);
        if (Afar == null) City?.Life?.Flash(Impacts, what, at);
    }

    private void Muzzles(Vector3 goal)
    {
        if (GetParent() is { } world) Effects?.Muzzle(world, Palms, goal, 0.8f);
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
        ++Learnt;
        switch (what)
        {
            case TellsFires: (_act, _actTime) = (Act.Fires, 0f); break;
            case TellsOverloads or TellsGathers:
                (_act, _actTime) = (what == TellsOverloads ? Act.Overloads : Act.Gathers, 0f);
                Glow(true);
                break;
            case TellsBursts:
                (_act, _actTime) = (Act.Bursts, 0f);
                Glow(false);
                break;
            case TellsDrops:
                _act = Act.None;
                Glow(false);
                break;
            case TellsWave or TellsBig:
                Glow(false);
                if (GetParent() is { } world) world.AddChild(new ShockWave(this, Palms, at, what == TellsBig, ghost: true));
                break;
            case TellsShove: Muzzles(at); break;
        }
    }

    private void Glow(bool on)
    {
        if (on == Glowing) return;
        _glowed = 0f;
        for (int i = 0; i < 2; ++i)
        {
            if (!on)
            {
                if (_glows[i] is { } old && IsInstanceValid(old)) old.QueueFree();
                _glows[i] = null;
                continue;
            }
            if (Effects?.Charge() is not { } glow) continue;
            AddChild(_glows[i] = glow);
            glow.TopLevel = true;
            glow.GlobalPosition = Palm(i);
        }
    }

    private void Glimmers()
    {
        for (int i = 0; i < 2; ++i)
            if (_glows[i] is { } glow && IsInstanceValid(glow)) glow.GlobalPosition = Palm(i);
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        _actTime += dt;
        _glowed += dt;
        if (Doing.TryGetValue(_act, out var doing) && _actTime > doing.Lasts) _act = Act.None;
        if (Glowing && _glowed > Longest) Glow(false);
        Glimmers();
    }
}
