using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Frontend;

internal readonly record struct EnemyBar(Vector3 Head, Vector3 Place, float Left, bool Webbed, float Slept);

public partial class CombatHud : Control
{
    private const float LineHeight = 22f, FontHeight = 24f, TitleHeight = 34f;
    internal static readonly Color TextColor = Color.Color8(0xC8, 0xC8, 0xC8), LinkColor = Color.Color8(0xE6, 0xD0, 0x3F);
    private static readonly string[] Gauges = ["hg_hero_spiderman", "hg_hero_spiderman_ex_01", "hg_hero_spiderman_ex_02", "hg_hero_spiderman_ex_03"];

    private CityWorld _city = null!;
    private GameAssets _assets = null!;
    private SoundTable _sounds = null!;
    private readonly Dictionary<string, HudPanel?> _panels = [];
    private MenuFont? _body, _title;
    internal GameAssets Assets => _assets;
    internal MenuFont? Body => _body;
    internal MenuFont? Title => _title;
    internal MenuFont? Digits { get; private set; }
    private Texture2D? _frame;
    private byte[] _strings = [];
    private HudPanel? _gauge;
    private int _worn;
    private SpiderMan? _hero;
    private string _icon = "";
    private float _open, _hint, _box, _dark, _darkRate, _gun = float.MaxValue;
    private bool _gaugeOn, _hintOn, _boxOn, _drew;
    private int _hintLook, _boxLook;
    private bool _choice, _right;
    private string _hintText = "", _boxTitle = "", _boxText = "";
    private float _hintLeft, _tick;
    private int _ticks;
    private Action<int>? _closed;
    private bool _held, _mute;
    private ComicPage? _page;
    private readonly ComicPage?[] _pages = new ComicPage?[2];

    public bool Asking => _boxOn || _box > 0f;
    public float Darkness => _dark;
    internal bool Darkens => _darkRate > 0f;
    public string Hint => _hintOn ? _hintText : "";
    public string Question => _boxOn ? _boxText : "";
    public bool Choosing => _boxOn && _choice;
    public bool Holding => _held;
    internal bool Covered { get; set; }
    public string Warning => _page == null ? "" : _page == _pages[0] ? "left" : "right";
    public float GaugeFill => _gauge == null || _open < _gauge.Length(0) ? 0f : _hero?.Health.Fraction ?? 0f;

    internal static CombatHud Attach(CityWorld city, GameAssets assets)
    {
        var layer = new CanvasLayer { Name = "Hud", Layer = -1 };
        var hud = new CombatHud { Name = "Combat", _city = city, _assets = new GameAssets(assets.Mount) { ExpandDxt1 = true } };
        layer.AddChild(hud);
        city.AddChild(layer);
        hud.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        return hud;
    }

    public override void _Ready()
    {
        Pads.Watch(GetTree().Root);
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Always;
        TextureFilter = TextureFilterEnum.Linear;
        AddChild(_rustle);
        _sounds = new SoundTable(_assets, ["CITY_ARENA"]);
        MenuFont? Font(string name)
        {
            var entry = _assets.Find(17, GameAssets.Hash(name));
            return entry == null || _assets.ResolveTexture(entry, name) == null ? null : new MenuFont(_assets, entry, name);
        }
        (_body, _title, Digits) = (Font("I_UPUPANDAWAY"), Font("DAMNNOISYKIDS"), Font("BADABOOM"));
        _strings = _assets.Find(48, GameAssets.Hash("GLOBALTEXT_ENGLISH_PS2"))?.ReadBytes(1 << 20) ?? [];
        ReadAnew();
        if (_assets.TryGet("game://packs/back_panel.dat", out var frame))
        {
            using var image = new Image();
            if (image.LoadPngFromBuffer(frame.ReadBytes(1 << 20)) == Error.Ok) _frame = ImageTexture.CreateFromImage(image);
        }
        _pages[0] = ComicPage.Load(_assets, "CITY_CAR_COMBAT_PANEL_PACK", "gun_panel_left");
        _pages[1] = ComicPage.Load(_assets, "CITY_CAR_COMBAT_PANEL_PACK", "gun_panel_right");
    }

