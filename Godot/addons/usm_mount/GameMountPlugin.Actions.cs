#if TOOLS
using System;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;

namespace SpiderBrowser.Editor;

public partial class GameMountPlugin
{
    private PopupMenu? _menu;
    private AcceptDialog? _info;

    private static string Describe(GameEntry entry)
    {
        string details = entry.Kind switch
        {
            GameKind.Directory => $"{entry.Children.Count:N0} items",
            GameKind.Pack when entry.PackError != null => entry.PackError,
            GameKind.Pack => $"{entry.Children.Count:N0} resources  ·  {entry.Size:N0} bytes",
            GameKind.Resource => $"{entry.Size:N0} bytes  ·  Type {entry.Type}\n" +
                $"Hash 0x{entry.Hash:X8}  ·  Offset 0x{entry.Offset:X}",
            _ => $"{entry.Size:N0} bytes"
        };
        return $"{entry.Path}\n{details}";
    }

    private void Activate(TreeItem item)
    {
        if (!TryGetEntry(item, out var entry))
            return;
        if (entry.IsFolder)
            item.Collapsed = !item.Collapsed;
        else
            Inspect(entry);
    }

    private void ShowMenu(TreeItem item)
    {
        if (!TryGetEntry(item, out var entry))
            return;

        if (IsInstanceValid(_menu)) _menu!.QueueFree();
        _menu = new PopupMenu();
        Editor.GetBaseControl().AddChild(_menu);
        if (entry.IsFolder)
            _menu.AddItem(item.Collapsed ? "Expand folder" : "Collapse folder", 5);
        _menu.AddItem("Inspect", 0);
        _menu.AddItem("Copy game path", 1);
        _menu.AddItem(entry.Kind == GameKind.Resource ? "Show pack in file manager" : "Show in file manager", 2);
        _menu.AddSeparator();
        _menu.AddItem("Rescan Data folder", 3);
        _menu.AddItem("Unmount game", 4);
        _menu.IdPressed += id =>
        {
            switch (id)
            {
                case 0: Inspect(entry); break;
                case 1: DisplayServer.ClipboardSet(entry.Path); break;
                case 2: OS.ShellShowInFileManager(entry.Source); break;
                case 3: if (_mount != null) StartScan(_mount.Root.Source); break;
                case 4: Unmount(); break;
                case 5: if (IsInstanceValid(item)) Activate(item); break;
            }
        };
        _menu.Position = DisplayServer.MouseGetPosition();
        _menu.Popup();
    }

