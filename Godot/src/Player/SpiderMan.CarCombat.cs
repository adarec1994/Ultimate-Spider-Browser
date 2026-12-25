using Godot;
using SpiderBrowser.Combat;
using System;

namespace SpiderBrowser.Player;

internal interface ICarDeck
{
    bool Usable { get; }
    Vector3 Velocity { get; }
    Transform3D Spot(bool bonnet);
    void Pound(float damage);
    Rid Body { get; }
    Vector3? Heart => null;
    Saddle Saddle => Saddle.Car;
    bool Guarded => false;
}

internal sealed record Saddle(string Alight, string Cling, string Pound, string Leap, float Blow, float Spring)
{
    public static readonly Saddle Car = new("usmjmp2carcombat", "usmcarcombatidl", "usmcarcombatattack", "usmcarcombatjmp", 0f, 6.5f);
    public static readonly Saddle Rhino = new("usmjmp2rhinocombat", "usmrhinocombatidl", "usmrhinocombatattack", "usmrhinocombatdismountinpla", 5f, 12f);
}

public partial class SpiderMan
{
    private const string LeanLeft = "usmcarcombatdodgel", LeanRight = "usmcarcombatdodger", ToRoof = "usmcara_combathood2top", ToBonnet = "usmcara_combattop2hood";
    private const float BonnetPound = 20f, RoofPound = 10f;
    internal static readonly string[] CarCombatClips = [Saddle.Car.Alight, Saddle.Car.Cling, Saddle.Car.Pound, Saddle.Car.Leap, LeanLeft, LeanRight, ToRoof, ToBonnet,
        Saddle.Rhino.Alight, Saddle.Rhino.Cling, Saddle.Rhino.Pound, Saddle.Rhino.Leap];

    private ICarDeck? _deck;
    private bool _bonnet, _leaned, _pounded;
    private string _stance = "";
    private float _stanceTime;
    private Transform3D _boarding;

    public bool Mounted => _deck != null;
    public bool OnBonnet => Mounted && _bonnet;
    internal bool CanMount => Motion.Has(Saddle.Car.Cling) && !Mounted && !Stricken && !Down && _assault == null && Line == WebLine.None && Wall == Vector3.Zero && !RaceLocked;

    internal void Mount(ICarDeck deck, bool bonnet)
    {
        if (!CanMount) return;
        Detach();
        (_deck, _bonnet, _leaned) = (deck, bonnet, true);
        _boarding = new Transform3D(Visual.GlobalBasis.Orthonormalized(), Visual.GlobalPosition);
        Perform(deck.Saddle.Alight);
    }

    private void Perform(string clip)
    {
        (_stance, _stanceTime, _pounded) = (clip, 0f, false);
        PlayOnce(clip);
        ActionTime = float.PositiveInfinity;
    }

    private void Dismount()
    {
        if (_deck is not { } deck) return;
        _deck = null;
        _stance = "";
        ActionTime = 0f;
        var ahead = (-Visual.GlobalBasis.Z).Slide(Up);
        if (!ahead.IsZeroApprox()) Facing = ahead.Normalized();
        Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Up), RootOffset);
        if (deck.Heart is { } heart) GuardTunnel(heart);
    }

    internal void LetGo()
    {
        if (_deck == null) return;
        Dismount();
        Air.Begin();
        Velocity = Vector3.Zero;
        _peak = GlobalPosition.Y;
        PlayOnce("JumpToFly");
    }

    private void LeaveCar(Vector3 momentum)
    {
        float spring = _deck?.Saddle.Spring ?? 0f;
        Dismount();
        Air.Begin();
        Coyote = 0f;
        Velocity = momentum + Up * spring;
        _peak = GlobalPosition.Y;
        PlayOnce("JumpToFly");
    }

    private bool MountStep(Vector2 move, float dt)
    {
        if (_deck is not { } deck) return false;
        var saddle = deck.Saddle;
        bool car = saddle == Saddle.Car;
        _stanceTime += dt;
        float length = MathF.Max(0.01f, Motion.Duration(_stance)), share = Math.Clamp(_stanceTime / length, 0f, 1f);
        bool over = _stanceTime >= length, free = _stance == saddle.Cling;
        if (!deck.Usable && _stance != saddle.Leap) Perform(saddle.Leap);
        else if (_stance == saddle.Leap && over)
        {
            LeaveCar(deck.Velocity);
            return false;
        }
        else if (_stance == saddle.Pound)
        {
            if (!_pounded && Motion.Times(saddle.Pound, "attack_times") is var hits && _stanceTime >= (hits.Length > 0 ? hits[0] : 0.3f))
            {
                _pounded = true;
                deck.Pound(!car ? saddle.Blow : _bonnet ? BonnetPound : RoofPound);
            }
            if (Motion.Times(saddle.Pound, "chain_times") is var chains && _stanceTime >= (chains.Length > 0 ? chains[0] : length)) free = true;
        }
        if (over && _stance is ToRoof or ToBonnet) _bonnet = _stance == ToBonnet;
        if (over || free)
        {
            bool sideways = MathF.Abs(move.X) > 0.8f, along = MathF.Abs(move.Y) > 0.8f, fresh = !_leaned;
            _leaned = sideways || along;
            if (JumpBuffer > 0f) Perform(saddle.Leap);
            else if ((_pressed & (MoveTree.Punch | MoveTree.Kick)) != 0)
            {
                if (!deck.Guarded) Perform(saddle.Pound);
            }
            else if (car && sideways && fresh) Perform(move.X < 0f != _bonnet ? LeanLeft : LeanRight);
            else if (car && along && fresh && move.Y > 0f == _bonnet) Perform(_bonnet ? ToRoof : ToBonnet);
            else if (over) Perform(saddle.Cling);
        }
        JumpBuffer = 0f;
        Controls.Zip = Controls.Pending = Controls.ThrowWeb = false;

        var frame = deck.Spot(_bonnet);
        share = Math.Clamp(_stanceTime / MathF.Max(0.01f, Motion.Duration(_stance)), 0f, 1f);
        switch (_stance)
        {
            case var alights when alights == saddle.Alight:
                frame = _boarding.InterpolateWith(frame, MathF.Min(1f, share * 2f));
                break;
            case ToRoof or ToBonnet:
                var there = deck.Spot(!_bonnet);
                if (Motion.Path(_stance) is not { } path || path.Travel.IsZeroApprox()) break;
                var (place, turn) = path.At(_stanceTime);
                float along = place.Dot(path.Travel) / path.Travel.LengthSquared();
                var basis = (frame.Basis * new Basis(Vector3.Up, -turn)).GetRotationQuaternion().Slerp(there.Basis.GetRotationQuaternion(), share);
                frame = new Transform3D(new Basis(basis), frame.Origin.Lerp(there.Origin, along) + Up * (place.Y - path.Travel.Y * along));
                break;
            case var leaps when leaps == saddle.Leap && car:
                frame.Origin += Up * (saddle.Spring * _stanceTime);
                break;
        }
        GlobalPosition = frame.Origin - RootOffset;
        Velocity = deck.Velocity;
        _peak = GlobalPosition.Y;
        Visual.GlobalTransform = frame;
        Motion.Step(_stance, dt);
        FireSignals();
        return true;
    }
}