    internal string Words(int id, string fallback = "")
    {
        if (_strings.Length < 16 || 20 + 4 * id > _strings.Length) return fallback;
        int start = BitConverter.ToInt32(_strings, 8) + BitConverter.ToInt32(_strings, 16 + 4 * id);
        int end = start < 0 || start >= _strings.Length ? -1 : Array.IndexOf(_strings, (byte)0, start);
        if (end < 0) return fallback;
        string text = _anew.GetValueOrDefault(id) ?? Encoding.Latin1.GetString(_strings, start, end - start);
        foreach (var (button, key) in Keys) text = text.Replace(button, $"\"{key}\"");
        if (id is 730 or 745 && _hero != null) text = text.Replace(Player.HeroRole.Spider.Title, Player.HeroRole.Of(_hero).Title);
        if (id is 428 or 746 or 764 or 765 && _hero is Carnage or Rhino or Beetle or Electro or Boomerang or Shocker or ShieldAgent or Officer or Mercenary or Gangster or HighRoller or HumanTorch or Octopus) text = text.Replace(Player.HeroRole.Venom.Title, Player.HeroRole.Of(_hero).Title);
        if (id == 614 && _hero is Officer) text = "RAM OR SHOOT THE CAR TO STOP IT!";
        if (id == 614 && _hero is Sable) text = "SHOOT THE CAR TO STOP IT!";
        return text;
    }

    private void ReadAnew()
    {
        if (!_assets.TryGet("game://usm_lte.usm", out var file)) return;
        foreach (var line in Encoding.Latin1.GetString(file.ReadBytes(1 << 20)).TrimEnd('\0').Split('\n'))
            if (line.IndexOf('=') is var cut and > 0 && int.TryParse(line[..cut], out int id)) _anew[id] = line[(cut + 1)..].Trim().Replace("\\n", "\n");
    }

    private readonly Dictionary<int, string> _anew = [];
    private static readonly (string Button, string Key)[] Keys =
        [("~square", "Q"), ("~circle", "F"), ("~triangle", "E"), ("~cross", "SPACE"), ("~l2", "LEFT MOUSE"), ("~r2", "RIGHT MOUSE"), ("~r3", "B"), ("~select", "M"),
            ("~start", "ESC"), ("~forward", "W"), ("~left", "A"), ("~right", "D"), ("~updown", "UP & DOWN"), ("~both_lr", "LEFT MOUSE & RIGHT MOUSE")];

    internal HudPanel? Panel(string name)
    {
        if (!_panels.TryGetValue(name, out var panel)) _panels[name] = panel = HudPanel.Load(_assets, name);
        return panel;
    }

    private HudPanel? GuestPanel(Player.HeroRole role, string name, string? dress = null)
    {
        string key = $"{role.Name}/{name}{dress}";
        if (_panels.TryGetValue(key, out var panel)) return panel;
        panel = HudPanel.Load(_assets, name);
        if (panel != null && GuestFigure.Load(dress ?? role.Figure) is { } figure)
        {
            panel.Refit("HG_hero_spiderman_icon", figure.GetMeta(GuestFigure.GaugeKey).As<Texture2D>());
            panel.Refit("HG_hero_spiderman_icon_white", figure.GetMeta(GuestFigure.GaugeFlashKey).As<Texture2D>());
            panel.Repaint("HG_hero_spiderman_back", figure.GetMeta(GuestFigure.TrimKey).AsColor());
        }
        return _panels[key] = panel;
    }

    internal void Play(string sound)
    {
        if (_sounds.Sample(GameAssets.Hash(sound)) is not { Wave: { } wave } clip) return;
        var voice = new AudioStreamPlayer
        {
            Stream = wave, VolumeLinear = _city.EffectsGain * clip.Tone.Volume, PitchScale = clip.Tone.Pitch, Bus = Story.Mixer.For(clip.Tone.Kind)
        };
        voice.Finished += voice.QueueFree;
        AddChild(voice);
        voice.Play();
    }

