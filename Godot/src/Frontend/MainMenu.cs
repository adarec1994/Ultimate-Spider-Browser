using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend.Ui;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Frontend;

public partial class MainMenu : Control
{
    private enum Screen { Legal, Film, Reveal, Title, Menu, Options, ConfirmDisplay, Load, Name, Credits, Quit, Loading, City, Pause, Characters, Collection, Goals, Save, Messages, Message, Unlockables, Gallery, Art, Error }
    private static readonly (string File, string? Sound)[] Films =
    [
        ("mlogonosound", "MARVEL_LOGO"), ("ATVI spin logo 640 none", "ACTIVISION"),
        ("Treyarch_USM_logo", "TREYARCH_LOGO"), ("beenox_short", null)
    ];
    private readonly AudioStreamPlayer _music = new();
    private readonly Dictionary<string, AudioStreamWav?> _effects = [];
    private AudioStreamWav? _theme;
    private GameMount _mount = null!;
    private MenuPanel _panel = null!;
    private Screen _screen;
    private IntroMovie? _film;
    private int _movieIndex = -1;
    private string? _decoder;
    private string _error = "";
    private float _age;
    private int _selection;
    private int _musicVolume, _effectsVolume;
    private string[] _choices = [];
    private (SubViewportContainer Session, SubViewport World, CityWorld City)? _staging;
    private SubViewportContainer? _session;
    private SubViewport? _world;
    private CityWorld? _city;
    private float _loadingExit;
    private ProcessModeEnum _cameraMode;

    private DisplayOptions _display = null!;
    private GraphicsOptions _graphics = null!;
    private ulong _confirmUntil;
    private bool _inPause, _directCity, _freeRoam;
    private ImageTexture? _pausedFrame;
    private bool HasCity => Storyless ? _directCity || _session != null || Godot.FileAccess.FileExists(TokenGame.SavePath) : HasStory;
    private int SecondsLeft => (int)Math.Max(0, Math.Ceiling(((long)_confirmUntil - (long)Time.GetTicksMsec()) / 1000.0));

