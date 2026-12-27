using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Scenes;

internal sealed partial class ScenePage : Control
{
    public const uint World = 1, Sky = 1 << 19;
    public static uint Layer(int group) => 1u << 10 + group;
    private const string Own = "chase_cam";
    private static readonly Color Paper = Color.Color8(0x96, 0x96, 0x96);
    private const float Ink = 2f;

    private sealed class Window
    {
        public SubViewport View = null!;
        public Camera3D Eye = null!;
        public Rect2 Fills, Within;
        public bool Kept, Used;
        public ColorRect? Ramp;
    }

    private readonly record struct Shown(PanelKeys Keys, int Frame, float Depth, int Order);

    private readonly Dictionary<(string Panel, int Part), Window> _windows = [];
    private readonly List<Shown> _panels = [];
    private readonly Dictionary<string, Texture2D?> _pictures = new(StringComparer.OrdinalIgnoreCase);
    private readonly GameAssets _assets;
    private readonly GameEntry _source;
    private readonly Texture2D? _line, _corner;
    public FigurePaint Figures { get; } = new();
    private Func<string, (Transform3D Pose, float Width)?> _eyes = _ => null;
    private PageEye _eye = PageEye.Plain;
    private Transform2D _screen = Transform2D.Identity;
    private bool _open;

    public ScenePage(GameAssets assets, GameEntry source)
    {
        (_assets, _source) = (new GameAssets(assets.Mount) { ExpandDxt1 = true }, source);
        (_line, _corner) = (Picture("us_i_gutter"), Picture("us_i_gutter_corn"));
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Linear;
        ProcessMode = ProcessModeEnum.Always;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Material = new ShaderMaterial { Shader = _paper };
    }

    public bool Covers { get; private set; }
    public Vector3? Widest { get; private set; }
    private float _widest;
    public string State => $"{_panels.Count} panels, {_windows.Count} windows";
    public Func<InputEvent, bool>? Pressed { get; set; }
    public Func<Vector3, bool>? Shut { get; init; }

    public override void _Input(InputEvent input)
    {
        if (Pressed?.Invoke(input) == true) GetViewport()?.SetInputAsHandled();
    }

    private Texture2D? Picture(string name)
    {
        if (!_pictures.TryGetValue(name, out var picture)) _pictures[name] = picture = _assets.ResolveTexture(_source, name);
        return picture;
    }

    public void Show(PageEye? eye, IEnumerable<(PanelKeys Keys, int Frame)> panels, Func<string, (Transform3D Pose, float Width)?> eyes)
    {
        (_eye, _eyes) = (eye ?? PageEye.Plain, eyes);
        _panels.Clear();
        foreach (var (keys, frame) in panels)
            if (keys.Alpha(frame) > 0f) _panels.Add(new Shown(keys, frame, _eye.Depth(keys.Pose(frame).Origin), _panels.Count));
        _panels.Sort((a, b) => a.Depth != b.Depth ? b.Depth.CompareTo(a.Depth) : b.Order.CompareTo(a.Order));
        _screen = Fit();
        int own = _panels.FindLastIndex(p => IsGame(p));
        _open = own >= 0;
        if (own >= 0) _panels.RemoveRange(0, own + 1);
        Covers = !_open && eye != null;
        foreach (var window in _windows.Values) window.Used = false;
        (Widest, _widest) = (null, 0f);
        Figures.Begin();
        foreach (var panel in _panels)
            for (int part = PanelKeys.View; part < PanelKeys.View + 2; ++part)
                if (panel.Keys.Has(part)) Look(panel, part);
        Figures.End();
        foreach (var (key, window) in _windows.Where(w => !w.Value.Used).ToArray())
        {
            window.View.QueueFree();
            _windows.Remove(key);
        }
        QueueRedraw();
    }

    private Transform2D Fit()
    {
        float zoom = MathF.Max(0.001f, MathF.Min(Size.X / 640f, Size.Y / 480f));
        return new Transform2D(new Vector2(zoom, 0f), new Vector2(0f, zoom), (Size - new Vector2(640f, 480f) * zoom) * 0.5f);
    }

    public Vector2 Spot(Vector2 screen)
    {
        var at = Fit().AffineInverse() * screen;
        return new Vector2(at.X, 480f - at.Y);
    }