    internal Story.Speaker? Play(string sound, Vector3 at, float pitch = 1f)
    {
        if (_sounds.Sample(GameAssets.Hash(sound)) is not { Wave: { } wave } clip) return null;
        var speaker = new Story.Speaker { Name = "Sign", Once = true, Gain = _city.EffectsGain };
        _city.AddChild(speaker);
        speaker.GlobalPosition = at;
        speaker.Play(wave, clip.Tone, clip.Tone.Pitch * pitch);
        return speaker;
    }

    internal void Changes(SpiderMan hero)
    {
        if (_gaugeOn && hero == _hero) _gauge = GaugeOf(Player.HeroRole.Of(hero), _worn, hero is Electro { Bare: true } or Officer { Stout: true }, hero is Electro { Classic: true } ? ClassicData.Figure : null);
    }

    internal void Follow(SpiderMan? hero, int level)
    {
        _worn = level;
        if (hero == null)
        {
            if (_gaugeOn) Play("FE_HEALTH_METER_CLOSE");
            _gaugeOn = false;
            return;
        }
        bool venom = hero.Huge, sable = hero is Sable;
        var role = Player.HeroRole.Of(hero);
        bool peter = !venom && !role.Guest && !role.Roams && level == 5;
        var gauge = peter ? Panel("hg_hero_peter") : GaugeOf(role, level, hero is Electro { Bare: true } or Officer { Stout: true }, hero is Electro { Classic: true } ? ClassicData.Figure : null);
        if (gauge != _gauge) _open = 0f;
        if (!_gaugeOn || hero != _hero) Play("FE_HEALTH_METER_OPEN");
        (_gauge, _hero, _gaugeOn) = (gauge, hero, true);
        _icon = sable ? "HG_TP_sable_icon_white" : $"HG_hero_{(venom ? "venom" : peter ? "peter" : "spiderman")}_icon_white";
    }

    private HudPanel? GaugeOf(Player.HeroRole role, int level, bool bare = false, string? dress = null)
    {
        level = Math.Clamp(level, 0, 3);
        if (role == Player.HeroRole.Octopus) dress = OctopusData.Figure;
        return dress != null ? GuestPanel(role, Gauges[level], dress) : role.Guest ? GuestPanel(role, Gauges[level]) : role == Player.HeroRole.Sable ? Sables(level) : role == Player.HeroRole.Carnage ? Faced("carnage") : role == Player.HeroRole.Rhino ? Faced("rhino") : role == Player.HeroRole.Goblin ? Faced("goblin") :
            role == Player.HeroRole.Wolverine ? Faced("wolverine", Gauges[level], "spiderman") : role == Player.HeroRole.Beetle ? Faced("beetle", Gauges[level], "spiderman") : role == Player.HeroRole.Boomerang ? Masked("boomerang", Gauges[level], BoomerangMark.Face) : role == Player.HeroRole.Torch ? Masked("torch", Gauges[level], TorchMark.Face) : role.Hired ? Masked(role.Name, Gauges[level], plain => MercMark.Face(plain, Array.IndexOf(Player.HeroRole.Mercs, role))) : role.Ganged ? Masked(role.Name, Gauges[level], plain => GangMark.Face(plain, role)) : role == Player.HeroRole.Officer ? Masked(bare ? "officer_fat" : "officer", Gauges[level], plain => CopMark.Face(plain, bare)) : role == Player.HeroRole.Agent ? Masked("agent", Gauges[level], ShieldMark.Face) : role == Player.HeroRole.Shocker ? Faced("shocker", Gauges[level], "spiderman") : role == Player.HeroRole.Electro ? Faced(bare ? "electro_nosuit" : "electro_suit", Gauges[level], "spiderman") : Panel(role.Symbiote ? "hg_hero_venom" : Gauges[level]);
    }

    private const float Lesser = 0.72f, Lower = 53f, Inward = 15f, Tiny = 0.62f;
    private const float MateStep = 43f;

