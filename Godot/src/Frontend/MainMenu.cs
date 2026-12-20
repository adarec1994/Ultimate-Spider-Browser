using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Frontend;

public partial class MainMenu : Control
{
    private enum Screen { Legal, Film, Reveal, Title, Menu, Options, ConfirmDisplay, Load, Credits, Quit, Loading, City, Pause, Costumes, Collection, Error }
    private static readonly (string File, string? Sound)[] Films =
    [
        ("mlogonosound", "MARVEL_LOGO"), ("ATVI spin logo 640 none", "ACTIVISION"),
        ("Treyarch_USM_logo", "TREYARCH_LOGO"), ("beenox_short", null)
    ];
    private readonly AudioStreamPlayer _music = new(), _effect = new();
    private readonly Dictionary<string, AudioStreamWav?> _effects = [];
    private AudioStreamWav? _theme;
    private GameMount _mount = null!;
    private MenuPanel _panel = null!;
    private Screen _screen;
    private IntroMovie? _film;
    private int _movieIndex = -1;
    private string? _decoder;
    private string _error = "";
    private float _age, _backgroundTime, _selectionTime;
    private int _selection;
    private int _musicVolume = 8, _effectsVolume = 7;
    private string[] _choices = [];
    private SubViewportContainer? _session;
    private SubViewport? _world;
    private CityWorld? _city;
    private float _loadingExit;
    private ProcessModeEnum _cameraMode;

    private DisplayOptions _display = null!;
    private ulong _confirmUntil;
    private bool _inPause, _directCity;
    private ImageTexture? _pausedFrame;
    private bool HasCity => _directCity || _session != null || Godot.FileAccess.FileExists(TokenGame.SavePath);
    private int SecondsLeft => (int)Math.Max(0, Math.Ceiling(((long)_confirmUntil - (long)Time.GetTicksMsec()) / 1000.0));

    internal static void AttachToCity(CityWorld city, GameMount mount)
    {
        var menu = new MainMenu { Name = "PauseMenu", _directCity = true, _mount = mount, _city = city };
        city.AddChild(menu);
        menu.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        MouseFilter = MouseFilterEnum.Ignore;
        _display = new DisplayOptions(GetWindow());
        AddChild(_music);
        AddChild(_effect);
        ApplyVolume();
        TextureFilter = TextureFilterEnum.Linear;
        try
        {
            if (!_directCity)
            {
                string[] args = OS.GetCmdlineUserArgs();
                int option = Array.IndexOf(args, "--usm-dir");
                using var cfg = new ConfigFile();
                cfg.Load("res://.godot/editor/project_metadata.cfg");
                string path = option >= 0 && option + 1 < args.Length ? args[option + 1]
                    : cfg.GetValue("usm_mount", "game_directory", "").AsString();
                if (path.Length == 0) throw new DirectoryNotFoundException("Choose the game folder in the FileSystem dock.");
                _mount = GameMount.Scan(path);
            }
            _panel = new MenuPanel(_mount);
            _decoder = IntroMovie.FindDecoder();
            if (_decoder == null) GD.PushWarning("[Intro] FFmpeg unavailable. Set USM_FFMPEG to enable Bink playback.");
            _theme = MenuAudio.Read(_mount, "STREAMS_MUSIC", "FE_MUSIC_MAINMENU", true);
            foreach (var name in new[] { "FE_MM_ACCEPT", "FE_MM_BACK", "FE_MM_UDSCROLL", "FE_MM_SLIDE_IN", "FE_MM_SLIDE_OUT", "FE_START_DROP" })
                _effects[name] = MenuAudio.Read(_mount, "CITY_ARENA", name);
            if (_directCity) BeginLoading();
            else Enter(Screen.Legal);
        }
        catch (Exception e)
        {
            _error = e.Message;
            GD.PushError("[Frontend] " + e);
            Enter(Screen.Error);
        }
    }