    public void Close()
    {
        foreach (var window in _windows.Values) window.View.QueueFree();
        _windows.Clear();
        _panels.Clear();
        QueueFree();
    }

    private bool IsGame(Shown panel)
    {
        var (keys, frame) = (panel.Keys, panel.Frame);
        if (!keys.Has(PanelKeys.View) || (keys.Whole(frame, PanelKeys.View, 6) & 0x20D) != 0xD || keys.Alpha(frame) * keys.Number(frame, PanelKeys.View, 5) < 0.99f ||
            !Own.Equals(keys.Named(PanelKeys.View, keys.Whole(frame, PanelKeys.View, 4)), StringComparison.OrdinalIgnoreCase)) return false;
        var pose = keys.Pose(frame);
        var half = new Vector3(keys.Size(frame).X, keys.Size(frame).Y, 0f) * 0.5f;
        return _eye.Straight(pose.Basis) && _eye.See(pose * -half).DistanceTo(new Vector2(0f, 480f)) < 12f && _eye.See(pose * half).DistanceTo(new Vector2(640f, 0f)) < 12f;
    }

    private Rect2 Frame(Shown panel, int before)
    {
        var (keys, frame) = (panel.Keys, panel.Frame);
        var whole = new Rect2(-keys.Size(frame).Abs() * 0.5f, keys.Size(frame).Abs());
        return Cut(panel, before) is { } cut ? whole.Intersection(cut) : whole;
    }

    private Rect2? Cut(Shown panel, int before)
    {
        var (keys, frame) = (panel.Keys, panel.Frame);
        for (int i = 0; i < keys.Count && keys.Part(i) != before; ++i)
        {
            if (keys.Part(i) != PanelKeys.Scissor) continue;
            var share = keys.Sides(frame, PanelKeys.Scissor, 0);
            if ((keys.Whole(frame, PanelKeys.Scissor, 8) & 1) == 0)
            {
                var box = keys.Sides(frame, PanelKeys.Scissor, 4);
                return new Rect2(box.Position + share.Position * box.Size, share.Size * box.Size).Abs();
            }
            var middle = keys.Pose(frame).Origin;
            return new Rect2(share.Position - new Vector2(middle.X, middle.Y), share.Size).Abs();
        }
        return null;
    }

