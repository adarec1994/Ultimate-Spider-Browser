using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    private sealed record Hall(int Title, string Panel, string Prefix, string Icon, string Unlocked, int Count, int FirstName);

    private static readonly Hall[] Halls =
    [
        new(310, "unlock_chars", "u_char_", "u_char_icon_{0:00}_0", "gv_unlockable_chars", 40, 325),
        new(311, "unlock_covers", "u_cov_", "u_cov_icon_{0:00}", "gv_unlockable_covers", 79, 0),
        new(312, "unlock_conarta", "u_conartA_", "u_conartA_icon_{0:00}", "gv_unlockable_concept", 19, 389),
        new(313, "unlock_costumes", "u_cost_", "u_cost_icon_{0:00}", "gv_unlockable_costumes", 6, 366),
        new(314, "unlock_landmarks", "u_land_", "u_land_icon_{0:00}", "gv_unlockable_landmark", 15, 374)
    ];
    private static readonly string[] Figures =
    [
        "alex_ohirn", "beetle_viewer", "boomerang", "carnage", "GMU_cop_fat", "Gang_Mercs_base", "Gang_Mercs_boss", "Gang_Mercs_LT", "eddie_brock", "eddie_brock_sr",
        "electro_nosuit", "electro_suit", "Gang_FTB_base", "Gang_FTB_boss", "Gang_FTB_LT", "nick_fury", "green_goblin", "johnny_storm", "kong", "liz_allen", "mary_jane",
        "peter_parker_viewer", "richard_parker", "rhino", "Gang_SRK_base", "Gang_SRK_boss", "Gang_SRK_LT", "sable", "GMU_sable_merc", "sharon_carter", "shield_agent", "shocker",
        "Gang_Skin_base", "Gang_Skin_boss", "Gang_Skin_LT", "ultimate_spiderman_vwr", "Toomes", "bolivar_trask_old", "venom_viewer", "wolverine"
    ];
    private static readonly string[] Suits = ["arachno_man", "peter_parker_viewer", "peter_hooded_viewer", "ultimate_spiderman_vwr", "usm_blacksuit", "usm_wrestling"];
    private static readonly string[] Wardrobe = ["arachno_man_costume", "peter_parker_costume", "peter_hooded_costume", "ultimate_spiderman", "usm_blacksuit_costume", "usm_wrestling_costume"];
    private const float Spin = 0.471239f;
    private static readonly Rect2 Stage = new(148, 80, 470, 340), Window = new(178, 125, 410, 270);

    private readonly Dictionary<string, HudPanel?> _halls = [];
    private readonly Dictionary<string, Texture2D?> _pictures = [];
    private int _hall, _art;
    private bool _fromGame;
    private Texture2D? _shown;
    private Node3D? _figure;

    private HudPanel? HallPanel(string name)
    {
        if (!_halls.TryGetValue(name, out var panel)) _halls[name] = panel = HudPanel.Load(_panel.Assets, name);
        return panel;
    }

    private Texture2D? Picture(string name)
    {
        if (_pictures.TryGetValue(name, out var known)) return known;
        uint hash = GameAssets.Hash(name);
        var entry = _panel.Assets.Resources.FirstOrDefault(e => e.Type == 6 && e.Hash == hash);
        return _pictures[name] = entry == null ? null : _panel.Assets.Texture(entry);
    }

    private bool Open(int item) => Tale?.Variable(Halls[_hall].Unlocked, item) is > 0f;

    private void OpenUnlockables()
    {
        _hall = 0;
        Enter(Screen.Unlockables);
    }

    private void ShowUnlockables()
    {
        if (_screen != Screen.City) return;
        PauseCity();
        OpenUnlockables();
    }

    private string[]? GalleryChoices(Screen screen) => screen switch
    {
        Screen.Unlockables => Array.ConvertAll(Halls, h => _panel.Text(h.Title)),
        Screen.Gallery => [.. Enumerable.Range(0, Halls[_hall].Count).Select(NameOf)],
        Screen.Art => [""],
        _ => null
    };

    private string NameOf(int item) => !Open(item) ? _panel.Text(324) : Halls[_hall].FirstName == 0 ? "" : _panel.Text(Halls[_hall].FirstName + item).Replace("\\n", " ");

    private bool AcceptGallery()
    {
        switch (_screen)
        {
            case Screen.Unlockables:
                Sound("FE_MM_ACCEPT");
                _hall = _selection;
                Enter(Screen.Gallery);
                Exhibit();
                return true;
            case Screen.Gallery:
                if (!Open(_selection)) return true;
                if (Halls[_hall].Title == 312)
                {
                    Sound("FE_MM_ACCEPT");
                    _art = 0;
                    Enter(Screen.Art, _selection);
                }
                else if (Halls[_hall].Title == 313 && Tale is { } story)
                {
                    Sound("FE_MM_ACCEPT");
                    CloseStage();
                    story.Wear(Wardrobe[_selection]);
                    PlayCity(false);
                }
                return true;
            case Screen.Art:
                Leaf(1);
                return true;
            default:
                return false;
        }
    }

    private bool BackGallery()
    {
        switch (_screen)
        {
            case Screen.Unlockables:
                Sound("FE_MM_BACK");
                PlayCity(false);
                return true;
            case Screen.Gallery:
                Sound("FE_MM_BACK");
                CloseStage();
                Enter(Screen.Unlockables, _hall);
                return true;
            case Screen.Art:
                Sound("FE_MM_BACK");
                int back = _selection;
                Enter(Screen.Gallery, back);
                Exhibit();
                return true;
            default:
                return false;
        }
    }

    private bool AdjustGallery(int by)
    {
        if (_screen == Screen.Art) Leaf(by);
        else if (_screen == Screen.Gallery) _turntable?.RotateY(by * Mathf.Pi / 6f);
        else return false;
        return true;
    }

    private string Sheet(int page) => $"U_I_CONARTB_M{_selection + 1:00}_{page + 1:00}";

    private void Leaf(int by)
    {
        int pages = 0;
        while (pages < 40 && Picture(Sheet(pages)) != null) ++pages;
        if (pages == 0) return;
        _art = Mathf.PosMod(_art + by, pages);
        Sound("FE_MM_UDSCROLL");
        QueueRedraw();
    }

    private void Exhibit()
    {
        _shown = null;
        _figure?.QueueFree();
        _figure = null;
        if (!Open(_selection)) return;
        switch (Halls[_hall].Title)
        {
            case 310: Pose(Figures[_selection]); break;
            case 313: Pose(Suits[_selection]); break;
            default:
                string icon = Path.GetFileNameWithoutExtension(HallPanel(Halls[_hall].Panel)?.Picture(string.Format(Halls[_hall].Icon, _selection + 1))?.ResourceName ?? "");
                _shown = Picture(Halls[_hall].Title == 311 ? icon.Replace("_icon_big", "_cov", StringComparison.OrdinalIgnoreCase) : icon.Replace("_big_", "_full_", StringComparison.OrdinalIgnoreCase));
                break;
        }
    }

    private void Pose(string name)
    {
        Node3D? figure;
        try { figure = PersonModel.Figure(_panel.Assets, "CH_VWR_" + name.ToUpperInvariant()); }
        catch (Exception e)
        {
            GD.PushWarning($"[Unlockables] {name}: {e.Message}");
            return;
        }
        if (figure == null) return;
        if (_preview == null)
        {
            _preview = new SubViewport
            {
                Name = "Figures", Size = (Vector2I)(Stage.Size * 2f), TransparentBg = true, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
                ProcessMode = ProcessModeEnum.Always, HandleInputLocally = true, Msaa3D = Viewport.Msaa.Msaa4X
            };
            AddChild(_preview);
            _turntable = new Node3D { Name = "Model" };
            _preview.AddChild(_turntable);
            _preview.AddChild(new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Position = new Vector3(0, 0, 8), Current = true });
        }
        float tall = figure.GetMeta("tall", 2f).AsSingle(), middle = figure.GetMeta("middle", 0f).AsSingle();
        figure.Position = Vector3.Down * middle;
        _turntable!.Rotation = new Vector3(0, Mathf.Pi - 0.25f, 0);
        _turntable.AddChild(_figure = figure);
        var camera = _preview.GetChild<Camera3D>(1);
        camera.Size = tall * Stage.Size.Y / (Window.Size.Y * 0.94f);
        camera.Position = new Vector3(0, camera.Size * (Window.GetCenter().Y - Stage.GetCenter().Y) / Stage.Size.Y, 8);
    }

    private void CloseStage()
    {
        _figure = null;
        _shown = null;
        CloseCostumes();
    }

    private void TurnFigure(float dt)
    {
        if (_screen == Screen.Characters || _screen == Screen.Gallery && _figure != null) _turntable?.RotateY(Spin * dt);
    }

    private int GalleryHit(Vector2 point)
    {
        if (_screen == Screen.Art) return 0;
        int slots = Slots, slot = point.X is >= 50 and <= 98 ? Mathf.FloorToInt((point.Y - 37) / 54) : -1;
        if (slot >= 0 && slot < slots) return Mathf.PosMod(_selection - 1 + slot, _choices.Length);
        return Window.HasPoint(point) ? _selection : -1;
    }

    private int Slots => Math.Min(7, _choices.Length);

    private void DrawUnlockables()
    {
        if (HallPanel("unlock_menu") is not { } panel) return;
        panel.Draw(this, Transform2D.Identity, 0, 0f, shown: name => !name.Contains("_icon_0") && name is not ("u_mm_main_icon" or "u_mm_main_window_detail_03"));
        Column(panel, "u_mm_", i => Picture($"u_mm_big_icon_{i + 1:00}"), Slots);
        panel.Fill(this, "u_mm_main_icon", Picture($"u_mm_big_icon_{_selection + 1:00}"));
        panel.Fill(this, "u_mm_main_window_detail_03", Picture($"u_mm_full_icon_{_selection + 1:00}"));
        Title(_choices[_selection]);
        Print(_panel.Text(309), new Vector2(590, 407), 1f, Plain, true, 1, 1, 470f, 28f);
    }

    private static readonly string[] Blanks = ["", "_yellow", "_green"];

    private void Column(HudPanel panel, string prefix, Func<int, Texture2D?> icon, int slots)
    {
        for (int slot = 0; slot < slots; ++slot)
        {
            var at = new Vector2(74, 64 + 54 * slot);
            panel.Stamp(this, $"{prefix}icon_{(slot + _selection) % 3 + 1:00}_question_mark", at, Vector2.Right, Vector2.Down);
            if (icon(Mathf.PosMod(_selection - 1 + slot, _choices.Length)) is { } art) DrawTextureRect(art, new Rect2(at - new Vector2(22, 22), new Vector2(44, 44)), false);
        }
    }

    private void Title(string name, float scale = 1f)
    {
        if (name != "") Print(name, new Vector2(228, 32), scale, Plain, true, -1, -1, 362f, 36f * scale);
        Print(SpiderBrowser.Player.Binds.Hint(_panel.Local("ESC", "ESC")) + "  " + _panel.Text(8), new Vector2(320, 430), 0.8f, Plain);
    }

    private void DrawGallery()
    {
        var hall = Halls[_hall];
        if (HallPanel(hall.Panel) is not { } panel) return;
        bool open = Open(_selection), covers = hall.Title == 311;
        string main = hall.Prefix + "main_icon", window = hall.Prefix switch { "u_char_" or "u_cost_" => hall.Prefix + "main_window", _ => hall.Prefix + "main_window_detail_01" }, blank = Blanks[(_selection + 1) % 3];
        panel.Draw(this, Transform2D.Identity, 0, 0f, shown: name => !name.Contains("_icon_0") && !name.Contains("_icon_1") && !name.Contains("_icon_2") && !name.Contains("_icon_3") &&
            !name.Contains("_icon_4") && !name.Contains("_icon_5") && !name.Contains("_icon_6") && !name.Contains("_icon_7") && !name.EndsWith("_placeholder") && !name.Equals(main, StringComparison.OrdinalIgnoreCase) &&
            !name.Equals("u_cov_main_cover", StringComparison.OrdinalIgnoreCase) && !(name.Equals(window, StringComparison.OrdinalIgnoreCase) && (!open || _shown != null)));
        Column(panel, hall.Prefix, i => Open(i) ? panel.Picture(string.Format(hall.Icon, i + 1)) : null, Slots);
        panel.Fill(this, main, open ? panel.Picture(string.Format(hall.Icon, _selection + 1)) : Picture("u_i_big_blank" + blank));
        if (covers) panel.Fill(this, "u_cov_main_cover", _shown ?? panel.Picture("u_cov_main_cover"));
        else if (!open) panel.Fill(this, window, Picture("u_i_full_blank" + blank));
        else if (_shown != null) panel.Fill(this, window, _shown);
        else if (_figure != null) DrawTextureRect(_preview!.GetTexture(), Stage, false);
        Title(covers ? "" : _choices[_selection], hall.Title == 314 ? 0.7f : 1f);
        Print(_panel.Text(hall.Title), new Vector2(590, 407), 1f, Plain, true, 1, 1, 470f, 28f);
        if (hall.Title == 313 && open) Print(SpiderBrowser.Player.Binds.Hint("ENTER  WEAR"), new Vector2(383, 380), 0.8f, Lit);
    }

    private void DrawArt()
    {
        if (HallPanel("unlock_conartb") is not { } panel) return;
        panel.Draw(this, Transform2D.Identity, 0, 0f, shown: name => name is not ("u_conartb_main_window_detail_03" or "u_conartb_title_box_03"));
        panel.Fill(this, "u_conartb_main_window_detail_03", Picture(Sheet(_art)));
        panel.Draw(this, Transform2D.Identity, 0, 0f, shown: name => name is "u_conarb_title_box_01" or "u_conartb_title_box_02");
        panel.Fill(this, "u_conartb_title_box_03", Picture($"u_i_conarta_big_{_selection + 1:00}"));
        Print(_panel.Text(389 + _selection), new Vector2(536, 67), 1f, Plain, false, 1, 0, 250f, 20f);
        Print("<   " + SpiderBrowser.Player.Binds.Hint(_panel.Local("ESC", "ESC")) + "  " + _panel.Text(8) + "   >", new Vector2(320, 430), 0.8f, Plain);
    }
}
