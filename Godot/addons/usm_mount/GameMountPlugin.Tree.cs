#if TOOLS
using System;
using System.Collections.Generic;
using Godot;
using SpiderBrowser.Archive;

namespace SpiderBrowser.Editor;

public partial class GameMountPlugin
{
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Color MountColor = new(0.47f, 0.78f, 1.0f);
    private Tree? _tree;
    private TreeItem? _root;
    private GodotObject? _bridge;

    private void Inject(FileSystemDock dock)
    {
        // Match the actual project tree, not a popup's tree or the Favorites section.
        foreach (Node node in dock.FindChildren("*", "Tree", true, false))
        {
            if (node is not Tree tree || tree.GetRoot() is not TreeItem parent)
                continue;

            for (TreeItem? res = parent.GetFirstChild(); res != null; res = res.GetNext())
            {
                if (!res.GetText(0).StartsWith("res://", StringComparison.Ordinal))
                    continue;
                if (_tree != tree)
                {
                    DetachTree();
                    _tree = tree;
                    tree.ItemCollapsed += OnCollapsed;
                    var script = GD.Load<GDScript>("res://addons/usm_mount/dock_signals.gd");
                    _bridge = script.New().AsGodotObject();
                    _bridge.Call("install", tree, Callable.From<TreeItem>(Activate),
                        Callable.From<TreeItem>(ShowMenu));
                }

                _root = AddItem(parent, _mount!.Root);
                _root.MoveBefore(res);
                return;
            }
        }
    }

    private void RemoveRoot()
    {
        if (IsInstanceValid(_root))
        {
            _root!.GetParent()?.RemoveChild(_root);
            _root.Free();
        }
        _root = null;
    }

    private void DetachTree()
    {
        if (IsInstanceValid(_bridge))
        {
            _bridge!.Call("uninstall");
            _bridge.Dispose();
        }
        if (IsInstanceValid(_tree))
            _tree!.ItemCollapsed -= OnCollapsed;
        _bridge = null;
        RemoveRoot();
        _tree = null;
    }

    private TreeItem AddItem(TreeItem parent, GameEntry entry)
    {
        TreeItem item = _tree!.CreateItem(parent);
        item.SetText(0, entry.Name);
        item.SetMetadata(0, entry.Path);
        item.SetTooltipText(0, entry.Kind == GameKind.Resource && entry.Type == 21
            ? Describe(entry) + "\nDrag into the 3D viewport to place this model."
            : Describe(entry));
        item.SetIcon(0, Icon(entry.Kind switch
        {
            GameKind.Directory or GameKind.Pack => "Folder",
            _ => System.IO.Path.GetExtension(entry.Name).ToLowerInvariant() switch
            {
                ".dds" or ".png" => "ImageTexture",
                ".pcm" => "MeshInstance3D",
                ".pcanim" => "Animation",
                ".pcskel" => "Skeleton3D",
                ".wbk" => "AudioStream",
                ".txt" or ".ini" => "TextFile",
                _ => "File"
            }
        }));
        if (entry.IsFolder)
            item.SetIconModulate(0, MountColor);
        if (entry == _mount!.Root)
            item.SetCustomColor(0, MountColor);

        if (!entry.IsFolder)
            return item;

        bool expanded = _expanded.Contains(entry.Path);
        if (entry.Children.Count == 0)
        {
            var status = _tree.CreateItem(item);
            status.SetSelectable(0, false);
            status.SetText(0, entry.PackError != null ? "Could not read pack" :
                entry.Kind == GameKind.Pack ? "Empty pack" : "Empty folder");
            status.SetTooltipText(0, entry.PackError ?? status.GetText(0));
            status.SetCustomColor(0, Editor.GetEditorTheme().GetColor(
                entry.PackError == null ? "disabled_font_color" : "error_color", "Editor"));
        }
        else if (expanded)
            Populate(item, entry);
        else
        {
            var placeholder = _tree.CreateItem(item);
            placeholder.SetSelectable(0, false);
            placeholder.SetText(0, "…");
        }
        item.Collapsed = !expanded;
        return item;
    }

    private void OnCollapsed(TreeItem item)
    {
        if (!TryGetEntry(item, out var entry))
            return;
        if (item.Collapsed)
        {
            _expanded.Remove(entry.Path);
            return;
        }
        _expanded.Add(entry.Path);
        if (entry.Children.Count == 0)
            return;
        // A Tree cannot be edited during its own collapse signal.
        Callable.From(() =>
        {
            if (IsInstanceValid(item) && !item.Collapsed && item.GetChildCount() == 1 &&
                item.GetChild(0).GetMetadata(0).VariantType == Variant.Type.Nil)
            {
                var placeholder = item.GetChild(0);
                item.RemoveChild(placeholder);
                placeholder.Free();
                Populate(item, entry);
            }
        }).CallDeferred();
    }

    private void Populate(TreeItem parent, GameEntry entry)
    {
        foreach (GameEntry child in entry.Children)
            AddItem(parent, child);
    }

    private bool TryGetEntry(TreeItem item, out GameEntry entry)
    {
        entry = null!;
        return _mount != null && IsInstanceValid(item) &&
            _mount.TryGet(item.GetMetadata(0).AsString(), out entry);
    }
}
#endif