    private void Look(Shown panel, int part)
    {
        var (keys, frame) = (panel.Keys, panel.Frame);
        int flags = keys.Whole(frame, part, 6);
        if ((flags & 1) == 0 || keys.Number(frame, part, 5) <= 0f || keys.Named(part, keys.Whole(frame, part, 4)) is not { } name || _eyes(name) is not var (stand, width)) return;
        bool kept = (flags & 2) != 0;
        _windows.TryGetValue((keys.Name, part), out var window);
        if (kept && window is { Kept: true })
        {
            window.Used = true;
            return;
        }
        var whole = new Rect2(-keys.Size(frame).Abs() * 0.5f, keys.Size(frame).Abs());
        var shown = Frame(panel, part);
        var pose = keys.Pose(frame);
        bool straight = _eye.Straight(pose.Basis);
        float zoom = _screen.X.X;
        if (straight)
        {
            Vector2 a = _eye.See(pose * new Vector3(whole.Position.X, whole.Position.Y, 0f)), b = _eye.See(pose * new Vector3(whole.End.X, whole.End.Y, 0f));
            var scale = new Vector2((b.X - a.X) / MathF.Max(0.001f, whole.Size.X), (a.Y - b.Y) / MathF.Max(0.001f, whole.Size.Y));
            zoom *= scale.X;
            if (!kept) shown = shown.Intersection(new Rect2(whole.Position.X - a.X / scale.X, whole.Position.Y - (480f - a.Y) / scale.Y, 640f / scale.X, 480f / scale.Y));
        }
        if (shown.Size.X * zoom < 1f || shown.Size.Y * zoom < 1f) return;
        if (shown.Area * zoom * zoom is var area && area > _widest) (Widest, _widest) = (stand.Origin, area);
        var picture = keys.Sides(frame, part, 0).Abs();
        picture = (flags & 0x200) != 0 ? new Rect2(picture.Position - new Vector2(pose.Origin.X, pose.Origin.Y), picture.Size)
            : new Rect2(whole.Position + picture.Position * whole.Size, picture.Size * whole.Size);
        if (picture.Size.X < 0.01f || picture.Size.Y < 0.01f) return;

        if (window == null)
        {
            window = new Window { View = new SubViewport { Name = keys.Name, Msaa3D = GetViewport().Msaa3D, HandleInputLocally = false, GuiDisableInput = true }, Eye = new Camera3D { KeepAspect = Camera3D.KeepAspectEnum.Height } };
            window.View.AddChild(window.Eye);
            AddChild(window.View);
            _windows[(keys.Name, part)] = window;
        }
        window.Used = true;
        window.Kept = kept;
        Vector2I Step(Vector2 size) => new(Math.Clamp((Mathf.CeilToInt(size.X) + 63) / 64 * 64, 64, 4096), Math.Clamp((Mathf.CeilToInt(size.Y) + 63) / 64 * 64, 64, 4096));
        var pixels = Step(shown.Size * zoom);
        if (window.View.Size != pixels) window.View.Size = pixels;
        var taken = new Rect2(shown.Position, new Vector2(pixels.X, pixels.Y) / zoom);
        window.Fills = new Rect2((shown.Position - whole.Position) / whole.Size, shown.Size / whole.Size);
        window.Within = new Rect2(0f, (taken.End.Y - shown.End.Y) / taken.Size.Y, shown.Size.X / taken.Size.X, shown.Size.Y / taken.Size.Y);

        float shape = picture.Size.X / picture.Size.Y, side = MathF.Tan(0.5f * width);
        float tall = Own.Equals(name, StringComparison.OrdinalIgnoreCase) ? MathF.Min(0.75f, Size.Y / MathF.Max(1f, Size.X)) : 0.75f;
        var half = shape < 1f / tall ? new Vector2(tall * side * shape, tall * side) : new Vector2(side, side / shape);
        const float near = 0.1f;
        var centre = (taken.GetCenter() - picture.GetCenter()) / picture.Size * 2f * half * near;
        window.Eye.SetFrustum(taken.Size.Y / picture.Size.Y * 2f * half.Y * near, centre, near, 10000f);
        window.Eye.GlobalTransform = stand;
        bool shut = Shut?.Invoke(stand.Origin) == true;
        uint mask = ((flags & 4) != 0 && !shut ? Sky : 0) | ((flags & 8) != 0 ? World | CityOcclusion.Unseen | (shut ? 0 : CityWorld.Outside | CityOcclusion.UnseenOutside) : 0);
        for (int group = 0; group < 5; ++group) if ((flags & 0x10 << group) != 0) mask |= Layer(group);
        window.Eye.CullMask = mask | Figures.Mark(keys, frame, width);
        window.View.TransparentBg = (flags & 12) != 12;
        window.View.RenderTargetUpdateMode = kept ? SubViewport.UpdateMode.Once : SubViewport.UpdateMode.Always;
        Recolor(window, panel);
    }

    private const float Aside = 8f;
    private static readonly Shader _paper = new()
    {
        Code = """
            shader_type canvas_item;
            render_mode unshaded, blend_premul_alpha;
            varying vec4 tone;
            void vertex() { tone = COLOR; }
            void fragment() {
                bool window = UV.x > 4.0;
                vec4 seen = texture(TEXTURE, window ? UV - vec2(8.0, 0.0) : UV);
                COLOR = window ? seen * tone.a : vec4(seen.rgb * tone.rgb, 1.0) * seen.a * tone.a;
            }
            """
    };
    private static Shader? _ramp;

    private void Recolor(Window window, Shown panel)
    {
        var (keys, frame) = (panel.Keys, panel.Frame);
        const int part = PanelKeys.Effect, Map = 4;
        var ramp = keys.Has(part) && keys.Style(part) == Map && (keys.Whole(frame, part, 3) & 1) != 0 && keys.Number(frame, part, 1) != 0f && keys.Named(part, keys.Whole(frame, part, 0)) is { } name ? Picture(name) : null;
        if (window.Ramp != null) window.Ramp.Visible = ramp != null;
        if (ramp == null) return;
        _ramp ??= new Shader
        {
            Code = """
                shader_type canvas_item;
                render_mode unshaded, blend_disabled;
                uniform sampler2D seen : hint_screen_texture, repeat_disable, filter_nearest;
                uniform sampler2D ramp : repeat_disable, filter_linear;
                void fragment() {
                    float grey = dot(texture(seen, SCREEN_UV).rgb, vec3(0.3, 0.59, 0.11));
                    COLOR = vec4(texture(ramp, vec2(grey)).rgb, 1.0);
                }
                """
        };
        if (window.Ramp == null)
        {
            window.Ramp = new ColorRect { MouseFilter = MouseFilterEnum.Ignore, Material = new ShaderMaterial { Shader = _ramp } };
            window.View.AddChild(window.Ramp);
        }
        window.Ramp.Size = window.View.Size;
        ((ShaderMaterial)window.Ramp.Material).SetShaderParameter("ramp", ramp);
    }

