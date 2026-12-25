using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend;

public partial class StoryHud : Control
{
    private static readonly string[] Bosses = ["spiderman", "venom", "beetle", "carnage", "wolverine", "rhino", "sable", "goblin", "shocker", "electro_suit", "electro_nosuit"];
    private static readonly string[] Chased = ["question", "beetle", "goblin", "electro", "sable", "venom", "rhino"];
    private static readonly string[] Guests = ["spiderman", "sable", "wolverine"];
    private static readonly Color[] Marks =
    [
        Color.Color8(82, 122, 183), Color.Color8(230, 208, 63), Color.Color8(150, 40, 38), Color.Color8(109, 49, 199), Color.Color8(109, 49, 199),
        Color.Color8(229, 137, 235), Color.Color8(201, 54, 168), Color.Color8(217, 237, 108), Color.Color8(239, 216, 65), Color.Color8(96, 87, 26),
        Color.Color8(116, 197, 196), Color.Color8(229, 121, 24), Color.Color8(229, 121, 24), Color.Color8(36, 221, 38), Color.Color8(36, 221, 38),
        Color.Color8(213, 59, 59), Color.Color8(213, 59, 59), Color.Color8(32, 210, 206), Color.Color8(32, 210, 206), Color.Color8(209, 186, 186)
    ];

    private sealed class Sheet
    {
        public HudPanel? Panel;
        public bool On;
        public float Time;
        public bool Settled => Panel != null && Time >= Panel.Length(0);
        public bool Shown => Panel != null && Time > 0f;
        public void Step(float dt) => Time = Math.Clamp(Time + (On ? dt : -dt), 0f, Panel?.Length(0) ?? 0f);
    }

    private CityWorld _city = null!;
    private Story.Story _story = null!;
    private CombatHud _hud = null!;
    private GameAssets _assets = null!;
    private MenuFont? _body, _title;
    private readonly Dictionary<string, HudPanel?> _panels = [];
    private static readonly string[] Bars = [.. Enumerable.Range(1, 6).Reverse().Select(i => $"FT_bar_slow_0{i}"), "FT_bar_center", .. Enumerable.Range(1, 6).Select(i => $"FT_bar_fast_0{i}")];
    private readonly Sheet _clock = new(), _race = new(), _chase = new(), _boss = new(), _guest = new(), _map = new();
    private readonly List<(string Name, Rect2 Area, Texture2D Art)> _streets = [];
    private Neighborhoods? _hoods;
    private Plan? _plan;
    private StoryEntity? _bossOf, _guestOf;
    private string _bossIcon = "", _guestIcon = "";
    private float _heroAt, _bossAt, _chaseAt, _go = float.MaxValue, _medalTime, _medalAge;
    private int _runner, _rival, _medal = -1;
    private bool _venomChases, _medalGoes;

    public float Clock { get; set; }
    public bool Ticking { get; set; }
    public bool Rising { get; set; }
    public bool ClockShown => _clock.On;
    public float Score { get; set; }
    public bool ScoreShown { get; set; }
    public bool MapShown { get => _map.On; set => Switch(_map, value, "FE_MINIMAP_IN", "FE_MINIMAP_OUT"); }
    public bool Announcing => _go < float.MaxValue;

    internal static StoryHud Attach(CityWorld city, Story.Story story, CombatHud hud, GameAssets assets)
    {
        var made = new StoryHud { Name = "Story", _city = city, _story = story, _hud = hud, _assets = assets };
        hud.AddSibling(made);
        hud.GetParent().MoveChild(made, hud.GetIndex());
        made.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        return made;
    }

    public override void _Ready()
    {
        (MouseFilter, ProcessMode) = (MouseFilterEnum.Ignore, ProcessModeEnum.Always);
        TextureFilter = TextureFilterEnum.Linear;
        (_body, _title) = (_hud.Body, _hud.Title);
        _clock.Panel = Panel("TIMER");
        _map.Panel = Panel("mini_map_frame");
        _hoods = Neighborhoods.Load(_assets);
        AddChild(_plan = new Plan(this));
        if (_hoods == null) return;
        foreach (var (name, area) in _hoods.All)
        {
            uint hash = GameAssets.Hash(name);
            if (name.Length != 2 || !_assets.TryGet($"game://packs/pc/{name.ToUpperInvariant()}.PCPACK", out var pack) ||
                pack.Children.FirstOrDefault(e => e.Type == 6 && e.Hash == hash) is not { } entry || _assets.Texture(entry) is not { } art) continue;
            _streets.Add((name, new Rect2(area.Position.X, area.Position.Z, area.Size.X, area.Size.Z), art));
        }
    }

    private HudPanel? Panel(string name)
    {
        if (!_panels.TryGetValue(name, out var panel)) _panels[name] = panel = HudPanel.Load(_assets, name);
        return panel;
    }

