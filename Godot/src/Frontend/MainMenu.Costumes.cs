using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    private const string SelectCharacter = "SELECT CHARACTER";
    private const int SuitSize = 30, FacesShown = 6;
    private const float Tilt = 0.08f, Before = 2.5f;
    private static readonly Rect2 PreviewArea = new(187, 134, 392, 248), Above = new(44, 38, 60, 60), Below = new(44, 408, 60, 60);

    private HeroRole[] _cast = [];
    private readonly Dictionary<HeroRole, HeroCostume[]> _closets = [];
    private readonly Dictionary<HeroRole, int> _tried = [];
    private readonly Dictionary<(HeroRole, HeroCostume), Node3D?> _figures = [];
    private SubViewport? _preview;
    private Node3D? _turntable;
    private bool _outfitReady;
    private int _topFace;

    private HeroRole Looked => _cast[_selection];
    private HeroCostume[] Outfits => _closets[Looked];
    private HeroCostume Outfit => Outfits[_tried[Looked]];

    private void OpenCharacters()
    {
        if (_city?.CanSwitchHero != true) return;
        CloseCostumes();
        foreach (var role in _city.Roles)
        {
            var suits = _city.Wardrobe(role);
            if (suits.Length == 0) continue;
            _closets[role] = suits;
            _tried[role] = Math.Max(0, Array.IndexOf(suits, _city.Worn(role)));
        }
        _cast = [.. _city.Roles.Where(_closets.ContainsKey)];
        if (_cast.Length == 0) return;
        Enter(Screen.Characters, Math.Max(0, Array.IndexOf(_cast, _city.Role)));
        _preview = new SubViewport
        {
            Name = "CharacterPreview", Size = (Vector2I)(PreviewArea.Size * 2f), TransparentBg = true, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            ProcessMode = ProcessModeEnum.Always, HandleInputLocally = true
        };
        AddChild(_preview);
        _turntable = new Node3D { Name = "Model" };
        _preview.AddChild(_turntable);
        _preview.AddChild(new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Rotation = new Vector3(-Tilt, Mathf.Pi, 0f), Current = true });
        ShowOutfit();
    }

    private void ShowOutfit()
    {
        if (_turntable == null) return;
        _topFace = Math.Clamp(_topFace, Math.Max(0, _selection - FacesShown + 1), Math.Min(_selection, Math.Max(0, _cast.Length - FacesShown)));
        var key = (Looked, Outfit);
        if (!_figures.TryGetValue(key, out var figure))
        {
            try { figure = HeroFigure.Stand(_panel.Assets, Looked, Outfit); }
            catch (Exception e) { GD.PushWarning($"[Characters] Cannot show {Looked.Name} in {Outfit.Pack}. {e.Message}"); }
            _figures[key] = figure;
            if (figure != null) _turntable.AddChild(figure);
        }
        foreach (var other in _figures.Values.OfType<Node3D>()) other.Visible = other == figure;
        _outfitReady = figure != null;
        _turntable.Rotation = new Vector3(0f, -0.25f, 0f);
        bool several = Outfits.Length > 1;
        var camera = _preview!.GetChild<Camera3D>(1);
        bool stout = Outfit == HeroCostume.Officer[1];
        camera.Size = stout ? 2.6f : Looked == HeroRole.Octopus ? 3.7f : Looked == HeroRole.Carnage ? 2.45f : Looked == HeroRole.Rhino ? 5.9f : Looked == HeroRole.Goblin ? 3.9f : Looked == HeroRole.Wolverine ? 1.95f : Looked.Symbiote ? 3.05f : Looked.Guest ? 2.6f : several ? 2.35f : 2.25f;
        camera.Position = new Vector3(0f, (stout ? 0.02f : Looked == HeroRole.Octopus ? 0.5f : Looked == HeroRole.Rhino ? 0.28f : Looked == HeroRole.Goblin ? 0.12f : Looked == HeroRole.Wolverine ? -0.05f : Looked.Guest ? 0.04f : several ? -0.045f * camera.Size : 0f) + Before * MathF.Tan(Tilt), -Before);
        QueueRedraw();
    }

    private void TryOutfit(int index)
    {
        if (index == _tried[Looked]) return;
        _tried[Looked] = index;
        ShowOutfit();
        Sound("FE_MM_UDSCROLL");
    }

    private void CloseCostumes()
    {
        _preview?.QueueFree();
        (_preview, _turntable, _outfitReady, _cast) = (null, null, false, []);
        _figures.Clear();
        _closets.Clear();
        _tried.Clear();
    }

    private void PickCharacter()
    {
        if (!_outfitReady || _city == null) return;
        bool same = Looked == _city.Role && Outfit == _city.Worn(Looked);
        if (!same && !_city.ChooseHero(Looked, Outfit)) return;
        Sound(same ? "FE_MM_BACK" : "FE_MM_ACCEPT");
        PlayCity(false);
    }

    private Rect2 Slot(int index) => new(52, 96 + 54 * (index - _topFace), 44, 44);
    private int LastFace => Math.Min(_cast.Length, _topFace + FacesShown);

    private const int Roomy = 7;
    private Rect2 SuitSlot(int index)
    {
        int size = Outfits.Length > Roomy ? SuitSize - 3 : SuitSize;
        return new(197 + (size + (Outfits.Length > Roomy ? 7 : 8)) * index, 344 + (SuitSize - size) / 2, size, size);
    }

    private int CharacterHit(Vector2 point)
    {
        for (int i = _topFace; i < LastFace; ++i)
            if (Slot(i).Grow(5).HasPoint(point)) return i;
        return PreviewArea.HasPoint(point) ? _selection : -1;
    }

    private int FurtherHit(Vector2 point)
    {
        point = (point - Origin) / Zoom;
        return _topFace > 0 && Above.Grow(-10).HasPoint(point) ? _topFace - 1 : LastFace < _cast.Length && Below.Grow(-10).HasPoint(point) ? LastFace : -1;
    }

    private int SuitHit(Vector2 point)
    {
        point = (point - Origin) / Zoom;
        for (int i = 0; Outfits.Length > 1 && i < Outfits.Length; ++i)
            if (SuitSlot(i).Grow(4).HasPoint(point)) return i;
        return -1;
    }

    private void DrawCharacters()
    {
        var panel = _panel.Costumes;
        if (panel != null)
        {
            panel.Clear();
            for (int i = 0; i < 16; i++)
                if (i is not (1 or 2 or 9)) panel.Show(i);
            panel.Paint(this, Wide);
        }
        else
        {
            DrawRect(new Rect2(0, 0, 640, 480), new Color("34343d"));
            DrawRect(PreviewArea.Grow(3), Colors.Black);
            DrawRect(PreviewArea, new Color("636372"));
        }
        if (_cast.Length == 0) return;
        var (role, suit, suits) = (Looked, Outfit, Outfits);
        bool played = role == _city!.Role;

        if (_outfitReady) DrawTextureRect(_preview!.GetTexture(), PreviewArea, false);
        else _panel.Body.Write(this, "CHARACTER UNAVAILABLE", PreviewArea.GetCenter(), 1, Colors.White, true);

        if (suits.Length > 1) DrawSuit(suit, new Rect2(134, 49, 80, 80));
        else DrawFace(role, new Rect2(134, 49, 80, 80));
        if (Ui.GameArt.Picture("i_pm_arrow") is { } arrow)
        {
            if (_topFace > 0) DrawTextureRect(arrow, Above, false);
            if (LastFace < _cast.Length) DrawTextureRect(arrow, Below with { Size = new Vector2(Below.Size.X, -Below.Size.Y) }, false);
        }
        for (int i = _topFace; i < LastFace; i++)
        {
            Frame(Slot(i), i == _selection, 5, 3);
            DrawFace(_cast[i], Slot(i));
            if (_cast[i] == _city.Role) Badge(Slot(i).End - new Vector2(4, 4), 1f);
        }
        for (int i = 0; suits.Length > 1 && i < suits.Length; ++i)
        {
            Frame(SuitSlot(i), suits[i] == suit, 4, 2);
            DrawSuit(suits[i], SuitSlot(i));
            if (played && suits[i] == _city.Worn(role)) Badge(SuitSlot(i).End - new Vector2(3, 3), 0.7f);
        }

        _panel.Title.Write(this, SelectCharacter, new Vector2(231, 28), 1.14f, Colors.White, false, 340);
        _panel.Title.Write(this, role.Title, new Vector2(231, 82), 0.89f, Colors.White, false, 284);
        _panel.Body.Write(this, $"{_selection + 1} / {_cast.Length}", new Vector2(560, 88), 0.85f, Colors.White, true);
        if (played && suit == _city.Worn(role)) _panel.Body.Write(this, "PLAYING", new Vector2(226, 140), 0.76f, Lit);
        if (suits.Length > 1) _panel.Body.Write(this, "<  " + SuitName(suit) + "  >", new Vector2(193, 320), 0.76f, Colors.White);
    }

    private string SuitName(HeroCostume suit) => suit.Title.Length > 0 ? suit.Title : suit.Label == 0 ? "VENOM SPIDER" : _panel.Text(suit.Label).Replace("\\n", " ");

    private void Frame(Rect2 slot, bool lit, float outer, float inner)
    {
        DrawRect(slot.Grow(outer), lit ? Colors.White : Colors.Black);
        DrawRect(slot.Grow(inner), new Color(lit ? "631515" : "33333b"));
    }

    private void Badge(Vector2 at, float size)
    {
        DrawCircle(at, 9 * size, Colors.Black, true, -1, true);
        DrawPolyline([at + new Vector2(-5, 0) * size, at + new Vector2(-1, 4) * size, at + new Vector2(5, -4) * size], Colors.White, 2.5f * size, true);
    }

    private void DrawFace(HeroRole role, Rect2 bounds)
    {
        if (_city?.HeroPortrait(role.Name) is { } face) DrawTextureRect(face, bounds, false);
        else _panel.Body.Write(this, role.Title[..1], bounds.GetCenter() - Vector2.Down * 10, 1, Colors.White, true);
    }

    private void DrawSuit(HeroCostume suit, Rect2 bounds)
    {
        if (suit.Figure.Length > 0 && GuestFigure.Portrait(suit.Figure) is { } bust)
        {
            DrawTextureRect(bust, bounds, false);
            return;
        }
        if (suit.Bust.Length > 0 && ResourceLoader.Exists(suit.Bust))
        {
            DrawTextureRect(GD.Load<Texture2D>(suit.Bust), bounds, false);
            return;
        }
        if (!_panel.CostumeIcons.TryGetValue(suit.Icon, out var icon) && (icon = suit.Stands != null ? _city?.Picture(suit.Icon) : null) == null)
        {
            _panel.Body.Write(this, (Array.IndexOf(Outfits, suit) + 1).ToString(), bounds.GetCenter() - Vector2.Down * 10, 1, Colors.White, true);
            return;
        }
        if (suit.Icon != "FX_TRICKSPIDER")
        {
            DrawTextureRect(icon, bounds, false);
            return;
        }
        DrawRect(bounds, new Color("85bbd7"));
        var half = bounds.Size * new Vector2(0.46f, 0.92f);
        var at = bounds.GetCenter() - Vector2.Down * (half.Y * 0.5f);
        DrawTextureRect(icon, new Rect2(at, half), false);
        DrawTextureRect(icon, new Rect2(at - Vector2.Right * half.X, new Vector2(-half.X, half.Y)), false);
    }
}
