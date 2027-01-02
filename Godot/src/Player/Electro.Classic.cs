using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Electro
{
    private enum Deed { None, Combo, Stream, Ground, Charge, Burst, Lance, Dash, Slide, Storm, Drain, Slam, Dodge, Lands }

    private const uint Shown = 650, ShownLast = 675, TellsBeam = 680, TellsBeamEnd = 681, TellsHands = 682, TellsCalm = 683, TellsOrb = 684, ClassicLast = 690;
    private const float Spring = 11.5f, Falls = 27f, Deepest = 52f, Airborne = 0.2f, Tapped = 0.24f, Bolting = 46f, Sated = 14f, Chase = 24f;
    private static readonly string[] Sights = ["slash1", "slash2", "strike1", "strike2", "strike3", "thunder1", "thunder2", "thunder3", "grand", "hit1", "hit2", "blast", "flash", "swirl", "puff", "swish", "dust", "field"];

    private readonly Dictionary<string, StormFx> _kept = [];
    private readonly List<StormOrb> _orbs = [];
    private readonly List<Vector3> _marks = [];
    private (Mesh Mesh, Skin? Skin, Material? Paint)? _plain;
    private Deed _deed;
    private string _part = "", _says = "";
    private float _spent, _partTime, _aloft, _heft, _tide, _lull, _lance, _still, _landed;
    private int _blow, _struckParts, _rise;
    private bool _heavy, _wantsBlow, _leapt, _drops, _hovers2;
    private Vector3 _beamFrom;

    public bool Classic { get; private set; }
    public string Deeds => _deed.ToString();
    public int Orbs => _orbs.Count(o => IsInstanceValid(o));
    public int Storms { get; private set; }
    private bool Occupied => _deed is not (Deed.None or Deed.Lands);
    private bool Hovering => Classic && _hovers2;

    internal override void Clothe(GameAssets assets, HeroCostume suit)
    {
        var part = GetNode<MeshInstance3D>("Visual/Skeleton3D/Geometry");
        _plain ??= (part.Mesh, part.Skin, part.MaterialOverride);
        bool classic = suit.Figure.Length > 0 && ClassicData.Ready;
        if (classic == Classic && Dressed) return;
        Ends();
        if (_act != Act.None) Leaves();
        if (!classic) Classic = false;
        Wears(false);
        Dressed = true;
        if (classic)
        {
            Clouds(false);
            part.MaterialOverride = null;
            GuestFigure.Dress(assets, GetNode<Skeleton3D>("Visual/Skeleton3D"), suit.Figure, suit.Pack);
        }
        else (part.Mesh, part.Skin, part.MaterialOverride) = _plain.Value;
        Classic = classic;
        Sounds?.Table.Lends(classic ? _voices ??= ClassicData.Voices(assets) : null);
        (_fast, _tilt, _roll, _hint) = (false, 0f, 0f, 0f);
        if (Afar == null && City is { Hud: { } hud } city && city.ActiveHero == this) hud.Changes(this);
    }

    private bool Dressed;
    private Dictionary<string, SoundTable.Choice[]>? _voices;
    private static int s_told;
    private float _hint;

    private static readonly string[] ClassicMoves =
    [
        "\"SPACE\" JUMP, HOLD TO HOVER     \"C\" DASH FLIGHT     \"V\" LIGHTNING     \"Q\" COMBO     \"E\" GROUND STRIKE, HOLD FOR ORBS",
        "IN THE AIR: \"Q\" BURST     \"E\" SLAM     \"C\" + \"V\" DASH ATTACK     \"C\" + \"Q\" LANCE     \"G\" STORM, HOLD TO DRAIN"
    ];

    private void ClassicSays(float dt)
    {
        if (s_told >= ClassicMoves.Length || _clock < 1.5f || (_hint -= dt) > 0f || City is not { Hud: { } hud } city || city.ActiveHero != this) return;
        hud.Say(ClassicMoves[s_told++], 9f, own: true);
        _hint = 9.5f;
    }


    private static string Named(string part) => ClassicData.State + part;

    private void Begins(Deed deed, string part)
    {
        (_deed, _spent, _struckParts) = (deed, 0f, 0);
        Shifts(part);
    }

    private void Shifts(string part)
    {
        (_part, _partTime, _struck) = (part, 0f, false);
        if (Motion.Selected == Named(part)) Motion.Restart(Named(part));
    }

    private float PartLasts => Motion.Duration(Named(_part));
    private bool PartDone => _partTime >= PartLasts - 0.001f;
    private bool Moved => Pushed != Vector3.Zero || Controls.Swing != 0;

    private void Ends()
    {
        _deed = Deed.None;
        (_part, _heavy, _wantsBlow, _heft) = ("", false, false, -1f);
        foreach (string slot in _kept.Keys.ToArray()) if (slot != "trail") Stops(slot);
        if (_orbs.Count > 0) foreach (var orb in _orbs) if (IsInstanceValid(orb) && !orb.Free) orb.Gone();
        _orbs.RemoveAll(o => !IsInstanceValid(o) || o.Free);
        if (IsInsideTree()) Tell(TellsCalm, Middle);
    }

    private StormFx? Keeps(string slot, string sight, Func<Transform3D> follows, float size = 1f)
    {
        if (_kept.TryGetValue(slot, out var old) && IsInstanceValid(old)) return old;
        if (StormFx.Make(sight) is not { } made || GetParent() is not { } world) return null;
        (made.Follows, made.Size) = (follows, size);
        world.AddChild(made);
        made.GlobalTransform = follows();
        return _kept[slot] = made;
    }

    private void Stops(string slot)
    {
        if (_kept.Remove(slot, out var old) && IsInstanceValid(old)) old.Fades();
    }

    private Transform3D Facet(Vector3 at) => new(Basis.LookingAt(Onward, Up), at);

    private void Shines(string sight, Vector3 at, float size = 1f, Basis? turned = null)
    {
        Sights_(sight, at, size, turned ?? Basis.LookingAt(Onward, Up));
        int which = Array.IndexOf(Sights, sight);
        if (which >= 0) Tell(Shown + (uint)which, at);
    }

    private void Sights_(string sight, Vector3 at, float size, Basis turned)
    {
        if (StormFx.Make(sight) is not { } made || GetParent() is not { } world) return;
        made.Size = size;
        if (sight == "field") made.Left = 0.5f;
        world.AddChild(made);
        made.GlobalTransform = new Transform3D(turned, at);
    }

    private static string One(string sight, int many) => sight + (GD.RandRange(1, many));

    private Vector3 Floor(Vector3 at) => Ray(at + Up * 1.2f, at - Up * 6f) is { } ground ? ground.Position + Up * 0.05f : at - Up * 0.9f;

    private void Hands(bool on)
    {
        if (!on)
        {
            Stops("left");
            Stops("right");
            return;
        }
        Keeps("left", "aura", () => Facet(Hand(true)), 0.5f);
        Keeps("right", "aura", () => Facet(Hand(false)), 0.5f);
        Tell(TellsHands, Middle);
    }

    private void ClassicPress(string button)
    {
        if (button == "Kick")
        {
            if (_deed == Deed.Combo) (_deed, _part) = (Deed.None, "");
            if (Occupied || _heavy) return;
            if (!IsOnFloor() && !_fast && Over(1.6f) == null)
            {
                Begins(Deed.Slam, "slam_in");
                Hands(true);
                Sounds?.Play("elx_wind", 1f, 1);
                return;
            }
            (_heavy, _heft) = (true, 0f);
            return;
        }
        if (_deed == Deed.Combo)
        {
            _wantsBlow = true;
            return;
        }
        if (Occupied) return;
        if (Controls.Swing != 0 && _lance <= 0f) Lances();
        else if (!IsOnFloor() && Over(1.3f) == null) Bursting();
        else Blows(1);
    }

    private void Blows(int which)
    {
        _blow = which;
        _wantsBlow = false;
        _prey = Aimed(9f) ?? (City?.Life?.Seek(Middle, Onward, false) is var (mark, zone) && zone <= Traffic.CityLife.Targeted ? mark : null);
        if (_prey != null && _prey.Place.DistanceTo(Middle) > 9f) _prey = null;
        _way = _prey is { } prey && (prey.Place - Middle).Slide(Up) is var way && !way.IsZeroApprox() ? way.Normalized() : Pushed is var push && push != Vector3.Zero ? push.Normalized() : Onward;
        Facing = _way;
        Begins(Deed.Combo, "combo" + which);
        Hands(true);
    }

    private void Lances()
    {
        Points(Sighted);
        Squares();
        _fast = false;
        Begins(Deed.Lance, "lance_in");
        _lance = 4f;
        Hands(true);
        Keeps("ball", "orb", () => Facet(Hand(false)), 1.4f);
        Sounds?.Play("elx_gather", 1f, 1);
        Sounds?.Play("elx_lances", 1f, 1);
    }

    private void Bursting()
    {
        Begins(Deed.Burst, "burst_in");
        Hands(true);
        Keeps("ball", "ball", () => Facet((Hand(true) + Hand(false)) * 0.5f), 0.45f);
        Sounds?.Play("elx_gather", 1f, 1);
        Sounds?.Play("elx_bursts", 1f, 1);
    }

    private void Dashes()
    {
        Points(Sighted);
        Squares();
        _fast = false;
        Begins(Deed.Dash, "dash_in");
        _goal = _mark is { Around: true } mark ? mark.Place : Middle + Gaze * Jumps;
        _ready = Recovers;
        Hands(true);
        Shines("flash", Middle, 0.7f);
        Sounds?.Play("elx_dash", 1f, 2);
        Sounds?.Play("elx_dashes", 1f, 1);
    }

    private void ClassicFeed(bool held)
    {
        if (held)
        {
            if (_feeding < 0f && !Occupied && !Stricken && !Down) _feeding = 0f;
            return;
        }
        if (_feeding is >= 0f and < Pressed && !Occupied)
        {
            if (_lull > 0f) Sounds?.Play("elx_spark", 0.5f, 1);
            else
            {
                Begins(Deed.Storm, "storm_in");
                Hands(true);
                Keeps("ball", "ball", () => Facet((Hand(true) + Hand(false)) * 0.5f), 0.6f);
                Keeps("swirl", "field", () => Facet(Floor(Middle)), 0.55f);
                Sounds?.Play("elx_gather", 1f, 1);
                Sounds?.Play("elx_boasts", 1f, 1);
            }
        }
        _feeding = -1f;
    }

    private void ClassicPowers(bool both, float dt)
    {
        _lull -= dt;
        _lance -= dt;
        if (_heavy && !Occupied)
        {
            _heft += dt;
            if (!KickHeld)
            {
                _heavy = false;
                Begins(Deed.Ground, "ground");
                Squares();
                Hands(true);
                Sounds?.Play("elx_mighty", 0.9f, 1);
            }
            else if (_heft > Tapped)
            {
                _heavy = false;
                _charge = 0f;
                _tide = 0.25f;
                Begins(Deed.Charge, "charge_in");
                Hands(true);
                Keeps("swirl", "field", () => Facet(Floor(Middle)), 0.3f);
                Keeps("turns", "ring", () => Facet(Middle - Up * 0.2f), 1.1f);
                Sounds?.Play("elx_gather", 1f, 1);
                Sounds?.Play("elx_charges", 1f, 1);
            }
        }
        if (_feeding >= 0f && !Occupied && (_feeding += dt) > Pressed)
        {
            Feeds();
            (_act, _pose) = (Act.None, "");
            Begins(Deed.Drain, "drain_in");
            Keeps("palmleft", "palm", () => Facet(Hand(true)));
            Keeps("palmright", "palm", () => Facet(Hand(false)));
        }
        if (both && _ready <= 0f && !Occupied) Dashes();
        else if (Controls.Shot != 0 && !both && !Occupied)
        {
            Points(Sighted);
            Squares();
            _fast = false;
            _tick = 0f;
            Begins(Deed.Stream, "stream_in");
            Hands(true);
            Sounds?.Play("elx_swing", 1f, 2);
            Sounds?.Play("elx_strong", 0.7f, 1);
        }
    }

    private bool ClassicLeads(float dt)
    {
        switch (_deed)
        {
            case Deed.None or Deed.Lands: return false;
            case Deed.Dodge or Deed.Slide or Deed.Combo:
                float now = MathF.Min(_partTime, PartLasts);
                var step = Carry(Named(_part), MathF.Max(0f, now - dt), now) / dt;
                if (_deed == Deed.Combo && !_struck && _prey is { Around: true } prey)
                {
                    var gap = (prey.Place - Middle).Slide(Up);
                    if (!gap.IsZeroApprox()) Facing = Turn(Onward, gap.Normalized(), Up, dt, 18f, 0.9999f);
                    float left = MathF.Max(dt, 0.26f - _partTime), far = gap.Length() - Beside;
                    step = far > 0.05f ? gap.Normalized() * MathF.Min(far / left, Chase) : Vector3.Zero;
                }
                else if (_deed == Deed.Combo && Near(1.1f)) step = Vector3.Zero;
                Velocity = step.Slide(Up) - Up * (IsOnFloor() ? 0.7f : MathF.Min(Deepest, MathF.Max(0f, -Velocity.Y) + Falls * dt));
                return true;
            case Deed.Dash:
                if (_part == "dash_in") Velocity = Velocity.MoveToward(Vector3.Zero, 120f * dt);
                else if (_part == "dash")
                {
                    if (_mark is { Around: true } mark) _goal = mark.Place + Up * 0.1f;
                    var way = _goal - Middle;
                    if (!way.IsZeroApprox()) _way = way.Normalized();
                    if (_way.Slide(Up) is var level && level.LengthSquared() > 1e-3f) Facing = level.Normalized();
                    Velocity = _way * Bolting;
                    if (Over(1.4f) is < 0.35f && Velocity.Y < 0f) Velocity = Velocity.Slide(Up).Normalized() * Bolting;
                }
                else Settles(Velocity.Slide(Up).MoveToward(Vector3.Zero, 110f * dt), dt);
                return true;
            case Deed.Slam:
                Velocity = _part == "slam_in" ? Velocity.MoveToward(Up * 3f, 90f * dt) : _part == "slam" ? Onward * 7f - Up * 50f : Vector3.Down * 0.7f;
                return true;
            case Deed.Burst or Deed.Lance:
                Velocity = Velocity.MoveToward(Pushed * 2f + (Rises ? Up * 4f : Over(0.9f) is < 0.7f ? Up * 1.5f : Vector3.Zero), 60f * dt);
                return true;
            default:
                if (_deed == Deed.Stream || _deed == Deed.Charge) Facing = Turn(Onward, _deed == Deed.Stream ? _way.Slide(Up) is var ahead && ahead.LengthSquared() > 1e-3f ? ahead.Normalized() : Onward : Pushed is var push && push != Vector3.Zero ? push.Normalized() : Onward, Up, dt, 12f, 0.9999f);
                if (_drops) Settles(Vector3.Zero, dt);
                else Velocity = Velocity.MoveToward(Rises ? Up * 4f : Vector3.Zero, 70f * dt);
                return true;
        }
    }

    private bool Near(float reach) => _prey is { Around: true } prey && (prey.Place - Middle).Slide(Up).Length() < Beside + reach;

    private void Settles(Vector3 flat, float dt) => Velocity = flat - Up * (IsOnFloor() ? 0.7f : MathF.Min(Deepest, MathF.Max(0f, -Velocity.Y) + Falls * dt));

    private bool ClassicWalks(Vector3 direction, float speed, float dt)
    {
        if (ClassicLeads(dt)) return true;
        bool wants = Controls.Swing != 0;
        bool floor = IsOnFloor() && Velocity.Y <= 0.1f;
        _aloft = floor ? 0f : _aloft + dt;
        if (wants)
        {
            if (!_fast)
            {
                Sounds?.Play("elx_dash", 1f, 2);
                if (floor) Shines("dust", Floor(Middle), 1.2f);
            }
            (_hovers2, _leapt) = (false, false);
            return false;
        }
        if (_fast)
        {
            _fast = false;
            if (Over(1.6f) is < 1f && Velocity.Slide(Up).Length() > 15f && Velocity.Y < 6f)
            {
                Begins(Deed.Slide, "slide");
                Shines("dust", Floor(Middle), 1.4f);
                Sounds?.Play("elx_slide", 1f, 1);
                return ClassicLeads(dt);
            }
        }
        _roll = Mathf.Lerp(_roll, 0f, 1f - MathF.Exp(-8f * dt));
        if (!direction.IsZeroApprox()) Facing = Turn(Onward, direction.Normalized(), Up, dt, floor ? 14f : 8f, 0.9999f);
        if (floor)
        {
            _hovers2 = _leapt = false;
            float want = direction.IsZeroApprox() ? 0f : speed <= WalkSpeed ? WalkSpeed : RunSpeed;
            Velocity = Velocity.Slide(Up).MoveToward(direction.IsZeroApprox() ? Vector3.Zero : Onward * want, (want > 0f ? 60f : 75f) * dt) - Up * 0.7f;
            return true;
        }
        _hovers2 = Rises && (_aloft > 0.34f || _hovers2);
        var flat = Velocity.Slide(Up);
        float top = MathF.Max(_hovers2 ? Glides : RunSpeed * 1.15f, direction.IsZeroApprox() ? 0f : MathF.Min(flat.Length(), 26f));
        flat = flat.MoveToward(direction * top, (_hovers2 ? Quickens : 20f) * dt);
        float fall = _hovers2 ? Mathf.MoveToward(Velocity.Y, GlobalPosition.Y > Highest ? 0f : Lifts * 0.75f, 60f * dt) : MathF.Max(-Deepest, Velocity.Y - Falls * (Sinks ? 2.2f : 1f) * dt);
        Velocity = flat + Up * fall;
        return true;
    }

    private bool ClassicJump(Vector3 direction)
    {
        if (!direction.IsZeroApprox() && !_fast && ClassicDodge(direction)) return true;
        if (!IsOnFloor() || Occupied) return false;
        if (_deed == Deed.Lands) _deed = Deed.None;
        Velocity = Velocity.Slide(Up) + Up * Spring;
        (_leapt, _aloft) = (true, 0.001f);
        _rise++;
        Sounds?.Play("elx_jump", 0.9f, 1);
        Sounds?.Play("elx_leaps", 0.6f, 1);
        Shines("puff", Floor(Middle), 1f);
        return true;
    }

    private bool ClassicDodge(Vector3 direction)
    {
        _threats.Clear();
        City?.Life?.Threats(Middle, 9f, _threats);
        if (Occupied || _threats.Count == 0 || !IsOnFloor()) return false;
        var gap = (_threats.MinBy(t => t.Place.DistanceSquaredTo(Middle)).Place - Middle).Slide(Up);
        if (!gap.IsZeroApprox()) Facing = gap.Normalized();
        float ahead = direction.Normalized().Dot(Onward), side = direction.Normalized().Dot(Onward.Cross(Up));
        Begins(Deed.Dodge, MathF.Abs(side) > MathF.Abs(ahead) ? side > 0f ? "dodge_right" : "dodge_left" : ahead > 0f ? "dodge_ahead" : "dodge_back");
        Shines("dust", Floor(Middle), 1f);
        Sounds?.Play("elx_dodge", 1f, 2);
        Sounds?.Play("elx_rolls", 0.7f, 1);
        return true;
    }

    private void ClassicLand(float impact)
    {
        if (impact > -5f || Occupied || _fast) return;
        bool hard = impact < -24f;
        Shines(hard ? "dust" : "puff", Floor(Middle), hard ? 1.6f : 1f);
        Sounds?.Play("elx_land", hard ? 1f : 0.7f, 1);
        if (Pushed != Vector3.Zero && !hard) return;
        Begins(Deed.Lands, hard ? "landbig" : "land");
    }

    private string ClassicPose(float dt)
    {
        if (_deed != Deed.None) return Named(_part);
        _still = 0f + (_still + dt) * (Velocity.Slide(Up).Length() < 0.4f && IsOnFloor() && !_heavy ? 1f : 0f);
        if (_fast) return Named("dash");
        if (!IsOnFloor() && (_aloft > 0.08f || _leapt)) return Named(_hovers2 ? "hover" : _leapt && _aloft < 0.62f ? "jump" : "fall");
        float pace = Velocity.Slide(Up).Length();
        if (pace > 0.5f) return Named(pace > WalkSpeed + 0.8f ? "run" : "walk");
        if (_still > 14f)
        {
            string idles = _rise % 2 == 0 ? "fidget1" : "fidget2";
            if (_still - 14f < Motion.Duration(Named(idles)) - 0.05f) return Named(idles);
            _still = 0f;
            _rise++;
        }
        return Named("idle");
    }

    private void ClassicAnimate(float dt)
    {
        string state = ClassicPose(dt);
        float pace = Velocity.Slide(Up).Length(), quick = state == Named("run") ? Math.Clamp(pace / Motion.StrideSpeed(state, 7f), 0.6f, 1.5f) : state == Named("walk") ? Math.Clamp(pace / Motion.StrideSpeed(state, 1.5f), 0.6f, 1.7f) : 1f;
        float want = 0f;
        if (_fast) want = Math.Clamp(MathF.Atan2(Velocity.Y, MathF.Max(0.1f, pace)), -Steepest, Steepest) * 0.8f - 0.3f;
        else if (_deed == Deed.Dash && _part == "dash") want = Math.Clamp(MathF.Asin(Math.Clamp(_way.Y, -1f, 1f)), -1f, 1f);
        else if (_hovers2) want = -Math.Clamp(Velocity.Dot(Onward) / Glides, -0.5f, 1f) * 0.22f;
        else if (_deed == Deed.Lance) want = Math.Clamp(MathF.Asin(Math.Clamp(_way.Y, -1f, 1f)), -0.7f, 0.6f) * 0.7f;
        _tilt = Mathf.Lerp(_tilt, want, 1f - MathF.Exp(-9f * dt));
        Visual.Position = Visual.Position.Lerp(RootOffset, 1f - MathF.Exp(-20f * dt));
        Motion.Step(state, dt, quick);
        foreach (var heard in Motion.Times(state, "steps")) if (Motion.Position >= heard && Motion.Position - dt * quick < heard) Sounds?.Play("elx_step", 0.8f, 2);
        var stance = Basis.LookingAt(Onward, Up) * new Basis(Vector3.Right, _tilt) * new Basis(Vector3.Back, _roll);
        Visual.Basis = Visual.Basis.Orthonormalized().Slerp(stance, 1f - MathF.Exp(-18f * dt)).Orthonormalized();
    }

    private void Cuts(Vector3 at, float wide, float harm, string reaction, float flings, string name)
    {
        Strikes(name, harm, reaction, Middle, at, wide, true, flings);
        City?.Life?.Bowls(Middle, at, wide * 0.7f, Onward * (2f + flings * 0.3f), 1.5f, 6);
        City?.Life?.ReportDanger(at);
    }

    private void Thunders(Vector3 at, float wide, float harm, bool grand = false)
    {
        var ground = Floor(at);
        Shines(grand ? "grand" : One("thunder", 3), ground, grand ? 1f : 0.8f, Basis.Identity);
        Strikes("ELECTRO_THUNDER", harm, "Enter_Prop_Physics", ground + Up, ground + Up * 1.1f, wide, true, 10f);
        City?.Life?.Blasts(ground + Up * 0.5f, wide * 0.6f, harm * 0.5f);
        City?.Life?.ReportDanger(ground);
        Sounds?.Play("elx_thunder", Math.Clamp(1.1f - ground.DistanceTo(Middle) / 90f, 0.2f, 1f), 3);
        Pads.Shake(0.7f, 0.8f, 0.2f);
        if (Afar == null) Shake(0.06f, 15f, 0.25f);
    }

    private void ClassicWorks(float dt)
    {
        if (Afar != null) return;
        _spent += dt;
        _partTime += dt;
        _drops = IsOnFloor() || Over(2.2f) != null && _deed is Deed.Ground or Deed.Charge or Deed.Storm or Deed.Stream or Deed.Drain;
        switch (_deed)
        {
            case Deed.Lands when PartDone || Pushed != Vector3.Zero && _partTime > 0.12f || Occupied: _deed = Deed.None; break;
            case Deed.Dodge when PartDone || _partTime > 0.42f && Moved: Ends(); break;
            case Deed.Slide when PartDone || _partTime > 0.3f && Moved: Ends(); break;
            case Deed.Combo: Combos(); break;
            case Deed.Ground:
                if (!_struck && _partTime >= 0.6f)
                {
                    _struck = true;
                    var at = Middle + Onward * 1.6f;
                    Shines(One("strike", 3), Floor(at), 0.55f, Basis.Identity);
                    Shines("field", Floor(at), 0.42f);
                    Cuts(at, 4.2f, 20f, "Enter_Prop_Physics", 10f, "ELECTRO_GROUND");
                    City?.Shake(at, 0f, 5f, 60f);
                    Leaps_(at, 8f, 3, 8f);
                    Sounds?.Play("elx_ground", 1f, 2);
                    Sounds?.Play("elx_thunder", 0.7f, 2);
                    Pads.Shake(0.8f, 0.8f, 0.25f);
                    Shake(0.08f, 15f, 0.3f);
                }
                if (PartDone || _partTime > 0.78f && Moved) Ends();
                break;
            case Deed.Stream: Streams(dt); break;
            case Deed.Charge: Charges(dt); break;
            case Deed.Burst:
                if (_part == "burst_in" && PartDone)
                {
                    Shifts("burst");
                    Stops("ball");
                    Shines("blast", Middle, 1.3f);
                    Shines(One("strike", 3), Middle - Up * 0.4f, 0.8f, Basis.Identity);
                    Strikes("ELECTRO_BURST", 24f, "Enter_Prop_Physics", Middle, Middle + Up * 0.1f, 10f, true, 12f);
                    City?.Life?.Bowls(Middle, Middle + Up * 0.1f, 8f, Up * 6f, 4f, 16);
                    City?.Shake(Middle, 0f, 10f, 70f);
                    City?.Life?.ReportDanger(Middle);
                    Leaps_(Middle, 11f, 6, 0f);
                    Sounds?.Play("elx_swing", 1f, 2);
                    Sounds?.Play("elx_blast", 1f, 1);
                    Sounds?.Play("elx_mighty", 0.9f, 1);
                    Pads.Shake(0.8f, 1f, 0.35f);
                    Shake(0.1f, 15f, 0.4f);
                }
                else if (_part == "burst")
                {
                    if (_partTime < 0.7f) Sounds?.Hold("elx_crackle", 0.8f, 1f);
                    if (PartDone || _partTime > 0.6f && Moved) Ends();
                }
                break;
            case Deed.Lance: Lancing(dt); break;
            case Deed.Dash: Dashing(); break;
            case Deed.Storm: Storming(dt); break;
            case Deed.Drain:
                if (_part == "drain_in" && PartDone)
                {
                    Shifts("drain");
                    _tick = 0f;
                    Sounds?.Play("electro_feeds", 0.6f, 1);
                }
                else if (_part == "drain")
                {
                    Drinking(dt);
                    if (!FeedHeld)
                    {
                        Stops("palmleft");
                        Stops("palmright");
                        Tell(TellsFull, Middle);
                        Shifts("drain_out");
                    }
                }
                else if (_part == "drain_out" && (PartDone || _partTime > 0.2f && Moved)) Ends();
                break;
            case Deed.Slam:
                if (_part == "slam_in" && PartDone) Shifts("slam");
                else if (_part == "slam" && (IsOnFloor() || _partTime > 0.1f && Velocity.Y > -5f || _partTime > 4f || City?.IsWater(GlobalPosition) == true))
                {
                    Shifts("slam_out");
                    Thunders(Middle, 6.5f, 26f);
                    Shines("dust", Floor(Middle), 1.8f);
                    Shines("field", Floor(Middle), 0.7f);
                    City?.Shake(Middle, 0f, 9f, 90f);
                    Leaps_(Middle, 10f, 5, 6f);
                    Sounds?.Play("elx_ground", 1f, 2);
                    Sounds?.Play("elx_strong", 1f, 1);
                }
                else if (_part == "slam_out" && (PartDone || _partTime > 0.42f && Moved)) Ends();
                break;
        }
    }

    private void Combos()
    {
        float lands = Motion.Times(Named(_part), "hits") is { Length: > 0 } hits ? hits[0] : 0.3f;
        if (!_struck && _partTime >= lands)
        {
            _struck = true;
            bool last = _blow == 3;
            var hand = Hand(_blow == 2);
            var at = _prey is { Around: true } prey && prey.Place.DistanceTo(Middle) < 3f ? prey.Place + Up * 0.2f : Middle + Onward * 1.5f;
            Shines(One("slash", 2), Middle + Onward * 0.5f + Up * 0.1f, last ? 0.75f : 0.5f, Basis.LookingAt(Onward, Up) * new Basis(Vector3.Forward, _blow == 1 ? 0.6f : _blow == 2 ? -0.9f : 1.4f));
            Cuts(at, last ? 2.1f : 1.5f, last ? 15f : 9f, last ? "Enter_Prop_Physics" : "Wounded_Upper", last ? 11f : 0f, "ELECTRO_COMBO" + _blow);
            if (_prey is { Around: true } && prey_(3.2f))
            {
                Shines(One("hit", 2), at, last ? 0.5f : 0.35f);
                Sounds?.Play("elx_hit", 0.9f, 2);
                Leaps_(at, 6f, last ? 3 : 1, 3f);
            }
            Sounds?.Play("elx_swing", 1f, 2);
            Sounds?.Play(last ? "elx_strong" : "elx_light", 0.8f, 1);
            Pads.Shake(0.4f, last ? 0.7f : 0.3f, 0.12f);
        }
        if (_struck && _wantsBlow && _blow < 3 && _partTime >= lands + 0.12f) Blows(_blow + 1);
        else if (PartDone || _struck && _partTime > lands + (_blow == 3 ? 0.4f : 0.26f) && Moved) Ends();

        bool prey_(float reach) => _prey!.Place.DistanceTo(Middle) < reach;
    }

    private void Leaps_(Vector3 from, float reach, int most, float harm)
    {
        _threats.Clear();
        City?.Life?.Threats(from, reach, _threats);
        int links = 0;
        foreach (var (place, _) in _threats.OrderBy(t => t.Place.DistanceSquaredTo(from)).ToArray())
        {
            if (links >= most) break;
            if (place.DistanceTo(from) < 0.9f) continue;
            links++;
            Bolts_(from, place, 0.22f, 0.5f);
            Shines(One("hit", 2), place, 0.3f);
            if (harm > 0f) Strikes("ELECTRO_LEAP", harm, "Wounded_Upper", place, place + Up * 0.1f, 0.7f);
        }
        if (links > 0) Sounds?.Play("elx_spark", 0.8f, 2);
    }

    private void Bolts_(Vector3 from, Vector3 to, float lasts, float wide)
    {
        if (StormFx.Make("beam") is not { } beam || GetParent() is not { } world || from.DistanceTo(to) < 0.1f) return;
        (beam.Left, beam.Stretch) = (lasts, Spans(from, to, wide));
        world.AddChild(beam);
        beam.GlobalTransform = Along(from, to);
        Ambers(() => from, () => to, lasts, 0.8f);
        Tell(TellsBeam, from);
        Tell(TellsBeamEnd, to);
    }

    private ElectroArc? _arc;

    private void Ambers(Func<Vector3> from, Func<Vector3> to, float lasts, float strong)
    {
        if (Effects is { } look && GetParent() is { } world) world.AddChild(new ElectroArc(look, false, from, to, lasts, strong, true));
    }

    private void Holds(Func<Vector3> from, float strong)
    {
        if (_arc is { } arc && IsInstanceValid(arc) && !arc.IsQueuedForDeletion())
        {
            arc.Lasts(0.08f);
            return;
        }
        if (Effects is not { } look || GetParent() is not { } world) return;
        world.AddChild(_arc = new ElectroArc(look, false, from, () => _goal, 0.1f, strong, true));
    }

    private static Vector3 Spans(Vector3 from, Vector3 to, float wide) => new(wide, wide, from.DistanceTo(to) / 11.3f);
    private static Transform3D Along(Vector3 from, Vector3 to)
    {
        var way = (to - from).Normalized();
        if (way.LengthSquared() < 0.5f) way = Vector3.Forward;
        return new(Basis.LookingAt(way, MathF.Abs(way.Y) > 0.98f ? Vector3.Right : Vector3.Up), from);
    }

    private Vector3 Muzzle => (Hand(true) + Hand(false)) * 0.5f + Onward * 0.15f;

    private void Streams(float dt)
    {
        if (_part == "stream_in" && PartDone)
        {
            Shifts("stream");
            Keeps("sparks", "sparks", () => Facet(Muzzle), 0.28f);
            _tick = 0f;
        }
        if (_part == "stream")
        {
            Points(Sighted);
            Sounds?.Hold("elx_crackle", 1f, 1f);
            var from = Muzzle;
            var goal = _mark is { Around: true } mark ? mark.Place + Up * 0.15f : Sighting(from) ?? from + Gaze * BoltFar;
            var way = (goal - from).Normalized();
            var at = Meets(from, from + way * MathF.Min(BoltFar, from.DistanceTo(goal) + 1.5f), 0.45f) ?? goal;
            if (Keeps("beam", "beam", () => Along(Muzzle, _goal)) is { } beam) beam.Stretch = Spans(from, at, 0.9f);
            _goal = at;
            Holds(() => Muzzle, 1f);
            if ((_tick -= dt) <= 0f)
            {
                _tick = 0.12f;
                Bolts++;
                Shines(One("hit", 2), at - way * 0.2f, 0.32f);
                City?.Life?.Blasts(at - way * 0.15f, 1.5f, 3.9f);
                City?.Life?.ReportDanger(at);
                Tell(TellsBeam, from);
                Tell(TellsBeamEnd, at);
                if ((Bolts & 3) == 0) Sounds?.Play("elx_hit", Math.Clamp(1f - at.DistanceTo(Middle) / 90f, 0.15f, 0.8f), 2);
                Pads.Shake(0.25f, 0.2f, 0.12f);
            }
            if (_partTime < 0.16f || Controls.Shot != 0 && !Controls.Zip) return;
            Stops("beam");
            Stops("sparks");
            Hands(false);
            Shifts("stream_out");
        }
        else if (_part == "stream_out")
        {
            if (Controls.Shot != 0 && _partTime > 0.05f)
            {
                Shifts("stream");
                Hands(true);
                Keeps("sparks", "sparks", () => Facet(Muzzle), 0.28f);
            }
            else if (PartDone || _partTime > 0.12f && Moved) Ends();
        }
    }

    private void Charges(float dt)
    {
        _charge += dt;
        _orbs.RemoveAll(o => !IsInstanceValid(o));
        if (_part is "charge_in" or "charge")
        {
            Sounds?.Hold("elx_hum", 1f, 1f + 0.03f * _orbs.Count);
            if ((_tide -= dt) <= 0f && _orbs.Count < 8 && GetParent() is { } world)
            {
                _tide = 0.17f;
                int place = _orbs.Count;
                var orb = new StormOrb(() => IsInstanceValid(this) ? Middle + Up * 0.25f + Vector3.Forward.Rotated(Up, _clock * 2.6f + MathF.Tau * place / 8f) * 1.5f : Vector3.Zero, Lands);
                world.AddChild(orb);
                _orbs.Add(orb);
                Sounds?.Play("elx_spark", 0.5f, 2);
            }
            if (_part == "charge_in" && PartDone) Shifts("charge");
            if (KickHeld && _charge < 6f || _partTime < 0.1f || _orbs.Count == 0) return;
            Points(Sighted);
            Squares();
            Shifts("charge_out");
            Stops("swirl");
            Stops("turns");
            Sounds?.Play("elx_mighty", 1f, 1);
            return;
        }
        if (!_struck && _partTime >= 0.36f)
        {
            _struck = true;
            _threats.Clear();
            City?.Life?.Threats(Middle, 45f, _threats);
            var aims = _threats.Where(t => (t.Place - Middle).Normalized().Dot(_way) > -0.1f).OrderBy(t => t.Place.DistanceSquaredTo(Middle)).Select(t => t.Place).ToArray();
            for (int i = 0; i < _orbs.Count; ++i)
            {
                var goal = aims.Length > 0 ? aims[i % aims.Length] + Up * 0.2f : _mark is { Around: true } mark ? mark.Place : Sighting(Middle) ?? Middle + Gaze * 40f + Up.Cross(Gaze).Normalized() * (i - _orbs.Count * 0.5f) * 1.6f;
                _orbs[i].Looses(goal, 0.05f * i, p => Seeks(p, goal));
                Tell(TellsOrb, goal);
            }
            _orbs.Clear();
            Sounds?.Play("elx_swing", 1f, 2);
            Sounds?.Play("elx_dash", 0.9f, 2);
            Pads.Shake(0.5f, 0.6f, 0.2f);
        }
        if (PartDone || _partTime > 0.6f && Moved) Ends();
    }

    private Vector3 Seeks(Vector3 from, Vector3 goal)
    {
        _threats.Clear();
        City?.Life?.Threats(goal, 7f, _threats);
        return _threats.Count > 0 ? _threats.MinBy(t => t.Place.DistanceSquaredTo(goal)).Place + Up * 0.2f : goal;
    }

    private bool Lands(Vector3 from, Vector3 to, bool spent)
    {
        if (!IsInstanceValid(this)) return true;
        if (!spent && Meets(from, to, 0.5f) is not { } at) return false;
        else at = spent ? to : Meets(from, to, 0.5f) ?? to;
        Shines(One("hit", 2), at, 0.6f);
        if (Afar != null) return true;
        Strikes("ELECTRO_ORB", 9f, "Knock_Down_Blow", at, at + Up * 0.1f, 2f, true, 6f);
        City?.Life?.Blasts(at, 1.8f, 5f);
        City?.Life?.ReportDanger(at);
        Sounds?.Play("elx_hit", Math.Clamp(1.1f - at.DistanceTo(Middle) / 90f, 0.15f, 1f), 4);
        return true;
    }

    private void Lancing(float dt)
    {
        if (_part == "lance_in")
        {
            if (!PartDone) return;
            Shifts("lance");
            _tick = 0f;
            Sounds?.Play("elx_strong", 1f, 1);
            Sounds?.Play("elx_swing", 1f, 2);
            return;
        }
        if (_part == "lance")
        {
            Points(Sighted);
            Sounds?.Hold("elx_crackle", 1f, 0.85f);
            if (_way.Slide(Up) is var level && level.LengthSquared() > 1e-3f) Facing = Turn(Onward, level.Normalized(), Up, dt, 8f, 0.9999f);
            var from = Hand(false);
            var at = Meets(from, from + _way * BoltFar, 0.8f) ?? from + _way * BoltFar;
            _goal = at;
            if (Keeps("beam", "beam", () => Along(Hand(false), _goal)) is { } beam) beam.Stretch = Spans(from, at, 2.1f);
            Holds(() => Hand(false), 1.25f);
            if ((_tick -= dt) <= 0f)
            {
                _tick = 0.17f;
                Shines(One("hit", 2), at - _way * 0.3f, 0.8f);
                Strikes("ELECTRO_LANCE", 5f, "Wounded_Big_Front", at - _way, at, 2.2f, true, 4f);
                City?.Life?.Blasts(at - _way * 0.2f, 2.4f, 7f);
                City?.Life?.ReportDanger(at);
                Tell(TellsBeam, from);
                Tell(TellsBeamEnd, at);
                Sounds?.Play("elx_hit", Math.Clamp(1.1f - at.DistanceTo(Middle) / 90f, 0.2f, 1f), 3);
                Pads.Shake(0.5f, 0.5f, 0.15f);
            }
            if (_partTime < 1.4f) return;
            Stops("beam");
            Stops("ball");
            Hands(false);
            Shifts("lance_out");
        }
        else if (PartDone || _partTime > 0.15f && Moved) Ends();
    }

    private void Dashing()
    {
        if (_part == "dash_in")
        {
            if (!PartDone) return;
            Shifts("dash");
            Teleports++;
            Keeps("rush", "ball", () => Facet(Middle + _way * 0.4f), 0.7f);
            return;
        }
        if (_part == "dash")
        {
            Sounds?.Hold("elx_hum", 1f, 1.15f);
            float far = _goal.DistanceTo(Middle);
            bool met = _mark is { Around: true } && far < 2.2f;
            if (!met && far > 1.6f && _partTime < 1.3f && !(_partTime > 0.08f && GetRealVelocity().Length() < 10f)) return;
            Stops("rush");
            Shifts("dash_out");
            return;
        }
        if (!_struck && _partTime >= 0.14f)
        {
            _struck = true;
            var at = Middle + Onward * 1.5f;
            Shines("blast", at, 0.8f);
            Shines(One("strike", 3), Floor(at), 0.5f, Basis.Identity);
            Cuts(at, 3.8f, 22f, "Enter_Prop_Physics", 13f, "ELECTRO_ARRIVES");
            City?.Life?.Blasts(at, 2.4f, 12f);
            Leaps_(at, 8f, 3, 6f);
            Sounds?.Play("elx_swing", 1f, 2);
            Sounds?.Play("elx_deep", 0.9f, 1);
            Sounds?.Play("elx_mighty", 0.9f, 1);
            Pads.Shake(0.8f, 0.8f, 0.25f);
            Shake(0.08f, 15f, 0.3f);
        }
        if (PartDone || _partTime > 0.36f && Moved) Ends();
    }

    private void Storming(float dt)
    {
        if (_part == "storm_in")
        {
            if (!PartDone) return;
            Shifts("storm");
            Storms++;
            _lull = Sated;
            _tick = 0f;
            _threats.Clear();
            City?.Life?.Threats(Middle, 30f, _threats);
            _marks.Clear();
            _marks.AddRange(_threats.OrderBy(t => t.Place.DistanceSquaredTo(Middle)).Take(9).Select(t => t.Place));
            foreach (var (aside, ahead) in new[] { (7f, 13f), (-4.5f, 4f), (0f, 18f), (4.5f, 4f), (-7f, 13f), (0f, 8f) }) _marks.Add(Middle + Onward * ahead + Onward.Cross(Up) * aside);
            return;
        }
        if (_part == "storm")
        {
            Sounds?.Hold("elx_crackle", 1f, 0.9f);
            if ((_tick -= dt) <= 0f && _struckParts < 9)
            {
                _tick = 0.24f;
                var at = _marks[Math.Min(_struckParts, _marks.Count - 1)];
                bool last = ++_struckParts == 9;
                _threats.Clear();
                City?.Life?.Threats(at, 5f, _threats);
                if (_threats.Count > 0) at = _threats.MinBy(t => t.Place.DistanceSquaredTo(at)).Place;
                Thunders(at, last ? 6f : 3.4f, last ? 34f : 20f, last);
            }
            if (_struckParts < 9 || _tick > 0f) return;
            Stops("ball");
            Stops("swirl");
            Hands(false);
            Shifts("storm_out");
        }
        else if (PartDone || _partTime > 0.3f && Moved) Ends();
    }

    private void ClassicGlimmers()
    {
        bool rushing = _fast || _deed == Deed.Dash && _part == "dash" || Afar != null && Velocity.Length() > Setoff + 4f;
        if (rushing)
        {
            Keeps("trail", "orb", () => Facet(Middle - Velocity.LimitLength(1f) * 0.5f), 1.6f);
            if (Afar == null) Sounds?.Hold("elx_hum", 0.8f, Mathf.Lerp(0.9f, 1.15f, Math.Clamp(Velocity.Length() / Rushing, 0f, 1f)));
        }
        else Stops("trail");
        if (_hovers2 && !rushing)
        {
            Keeps("hoverl", "aura", () => Facet(Hand(true)), 0.4f);
            Keeps("hoverr", "aura", () => Facet(Hand(false)), 0.4f);
            if (Afar == null) Sounds?.Hold("elx_hum", 0.45f, 0.85f);
        }
        else
        {
            Stops("hoverl");
            Stops("hoverr");
        }
    }

    private void ClassicLearns(uint what, Vector3 at)
    {
        switch (what)
        {
            case >= Shown and < ShownLast when what - Shown < Sights.Length:
                string sight = Sights[what - Shown];
                Sights_(sight, at, sight.StartsWith("hit") ? 0.4f : sight.StartsWith("slash") ? 0.55f : sight.StartsWith("strike") ? 0.6f : 0.85f, sight.StartsWith("thunder") || sight == "grand" ? Basis.Identity : Basis.LookingAt(Onward, Up));
                break;
            case TellsBeam: _beamFrom = at; break;
            case TellsBeamEnd: Bolts_(_beamFrom.DistanceTo(Middle) < 2.5f ? Muzzle : _beamFrom, at, 0.16f, 0.9f); break;
            case TellsHands:
                Hands(true);
                _heft = 6f;
                break;
            case TellsCalm: foreach (string slot in _kept.Keys.ToArray()) if (slot is "left" or "right") Stops(slot); break;
            case TellsOrb:
                if (GetParent() is not { } world) break;
                var orb = new StormOrb(() => Middle + Up * 1.2f, Lands);
                world.AddChild(orb);
                orb.Looses(at, 0f, _ => at);
                break;
        }
    }
}

