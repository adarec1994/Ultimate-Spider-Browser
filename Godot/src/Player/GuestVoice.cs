using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class GuestVoice
{
    internal static void Teach(GuestKit kit, GameAssets assets, SoundTable sounds)
    {
        if (!ResourceLoader.Exists(kit.Voice)) return;
        var lines = GD.Load<Resource>(kit.Voice);
        var banks = SoundBanks.Of(assets);
        var names = assets.Mount.HashNames;

        bool His(SoundTable.Choice choice) => names.TryGetValue(choice.Sample, out var name) && banks.About(choice.Sample).Kind != "SFX" &&
            (name.StartsWith("SPI_", StringComparison.OrdinalIgnoreCase) || name.Contains("_SPI_", StringComparison.OrdinalIgnoreCase));

        sounds.Recast((group, choices) =>
        {
            var his = choices.Where(His).ToArray();
            if (his.Length == 0) return choices;
            var rest = choices.Except(his);
            if (!kit.Cast.TryGetValue(group, out var part)) return [.. rest];
            var hers = part.Lines.Split(' ').Where(l => lines.HasMeta(l)).Distinct().ToArray();
            if (hers.Length == 0) return choices;
            var tone = banks.About(his[0].Sample);
            float weight = his.Sum(c => c.Weight) / hers.Length;
            return [.. hers.Select(line => new SoundTable.Choice(banks.Lend($"{kit.Prefix.ToUpperInvariant()}_{group}_{line}", lines.GetMeta(line).As<AudioStreamWav>(), tone with { Volume = tone.Volume * part.Gain }), weight, 0.03f)), .. rest];
        });
    }
}