    private void Switch(Sheet sheet, bool on, string open, string close)
    {
        if (sheet.On == on) return;
        sheet.On = on;
        _hud.Play(on ? open : close);
    }

    internal void ShowClock(bool on)
    {
        Switch(_clock, on, "FE_TIMER_START", "FE_TIMER_STOP");
        if (on) _clock.Time = 0f;
    }

    internal void ShowRace(bool on)
    {
        if (on && _race.Panel == null) _race.Panel = Panel("race_meter");
        Switch(_race, on, "CHASE_METER_OPEN", "CHASE_METER_CLOSE");
        if (on) (_heroAt, _bossAt) = (0f, 0f);
    }

    internal void SetRunners(int runner, int rival) => (_runner, _rival) = (runner, rival);
    internal void SetRace(float? hero, float? rival) => (_heroAt, _bossAt) = (Math.Clamp(hero ?? _heroAt, 0f, 1f), Math.Clamp(rival ?? _bossAt, 0f, 1f));

    internal void ShowChase(bool on, int who = 0, int prey = 0)
    {
        if (on)
        {
            _chase.Panel = Panel("chase_meter_" + Chased[Math.Clamp(prey, 0, Chased.Length - 1)]) ?? Panel("chase_meter_question");
            (_chaseWho, _chasePrey) = (who, prey);
            _venomChases = who == 1;
            _chase.Time = 0f;
        }
        Switch(_chase, on, "CHASE_METER_OPEN", "CHASE_METER_CLOSE");
    }

    internal void SetChase(float at) => _chaseAt = Math.Clamp(at, 0f, 1f);

    internal void ShowBoss(int kind, StoryEntity? who)
    {
        _bossKind = kind;
        string name = Bosses[Math.Clamp(kind, 0, Bosses.Length - 1)];
        (_boss.Panel, _bossOf, _bossIcon) = (Panel("hg_boss_" + name) ?? Panel("hg_boss_venom"), who, $"HG_boss_{name.Split('_')[0]}_icon_white");
        _boss.Time = 0f;
        Switch(_boss, who != null, "FE_HEALTH_METER_OPEN", "FE_HEALTH_METER_CLOSE");
    }

    internal void HideBoss() => Switch(_boss, false, "FE_HEALTH_METER_OPEN", "FE_HEALTH_METER_CLOSE");

    internal void ShowGuest(int kind, StoryEntity? who)
    {
        _guestKind = kind;
        string name = Guests[Math.Clamp(kind, 0, Guests.Length - 1)];
        (_guest.Panel, _guestOf, _guestIcon) = (Panel("hg_tp_" + name) ?? Panel("hg_tp_spiderman"), who, $"HG_TP_{name}_icon_white");
        _guest.Time = 0f;
        Switch(_guest, who != null, "FE_HEALTH_METER_OPEN", "FE_HEALTH_METER_CLOSE");
    }

    internal void HideGuest() => Switch(_guest, false, "FE_HEALTH_METER_OPEN", "FE_HEALTH_METER_CLOSE");

    internal void Announce()
    {
        _go = 0f;
        _hud.Hold(true);
    }

    internal void Award(int medal)
    {
        (_medal, _medalTime, _medalAge, _medalGoes) = (Math.Clamp(medal, 0, 3), 0f, 0f, false);
        _hud.Play("FE_MD_IN");
        _hud.Hold(true);
    }

    public int Medal => _medal;

    public void Accept()
    {
        if (_medal < 0 || _medalGoes || _medalAge < 1f) return;
        _medalGoes = true;
        _hud.Play("FE_MD_OUT");
    }