    private void Inspect(GameEntry entry)
    {
        string text = Describe(entry) + "\n\n" + entry.Source;
        Texture2D? texture = null;
        string? preview = null;
        Control? modelView = null;
        try
        {
            if (!entry.IsFolder && entry.Name.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
            {
                using var image = DdsImage.Read(entry);
                if (image != null)
                {
                    texture = ImageTexture.CreateFromImage(image);
                    text += $"\n{image.GetWidth()} × {image.GetHeight()}  ·  {image.GetFormat()}";
                    if (!image.IsCompressed() || image.Decompress() == Error.Ok)
                        text += image.DetectAlpha() switch
                        {
                            Image.AlphaMode.None => "  ·  All pixels opaque",
                            Image.AlphaMode.Bit => "  ·  Binary alpha",
                            _ => "  ·  Graded alpha"
                        };
                }
                else
                    text += "\nDDS preview unavailable.";
            }
            if (entry.Kind == GameKind.Resource && entry.Type == 21 && GameModel.Assets is { } assets)
            {
                var content = assets.Build(entry, out var bounds);
                var geometry = content as MeshInstance3D ?? content.FindChild("Geometry", true, false) as MeshInstance3D;
                if (geometry?.Mesh is ArrayMesh mesh)
                {
                    var passes = Enumerable.Range(0, mesh.GetSurfaceCount()).Select(i =>
                    {
                        var material = mesh.SurfaceGetMaterial(i);
                        string pass = material.GetMeta("pcm_pass", "Opaque").AsString();
                        return $"{mesh.SurfaceGetName(i)}  ·  {pass}";
                    });
                    preview = string.Join("\n", passes.Distinct());
                }
                modelView = ModelPreview(content, bounds);
                text += "\nDrag to orbit  ·  Scroll to zoom";
            }
            if (entry.Kind == GameKind.Resource && modelView == null && texture == null && entry.Size > 0)
            {
                preview = Preview(entry.ReadPrefix(4096), out int shown);
                if (shown < entry.Size)
                    text += $"\nShowing the first {shown:N0} bytes";
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
        {
            text += "\n" + e.Message;
        }
        ShowInfo(entry.Name, text, texture, preview, modelView);
    }

    private static Control ModelPreview(Node3D model, Aabb bounds)
    {
        var panel = new SubViewportContainer
        {
            CustomMinimumSize = new Vector2(500, 380) * Editor.GetEditorScale(),
            Stretch = true,
            MouseDefaultCursorShape = Control.CursorShape.Drag,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        var viewport = new SubViewport
        {
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
        };
        panel.AddChild(viewport);
        model.Position = -bounds.GetCenter();
        viewport.AddChild(model);
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Current = true };
        viewport.AddChild(camera);
        float radius = Math.Max(bounds.Size.Length() * 0.5f, 0.01f);
        float yaw = Mathf.Pi - 0.13f, pitch = 0.15f;
        camera.Size = radius * 1.95f;
        camera.Near = 0.001f;
        camera.Far = Math.Max(10, radius * 6);
        void Orbit()
        {
            var axes = Basis.FromEuler(new Vector3(-pitch, yaw, 0));
            camera.Transform = new Transform3D(axes, axes.Z * (radius * 3));
        }
        Orbit();
        panel.GuiInput += input =>
        {
            if (input is InputEventMouseMotion motion && motion.ButtonMask.HasFlag(MouseButtonMask.Left))
            {
                yaw -= motion.Relative.X * 0.01f;
                pitch = Math.Clamp(pitch + motion.Relative.Y * 0.01f, -1.55f, 1.55f);
                Orbit();
            }
            if (input is InputEventMouseButton { Pressed: true } button &&
                button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                float zoom = button.ButtonIndex == MouseButton.WheelUp ? 0.85f : 1 / 0.85f;
                camera.Size = Math.Clamp(camera.Size * zoom, radius * 0.1f, radius * 8);
                panel.AcceptEvent();
            }
        };
        return panel;
    }

    // Display plain text when possible. For binary resources keep the byte
    // offsets relative to the selected entry, independent of the pack header.
    private static string Preview(byte[] bytes, out int shown)
    {
        string text = Encoding.UTF8.GetString(bytes).TrimEnd('\0');
        if (text.Length > 0 && !text.Contains('\uFFFD') &&
            !text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
        {
            shown = bytes.Length;
            return text;
        }

        shown = Math.Min(bytes.Length, 256);
        var dump = new StringBuilder();
        for (int row = 0; row < shown; row += 16)
        {
            int count = Math.Min(16, shown - row);
            string hex = BitConverter.ToString(bytes, row, count).Replace('-', ' ');
            dump.Append($"{row:X4}  {hex,-47}  ");
            foreach (byte b in bytes.AsSpan(row, count))
                dump.Append(b is >= 32 and <= 126 ? (char)b : '.');
            dump.AppendLine();
        }
        return dump.ToString();
    }

    private void ShowInfo(string title, string text, Texture2D? texture = null, string? preview = null, Control? modelView = null)
    {
        if (IsInstanceValid(_info)) _info!.QueueFree();
        _info = new AcceptDialog { Title = title };
        var layout = new VBoxContainer { CustomMinimumSize = new Vector2(520, 0) };
        if (modelView != null) layout.AddChild(modelView);
        if (texture != null)
        {
            layout.AddChild(new TextureRect
            {
                Texture = texture,
                CustomMinimumSize = new Vector2(0, 320),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            });
        }
        layout.AddChild(new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        if (preview != null)
        {
            var content = new TextEdit
            {
                Text = preview,
                Editable = false,
                CustomMinimumSize = (modelView == null ? new Vector2(680, 300) : new Vector2(0, 82)) * Editor.GetEditorScale(),
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            content.AddThemeFontOverride("font", Editor.GetEditorTheme().GetFont("source", "EditorFonts"));
            layout.AddChild(content);
        }
        _info.AddChild(layout);
        Editor.GetBaseControl().AddChild(_info);
        _info.CloseRequested += _info.QueueFree;
        _info.Confirmed += _info.QueueFree;
        _info.PopupCenteredClamped();
    }
}
#endif
