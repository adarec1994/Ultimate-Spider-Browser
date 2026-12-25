using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Frontend;

internal sealed partial class Portrait : Node
{
    private const string Pack = "PK_V04_VENOM_VS_SILVER_SABLE", Who = "sable";
    private static readonly Vector2I Tall = new(128, 256), Wide = new(160, 128);
    private const float Edge = 3.2f;
    private static readonly Color Rim = Color.Color8(203, 203, 208);

    private SubViewport? _bust, _small;
    private int _waits;
    public Texture2D? Bust => _bust?.GetTexture();
    public Texture2D? Figure { get; private set; }

    public Portrait() => (Name, ProcessMode) = ("Portrait", ProcessModeEnum.Always);

    public void Take(GameAssets assets)
    {
        if (_bust != null || DisplayServer.GetName() == "headless") return;
        try
        {
            _bust = Shoot(assets, Tall, "ss_idl", 0f, -30f, new Vector2(0f, -0.032f), -0.1f, 2f, 18f, true);
            _small = Shoot(assets, Wide, "ss_jmpflipkck", 0.26f, -60f, new Vector2(0.476f, -0.288f), 0.3f, 6f, 18.4f, false);
            _waits = 3;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            GD.PushWarning($"[Frontend] Silver Sable's picture: {e.Message}");
        }
    }

    private SubViewport Shoot(GameAssets assets, Vector2I size, string clip, float time, float turn, Vector2 off, float above, float far, float angle, bool head)
    {
        if (!assets.TryGet($"game://packs/pc/{Pack}.PCPACK", out var pack) || pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(Who)) is not { } model)
            throw new InvalidDataException("she isn't there.");
        var view = new SubViewport { Size = size, TransparentBg = true, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        AddChild(view);
        var body = assets.Build(model, out _, out _, animate: false);
        view.AddChild(body);
        var middle = Vector3.Zero;
        if (body is Skeleton3D rig && assets.Borrow(model, GameAssets.Hash(clip)) is var (_, pose, _))
        {
            for (int track = 0; track < pose.GetTrackCount(); ++track)
            {
                if (rig.FindBone(pose.TrackGetPath(track).GetConcatenatedSubNames()) is not (>= 0 and var bone)) continue;
                if (pose.TrackGetType(track) == Animation.TrackType.Rotation3D) rig.SetBonePoseRotation(bone, pose.RotationTrackInterpolate(track, time).Normalized());
                else if (pose.TrackGetType(track) == Animation.TrackType.Position3D) rig.SetBonePosePosition(bone, pose.PositionTrackInterpolate(track, time));
            }
            if (head && rig.FindBone("head") is >= 0 and var top) middle = rig.Transform * rig.GetBoneGlobalPose(top).Origin;
        }
        middle.Y += off.Y;
        var eye = new Camera3D { Fov = angle, HOffset = off.X, Current = true };
        view.AddChild(eye);
        eye.LookAtFromPosition(middle + Vector3.Forward.Rotated(Vector3.Up, Mathf.DegToRad(turn)) * far + Vector3.Up * above, middle);
        return view;
    }

    public override void _Process(double delta)
    {
        if (_waits <= 0 || --_waits > 0 || _small == null) return;
        using var taken = _small.GetTexture().GetImage();
        if (taken != null && !taken.IsEmpty()) Figure = Cut(taken);
        _small.QueueFree();
        _small = null;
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
