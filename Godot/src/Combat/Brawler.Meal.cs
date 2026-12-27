using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Brawler
{
    private const string Swallowing = "Fd_Feed_Close_By_Ven", Drained = "Feed_Loop_By_Venom", Spat = "FdFeedCloseEndByVen";
    private const float Outside = 0.6f, Bump = 16f / 30f;
    private Transform3D? _spat;
    private bool _bursts;

    public bool Tasty => moves.Has(Swallowing) && moves.Has(Drained);
    public float Spurns => moves.Text("feed_reject_als_cat") != "" ? moves.Number("feed_burst_damage", 15f) : 0f;

    public void Burst(Transform3D from)
    {
        if (Stance != Stance.Eaten || moves.Kind(moves.Text("feed_reject_als_cat")).FirstOrDefault() is not { } way) return;
        (_spat, _bursts, Swallowed) = (from, true, false);
        Play(way, false);
        Hold(from);
    }

    public bool Swallowed { get; set; }

    public void Seize(bool drained, Transform3D frame)
    {
        if (Stance != Stance.Eaten)
        {
            (_chain, _acts, _attack, _next, _spat) = (null, null, null, null, null);
            Airborne = Webbed = false;
            Mind?.Interrupt();
            Stance = Stance.Eaten;
        }
        var clip = moves.Kind(drained ? Drained : Swallowing).FirstOrDefault();
        if (clip == null)
        {
            clip = (drained ? moves.State("FdWebTieBySpiderLoop") : null) ?? moves.State("Falling") ?? moves.State("idle");
            Play(clip, true);
            Hold(frame);
            return;
        }
        if (drained || Move != clip) Play(clip, drained);
        Hold(frame);
    }

    public void Hold(Transform3D frame)
    {
        if (Stance != Stance.Eaten) return;
        Led = frame;
        Position = frame.Origin;
        if (!Level(frame.Basis.Z).IsZeroApprox()) Forward = Level(frame.Basis.Z).Normalized();
        _speed = Vector3.Zero;
    }

    public bool Drain(float points)
    {
        Health.Set(Health.Points - points);
        world.Tells(this, "FED_UPON");
        return !Health.Gone;
    }

    public void Spit(Transform3D from)
    {
        if (Stance != Stance.Eaten) return;
        _spat = from;
        Play(moves.State(Spat), false);
        Hold(from);
    }

    private void Endure(float dt)
    {
        if (Move is not { } move) return;
        float before = _clock;
        _clock += dt;
        Signal(move, before);
        if (_spat is { } from)
        {
            var place = from * (move.Path?.Frame(_clock) ?? Transform3D.Identity);
            if (_bursts)
            {
                if (world.Obstructed(Position, place.Origin with { Y = Position.Y })) (place.Origin.X, place.Origin.Z) = (Position.X, Position.Z);
                Hold(place);
                if (_clock >= move.Once) Free();
                return;
            }
            Hold(place);
            Swallowed &= Position.DistanceTo(from.Origin) < Outside;
            if (before < Bump && _clock >= Bump) world.Dropped(this);
            if (_clock >= move.Once) Waste();
        }
        else if (Loops && _clock >= move.Length) _clock -= move.Length;
    }

    private void Free()
    {
        (_spat, _bursts, Led, Swallowed, Stance) = (null, false, null, false, Stance.Idle);
        if (world.Ground(Position) is { } ground) Position = Position with { Y = MathF.Max(Position.Y, ground + Held) };
        Put(Position);
        Calm();
    }

    public void Waste()
    {
        if (Stance != Stance.Eaten) return;
        if (!Health.Gone)
        {
            Free();
            return;
        }
        (_spat, Led, Swallowed) = (null, null, false);
        Health.Bind(200f);
        if (world.Ground(Position) is { } ground) Position = Position with { Y = ground + Held };
        Put(Position);
        GiveUp(true);
        world.Subdued(this);
    }
}
