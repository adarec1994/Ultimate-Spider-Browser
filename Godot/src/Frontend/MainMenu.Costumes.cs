using Godot;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    private HeroCostume[] _outfits = [];
    private SubViewport? _preview;
    private Node3D? _turntable;
    private Skeleton3D? _previewRig;
    private bool _outfitReady;
    private int CostumeRow => _city?.CanSwitchHero == true ? 4 : 3;

    private void OpenCostumes()
    {
        if (_city?.CanDress != true) return;
        _outfits = _city.Costumes;
        if (_outfits.Length == 0) return;
        Enter(Screen.Costumes, Math.Max(0, Array.IndexOf(_outfits, _city.Equipped)));

        _preview = new SubViewport
        {
            Name = "CostumePreview", Size = new Vector2I(784, 496), TransparentBg = true,
            OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            ProcessMode = ProcessModeEnum.Always, HandleInputLocally = true
        };
        AddChild(_preview);
        _turntable = new Node3D { Name = "Model" };
        _preview.AddChild(_turntable);
        _city.PreparePreview(_turntable);
        _previewRig = _turntable.GetNode<Skeleton3D>("Skeleton3D");
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Size = _city.IsVenom ? 2.8f : 2.08f,
            Position = new Vector3(0, 0, 5), Current = true
        };
        _preview.AddChild(camera);
        ShowCostume();
    }

    private void ShowCostume()
    {
        _outfitReady = false;
        try
        {
            _city!.PreviewCostume(_outfits[_selection], _previewRig!);
            _outfitReady = true;
        }
        catch (Exception e)
        {
            GD.PushWarning($"[Costumes] Cannot preview {_outfits[_selection].Pack}. {e.Message}");
        }
        _turntable!.Visible = _outfitReady;
        _turntable.Rotation = new Vector3(0, Mathf.Pi - 0.25f, 0);
    }

    private void CloseCostumes()
    {
        _preview?.QueueFree();
        _preview = null;
        _turntable = null;
        _previewRig = null;
        _outfits = [];
        _outfitReady = false;
    }

    private void WearCostume()
    {
        if (!_outfitReady || _city?.CanDress != true) return;
        _city.EquipCostume(_outfits[_selection], _previewRig!);
        Sound("FE_MM_ACCEPT");
        CloseCostumes();
        PlayCity(false);
    }

    private static Rect2 CostumeSlot(int index) => new(52, 96 + 54 * index, 44, 44);
    private static readonly Rect2 PreviewArea = new(187, 134, 392, 248);

    private int CostumeHit(Vector2 point)
    {
        for (int i = 0; i < _outfits.Length; i++)
            if (CostumeSlot(i).Grow(5).HasPoint(point)) return i;
        return PreviewArea.HasPoint(point) ? _selection : -1;
    }

    private void DrawCostumes()
    {
        var panel = _panel.Costumes;
        var red = new Color("631515");
        if (panel != null)
        {
            panel.Clear();
            for (int i = 0; i < 16; i++)
                if (i != 9) panel.Show(i);
            panel.Paint(this);
        }
        else
        {
            DrawRect(new Rect2(0, 0, 640, 480), new Color("34343d"));
            DrawRect(PreviewArea.Grow(3), Colors.Black);
            DrawRect(PreviewArea, new Color("636372"));
        }
        var suit = _outfits[_selection];
        void Icon(HeroCostume item, Rect2 bounds)
        {
            if (_panel.CostumeIcons.TryGetValue(item.Icon, out var icon))
            {
                if (item.Icon == "FX_TRICKSPIDER")
                {
                    DrawRect(bounds, new Color("85bbd7"));
                    var half = bounds.Size * new Vector2(0.46f, 0.92f);
                    var at = bounds.GetCenter() - Vector2.Down * (half.Y * 0.5f);
                    DrawTextureRect(icon, new Rect2(at, half), false);
                    DrawTextureRect(icon, new Rect2(at - Vector2.Right * half.X, new Vector2(-half.X, half.Y)), false);
                }
                else DrawTextureRect(icon, bounds, false);
            }
            else
                _panel.Body.Write(this, (Array.IndexOf(_outfits, item) + 1).ToString(),
                    bounds.GetCenter() - Vector2.Down * 10, 1, Colors.White, true);
        }
        Icon(suit, new Rect2(134, 49, 80, 80));
        for (int i = 0; i < _outfits.Length; i++)
        {
            var slot = CostumeSlot(i);
            DrawRect(slot.Grow(5), i == _selection ? Colors.White : Colors.Black);
            DrawRect(slot.Grow(3), i == _selection ? red : new Color("33333b"));
            Icon(_outfits[i], slot);
            if (_outfits[i] == _city!.Equipped)
            {
                var badge = slot.End - new Vector2(4, 4);
                DrawCircle(badge, 9, Colors.Black, true, -1, true);
                DrawPolyline([badge + new Vector2(-5, 0), badge + new Vector2(-1, 4),
                    badge + new Vector2(5, -4)], Colors.White, 2.5f, true);
            }
        }

        _panel.Title.Write(this, _panel.Text(313), new Vector2(231, 24), 1.14f, Colors.White, false, 340);
        _panel.Title.Write(this, _choices[_selection], new Vector2(231, 82), 0.89f, Colors.White, false, 297);
        _panel.Body.Write(this, $"{_selection + 1} / {_outfits.Length}", new Vector2(560, 88), 0.85f, Colors.White, true);
        if (_outfitReady)
            DrawTextureRect(_preview!.GetTexture(), PreviewArea, false);
        else
            _panel.Body.Write(this, "COSTUME UNAVAILABLE", PreviewArea.GetCenter(), 1, Colors.White, true);
        var status = suit == _city!.Equipped ? "EQUIPPED" : "PREVIEW";
        _panel.Body.Write(this, status, new Vector2(193, 365), 0.76f, Colors.White);
        _panel.Body.Write(this, "UP / DOWN  BROWSE     LEFT / RIGHT  ROTATE     ENTER / A  WEAR     ESC / B  BACK",
            new Vector2(320, 422), 0.69f, Colors.White, true, 531);
    }
}
