using Godot;
using SpiderBrowser.Traffic;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private CityGlow? _glow;
    private int _turnovers;

    public bool RealisticLights { get; set; }
    public int LampsStanding => _glow?.Standing ?? 0;

    private void HangLights(SignalLamps signals)
    {
        for (int i = 0; i < signals.Count; ++i)
        {
            var (at, axis) = signals.Overhead(i);
            _glow!.Signal(at, signals.Facing(i), axis);
        }
        _glow!.Stand((look, foot) => Now(look) && !Fallen(foot));
        GD.Print($"[NYC] {_glow.Count} lights.");
    }

    private void ShowLights(float dt)
    {
        ShowBeams();
        if (_glow is not { } glow || !IsInstanceValid(glow)) return;
        if (Life is ITrafficWorld streets)
            for (int axis = 0; axis < 2; ++axis)
                glow.Turn(axis, streets.Signals.For(axis) switch { Light.Green => 2, Light.Amber => 1, _ => 0 });
        glow.Show(RealisticLights && Sky == SkyType.Night && !_fromAbove, !_within, _fromAbove || _catJump > 0f || Story is { MayLookDown: false }, DetailScale, _turnovers + (_damage?.Losses ?? 0), dt);
    }
}
