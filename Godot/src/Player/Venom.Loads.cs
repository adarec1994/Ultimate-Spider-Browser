using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class Venom
{
    private const string Grab = "Prep_Throw_Prop_State", Slowly = "Throw_Prop_Slow", Hard = "Throw_Prop_Fast";
    private const float Near = 10f, SlowThrow = 15f, Far = 20f, FastThrow = 30f, Steepest = 50f, Amiss = 0.5f;
    private protected const float Weight = 2f;
    private const float Ahead = 30f, Over = 10f;
    private const float LooksAway = 0.25f, Picks = 0.8f, PickTime = 0.2f, Hurry = 1.25f, Straight = 0.2f, Swings = 3.2f;

    private sealed class Burden(ILoad load, Transform3D from, Transform3D goal)
    {
        public ILoad Load => load;
        public Transform3D From { get; } = from;
        public Transform3D Goal => goal;
        public Transform3D At = from, Grip;
        public string State = Grab;
        public float Time, Mark, Rate = 1f, Wait, Share;
        public Vector3 Meant;
        public bool Fresh = true, Hasty, Gone;
        public bool Free;
        public IMark? Foe;
        public int Pick = -1;
    }

    private Burden? _heave;
    private AimLine? _line;
    public bool Heaving => _heave != null;
    protected override bool Unmoved => Heaving;
    protected private override Gait? Manner => Heaving ? Gait.Throw : null;
    protected override bool Slips() => false;

    protected override bool PicksUp()
    {
        if (Heaving || Feeding || _preparing || !MayUse || !IsOnFloor() || Wall != Vector3.Zero || !Tuning.Flag("interact_throwable_enabled", true) || !Motion.Has(Grab)) return false;
        var spot = GameSpace.ToGodot(GlobalPosition + RootOffset);
        if (Liftable(spot, Facing) is not { } load) return false;
        Take(load, spot);
        return true;
    }

    private protected virtual ILoad? Liftable(Vector3 spot, Vector3 ahead)
    {
        ILoad? car = City?.Life?.Within(spot, GameSpace.ToGodot(ahead)), thing = City?.Story?.Within(spot, GameSpace.ToGodot(ahead));
        return car == null || thing != null && thing.Pose.Origin.DistanceSquaredTo(spot) < car.Pose.Origin.DistanceSquaredTo(spot) ? thing : car;
    }

    private void Take(ILoad load, Vector3 spot)
    {
        Tell("INTERACTION_PRE_ANIMS_PHASE");
        var (place, side) = Handle.Grasp(load, spot, Radius, load.Apart + Beside);
        var foot = GameSpace.ToGodot(place);
        float height = Ray(foot + Up, foot + Vector3.Down * 3f, Models.BoxWorld.Solid) is { } ground ? ground.Position.Y + RootOffset.Y : spot.Y;
        var from = GameSpace.ToGodot(new Transform3D(Basis.LookingAt(Facing, Up), GlobalPosition + RootOffset));
        var goal = new Transform3D(Upright(-side), place with { Y = MathF.Abs(height - spot.Y) < 1.5f ? height : spot.Y });
        Follow();
        _heave = new Burden(load, from, goal) { Mark = Signal(Grab) };
        Tell("INTERACTION_PRE_INTERACT_PHASE");
    }

    private static Basis Upright(Vector3 ahead)
    {
        ahead = (ahead with { Y = 0f }).Normalized();
        return new Basis(Vector3.Up.Cross(ahead), Vector3.Up, ahead);
    }

    private float Signal(string state) => Motion.Times(state, "attack_times") is [var hit, ..] ? hit : Motion.ActionTimes(state) is [var act, ..] ? act : Motion.Duration(state);

    private void Tell(string signal) => Told?.Invoke("entity::" + signal);

    private void Again()
    {
        if (_heave is not { Gone: false } heave) return;
        heave.Hasty = true;
        if (heave.State != Grab) heave.Rate = MathF.Max(1f, heave.Mark - heave.Time + Hurry);
    }

    protected override void LeadOn(float dt)
    {
        if (_heave is not { } heave) return;
        if (!heave.Gone && !heave.Load.Usable)
        {
            StopHeaving();
            return;
        }
        if (!heave.Gone) Aim(heave, dt);
        float before = heave.Time, length = Motion.Duration(heave.State);
        heave.Time += dt * heave.Rate;
        if (heave.State == Grab) heave.At = heave.From.InterpolateWith(heave.Goal, Math.Clamp(heave.Time / length, 0f, 1f));
        else Turn(heave, before);
        bool now = !heave.Gone && heave.Time >= heave.Mark;
        if (heave.State == Grab && now) heave.At = heave.Goal;
        if (heave.State != Grab && now && Then(heave.State, Bearing(heave), heave.Hasty) is { } next)
        {
            heave.Load.Carry(Palm(heave));
            (heave.State, heave.Time, heave.Mark, heave.Fresh, heave.Rate, heave.Meant) = (next, 0f, Signal(next), true, 1f, Vector3.Zero);
            now = false;
        }
        Lead(GameSpace.ToGodot(heave.At), heave.State, dt * heave.Rate, null, heave.Fresh);
        heave.Fresh = false;
        if (heave.State == Grab)
        {
            if (now) Raise(heave);
            return;
        }
        if (!heave.Gone)
        {
            heave.Load.Carry(Palm(heave));
            Draw(heave);
            if (now) Throw(heave);
        }
        if (heave.Time < length || !heave.Gone) return;
        Tell("INTERACTION_SUCCESS");
        _heave = null;
        Unlead();
    }

    private protected (ILoad Load, string State, float Time, float Mark, Transform3D At)? Heaved => _heave is { Gone: false } heave ? (heave.Load, heave.State, heave.Time, heave.Mark, heave.At) : null;

    private protected virtual Transform3D Grasps()
    {
        int bone = Rig.FindBone("l_prophand");
        if (bone < 0) bone = Rig.FindBone("l_hand");
        return GameSpace.ToGodot((Rig.GlobalTransform * Rig.GetBoneGlobalPose(bone)).Orthonormalized());
    }

    private Transform3D Palm(Burden heave) => Grasps() * heave.Grip;

    private protected virtual string Lifting(bool hasty, float bearing) => hasty ? Hard : Slowly;
    private protected virtual string? Then(string state, float bearing, bool hasty) => null;
    private protected virtual float Beside => 0f;

    private float Bearing(Burden heave)
    {
        var way = (Goal(heave) - heave.At.Origin) with { Y = 0f };
        return way.IsZeroApprox() ? 0f : Mathf.RadToDeg(heave.At.Basis.Z.SignedAngleTo(way.Normalized(), Vector3.Up));
    }

    private void Raise(Burden heave)
    {
        heave.Grip = Grasps().AffineInverse() * heave.Load.Pose;
        heave.State = Lifting(heave.Hasty, Bearing(heave));
        (heave.Time, heave.Mark, heave.Fresh) = (0f, Signal(heave.State), true);
        Tell("INTERACTION_INTERACT_PHASE");
        City?.Life?.Heaves(heave.Load, false);
    }

    private void Turn(Burden heave, float before)
    {
        if (Motion.Path(heave.State) is not { } path) return;
        var way = Goal(heave) - heave.At.Origin;
        way = (way with { Y = 0f }).Normalized();
        if (way.IsZeroApprox()) way = heave.At.Basis.Z;
        if (MathF.Abs(path.Turn) < Straight)
        {
            float most = Swings * (heave.Time - before), left = heave.At.Basis.Z.SignedAngleTo(way, Vector3.Up);
            var (ahead, _) = path.Between(before, heave.Time);
            var now = heave.At;
            heave.At = new Transform3D(new Basis(Vector3.Up, Math.Clamp(left, -most, most)) * now.Basis, now.Origin + now.Basis * (ahead with { Y = 0f })).Orthonormalized();
            return;
        }
        if (heave.Meant == Vector3.Zero || heave.Meant.Dot(way) < 0.9f) (heave.Meant, heave.Share) = (way, path.Stretch(heave.At.Basis.Z, way));
        var (step, turn) = path.Between(before, heave.Time);
        var at = heave.At;
        heave.At = new Transform3D(new Basis(Vector3.Up, turn * heave.Share) * at.Basis, at.Origin + at.Basis * (step with { Y = 0f })).Orthonormalized();
    }

    private void Aim(Burden heave, float dt)
    {
        if (Tuning.Flag("loco_allow_analog_throw_targetting", true) && (MathF.Abs(Looked.X) >= LooksAway || MathF.Abs(Looked.Y) >= LooksAway))
            (heave.Free, heave.Foe, heave.Pick) = (true, null, -1);
        if (heave.Wait > 0f) heave.Wait -= dt;
        else if (Movement().X is var push && MathF.Abs(push) > Picks)
        {
            heave.Wait = PickTime;
            Pick(heave, heave.Free ? 0 : MathF.Sign(push));
            heave.Free = false;
        }
        if (heave.Free) return;
        if (Selected() is { Count: > 0 } some)
        {
            if (heave.Pick < 0 || heave.Pick >= some.Count) Pick(heave, 0);
        }
        else if (heave.Foe is not { Around: true } && City?.Life is { } life)
            heave.Foe = life.Seek(GlobalPosition + RootOffset, Pushed is var way && way != Vector3.Zero ? way : Vector3.Forward.Rotated(Up, Yaw), false).Mark;
    }

    private List<Vector3>? Selected() => City?.Story?.Selectable();

    private void Pick(Burden heave, int side)
    {
        if (Selected() is not { Count: > 0 } some) return;
        var eye = Camera.GlobalPosition;
        var way = side != 0 && heave.Pick >= 0 && heave.Pick < some.Count ? some[heave.Pick] - eye : -Camera.GlobalBasis.Z;
        int best = -1, last = -1;
        float nearest = float.MaxValue, furthest = 0f;
        for (int i = 0; i < some.Count; ++i)
        {
            float angle = -way.Slide(Up).SignedAngleTo((some[i] - eye).Slide(Up), Up);
            if (side == 0)
            {
                if (MathF.Abs(angle) < nearest) (best, nearest) = (i, MathF.Abs(angle));
                continue;
            }
            if (i == heave.Pick) continue;
            if (angle * side > 0f && angle * side < nearest) (best, nearest) = (i, angle * side);
            if (angle * side < furthest) (last, furthest) = (i, angle * side);
        }
        if (best < 0) best = last;
        if (best >= 0) heave.Pick = best;
    }

    private Vector3 Goal(Burden heave)
    {
        if (!heave.Free)
        {
            if (heave.Pick >= 0 && Selected() is { } some && heave.Pick < some.Count) return GameSpace.ToGodot(some[heave.Pick]);
            if (heave.Foe is { Around: true } mark) return GameSpace.ToGodot(mark.Place);
        }
        return GameSpace.ToGodot(GlobalPosition + RootOffset - Camera.GlobalBasis.Z * Ahead + Up * Over);
    }

    private protected static Vector3 Launch(Vector3 from, Vector3 to)
    {
        var way = to - from;
        float distance = way.Length(), time = MathF.Max(0.01f, distance / Mathf.Lerp(SlowThrow, FastThrow, Math.Clamp((distance - Near) / (Far - Near), 0f, 1f)));
        return new Vector3(way.X / time, MathF.Min(Steepest, (way.Y + 0.5f * 9.8f * Weight * time * time) / time), way.Z / time);
    }

    private void Throw(Burden heave)
    {
        heave.Gone = true;
        heave.Rate = 1f;
        heave.Load.Throw(Launch(heave.Load.Pose.Origin, Goal(heave)) + Stray(), Stray(), Weight, null);
        City?.Life?.Heaves(heave.Load, true);
        _line?.Fade();
        Tell("INTERACTION_POST_INTERACT_PHASE");

        static Vector3 Stray() => new Vector3(GD.Randf() - 0.5f, GD.Randf() - 0.5f, GD.Randf() - 0.5f) * 2f * Amiss;
    }

    private void Draw(Burden heave)
    {
        if (!heave.Free && (heave.Pick >= 0 || heave.Foe is { Around: true }))
        {
            _line?.Fade();
            return;
        }
        if (_line == null)
        {
            _line = new AimLine(City?.Picture("fx_reticle"), City?.Picture("fx_reticle_grad"));
            AddChild(_line);
        }
        var from = GameSpace.ToGodot(GlobalPosition + RootOffset);
        _line.Show(GameSpace.ToGodot(from), GameSpace.ToGodot(Launch(from, Goal(heave))), Weight);
    }

    private void StopHeaving()
    {
        if (_heave is not { } heave) return;
        _heave = null;
        _line?.Fade();
        if (!heave.Gone)
        {
            if (heave.State != Grab && heave.Load.Usable) heave.Load.Lose();
            Tell("INTERACTION_FAILURE");
        }
        Unlead();
    }
}
