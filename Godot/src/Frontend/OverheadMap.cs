using Godot;
using SpiderBrowser.Player;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Frontend;

public partial class OverheadMap : Control
{
    private enum Kind { All, Hero, Citizens, Enemies, Missions, Races, Storm, Boss, Hospital, Tours }
    private readonly record struct Line(string Icon, int Text, Kind Kind, Player.HeroRole? Partner = null);
    private readonly record struct Mark(Vector3 Place, string Icon, Kind Kind, float Depth, int Medal);

    private static readonly Dictionary<int, (string Icon, Kind Kind)> Pictures = new()
    {
        [1] = ("boss", Kind.Boss), [2] = ("enemy", Kind.Enemies), [3] = ("race_start", Kind.Races), [4] = ("race_waypoint", Kind.Races), [6] = ("citizen", Kind.Citizens),
        [11] = ("storm_start", Kind.Storm), [12] = ("storm_waypoint", Kind.Storm), [13] = ("mission_start", Kind.Missions), [14] = ("mission_waypoint", Kind.Missions),
        [17] = ("combat", Kind.Tours), [18] = ("combat_waypoint", Kind.Tours), [19] = ("hospital", Kind.Hospital)
    };
    private static readonly Color[] Medals = [Color.Color8(0xB7, 0x69, 0x3B), Color.Color8(0xA3, 0xAC, 0xAF), Color.Color8(0xE7, 0xB6, 0x60), Color.Color8(0x78, 0, 0)];
    private static readonly Color Lit = CombatHud.LinkColor, Idle = Color.Color8(0xC8, 0x72, 0x38), Plain = CombatHud.TextColor;
    private static readonly Rect2[] Buttons = [new(562, 50, 28, 26), new(562, 265, 28, 25), new(245, 418, 62, 25), new(315, 418, 65, 25)];

    private const float Storey = 500f, West = -1300f, East = 600f, Coast = 1600f;
    private const float Swift = 5f, Slow = 2.5f, Repeat = 0.2f, Firm = 0.25f, Dim = 0.6f, Small = 0.75f, Shrunk = 0.8f, Flash = 1f / 6f;
    private const float High = 1850f;

    private CityWorld _city = null!;
    private CombatHud _hud = null!;
    private HudPanel? _panel;
    private readonly Camera3D _eye = new() { Name = "Eye" };
    private readonly List<Mark> _marks = [];
    private readonly List<Line> _lines = [];
    private readonly bool[] _shown = new bool[Enum.GetValues<Kind>().Length];
    private Camera3D? _before;
    private bool _open, _flying, _returning, _back, _legend, _held, _captured;
    private int _level = 1, _chosen, _height;
    private float _speed = Swift, _since, _lit, _splash = float.MaxValue;
    private Vector3 _at, _look, _to, _toLook, _from, _fromLook, _right;
    private Vector2 _mouse, _pulled;

    public bool Up => _open || _flying;
    public bool Arrived => _open && !_flying;
    public int Level => _level;
    public bool Listing => _legend;
    public Vector3 Eye => _at;
    public string[] Marks() => [.. _marks.ConvertAll(m => $"{m.Icon} {m.Place} {m.Medal}")];
    public string[] Legend() => [.. _lines.ConvertAll(l => $"{(_shown[(int)l.Kind] ? "+" : "-")} {_hud.Words(l.Text)}")];

    internal static OverheadMap Attach(CityWorld city, CombatHud hud)
    {
        var layer = new CanvasLayer { Name = "Map", Layer = -1 };
        var map = new OverheadMap { Name = "Overhead", _city = city, _hud = hud };
        layer.AddChild(map);
        city.AddChild(layer);
        map.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        return map;
    }

    public override void _Ready()
    {
        (ProcessMode, MouseFilter, TextureFilter, Visible) = (ProcessModeEnum.Always, MouseFilterEnum.Ignore, TextureFilterEnum.Linear, false);
        _eye.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        AddChild(_eye);
        Array.Fill(_shown, true);
        _panel = HudPanel.Load(_hud.Assets, "zoom_map");
    }

    public override void _ExitTree()
    {
        if (Up) Land();
    }