    private sealed class Fellow(Ally ally)
    {
        public readonly Ally Ally = ally;
        public float Open;
        public bool Lasts => Ally.Alive && Open > 0f;
    }

    private readonly List<Fellow> _fellows = [];
    public float MateFill => _fellows.Find(f => f.Lasts)?.Ally.Share ?? -1f;

    private void KeepFellows(float dt)
    {
        _fellows.RemoveAll(f => !f.Ally.Alive);
        if (_gaugeOn)
            foreach (var ally in _city.Others)
                if (!_fellows.Exists(f => f.Ally == ally)) _fellows.Add(new Fellow(ally));
        foreach (var fellow in _fellows) fellow.Open = Math.Clamp(fellow.Open + (_gaugeOn && fellow.Ally.Shown ? dt : -dt), 0f, 1f);
        _fellows.RemoveAll(f => f.Open <= 0f);
        _fellows.Sort((a, b) => a.Ally.Number.CompareTo(b.Ally.Number));
    }

    private void DrawMate(Transform2D page, Fellow fellow, float lower)
    {
        var ally = fellow.Ally;
        if (GaugeOf(ally.Role, 0, ally.Suit == Player.HeroCostume.Officer[1], ally.Role == Player.HeroRole.Electro && ally.Suit == Player.HeroCostume.Electro[1] ? ClassicData.Figure : null) is not { } gauge) return;
        float time = Math.Min(fellow.Open, gauge.Length(0));
        bool settled = time >= gauge.Length(0);
        string icon = ally.Role == Player.HeroRole.Sable ? "HG_TP_sable_icon_white" : $"HG_hero_{(ally.Role.Symbiote ? "venom" : "spiderman")}_icon_white";
        var small = page * new Transform2D(new Vector2(Lesser, 0f), new Vector2(0f, Lesser), new Vector2(Inward, Lower + lower));
        gauge.Draw(this, small, 0, time, "HG_hero_gauge_use", settled ? ally.Share : 0f, name => !settled || name != icon);
        if (!settled || ally.Name.Length == 0) return;
        DrawSetTransformMatrix(page);
        _body?.Write(this, ally.Name, new Vector2(86f, 118f + lower), Tiny, TextColor, false, 130f);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private HudPanel? Sables(int level)
    {
        string name = $"hg_hero_sable_{level}";
        if (!_panels.TryGetValue(name, out var panel)) _panels[name] = panel = HudPanel.Blend(_assets, "hg_tp_sable", Gauges[level], new Vector2(0f, -60f), 120f, 50f + 12.5f * level);
        return panel ?? Panel(Gauges[level]);
    }

    private HudPanel? Faced(string who, string gauge = "hg_hero_venom", string face = "venom")
    {
        string name = $"{who}/{gauge}";
        if (_panels.TryGetValue(name, out var panel)) return panel;
        panel = HudPanel.Load(_assets, gauge);
        if (panel != null && HudPanel.Load(_assets, "hg_boss_" + who) is { } boss)
            foreach (string look in new[] { "", "_white" }) panel.Refit($"HG_hero_{face}_icon{look}", CarnageMark.Mirrored(boss.Picture($"HG_boss_{who}_icon{look}")));
        return _panels[name] = panel;
    }

    private HudPanel? Masked(string who, string gauge, Func<bool, Texture2D?> face)
    {
        string name = $"{who}/{gauge}";
        if (_panels.TryGetValue(name, out var panel)) return panel;
        panel = HudPanel.Load(_assets, gauge);
        panel?.Refit("HG_hero_spiderman_icon", face(false));
        panel?.Refit("HG_hero_spiderman_icon_white", face(true));
        return _panels[name] = panel;
    }

    private bool _hintKept, _hintOwn;
    private bool HintShown => _hintOn && (_hintKept || Tips.Lets(_hintText));

    internal void Say(string text, float seconds, int look = 0, bool always = false, bool own = false)
    {
        bool shown = HintShown;
        (_hintKept, _hintOwn) = (always, own);
        if (!shown && (always || Tips.Lets(text))) Play("FE_MNIBOX_TEXT_IN");
        (_hintText, _hintLeft, _hintOn, _hintLook) = (text, seconds, true, look);
    }

    internal (string Text, int Look) Hinted => _hintOn && !_hintOwn ? (_hintText, _hintLook) : ("", 0);
    internal (string Title, string Text, int Look) Boxed => _boxOn ? (_boxTitle, _boxText, _boxLook) : ("", "", 0);
    internal bool Dims => _darkRate > 0f;
    private (string Title, string Text, int Look, float Time) _echoed = ("", "", 0, 0f);

    internal void Echo(string title, string text, int look)
    {
        if (title + text != "") Play("FE_BIGBOX_TEXT_IN");
        else if (_echoed.Text != "") Play("FE_BIGBOX_TEXT_OUT");
        _echoed = (title, text, look, 0f);
    }

    internal void Hush()
    {
        if (HintShown) Play("FE_MNIBOX_TEXT_OUT");
        _hintOn = false;
    }

    internal void Ask(string title, string text, Action? closed = null, bool hold = false) => Ask(title, text, 3, false, closed == null ? null : _ => closed(), hold);

    internal void Ask(string title, string text, int look, bool choice, Action<int>? closed, bool hold)
    {
        if (hold) Hold();
        Play("FE_BIGBOX_TEXT_IN");
        (_boxTitle, _boxText, _closed, _boxOn, _box, _asked) = (title, text, closed, true, 0f, 0f);
        (_boxLook, _choice, _right, _down, _winds) = (look, choice, false, 0f, 0);
    }

    public void Accept()
    {
        if (!_boxOn || !Answerable) return;
        Play("FE_BIGBOX_TEXT_OUT");
        _boxOn = false;
        (_box, _patience) = (0f, 1f);
        LetGo();
        var closed = _closed;
        _closed = null;
        closed?.Invoke(!_choice ? 2 : _right ? 1 : 0);
    }

    public void Turn(bool right)
    {
        if (!_boxOn || !_choice || _right == right) return;
        _right = right;
        Play("FE_MNIBOX_TEXT_IN");
    }

    internal void Hold(bool mute = false)
    {
        if (GetTree().Paused) return;
        (_held, _mute) = (true, mute);
        HoldOn();
    }

    internal void HoldOn() => Story.Mixer.Stand(GetTree(), _mute);

    internal void LetGo()
    {
        if (_held && IsInsideTree()) Story.Mixer.GoOn(GetTree());
        _held = false;
    }

    public override void _ExitTree() => LetGo();

    private static float BoxTime => 0.167f;
    private float _asked, _patience = 1f;
    private bool Answerable => _box >= BoxTime && _asked >= _patience;

    internal void Insist(float seconds) => _patience = seconds is >= 0f and <= 10f ? seconds : 1f;

    internal void Fade(bool dark, float seconds)
    {
        _darkRate = (dark ? 1f : -1f) / Math.Max(0.01f, seconds);
    }

    internal void Warn(bool left)
    {
        _page = _pages[left ? 0 : 1];
        _gun = 0f;
    }

    internal void Clear()
    {
        LetGo();
        (_hintOn, _boxOn, _closed, _page) = (false, false, null, null);
        _hint = _box = _dark = _darkRate = 0f;
    }

    public override void _Input(InputEvent input)
    {
        if (ChatBox.Writes) return;
        var raw = input;
        input = Binds.Keys(input);
        if (!_boxOn || Covered || GetTree().Paused && !_held) return;
        if (Winds(raw, _boxText)) return;
        if (_choice && Answerable && (raw.IsActionPressed("ui_left") || raw.IsActionPressed("ui_right") || input is InputEventKey { Pressed: true, PhysicalKeycode: Key.A or Key.D }))
        {
            Turn(raw.IsActionPressed("ui_right") || input is InputEventKey { PhysicalKeycode: Key.D });
            GetViewport().SetInputAsHandled();
            return;
        }
        if (input is InputEventMouse mouse)
        {
            GetViewport().SetInputAsHandled();
            if (!Pads.Pointing && input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
            int answer = Under(((InputEventMouse)MakeInputLocal(mouse)).Position);
            if (answer < 2 && Answerable) Turn(answer == 1);
            if (answer != Nothing && input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Accept();
            return;
        }
        if (!Agrees(input)) return;
        GetViewport().SetInputAsHandled();
        Accept();
    }

    internal static bool Agrees(InputEvent input) =>
        input is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Enter or Key.KpEnter or Key.Space or Key.Q or Key.Ctrl }
            or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.A or JoyButton.X };

    private const int Room = 4;
    private const float LineStep = 20f, BarLength = 120f, BarStep = 4f;
    private static readonly Rect2 Window = new(171f, 166f, 298f, 101f);
    private float _down;
    private int _winds;
    private readonly AudioStreamPlayer _rustle = new() { Name = "Rustle" };

    public float Read => _down;
    private int Written(string text) => _body?.Lines(Binds.Told(text), Window.Size.X / 0.8f).Count ?? 0;

    internal bool Winds(InputEvent input, string text)
    {
        if (Written(text) <= Room + 1) return false;
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            _down = Math.Clamp(_down + (wheel.ButtonIndex == MouseButton.WheelDown ? 0.25f : -0.25f), 0f, 1f);
            GetViewport().SetInputAsHandled();
            return true;
        }
        bool up = input.IsAction("ui_up") || input is InputEventKey { PhysicalKeycode: Key.W }, down = input.IsAction("ui_down") || input is InputEventKey { PhysicalKeycode: Key.S };
        if (!up && !down) return false;
        int way = input.IsPressed() ? down ? 1 : -1 : 0;
        if (way != 0 && _winds == 0 && _sounds.Sample(GameAssets.Hash("FE_BIGBOX_TEXT_SCROLL")) is { Wave: { } wave } clip)
        {
            (_rustle.Stream, _rustle.VolumeLinear, _rustle.PitchScale, _rustle.Bus) = (wave, _city.EffectsGain * clip.Tone.Volume, clip.Tone.Pitch, Story.Mixer.For(clip.Tone.Kind));
            _rustle.Play();
        }
        else if (way == 0) _rustle.Stop();
        _winds = way;
        GetViewport().SetInputAsHandled();
        return true;
    }

