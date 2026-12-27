using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

public partial class Venom
{
    private const float Haul = 23f / 30f, Inside = 1f / 15f, Lift = 0.867f, Loop = 1f / 3f;
    private protected void Ate()
    {
        Told?.Invoke("VENOM_HAS_FED");
        Told?.Invoke("VENOM_RECENTLY_FED");
        EmitSignal(SignalName.Fed);
    }

    private const float Healing = 21f, Ration = 7f;
    [Signal] public delegate void FedEventHandler();

    private IPrey? _meal;
    private bool _feedHeld, _drains;
    private Transform3D _caughtAt, _lap;
    private float _held, _ration;
    public bool Feeding => CurrentAttack is { Grips: true };
    public int Drained { get; private set; }

    protected override bool WebHeld => base.WebHeld || _feedHeld || !Deaf && (Binds.Down(Key.G) || Binds.Down(JoyButton.LeftShoulder));

    public virtual void HoldFeed(bool held)
    {
        if (held && !_feedHeld) Tap(MoveTree.Web);
        _feedHeld = held;
    }

    public override void _Input(InputEvent input)
    {
        if (Frontend.ChatBox.Writes) return;
        var read = Binds.Read(input);
        bool press = read is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.LeftShoulder };
        if (press && !Deaf && !Frozen && !RaceLocked && Tuning.Flag("loco_allow_web_splat", true)) Tap(MoveTree.Web);
        if (Heaving && (read is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F or Key.Shift } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B }))
        {
            Again();
            return;
        }
        base._Input(input);
    }

    private protected override bool Eats(IMark mark) => mark == _meal || _meal == null && mark is IPrey { Edible: true };
    private protected override bool Holds(IMark mark) => mark == _meal && _meal is { Fed: true };

    private Transform3D FeedingSpot() => new(Basis.LookingAt(-Facing.Slide(Up).Normalized(), Up), GlobalPosition + Up * (1.08f + Lift));

    private protected override bool Takes(Attack attack, IMark mark, float amount)
    {
        if (!attack.Grips || mark is not IPrey prey) return false;
        if (attack.Script == "feed_attack")
        {
            if (_meal != null) return true;
            (_meal, _drains, _held, Drained) = (prey, false, 0f, 0);
            _lap = FeedingSpot();
            _caughtAt = new Transform3D(_lap.Basis, mark.Place);
            prey.Seize("feed_start", _caughtAt);
            City?.Life?.Cry(prey, "feed");
            if (prey is Walker) City?.Life?.Jolt();
            EmitSignal(SignalName.Fed);
        }
        else if (prey == _meal)
        {
            Drained += (int)amount;
            City?.Life?.Cry(prey, "thug_hit");
            prey.Bite(amount);
        }
        return true;
    }

    private void Drains()
    {
        Told?.Invoke("VENOM_RECENTLY_FED");
        _ration = Ration;
        if (_meal is not { Fed: true } meal) return;
        (_drains, _held, _lap) = (true, 0f, FeedingSpot());
        _caughtAt = meal.Held ?? _lap;
        meal.Seize("feed_loop", _caughtAt);
    }

    private void Relish(float dt, bool landed)
    {
        if (_meal is { Fed: true, Spurns: > 0f } meal)
        {
            float cost = meal.Spurns;
            meal.Burst(_lap);
            _meal = null;
            Suffer(new Blow(cost, Harm.Directed, -Facing, "Electro_Eject"));
            return;
        }
        if (Health.Points < Health.Most && _ration > 0f)
        {
            Health.Add(Healing * dt);
            _ration -= Healing * dt;
        }
        if (landed) Told?.Invoke("VENOM_RECENTLY_FED");
        Shake(GD.Randi() % 6 == 5 ? 0.4f + 0.1f * (GD.Randi() % 4) : 0.3f, 0.06f);
    }

    private void SwallowRest()
    {
        Told?.Invoke("VENOM_RECENTLY_FED");
        if (_ration > 0f && Health.Points < Health.Most) Health.Add(_ration);
        _ration = 0f;
    }

    private void Dine(float dt)
    {
        if (_meal is not { } meal) return;
        if (!meal.Active || !meal.Fed)
        {
            _meal = null;
            return;
        }
        bool lets = Assaulting.StartsWith("feed_close"), holds = Feeding && !lets;
        if (holds) _lap = FeedingSpot();
        _held += dt;
        float share = Math.Clamp(_held / (_drains ? Inside : Haul), 0f, 1f);
        meal.Carry(_caughtAt.InterpolateWith(_lap, share));
        meal.Swallowed |= _drains && share >= 1f;
        if (holds || !lets && _held < (_drains ? Loop : Haul)) return;
        if (!_drains && meal.Stays)
        {
            (_drains, _held, _caughtAt) = (true, 0f, meal.Held ?? _lap);
            meal.Seize("feed_loop", _caughtAt);
            return;
        }
        meal.Fling(_lap);
        City?.Life?.Cry(meal, "spat");
        _meal = null;
    }

    protected override void Interrupted()
    {
        base.Interrupted();
        StopHeaving();
    }

    public override void _ExitTree()
    {
        StopFeeding();
        StopHeaving();
    }

    private void StopFeeding()
    {
        _meal?.Discard();
        _meal = null;
    }
}
