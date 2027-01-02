using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Frontend;

internal sealed partial class Portrait : Node
{
    private sealed record Shot(string Clip, float Time, float Turn, Vector2 Off, float Above, float Far, float Angle, string Bone = "");
    private sealed record Sitter(string Who, Shot Bust, Shot Figure);

    private static readonly Dictionary<HeroRole, Sitter> Sitters = new()
    {
        [HeroRole.Sable] = new("sable", new("ss_idl", 0f, -30f, new(0f, -0.032f), -0.1f, 2f, 18f, "head"), new("ss_jmpflipkck", 0.26f, -60f, new(0.476f, -0.288f), 0.3f, 6f, 18.4f)),
        [HeroRole.Carnage] = new(CarnageData.Name, new("cng_yank", 0.9f, -34f, new(0f, 0.005f), -0.1f, 1.9f, 18f, "head"), new("cng_slashlt6m", 0.15f, 60f, new(0.1f, -0.2f), 0.3f, 6f, 18.4f, "spine2")),
        [HeroRole.Rhino] = new(RhinoData.Name, new("rhinoidl", 0f, -30f, new(0f, 0.15f), -0.1f, 9f, 18f, "bip01 head"), new("rhinodashpch", 0.48f, -60f, new(0f, -0.35f), 0.3f, 19f, 18.4f, "bip01 spine2")),
        [HeroRole.Wolverine] = new(WolverineData.Name, new(WolverineData.Idle, 0f, -30f, new(0f, -0.03f), -0.1f, 2f, 18f, "head"), new("w_tableslash", 0.33f, 70f, new(0f, -0.25f), 0.3f, 6f, 18.4f, "spine2")),
        [HeroRole.Goblin] = new(GoblinData.Name, new("gg_taunt_1", 0.2f, -30f, new(0f, 0.1f), -0.1f, 4.6f, 18f, "head"), new("gg_pch_rt", 0.5f, -60f, new(0f, -0.4f), 0.3f, 10f, 18.4f, "spine1")),
        [HeroRole.Electro] = new(ElectroData.Name, new("elcst_flyidl", 0f, -30f, new(0f, 0f), -0.1f, 2.4f, 18f, "head"), new("elcst_flyrtbolt_fire", 0.27f, 50f, new(0f, -0.4f), 0.3f, 7f, 18.4f, "spine1")),
        [HeroRole.Octopus] = new(ElectroData.Name, new("idle", 0f, -30f, new(0f, 0.02f), -0.1f, 2.5f, 18f, "head"), new("combo1", 0.25f, 30f, new(0f, -0.2f), 0.3f, 13f, 18.4f, "spine1")),
        [HeroRole.Boomerang] = new(BoomerangData.Name, new(BoomerangData.Idle, 0f, -30f, new(0f, 0f), -0.1f, 2f, 18f, "head"), new("boom_boomthrow", 0.4f, 50f, new(0f, -0.3f), 0.3f, 6.4f, 18.4f, "spine1")),
        [HeroRole.Torch] = new(TorchData.Name, new(TorchData.Idle, 0f, -30f, new(0f, 0f), -0.1f, 2f, 18f, "head"), new("js_win01", 0.5f, 25f, new(0f, -0.3f), 0.3f, 6.6f, 18.4f, "spine1")),
        [HeroRole.Agent] = new(ShieldData.Name, new(ShieldData.Idle, 0f, -30f, new(0f, 0f), -0.1f, 2f, 18f, "head"), new(ShieldData.Idle, 0.5f, 25f, new(0f, -0.3f), 0.3f, 6.4f, 18.4f, "spine1")),
        [HeroRole.Gunner] = Merc(-30f), [HeroRole.Shotgunner] = Merc(28f), [HeroRole.Grenadier] = Merc(-18f), [HeroRole.Rifleman] = Merc(36f),
        [HeroRole.RollerThug] = new("GANG_SRK_BASE", new("gss_idlnm", 0f, -28f, new(0f, 0f), -0.1f, 2f, 18f, "head"), new("gss_charge", 0.6f, 25f, new(0f, -0.3f), 0.3f, 6.6f, 18.4f, "spine1")),
        [HeroRole.RollerLieutenant] = new("Gang_SRK_LT", new("gsb_idlnm", 0f, 25f, new(0f, 0f), -0.1f, 2.3f, 18f, "head"), new("gbs_heycomehere", 0.8f, -25f, new(0f, -0.3f), 0.3f, 7f, 18.4f, "spine1")),
        [HeroRole.RollerBoss] = new("Gang_SRK_boss", new("gbs_idlnm", 0f, -25f, new(0f, 0f), -0.1f, 2.3f, 18f, "head"), new("gbs_letsfight1", 1.7f, 25f, new(0f, -0.3f), 0.3f, 7f, 18.4f, "spine1")),
        [HeroRole.MeiThug] = new("GANG_FTB_BASE", new("gftbb_idl", 0f, -30f, new(0f, 0f), -0.1f, 2f, 18f, "head"), new("gftbb_tonfuattack2", 0.8f, 40f, new(0f, -0.3f), 0.3f, 6.6f, 18.4f, "spine1")),
        [HeroRole.MeiLieutenant] = new("Gang_FTB_LT", new("gbs_idlnm", 0f, 25f, new(0f, 0f), -0.1f, 2.5f, 18f, "head"), new("gftbl_sweep", 0.7f, -25f, new(0f, -0.3f), 0.3f, 7.4f, 18.4f, "spine1")),
        [HeroRole.MeiBoss] = new("Gang_FTB_boss", new("gftboss_idlnm", 0f, -28f, new(0f, 0f), -0.1f, 1.8f, 18f, "head"), new("gftboss_idl", 0.3f, 35f, new(0f, -0.25f), 0.3f, 6f, 18.4f, "spine1")),
        [HeroRole.Officer] = new(OfficerData.Name, new(OfficerData.Idle, 0f, -30f, new(0f, 0f), -0.1f, 2f, 18f, "head"), new(OfficerData.Idle, 0.5f, 25f, new(0f, -0.3f), 0.3f, 6.4f, 18.4f, "spine1")),
        [HeroRole.Shocker] = new(ShockerData.Name, new(ShockerData.Idle, 0f, -30f, new(0f, 0f), -0.1f, 2f, 18f, "head"), new(ShockerData.Idle, 0.5f, 25f, new(0f, -0.3f), 0.3f, 6.4f, 18.4f, "spine1")),
        [HeroRole.Beetle] = new(BeetleData.Name, new("btl_idl", 0f, -30f, new(0f, 0f), -0.1f, 2.4f, 18f, "head"), new("btl_flycharge", 0.2f, 50f, new(0f, -0.58f), 0.3f, 7.5f, 18.4f, "spine1"))
    };

