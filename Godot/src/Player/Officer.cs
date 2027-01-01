using Godot;
using SpiderBrowser.Combat;

namespace SpiderBrowser.Player;

public partial class Officer : Gunner
{
    public override void _Input(InputEvent input)
    {
        var read = Binds.Read(input);
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && read is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            if (input.IsPressed()) CarKey();
            return;
        }
        if (!Driving && !Deaf && !Frozen && !RaceLocked && !Frontend.ChatBox.Writes && read is InputEventJoypadButton { ButtonIndex: JoyButton.Y, Pressed: true } && ByCar)
        {
            CarKey();
            return;
        }
        if (Driving && !Deaf && !Frontend.ChatBox.Writes && read is InputEventKey or InputEventJoypadButton && Dashboard(read)) return;
        base._Input(input);
    }

    public override void ClearInput()
    {
        base.ClearInput();
        _horn = false;
    }

    private protected override void Renew()
    {
        if (Driving)
        {
            _aboard = Aboardness.No;
            CollisionLayer = _deed;
            Unlead(false);
        }
        base.Renew();
    }

    private protected override Transform3D? Views(float dt) => Driving ? CarView(dt) : base.Views(dt);
    private protected override float Blends => Driving ? _sightly : base.Blends;

    private protected override bool Catches(in Blow blow, bool lands)
    {
        if (!Driving) return base.Catches(blow, lands);
        if (lands) _car?.Hurt(blow.Amount * 1.5f);
        return true;
    }

    internal void Radios(bool call)
    {
        Sounds?.Play("officer_call", 0.8f, 2);
        (_radio, _radios) = (call ? "officer_radio" : "officer_wins", 1.3f);
    }

    private string _radio = "";
    private float _radios;

    private void Speaks(float dt)
    {
        if (_radios <= 0f || (_radios -= dt) > 0f) return;
        Sounds?.Say(_radio, "2", "1");
    }

    private protected override string Moveset => Pads.InUse
        ? "\"V\" AIM     \"C\" SHOOT     \"Q\" NIGHTSTICK     \"E\" KICK     \"F\" BLOCK, ARREST     \"G\" CALL CAR"
        : "\"C\" AIM     \"V\" SHOOT     \"Q\" NIGHTSTICK     \"E\" KICK     \"F\" BLOCK, ARREST     \"G\" CALL CAR";

    private protected override void Apart(float dt)
    {
        if (!Frozen) Drivers(dt);
        if (!Driving) _sightly = 0f;
        if (!Frozen && !RaceLocked) Speaks(dt);
    }
}