    internal static void AttachToCity(CityWorld city, GameMount mount)
    {
        var menu = GD.Load<PackedScene>("res://MainMenu.tscn").Instantiate<MainMenu>();
        (menu.Name, menu._directCity, menu._mount, menu._city) = ("PauseMenu", true, mount, city);
        city.AddChild(menu);
        menu.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Ready()
    {
        OldSaves.Bring();
        ProcessMode = ProcessModeEnum.Always;
        MouseFilter = MouseFilterEnum.Ignore;
        FindPages();
        Pads.Watch(GetWindow());
        Pads.Changed += Prompted;
        Pads.Lost += Unplugged;
        _display = new DisplayOptions(GetWindow());
        _graphics = new GraphicsOptions(GetWindow(), Array.IndexOf(OS.GetCmdlineUserArgs(), "--max-graphics") >= 0);
        _counter.Visible = _display.ShowFps;
        (_musicVolume, _effectsVolume) = (_graphics.Music, _graphics.Effects);
        if (_directCity)
        {
            _graphics.Prepare(_city!);
            _graphics.Watch(GetViewport(), _city!);
        }
        AddChild(_music);
        ApplyVolume();
        TextureFilter = TextureFilterEnum.Linear;
        try
        {
            if (!_directCity)
            {
                string path = GameFolder.Find();
                if (path.Length == 0)
                {
                    SetUp("");
                    return;
                }
                _mount = GameFolder.Open(path);
            }
            _panel = new MenuPanel(_mount);
            GameArt.Use(_panel.Assets);
            Dress();
            _decoder = IntroMovie.FindDecoder();
            if (_decoder == null) GD.PushWarning("[Intro] FFmpeg unavailable. Set USM_FFMPEG to enable Bink playback.");
            _theme = MenuAudio.Read(_mount, "STREAMS_MUSIC", "FE_MUSIC_MAINMENU", true);
            foreach (var name in new[] { "FE_MM_ACCEPT", "FE_MM_BACK", "FE_MO_UDScroll", "FE_MM_SLIDE_IN", "FE_MM_SLIDE_OUT", "FE_START_DROP" }) Clip(name);
            if (_directCity) BeginLoading();
            else Enter(Screen.Legal);
        }
        catch (Exception e)
        {
            GD.PushError("[Frontend] " + e);
            if (_mount == null)
            {
                SetUp(e.Message);
                return;
            }
            _error = e.Message;
            Enter(Screen.Error);
        }
    }

    private void SetUp(string problem)
    {
        GameFolder.Problem = problem;
        (Visible, ProcessMode) = (false, ProcessModeEnum.Disabled);
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/Setup.tscn");
    }

    private void Enter(Screen screen, int selection = 0)
    {
        if (screen == Screen.Options) _display.Begin();
        if (screen == Screen.City) _city?.ResumePlay();
        if (screen == Screen.Credits || _roll != null) Roll(screen == Screen.Credits);
        var story = StoryChoices(screen);
        if (screen is not (Screen.Message or Screen.Messages) || _screen is not (Screen.Message or Screen.Messages)) (_age, _turned) = (0, true);
        _screen = screen;
        _selection = selection;
        _ask = Ask.None;
        if (_city?.Role is { Roams: true } star) _portrait.Take(_panel.Assets, star);
        _choices = story ?? screen switch
        {
            Screen.Menu => Array.ConvertAll(_entries, e => e switch
            {
                Entry.Continue => _panel.Text(296), Entry.NewGame => _panel.Local("NEW_GAME", "NEW GAME"), Entry.FreeRoam => "FREE ROAM", Entry.Load => _panel.Text(298), Entry.Online => Together,
                Entry.Credits => _panel.Text(297), Entry.Options => _panel.Text(259), _ => _panel.Local("QUIT", "QUIT")
            }),
            Screen.Pause => [_panel.Text(3), _panel.Text(259), _panel.Text(297), "MAIN MENU", _panel.Local("QUIT", "QUIT")],
            Screen.Options => TurnOptions(),
            Screen.Characters => Array.ConvertAll(_cast, role => role.Title),
            Screen.ConfirmDisplay => ["KEEP", "REVERT"],
            Screen.Quit => [_panel.Local("NO", "NO"), _panel.Local("YES", "YES")],
            _ => []
        };
        if (story == null && screen == Screen.Pause && _city?.CanSwitchHero == true)
            _choices = [.. _choices[..3], SelectCharacter, .. _choices[3..]];
        if (story == null && screen == Screen.Pause) _choices = [.. _choices[..^2], Together, .. _choices[^2..]];
        GD.Print($"[Frontend] {screen}");
        Refresh();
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
                ApplyVolume();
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
        ApplyVolume();
        if (_theme != null) _music.Play();
        Enter(Screen.Reveal);
    }

    public override void _ExitTree()
    {
        Pads.Changed -= Prompted;
        Pads.Lost -= Unplugged;
        _duo?.Dispose();
        _duo = null;
        ReleasePausedFrame();
        if (_inPause || _directCity) SpiderBrowser.Story.Mixer.GoOn(GetTree());
        _film?.Dispose();
        _film = null;
    }

    private AudioStreamWav? Clip(string name)
    {
        if (_mount == null) return null;
        if (_effects.TryGetValue(name, out var clip)) return clip;
        var banks = SpiderBrowser.Story.SoundBanks.Of(_mount);
        return _effects[name] = banks.Read(banks.Behind(GameAssets.Hash(name)));
    }

    private void Sound(string key)
    {
        key = key switch
        {
            "FE_MM_UDSCROLL" => _inPause ? "FE_PS_UDScroll" : _screen == Screen.Load ? "FE_LD_UDScroll" : "FE_MO_UDScroll",
            "FE_MM_ACCEPT" when _inPause => "FE_PS_ACCEPT",
            "FE_MM_BACK" when _inPause => "FE_PS_BACK",
            _ => key
        };
        if (Clip(key) is not { } clip) return;
        var voice = new AudioStreamPlayer { Stream = clip, VolumeLinear = Math.Max(0.0001f, _effectsVolume / 10f * Level(key)) };
        voice.Finished += voice.QueueFree;
        AddChild(voice);
        voice.Play();
    }

    private float Level(string sample) => _mount == null ? 1f : SpiderBrowser.Story.SoundBanks.Of(_mount).About(sample).Volume;

    private void ApplyVolume()
    {
        _music.VolumeLinear = Math.Max(0.0001f, _musicVolume / 10f * (_music.Stream is not { } tune ? 1f : tune == _theme ? Level("FE_MUSIC_MAINMENU") : tune == _anthem ? Level("FE_MUSIC_CREDITS") : 1f));
        _city?.SetCityVolume(_musicVolume / 10f, _effectsVolume / 10f);
    }

    public override void _Process(double delta)
    {
        if (_screen == Screen.Error) return;
        UpdateOnline((float)delta);
        if (_screen is (Screen.Legal or Screen.Film or Screen.Reveal or Screen.Title or Screen.Menu) &&
            !_directCity && _city == null && _session == null && !_visiting && delta < 0.04)
        {
            _staging ??= CreateSession();
            int budget = _screen switch
            {
                Screen.Legal => _age < 0.65f ? 9 : 16,
                Screen.Film => delta < 0.020 ? 2 : 1,
                _ => 4
            };
            _staging.Value.City.PrepareScene(budget);
        }
        if (_screen == Screen.City)
        {
            if (_city?.Tokens?.ShowingHud == true || _drewTokenHud) QueueRedraw();
            return;
        }
        if (_screen != Screen.Loading && _catching.Length == 0 && !ChatBox.Writes && Pads.Repeat((float)delta) is { } way) Read(new InputEventAction { Action = way, Pressed = true });
        _age += (float)delta;
        TurnFigure((float)delta);
        if (_inPause) _city?.Hud?.Wind((float)delta, _screen == Screen.Message);
        switch (_screen)
        {
            case Screen.Legal:
                if (_age >= 3.5f) NextMovie();
                break;
            case Screen.Film:
                if (_film == null || !_film.Update(delta, _music)) NextMovie();
                break;
            case Screen.Reveal:
                if (_age >= _reveal.Length)
                {
                    Sound("FE_START_DROP");
                    Enter(Screen.Title);
                }
                break;
            case Screen.Loading:
                UpdateLoading((float)delta);
                break;
            case Screen.ConfirmDisplay:
                if (SecondsLeft == 0) FinishDisplay(false);
                break;
            case Screen.Credits:
                _roll?.Advance((float)delta, CreditsRoll.Pushed());
                if (_roll is not { Over: false }) LeaveCredits();
                break;
        }
        Refresh();
    }

    private (SubViewportContainer, SubViewport, CityWorld) CreateSession()
    {
        var session = new SubViewportContainer
        {
            Name = "Upcoming", Stretch = true, ShowBehindParent = true, Visible = false, ProcessMode = ProcessModeEnum.Disabled
        };
        AddChild(session);
        session.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var world = new SubViewport
        {
            Name = "Game", HandleInputLocally = false, AudioListenerEnable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
        };
        session.AddChild(world);
        var city = GD.Load<PackedScene>("res://NYC.tscn").Instantiate<CityWorld>();
        city.StoryMode = StoryWanted;
        city.UseMount(_mount);
        _graphics.Prepare(city);
        world.AddChild(city);
        return (session, world, city);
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
            if (_world != null) _world.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
            _loadingExit = 0;
            _loading.Leave();
            Sound("FE_MM_SLIDE_OUT");
        }
        else _loadingExit += delta;
        if (_loadingExit < _loading.Length) return;
        _city.GetNode<Camera3D>("FlyCamera").ProcessMode = _cameraMode;
        _city.SetCityVolume(_musicVolume / 10f, _effectsVolume / 10f);
        _city.EnterPlay();
        if (_city.Story is { } story) story.UnlockablesWanted += ShowUnlockables;
        if (_duo?.Hosting == true) _city.DefaultToSpidey(StoryBeaten);
        Enter(Screen.City);
        if (_late.Length > 0) Parted(_late);
        _late = "";
    }