    private sealed class Album
    {
        public SubViewport? Bust, Small;
        public Texture2D? Figure;
        public int Waits = 3;
    }

    private readonly Dictionary<(HeroRole, HeroCostume), Album> _albums = [];

    private static readonly Vector2I Tall = new(128, 256), Wide = new(160, 128);
    private const float Edge = 3.2f;
    private static readonly Color Rim = Color.Color8(203, 203, 208);

    public (Texture2D? Bust, Texture2D? Figure) Of(HeroRole? role, HeroCostume? suit) => role != null && suit != null && _albums.GetValueOrDefault((role, suit)) is { } album ? (album.Bust?.GetTexture(), album.Figure) : (null, null);

    public Portrait() => (Name, ProcessMode) = ("Portrait", ProcessModeEnum.Always);

    public void Take(GameAssets assets, HeroRole role, HeroCostume suit)
    {
        if (_albums.ContainsKey((role, suit)) || DisplayServer.GetName() == "headless" || !Sitters.TryGetValue(role, out var sitter)) return;
        string home = role.Pack;
        if (suit.Stands is { } own)
        {
            home = own.Pack;
            if (!own.Model.Equals(sitter.Who, StringComparison.OrdinalIgnoreCase)) sitter = suit == HeroCostume.Officer[1] ? new(own.Model, sitter.Bust with { Clip = own.Clip, Far = 2.5f }, sitter.Figure with { Clip = own.Clip, Far = 7.6f, Off = new(0f, -0.22f) }) :
                new(own.Model, sitter.Bust with { Clip = own.Clip }, sitter.Figure with { Clip = own.Clip });
        }
        if (suit.Figure.Length > 0 && role == HeroRole.Electro) sitter = new(sitter.Who, sitter.Bust with { Clip = "idle", Far = 2.3f }, sitter.Figure with { Clip = "storm", Time = 0.5f });
        var album = _albums[(role, suit)] = new Album();
        try
        {
            album.Bust = Shoot(assets, role, suit, home, sitter, sitter.Bust, Tall);
            album.Small = Shoot(assets, role, suit, home, sitter, sitter.Figure, Wide);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            GD.PushWarning($"[Frontend] The picture of {role.Title}: {e.Message}");
        }
    }

    private static Sitter Merc(float turn) => new(MercData.Model, new(MercData.Idle, 0f, turn, new(0f, 0f), -0.1f, 2.1f, 18f, "head"), new(MercData.Idle, 0.5f, -turn, new(0f, -0.25f), 0.3f, 6.6f, 18.4f, "spine1"));

