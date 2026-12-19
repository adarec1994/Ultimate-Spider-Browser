#if TOOLS
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;

namespace SpiderBrowser.Editor;

[Tool]
public partial class GameMountPlugin : EditorPlugin
{
    private const string Section = "usm_mount";
    private const string DirectoryKey = "game_directory";
    private const string PickerTitle = "Select the game folder, its Data folder, or USM.exe";
    private static EditorInterface Editor => EditorInterface.Singleton;
    private GameMount? _mount;
    private Task<GameMount>? _scan;
    private CancellationTokenSource? _cancel;
    private HBoxContainer? _toolbar;
    private Button _choose = null!;
    private Button _refresh = null!;
    private EditorFileDialog? _picker;
    private double _elapsed;

    public override void _EnterTree()
    {
        GameAssetLoader.EnsureInitialMount = FinishScan;
        string saved = Editor.GetEditorSettings().GetProjectMetadata(Section, DirectoryKey, "").AsString();
        string[] args = OS.GetCmdlineUserArgs();
        int option = Array.IndexOf(args, "--usm-dir");
        string path = option >= 0 && option + 1 < args.Length ? args[option + 1] : saved;
        if (!string.IsNullOrWhiteSpace(path))
            StartScan(path);
        _elapsed = 1;
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_scan is { IsCompleted: true })
            FinishScan();

        // Godot replaces FileSystem tree items on reimport, search and layout changes.
        _elapsed += delta;
        if (_elapsed < 0.35)
            return;
        _elapsed = 0;
        EnsureDock();
    }

    public override void _ExitTree()
    {
        SetProcess(false);
        GameAssetLoader.EnsureInitialMount = null;
        GameModel.Mount(null);
        CancelScan();
        DetachTree();
        if (IsInstanceValid(_toolbar)) _toolbar!.QueueFree();
        if (IsInstanceValid(_picker)) _picker!.QueueFree();
        if (IsInstanceValid(_menu)) _menu!.QueueFree();
        if (IsInstanceValid(_info)) _info!.QueueFree();
        _mount = null;
    }

    private void StartScan(string path)
    {
        CancelScan();
        _cancel = new CancellationTokenSource();
        CancellationToken token = _cancel.Token;
        _scan = Task.Run(() => GameMount.Scan(path, token), token);
        UpdateToolbar();
    }

    private void CancelScan()
    {
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = null;
        _scan = null;
    }

    private void FinishScan()
    {
        if (_scan is not { } task) return;
        _scan = null;
        _cancel?.Dispose();
        _cancel = null;
        GameMount next;
        try
        {
            // Only a scene requesting game:// during startup waits here.
            // The ordinary browse/rescan path calls us after completion.
            next = task.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) { return; }
        catch (Exception error)
        {
            GD.PushWarning("[usm_mount] " + error.Message);
            ShowInfo("Could not mount game", error.Message);
            UpdateToolbar();
            return;
        }
        if (next.Root.Source != _mount?.Root.Source)
            _expanded.Clear();
        RemoveRoot();
        _mount = next;
        GameModel.Mount(new GameAssets(next));
        Editor.GetEditorSettings().SetProjectMetadata(Section, DirectoryKey, next.Root.Source);
        GD.Print($"[usm_mount] {next.PackCount:N0} packs, {next.ResourceCount:N0} resources from {next.Root.Source}");
        foreach (string warning in next.Warnings)
            GD.PushWarning("[usm_mount] " + warning);
        _elapsed = 1;
        UpdateToolbar();
    }

    private void Unmount()
    {
        CancelScan();
        RemoveRoot();
        _expanded.Clear();
        GameModel.Mount(null);
        _mount = null;
        Editor.GetEditorSettings().SetProjectMetadata(Section, DirectoryKey, "");
        UpdateToolbar();
    }

    private void EnsureDock()
    {
        var dock = Editor.GetFileSystemDock();
        if (dock == null)
            return;

        if (!IsInstanceValid(_toolbar))
        {
            Node parent = dock;
            foreach (Node child in dock.GetChildren())
                if (child is VBoxContainer) { parent = child; break; }

            _toolbar = new HBoxContainer { Name = "SpiderBrowserMount" };
            _choose = new Button
            {
                Alignment = HorizontalAlignment.Left,
                ClipText = true,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                Icon = Icon("Load")
            };
            _choose.Pressed += PickDirectory;
            _refresh = new Button { Flat = true };
            _refresh.Pressed += () =>
            {
                if (_scan != null) { CancelScan(); UpdateToolbar(); }
                else if (_mount != null) StartScan(_mount.Root.Source);
            };
            _toolbar.AddChild(_choose);
            _toolbar.AddChild(_refresh);
            parent.AddChild(_toolbar);
            UpdateToolbar();
        }
        if (_toolbar!.GetIndex() != 0)
            _toolbar.GetParent().MoveChild(_toolbar, 0);

        if (_mount != null && !IsInstanceValid(_root))
            Inject(dock);
    }

    private void UpdateToolbar()
    {
        if (!IsInstanceValid(_toolbar))
            return;
        _choose.Text = _scan != null ? "Scanning…" : _mount == null
            ? "Choose game folder…" : $"USM · {_mount.PackCount:N0} packs";
        _choose.TooltipText = (_mount == null ? "" : $"{_mount.Root.Source}\n{_mount.ResourceCount:N0} resources\n\n") +
            PickerTitle;
        _refresh.Visible = _scan != null || _mount != null;
        _refresh.Icon = Icon(_scan != null ? "Stop" : "Reload");
        _refresh.TooltipText = _scan != null ? "Cancel scan" : "Rescan Data folder";
    }

    private void PickDirectory()
    {
        if (!IsInstanceValid(_picker))
        {
            _picker = new EditorFileDialog
            {
                Title = PickerTitle,
                Access = FileDialog.AccessEnum.Filesystem,
                FileMode = FileDialog.FileModeEnum.OpenAny,
            };
            _picker.AddFilter("USM.exe", "Ultimate Spider-Man");
            _picker.DirSelected += StartScan;
            _picker.FileSelected += file =>
            {
                if (Path.GetFileName(file).Equals("USM.exe", StringComparison.OrdinalIgnoreCase))
                    StartScan(Path.GetDirectoryName(file)!);
                else
                    ShowInfo("Choose the game folder", PickerTitle);
            };
            Editor.GetBaseControl().AddChild(_picker);
        }
        if (_mount != null && Directory.Exists(_mount.Root.Source))
            _picker!.CurrentDir = _mount.Root.Source;
        _picker!.PopupCenteredClamped(new Vector2I(900, 640));
    }

    private static Texture2D Icon(string name)
    {
        var theme = Editor.GetEditorTheme();
        return theme.GetIcon(theme.HasIcon(name, "EditorIcons") ? name : "File", "EditorIcons");
    }
}
#endif
