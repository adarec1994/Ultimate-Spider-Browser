using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

internal sealed record Skill(string Name, string Art, Func<bool> On, Action Use, Func<bool>? Ready = null)
{
    private Texture2D? _icon;
    internal Texture2D? Icon => _icon ??= ResourceLoader.Exists(Art) ? GD.Load<Texture2D>(Art) : null;
    internal bool Allowed => Ready?.Invoke() != false;
}

internal sealed class SkillWheel(IReadOnlyList<Skill> skills, Action swaps, Action? core = null)
{
    internal const int Least = 6;
    private const float Tap = 0.2f, Deaf = 0.35f, Mouse = 0.009f;
    private Vector2 _mouse;
    private bool _chose;

    internal IReadOnlyList<Skill> Skills => skills;
    internal int Slots => Math.Max(Least, skills.Count);
    internal bool Open { get; private set; }
    internal float Time { get; private set; }
    internal int Aimed { get; private set; } = -1;
    internal Skill? Chosen => Aimed >= 0 && Aimed < skills.Count ? skills[Aimed] : null;
    internal bool Shown => Open && Time > 0.09f;
    internal event Action<string>? Sounds;

    internal static float Angle(int slot, int slots) => -Mathf.Pi / 2f + slot * Mathf.Tau / slots;

    internal void Begin()
    {
        if (Open) return;
        (Open, Time, Aimed, _mouse, _chose) = (true, 0f, -1, Vector2.Zero, false);
    }

    internal void Move(Vector2 by) => _mouse = (_mouse + by * Mouse).LimitLength(1f);

    internal void Advance(float dt)
    {
        if (!Open) return;
        bool before = Shown;
        Time += dt;
        if (Shown && !before) Sounds?.Invoke("FE_MNIBOX_TEXT_IN");
        var way = Pads.Right.Length() > Deaf ? Pads.Right : _mouse;
        if (way.Length() < Deaf) return;
        int slot = Mathf.PosMod(Mathf.RoundToInt((way.Angle() + Mathf.Pi / 2f) / Mathf.Tau * Slots), Slots);
        if (slot == Aimed) return;
        (Aimed, _chose) = (slot, true);
        if (Shown) Sounds?.Invoke("FE_GENERIC_LRSCROLL");
    }

    internal void End()
    {
        if (!Open) return;
        bool shown = Shown;
        Open = false;
        if (!_chose && Time < Tap)
        {
            swaps();
            return;
        }
        int slot = _chose ? Aimed : -1;
        if (slot < 0 || slot >= skills.Count || !skills[slot].Allowed)
        {
            if (shown) Sounds?.Invoke("FE_MNIBOX_TEXT_OUT");
            return;
        }
        skills[slot].Use();
    }

    internal bool Cored => core != null;

    internal void Enter()
    {
        if (!Open || core == null) return;
        Open = false;
        core();
    }

    internal void Drop() => Open = false;
}