    private void PlayCity(bool fresh)
    {
        if (_inPause) Sound("FE_PS_OUT");
        CloseStage();
        _music.StreamPaused = true;
        ReleasePausedFrame();
        if (_city?.Hud is { } hud) hud.Covered = false;
        _inPause = false;
        if (_directCity)
        {
            GoOn(fresh);
            if (fresh)
            {
                (_city!.Resume, _city.Named) = (_begin, _named);
                _begin = null;
                _graphics.Prepare(_city);
                _city.NewCity();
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
            (_session, _world, _city) = _staging ?? CreateSession();
            _staging = null;
            _session.Name = "Session";
            bool story = _visiting ? _tells : StoryWanted;
            if (_city.StoryMode != story || _city.LoadError.Length != 0) _city.NewCity();
            _city.StoryMode = story;
            (_city.FreeRoam, _city.RoamSlot) = (_freeRoam && !_visiting, RoamSlot);
            _city.FreshTokens = fresh;
            if (_visiting) (_city.StartAs, _city.Visiting) = (_duo!.Part.Name, true);
            if (_visiting) _city.Tokens?.Forget();
            (_city.Resume, _city.Named) = (_begin, _named);
            _begin = null;
            _graphics.Prepare(_city);
            _graphics.Watch(_world, _city);
            _counter.World = _world;
        }
        _session.Visible = true;
        _session.ProcessMode = ProcessModeEnum.Always;
        _world!.ProcessMode = ProcessModeEnum.Pausable;
        GoOn(fresh);
        _world.RenderTargetUpdateMode = _city!.Loaded ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (_city.Loaded) Enter(Screen.City);
        else BeginLoading();
    }

    private void GoOn(bool fresh)
    {
        if (!fresh && _city?.Hud is { Holding: true } hud) hud.HoldOn();
        else SpiderBrowser.Story.Mixer.GoOn(GetTree());
    }

    private static int Shoulder(InputEvent e) => e is InputEventJoypadButton { Pressed: true } button ? button.ButtonIndex switch { JoyButton.LeftShoulder => -1, JoyButton.RightShoulder => 1, _ => 0 } : 0;

    private void PauseCity()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        if (_display.ShowFps && _city?.GetViewport().GetCamera3D() is { } eye) _city.Census(eye);
        _inPause = true;
        _city?.Story?.KeepRoam();
        SpiderBrowser.Story.Mixer.Stand(GetTree(), true);
        if (_city?.Hud is { } hud) hud.Covered = true;
        if (_session != null) _session.ProcessMode = ProcessModeEnum.Disabled;
        if (_world != null) _world.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        else if (!GetViewport().Disable3D && DisplayServer.GetName() != "headless")
        {
            if (_chat is { Visible: true } chat)
            {
                chat.Visible = false;
                RenderingServer.ForceDraw(false);
                chat.Visible = true;
            }
            using var frame = GetViewport().GetTexture().GetImage();
            if (frame != null && !frame.IsEmpty())
            {
                _pausedFrame = ImageTexture.CreateFromImage(frame);
                GetViewport().Disable3D = true;
            }
        }
        Enter(Screen.Pause);
        Sound("FE_PS_IN");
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
        var last = _visiting ? Entry.Online : _freeRoam ? Entry.FreeRoam : Entry.Continue;
        if (_visiting && !_directCity)
        {
            _duo?.Leave();
            DropSession();
            (_visiting, _freeRoam) = (false, false);
        }
        _inPause = false;
        if (_session != null)
        {
            _session.Visible = false;
            _session.ProcessMode = _world!.ProcessMode = ProcessModeEnum.Disabled;
            SpiderBrowser.Story.Mixer.GoOn(GetTree());
        }
        _music.StreamPaused = false;
        if (!_music.Playing && _theme != null)
        {
            _music.Stream = _theme;
            _music.Play();
        }
        Enter(Screen.Menu, Math.Max(0, At(last)));
    }

