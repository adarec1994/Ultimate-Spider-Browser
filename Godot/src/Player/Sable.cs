using Godot;
using SpiderBrowser.Combat;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Sable : SpiderMan
{
    internal const string Fidget = "Fidget_Sable", WallKick = "Sable_Kicks_Off_State", Grabs = "Sable_Takes_Hold", LetsGo = "JumpFromSwing_Sable", Hauled = "Sable_Hauled",
        Guards = "Sable_Guard", GuardsOn = "Sable_Guard_Held", Parried = "Sable_Parried",
        Flung = "wounded_physics", Tumbles = "Sable_Tumbles",
        RollsLeft = "RollLeft", RollsRight = "RollRight", FlipsBack = "FlipBack", FlipsOver = "FlipOver";

    private const float Plunging = 16f, SafeDrop = 30f, HardDrop = 60f, Softly = 0.33f;

    private SteelCable Cable => (SteelCable)Web;
    protected override bool Braces => false;
    protected override bool JumpsTwice => false;
    protected override bool Lunges => true;
    protected override bool WebHeld => false;
    private protected override float Ties => 0.1f;
    internal override bool MayUse => false;
    private protected override bool Hurries(Attack next) => next.Damage <= 0f;
    protected override string WallClip(float side) => WallKick;
    protected override string FallPose() => Velocity.Y < -Plunging ? "Plunge" : "JumpToFly";
    protected private override Gait? Manner => _haul != null ? Gait.Zip : null;

    public override void ClearInput()
    {
        base.ClearInput();
        (_grabbing, _trigger) = (null, -1f);
    }

    private protected override void Renew()
    {
        Forget();
        base.Renew();
    }

    private protected override void ClimbOut(Transform3D mark)
    {
        var ahead = -mark.Basis.Z.Slide(Up).Normalized();
        Revive();
        GlobalPosition = (Quay(mark)?.Ledge ?? mark.Origin + ahead * Beside) + Up * 0.02f;
        Turned(ahead);
        ResetPhysicsInterpolation();
    }

    protected override void Interrupted() => Forget();

    private void Forget()
    {
        if (_haul != null) Cable.LetGo();
        (_haul, _guarding, _evading, _tried) = (null, false, false, false);
        Stow();
    }

    protected override void Land(float impact, Vector2 move)
    {
        LandSound();
        bool still = move.IsZeroApprox();
        PlayOnce(still ? "StdJumpLandToIdl" : "StdJumpLandToRun", still && impact < -Plunging ? float.PositiveInfinity : Softly);
    }

    protected override void HardLanding(float drop)
    {
        if (drop < SafeDrop) return;
        Suffer(new Blow(drop - SafeDrop, Harm.Plain, Vector3.Zero));
        if (drop >= HardDrop) Input.StartJoyVibration(0, 1f, 1f, 0.5f);
    }

    private sealed class Haul
    {
        public Vector3 Hook, Over, Ahead;
        public Vector3? Stand;
        public float Flies, Time, Speed, Stuck;
        public Vector3 Last;
    }

    private const float Longest = 65f, Swiftest = 34f, Hastens = 110f, Beside = 0.95f, Above = 1.15f, Hop = 1.4f, Least = 1.6f, Caught = 0.2f;
    private static readonly float[] Bearings = [0f, 0.17f, -0.17f, 0.38f, -0.38f, 0.65f, -0.65f, 1f, -1f], Pitches = [0.02f, 0.3f, 0.6f, 0.9f, 1.15f];
    private Haul? _haul;
    private bool _spent, _tried;
    public bool Hauling => _haul != null;
    public Vector3 HauledTo => _haul?.Stand ?? Vector3.Zero;

    protected override void WebInput(Vector3 direction, Vector3 forward, float dt)
    {
        if (Controls.Swing == 0) _spent = false;
        if (Line != WebLine.Swing) _tried = false;
        bool zip = Controls.Zip;
        Controls.Zip = Controls.ThrowWeb = false;
        if (zip && _haul == null) HaulAway(Sights(direction));
        GunStep(direction, dt);
        KeepGuard(direction, dt);
        if (_haul != null || _spent || _guarding)
        {
            Controls.Pending = false;
            if (_haul != null) JumpBuffer = 0f;
            return;
        }
        base.WebInput(direction, forward, dt);
    }

    private Haul? Sights(Vector3 direction)
    {
        var eye = -Camera.GlobalBasis.Z;
        var look = direction.IsZeroApprox() ? eye.Slide(Up) : direction;
        look = look.IsZeroApprox() ? Facing : look.Normalized();
        var wanted = direction.IsZeroApprox() ? eye : (look + Up * 0.7f).Normalized();
        var from = Middle;
        Haul? best = null, wall = null;
        float most = float.NegativeInfinity, highest = 6f;
        foreach (float bearing in Bearings)
            foreach (float pitch in Pitches)
            {
                var way = look.Rotated(Up, bearing) * MathF.Cos(pitch) + Up * MathF.Sin(pitch);
                if (Ray(from, from + way * Longest, Swing.AnchorMask) is not { } hit || MathF.Abs(hit.Normal.Y) > 0.35f) continue;
                var off = hit.Normal.Slide(Up).Normalized();
                if (Edge(from, hit.Position, off) is { } edge && (edge.Over - from).Normalized() is var there)
                {
                    float score = there.Dot(wanted) - 0.004f * edge.Over.DistanceTo(from);
                    if (score > most) (best, most) = (edge, score);
                    continue;
                }
                var spot = hit.Position + off * 1.7f;
                float rise = hit.Position.Y - from.Y - 12f * MathF.Abs(bearing);
                if (rise <= highest || Ray(from, spot) != null) continue;
                (highest, wall) = (rise, new Haul { Hook = hit.Position, Over = spot, Ahead = -off });
            }
        return best ?? wall;
    }

    private Haul? Edge(Vector3 from, Vector3 spot, Vector3 off)
    {
        float top = from.Y + Longest;
        foreach (float behind in new[] { Beside, 1.7f })
        {
            var column = spot - off * behind;
            if (Ray(column with { Y = top }, column with { Y = spot.Y + 0.05f }) is not { } roof || roof.Normal.Y < 0.75f || roof.Position.Y < GlobalPosition.Y + Least) continue;
            var brim = spot - off * 0.12f;
            float rim = MathF.Max(roof.Position.Y, Ray(brim with { Y = roof.Position.Y + 2.5f }, brim with { Y = roof.Position.Y }) is { } parapet ? parapet.Position.Y : roof.Position.Y);
            if (rim > roof.Position.Y + 2.2f) continue;
            var over = (spot + off * Beside) with { Y = rim + Above };
            var stand = roof.Position + Up * 0.02f;
            if (from.DistanceTo(over) > Longest || !Fits(stand) || Ray(from, over) != null || Ray(from - Up * 0.6f, over - Up * 0.6f) != null) continue;
            return new Haul { Hook = (spot - off * 0.1f) with { Y = rim }, Over = over, Stand = stand, Ahead = -off };
        }
        return null;
    }

    private void HaulAway(Haul? haul)
    {
        if (haul == null || _guarding) return;
        if (Line != WebLine.None) Release();
        Stow();
        haul.Flies = MathF.Max(0.1f, Middle.DistanceTo(haul.Hook) / SteelCable.Flies);
        haul.Last = GlobalPosition;
        haul.Speed = IsOnFloor() ? 0f : MathF.Max(0f, Velocity.Dot((haul.Over - Middle).Normalized()));
        (_haul, _spent, Coyote, JumpBuffer) = (haul, true, 0f, 0f);
        Facing = haul.Ahead;
        Cable.Throw(this, haul.Hook);
        PlayOnce(Grabs);
        Sounds?.Say("exert_jump", "2", "1");
    }

    private void HaulStep(Haul haul, float dt)
    {
        haul.Time += dt;
        if (haul.Time < haul.Flies)
        {
            Velocity = IsOnFloor() ? Up * -0.7f : Velocity * MathF.Exp(-4f * dt) + Up * (-6f * dt);
            haul.Last = GlobalPosition;
            return;
        }
        var left = haul.Over - Middle;
        float gap = left.Length();
        haul.Stuck = GlobalPosition.DistanceTo(haul.Last) < 0.25f * haul.Speed * dt ? haul.Stuck + dt : 0f;
        haul.Last = GlobalPosition;
        haul.Speed = MathF.Min(Swiftest, haul.Speed + Hastens * dt);
        if (gap <= haul.Speed * dt + 0.05f || haul.Stuck > Caught) Arrive(haul);
        else Velocity = left / gap * haul.Speed;
    }

    private void Arrive(Haul haul)
    {
        _haul = null;
        Cable.LetGo();
        Air.Begin(JumpType.FastSwing);
        Facing = haul.Ahead;
        if (haul.Stand is { } place && haul.Stuck <= Caught)
        {
            float pull = 9.8f * Tuning.Get("jump_gravity_initial", 3f), rise = MathF.Sqrt(2f * pull * Hop);
            float falls = MathF.Max(0.1f, Hop + GlobalPosition.Y - place.Y), time = rise / pull + MathF.Sqrt(2f * falls / pull);
            Velocity = Up * rise + (place - GlobalPosition).Slide(Up) / time;
        }
        else Velocity = Up * 12f - haul.Ahead * 2f;
        PlayOnce(LetsGo);
    }

    protected override void Arrives()
    {
        if (_tried || _haul != null) return;
        _tried = true;
        var ahead = (Swing.Contact - Middle).Slide(Up);
        if (ahead.IsZeroApprox()) ahead = -Swing.Normal.Slide(Up);
        if (!ahead.IsZeroApprox() && Sights(ahead.Normalized()) is { Stand: not null } haul) HaulAway(haul);
    }

    protected override void GroundAirStep(Vector3 direction, float speed, float dt)
    {
        if (_haul is { } haul)
        {
            HaulStep(haul, dt);
            return;
        }
        if (_guarding && IsOnFloor())
        {
            Velocity = Velocity.Slide(Up).MoveToward(Vector3.Zero, 40f * dt) - Up * 0.7f;
            return;
        }
        base.GroundAirStep(direction, speed, dt);
    }

    protected override void Animate(float dt, Vector2 move, bool walk)
    {
        if (_haul is { } haul)
        {
            var pull = (haul.Hook - Middle).Normalized();
            var up = haul.Time < haul.Flies ? Up : Up.Slerp(pull.Dot(Up) > -0.9f ? pull : Up, 0.6f).Normalized();
            var ahead = haul.Ahead.Slide(up);
            if (!ahead.IsZeroApprox()) Visual.Basis = Visual.Basis.Orthonormalized().Slerp(Basis.LookingAt(ahead.Normalized(), up), 1f - MathF.Exp(-14f * dt)).Orthonormalized();
            Visual.Position = Visual.Position.Lerp(RootOffset, 1f - MathF.Exp(-20f * dt));
            Motion.Step(haul.Time < haul.Flies ? Grabs : Hauled, dt);
            return;
        }
        if (_guarding && IsOnFloor())
        {
            if (Action is not (Guards or GuardsOn or Parried)) PlayOnce(Guards);
            else if (ActionTime <= 0.000001f && Action != GuardsOn)
            {
                PlayOnce(GuardsOn);
                ActionTime = float.PositiveInfinity;
            }
        }
        else if (Action is Guards or GuardsOn && ActionTime > 0f) ActionTime = 0f;
        base.Animate(dt, move, walk);
    }

    private const ulong Brief = 13;
    private const float Watches = 9f, Answers = 0.65f;
    private ulong? _grabbing;
    private bool _guarding;
    private readonly List<(Vector3 Place, float Radius)> _threats = [];
    public bool Guarding => _guarding;
    public int Parries { get; private set; }

    protected override void PressGrab()
    {
        if (Allows("grab")) _grabbing = Engine.GetPhysicsFrames();
    }

    public override void _Input(InputEvent input)
    {
        base._Input(input);
        if (_grabbing is not { } since || Binds.Read(input) is not (InputEventKey { Pressed: false, PhysicalKeycode: Key.F or Key.Shift } or InputEventJoypadButton { Pressed: false, ButtonIndex: JoyButton.B })) return;
        _grabbing = null;
        if (Engine.GetPhysicsFrames() - since <= Brief) Tap(MoveTree.Grab);
    }

    private Vector3? Nearest(float range)
    {
        _threats.Clear();
        City?.Life?.Threats(Middle, range, _threats);
        return _threats.Count == 0 ? null : _threats.MinBy(t => t.Place.DistanceSquaredTo(Middle)).Place;
    }

    private void KeepGuard(Vector3 direction, float dt)
    {
        bool up = _grabbing != null && _haul == null && IsOnFloor() && Line == WebLine.None && _trigger < 0f;
        if (up && !_guarding) Stow();
        _guarding = up;
        if (!up) return;
        var way = direction.IsZeroApprox() && Nearest(Watches) is { } enemy ? (enemy - Middle).Slide(Up) : direction;
        if (!way.IsZeroApprox() && Action != Parried) Facing = Turn(Facing, way.Normalized(), Up, dt, 12f, 0.999f);
    }

    private protected override bool Catches(in Blow blow, bool lands)
    {
        if (!_guarding || blow.Kind != Harm.Directed || blow.Dodge == "" || blow.Paired) return false;
        var way = blow.Way.Slide(Up);
        if (!way.IsZeroApprox() && way.Normalized().Dot(Facing) > 0.5f) return false;
        if (!lands) return true;
        Parries++;
        if (!way.IsZeroApprox()) Facing = -way.Normalized();
        PlayOnce(Parried);
        Motion.Snap(Parried);
        ActionTime = Answers;
        Sounds?.Play("punch_blocked", 1f);
        City?.Life?.Flash(Impacts, Models.Impacts.Blocked, GlobalPosition + Chest + Facing * 0.45f);
        return true;
    }

    private protected override string Otherwise(string category) =>
        category.StartsWith("Wounded_", StringComparison.OrdinalIgnoreCase) && !category.Contains("Upercut", StringComparison.OrdinalIgnoreCase) ? "wounded_front" :
        category.Equals("Enter_Prop_Physics", StringComparison.OrdinalIgnoreCase) ? Tumbles : Flung;

    private const float Close = 6.5f, Across = 4.2f, Untouched = 0.6f;
    private bool _evading;
    protected override bool Evades => _evading;

    protected override void Jump(Vector3 direction)
    {
        if (!direction.IsZeroApprox() && IsOnFloor() && Line == WebLine.None && Dodge(direction))
        {
            JumpBuffer = 0f;
            return;
        }
        base.Jump(direction);
    }

    private bool Dodge(Vector3 direction)
    {
        if (!Allows("dodge") || Nearest(Close) is not { } enemy) return false;
        var gap = (enemy - Middle).Slide(Up);
        if (gap.IsZeroApprox()) return false;
        float angle = Mathf.RadToDeg(gap.SignedAngleTo(direction, Up)), off = MathF.Abs(angle);
        string name = off > 135f ? FlipsBack : off > 40f ? angle > 0f ? RollsLeft : RollsRight : gap.Length() < Across ? FlipsOver : "";
        if (name == "" || Repertoire.FirstOrDefault(a => a.Name == name) is not { } dodge || City?.Life?.Seek(Middle, gap.Normalized(), false).Mark is not { Alive: true } mark) return false;
        _guarding = false;
        Stow();
        Facing = gap.Normalized();
        return Begin(dodge, mark, direction);
    }

    private protected override void Starts(Attack attack)
    {
        base.Starts(attack);
        _guarding = false;
        Stow();
        _evading = attack.Damage <= 0f;
    }

    private protected override void Runs(Attack attack, float before, float now, bool landed) => _evading = attack.Damage <= 0f && now < Untouched;
    private protected override void Ends(Attack attack) => _evading = false;

    private protected override bool Takes(Attack attack, IMark mark, float amount)
    {
        var ahead = Facing.Slide(Up).Normalized();
        Vector3 push;
        if (attack.Name == "Throw") push = ahead * -5.5f + Up * 6f;
        else if (attack.Name == "PopKick") push = ahead * 2.5f + Up * 8.5f;
        else return false;
        mark.Struck(new Blow(amount, Harm.Directed, push.Slide(Up).Normalized(), "Enter_Prop_Physics", "", attack.Radius, true, attack)
            { Count = Combat.Blow.Next(), Binds = Ties, Push = Models.GameSpace.ToGodot(push) });
        return true;
    }
}