    private void Enter(Screen screen, int selection = 0)
    {
        if (screen == Screen.Options) _display.Begin();
        if (screen == Screen.City) _city?.ResumePlay();
        _screen = screen;
        _selection = selection;
        _age = _selectionTime = 0;
        _choices = screen switch
        {
            Screen.Menu => [_panel.Text(296), _panel.Local("NEW_GAME", "NEW GAME"), _panel.Text(298),
                            _panel.Text(297), _panel.Text(259), _panel.Local("QUIT", "QUIT")],
            Screen.Pause => [_panel.Text(3), _panel.Text(259), _panel.Text(297), "MAIN MENU", _panel.Local("QUIT", "QUIT")],
            Screen.Options => ["MUSIC", "SOUND EFFECTS", "DISPLAY MODE", "RESOLUTION", "APPLY DISPLAY", _panel.Local("BACK", "BACK")],
            Screen.Costumes => Array.ConvertAll(_outfits, suit => suit.Label == 0 ? "VENOM SPIDER" : _panel.Text(suit.Label)),
            Screen.ConfirmDisplay => ["KEEP", "REVERT"],
            Screen.Quit => [_panel.Local("NO", "NO"), _panel.Local("YES", "YES")],
            Screen.Load => [_panel.Local("BACK", "BACK")],
            _ => []
        };
        if (screen == Screen.Pause && _city?.CanSwitchHero == true)
            _choices = [.. _choices[..3], _panel.Text(261), .. _choices[3..]];
        if (screen == Screen.Pause && _city?.CanDress == true)
            _choices = [.. _choices[..CostumeRow], _panel.Text(313), .. _choices[CostumeRow..]];
        GD.Print($"[Frontend] {screen}");
        QueueRedraw();
    }

    private void NextMovie()
    {
        StopFilm();
        while (_decoder != null && ++_movieIndex < Films.Length)
        {
            var (file, sound) = Films[_movieIndex];
            if (!_mount.TryGet($"game://movies/pc/{file}.dat", out var entry))
            {
                GD.PushWarning($"[Intro] Missing {file}.dat");
                continue;
            }
            try
            {
                if (sound != null) _music.Stream = MenuAudio.Read(_mount, sound + "_EN", sound);
                _film = new IntroMovie(_decoder, entry, sound == null);
                GD.Print($"[Intro] {file}");
                Enter(Screen.Film);
                return;
            }
            catch (Exception e) when (e is IOException or InvalidDataException)
            {
                GD.PushWarning("[Intro] " + e.Message);
                StopFilm();
            }
        }
        StartTitle();
    }

    private void StopFilm()
    {
        _music.Stop();
        _music.Stream = null;
        _film?.Dispose();
        _film = null;
    }

    private void StartTitle()
    {
        StopFilm();
        _music.Stream = _theme;
        if (_theme != null) _music.Play();
        Enter(Screen.Reveal);
    }

    public override void _ExitTree()
    {
        ReleasePausedFrame();
        if (_inPause || _directCity) GetTree().Paused = false;
        _film?.Dispose();
        _film = null;
    }

    private void Sound(string key)
    {
        if (_effects.GetValueOrDefault(key) is not { } clip) return;
        _effect.Stream = clip;
        _effect.Play();
    }

    private void ApplyVolume()
    {
        _music.VolumeDb = Mathf.LinearToDb(Math.Max(0.0001f, _musicVolume / 10f));
        _city?.SetCityVolume(_musicVolume / 10f, _effectsVolume / 10f);
        _effect.VolumeDb = Mathf.LinearToDb(Math.Max(0.0001f, _effectsVolume / 10f));
    }