    private bool May => _panel != null && !GetTree().Paused && _city is { Loaded: true, ActiveHero: { } hero } && !_city.Encloses(hero.GlobalPosition) &&
        !_hud.Asking && !_hud.Covered && _city.Tale?.MayLookDown != false;

    public bool Open()
    {
        if (!Up)
        {
            if (!May || GetViewport().GetCamera3D() is not { } camera) return false;
            var hero = _city.ActiveHero!;
            _before = camera;
            (_at, _right) = (camera.GlobalPosition, camera.GlobalBasis.X);
            _look = _at - camera.GlobalBasis.Z * _at.DistanceTo(hero.GlobalPosition + hero.RootOffset);
            (_from, _fromLook) = (_at, _look);
            (_eye.KeepAspect, _eye.Fov, _eye.Near, _eye.Far, _eye.CullMask, _eye.Environment) = (camera.KeepAspect, camera.Fov, camera.Near, camera.Far, camera.CullMask, camera.Environment);
            Story.Mixer.Stand(GetTree(), false);
            _captured = Input.MouseMode == Input.MouseModeEnum.Captured;
            Pads.Show();
            if (_hud.GetParent() is CanvasLayer gauges) gauges.Visible = false;
            _city.LookDown(true);
            Aim();
            _eye.MakeCurrent();
        }
        (_open, _returning, _legend, _held, _speed) = (true, false, false, false, Swift);
        (_chosen, _since, _pulled, _toLook) = (0, 0f, Vector2.Zero, _look);
        Survey();
        _hud.Play("FE_MM_SLIDE_IN");
        Rise(1);
        Visible = true;
        return true;
    }

    public void Leave()
    {
        if (!_open) return;
        (_open, _flying, _returning, Visible) = (false, true, true, false);
        (_to, _toLook) = (new Vector3(_from.X, _to.Y, _from.Z), _fromLook);
        _hud.Play("FE_MM_SLIDE_OUT");
    }

    private void Rise(int level)
    {
        level = Math.Clamp(level, 1, 4);
        if (level != _level) _hud.Play("FE_GENERIC_LRSCROLL");
        (_level, _to, _flying) = (level, new Vector3(_at.X, level * Storey, _at.Z), true);
    }

    public override void _Process(double delta)
    {
        if (_back) Land();
    }

    private void Land()
    {
        (_open, _flying, _returning, _back, Visible) = (false, false, false, false, false);
        if (!IsInsideTree()) return;
        if (IsInstanceValid(_before)) _before!.MakeCurrent();
        _before = null;
        _city.LookDown(false);
        if (IsInstanceValid(_hud) && _hud.GetParent() is CanvasLayer gauges) gauges.Visible = true;
        Story.Mixer.GoOn(GetTree());
        if (_captured && GetWindow().HasFocus()) Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private bool Slide()
    {
        var way = _to - _at;
        float far = way.Length(), share = 1f / _speed;
        _at += far * share >= 0.5f || far == 0f ? way * share : way * MathF.Min(1f, 0.5f / far);
        _look += (_toLook - _look) * share;
        return _at.DistanceTo(_to) < 0.001f && _look.DistanceTo(_toLook) < 0.01f;
    }

    private void Aim()
    {
        var back = (_at - _look).Normalized();
        var up = back.Cross(_right).Normalized();
        if (!up.IsFinite() || up.IsZeroApprox()) return;
        _eye.GlobalTransform = new Transform3D(new Basis(_right, up, _right.Cross(up)), _at);
        _eye.Near = MathF.Max(IsInstanceValid(_before) ? _before!.Near : 0.1f, (_at.Y - 0.85f * Storey) * 0.1f);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Up || _back) return;
        float dt = (float)delta;
        _city.HearFrom(dt);
        _lit += dt;
        if (_splash < float.MaxValue) _splash += dt;
        var stick = Stick();
        if (_open && _legend)
        {
            Browse(stick.Y, dt);
            stick = Vector2.Zero;
        }
        if (_flying)
        {
            bool there = Slide();
            if (_returning)
            {
                float far = _at.DistanceSquaredTo(_to);
                if (far < 100f * 100f) (_returning, _to, _speed) = (false, _from, Swift);
                else if (far < 500f * 500f) (_speed, _to.Y) = (Slow, _to.Y - 10f);
            }
            else if (there)
            {
                _back = !_open;
                _flying = _back;
            }
        }
        else Pan(stick);
        Aim();
        int height = Mathf.FloorToInt(_at.Y + 0.5f);
        if (height != _height) _splash = height is 500 or 1000 or 1500 or 2000 ? 0f : float.MaxValue;
        _height = height;
        QueueRedraw();
    }

