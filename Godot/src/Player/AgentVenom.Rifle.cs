using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;

namespace SpiderBrowser.Player;

public partial class AgentVenom
{
    private enum Fires { Bursts, Lobs, Snipes, Surges }

    private sealed record Weapon(Stance Stance, Fires Fires, string Family, string Art, string Noise, Gene Power, Gene Thrift, float Beat, float Reach, Color Tint, float Width, float Kick)
    {
        public MeshInstance3D? Body, Flare;
        public Vector3 Muzzle;
    }

    private const float Strolls = 5.2f, Lingers = 0.6f, Sighted = 45f, Zoomed = 72f, Thick = 0.16f, Spreads = 0.95f, Nears = 12f, Bends = 0.95f, Strides = 1.5f, Charges = 1.1f, Weakest = 0.18f;
    private static readonly float[] Lenses = [24f, 9f];
    private static bool s_sights;
    private readonly Weapon[] _weapons =
    [
        new(Stance.Rifle, Fires.Bursts, "agent_gun", "rifle", "agent_rifle", Gene.Power, Gene.Thrift, 0.145f, 75f, new Color(0.78f, 0.36f, 1f), 0.085f, 1f),
        new(Stance.Launcher, Fires.Lobs, "agent_lan", "launcher", "agent_launcher", Gene.LaunchPower, Gene.LaunchThrift, 0.95f, 48f, new Color(0.78f, 0.36f, 1f), 0.1f, 3f),
        new(Stance.Sniper, Fires.Snipes, "agent_sni", "sniper", "agent_sniper", Gene.SnipePower, Gene.SnipeThrift, 1.15f, 260f, new Color(0.86f, 0.5f, 1f), 0.13f, 4f),
        new(Stance.Pulse, Fires.Surges, "agent_pul", "pulse", "agent_pulse", Gene.PulsePower, Gene.PulseThrift, 0.45f, 75f, new Color(0.36f, 0.86f, 1f), 0.16f, 2f)
    ];
    private GunTwist? _twist;
    private Weapon? _shown;
    private Vector3 _aimedAt;
    private IMark? _mark;
    private bool _aims, _frees, _lt, _flicked, _onTarget, _pulled1;
    private float _raise, _cool, _sinceShot = 99f, _aimYaw, _aimPitch, _view, _grip, _flash, _dry, _kick, _scope, _surge = -1f;
    private float _wayYaw, _wayPitch, _asked;
    private int _lens;
    private MeshInstance3D? _orb;

    private Weapon? Held => _stance >= Stance.Rifle ? _weapons[_stance - Stance.Rifle] : null;
    private bool Gunning => _stance >= Stance.Rifle;
    private bool Armed => Gunning && !Burdened && !Rooted && Wall == Vector3.Zero;
    private static bool Captured => Input.MouseMode == Input.MouseModeEnum.Captured;
    private bool Scoped => _aims && s_sights && _stance == Stance.Sniper && Afar == null;
    private protected override bool Unseen => _scope > 0.5f;
    public bool Aims => _aims;
    public bool Hips => _frees;
    public int Rounds { get; private set; }
    public float Surge => MathF.Max(0f, _surge);
    internal (bool Shown, bool On, Vector3? Locked, float Dry, float Kick, float Scope, float Charge, float Zoom) Sights =>
        (_aims && Afar == null, _onTarget, _mark is { Around: true } mark ? mark.Place + Up * 0.2f : null, _dry, _kick, Unseen ? (_scope - 0.5f) * 2f : 0f, Surge, HeroCamera.Wide / Lenses[_lens]);

    private bool Owns(Stance stance) => Growth is not { } growth || stance switch
    {
        Stance.Launcher => growth.Level(Gene.Launcher) > 0, Stance.Sniper => growth.Level(Gene.Sniper) > 0, Stance.Pulse => growth.Level(Gene.Pulse) > 0, _ => true
    };