    private void FinishDisplay(bool keep)
    {
        _display.Finish(keep);
        _page = "Display";
        Enter(Screen.Options, OptionAt("apply"));
        RedrawBehind();
    }

    private CreditsRoll? _roll;
    private AudioStreamWav? _anthem;

    private void Roll(bool on)
    {
        _roll = on ? new CreditsRoll(_panel.Credits) : null;
        _music.Stop();
        _music.Stream = on ? _anthem ??= MenuAudio.Read(_mount, "STREAMS_MUSIC", "FE_MUSIC_CREDITS", true) : _inPause ? null : _theme;
        ApplyVolume();
        if (_music.Stream == null) return;
        _music.StreamPaused = false;
        _music.Play();
    }

    private void LeaveCredits() => Enter(_inPause ? Screen.Pause : Screen.Menu, _inPause ? RowOf(Row.Credits, 2) : At(Entry.Credits));
    private int RowOf(Row row, int otherwise) => Tale != null && Array.IndexOf(_rows, row) is >= 0 and var at ? at : otherwise;

    private void Select(int index)
    {
        if (index == _selection || (index == 0 && _screen == Screen.Menu && !HasCity)) return;
        _selection = index;
        if (_screen == Screen.Characters) ShowOutfit();
        if (_screen == Screen.Gallery) Exhibit();
        Sound("FE_MM_UDSCROLL");
    }

