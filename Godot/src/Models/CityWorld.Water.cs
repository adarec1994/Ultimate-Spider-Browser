using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const float Surface = -3f, Bed = -80f, Shallow = 2f;
    private WorldIndex.Zone[] _dry = [], _slips = [];
    private (Transform3D Pose, WorldIndex.Look? Look)[] _exits = [];

    private void KnowWater(WorldIndex world, GameAssets assets)
    {
        const string Exit = "WATER_EXIT_MARKER", Dry = "_EXCLUDE_", Slip = "_FAKE_WATER_";
        var names = assets.Mount.HashNames;
        _dry = [.. world.Zones.Where(z => z.Name.Contains(Dry, StringComparison.OrdinalIgnoreCase))];
        _slips = [.. world.Zones.Where(z => z.Told && z.Name.Contains(Slip, StringComparison.OrdinalIgnoreCase))];
        _exits = [.. world.Marks.Where(m => names.GetValueOrDefault(m.Name, "").EndsWith(Exit, StringComparison.OrdinalIgnoreCase)).Select(m => (m.Pose, m.Look))];
    }

    internal void Splash(Vector3 at)
    {
        const string Sound = "sm_oceansplash";
        at.Y = Surface;
        if (_runtime is not { } assets || !assets.TryGet($"game://packs/pc/{WorldIndex.Arena}.PCPACK", out var pack)) return;
        uint hash = GameAssets.Hash("fx_charactersplash");
        if (GameEffect.Create(assets, pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == hash), quiet: true) is { } effect)
        {
            AddChild(effect);
            (effect.GlobalPosition, effect.Tint) = (at, Waterfront.Water(Sky));
        }
        var banks = SpiderBrowser.Story.SoundBanks.Of(assets);
        if (banks.Open(Sound)?.Loading.Result is not { } wave) return;
        var speaker = new SpiderBrowser.Story.Speaker { Once = true };
        AddChild(speaker);
        speaker.GlobalPosition = at;
        speaker.Play(wave, banks.About(Sound));
    }

    private void ForgetWater() => (_dry, _slips, _exits) = ([], [], []);

    private bool Within(WorldIndex.Zone[] zones, Vector3 at)
    {
        at = GameSpace.ToGodot(at);
        foreach (var zone in zones) if (zone.Holds(at) && Now(zone.Look)) return true;
        return false;
    }

    internal static bool IsDeep(Vector3 at) => at.Y is <= Surface and >= Bed;
    public bool IsWater(Vector3 at) => at.Y <= Surface && Loaded && !Encloses(at) && !Within(_dry, at);
    internal bool IsSlip(Vector3 at) => at.Y is <= Shallow and >= Surface && Loaded && Within(_slips, at);

    internal Transform3D? WayOut(Vector3 at)
    {
        Transform3D? nearest = null;
        foreach (var (pose, look) in _exits)
            if (Now(look) && (nearest is not { } best || pose.Origin.DistanceSquaredTo(at) < best.Origin.DistanceSquaredTo(at))) nearest = pose;
        return nearest;
    }
}