    public override void _Input(InputEvent input)
    {
        if (ChatBox.Writes) return;
        if (_medal < 0 || _hud.Covered || !_hud.Holding) return;
        bool click = input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left };
        if (!click && !CombatHud.Agrees(Player.Binds.Keys(input))) return;
        GetViewport().SetInputAsHandled();
        Accept();
    }

    internal void Clear()
    {
        foreach (var sheet in new[] { _clock, _race, _chase, _boss, _guest, _map }) (sheet.On, sheet.Time) = (false, 0f);
        if (Announcing || _medal >= 0) _hud.LetGo();
        (_go, _medal, _alarmAge) = (float.MaxValue, -1, 0f);
        (Ticking, Rising, Clock, ScoreShown) = (false, false, 0f, false);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        bool still = GetTree().Paused;
        Visible = _story.Playing && (!_story.Quiet || _story.Credits != null);
        if (_hud.Covered || still && !_hud.Holding) return;
        float dt = (float)delta;
        Aim(dt);
        Announce(dt);
        if (!Visible) return;
        if (Ticking && !still) Clock = Math.Clamp(Clock + (Rising ? dt : -dt), 0f, 3599.9f);
        if (_boss.On && _bossOf is null or { Gone: true }) _boss.On = false;
        if (_guest.On && _guestOf is null or { Gone: true }) _guest.On = false;
        foreach (var sheet in new[] { _clock, _race, _chase, _boss, _guest, _map }) sheet.Step(dt);
        if (_story.Alarms.Count > 0) _alarmAge += dt;
        QueueRedraw();
        _indoors = _hoods?.NameAt(_story.Hero.Place) is { Length: not 2 };
        if (_plan == null) return;
        _plan.Visible = _map.Settled && !_indoors && _story.Meter is not { Age: > MeterDelay };
        if (_plan.Visible) _plan.Turn(dt);
    }

    private void Announce(float dt)
    {
        if (Announcing && (_go += dt) >= (Panel("RACE_ANNOUNCER")?.Length(0) ?? 0f))
        {
            _go = float.MaxValue;
            _hud.LetGo();
        }
        if (_medal < 0) return;
        _medalAge += dt;
        _medalTime = Math.Clamp(_medalTime + (_medalGoes ? -dt : dt), 0f, Panel("medals_interface")?.Length(0) ?? 0f);
        if (!_medalGoes || _medalTime > 0f) return;
        _medal = -1;
        _hud.LetGo();
    }

    private Transform2D Page()
    {
        float zoom = Math.Max(0.001f, Math.Min(Size.X / 640f, Size.Y / 480f));
        return new Transform2D(new Vector2(zoom, 0f), new Vector2(0f, zoom), (Size - new Vector2(640f, 480f) * zoom) * 0.5f);
    }

    public override void _Draw()
    {
        var page = Page();
        if (_story.Credits is { } roll)
        {
            if (_plan != null) _plan.Visible = false;
            DrawSetTransformMatrix(page);
            if (_body != null) roll.Draw(this, _body);
            DrawSetTransformMatrix(Transform2D.Identity);
            return;
        }
        bool straining = _story.Meter is { Age: > MeterDelay };
        if (straining) DrawMeter(page);
        if (_plan != null && straining) _plan.Visible = false;
        if (_map.Shown && !straining && !_indoors)
        {
            _map.Panel!.Draw(this, page, 0, _map.Time, shown: name => name is not ("map_frame_map_placeholder" or "compass_arrow") || !_map.Settled && name != "compass_arrow");
            if (_map.Settled) Compass(page);
        }
        if (_race.Shown) DrawRace(page);
        if (_chase.Shown) DrawChase(page);
        if (_boss.Shown) DrawGauge(page, _boss, _bossOf, _bossIcon, "HG_boss_gauge_use");
        if (_guest.Shown) DrawGauge(page, _guest, _guestOf, _guestIcon, "HG_TP_gauge_use");
        if (_clock.Shown) DrawClock(page);
        DrawAlarms(page);
        if (ScoreShown) Text(_title, page, $"{(int)Score}", new Vector2(320f, 60f), 1f, Colors.White);
        if (Announcing && Panel("RACE_ANNOUNCER") is { } announcer)
        {
            announcer.Draw(this, page, 0, _go);
            announcer.Write(0, _go, (name, at, scale, alpha) =>
                Text(_title, page, name switch { "ra_text_READY" => _hud.Words(421, "READY"), "ra_text_SET" => _hud.Words(422, "SET"), _ => _hud.Words(423, "GO!") }, at, scale.X, new Color(CombatHud.TextColor, alpha)));
        }
        if (_medal >= 0 && Panel("medals_interface") is { } medals)
        {
            string art = "medal_image_" + (_medal switch { 0 => "bronze", 1 => "silver", 2 => "gold", _ => "ultimate" });
            medals.Draw(this, page, 0, _medalTime, shown: name => !name.StartsWith("medal_image_") || name == art);
            medals.Write(0, _medalTime, (name, at, scale, alpha) =>
            {
                var tint = new Color(CombatHud.TextColor, alpha);
                if (name == "medal_text_YOUWON") Text(_title, page, _hud.Words(419, "YOU WON!"), at, scale.X, tint);
                else if (name == "medal_text_PRESS" && _medalAge >= 1f) Text(_body, page, _hud.Words(420), at, scale.X, tint);
                else if (name == "medal_text_MEDAL")
                {
                    var lines = _hud.Words(415 + _medal).Split("\\n");
                    for (int i = 0; i < lines.Length; ++i) Text(_title, page, lines[i], at + new Vector2(0f, (i - 0.5f * (lines.Length - 1)) * 41f), scale.X, tint);
                }
            });
        }
    }

    private void Text(MenuFont? font, Transform2D page, string text, Vector2 at, float scale, Color color)
    {
        if (font == null || text == "") return;
        DrawSetTransformMatrix(page);
        font.Write(this, text, new Vector2(at.X, at.Y - 12f * scale), scale, color, true);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void DrawClock(Transform2D page)
    {
        int tenths = (int)(Clock * 10f);
        _clock.Panel!.Write(0, _clock.Time, (name, at, scale, alpha) =>
        {
            string digit = name switch
            {
                "timer_01" => $"{tenths / 600}", "timer_02" => ":", "timer_03" => $"{tenths % 600 / 100}",
                "timer_04" => $"{tenths % 100 / 10}", "timer_05" => ".", _ => $"{tenths % 10}"
            };
            Text(_title, page, digit, at, 1.1f * scale.X, new Color(Colors.Black, alpha));
            Text(_title, page, digit, at, scale.X, new Color(CombatHud.LinkColor, alpha));
        });
    }

    private void DrawRace(Transform2D page)
    {
        const float track = 226f;
        string runner = _runner == 1 ? "venom" : "spidey", rival = _rival switch { 0 => "spidey", 1 => "torch", _ => "venom" };
        _race.Panel!.Draw(this, page, 0, _race.Time, shown: name => !name.EndsWith("_icon") && !name.Contains("_player_") && !name.Contains("_comp_") ||
            name == $"rm_{runner}_player_icon" || name == $"rm_{runner}_player_back" || name == $"rm_{rival}_comp_icon" || name == $"rm_{rival}_comp_back",
            moved: name => name.EndsWith("_player_icon") ? new Vector2(track * _heroAt, 0f) : name.EndsWith("_comp_icon") ? new Vector2(track * _bossAt, 0f) : Vector2.Zero);
    }

    private const float MeterDelay = 0.533f;

    private void DrawMeter(Transform2D page)
    {
        if (_story.Meter is not { } meter || Panel("fieldandtrack") is not { } panel) return;
        panel.Draw(this, page, 0, 0f, shown: name => name == "FT_frame_back");
        for (int i = 0; i < Bars.Length; ++i)
        {
            float off = MathF.Abs((i + 0.5f) / Bars.Length - meter.Centre);
            panel.Paint(this, page, Bars[i], panel.Tone(off < meter.Green ? "FT_bar_center" : off < meter.Edge ? "FT_bar_slow_02" : "FT_bar_slow_05"));
        }
        var axis = panel.Bounds("FT_axis_placeholder").GetCenter();
        var turned = page * new Transform2D(0f, axis) * new Transform2D(meter.Arrow * MathF.PI * 0.5f, Vector2.Zero) * new Transform2D(0f, -axis);
        panel.Draw(this, turned, 0, 0f, shown: name => name is "FT_arrow_black" or "FT_arrow_white");
    }

    private void DrawChase(Transform2D page) =>
        _chase.Panel!.Draw(this, page, 0, _chase.Time, shown: name => name != (_venomChases ? "dm_spider_icon" : "dm_venom_icon_chase"),
            moved: name => name is "dm_spider_icon" or "dm_venom_icon_chase" ? new Vector2(106f * _chaseAt, 0f) : Vector2.Zero);

    private void DrawGauge(Transform2D page, Sheet sheet, StoryEntity? who, string icon, string gauge)
    {
        float most = who?.Number("MAX_HIT_POINTS") ?? 0f, left = most > 0f ? who!.Number("HIT_POINTS") / most : 0f;
        sheet.Panel!.Draw(this, page, 0, sheet.Time, gauge, sheet.Settled ? Math.Clamp(left, 0f, 1f) : 0f, name => !sheet.Settled || !name.Equals(icon, StringComparison.OrdinalIgnoreCase));
    }

    private void Compass(Transform2D page)
    {
        if (Panel("mini_map_frame") is not { } frame) return;
        var forward = Ahead();
        float turn = -MathF.Atan2(forward.X, forward.Z) + MathF.PI;
        var pose = new Transform2D(turn, new Vector2(560f, 342f));
        var spot = page * pose * new Vector2(0f, -22f);
        var turned = page * pose;
        frame.Stamp(this, "compass_arrow", spot, turned.X, turned.Y);
    }

    private Vector3 Ahead()
    {
        if (GetViewport()?.GetCamera3D() is not { } camera) return Vector3.Back;
        var ahead = GameSpace.ToGodot(-camera.GlobalBasis.Z);
        if (MathF.Abs(ahead.Y) > 0.95f) ahead = GameSpace.ToGodot(camera.GlobalBasis.Y) * -MathF.Sign(ahead.Y);
        ahead.Y = 0f;
        return ahead.IsZeroApprox() ? Vector3.Back : ahead.Normalized();
    }
}