    private void Move(int by)
    {
        if (_ask != Ask.None)
        {
            if (!Telling) _askSecond = !_askSecond;
            Sound("FE_MM_UDSCROLL");
            return;
        }
        if (_choices.Length == 0 || _screen is Screen.Message or Screen.Art) return;
        int index = Mathf.PosMod(_selection + by, _choices.Length);
        if (index == 0 && _screen == Screen.Menu && !HasCity)
            index = Mathf.PosMod(index + by, _choices.Length);
        Select(index);
    }

    private void Adjust(int by)
    {
        if (_ask != Ask.None)
        {
            Move(by);
            return;
        }
        if (AdjustGallery(by)) return;
        if (_screen == Screen.Characters)
        {
            TryOutfit(Mathf.PosMod(_tried[Looked] + by, Outfits.Length));
            return;
        }
        if (_screen == Screen.Options && AdjustOption(by)) Sound(OptionKey switch { "music" => "FE_OP_Musicvol", "effects" => "FE_OP_Soundvol", _ => "FE_PS_Toggle" });
    }

    private void Accept()
    {
        if (AcceptStory()) return;
        switch (_screen)
        {
            case Screen.Legal: case Screen.Film: NextMovie(); break;
            case Screen.Reveal: Enter(Screen.Title); break;
            case Screen.Title:
                Sound("FE_MM_Start");
                Sound("FE_HD_IN");
                Enter(Screen.Menu, HasCity ? 0 : 1);
                break;
            case Screen.Menu:
                Sound("FE_MM_ACCEPT");
                switch (_entries[_selection])
                {
                    case Entry.Continue: Continue(); break;
                    case Entry.NewGame when Unsaved: Question(Ask.NewGame, true); break;
                    case Entry.NewGame: NameNew(); break;
                    case Entry.FreeRoam when StoryRuns && !_city!.Story!.MaySave: Question(Ask.FreeRoam, true, "THE STORY CANNOT BE KEPT AT THIS POINT.\nGO TO FREE ROAM ANYWAY?"); break;
                    case Entry.FreeRoam: Roam(); break;
                    case Entry.Load: Enter(Screen.Load, Math.Max(0, Newest)); break;
                    case Entry.Credits: Enter(Screen.Credits); break;
                    case Entry.Options: OpenOptions(); break;
                    case Entry.Online: OpenOnline(); break;
                    case Entry.Quit: Enter(Screen.Quit); break;
                }
                break;
            case Screen.Characters: PickCharacter(); break;
            case Screen.Pause:
                Sound("FE_MM_ACCEPT");
                switch (_selection)
                {
                    case 0: PlayCity(false); break;
                    case 1: OpenOptions(); break;
                    case 2: Enter(Screen.Credits); break;
                    case 3 when _city?.CanSwitchHero == true: OpenCharacters(); break;
                    default:
                        if (_selection == _choices.Length - 1) Enter(Screen.Quit);
                        else if (_choices[_selection] == Together) OpenOnline();
                        else ReturnFromCity();
                        break;
                }
                break;
            case Screen.Options:
                AcceptOption();
                break;
            case Screen.ConfirmDisplay: FinishDisplay(_selection == 0); break;
            case Screen.Quit:
                if (_selection == 1) GetTree().Quit();
                else Back();
                break;
            case Screen.Credits: Back(); break;
        }
    }