    private SubViewport Shoot(GameAssets assets, HeroRole role, HeroCostume suit, string home, Sitter sitter, Shot shot, Vector2I size)
    {
        if (!assets.TryGet($"game://packs/pc/{home}.PCPACK", out var pack) || pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(sitter.Who)) is not { } model)
            throw new InvalidDataException("the model isn't there.");
        var view = new SubViewport { Size = size, TransparentBg = true, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        AddChild(view);
        var cap = role == HeroRole.Officer ? OfficerData.Cap(assets, pack) : role.Hired ? MercData.Dressed(assets, pack, role) : role.Ganged ? GangData.Dressed(assets, pack, suit) : null;
        var body = assets.Build(model, out _, out _, animate: false, parts: cap?.Parts);
        if (cap != null) Wardrobe.Dress(body.GetNode<MeshInstance3D>("Geometry"), Wardrobe.AllPictures(assets, pack, model), cap, role.Ganged ? suit.Cut : OfficerData.Badge);
        if (suit.Figure.Length > 0 && body is Skeleton3D frame) GuestFigure.Dress(assets, frame, suit.Figure, suit.Pack);
        view.AddChild(body);
        var middle = Vector3.Zero;
        if (body is Skeleton3D rig && (suit.Figure.Length > 0 ? role == HeroRole.Octopus ? OctopusData.Clip(shot.Clip) : ClassicData.Clip(shot.Clip) : assets.Borrow(model, GameAssets.Hash(shot.Clip))?.Clip) is { } pose)
        {
            for (int track = 0; track < pose.GetTrackCount(); ++track)
            {
                var path = pose.TrackGetPath(track);
                if (pose.TrackGetType(track) == Animation.TrackType.Value && rig.GetNodeOrNull(path.GetName(path.GetNameCount() - 1).ToString()) is SymbioteChain chain)
                    chain.Set(path.GetSubName(0), pose.ValueTrackInterpolate(track, shot.Time));
                if (rig.FindBone(path.GetConcatenatedSubNames()) is not (>= 0 and var bone)) continue;
                if (pose.TrackGetType(track) == Animation.TrackType.Rotation3D) rig.SetBonePoseRotation(bone, pose.RotationTrackInterpolate(track, shot.Time).Normalized());
                else if (pose.TrackGetType(track) == Animation.TrackType.Position3D) rig.SetBonePosePosition(bone, pose.PositionTrackInterpolate(track, shot.Time));
            }
            if (shot.Bone != "" && rig.FindBone(shot.Bone) is >= 0 and var top) middle = rig.Transform * rig.GetBoneGlobalPose(top).Origin;
        }
        middle.Y += shot.Off.Y;
        var eye = new Camera3D { Fov = shot.Angle, HOffset = shot.Off.X, Current = true };
        view.AddChild(eye);
        eye.LookAtFromPosition(middle + Vector3.Forward.Rotated(Vector3.Up, Mathf.DegToRad(shot.Turn)) * shot.Far + Vector3.Up * shot.Above, middle);
        return view;
    }

    public override void _Process(double delta)
    {
        foreach (var album in _albums.Values)
        {
            if (album.Small is not { } small || --album.Waits > 0) continue;
            using var taken = small.GetTexture().GetImage();
            if (taken != null && !taken.IsEmpty()) album.Figure = Cut(taken);
            small.QueueFree();
            album.Small = null;
        }
    }

    private static ImageTexture Cut(Image taken)
    {
        taken.Convert(Image.Format.Rgba8);
        int wide = taken.GetWidth(), high = taken.GetHeight(), reach = Mathf.CeilToInt(Edge + 1f);
        var from = taken.GetData();
        var to = new byte[from.Length];
        float Solid(int x, int y) => x < 0 || y < 0 || x >= wide || y >= high ? 0f : from[(y * wide + x) * 4 + 3] / 255f;
        for (int y = 0; y < high; ++y)
            for (int x = 0; x < wide; ++x)
            {
                float edge = 0f;
                for (int dy = -reach; dy <= reach; ++dy)
                    for (int dx = -reach; dx <= reach; ++dx)
                        edge = MathF.Max(edge, Solid(x + dx, y + dy) * Math.Clamp(Edge + 0.5f - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f));
                int at = (y * wide + x) * 4;
                float own = Solid(x, y);
                byte Of(int i, float rim) => (byte)Mathf.RoundToInt(own > 0f ? Mathf.Lerp(rim * 255f, MathF.Min(255f, from[at + i] / own), own) : rim * 255f);
                (to[at], to[at + 1], to[at + 2], to[at + 3]) = (Of(0, Rim.R), Of(1, Rim.G), Of(2, Rim.B), (byte)Mathf.RoundToInt(255f * MathF.Max(edge, own)));
            }
        using var cut = Image.CreateFromData(wide, high, false, Image.Format.Rgba8, to);
        return ImageTexture.CreateFromImage(cut);
    }
}