    internal void Wind(float dt, bool on)
    {
        if (!on) (_winds, _down) = (0, 0f);
        else _down = Math.Clamp(_down + _winds * BarStep / BarLength * 60f * dt, 0f, 1f);
        if (_winds == 0 || _winds < 0 && _down <= 0f || _winds > 0 && _down >= 1f) _rustle.Stop();
    }

    private const int Nothing = 3;
    private int Under(Vector2 at)
    {
        at = Page().AffineInverse() * at;
        bool On(float x) => MathF.Abs(at.X - x) < 60f && MathF.Abs(at.Y - 290f) < 18f;
        return !_choice ? On(320f) ? 2 : Nothing : On(240f) ? 0 : On(400f) ? 1 : Nothing;
    }

    private void Point()
    {
        if (_boxOn && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _pointer = true;
            Pads.Show();
        }
        else if (!_boxOn && _pointer)
        {
            _pointer = false;
            if (GetWindow().HasFocus()) Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    private bool _pointer;

    private Transform2D Page()
    {
        float zoom = Math.Max(0.001f, Math.Min(Size.X / 640f, Size.Y / 480f));
        return new Transform2D(new Vector2(zoom, 0f), new Vector2(0f, zoom), (Size - new Vector2(640f, 480f) * zoom) * 0.5f);
    }

    public override void _Process(double delta)
    {
        if (Covered || GetTree().Paused && !_held) return;
        Point();
        float dt = (float)delta;
        for (_tick += dt; _tick >= 1f / 30f; _tick -= 1f / 30f) _ticks++;
        _open = Math.Clamp(_open + (_gaugeOn ? dt : -dt), 0f, _gauge?.Length(0) ?? 0f);
        KeepFellows(dt);
        if (_hintOn && (_hintLeft -= dt) <= 0f) Hush();
        _hint = Math.Clamp(_hint + (HintShown ? dt : -dt), 0f, 0.4f);
        if (_echoed.Text != "") _echoed.Time = Math.Min(_echoed.Time + dt, BoxTime);
        if (_boxOn) (_box, _asked) = (Math.Min(_box + dt, BoxTime), _asked + dt);
        Wind(dt, _boxOn);
        _dark = Math.Clamp(_dark + _darkRate * dt, 0f, 1f);
        if (_page != null && (_gun += dt) >= _page.Length) _page = null;
        bool busy = Crowns(dt) || Falls || _open > 0f || _fellows.Count > 0 || _hint > 0f || _boxOn || _echoed.Text != "" || _dark > 0f || _page != null;
        if (busy || _drew) QueueRedraw();
        _drew = busy;
    }

    public override void _Draw()
    {
        var page = Page();
        bool quiet = _city.Tale?.Quiet == true;
        if (_open > 0f && !quiet) DrawBars(page);
        _page?.Draw(this, page, _gun);
        if (_open > 0f && _gauge != null && !quiet)
        {
            bool settled = _open >= _gauge.Length(0);
            _gauge.Draw(this, page, 0, _open, "HG_hero_gauge_use", settled ? _hero?.Health.Fraction ?? 0f : 0f, name => !settled || name != _icon);
        }
        _signs.Clear();
        for (int i = 0; i < _fellows.Count && !quiet; ++i)
        {
            if (!_fellows[i].Lasts) continue;
            DrawMate(page, _fellows[i], MateStep * i);
            if (_city.Map is not { Up: true }) DrawSign(page, _fellows[i].Ally);
        }
        if (Falls && !quiet) DrawAid(page);
        if (_hint > 0f && !quiet) DrawHint(page);
        DrawSetTransformMatrix(Transform2D.Identity);
        if (_dark > 0f) DrawRect(new Rect2(Vector2.Zero, Size), new Color(0f, 0f, 0f, _dark));
        if (_boxOn) DrawBox(page);
        else if (_echoed.Text != "") PaintBox(this, page, _echoed.Time, _echoed.Title, _echoed.Text, _echoed.Look, false, false, false, 0f);
        DrawCrown(page);
    }

    private void DrawBars(Transform2D page)
    {
        if (Panel("HEALTHBAR_THUG") is not { } bar || GetViewport().GetCamera3D() is not { } camera) return;
        var role = _city.Role;
        bool showWeb = role == Player.HeroRole.Spider || role.Guest;
        foreach (var enemy in (_city.Life?.Bars() ?? []).Concat(_city.Tale?.Bars() ?? []))
        {
            var at = enemy.Head + Vector3.Up * 0.9f;
            if (camera.IsPositionBehind(at)) continue;
            float distance = Math.Clamp(camera.GlobalPosition.DistanceTo(enemy.Place), 1f, 11f);
            float size = (1f - (distance - 1f) / 11f) * 0.75f + 0.25f;
            string picture = enemy.Left >= 0.66f ? "green" : enemy.Left >= 0.33f ? "yellow" : enemy.Left > 0f ? "red" : "skull";
            if (showWeb && enemy.Left <= 0f && !enemy.Webbed)
            {
                int period = Math.Max(4, (int)(20f * (1f - enemy.Slept)));
                if (_ticks % period >= period / 2) continue;
                picture = "web";
            }
            bar.Stamp(this, "thug_health_" + picture, camera.UnprojectPosition(at), page.X * size, page.Y * size);
        }
    }

    private void Paragraph(Control canvas, string text, Vector2 centre, float width)
    {
        if (_body == null) return;
        const float scale = 0.8f;
        var lines = _body.Lines(text, width / scale);
        float height = lines.Count == 4 ? 20f : LineHeight, y = centre.Y - 0.5f * height * (lines.Count - 1) - 0.5f * FontHeight * scale;
        foreach (string line in lines)
        {
            _body.Write(canvas, line, new Vector2(centre.X, y), scale, TextColor, true, width);
            y += height;
        }
    }

    private void DrawHint(Transform2D page)
    {
        if (Panel("text_box_small") is not { } box) return;
        string back = "tb_small_gradient_" + _hintLook switch { 1 => "text", 2 => "reward", _ => "hints" };
        if (_hint < 0.4f)
        {
            box.Draw(this, page, 0, _hint, shown: name => name is "tb_small_back_01" or "tb_small_back_02" or "tb_detail_01" || name == back);
            return;
        }
        DrawSetTransformMatrix(page);
        if (box.Picture("tb_detail_01") is { } spider) DrawTextureRect(spider, new Rect2(-0.04f, 325.22f, 201.57f, 34.98f), false);
        if (_frame != null) DrawTextureRect(_frame, new Rect2(42f, 329f, 396f, 100f), false);
        if (box.Picture(back) is { } glow)
        {
            var size = glow.GetSize();
            DrawTextureRectRegion(glow, new Rect2(47f, 338f, 386f, 85f), new Rect2(0.5f * size.X, 0f, 0.49f * size.X, size.Y));
        }
        Paragraph(this, Binds.Told(_hintText), new Vector2(239.5f, 377f), 379f);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void DrawBox(Transform2D page) => PaintBox(this, page, _box, _boxTitle, _boxText, _boxLook, _choice, _right, Answerable, _down);

    internal void Paint(Control canvas, Transform2D page, string title, string text) => PaintBox(canvas, page, BoxTime, title, text, 0, false, false, true, _down);

    private void PaintBox(Control canvas, Transform2D page, float time, string title, string text, int look, bool choice, bool right, bool ready, float down)
    {
        if (Panel("text_box_big") is not { } box) return;
        text = Binds.Told(text);
        bool settled = time >= BoxTime;
        string back = "tb_big_gradient_" + look switch { 1 => "hints", 2 => "reward", 3 => "m_failed", 4 => "m_completed", _ => "generic_text" };
        string lit = "tb_text_link_" + (!choice ? "center" : right ? "right" : "left") + "_hilite";
        int count = Written(text);
        canvas.DrawSetTransformMatrix(Transform2D.Identity);
        box.Draw(canvas, page, 0, time, shown: name => name is "tb_big_back_01" or "tb_big_back_02" or "tb_detail_01" || name == back || ready && name == lit ||
            settled && count > Room + 1 && name is "tb_scroll_arrow_up" or "tb_scroll_arrow_down" or "tb_scroll_bar_01" or "tb_scroll_bar_02" or "tb_scroll_spider_icon",
            moved: name => name == "tb_scroll_spider_icon" ? new Vector2(0f, BarLength * down) : Vector2.Zero);
        if (!settled) return;
        canvas.DrawSetTransformMatrix(page);
        _title?.Write(canvas, title, new Vector2(320f, 128f - 0.5f * TitleHeight), 1f, TextColor, true, 350f);
        if (count <= Room) Paragraph(canvas, text, new Vector2(320f, 211f), 298f);
        else if (_body != null)
        {
            const float scale = 0.8f;
            float y = Window.Position.Y + 0.5f * (LineStep - FontHeight * scale) - Math.Max(0f, count * LineStep - Window.Size.Y) * down;
            foreach (string line in _body.Lines(text, Window.Size.X / scale))
            {
                _body.Write(canvas, line, new Vector2(320f, y), scale, TextColor, true, Window.Size.X, new Vector2(Window.Position.Y, Window.End.Y));
                y += LineStep;
            }
        }
        if (!ready)
        {
            canvas.DrawSetTransformMatrix(Transform2D.Identity);
            return;
        }
        void Button(int id, string word, float x, bool on) => _body?.Write(canvas, Words(id, word), new Vector2(x, 290f - (on ? 0.6f : 0.5f) * FontHeight), on ? 1.2f : 1f, LinkColor, true);
        if (choice)
        {
            Button(148, "YES", 240f, !right);
            Button(149, "NO", 400f, right);
        }
        else Button(150, "OK", 320f, true);
        canvas.DrawSetTransformMatrix(Transform2D.Identity);
    }
}
