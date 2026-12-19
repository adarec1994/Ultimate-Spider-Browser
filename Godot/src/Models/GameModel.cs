using System;
using System.IO;
using Godot;

namespace SpiderBrowser.Models;

// The mounted PCM owns its generated rig while it is being inspected.
// Keep the editor's scene file independent of the generated data.
[Tool]
public partial class GameModel : Node3D
{
    private bool _useSourcePivot;
    private Vector3 _base;
    private string _path = "";

    [Export]
    public string GamePath
    {
        get => _path;
        set
        {
            if (_path == value) return;
            _path = value;
            if (IsInsideTree()) Refresh();
        }
    }

    /// <summary>Keep the PCM's original coordinates for world assembly.</summary>
    [Export]
    public bool UseSourcePivot
    {
        get => _useSourcePivot;
        set
        {
            _useSourcePivot = value;
            PositionContent();
        }
    }

    private void PositionContent()
    {
        if (IsInstanceValid(_content))
            _content!.Position = _useSourcePivot ? Vector3.Zero : -_base;
    }

    internal static GameAssets? Assets { get; private set; }
    internal static event Action? Changed;
    private static long _mountVersion;
    private const string MountVersion = "_usm_mount_version";
    private Node3D? _content;
    private AnimationPlayer? _player;

#if TOOLS
    // Give the virtual PackedScene its own baseline. This keeps the decoded
    // library and skin from becoming local overrides when the rig is exposed.
    internal void PrepareSourceRig()
    {
        if (Assets == null || !Assets.TryGet(GamePath, out var model) ||
            Assets.Find(model, 2, model.Hash) == null) return;
        Refresh();
        SetRigOwner(this);
    }

    private void SetRigOwner(GameModel? owner)
    {
        if (_content is Skeleton3D rig && IsInstanceValid(rig))
        {
            rig.Owner = owner;
            foreach (Node child in rig.GetChildren())
                if (child is SymbioteChain || child is MeshInstance3D && child.Name == "Geometry")
                    child.Owner = owner;
        }
        if (IsInstanceValid(_player))
            _player!.Owner = owner;
    }

    private void InitializeRig()
    {
        if (IsInstanceValid(_player)) SymbioteChain.PoseIdle(_player!);
        ShowRig();
    }

    private void ShowRig()
    {
        if (!IsInsideTree() || _content is not Skeleton3D || !IsInstanceValid(_content)) return;
        var scene = GetTree().EditedSceneRoot;
        if (scene == null || (scene != this && (!scene.IsAncestorOf(this) || Owner == null))) return;
        SetRigOwner(this);
        if (scene != this && !scene.IsEditableInstance(this))
            scene.SetEditableInstance(this, true);
    }

    public override void _Notification(int what)
    {
        // Remove ownership only for the duration of editor serialization.
        // Even a posed skeleton must never become a saved scene override.
        if (what == NotificationEditorPreSave)
            SetRigOwner(null);
        else if (what == NotificationEditorPostSave)
            ShowRig();
    }

    public override void _ValidateProperty(Godot.Collections.Dictionary property)
    {
        if (property["name"].AsString() == nameof(OpenAnimations) && !IsInstanceValid(_player))
            property["usage"] = (long)PropertyUsageFlags.NoEditor;
    }

    [ExportToolButton("Open Animations", Icon = "AnimationPlayer")]
    public Callable OpenAnimations => Callable.From(RequestPlayer);

    // Switching the Inspector recreates its controls. Wait for the tool
    // button's pressed signal to finish before replacing the button.
    private void RequestPlayer() => Callable.From(ShowPlayer).CallDeferred();

    private void ShowPlayer()
    {
        if (IsInstanceValid(_player) && _player!.IsInsideTree())
            EditorInterface.Singleton.EditNode(_player);
    }
#endif

    internal static void Mount(GameAssets? assets)
    {
        Assets = assets;
        ++_mountVersion;
        Changed?.Invoke();
    }

    public override void _EnterTree()
    {
        Changed += Refresh;
#if TOOLS
        // A PCM loaded before the mount is ready can still be an empty shell.
        // Otherwise use the nodes Godot instantiated from the virtual scene.
        if (GetNodeOrNull<Skeleton3D>("Skeleton3D") is { } rig && rig.Owner == this &&
            rig.GetNodeOrNull<MeshInstance3D>("Geometry")?.Mesh is { } mesh)
        {
            _content = rig;
            var player = GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
            _player = player?.Owner == this ? player : null;
            // Undo, scene tabs and the resource cache may retain an older
            // instance after the user switches installations or rescans.
            if (rig.GetMeta(MountVersion, -1).AsInt64() != _mountVersion)
            {
                Refresh();
                return;
            }
            SetBase(mesh.GetAabb());
            Callable.From(InitializeRig).CallDeferred();
            NotifyPropertyListChanged();
            return;
        }
#endif
        Refresh();
    }

    public override void _ExitTree() => Changed -= Refresh;

    private void SetBase(Aabb bounds)
    {
        _base = bounds.GetCenter();
        _base.Y = bounds.Position.Y;
        PositionContent();
    }

    private void Refresh()
    {
        if (IsInstanceValid(_player))
        {
            RemoveChild(_player!);
            _player!.QueueFree();
            _player = null;
            NotifyPropertyListChanged();
        }
        if (IsInstanceValid(_content))
        {
            RemoveChild(_content!);
            _content!.QueueFree();
            _content = null;
        }
        if (Assets == null || GamePath.Length == 0) return;
        if (!Assets.TryGet(GamePath, out var entry))
        {
            GD.PushWarning($"Missing model: {GamePath}");
            return;
        }
        try
        {
            _content = Assets.Build(entry, out var bounds, out var clips);
            SetBase(bounds);
            if (_content is Skeleton3D) _content.SetMeta(MountVersion, _mountVersion);
            AddChild(_content);
            if (clips != null)
            {
                _player = new AnimationPlayer { Name = "AnimationPlayer" };
                _player.AddAnimationLibrary("", clips);
                AddChild(_player);
                NotifyPropertyListChanged();
            }
#if TOOLS
            // The editor assigns the instance's owner after the viewport drop.
            if (_content is Skeleton3D && IsInsideTree()) Callable.From(InitializeRig).CallDeferred();
#endif
        }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or IOException
            or InvalidOperationException or UnauthorizedAccessException)
        {
            GD.PushWarning($"{GamePath}: {e.Message}");
        }
    }
}