internal sealed partial class StormOrb(Func<Vector3> circles, Func<Vector3, Vector3, bool, bool> lands) : Node3D
{
    private const float Swift = 27f;
    private Func<Vector3, Vector3>? _seeks;
    private Vector3 _way, _goal;
    private float _wait, _age, _loose;
    private StormFx? _look;
    internal bool Free { get; private set; }

    public override void _Ready()
    {
        TopLevel = true;
        GlobalPosition = circles();
        if ((_look = StormFx.Make("orb")) is not { } look) return;
        look.Size = 1.5f;
        AddChild(look);
    }

    internal void Looses(Vector3 goal, float wait, Func<Vector3, Vector3> seeks)
    {
        (Free, _goal, _wait, _seeks) = (true, goal, wait, seeks);
        _way = ((GlobalPosition - circles()).Normalized() + Vector3.Up * 0.8f).Normalized();
    }

    internal void Gone()
    {
        _look?.Fades();
        GetTree().CreateTimer(0.16f).Timeout += () => { if (IsInstanceValid(this)) QueueFree(); };
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if (!Free || (_wait -= dt) > 0f)
        {
            GlobalPosition = GlobalPosition.Lerp(circles(), 1f - MathF.Exp(-12f * dt));
            return;
        }
        _loose += dt;
        if (_seeks != null && (int)(_loose * 60f) % 6 == 0) _goal = _seeks(_goal);
        var want = _goal - GlobalPosition;
        float far = want.Length(), step = Swift * dt;
        if (far > 0.01f) _way = _way.Lerp(want / far, Math.Clamp(_loose * 14f * dt + (far < 4f ? 0.5f : 0f), 0f, 1f)).Normalized();
        var next = far < step + 0.3f ? _goal : GlobalPosition + _way * step;
        bool spent = far < step + 0.3f || _loose > 4f;
        if (lands(GlobalPosition, next, spent))
        {
            QueueFree();
            return;
        }
        GlobalPosition = next;
    }
}
