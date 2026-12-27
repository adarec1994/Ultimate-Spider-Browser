using Godot;
using SpiderBrowser.Combat;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class AgentVenom
{
    private const float Rushing = 12.5f, Grows = 0.32f, Reminds = 2f;
    private static readonly string[] Limbs = ["l_hand", "r_hand", "l_foot", "r_foot"];
    private readonly Past[] _limbs = [.. Limbs.Select(_ => new Past(16))];
    private readonly Wake[] _wakes = new Wake[Limbs.Length];
    private enum Stance { Fists, Brute, Tendril, Rifle, Launcher, Sniper, Pulse }
    private const string Art = "res://characters/agent_venom/skill_";
    private IReadOnlyList<Attack>[] _arsenal = [[], [], [], [], [], [], []];
    private Stance _stance, _former = Stance.Brute;
    private SkillWheel? _wheel;
    private bool _eases, _hauls;
    private bool _brute => _stance == Stance.Brute;
    private float _clasped, _swollen, _streams, _trails, _darts, _clock, _glow, _glows = 1f, _told, _bound = -1f, _eaten = -1f, _puffs, _peers;
    private Vector3 _meal;

    internal AgentEffects? Effects { get; set; }
    internal override SkillWheel? Wheel => _wheel;
    public bool Brute => _brute;
    public string[] SkillNames => [.. (_wheel?.Skills ?? []).Select(s => s.Name)];
    private protected override IEnumerable<Attack> Arsenal => _arsenal.SelectMany(a => a);

    public string Wields => _stance.ToString();

    internal void Equip(params IReadOnlyList<Attack>[] arsenal) => (Repertoire, _arsenal, _born) = (arsenal[0], arsenal, arsenal);

    private void Outfits()
    {
        for (int i = 0; i < _wakes.Length; ++i)
        {
            _wakes[i] = Wake.Of("Wake" + i, Effects?.Trail);
            AddChild(_wakes[i]);
        }
        Skill Wielding(Stance stance, string name) => new(name, $"{Art}{name.ToLowerInvariant()}.res", () => _stance == stance, () => Wield(stance), () => Owns(stance));
        _wheel = new SkillWheel([Wielding(Stance.Fists, "FISTS"), Wielding(Stance.Brute, "BRUTE"), Wielding(Stance.Tendril, "TENDRIL"), Wielding(Stance.Rifle, "RIFLE"),
            Wielding(Stance.Launcher, "LAUNCHER"), Wielding(Stance.Sniper, "SNIPER"), Wielding(Stance.Pulse, "PULSE")], () => Wield(_former), () => City?.Hud?.Grow(this));
    }

    private static uint Sign(Stance stance) => stance switch { Stance.Brute => AgentEffects.Swells, Stance.Tendril => AgentEffects.Unfurls, Stance.Fists => AgentEffects.Shrinks, _ => AgentEffects.Loads + (uint)(stance - Stance.Rifle) };

    private void Wield(Stance stance)
    {
        if (Down || stance == _stance || !Owns(stance)) return;
        Desist();
        (_former, _stance, _told) = (_stance, stance, 0f);
        Repertoire = _arsenal[(int)stance];
        Flash(Sign(stance), Middle);
        Sounds?.Play(stance == Stance.Fists ? "tentacle_quick" : "tentacle_large", 1f);
        if (_brute) Sounds?.Say("roar", "INTERRUPT_LEQUAL", "LOW");
        Input.StartJoyVibration(0, 0.4f, 0.6f, 0.2f);
    }

    private void Choose(bool pressed)
    {
        if (_wheel is not { } wheel) return;
        if (!pressed) wheel.End();
        else if (Free) wheel.Begin();
    }

    private void Shuts()
    {
        _wheel?.Drop();
        if (_eases) Models.HitStop.Ease = 1.0;
        _eases = false;
    }

    private void Chooses(float dt)
    {
        if (_wheel is not { } wheel) return;
        if (wheel.Open && (!Free || Frontend.ChatBox.Writes)) wheel.Drop();
        wheel.Advance(dt / (float)Math.Max(0.05, Engine.TimeScale));
        bool eases = wheel.Shown && City?.PartnerShown != true;
        if (eases != _eases) City?.Ease((_eases = eases) ? 0.3 : 1.0);
    }

    private void Flash(uint what, Vector3 at) => City?.Life?.Flash(Impacts, what, at);

    internal override void Shows(uint what, Vector3 at)
    {
        switch (what)
        {
            case AgentEffects.Dash: (_glow, _glows, _darts) = (0.42f, 0.42f, 0.42f); return;
            case AgentEffects.Bound or AgentEffects.Hop: (_glow, _glows) = what == AgentEffects.Bound ? (0.5f, 0.5f) : (0.22f, 0.3f); break;
            case AgentEffects.Swells or AgentEffects.Shrinks or AgentEffects.Unfurls or >= AgentEffects.Loads and < AgentEffects.Loads + 4:
                if (Afar != null) (_stance, _peers) = (what == AgentEffects.Swells ? Stance.Brute : what == AgentEffects.Unfurls ? Stance.Tendril : what >= AgentEffects.Loads ? Stance.Rifle + (int)(what - AgentEffects.Loads) : Stance.Fists, Reminds * 3f);
                return;
            case >= AgentEffects.Lashes and < AgentEffects.Lashes + 2 * AgentEffects.Orders:
                int order = (int)(what - AgentEffects.Lashes);
                if (Afar != null) (_lash, _swing, _reach) = (0f, order % 2, Evolution.Traits[(int)Gene.Tendril].Values[order / 2]);
                return;
            case AgentEffects.Shots: Fired(at); return;
            case AgentEffects.Booms:
                if (Afar == null) Sounds?.Play("agent_boom", 1f, 3);
                City?.Life?.Boom(at);
                return;
            case AgentEffects.Zaps: GetParent()?.AddChild(new Pop(at)); break;
            case AgentEffects.Hooks:
                if (Afar != null) (_hook, _hooked, _lash) = (0f, at, -1f);
                return;
            case AgentEffects.Holds: (_bound, _eaten) = (0f, -1f); return;
            case AgentEffects.Heave: _hauls = true; break;
            case AgentEffects.Frees: (_bound, _eaten, _hauls) = (-1f, -1f, false); return;
            case AgentEffects.Eats: (_bound, _eaten, _meal) = (-1f, 0f, at); return;
        }
        if (GetParent() is { } world) Effects?.Show(world, what, at);
    }

    private protected override void Shocks(Attack attack, Vector3 at)
    {
        base.Shocks(attack, at);
        if (attack.Name.StartsWith("Brute", StringComparison.Ordinal)) Flash(attack.Name == "Brute_5" ? AgentEffects.Finish : AgentEffects.Smash, at);
        else if (attack.Name == "Claw_3") Flash(AgentEffects.Burst, at);
    }

    private Vector3 Foot => GlobalPosition + Up * 0.05f;

    private void Looks(float dt)
    {
        _clock += dt;
        if (Rig == null || _tendrils is not { } tendrils) return;
        bool based = Grounded || Wall != Vector3.Zero, rushes = based && Velocity.Length() > Rushing || _glow > 0f;
        _glow = MathF.Max(0f, _glow - dt);
        _streams = Mathf.MoveToward(_streams, rushes && !Down ? 1f : 0f, dt / (rushes ? 0.12f : 0.25f));
        _trails = Mathf.MoveToward(_trails, (_darts -= dt) > 0f && !Grounded && Wall == Vector3.Zero ? 1f : 0f, dt / 0.12f);
        tendrils.Stream(_trails, 1.9f, _clock);
        for (int i = 0; i < _wakes.Length; ++i)
        {
            var bone = Rig.GlobalTransform * Rig.GetBoneGlobalPose(Rig.FindBone(Limbs[i]));
            _limbs[i].Note(bone.Origin);
            float strength = MathF.Max(_glow / _glows, 0.3f * _streams) * 0.9f;
            if (_wakes[i] is { } wake) wake.Lay(_limbs[i], (GetViewport()?.GetCamera3D()?.GlobalPosition - bone.Origin ?? Up).Normalized(), _glow > 0f ? 0.5f : 0.34f, _glow > 0f ? 2.8f : 1.3f, strength);
        }
        Puffs(dt, based);
        if (_stance != Stance.Fists)
        {
            if (Afar != null && (_peers -= dt) < 0f) _stance = Stance.Fists;
            else if (Afar == null && (_told -= dt) < 0f)
            {
                _told = Reminds;
                Flash(Sign(_stance), Middle);
            }
        }
        _swollen = Mathf.MoveToward(_swollen, _brute && !Down ? 1f : 0f, dt / Grows);
        float grown = _swollen * _swollen * (3f - 2f * _swollen);
        if (_swollen > 0.02f) tendrils.Swell(grown, _clock);
        else tendrils.Bare();
        _clasped = Mathf.MoveToward(_clasped, _hauls && !Down ? 1f : 0f, dt / (_hauls ? 0.45f : 0.12f));
        tendrils.Clasp(_clasped, _clock, Level);
        Whips(dt);
        Guns(dt);
    }

    private void Puffs(float dt, bool based)
    {
        if (!based || Velocity.Length() < Rushing || GetParent() is not { } world)
        {
            _puffs = 0.05f;
            return;
        }
        if ((_puffs -= dt) > 0f) return;
        _puffs = 0.21f;
        var foot = Rig.GlobalTransform * Rig.GetBoneGlobalPose(Rig.FindBone(((int)(_clock * 6f) & 1) == 0 ? "l_foot" : "r_foot"));
        Effects?.Show(world, AgentEffects.Tread, foot.Origin);
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        Looks(dt);
        if (_tendrils is not { } tendrils) return;
        if (_bound >= 0f)
        {
            _bound += dt;
            tendrils.Bind(HeldAt() is var held ? held.Origin + held.Basis.Y * 0.5f : Middle, _bound, Math.Clamp(_bound / 0.3f, 0f, 1f));
        }
        else if (_eaten is >= 0f and < 1.42f)
        {
            _eaten += dt;
            tendrils.Absorb(_meal, Middle + Up * 0.45f, _eaten);
        }
        else tendrils.Clear();
    }
}
