using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Frontend;

internal sealed class DisplayOptions
{
    private const string FileName = "user://display.cfg";
    private enum Mode { Windowed, Borderless, WindowedFullscreen, Fullscreen }
    private readonly record struct Settings(Mode Mode, Vector2I Size);

    private readonly Window _window;
    private readonly bool _embedded = Engine.IsEmbeddedInEditor();
    private Settings _before, _pending;
    private Vector2I _oldPosition;
    private bool _maximized;
    private Vector2I[] _sizes = [];
    private bool _showFps;
    private static readonly Vector2I[] Presets =
    [
        new(640, 480), new(800, 600), new(960, 540), new(1024, 768), new(1152, 648),
        new(1280, 720), new(1280, 800), new(1280, 960), new(1280, 1024), new(1366, 768),
        new(1440, 900), new(1600, 900), new(1680, 1050), new(1920, 1080), new(1920, 1200),
        new(2048, 1152), new(2560, 1080), new(2560, 1440), new(2560, 1600), new(3440, 1440),
        new(3840, 1600), new(3840, 2160), new(5120, 1440), new(5120, 2880), new(7680, 4320)
    ];

    internal DisplayOptions(Window window)
    {
        _window = window;
        using var config = new ConfigFile();
        var loaded = config.Load(FileName) == Error.Ok;
        _showFps = config.GetValue("display", "show_fps", false).AsBool();
        if (_embedded)
        {
            var preview = new Vector2I(
                ProjectSettings.GetSettingWithOverride("display/window/size/viewport_width").AsInt32(),
                ProjectSettings.GetSettingWithOverride("display/window/size/viewport_height").AsInt32());
            var saved = config.GetValue("display", "editor_resolution", preview).AsVector2I();
            if (saved.X < 320 || saved.Y < 200 || saved.X > 7680 || saved.Y > 4320) saved = preview;
            Apply(new Settings(Mode.Windowed, saved));
            return;
        }
        if (!loaded || (OS.GetCmdlineUserArgs().Contains("--max-graphics") && OS.GetCmdlineArgs().Contains("--resolution"))) return;
        var mode = (Mode)config.GetValue("display", "mode", 0).AsInt32();
        var size = config.GetValue("display", "resolution", Vector2I.Zero).AsVector2I();
        var desktop = Desktop;
        if (Enum.IsDefined(mode) && size.X >= 320 && size.Y >= 200 && size.X <= desktop.X && size.Y <= desktop.Y)
            Apply(new Settings(mode, size));
    }

    private Vector2I Desktop => DisplayServer.ScreenGetSize(_window.CurrentScreen);
    internal bool Changed => _pending != _before;
    internal string Resolution => $"{_pending.Size.X} X {_pending.Size.Y}";
    internal string ModeLabel => _embedded ? "EDITOR EMBEDDED" : _pending.Mode switch
    {
        Mode.Windowed => "WINDOWED",
        Mode.Borderless => "BORDERLESS",
        Mode.WindowedFullscreen => "WINDOWED FULLSCREEN",
        _ => "FULLSCREEN"
    };
    internal bool ShowFps
    {
        get => _showFps;
        set
        {
            if (_showFps == value) return;
            _showFps = value;
            using var config = new ConfigFile();
            config.Load(FileName);
            config.SetValue("display", "show_fps", value);
            if (config.Save(FileName) != Error.Ok) GD.PushWarning("Could not save display preferences.");
        }
    }
    internal string Hint => _embedded ? "UNEMBED THE GAME TO CHANGE WINDOW MODE"
        : Changed ? "SELECT APPLY DISPLAY TO TEST CHANGES" : "LEFT / RIGHT TO ADJUST";

    internal void Begin()
    {
        Mode mode = _window.Mode switch
        {
            Window.ModeEnum.Fullscreen => Mode.WindowedFullscreen,
            Window.ModeEnum.ExclusiveFullscreen => Mode.Fullscreen,
            _ => _window.Borderless ? Mode.Borderless : Mode.Windowed
        };
        var current = _window.ContentScaleMode == Window.ContentScaleModeEnum.Viewport
            ? _window.ContentScaleSize : _window.Size;
        _before = _pending = new Settings(mode, current);
        var desktop = Desktop;
        _sizes = Presets.Append(desktop).Where(s => (_embedded || (s.X <= desktop.X && s.Y <= desktop.Y)) && s.X > 0 && s.Y > 0)
            .Append(current).Distinct().OrderBy(s => s.X).ThenBy(s => s.Y).ToArray();
    }

    internal void CycleMode(int direction)
    {
        if (!_embedded)
            _pending = _pending with { Mode = (Mode)Mathf.PosMod((int)_pending.Mode + direction, 4) };
    }

    internal void CycleSize(int direction)
    {
        int index = Mathf.PosMod(Array.IndexOf(_sizes, _pending.Size) + direction, _sizes.Length);
        _pending = _pending with { Size = _sizes[index] };
    }

    internal void Preview()
    {
        _oldPosition = _window.Position;
        _maximized = _window.Mode == Window.ModeEnum.Maximized;
        Apply(_pending);
    }

    internal void Finish(bool keep)
    {
        if (keep)
        {
            using var config = new ConfigFile();
            config.Load(FileName);
            if (!_embedded) config.SetValue("display", "mode", (int)_pending.Mode);
            config.SetValue("display", _embedded ? "editor_resolution" : "resolution", _pending.Size);
            if (config.Save(FileName) != Error.Ok) GD.PushWarning("Could not save display preferences.");
        }
        else
        {
            Apply(_before);
            if (!_embedded && _window.Mode == Window.ModeEnum.Windowed)
            {
                _window.Position = _oldPosition;
                if (_maximized) _window.Mode = Window.ModeEnum.Maximized;
            }
        }
    }

    private void Apply(Settings settings)
    {
        bool scale = true;
        if (!_embedded)
        {
            bool windowed = settings.Mode is Mode.Windowed or Mode.Borderless;
            if (windowed)
            {
                _window.Mode = Window.ModeEnum.Windowed;
                _window.Borderless = settings.Mode == Mode.Borderless;
                var area = DisplayServer.ScreenGetUsableRect(_window.CurrentScreen);
                Vector2I frame = (_window.GetSizeWithDecorations() - _window.Size).Max(Vector2I.Zero);
                var available = (area.Size - frame).Max(new Vector2I(320, 200));
                var size = settings.Size;
                float fit = Math.Min(1f, Math.Min((float)available.X / size.X, (float)available.Y / size.Y));
                _window.Size = new Vector2I(Mathf.FloorToInt(size.X * fit), Mathf.FloorToInt(size.Y * fit));
                _window.Position = area.Position + (area.Size - _window.Size) / 2;
                scale = _window.Size != size;
            }
            else
            {
                _window.Borderless = false;
                _window.Mode = settings.Mode == Mode.WindowedFullscreen
                    ? Window.ModeEnum.Fullscreen : Window.ModeEnum.ExclusiveFullscreen;
            }
        }
        _window.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        _window.ContentScaleSize = scale ? settings.Size : Vector2I.Zero;
        _window.ContentScaleMode = scale ? Window.ContentScaleModeEnum.Viewport : Window.ContentScaleModeEnum.Disabled;
    }
}