    private static Vector2 Stick()
    {
        if (ChatBox.Writes) return Vector2.Zero;
        static float Held(Key one, Key other) => Binds.Down(one) || Binds.Down(other) ? 1f : 0f;
        static float Pad(JoyButton button) => Binds.Down(button) ? 1f : 0f;
        var stick = Pads.Left;
        stick += new Vector2(Held(Key.D, Key.Right) - Held(Key.A, Key.Left) + Pad(JoyButton.DpadRight) - Pad(JoyButton.DpadLeft),
            Held(Key.S, Key.Down) - Held(Key.W, Key.Up) + Pad(JoyButton.DpadDown) - Pad(JoyButton.DpadUp));
        return stick.Clamp(-Vector2.One, Vector2.One);
    }

    private void Pan(Vector2 stick)
    {
        var up = _eye.GlobalBasis.Y;
        var move = (_right * (5f * stick.X - _pulled.X) + up * (_pulled.Y - 5f * stick.Y)) * _level;
        _pulled = Vector2.Zero;
        var at = _at + move with { Y = 0f };
        at = new Vector3(Math.Clamp(at.X, West, East), at.Y, Math.Clamp(at.Z, -Coast, Coast));
        _look += at - _at;
        (_at, _to, _toLook) = (at, at, _look);
    }

    private void Survey()
    {
        _marks.Clear();
        if (_city.Tale is { } story)
            foreach (var tracker in story.Trackers)
                if (tracker is { Gone: false, Mapped: true, Target.Valid: true } && Pictures.TryGetValue(tracker.Icon, out var picture))
                    _marks.Add(new Mark(GameSpace.ToGodot(tracker.Target.Place), picture.Icon, picture.Kind, tracker.Icon == 13 ? 10f : 5f, 0));
        if (_city.Story?.CallPlace is { } call && call != Vector3.Zero) _marks.Add(new Mark(call, "mission_start", Kind.Missions, 10f, 0));
        foreach (var place in _city.Life?.Marked ?? []) _marks.Add(new Mark(GameSpace.ToGodot(place), "enemy", Kind.Enemies, 5f, 0));
        foreach (var (type, place, medal) in _city.Tokens?.Destinations(_city.IsVenom) ?? [])
        {
            var picture = Pictures[type switch { 6 => 17, 8 => 11, _ => 3 }];
            _marks.Add(new Mark(place, picture.Icon, picture.Kind, 5f, medal));
        }
        _marks.Sort((a, b) => a.Depth.CompareTo(b.Depth));
        List();
    }

    private void List()
    {
        bool venom = _city.IsVenom;
        Line missions = new("mission_start", 434, Kind.Missions), races = new("race_start", 435, Kind.Races), enemies = new("enemy", 430, Kind.Enemies),
            citizens = new("citizen", 429, Kind.Citizens), boss = new("boss", 431, Kind.Boss), aim = new("mission_waypoint", 434, Kind.Missions);
        var story = _city.Tale;
        bool busy = story is { MissionName: not "" } && story.Var("g_mission_status") != 2f;
        int type = busy ? (int)story!.Var("g_mission_type") : 0;
        _lines.Clear();
        _lines.Add(new Line("", 426, Kind.All));
        _lines.Add(venom ? new Line("venom", 428, Kind.Hero) : new Line("hero", 427, Kind.Hero));
        foreach (var ally in _city.Others) _lines.Add(new Line(ally.Role.Symbiote ? "venom" : "hero", 427, Kind.Hero, ally.Role));
        if (!busy)
            _lines.AddRange(venom ? [races] : [missions, races, new Line("combat", 432, Kind.Tours), new Line("storm_start", 436, Kind.Storm)]);
        else if (type == 4) _lines.AddRange(venom ? [aim, enemies, boss] : [aim, citizens, enemies, boss]);
        else
        {
            _lines.AddRange(venom ? [enemies] : [citizens, enemies]);
            if (type is 3 or 6) _lines.Add(new Line("race_waypoint", 435, Kind.Races));
            else if (venom) return;
            else if (type == 7) _lines.Add(new Line("storm_waypoint", 436, Kind.Storm));
            else if (type is 2 or 5) _lines.Add(new Line("combat_waypoint", 432, Kind.Tours));
            else if (type == 1) _lines.Add(new Line("hospital", 433, Kind.Hospital));
        }
    }