    private void Back()
    {
        if (BackStory()) return;
        if (_screen is Screen.Legal or Screen.Film) { StartTitle(); return; }
        if (_screen == Screen.Reveal) { Enter(Screen.Title); return; }
        if (_screen == Screen.Error) { GetTree().Quit(); return; }
        Sound("FE_MM_BACK");
        if (_screen == Screen.Options && LeaveOptionPage()) return;
        switch (_screen)
        {
            case Screen.Title: Enter(Screen.Quit); break;
            case Screen.Menu: Enter(Screen.Title); break;
            case Screen.Load: Enter(Screen.Menu, At(Entry.Load)); break;
            case Screen.Pause: PlayCity(false); break;
            case Screen.Characters: CloseCostumes(); Enter(Screen.Pause, RowOf(Row.Switch, 3)); break;
            case Screen.Collection: Enter(Screen.Pause); break;
            case Screen.Credits: LeaveCredits(); break;
            case Screen.ConfirmDisplay: FinishDisplay(false); break;
            case Screen.Options when Online:
                Enter(_inPause ? Screen.Pause : Screen.Menu, _inPause ? RowOf(Row.Online, _city?.CanSwitchHero == true ? 4 : 3) : At(Entry.Online));
                break;
            case Screen.Options: Enter(_inPause ? Screen.Pause : Screen.Menu, _inPause ? RowOf(Row.Options, 1) : At(Entry.Options)); break;
            case Screen.Quit:
                Enter(_inPause ? Screen.Pause : Screen.Menu, _inPause ? _city?.CanSwitchHero == true ? 6 : 5 : At(Entry.Quit));
                break;
        }
    }

    public override void _Input(InputEvent e) => Read(e);

    private void Prompted()
    {
        if (_screen is not Screen.Loading && _panel != null) Refresh();
    }

    private void Unplugged()
    {
        if (_screen == Screen.City && _city?.Map?.Up != true && _city?.Hud?.Darkens != true && _city?.Hud?.Growing != true && _city?.Story?.MayPause != false) PauseCity();
    }

    private float _wheel;

    private int Notches(InputEventMouseButton wheel)
    {
        if (!wheel.Pressed) return 0;
        float by = (wheel.Factor > 0f ? wheel.Factor : 1f) * (wheel.ButtonIndex == MouseButton.WheelUp ? -1f : 1f);
        _wheel = MathF.Sign(by) == MathF.Sign(_wheel) || _wheel == 0f ? _wheel + by : by;
        int whole = (int)(_wheel + 0.001f * MathF.Sign(_wheel));
        _wheel -= whole;
        return whole;
    }

    private void Turns(InputEventMouseButton wheel, Vector2 point)
    {
        if (wheel.ButtonIndex is MouseButton.WheelLeft or MouseButton.WheelRight || Notches(wheel) is not (not 0 and var by)) return;
        if (_ask == Ask.None && _screen == Screen.Options && Options.Wheel(by))
        {
            if (HitTest(point) is >= 0 and var under) Select(under);
            else
            {
                int least = Options.First, most = Options.Last;
                if (_selection < least || _selection > most) Select(Math.Clamp(_selection, least, most));
            }
            return;
        }
        Move(Math.Sign(by));
    }

