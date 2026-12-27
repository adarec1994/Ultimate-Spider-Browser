using Godot;
using SpiderBrowser.Player;
using SpiderBrowser.Traffic;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    [Export] public bool Traffic { get; set; } = true;
    [Export] public bool Pedestrians { get; set; } = true;
    public CityLife? Life { get; private set; }
    internal SpiderMan? ActiveHero => _playing ? _hero : null;
    internal float EffectsGain => _effectsGain;
    internal bool IsNight => Sky == SkyType.Night;

    private void BuildLife(GameAssets assets, WorldIndex world, CityPreparation.Pending<CityLife.Streets>? streets, SignalLamps lamps)
    {
        if (streets == null || !(Traffic || Pedestrians)) return;
        Life = CityLife.Create(this, assets, world, streets, lamps, Traffic, Pedestrians);
        if (Life == null) return;
        AddChild(Life);
        if (Occlusion != null)
        {
            foreach (var child in Life.GetChildren()) Watch(child);
            Life.ChildEnteredTree += Watch;
        }
        _layers.Add(Life);
        GD.Print($"[NYC] {Life.LaneCount} lanes, {Life.CrossingCount} crossings, {Life.ParkingSpots} parking spots, {Life.SignalPoles} signals.");
    }
}