    public override void _Process(double delta)
    {
        if (_screen == Screen.Error) return;
        if (_screen == Screen.City)
        {
            if (_city?.Tokens?.ShowingHud == true || _drewTokenHud) QueueRedraw();
            return;
        }
        _age += (float)delta;
        _selectionTime += (float)delta;
        switch (_screen)
        {
            case Screen.Legal:
                if (_age >= 3.5f) NextMovie();
                break;
            case Screen.Film:
                if (_film == null || !_film.Update(delta, _music)) NextMovie();
                break;
            case Screen.Reveal:
                if (_age >= _panel.Main.Duration(5))
                {
                    Sound("FE_START_DROP");
                    Enter(Screen.Title);
                }
                break;
            case Screen.Loading:
                _backgroundTime += (float)delta;
                UpdateLoading((float)delta);
                break;
            case Screen.ConfirmDisplay:
                if (SecondsLeft == 0) FinishDisplay(false);
                break;
            case Screen.Credits:
                if (_age * 46 > 500 + 24 * _panel.Credits.Length) LeaveCredits();
                break;
            default:
                _backgroundTime += (float)delta;
                break;
        }
        QueueRedraw();
    }

    private void BeginLoading()
    {
        var camera = _city!.GetNode<Camera3D>("FlyCamera");
        _cameraMode = camera.ProcessMode;
        camera.ProcessMode = ProcessModeEnum.Disabled;
        _loadingExit = -1;
        Enter(Screen.Loading);
        Sound("FE_MM_SLIDE_IN");
    }

    private void UpdateLoading(float delta)
    {
        if (_city!.LoadError.Length != 0)
        {
            _error = _city.LoadError;
            Enter(Screen.Error);
            return;
        }
        if (!_city.Loaded) return;
        if (_loadingExit < 0)
        {
            _loadingExit = 0;
            Sound("FE_MM_SLIDE_OUT");
        }
        else _loadingExit += delta;
        if (_loadingExit < _panel.Main.Duration(6)) return;
        _city.GetNode<Camera3D>("FlyCamera").ProcessMode = _cameraMode;
        _city.SetCityVolume(_musicVolume / 10f, _effectsVolume / 10f);
        _city.EnterPlay();
        Enter(Screen.City);
    }

    private void PlayCity(bool fresh)
    {
        _music.StreamPaused = true;
        ReleasePausedFrame();
        GetTree().Paused = false;
        _inPause = false;
        if (_directCity)
        {
            if (fresh)
            {
                _city!.NewCity();
                BeginLoading();
            }
            else Enter(Screen.City);
            return;
        }
        if (fresh && _session != null)
        {
            _session.QueueFree();
            _session = null;
        }
        if (_session == null)
        {
            _session = new SubViewportContainer { Stretch = true, Name = "Session", ShowBehindParent = true };
            AddChild(_session);
            _session.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _world = new SubViewport { Name = "Game", HandleInputLocally = false };
            _session.AddChild(_world);
            _city = GD.Load<PackedScene>("res://NYC.tscn").Instantiate<CityWorld>();
            _city.FreshTokens = fresh;
            _city.UseMount(_mount);
            _world.AddChild(_city);
        }
        _session.Visible = true;
        _session.ProcessMode = ProcessModeEnum.Pausable;
        _world!.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        if (_city!.Loaded) Enter(Screen.City);
        else BeginLoading();
    }

