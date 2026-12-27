using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

public partial class AgentVenom
{
    private const float Lunge = 6.5f, Close = 1.25f;
    private IMark? _quarry;
    private const float Hooked = 0.24f, Reeled = 0.5f, Caught = 0.82f, Casts = 14f;
    private float _lash = -1f, _hook = -1f, _wrap;
    private Vector3 _hooked;
    private int _swing, _landed;

    private protected override void Starts(Attack attack)
    {
        base.Starts(attack);
        if (attack.Name.StartsWith("Lash_", StringComparison.Ordinal)) 
        {
            (_lash, _swing, _landed) = (0f, attack.Name[^1] - '1', 0);
            Flash(AgentEffects.Lashes + (uint)(_swing + 2 * (Growth?.Level(Gene.Tendril) ?? 0)), Middle);
        }
        _quarry = (attack.Name.StartsWith("Claw", StringComparison.Ordinal) || attack.Name.StartsWith("Brute", StringComparison.Ordinal)) && City?.Life?.Seek(Middle, Pushed is var push && push != Vector3.Zero ? push.Normalized() : Level, false) is ({ Around: true } mark, <= Traffic.CityLife.Targeted)
            && (mark.Place - Middle).Slide(Up).Length() < Lunge ? mark : null;
    }

    private protected override void Runs(Attack attack, float before, float now, bool landed)
    {
        base.Runs(attack, before, now, landed);
        if (_lash >= 0f) _lash = now;
        if (_quarry is not { Around: true } foe) return;
        float lands = Hits(Assaulting), left = lands - before;
        if (left <= 0f)
        {
            _quarry = null;
            return;
        }
        var gap = (foe.Place - Middle).Slide(Up);
        if (gap.LengthSquared() < 0.01f) return;
        var way = gap.Normalized();
        Facing = Turn(Level, way, Up, now - before, 14f, 0.9999f);
        float spare = Motion.Path(Assaulting) is { } path ? path.Between(before, lands).Step.Z : 0f, lack = gap.Length() - Close - spare;
        MoveAndCollide(way * Math.Clamp(lack * (now - before) / MathF.Max(left, now - before), -8f * (now - before), 16f * (now - before)));
    }

    private protected override void Ends(Attack attack)
    {
        base.Ends(attack);
        _lash = -1f;
        _tendrils?.Rests();
    }

    private void Whips(float dt)
    {
        if (_tendrils is not { } tendrils) return;
        bool wields = _stance == Stance.Tendril && !Down;
        _wrap = Mathf.MoveToward(_wrap, wields ? 1f : 0f, dt / (wields ? 0.35f : 0.15f));
        if (_wrap <= 0f)
        {
            tendrils.Slack();
            return;
        }
        if (_hook >= 0f)
        {
            Casting(tendrils);
            _hook = _hook > Caught ? -1f : _hook + dt;
        }
        else if (_lash >= 0f)
        {
            Lashes(tendrils);
            if (Afar != null) _lash = _lash > 2f ? -1f : _lash + dt;
        }
        tendrils.Winds(_wrap, dt, _clock);
    }

    private void Casting(Tendrils tendrils)
    {
        var palm = tendrils.Palm(true);
        float thrown = Math.Clamp((_hook - 0.1f) / (Hooked - 0.1f), 0f, 1f), reeled = Math.Clamp((_hook - Reeled) / (Caught - Reeled), 0f, 1f);
        var end = Afar == null ? _hooked : _hooked.Lerp(palm, reeled * reeled);
        tendrils.Cast(palm.Lerp(end, thrown * thrown * (3f - 2f * thrown)), thrown, _hook < Hooked ? 1f - thrown : 0f, _hooks ? Math.Clamp((_hook - Hooked) / 0.12f, 0f, 1f) : 0f, _clock, 1f - Math.Clamp((_hook - Caught + 0.1f) / 0.1f, 0f, 1f));
    }

    private bool _hooks;

