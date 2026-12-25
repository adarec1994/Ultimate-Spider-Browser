using Godot;
using SpiderBrowser.Player;
using SpiderBrowser.Traffic;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    [Export] public bool Traffic { get; set; } = true;
    [Export] public bool Pedestrians { get; set; } = true;
    public CityLife? Life { get; private set; }
    private int _chases;
    internal SpiderMan? ActiveHero => _playing ? _hero : null;
    internal float EffectsGain => _effectsGain;
    internal bool IsNight => Sky == SkyType.Night;

    private bool StartTrouble(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false } key || Life is not { } life || ActiveHero is not { Down: false } hero) return false;
        switch (key.PhysicalKeycode)
        {
            case Key.F3 when hero.IsOnFloor():
                return life.StartBrawl(hero.GlobalPosition + hero.Facing.Slide(Vector3.Up).Normalized() * 8f, 3) > 0;
            case Key.F4:
                return life.StartChase(true, _chases++ % 3) >= 0;
            default:
                return false;
        }
    }

    private void BuildLife(GameAssets assets, WorldIndex world, byte[][] scenes, SignalLamps lamps)
    {
        if (Engine.IsEditorHint() || !(Traffic || Pedestrians)) return;
        Life = CityLife.Create(this, assets, world, scenes, lamps, Traffic, Pedestrians);
        if (Life == null) return;
        AddChild(Life);
        _layers.Add(Life);
        GD.Print($"[NYC] {Life.LaneCount} lanes, {Life.CrossingCount} crossings, {Life.ParkingSpots} parking spots, {Life.SignalPoles} signals.");
    }
}