    private void PauseCity()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _inPause = true;
        GetTree().Paused = true;
        if (_world != null) _world.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        else if (!GetViewport().Disable3D && DisplayServer.GetName() != "headless")
        {
            using var frame = GetViewport().GetTexture().GetImage();
            if (frame != null && !frame.IsEmpty())
            {
                _pausedFrame = ImageTexture.CreateFromImage(frame);
                GetViewport().Disable3D = true;
            }
        }
        Enter(Screen.Pause);
        Sound("FE_MM_SLIDE_IN");
    }

    private void ReleasePausedFrame()
    {
        if (_pausedFrame == null) return;
        GetViewport().Disable3D = false;
        _pausedFrame.Dispose();
        _pausedFrame = null;
    }

    private void ReturnFromCity()
    {
        _inPause = false;
        if (_session != null)
        {
            _session.Visible = false;
            _session.ProcessMode = ProcessModeEnum.Disabled;
            GetTree().Paused = false;
        }
        _music.StreamPaused = false;
        if (!_music.Playing && _theme != null)
        {
            _music.Stream = _theme;
            _music.Play();
        }
        Enter(Screen.Menu);
    }

    private void FinishDisplay(bool keep)
    {
        _display.Finish(keep);
        Enter(Screen.Options, 4);
        if (_inPause && _world != null) _world.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private void LeaveCredits() => Enter(_inPause ? Screen.Pause : Screen.Menu, _inPause ? 2 : 3);

    private void Select(int index)
    {
        if (index == _selection || (index == 0 && _screen == Screen.Menu && !HasCity)) return;
        _selection = index;
        _selectionTime = 0;
        if (_screen == Screen.Costumes) ShowCostume();
        Sound("FE_MM_UDSCROLL");
    }

    private void Move(int by)
    {
        if (_choices.Length == 0) return;
        int index = Mathf.PosMod(_selection + by, _choices.Length);
        if (index == 0 && _screen == Screen.Menu && !HasCity)
            index = Mathf.PosMod(index + by, _choices.Length);
        Select(index);
    }

    private void Adjust(int by)
    {
        if (_screen == Screen.Costumes)
        {
            _turntable?.RotateY(by * Mathf.Pi / 6);
            return;
        }
        if (_screen != Screen.Options) return;
        switch (_selection)
        {
            case 0: _musicVolume = Math.Clamp(_musicVolume + by, 0, 10); break;
            case 1: _effectsVolume = Math.Clamp(_effectsVolume + by, 0, 10); break;
            case 2: _display.CycleMode(by); break;
            case 3: _display.CycleSize(by); break;
            default: return;
        }
        ApplyVolume();
        Sound("FE_MM_UDSCROLL");
    }

    private void Accept()
    {
        switch (_screen)
        {
            case Screen.Legal: case Screen.Film: NextMovie(); break;
            case Screen.Reveal: Enter(Screen.Title); break;
            case Screen.Title:
                Sound("FE_MM_SLIDE_IN");
                Enter(Screen.Menu, HasCity ? 0 : 1);
                break;
            case Screen.Menu:
                Sound("FE_MM_ACCEPT");
                switch (_selection)
                {
                    case 0: PlayCity(false); break;
                    case 1: PlayCity(true); break;
                    case 2: Enter(Screen.Load); break;
                    case 3: Enter(Screen.Credits); break;
                    case 4: Enter(Screen.Options); break;
                    case 5: Enter(Screen.Quit); break;
                }
                break;
            case Screen.Costumes: WearCostume(); break;
            case Screen.Pause:
                Sound("FE_MM_ACCEPT");
                if (_selection == CostumeRow && _city?.CanDress == true)
                {
                    OpenCostumes();
                    break;
                }
                switch (_selection)
                {
                    case 0: PlayCity(false); break;
                    case 1: Enter(Screen.Options); break;
                    case 2: Enter(Screen.Credits); break;
                    case 3 when _city?.CanSwitchHero == true:
                        if (_city.SwitchHero()) PlayCity(false);
                        break;
                    default:
                        if (_selection == _choices.Length - 1) Enter(Screen.Quit);
                        else ReturnFromCity();
                        break;
                }
                break;
            case Screen.Options:
                if (_selection == 5) Back();
                else if (_selection == 4)
                {
                    if (!_display.Changed) return;
                    _display.Preview();
                    _confirmUntil = Time.GetTicksMsec() + 15000;
                    Enter(Screen.ConfirmDisplay);
                }
                else Adjust(_selection == 0 && _musicVolume == 10 || _selection == 1 && _effectsVolume == 10 ? -10 : 1);
                break;
            case Screen.ConfirmDisplay: FinishDisplay(_selection == 0); break;
            case Screen.Quit:
                if (_selection == 1) GetTree().Quit();
                else Back();
                break;
            case Screen.Credits: case Screen.Load: Back(); break;
        }
    }

    private void Back()
    {
        if (_screen is Screen.Legal or Screen.Film) { StartTitle(); return; }
        if (_screen == Screen.Reveal) { Enter(Screen.Title); return; }
        if (_screen == Screen.Error) { GetTree().Quit(); return; }
        Sound("FE_MM_BACK");
        switch (_screen)
        {
            case Screen.Title: Enter(Screen.Quit); break;
            case Screen.Menu: Enter(Screen.Title); break;
            case Screen.Load: Enter(Screen.Menu, 2); break;
            case Screen.Pause: PlayCity(false); break;
            case Screen.Costumes: CloseCostumes(); Enter(Screen.Pause, CostumeRow); break;
            case Screen.Collection: Enter(Screen.Pause); break;
            case Screen.Credits: LeaveCredits(); break;
            case Screen.ConfirmDisplay: FinishDisplay(false); break;
            case Screen.Options: Enter(_inPause ? Screen.Pause : Screen.Menu, _inPause ? 1 : 4); break;
            case Screen.Quit:
                Enter(_inPause ? Screen.Pause : Screen.Menu, _inPause ? CostumeRow + (_city?.CanDress == true ? 2 : 1) : 5);
                break;
        }
    }

    public override void _Input(InputEvent e)
    {
        if (_screen == Screen.Loading)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e is InputEventKey { Echo: true }) return;
        bool back = e.IsActionPressed("ui_cancel") || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B };
        if (_screen == Screen.City)
        {
            if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } &&
                e is not InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start }) return;
            PauseCity();
        }
        else if (_screen == Screen.Pause && _city?.CanSwitchHero == true &&
                 (e is InputEventKey { Pressed: true, PhysicalKeycode: Key.F2 } ||
                  e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.X }))
        {
            if (_city.SwitchHero()) PlayCity(false);
        }
        else if (_screen == Screen.Pause && _city?.Tokens != null &&
                 (e is InputEventKey { Pressed: true, PhysicalKeycode: Key.U } ||
                  e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Y }))
        {
            _city.Tokens.OpenCollection();
            Enter(Screen.Collection);
        }
        else if (_screen == Screen.Collection)
        {
            if (back || e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }) Back();
            else if (e.IsActionPressed("ui_left")) _city?.Tokens?.Browse(-1);
            else if (e.IsActionPressed("ui_right")) _city?.Tokens?.Browse(1);
            else if (e.IsActionPressed("ui_up") || e.IsActionPressed("ui_down")) _city?.Tokens?.SwitchPage();
            else if (e.IsActionPressed("ui_accept") && _city?.Tokens?.Track() == true) PlayCity(false);
            else return;
        }
        else if (back || e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }) Back();
        else if (e is InputEventMouse)
        {
            Vector2 point = (((InputEventMouse)e).Position - Origin) / Zoom;
            int hit = HitTest(point);
            if (hit >= 0) Select(hit);
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } &&
                (_choices.Length == 0 || hit == _selection))
            {
                if (_screen == Screen.Options && hit < 4 && point.X >= OptionCenter - OptionWidth / 2)
                    Adjust(point.X < OptionCenter ? -1 : 1);
                else Accept();
            }
        }
        else if (e.IsActionPressed("ui_accept") || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start or JoyButton.A }) Accept();
        else if (e.IsActionPressed("ui_down")) Move(1);
        else if (e.IsActionPressed("ui_up")) Move(-1);
        else if (e.IsActionPressed("ui_left")) Adjust(-1);
        else if (e.IsActionPressed("ui_right")) Adjust(1);
        else return;
        GetViewport().SetInputAsHandled();
    }
}