    public override void _Draw()
    {
        if (Covers) DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        DrawSetTransformMatrix(_screen);
        if (Covers && _eye.Ground is { } ground) DrawRect(new Rect2(0f, 0f, 640f, 480f), ground);
        foreach (var panel in _panels) Paint(panel);
        DrawSetTransformMatrix(Transform2D.Identity);
        if (!Covers) return;
        float side = _screen.Origin.X, top = _screen.Origin.Y;
        if (side > 0f)
        {
            DrawRect(new Rect2(0f, 0f, side, Size.Y), Colors.Black);
            DrawRect(new Rect2(Size.X - side, 0f, side, Size.Y), Colors.Black);
        }
        if (top > 0f)
        {
            DrawRect(new Rect2(0f, 0f, Size.X, top), Colors.Black);
            DrawRect(new Rect2(0f, Size.Y - top, Size.X, top), Colors.Black);
        }
    }

    private void Paint(Shown panel)
    {
        var (keys, frame) = (panel.Keys, panel.Frame);
        var pose = keys.Pose(frame);
        var size = keys.Size(frame);
        var whole = new Rect2(-size * 0.5f, size).Abs();
        float alpha = keys.Alpha(frame);
        for (int i = 0; i < keys.Count; ++i)
        {
            int part = keys.Part(i);
            var cut = Cut(panel, part);
            void Lay(Rect2 area, Color color, Texture2D? picture = null, Rect2? from = null) => Quad(pose, area, cut, color, picture, from ?? new Rect2(0f, 0f, 1f, 1f));
            switch (part)
            {
                case PanelKeys.Gutter:
                {
                    int flags = keys.Whole(frame, part, 4);
                    var wide = keys.Sides(frame, part, 0);
                    var outside = new Rect2(whole.Position + wide.Position, whole.Size + wide.Size);
                    if ((flags & 2) != 0 && whole.Size.X > 0f && whole.Size.Y > 0f) Border(whole, outside, Lay, new Color(Paper, alpha));
                    if ((flags & 1) != 0) Outline(whole, Lay, new Color(Paper, alpha));
                    if ((flags & 4) != 0 && whole.Size.X > 0f && whole.Size.Y > 0f) Outline(outside, Lay, new Color(Paper, alpha));
                    break;
                }
                case PanelKeys.Art: case PanelKeys.Art + 1:
                {
                    float share = alpha * keys.Number(frame, part, 5);
                    if ((keys.Whole(frame, part, 6) & 1) == 0 || share <= 0f || keys.Named(part, keys.Whole(frame, part, 4)) is not { } name || Picture(name) is not { } picture) break;
                    var area = size.X < 0f || size.Y < 0f ? new Rect2(-size * 0.5f, size) : whole;
                    var lies = keys.Sides(frame, part, 0);
                    if ((keys.Whole(frame, part, 6) & 2) != 0) lies = new Rect2((lies.Position - new Vector2(pose.Origin.X, pose.Origin.Y) - area.Position) / area.Size, lies.Size / area.Size);
                    if (lies.Size.X == 0f || lies.Size.Y == 0f) break;
                    Lay(area, new Color(1f, 1f, 1f, share), picture, new Rect2(-lies.Position.X / lies.Size.X, (lies.End.Y - 1f) / lies.Size.Y, Vector2.One / lies.Size));
                    break;
                }
                case PanelKeys.View: case PanelKeys.View + 1:
                {
                    float share = alpha * keys.Number(frame, part, 5);
                    if ((keys.Whole(frame, part, 6) & 1) == 0 || share <= 0f || !_windows.TryGetValue((keys.Name, part), out var window)) break;
                    Lay(new Rect2(whole.Position + window.Fills.Position * whole.Size, window.Fills.Size * whole.Size), new Color(1f, 1f, 1f, share), window.View.GetTexture(), new Rect2(window.Within.Position + Vector2.Right * Aside, window.Within.Size));
                    break;
                }
                case PanelKeys.Fill: case PanelKeys.Fill + 1:
                    if ((keys.Whole(frame, part, 4) & 2) != 0) Lay(whole, keys.Color(frame, part, 0, alpha * keys.Number(frame, part, 3)));
                    break;
            }
        }
    }