    private void Read(InputEvent e)
    {
        if (ChatBox.Writes) return;
        if (_screen == Screen.Loading)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (Rebind(e) || TypeOnline(e) || WriteName(e))
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e is InputEventKey { Echo: true } || e is InputEventJoypadMotion && Pads.Stale) return;
        if (_screen == Screen.Message && _selection < _messages.Length && _city?.Hud?.Winds(e, _messages[_selection].Text) == true)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        bool back = e.IsActionPressed("ui_cancel") || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B or JoyButton.Y or JoyButton.Back };
        if (_screen == Screen.City)
        {
            if (_city?.Story?.Skip(e) == true)
            {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_city?.Map?.Up == true || _city?.Hud?.Darkens == true || _city?.Hud?.Growing == true || _city?.Story?.MayPause == false) return;
            if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } &&
                e is not InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start }) return;
            PauseCity();
        }
        else if (_screen == Screen.Pause && Tale == null && _city?.Tokens != null &&
                 (e is InputEventKey { Pressed: true, PhysicalKeycode: Key.U } ||
                  e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Y }))
        {
            _city.Tokens.OpenCollection();
            Enter(Screen.Collection);
        }
        else if (_screen == Screen.Collection)
        {
            if (back || e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }) Back();
            else if (e.IsActionPressed("ui_left") || Shoulder(e) < 0) _city?.Tokens?.Browse(-1);
            else if (e.IsActionPressed("ui_right") || Shoulder(e) > 0) _city?.Tokens?.Browse(1);
            else if (e.IsActionPressed("ui_up") || e.IsActionPressed("ui_down")) _city?.Tokens?.SwitchPage();
            else if (e is InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
            {
                if (Notches(wheel) is not 0 and var by) _city?.Tokens?.Browse(by);
            }
            else if (e.IsActionPressed("ui_accept") && _city?.Tokens?.Track() == true) PlayCity(false);
            else return;
        }
        else if (back || e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }) Back();
        else if (_screen == Screen.Title && Starts(e)) Accept();
        else if (e is InputEventMouse)
        {
            Vector2 point = ((InputEventMouse)e).Position;
            int hit = HitTest(point);
            bool click = e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left };
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight } wheel)
            {
                Turns(wheel, point);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_ask != Ask.None)
            {
                if (hit >= 0 && !Telling && _askSecond != (hit == 1)) Move(1);
                if (click && hit >= 0) Accept();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_screen == Screen.Options && (click || e is InputEventMouseMotion { ButtonMask: var held } && (held & MouseButtonMask.Left) != 0) && Options.Drag(point) is { } dragged)
            {
                Select(dragged);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_screen == Screen.Characters && SuitHit(point) is >= 0 and var suit) TryOutfit(suit);
            if (_screen == Screen.Characters && click && FurtherHit(point) is >= 0 and var further) (hit, click) = (further, false);
            if (hit >= 0 && (click || _screen != Screen.Gallery)) Select(hit);
            if (click && (_choices.Length == 0 || hit == _selection))
            {
                if (_screen == Screen.Options && (Binding(OptionKey, out _, out _) ? Options.Rows[hit].Arrow(point) : Options.Rows[hit].Side(point)) is not 0 and var side) Adjust(side);
                else Accept();
            }
        }
        else if (e.IsActionPressed("ui_accept") || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start or JoyButton.A }) Accept();
        else if (e.IsActionPressed("ui_down")) Move(1);
        else if (e.IsActionPressed("ui_up")) Move(-1);
        else if (e.IsActionPressed("ui_left") || Shoulder(e) < 0) Adjust(-1);
        else if (e.IsActionPressed("ui_right") || Shoulder(e) > 0) Adjust(1);
        else return;
        GetViewport().SetInputAsHandled();
    }
}
