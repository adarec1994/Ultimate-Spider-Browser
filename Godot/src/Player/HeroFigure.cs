using Godot;
using SpiderBrowser.Models;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class HeroFigure
{
    private static (string Model, string Clip) Of(HeroRole role) => role == HeroRole.Sable ? ("sable", "ss_idl") : role == HeroRole.Carnage ? (CarnageData.Name, CarnageData.Idle) : role == HeroRole.Rhino ? (RhinoData.Name, RhinoData.Idle) : role == HeroRole.Goblin ? (GoblinData.Name, GoblinData.Idle) : role == HeroRole.Wolverine ? (WolverineData.Name, WolverineData.Idle) : role == HeroRole.Electro || role == HeroRole.Octopus ? (ElectroData.Name, ElectroData.Idle) : role == HeroRole.Boomerang ? (BoomerangData.Name, BoomerangData.Idle) : role == HeroRole.Shocker ? (ShockerData.Name, ShockerData.Idle) : role == HeroRole.Torch ? (TorchData.Name, TorchData.Stands) : role == HeroRole.Agent ? (ShieldData.Name, ShieldData.Idle) : role == HeroRole.Officer ? (OfficerData.Name, OfficerData.Idle) : role.Hired ? (MercData.Model, MercData.Idle) : role.Ganged ? GangData.Stands(role) : role == HeroRole.Beetle ? (BeetleData.Name, "btl_idl") : (role.Pack, role.Pack == "VENOM" ? "venidl" : "usmidl");

    internal static Node3D Stand(GameAssets assets, HeroRole role, HeroCostume suit)
    {
        var (name, idle) = Of(role);
        string home = role.Pack;
        if (suit.Stands is { } own) (home, name, idle) = (own.Pack, own.Model, own.Clip);
        if (!assets.TryGet($"game://packs/pc/{home}.PCPACK", out var pack) || pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(name)) is not { } model ||
            assets.Puppet(model, (role == HeroRole.Officer ? OfficerData.Cap(assets, pack) : role.Hired ? MercData.Dressed(assets, pack, role) : role.Ganged ? GangData.Dressed(assets, pack, suit) : null)?.Parts, out _, out _) is not { } rig) throw new InvalidDataException($"Missing {name} model.");
        var figure = new Node3D { Name = role.Name };
        figure.AddChild(rig);
        try
        {
            if (role == HeroRole.Officer) Wardrobe.Dress(rig.GetNode<MeshInstance3D>("Geometry"), Wardrobe.AllPictures(assets, pack, model), OfficerData.Cap(assets, pack), OfficerData.Badge);
            else if (role.Hired) MercData.Arm(assets, pack, role, rig);
            else if (role.Ganged)
            {
                if (GangData.Dressed(assets, pack, suit) is { } worn) Wardrobe.Dress(rig.GetNode<MeshInstance3D>("Geometry"), Wardrobe.AllPictures(assets, pack, model), worn, suit.Cut);
                GangData.Arm(assets, pack, role, rig);
            }
            else if (role.Guest) suit.Dress(assets, rig);
            else if (suit.Figure.Length > 0) GuestFigure.Dress(assets, rig, suit.Figure, suit.Pack);
            else if (!role.Roams && suit != HeroCostume.Default(role.Symbiote)) suit.Dress(assets, rig);
        }
        catch
        {
            figure.Free();
            throw;
        }
        var clip = role.Kit is { } kit ? GD.Load<AnimationLibrary>(kit.Moves).GetAnimation(kit.Clip("idle")) : suit.Figure.Length > 0 && role == HeroRole.Octopus ? OctopusData.Clip("idle") : suit.Figure.Length > 0 && role == HeroRole.Electro ? ClassicData.Clip("idle") : assets.Borrow(model, GameAssets.Hash(idle))?.Clip;
        if (clip == null) return figure;
        clip.LoopMode = Animation.LoopModeEnum.Linear;
        if (role == HeroRole.Carnage) CarnageWisps.Grow(rig, assets, model, bone => Carnage.Stance(clip, rig, bone, 0f));
        var library = new AnimationLibrary();
        library.AddAnimation(idle, clip);
        var player = new AnimationPlayer { Name = "AnimationPlayer" };
        player.AddAnimationLibrary("", library);
        figure.AddChild(player);
        figure.Ready += () => player.Play(idle);
        return figure;
    }
}