    private void Hooks()
    {
        if (!Allows("grab") || !Free || Rooted || Burdened || !IsOnFloor() || Wall != Vector3.Zero || City?.Life is not { } life) return;
        var way = Pushed is var push && push != Vector3.Zero ? push.Normalized() : Level;
        var (mark, zone) = life.Seek(Middle, way, false);
        IPrey? prey = zone <= 2 ? mark as IPrey : null;
        if (!Reachable(prey)) prey = life.Passer(Middle, way) is ({ } passer, <= 2) ? passer as IPrey : null;
        if (!Reachable(prey)) prey = null;
        float run = Velocity.Slide(Up).Length();
        Desist();
        Begin(Deed.Hook, "agent_whipgrab");
        (_prey, _reached, _hook, _hooks, _lash) = (null, prey, 0f, false, -1f);
        _drive = way.Slide(Up).Normalized() * (run * 0.7f);
        if (prey != null) Facing = Toward(prey) is var to && to != Vector3.Zero ? to : Facing;
        else Facing = way.Slide(Up).Normalized();
        _hooked = prey != null ? Place(prey) + Up * 0.25f : Middle + Level * (Casts * _reach * 0.75f);
        if (prey == null && Ray(Middle, _hooked, Models.BoxWorld.Solid) is { } wall) _hooked = wall.Position;
        Flash(AgentEffects.Hooks, _hooked);
    }

    private bool Reachable(IPrey? prey) => prey is { Graspable: true } && Apart(prey) < Casts * _reach && Ray(Middle, Place(prey) + Up * 0.3f, Models.BoxWorld.Solid) == null;

    private void Reels()
    {
        _drive = _drive.MoveToward(Vector3.Zero, 38f * (float)GetPhysicsProcessDeltaTime());
        if (!_acted && _reached is { } sought)
        {
            if (Toward(sought) is var way && way != Vector3.Zero) Facing = way;
            _hooked = Place(sought) + Up * 0.25f;
        }
        if (!_acted && _deedTime >= Hooked)
        {
            _acted = true;
            if (_reached is not { } found || !Reachable(found))
            {
                _reached = null;
                City?.Strike(Middle, Middle, _hooked, 0.5f, 12f);
                return;
            }
            var caught = City?.Life?.Grasp(found) ?? found;
            (_prey, _reached, _holding, _hooks) = (caught, null, 0f, true);
            _was = new Transform3D(Basis.LookingAt(-Level, Up), Place(caught));
            caught.Seize(caught.Real is Walker ? "runscream" : "feed_loop", _was);
            City?.Life?.Cry(caught, "thug_hit");
            if (caught.Real is Traffic.Walker) City?.Life?.Jolt();
            Sounds?.Play("impact", 1f);
            Flash(AgentEffects.Burst, Place(caught));
            Input.StartJoyVibration(0, 0.4f, 0.6f, 0.15f);
        }
        if (_prey is not { } prey) return;
        if (!prey.Active || !prey.Fed)
        {
            LetGo();
            return;
        }
        float share = Math.Clamp((_deedTime - Reeled) / (Caught - Reeled), 0f, 1f);
        var goal = HeldAt();
        var at = _was.InterpolateWith(goal, share * share * (2f - share));
        at.Origin += Up * (0.09f * _was.Origin.DistanceTo(goal.Origin) * MathF.Sin(share * Mathf.Pi));
        prey.Carry(at);
        _hooked = at.Origin + Up * 0.25f;
        if (share < 1f) return;
        (_deed, _was, _holding, _hooks) = (Deed.Grab, goal, 0.1f, false);
        Flash(AgentEffects.Holds, goal.Origin);
        Input.StartJoyVibration(0, 0.5f, 0.7f, 0.14f);
        City?.Hud?.Say("\"E\" CONSUME     \"F\" THROW - HOLD TO CHARGE", 3f);
    }

    private void Lashes(Tendrils tendrils)
    {
        var arc = AgentData.Arcs[_swing];
        float share = (_lash - arc.From) / (arc.To - arc.From);
        if (share is < 0f or > 1f)
        {
            tendrils.Rests();
            if (share > 1f && Afar != null) _lash = -1f;
            return;
        }
        var ahead = Level;
        var centre = GlobalPosition + Up * 1.25f;
        tendrils.Lash(arc.Right, arc, centre, new Basis(ahead.Cross(Up), Up, -ahead), share, _reach);
        if (share is < 0.15f or > 0.85f || Afar != null || CurrentAttack is not { } attack || City is not { } city) return;
        for (int i = 1; i < tendrils.Path.Length; ++i)
        {
            if (!city.Strike(centre, tendrils.Path[i - 1], tendrils.Path[i], attack.Radius, attack.Damage)) continue;
            foreach (var (surface, at) in city.Life?.Swept ?? [])
            {
                if (++_landed > 3) break;
                if (_landed == 1) Sounds?.Play("impact", 1f);
                Sounds?.Foley("ATTACK_IMPACT", surface, 1f);
                Flash(_landed == 1 ? AgentEffects.Smash : AgentEffects.Burst, at);
            }
        }
    }
}