    private void Unfold()
    {
        _legend = !_legend;
        _lit = 0f;
    }

    private void Choose(int line)
    {
        _chosen = Mathf.PosMod(line, _lines.Count);
        _lit = 0f;
    }

    private void Browse(float stick, float dt)
    {
        if (MathF.Abs(stick) < Firm)
        {
            _since = 0f;
            return;
        }
        int way = MathF.Sign(stick);
        bool again = _since * way >= Repeat;
        if (again || _since == 0f) Choose(_chosen + way);
        _since = again ? 0.0001f * way : _since + way * dt;
    }

    private void Tick()
    {
        var kind = _lines[_chosen].Kind;
        if (kind == Kind.Hero) return;
        bool on = _shown[(int)kind] = !_shown[(int)kind];
        if (kind != Kind.All) return;
        foreach (var line in _lines)
            if (line.Kind != Kind.Hero) _shown[(int)line.Kind] = on;
    }

    private static bool Pressed(InputEvent input, JoyButton button, Key key, Key other = Key.None) =>
        input is InputEventKey { Pressed: true, Echo: false } stroke && (stroke.PhysicalKeycode == key || other != Key.None && stroke.PhysicalKeycode == other) ||
        input is InputEventJoypadButton { Pressed: true } push && push.ButtonIndex == button;

    public override void _Input(InputEvent input)
    {
        if (ChatBox.Writes) return;
        input = Binds.Keys(input);
        bool toggles = Pressed(input, JoyButton.Back, Key.M);
        if (!Up)
        {
            if (toggles && Open()) GetViewport().SetInputAsHandled();
            return;
        }
        GetViewport().SetInputAsHandled();
        if (toggles)
        {
            if (_open) Leave();
            else if (!_back) Open();
        }
        if (toggles || !_open) return;
        if (input is InputEventMouse mouse) Point((InputEventMouse)MakeInputLocal(mouse));
        else if (Pressed(input, JoyButton.A, Key.Space))
        {
            if (_legend) Tick();
            else Rise(_level - 1);
        }
        else if (Pressed(input, JoyButton.B, Key.F, Key.Shift))
        {
            if (!_legend) Rise(_level + 1);
        }
        else if (Pressed(input, JoyButton.X, Key.Q, Key.Ctrl)) Unfold();
        else if (Pressed(input, JoyButton.Y, Key.E, Key.Alt)) Leave();
    }

    private void Point(InputEventMouse mouse)
    {
        var at = Page().AffineInverse() * mouse.Position;
        if (mouse is InputEventMouseMotion)
        {
            if (_legend && Pads.Pointing && Under(at) is >= 0 and var line && line != _chosen) Choose(line);
            else if (_held) _pulled += at - _mouse;
        }
        else if (mouse is InputEventMouseButton { ButtonIndex: MouseButton.Left } click)
        {
            int button = Array.FindIndex(Buttons, b => b.HasPoint(at));
            _held = click.Pressed && button < 0;
            if (click.Pressed)
            {
                if (_legend && Under(at) >= 0) Tick();
            }
            else switch (button)
            {
                case 0: Rise(_level + 1); break;
                case 1: Rise(_level - 1); break;
                case 2: Unfold(); break;
                case 3: Leave(); break;
            }
        }
        _mouse = at;
    }

