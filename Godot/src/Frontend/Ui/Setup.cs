using Godot;
using SpiderBrowser.Archive;
using System;
using System.Threading.Tasks;

namespace SpiderBrowser.Frontend.Ui;

public partial class Setup : Control
{
    private static readonly Vector2 PageSize = new(1152, 648);
    private Control _page = null!;
    private Button _browse = null!, _quit = null!;
    private Label _state = null!;
    private FileDialog _files = null!;
    private int _seen, _packs;
    private Task<(string Path, GameMount Mount)>? _scan;

    public override void _Ready()
    {
        _page = GetNode<Control>("Page");
        (_browse, _quit) = (_page.GetNode<Button>("%Browse"), _page.GetNode<Button>("%Quit"));
        (_state, _files) = (_page.GetNode<Label>("%State"), GetNode<FileDialog>("Files"));
        _browse.Pressed += Browse;
        _quit.Pressed += () => GetTree().Quit();
        _files.FileSelected += Choose;
        _files.CurrentDir = OS.GetSystemDir(OS.SystemDir.Documents);
        Resized += Fit;
        Fit();
        Tell(GameFolder.Problem, true);
        GameFolder.Problem = "";
        _browse.GrabFocus();
    }

    private void Fit()
    {
        float zoom = Math.Max(0.1f, Math.Min(Size.X / PageSize.X, Size.Y / PageSize.Y));
        (_page.Scale, _page.Position) = (Vector2.One * zoom, (Size - PageSize * zoom) / 2);
    }

    private void Browse()
    {
        _files.PopupCenteredRatio(0.7f);
    }

    private void Choose(string program)
    {
        if (_scan != null) return;
        _browse.Disabled = true;
        (_seen, _packs) = (0, 0);
        _scan = Task.Run(() =>
        {
            string path = GameFolder.Locate(program, (files, packs) => (_seen, _packs) = (files, packs));
            return (path, GameMount.Scan(path));
        });
    }

    public override void _Process(double delta)
    {
        if (_scan == null) return;
        if (!_scan.IsCompleted)
        {
            Tell($"Scanning...  {_seen:N0} files, {_packs:N0} game packs", false);
            return;
        }
        var done = _scan;
        _scan = null;
        if (done.IsCompletedSuccessfully)
        {
            GameFolder.Keep(done.Result.Path, done.Result.Mount);
            GetTree().ChangeSceneToFile("res://MainMenu.tscn");
            return;
        }
        Tell(done.Exception?.GetBaseException().Message ?? "The scan was stopped.", true);
        _browse.Disabled = false;
        _browse.GrabFocus();
    }

    private void Tell(string text, bool wrong)
    {
        _state.Text = text;
        _state.SelfModulate = wrong ? new Color("ff9a8c") : Colors.White;
    }
}