    internal void Issue(GameAssets assets)
    {
        if (Rig == null) return;
        var barrel = Vector3.Down;
        foreach (var weapon in _weapons)
        {
            if (GuestFigure.Prop(assets, $"res://characters/agent_venom/gun_{weapon.Art}.res", "AGENT_" + weapon.Art.ToUpperInvariant()) is not { } gun) continue;
            weapon.Muzzle = gun.GetMeta("muzzle").AsVector3();
            barrel = gun.GetMeta("barrel").AsVector3();
            weapon.Body = new MeshInstance3D { Name = weapon.Art, Mesh = gun, Visible = false };
            weapon.Flare = new MeshInstance3D { Name = "Flare", Mesh = gun.GetMeta("flare").As<Mesh>(), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            weapon.Body.AddChild(weapon.Flare);
            Rig.AddChild(weapon.Body);
        }
        _twist = new GunTwist { Name = "GunTwist", Barrel = barrel };
        Rig.AddChild(_twist);
        AddChild(_orb = Bolt.Ball());
        Rig.SkeletonUpdated += Grips;
    }

    private void Grips()
    {
        if (_shown?.Body is not { Visible: true } gun) return;
        Vector3 right = Rig.GetBoneGlobalPose(Rig.FindBone("r_hand")).Origin, left = Rig.GetBoneGlobalPose(Rig.FindBone("l_hand")).Origin;
        gun.Transform = new Transform3D(GunTwist.Held(right, left).Scaled(Vector3.One * MathF.Max(0.02f, _grip)), right);
    }

    private Vector3 Muzzle => _shown is { Body: { Visible: true } gun } weapon ? gun.GlobalTransform * weapon.Muzzle : Middle + Up * 0.4f + Level * 0.6f;
    private static Vector3 Look(float yaw, float pitch) => Vector3.Forward.Rotated(Vector3.Right, pitch).Rotated(Up, yaw);

    private void Aiming(float dt)
    {
        if (Afar != null) return;
        var weapon = Held;
        bool ready = Armed && Free && _wheel is not { Shown: true } && Health.Points > 0f;
        bool sights = ready && (Binds.Down(JoyAxis.TriggerLeft) || Captured && Input.IsMouseButtonPressed(MouseButton.Right));
        bool pulls = ready && (Captured && Input.IsMouseButtonPressed(MouseButton.Left) || Binds.Down(Key.Q) || Binds.Down(JoyButton.X) || sights && Binds.Down(JoyAxis.TriggerRight));
        bool fresh = pulls && !_pulled1;
        _pulled1 = pulls;
        (_sinceShot, _cool, _dry, _kick) = (pulls ? 0f : _sinceShot + dt, _cool - dt, MathF.Max(0f, _dry - dt), MathF.Max(0f, _kick - 5f * dt));
        bool aims = ready && sights;
        _frees = ready && !sights && (_sinceShot < Lingers || _surge >= 0f);
        if (aims && !_aims) (_aimYaw, _aimPitch) = (Yaw, Math.Clamp(Pitch * 0.45f, -0.6f, 0.6f));
        if (sights && !s_sights && _stance == Stance.Sniper && City?.Life?.InSight(Middle + Up * 0.4f, Look(_aimYaw, 0f), 120f) is { } prey) Sets(prey.Place + Up * 0.2f);
        (_aims, s_sights) = (aims, sights);
        bool open = Unseen;
        _scope = Mathf.MoveToward(_scope, Scoped ? 1f : 0f, dt / 0.24f);
        if (Unseen && !open) Sets(_aimedAt);
        if (_frees && weapon != null)
        {
            (_mark, _lt, _onTarget) = (null, false, false);
            Freely(weapon);
            Pulls(weapon, pulls, fresh, dt);
            return;
        }
        if (!aims || weapon == null)
        {
            (_mark, _lt, _onTarget, _surge) = (null, false, false, -1f);
            return;
        }
        Vector3 eye = Camera.GlobalPosition, look = Look(_aimYaw, _aimPitch);
        bool locks = weapon.Fires != Fires.Snipes;
        if (!locks) _mark = null;
        else if (!_lt || _mark is { } held && (!held.Around || !held.Alive || held.Place.DistanceTo(Middle) > Sighted * 1.3f)) _mark = City?.Life?.InSight(Middle + Up * 0.4f, look, Sighted);
        _lt = locks;
        if (_mark is { } mark)
        {
            (_aimedAt, _onTarget) = (mark.Place + Up * 0.2f, true);
            Switches(mark);
        }
        else
        {
            var far = eye + look * (weapon.Reach + 5f);
            var past = eye + look * MathF.Max(0f, (Middle - eye).Dot(look));
            if (Ray(past, far) is { } wall) far = wall.Position;
            var met = City?.Life?.Along(past, far, Unseen ? 0f : 0.12f);
            (_aimedAt, _onTarget) = (met ?? far, met != null);
        }
        if ((_aimedAt - Middle).Slide(Up) is var level && level.LengthSquared() > 0.04f) Facing = Turn(Level, level.Normalized(), Up, dt, 22f, 0.9999f);
        Pulls(weapon, pulls, fresh, dt);
    }

    private void Pulls(Weapon weapon, bool pulls, bool fresh, float dt)
    {
        if (weapon.Fires == Fires.Surges) Charging(weapon, pulls, dt);
        else
        {
            _asked = fresh ? 0.4f : _asked - dt;
            if ((_asked <= 0f && (!pulls || weapon.Fires == Fires.Snipes)) || _cool > 0f || _raise <= 0.55f) return;
            _asked = 0f;
            Shoots(weapon, 1f);
        }
    }

    private void Freely(Weapon weapon)
    {
        var chest = Middle + Up * 0.45f;
        (_aimYaw, _aimPitch) = (MathF.Atan2(-Level.X, -Level.Z), 0f);
        if (City?.Life?.InSight(chest, Level, Sighted) is { } mark && (mark.Place - chest).Slide(Up) is var gap && gap.Normalized().Dot(Level) > Spreads)
        {
            _aimedAt = mark.Place + Up * 0.2f;
            return;
        }
        var far = chest + Level * weapon.Reach;
        _aimedAt = Ray(chest, far)?.Position ?? far;
    }

    private void Sets(Vector3 goal)
    {
        var gap = goal - (GlobalPosition + Up * 1.65f);
        if (gap.Length() > 1.5f) (_aimYaw, _aimPitch) = (MathF.Atan2(-gap.X, -gap.Z), MathF.Atan2(gap.Y, gap.Slide(Up).Length()));
    }

    private void Charging(Weapon weapon, bool pulls, float dt)
    {
        if (pulls)
        {
            if (_surge < 0f)
            {
                if (_cool > 0f || _raise < 0.5f || !Pays(Of(weapon.Thrift) * 0.5f, false)) return;
                _surge = 0f;
            }
            _surge = MathF.Min(1f, _surge + dt / Charges);
            Sounds?.Hold("agent_charge", 0.45f + 0.75f * _surge, 0.7f + 0.9f * _surge);
            Pads.Shake(0.15f + 0.35f * _surge, 0.1f, 0.05f);
            return;
        }
        if (_surge < 0f) return;
        float full = _surge;
        _surge = -1f;
        if (full >= Weakest) Shoots(weapon, full);
    }

    private bool Pays(float cost, bool takes = true)
    {
        if (Health.Points > cost + 1f)
        {
            if (takes) Health.Set(Health.Points - cost);
            return true;
        }
        if (_dry <= 0f)
        {
            City?.Hud?.Play("FE_MNIBOX_TEXT_OUT");
            City?.Hud?.Say("TOO WEAK TO SHOOT! CONSUME SOMEONE WITH \"E\"", 3f);
        }
        (_dry, _cool) = (0.6f, 0.5f);
        return false;
    }

    private void Switches(IMark mark)
    {
        float push = Pads.Right.X;
        if (MathF.Abs(push) < 0.35f) _flicked = false;
        else if (!_flicked && MathF.Abs(push) > 0.7f)
        {
            _flicked = true;
            if (City?.Life?.Beside(Middle + Up * 0.4f, mark, push > 0f, Sighted) is not { } next) return;
            _mark = next;
            City?.Hud?.Play("FE_GENERIC_LRSCROLL");
        }
    }

    private void Shoots(Weapon weapon, float full)
    {
        if (!Pays(Of(weapon.Thrift) * Mathf.Lerp(0.5f, 1f, full))) return;
        _cool = weapon.Beat;
        ++Rounds;
        var from = Unseen ? Camera.GlobalPosition + Look(_aimYaw, _aimPitch) * 0.6f - Up * 0.12f : Muzzle;
        var way = (_aimedAt - from).Normalized();
        if (way.Dot(Level) < 0.1f) way = Look(_aimYaw, _aimPitch);
        float harm = Of(weapon.Power);
        switch (weapon.Fires)
        {
            case Fires.Lobs:
                Flash(AgentEffects.Shots, _aimedAt);
                City?.AddChild(new Grenade(this, from, Grenade.Cast(from, _aimedAt), harm));
                break;
            case Fires.Surges:
                Flash(AgentEffects.Shots, _aimedAt);
                City?.AddChild(new Bolt(this, from, way, _mark, full, harm * Mathf.Lerp(0.3f, 1f, full * full)));
                break;
            default: Pierces(weapon, from, way, harm); break;
        }
        _kick = MathF.Min(2.5f, weapon.Kick);
        if (_mark == null && _aims) (_aimPitch, _aimYaw) = (_aimPitch + 0.005f * weapon.Kick * (Unseen ? 0.35f : 1f), _aimYaw + (GD.Randf() - 0.5f) * 0.007f * (Unseen ? 0.4f : 1f));
        Pads.Shake(0.2f * weapon.Kick, 0.35f * weapon.Kick, 0.06f + 0.03f * weapon.Kick);
    }

    private void Pierces(Weapon weapon, Vector3 from, Vector3 way, float harm)
    {
        var end = from + way * weapon.Reach;
        bool blocked = false;
        if (Ray(Middle + Up * 0.4f, from) is { } near) (end, blocked) = (near.Position, true);
        else if (Ray(from, end) is { } wall) (end, blocked) = (wall.Position, true);
        bool struck = false;
        City?.BeginPropAttack();
        float length = from.DistanceTo(end) + (blocked ? 0.35f : 0f);
        for (float at = 0f; at < length && !struck; at += Strides)
        {
            Vector3 a = from + way * at, b = from + way * MathF.Min(at + Strides, length);
            if (City?.Strike(a, a, b, Thick, harm) != true) continue;
            struck = true;
            if (City.Life?.Swept is not { Count: > 0 } swept) continue;
            end = swept[0].At;
            Sounds?.Foley("ATTACK_IMPACT", swept[0].Surface, 0.7f);
        }
        Flash(AgentEffects.Shots, end);
        if (struck) Flash(weapon.Fires == Fires.Snipes ? AgentEffects.Smash : AgentEffects.Burst, end);
        else if (blocked) Flash(AgentEffects.Tread, end);
    }

    internal void Bursts(Vector3 at, float radius, float harm, uint look)
    {
        Flash(look, at);
        City?.Life?.Blasts(at, radius, harm);
        if (at.DistanceTo(Middle) < 14f) Shake(0.09f, 11f, 0.35f);
    }

    internal bool Bites(Vector3 from, Vector3 to, float radius, float harm)
    {
        City?.BeginPropAttack();
        return City?.Strike(from, from, to, radius, harm) == true;
    }

    internal Vector3? Meets(Vector3 from, Vector3 to, float spare) => City?.Life?.Along(from, to, spare) ?? Ray(from, to)?.Position;

    private void Fired(Vector3 at)
    {
        if (_weapons[Math.Max(0, _stance - Stance.Rifle)] is not { } weapon) return;
        if (Afar != null) (_aimedAt, _sinceShot) = (at, 0f);
        _flash = weapon.Fires == Fires.Bursts ? 0.055f : 0.085f;
        if (Afar == null) Sounds?.Play(weapon.Noise, 0.85f, 2);
        if (GetParent() is not { } world) return;
        var from = Unseen ? Camera.GlobalPosition + Look(_aimYaw, _aimPitch) * 1.2f - Up * 0.16f : Muzzle;
        if (weapon.Fires is Fires.Bursts or Fires.Snipes) world.AddChild(new Slug(from, at, new Streak(weapon.Tint, weapon.Width, 3.2f, weapon.Fires == Fires.Snipes ? 420f : 190f, 0f, weapon.Fires == Fires.Snipes ? 26f : 5f)));
        else if (Afar == null) return;
        else if (weapon.Fires == Fires.Lobs) world.AddChild(new Grenade(null, from, Grenade.Cast(from, at), 0f));
        else world.AddChild(new Bolt(null, from, (at - from).Normalized(), null, 0.7f, 0f, at));
    }

    private void Guns(float dt)
    {
        if (_twist is not { } twist) return;
        bool shown = Gunning && !Down && Wall == Vector3.Zero && (Afar != null ? _bound < 0f && !_hauls : !Burdened && !Rooted);
        if (Afar != null) (_sinceShot, _aims) = (_sinceShot + dt, shown && _sinceShot < Lingers);
        if (_grip <= 0f && _shown != Held)
        {
            if (_shown?.Body is { } old) old.Visible = false;
            _shown = Held;
        }
        bool swaps = _shown != Held;
        _grip = Mathf.MoveToward(_grip, shown && !swaps ? 1f : 0f, dt / (swaps ? 0.08f : 0.14f));
        _raise = Mathf.MoveToward(_raise, _aims || _frees ? 1f : 0f, dt / 0.13f);
        twist.Weight = _raise * _raise * (3f - 2f * _raise);
        var chest = Middle + Up * 0.45f;
        var way = _aimedAt - chest;
        if (_aims && Afar == null && _mark == null) way = Camera.GlobalPosition + Look(_aimYaw, _aimPitch) * MathF.Max(Nears, _aimedAt.DistanceTo(Camera.GlobalPosition)) - chest;
        if (way.LengthSquared() > 0.01f)
        {
            way = (Visual.GlobalBasis.Orthonormalized().Inverse() * way).Normalized();
            float yaw = Math.Clamp(MathF.Atan2(-way.X, -way.Z), -Bends, Bends), pitch = MathF.Asin(Math.Clamp(way.Y, -1f, 1f)), share = _raise <= 0.05f ? 1f : 1f - MathF.Exp(-20f * dt);
            (_wayYaw, _wayPitch) = (Mathf.Lerp(_wayYaw, yaw, share), Mathf.Lerp(_wayPitch, pitch, share));
            twist.Way = (Rig.GlobalBasis.Orthonormalized().Inverse() * (Visual.GlobalBasis.Orthonormalized() * Look(_wayYaw, _wayPitch + 0.022f * _kick))).Normalized();
        }
        _flash = MathF.Max(0f, _flash - dt);
        if (_orb is { } orb)
        {
            orb.Visible = _surge > 0f && _grip > 0.5f;
            if (orb.Visible) orb.GlobalTransform = new Transform3D(Basis.FromEuler(new Vector3(_clock * 9f, _clock * 7f, 0f)).Scaled(Vector3.One * (0.12f + 0.62f * _surge + 0.06f * MathF.Sin(_clock * 40f))), Muzzle);
        }
        if (_shown is not { Body: { } gun } weapon) return;
        gun.Visible = _grip > 0.02f;
        if (weapon.Flare is not { } flare) return;
        flare.Visible = _flash > 0f && gun.Visible;
        if (!flare.Visible) return;
        var turn = new Basis(twist.Barrel, GD.Randf() * Mathf.Tau).Scaled(Vector3.One * (1.3f + 0.8f * GD.Randf()));
        flare.Transform = new Transform3D(turn, weapon.Muzzle - turn * weapon.Muzzle);
    }

    public void Rezoom()
    {
        _lens = (_lens + 1) % Lenses.Length;
        City?.Hud?.Play("FE_GENERIC_LRSCROLL");
    }

    private protected override Transform3D Frames(Transform3D pose, float dt)
    {
        _view = Mathf.MoveToward(_view, _aims ? 1f : 0f, dt / (_aims ? 0.16f : 0.28f));
        float ease = _view * _view * (3f - 2f * _view), lens = Lenses[_lens];
        if (Afar == null) Camera.Fov = Unseen ? Mathf.Lerp(Zoomed * 0.6f, lens, (_scope - 0.5f) * 2f) : Mathf.Lerp(Mathf.Lerp(HeroCamera.Wide, Zoomed, ease), Zoomed * 0.6f, _scope * 2f);
        if (_view <= 0f) return pose;
        if (_aims)
        {
            float slow = Math.Clamp(Camera.Fov / Zoomed, 0.1f, 1f), fine = Mathf.Clamp(MouseSensitivity + Binds.Sensitivity - 50, 5, 100) * 0.00005f * slow;
            var look = Deaf || _wheel is { Open: true } ? Vector2.Zero : new Vector2(Pads.Right.X * 2.7f * slow * dt + Moused.X * fine, Pads.Right.Y * 1.8f * slow * dt + Moused.Y * fine);
            if (InvertCameraH != Binds.InvertX) look.X = -look.X;
            if (InvertCameraV != Binds.InvertY) look.Y = -look.Y;
            if (_mark is { } mark)
            {
                var gap = mark.Place + Up * 0.1f - Camera.GlobalPosition;
                float share = 1f - MathF.Exp(-11f * dt);
                _aimYaw = Mathf.LerpAngle(_aimYaw, MathF.Atan2(-gap.X, -gap.Z), share);
                _aimPitch = Mathf.Lerp(_aimPitch, MathF.Atan2(gap.Y, gap.Slide(Up).Length()), share);
            }
            else (_aimYaw, _aimPitch) = (_aimYaw - look.X, _aimPitch - look.Y);
            _aimPitch = Math.Clamp(_aimPitch, -1.05f, 1f);
            Eye.Turn(_aimYaw, MathF.Sin(-_aimPitch));
        }
        float sway = Unseen ? 0.0022f : 0f;
        var turned = new Basis(Up, _aimYaw + sway * MathF.Sin(_clock * 0.9f)) * new Basis(Vector3.Right, _aimPitch + sway * MathF.Sin(_clock * 1.7f));
        var pivot = GlobalPosition + Up * 1.6f;
        if (Unseen) return new Transform3D(turned, pivot + Up * 0.05f);
        var beside = pivot + turned.X * 0.62f + Up * 0.1f;
        if (Ray(pivot, beside + turned.X * 0.2f) is { } side) beside = side.Position - turned.X * 0.22f;
        var place = beside + turned.Z * Mathf.Lerp(2.2f, 0.4f, _scope * 2f);
        if (Ray(beside, place + turned.Z * 0.2f) is { } back) place = back.Position - turned.Z * 0.22f;
        return pose.InterpolateWith(new Transform3D(turned, place), ease);
    }

    private bool Trains(Vector3 direction, float dt)
    {
        if (!_aims || Afar != null || !IsOnFloor() || Velocity.Y > 0f || Rooted) return false;
        Velocity = Velocity.Slide(Up).MoveToward(direction.Slide(Up).LimitLength() * (Scoped ? 0.4f * Strolls : Strolls), 45f * dt) - Up * 0.7f;
        return true;
    }

    private string Drills(string state, bool floor)
    {
        if (Held is not { Family: var family } weapon || Burdened || Rooted || Wall != Vector3.Zero) return state;
        if (_aims)
        {
            if (ActionTime is > 0f and < 100f) ActionTime = 0f;
            if (!floor) return family + "air";
            var flat = Velocity.Slide(Up);
            if (flat.Length() < 0.7f) return weapon.Fires == Fires.Bursts ? family + (_sinceShot < 0.18f ? "fire" : "aim") : family + (_cool > weapon.Beat - 0.38f ? "fire" : "aim");
            var way = flat.Normalized();
            float ahead = way.Dot(Level), aside = way.Dot(Level.Cross(Up));
            return family + (MathF.Abs(ahead) >= MathF.Abs(aside) * 0.95f ? ahead > 0f ? "f" : "b" : aside > 0f ? "r" : "l");
        }
        if (_frees)
        {
            if (ActionTime is > 0f and < 100f) ActionTime = 0f;
            if (!floor) return family + "air";
            float pace = Velocity.Slide(Up).Length();
            if (pace < 0.7f) return family + ((weapon.Fires == Fires.Bursts ? _sinceShot < 0.18f : _cool > weapon.Beat - 0.38f) ? "fire" : "aim");
            return family + (pace > RunSpeed + 2.5f ? "sprintfire" : pace > 4.5f ? "runfire" : "walkfire");
        }
        return state switch
        {
            "RUN" => family + "run", "Walk" => family + "walk", AgentData.Sprint => family + "sprint", "idle" or "Idle_No_Blend" or "Fidget1" or "Fidget2" => family + "stand", _ => state
        };
    }
}