    private int Under(Vector2 at)
    {
        int line = Mathf.RoundToInt((at.Y - 52f) / 30f);
        return at.X is > 34f and < 284f && line >= 0 && line < _lines.Count && MathF.Abs(at.Y - 52f - 30f * line) < 10f ? line : -1;
    }

    private Transform2D Page()
    {
        float zoom = Math.Max(0.001f, Math.Min(Size.X / 640f, Size.Y / 480f));
        return new Transform2D(new Vector2(zoom, 0f), new Vector2(0f, zoom), (Size - new Vector2(640f, 480f) * zoom) * 0.5f);
    }

    public override void _Draw()
    {
        if (!_open || _panel is not { } panel) return;
        var page = Page();
        float height = _at.Y, shrink = height > Storey ? 1f - (height - Storey) * 0.0005f : 1f;
        bool dots = height > High;
        static Player.HeroRole? Special(Player.HeroRole role) => role.Guest || role.Roams ? role : null;
        var self = Special(_city.Role);
        var guest = self;
        Texture2D? Own(bool dot) => guest == null ? null : guest.Guest ? GuestFigure.Art(guest.Figure, dot ? "map_dot" : "map") : guest == Player.HeroRole.Rhino ? dot ? RhinoMark.Dot(_hud.Panel) : RhinoMark.Mark(_hud.Panel) :
            guest == Player.HeroRole.Wolverine ? dot ? WolverineMark.Dot : WolverineMark.Mark : guest == Player.HeroRole.Beetle ? dot ? BeetleMark.Dot : BeetleMark.Mark : guest == Player.HeroRole.Goblin ? dot ? GoblinMark.Dot : GoblinMark.Mark : guest == Player.HeroRole.Boomerang ? dot ? BoomerangMark.Dot : BoomerangMark.Mark : guest == Player.HeroRole.Shocker ? dot ? ShockerMark.Dot : ShockerMark.Mark : guest == Player.HeroRole.Torch ? dot ? TorchMark.Dot : TorchMark.Mark : guest == Player.HeroRole.Agent ? dot ? ShieldMark.Dot : ShieldMark.Mark : guest is { Hired: true } ? dot ? MercMark.Dot : MercMark.Mark : guest is { Ganged: true } ? dot ? GangMark.Dot(guest) : GangMark.Mark(guest) : guest == Player.HeroRole.Officer ? dot ? CopMark.Dot : CopMark.Mark : guest == Player.HeroRole.Electro ? dot ? ElectroMark.Dot : ElectroMark.Mark : guest == Player.HeroRole.Octopus ? dot ? OctopusMark.Dot : OctopusMark.Mark : dot ? SableMark.Dot : SableMark.Mark;
        void Stamp(string icon, Vector2 at, float size, Color? tint = null)
        {
            if ((icon.EndsWith("_hero") || guest?.Massive == true && icon.EndsWith("_venom")) && Own(icon.Contains("_2000_")) is { } own)
            {
                DrawSetTransformMatrix(new Transform2D(page.X * size, page.Y * size, at));
                DrawTexture(own, own.GetSize() * -0.5f, tint);
                DrawSetTransformMatrix(Transform2D.Identity);
            }
            else panel.Stamp(this, icon, at, page.X * size, page.Y * size, tint, guest == Player.HeroRole.Carnage && icon.EndsWith("_venom") ? CarnageMark.Red(panel.Picture(icon)) : null);
        }
        void Show(string icon, Vector3 place, Vector2 aside = default)
        {
            var at = _eye.UnprojectPosition(place) + aside;
            if (dots) Stamp("zm_icon_2000_" + icon, at, 1f);
            else Stamp("zm_icon_0500_" + icon, at, shrink);
        }

        foreach (var mark in _marks)
            if (mark.Medal > 0 && _shown[(int)mark.Kind]) Stamp("zm_icon_0500_medal_indicator", _eye.UnprojectPosition(mark.Place), shrink, Medals[Math.Min(mark.Medal, 4) - 1]);
        foreach (var mark in _marks)
            if (_shown[(int)mark.Kind]) Show(mark.Icon, mark.Place);

        float rise = -180f * Math.Max(0f, (height - Storey) / 1500f), down = 30f * _chosen;
        bool Drawn(string name) => !name.StartsWith("zm_icon_") && name is not ("zm_alt_compass_arrow" or "zm_alt_indicator_splash") && (_legend || !name.StartsWith("zm_legend_"));
        panel.Draw(this, page, 0, MathF.Min(_lit, Flash), shown: Drawn, moved: name => name switch
        {
            "zm_legend_text_hilite" => new Vector2(0f, down), "zm_alt_indicator" => new Vector2(0f, rise), _ => Vector2.Zero
        });
        if (_splash < float.MaxValue)
            panel.Draw(this, page, 1, MathF.Min(_splash, Flash), shown: name => name == "zm_alt_indicator_splash", moved: _ => new Vector2(0f, rise));
        var ahead = GameSpace.ToGodot(-_eye.GlobalBasis.Z);
        if (MathF.Abs(ahead.Y) > 0.5f) ahead = GameSpace.ToGodot(_eye.GlobalBasis.Y) * -MathF.Sign(ahead.Y);
        var compass = page * new Transform2D(MathF.PI - MathF.Atan2(ahead.X, ahead.Z), new Vector2(562f, 325f));
        panel.Stamp(this, "zm_alt_compass_arrow", compass * new Vector2(0f, -22f), compass.X, compass.Y);

        Write(page, $"{_height}m", new Vector2(485f, 261f + rise), 1f, Lit, 0.5f);
        Write(page, Pads.InUse ? $"{Pads.Draw(Sign.West)} {_hud.Words(11, "LEGEND")}    {Pads.Draw(Sign.North)} {_hud.Words(3, "RESUME")}" : $"{_hud.Words(11, "LEGEND")}    {_hud.Words(3, "RESUME")}    ", new Vector2(320f, 429f), Shrunk, Plain, 0.5f);
        if (_legend)
            for (int i = 0; i < _lines.Count; ++i)
            {
                var (icon, text, kind, partner) = _lines[i];
                guest = partner is { } other ? Special(other) : self;
                bool chosen = i == _chosen;
                float alpha = _shown[(int)kind] || kind == Kind.Hero ? 1f : Dim, y = 52f + 30f * i;
                if (icon != "") Stamp("zm_icon_0500_" + icon, page * new Vector2(61f, y), (chosen ? 1f : Small) * (kind == Kind.Hero && guest?.Guest == true ? 0.7f : 1f), new Color(1f, 1f, 1f, alpha));
                float size = chosen ? 1f : Shrunk;
                var words = _hud.Body?.Lines(kind == Kind.Hero && guest != null ? guest.Title : partner is { Symbiote: true } ? _hud.Words(428) : _hud.Words(text), 110f / size) ?? [];
                for (int j = 0; j < words.Count; ++j)
                    Write(page, words[j], new Vector2(84f, y + 14f * (j - 0.5f * (words.Count - 1))), size, new Color(chosen ? Lit : Idle, alpha), 0f);
            }
        foreach (var ally in _city.Others)
        {
            guest = Special(ally.Role);
            var gap = _city.ActiveHero is { } me ? _eye.UnprojectPosition(ally.Place) - _eye.UnprojectPosition(me.GlobalPosition + me.RootOffset) : Vector2.Right * float.MaxValue;
            float wide = (dots ? 14f : 40f * shrink) * page.X.Length(), near = gap.Length();
            Show(ally.Role.Symbiote ? "venom" : "hero", ally.Place, near < wide ? (near < 1f ? Vector2.Right : gap / near) * (wide - near) : Vector2.Zero);
        }
        guest = self;
        if (_city.ActiveHero is { } hero) Show(_city.IsVenom ? "venom" : "hero", hero.GlobalPosition + hero.RootOffset);
    }

    private void Write(Transform2D page, string text, Vector2 at, float scale, Color color, float side)
    {
        if (_hud.Body is not { } font || text == "") return;
        DrawSetTransformMatrix(page);
        font.Write(this, text, new Vector2(at.X - side * font.Width(text) * scale, at.Y - 12f * scale), scale, color);
        DrawSetTransformMatrix(Transform2D.Identity);
    }
}