    private static void Border(Rect2 inside, Rect2 outside, Action<Rect2, Color, Texture2D?, Rect2?> lay, Color color)
    {
        lay(new Rect2(outside.Position, outside.Size.X, inside.Position.Y - outside.Position.Y), color, null, null);
        lay(new Rect2(outside.Position.X, inside.End.Y, outside.Size.X, outside.End.Y - inside.End.Y), color, null, null);
        lay(new Rect2(outside.Position.X, inside.Position.Y, inside.Position.X - outside.Position.X, inside.Size.Y), color, null, null);
        lay(new Rect2(inside.End.X, inside.Position.Y, outside.End.X - inside.End.X, inside.Size.Y), color, null, null);
    }

    private void Outline(Rect2 of, Action<Rect2, Color, Texture2D?, Rect2?> lay, Color color)
    {
        if (_line == null || _corner == null) return;
        var strip = new Rect2(0f, 0.75f, 1f, 0.25f);
        lay(new Rect2(of.Position.X, of.End.Y, of.Size.X, Ink), color, _line, strip);
        lay(new Rect2(of.Position.X, of.Position.Y - Ink, of.Size.X, Ink), color, _line, new Rect2(0f, 1f, 1f, -0.25f));
        Upright(of.Position.X - Ink, true);
        Upright(of.End.X, false);
        lay(new Rect2(of.Position.X - Ink, of.End.Y, Ink, Ink), color, _corner, new Rect2(0.75f, 0.75f, 0.25f, 0.25f));
        lay(new Rect2(of.End.X, of.End.Y, Ink, Ink), color, _corner, new Rect2(1f, 0.75f, -0.25f, 0.25f));
        lay(new Rect2(of.Position.X - Ink, of.Position.Y - Ink, Ink, Ink), color, _corner, new Rect2(0.75f, 1f, 0.25f, -0.25f));
        lay(new Rect2(of.End.X, of.Position.Y - Ink, Ink, Ink), color, _corner, new Rect2(1f, 1f, -0.25f, -0.25f));

        void Upright(float x, bool left)
        {
            for (int i = 0; i < 4; ++i)
            {
                float row = (left ? i : 3 - i) * 0.0625f + 0.75f;
                lay(new Rect2(x + i * 0.25f * Ink, of.Position.Y, 0.25f * Ink, of.Size.Y), color, _line, new Rect2(0f, row + 0.03f, 1f, 0.0025f));
            }
        }
    }

    private readonly Vector2[] _corners = new Vector2[4], _marks = new Vector2[4];
    private readonly Color[] _tones = new Color[4];

    private void Quad(Transform3D pose, Rect2 area, Rect2? cut, Color color, Texture2D? picture, Rect2 from)
    {
        if (cut is { } within)
        {
            var left = area.Abs().Intersection(within);
            if (left.Size.X <= 0f || left.Size.Y <= 0f) return;
            var share = from.Size / area.Size;
            from = new Rect2(from.Position.X + (left.Position.X - area.Position.X) * share.X, from.Position.Y + (area.End.Y - left.End.Y) * share.Y, left.Size * share);
            area = left;
        }
        int pieces = _eye.Straight(pose.Basis) || picture == null ? 1 : 8;
        Array.Fill(_tones, color);
        for (int x = 0; x < pieces; ++x)
            for (int y = 0; y < pieces; ++y)
            {
                for (int corner = 0; corner < 4; ++corner)
                {
                    var at = new Vector2((x + (corner is 1 or 2 ? 1 : 0)) / (float)pieces, (y + (corner >= 2 ? 1 : 0)) / (float)pieces);
                    var spot = area.Position + at * area.Size;
                    _corners[corner] = _eye.See(pose * new Vector3(spot.X, spot.Y, 0f));
                    _marks[corner] = new Vector2(from.Position.X + at.X * from.Size.X, from.End.Y - at.Y * from.Size.Y);
                }
                DrawPrimitive(_corners, _tones, _marks, picture);
            }
    }
}
