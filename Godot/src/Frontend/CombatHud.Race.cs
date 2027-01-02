using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend;

public partial class CombatHud
{
    private const float Track = 226f, BadgeWide = 70f;
    private const int BadgeSize = 256;
    private static readonly Color Rim = Color.Color8(0xA8, 0xA8, 0xA8);
    private static readonly Rect2I Face = new(2, 8, 56, 56);
    private readonly Dictionary<HeroRole, Texture2D?> _badges = [];

    internal static Color Tint(HeroRole role) => role == HeroRole.Carnage ? CarnageMark.Light : role == HeroRole.Rhino ? RhinoMark.Light : role == HeroRole.Goblin ? GoblinMark.Light : role == HeroRole.Electro ? ElectroMark.Light : role == HeroRole.Octopus ? OctopusMark.Light : role == HeroRole.Boomerang ? BoomerangMark.Light : role == HeroRole.Shocker ? ShockerMark.Light : role.Hired ? MercMark.Light : role.Ganged ? GangMark.Light(role) : role == HeroRole.Officer ? CopMark.Light : role == HeroRole.Agent ? ShieldMark.Light : role == HeroRole.Torch ? TorchMark.Light : role == HeroRole.Wolverine ? WolverineMark.Light : role == HeroRole.Beetle ? BeetleMark.Light : role.Symbiote ? Color.Color8(0xB0, 0x8C, 0xE8) : role == HeroRole.Sable ? Color.Color8(0xD8, 0xDC, 0xE4) : role.Kit is { } kit ? kit.Tint : Color.Color8(0x7C, 0xC4, 0xF0);

    private Texture2D? _classicBadge;
    private static bool Classic(Ally ally) => ally.Role == HeroRole.Electro && ally.Suit == HeroCostume.Electro[1];

    internal Texture2D? Badge(HeroRole role, bool classic = false)
    {
        if (classic) return _classicBadge ??= GaugeOf(role, 0, false, ClassicData.Figure)?.Picture("HG_hero_spiderman_icon")?.GetImage() is { } mask ? Ringed(mask, Tint(role)) : null;
        if (_badges.TryGetValue(role, out var badge)) return badge;
        if (!role.Guest && !role.Roams) return _badges[role] = Panel("race_meter")?.Picture(role.Symbiote ? "rm_venom_player_icon" : "rm_spidey_player_icon");
        if (role.Guest && GuestFigure.Art(role.Figure, "race")?.GetImage() is { } shot) return _badges[role] = Ringed(shot, Tint(role), true);
        var face = GaugeOf(role, 0)?.Picture(role == HeroRole.Sable ? "HG_TP_sable_icon" : role.Symbiote ? "HG_hero_venom_icon" : "HG_hero_spiderman_icon");
        return _badges[role] = face?.GetImage() is { } image ? Ringed(role == HeroRole.Carnage ? image.GetRegion(Face) : image, Tint(role)) : null;
    }

    private static Texture2D Ringed(Image face, Color tint, bool whole = false)
    {
        const float outer = BadgeSize * 0.2643f, ring = outer * 0.875f, inside = outer * 0.79f;
        face = (Image)face.Duplicate();
        if (face.IsCompressed()) face.Decompress();
        face.ClearMipmaps();
        face.Convert(Image.Format.Rgba8);
        var used = whole ? new Rect2I(Vector2I.Zero, face.GetSize()) : face.GetUsedRect();
        var head = face.GetRegion(used);
        float grow = inside * 2f * (whole ? 1f : 1.06f) / Math.Max(used.Size.X, used.Size.Y);
        head.Resize(Math.Max(1, (int)(used.Size.X * grow)), Math.Max(1, (int)(used.Size.Y * grow)), Image.Interpolation.Cubic);
        var made = Image.CreateEmpty(BadgeSize, BadgeSize, false, Image.Format.Rgba8);
        var middle = Vector2.One * (BadgeSize * 0.5f);
        var corner = new Vector2I((BadgeSize - head.GetWidth()) / 2, whole ? (BadgeSize - head.GetHeight()) / 2 : (int)(middle.Y + inside * 1.1f) - head.GetHeight());
        for (int y = 0; y < BadgeSize; ++y)
            for (int x = 0; x < BadgeSize; ++x)
            {
                float far = new Vector2(x + 0.5f, y + 0.5f).DistanceTo(middle);
                if (far > outer + 1f) continue;
                var color = tint.Lerp(tint.Darkened(0.45f), Math.Clamp((x - middle.X) / (2f * inside) + 0.5f, 0f, 1f));
                var at = new Vector2I(x, y) - corner;
                if (at.X >= 0 && at.Y >= 0 && at.X < head.GetWidth() && at.Y < head.GetHeight() && head.GetPixelv(at) is { A: > 0f } over) color = color.Lerp(new Color(over, 1f), over.A);
                color = color.Lerp(Colors.Black, Math.Clamp(far - inside + 0.5f, 0f, 1f)).Lerp(Rim, Math.Clamp(far - ring + 0.5f, 0f, 1f));
                color.A = Math.Clamp(outer - far + 0.5f, 0f, 1f);
                made.SetPixel(x, y, color);
            }
        made.GenerateMipmaps();
        return ImageTexture.CreateFromImage(made);
    }

    internal void Head(CanvasItem canvas, Transform2D page, HeroRole role, Vector2 at, float size, bool classic = false)
    {
        if (Badge(role, classic) is not { } badge) return;
        float wide = BadgeWide * size;
        canvas.DrawSetTransformMatrix(page);
        canvas.DrawTextureRect(badge, new Rect2(at - Vector2.One * (wide * 0.5f), Vector2.One * wide), false);
        canvas.DrawSetTransformMatrix(Transform2D.Identity);
    }

    private HudPanel? Racers((HeroRole Role, float At)[] mates)
    {
        string key = "race_meter/" + string.Join("/", mates.Select(m => m.Role.Name));
        if (!_panels.TryGetValue(key, out var panel)) _panels[key] = panel = HudPanel.Racers(_assets, [.. mates.Select(m => Tint(m.Role))]);
        return panel;
    }

    internal bool DrawRacers(CanvasItem canvas, Transform2D page, float time, string runner, string rival, float own, float boss, HeroRole self, (HeroRole Role, float At)[] mates)
    {
        if ((mates.Length == 0 ? Panel("race_meter") : Racers(mates)) is not { } panel) return false;
        bool settled = time >= panel.Length(0), badged = settled && (self.Guest || self.Roams);
        panel.Draw(canvas, page, 0, time, shown: name =>
        {
            if (name.StartsWith("mate/")) return !name.Contains("_player_") || name.EndsWith($"/rm_{runner}_player_back");
            return !name.EndsWith("_icon") && !name.Contains("_player_") && !name.Contains("_comp_") ||
                name == $"rm_{runner}_player_icon" && !badged || name == $"rm_{runner}_player_back" || name == $"rm_{rival}_comp_icon" || name == $"rm_{rival}_comp_back";
        }, moved: name => name.EndsWith("_player_icon") ? new Vector2(Track * own, 0f) : name.EndsWith("_comp_icon") ? new Vector2(Track * boss, 0f) : Vector2.Zero);
        if (badged) Head(canvas, page, self, new Vector2(350f + Track * own, 93f), 1f, _hero is Electro { Classic: true });
        for (int i = 0; settled && i < mates.Length; ++i) Head(canvas, page, mates[i].Role, new Vector2(350f + Track * mates[i].At, 93f + HudPanel.RaceRow * (i + 1)), 1f, _city.Others.Any(o => o.Role == mates[i].Role && Classic(o)));
        return true;
    }
}
