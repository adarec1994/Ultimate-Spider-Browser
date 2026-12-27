using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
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

internal sealed record Saddle(string Alight, string Cling, string Pound, string Leap, float Blow, string Climb = "", string Descend = "")
{
    public static readonly Saddle Car = new("usmjmp2carcombat", "usmcarcombatidl", "usmcarcombatattack", "usmcarcombatjmp", 0f, "usmcara_combathood2top", "usmcara_combattop2hood");
    public static readonly Saddle High = Car with { Climb = "usmcarb_combathood2top", Descend = "usmcarb_combattop2hood" };
    public static readonly Saddle Rhino = new("usmjmp2rhinocombat", "usmrhinocombatidl", "usmrhinocombatattack", "usmrhinocombatdismountinpla", 5f);
}

public partial class SpiderMan
{
    private const string LeanLeft = "usmcarcombatdodgel", LeanRight = "usmcarcombatdodger", ThrownOff = "Car_Combat_Damage_Physics";
    private const float BonnetPound = 20f, RoofPound = 10f, LeapUp = 12f, Tilt = 0.8f;
    private const uint Vehicles = 4;
    internal static readonly string[] CarCombatClips = [Saddle.Car.Alight, Saddle.Car.Cling, Saddle.Car.Pound, Saddle.Car.Leap, LeanLeft, LeanRight,
        Saddle.Car.Climb, Saddle.Car.Descend, Saddle.High.Climb, Saddle.High.Descend, Saddle.Rhino.Alight, Saddle.Rhino.Cling, Saddle.Rhino.Pound, Saddle.Rhino.Leap];

    private ICarDeck? _deck;
    private bool _bonnet, _pounded;
    private string _stance = "";
    private float _stanceTime;
    private (Vector3 Way, PhysicsBody3D? Off)? _jolt;

    public bool Mounted => _deck != null;
    internal bool Riding => _deck is { } deck && _stance != deck.Saddle.Leap;
    public bool OnBonnet => Mounted && _bonnet;
    internal bool Settled => _deck is { } deck && _stance != deck.Saddle.Alight;
    internal bool CanMount => Motion.Has(Saddle.Car.Cling) && !Mounted && !Stricken && !Down && _assault == null && Line == WebLine.None && Wall == Vector3.Zero && !RaceLocked;

    internal void Mount(ICarDeck deck, bool bonnet)
    {
        if (!CanMount) return;
        Detach();
        (_deck, _bonnet, _jolt) = (deck, bonnet, null);
        Perform(deck.Saddle.Alight);
    }

    private protected virtual float Rips => 1f;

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

    private void SpringOff()
    {
        var hips = Rig.FindBone("pelvis") is >= 0 and var pelvis ? Rig.ToGlobal(Rig.GetBoneGlobalPose(pelvis).Origin) : Visual.GlobalPosition;
        Perform(_deck!.Saddle.Leap);
        Facing = GameSpace.ToGodot(Vector3.Back);
        Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Up), RootOffset);
        GlobalPosition = hips - RootOffset;
        Velocity = Up * LeapUp;
    }

    private void Soar(float dt)
    {
        Velocity += Vector3.Down * (9.8f * Tuning.Get("physics_gravity_normal", 3.75f) * dt);
        uint solid = CollisionMask;
        CollisionMask = solid & ~Vehicles;
        MoveAndSlide();
        CollisionMask = solid;
        _peak = MathF.Max(_peak, GlobalPosition.Y);
        Motion.Step(_stance, dt);
        FireSignals();
    }

    private void LeaveCar()
    {
        var speed = Velocity;
        Dismount();
        Air.Begin();
        Coyote = 0f;
        Velocity = speed;
        _peak = GlobalPosition.Y;
        if (!IsOnFloor()) PlayOnce("JumpToFly");
    }

    private bool MountStep(Vector2 move, float dt)
    {
        if (_deck is not { } deck) return false;
        var saddle = deck.Saddle;
        bool car = saddle.Climb != "";
        _stanceTime += dt;
        float length = MathF.Max(0.01f, Motion.Duration(_stance));
        bool over = _stanceTime >= length, moves = car && (_stance == saddle.Climb || _stance == saddle.Descend);
        if (_stance == saddle.Leap)
        {
            if (over)
            {
                LeaveCar();
                return false;
            }
            Soar(dt);
            return true;
        }
        if (_stance == saddle.Pound && !_pounded && Motion.Times(saddle.Pound, "attack_times") is var hits && _stanceTime >= (hits.Length > 0 ? hits[0] : 0.3f))
        {
            _pounded = true;
            deck.Pound((!car ? saddle.Blow : _bonnet ? BonnetPound : RoofPound) * Rips);
        }
        if (over && moves) _bonnet = _stance == saddle.Descend;
        if (over || _stance == saddle.Cling || !moves && Motion.Times(_stance, "chain_times") is [var chain, ..] && _stanceTime >= chain)
        {
            var pressed = deck.Guarded ? 0 : _pressed & (MoveTree.Punch | MoveTree.Kick);
            string next = over ? saddle.Cling : "";
            if (!deck.Usable || _jolt == null && JumpBuffer > 0f)
            {
                JumpBuffer = 0f;
                SpringOff();
                return true;
            }
            if (_jolt is { } jolt)
            {
                _jolt = null;
                React(ThrownOff, jolt.Way, jolt.Off);
                return false;
            }
            if (pressed != 0) next = saddle.Pound;
            else if (car && MathF.Abs(move.Y) > Tilt)
            {
                if (move.Y > 0f == _bonnet) next = _bonnet ? saddle.Climb : saddle.Descend;
            }
            else if (car && MathF.Abs(move.X) > Tilt) next = move.X < 0f != _bonnet ? LeanLeft : LeanRight;
            if (next != "") Perform(next);
        }
        JumpBuffer = 0f;
        Controls.Zip = Controls.Pending = Controls.ThrowWeb = false;

        var frame = deck.Spot(_bonnet);
        if (car && (_stance == saddle.Climb || _stance == saddle.Descend) && Motion.Path(_stance) is { } path && !path.Travel.IsZeroApprox())
        {
            var there = deck.Spot(!_bonnet);
            var (place, turn) = path.At(_stanceTime);
            float share = Math.Clamp(_stanceTime / MathF.Max(0.01f, Motion.Duration(_stance)), 0f, 1f), along = place.Dot(path.Travel) / path.Travel.LengthSquared();
            var basis = (frame.Basis * new Basis(Vector3.Up, -turn)).GetRotationQuaternion().Slerp(there.Basis.GetRotationQuaternion(), share);
            frame = new Transform3D(new Basis(basis), frame.Origin.Lerp(there.Origin, along) + Up * (place.Y - path.Travel.Y * along));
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
