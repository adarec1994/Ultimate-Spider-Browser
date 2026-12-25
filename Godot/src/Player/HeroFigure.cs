using Godot;
using SpiderBrowser.Models;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class HeroFigure
{
    private static (string Model, string Clip) Of(HeroRole role) => role == HeroRole.Sable ? ("sable", "ss_idl") : (role.Pack, role.Symbiote ? "venidl" : "usmidl");

    internal static Node3D Stand(GameAssets assets, HeroRole role, HeroCostume suit)
    {
        var (name, idle) = Of(role);
        if (!assets.TryGet($"game://packs/pc/{role.Pack}.PCPACK", out var pack) || pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(name)) is not { } model ||
            assets.Puppet(model, null, out _, out _) is not { } rig) throw new InvalidDataException($"Missing {name} model.");
        var figure = new Node3D { Name = role.Name };
        figure.AddChild(rig);
        try
        {
            if (role.Guest) suit.Dress(assets, rig);
            else if (role != HeroRole.Sable && suit != HeroCostume.Default(role.Symbiote)) suit.Dress(assets, rig);
        }
        catch
        {
            figure.Free();
            throw;
        }
        var clip = role == HeroRole.Gwen ? GD.Load<AnimationLibrary>(GwenData.Moves).GetAnimation(GwenData.Idle) : assets.Borrow(model, GameAssets.Hash(idle))?.Clip;
        if (clip == null) return figure;
        clip.LoopMode = Animation.LoopModeEnum.Linear;
        var library = new AnimationLibrary();
        library.AddAnimation(idle, clip);
        var player = new AnimationPlayer { Name = "AnimationPlayer" };
        player.AddAnimationLibrary("", library);
        figure.AddChild(player);
        figure.Ready += () => player.Play(idle);
        return figure;
    }
}
