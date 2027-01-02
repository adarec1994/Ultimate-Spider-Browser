using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend;

public partial class StoryHud
{
    private const float ArrowAhead = 2f, ArrowAbove = 0.7f, ArrowSpin = 3f, Upright = 0.75f;
    private Node3D? _arrow;
    private bool _noArrow, _indoors;
    private float _spin, _alarmAge;

    public bool Pointing => _arrow is { Visible: true };
    public Vector3 Aimed { get; private set; }

    private void Aim(float dt)
    {
        var aim = Visible && _story.Credits == null ? _story.Trackers.FirstOrDefault(t => t is { Gone: false, Pointed: true, Target.Valid: true }) : null;
        var called = aim == null && Visible && _story.Credits == null ? _story.Calling : null;
        if (aim == null && called == null || GetViewport()?.GetCamera3D() is not { } camera || Arrow() is not { } arrow)
        {
            if (_arrow != null) _arrow.Visible = false;
            return;
        }
        _spin = (_spin + ArrowSpin * dt) % MathF.Tau;
        var eye = camera.IsPhysicsInterpolatedAndEnabled() ? camera.GetGlobalTransformInterpolated() : camera.GlobalTransform;
        float wide = Math.Max(1f, Size.X * Upright / Math.Max(1f, Size.Y));
        var at = GameSpace.ToGodot(eye * new Vector3(0f, ArrowAbove, -ArrowAhead * wide));
        var goal = aim?.Target.Place ?? called!.Value;
        var way = goal - at;
        way = way.LengthSquared() > 1e-6f ? way.Normalized() : Vector3.Back;
        var side = MathF.Abs(way.Y) < 0.999f ? Vector3.Up.Cross(way).Normalized() : Vector3.Right;
        var pose = new Basis(side, way.Cross(side), way) * new Basis(Vector3.Back, -_spin);
        arrow.GlobalTransform = GameSpace.ToGodot(new Transform3D(pose, at));
        arrow.Visible = true;
        Aimed = GameSpace.ToGodot(goal);
    }

    private Node3D? Arrow()
    {
        if (_arrow != null || _noArrow) return _arrow;
        _noArrow = true;
        if (_assets.Find(21, GameAssets.Hash("US_ARROW")) is not { } entry) return null;
        try { _arrow = _assets.Build(entry, out _, out _, animate: false); }
        catch (Exception e)
        {
            GD.PushWarning($"[HUD] The arrow: {e.Message}");
            return null;
        }
        (_arrow.Name, _arrow.ProcessMode, _arrow.PhysicsInterpolationMode) = ("Arrow", ProcessModeEnum.Always, PhysicsInterpolationModeEnum.Off);
        foreach (var part in _arrow.FindChildren("*", "GeometryInstance3D", true, false).OfType<GeometryInstance3D>().Append(_arrow as GeometryInstance3D))
            if (part != null) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _city.AddChild(_arrow);
        return _arrow;
    }

    private const float Close = 1f, Distant = 11f, Least = 0.5f, Beside = 65f, Above = 55f, Apart = 30f;
    private const float Crown = 1.33f;
    private readonly List<Vector2> _taken = [];

    internal void Appear() => _alarmAge = 0f;

    public Vector2[] Clocks() => [.. _taken];
    public float[] Times() => [.. _story.Alarms.Select(a => a.Left)];

    private void DrawAlarms(Transform2D page)
    {
        _taken.Clear();
        if (_story.Alarms.Count == 0 || Panel("tam_poi") is not { } panel || GetViewport()?.GetCamera3D() is not { } camera) return;
        if (_alarmAge < panel.Length(0))
        {
            panel.Draw(this, page, 0, _alarmAge);
            return;
        }
        foreach (var alarm in _story.Alarms)
        {
            if (alarm.Of is { Valid: true } someone) alarm.Place = someone.Place;
            var place = GameSpace.ToGodot(alarm.Place);
            float far = Math.Clamp(camera.GlobalPosition.DistanceTo(place), Close, Distant), scale = (1f - (far - Close) / Distant) * (1f - Least) + Least;
            if (alarm.Of is StoryPerson { Valid: true }) place += Vector3.Up * Crown;
            var (spot, way) = Edge(camera, page, place);
            spot.X = Free(spot, page);
            _taken.Add(spot);
            var frame = page * new Transform2D(0f, spot);
            panel.Stamp(this, "TAM_meter_icon", frame.Origin, frame.X * scale, frame.Y * scale);
            if (way is { } turn)
            {
                var turned = page * new Transform2D(turn, spot);
                panel.Stamp(this, "TAM_meter_arrow", turned * new Vector2(-52f * scale, 0f), turned.X * scale, turned.Y * scale);
            }
            DrawTime(panel, frame.ScaledLocal(Vector2.One * scale), alarm.Left);
        }
    }

    private (Vector2 At, float? Way) Edge(Camera3D camera, Transform2D page, Vector3 place)
    {
        var inverse = page.AffineInverse();
        Vector2 low = inverse * Vector2.Zero + new Vector2(Beside, Above), high = inverse * Size - new Vector2(Beside, Above), middle = (low + high) * 0.5f;
        var at = inverse * camera.UnprojectPosition(place);
        float? way = null;
        if (camera.IsPositionBehind(place) || at.X < low.X || at.X > high.X)
        {
            var seen = camera.GlobalTransform.AffineInverse() * place;
            bool right = seen.X >= 0f;
            way = right ? MathF.PI : 0f;
            float tall = MathF.Tan(Mathf.DegToRad(camera.Fov) * 0.5f) * (camera.KeepAspect == Camera3D.KeepAspectEnum.Width ? Size.Y / Size.X : 1f);
            float unit = (inverse.BasisXform(Size).Y * 0.5f) / tall, aside = (high.X - middle.X) / unit;
            float flat = new Vector2(seen.X, seen.Z).Length() / MathF.Sqrt(1f + aside * aside);
            at = new Vector2(right ? high.X : low.X, middle.Y - (flat > 0.001f ? seen.Y / flat * unit : 0f));
        }
        if (at.Y < low.Y) (at.Y, way) = (low.Y, MathF.PI * 0.5f);
        else if (at.Y > high.Y) (at.Y, way) = (high.Y, MathF.PI * 1.5f);
        return (at, way);
    }

    private float Free(Vector2 spot, Transform2D page)
    {
        var inverse = page.AffineInverse();
        float low = (inverse * Vector2.Zero).X + Beside, high = (inverse * Size).X - Beside;
        bool Covered(float x) => _taken.Exists(t => t.DistanceSquaredTo(new Vector2(x, spot.Y)) < Apart * Apart);
        float Look(float step)
        {
            float x = spot.X;
            for (int i = 0; i < 64 && Covered(x); ++i)
            {
                x += step;
                if (x >= low && x <= high) continue;
                step = -step;
                x = spot.X + step;
            }
            return x;
        }
        if (!Covered(spot.X)) return spot.X;
        float left = Look(-Apart), right = Look(Apart);
        return MathF.Abs(right - spot.X) < MathF.Abs(left - spot.X) ? right : left;
    }

    private static readonly (string Name, Vector2[] At, Vector2[] From)[] Quarters =
    [
        ("TAM_meter_gauge_01", [new(64.5f, -0.5f), new(-0.5f, -0.5f), new(64.5f, 64.5f), new(-0.5f, 64.5f)], [new(1, 0), new(0, 0), new(1, 1), new(0, 1)]),
        ("TAM_meter_gauge_02", [new(0.5f, 64.5f), new(0.5f, -0.5f), new(-64.5f, 64.5f), new(-64.5f, -0.5f)], [new(1, 1), new(1, 0), new(0, 1), new(0, 0)]),
        ("TAM_meter_gauge_03", [new(0.5f, -64.5f), new(-64.5f, -64.5f), new(0.5f, 0.5f), new(-64.5f, 0.5f)], [new(1, 0), new(0, 0), new(1, 1), new(0, 1)]),
        ("TAM_meter_gauge_04", [new(64.5f, 0.5f), new(64.5f, -64.5f), new(-0.5f, 0.5f), new(-0.5f, -64.5f)], [new(1, 1), new(1, 0), new(0, 1), new(0, 0)])
    ];
    private static readonly Color[] White = [Colors.White, Colors.White, Colors.White];

    private void DrawTime(HudPanel panel, Transform2D frame, float left)
    {
        for (int k = 0; k < Quarters.Length; ++k)
        {
            var (name, at, from) = Quarters[k];
            float part = left - (0.75f - 0.25f * k);
            if (part <= 0f || panel.Picture(name) is not { } art) continue;
            var (points, uv) = ((Vector2[])at.Clone(), (Vector2[])from.Clone());
            if (part < 0.25f)
            {
                var (first, next, last) = k < 2 ? (0, 2, 3) : (3, 1, 0);
                bool half = part <= 0.125f;
                float gone = 1f - MathF.Tan((half ? part : part - 0.125f) * MathF.Tau);
                if (half) (points[first], uv[first]) = (points[next], uv[next]) = (at[next].Lerp(at[last], gone), from[next].Lerp(from[last], gone));
                else (points[first], uv[first]) = (at[first].Lerp(at[next], gone), from[first].Lerp(from[next], gone));
            }
            for (int i = 0; i < 4; ++i) points[i] = frame * points[i];
            foreach (var (a, b, c) in new[] { (0, 1, 2), (1, 3, 2) })
                DrawPrimitive(new[] { points[a], points[b], points[c] }, White, new[] { uv[a], uv[b], uv[c] }, art);
        }
    }

    private sealed partial class Plan : Control
    {
        private const float Away = 200f, Tall = 0.46631f, Wide = Tall * 4f / 3f;
        private const float Beneath = 1f;
        private const float Pin = 0.609f, Behind = 190f;
        private const int Most = 10;
        private const float Near = 200f;

        private const string Ground = """
            shader_type canvas_item;
            uniform sampler2D art : repeat_disable, filter_linear_mipmap;
            uniform vec4 area;
            uniform vec2 ahead;
            uniform vec2 tilt;
            uniform vec3 view;
            void fragment() {
                vec2 at = vec2(UV.x * 2.0 - 1.0, 1.0 - UV.y * 2.0) * view.xy;
                float along = at.y * view.z / (tilt.x - at.y * tilt.y);
                float aside = at.x * (view.z + along * tilt.y);
                vec2 part = (ahead * along + vec2(ahead.y, -ahead.x) * aside - area.xy) / (area.zw - area.xy);
                if (part.x < 0.0 || part.y < 0.0 || part.x > 1.0 || part.y > 1.0) discard;
                COLOR = vec4(textureLod(art, vec2(1.0 - part.x, part.y), 0.0).rgb, 1.0);
            }
            """;
        private static Shader? _shader;
        private static readonly StringName MapArt = "art", MapArea = "area", MapAhead = "ahead", MapTilt = "tilt";
        private static readonly Vector3 View = new(Wide * (1f + Beneath / 55f), Tall * (1f + Beneath / 45f), Away);

        private readonly StoryHud _hud;
        private readonly Control _window = new() { Name = "Window", ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        private readonly List<(Vector3 Place, int Icon, int Ring, float Distance, int Order)> _marked = [];
        private readonly List<(ColorRect Sheet, ShaderMaterial Look, int Street)> _sheets = [];
        private Vector3 _ahead = Vector3.Back;
        private Vector2 _center = Vector2.Inf;
        private float _lean;
        private float _tick;
        private const float MapHead = 0.36f;

        public Plan(StoryHud hud)
        {
            (_hud, Name, MouseFilter) = (hud, "Plan", MouseFilterEnum.Ignore);
            var ground = new ColorRect { Name = "Ground", Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
            _window.ShowBehindParent = true;
            _window.AddChild(ground);
            ground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            hud.AddChild(_window);
            VisibilityChanged += () => _window.Visible = Visible;
        }

        public void Turn(float dt)
        {
            var page = _hud.Page();
            var window = new Rect2(457f, 335f, 110f, 90f);
            (Position, Size) = (page * window.Position, page.BasisXform(window.Size));
            window = window.Grow(Beneath);
            (_window.Position, _window.Size) = (page * window.Position, page.BasisXform(window.Size));
            for (_tick += dt; _tick >= 1f / 30f; _tick -= 1f / 30f)
                foreach (var tracker in _hud._story.Trackers)
                    if (tracker.Ring > 0) --tracker.Ring;
            var ahead = _hud.Ahead();
            float lean = _hud.Lean();
            var here = _hud._story.Hero.Place;
            var center = new Vector2(here.X, here.Z);
            QueueRedraw();
            if (_center == center && _ahead == ahead && _lean == lean) return;
            (_center, _ahead, _lean) = (center, ahead, lean);
            var (sin, cos) = MathF.SinCos(lean);
            var facing = new Vector2(ahead.X, ahead.Z);
            var bounds = Footprint(center, facing, sin, cos);
            int used = 0;
            for (int i = 0; i < _hud._streets.Count; ++i)
            {
                var (_, area, art) = _hud._streets[i];
                if (!area.Intersects(bounds)) continue;
                if (used == _sheets.Count) _sheets.Add(Sheet());
                var (sheet, look, street) = _sheets[used];
                if (street != i)
                {
                    look.SetShaderParameter(MapArt, art);
                    _sheets[used] = (sheet, look, i);
                }
                look.SetShaderParameter(MapArea, new Vector4(area.Position.X - here.X, area.Position.Y - here.Z, area.End.X - here.X, area.End.Y - here.Z));
                look.SetShaderParameter(MapAhead, facing);
                look.SetShaderParameter(MapTilt, new Vector2(sin, cos));
                sheet.Visible = true;
                ++used;
            }
            for (int i = used; i < _sheets.Count; ++i) _sheets[i].Sheet.Visible = false;
        }

        private static Rect2 Footprint(Vector2 center, Vector2 ahead, float sin, float cos)
        {
            var right = new Vector2(ahead.Y, -ahead.X) * View.X;
            var bounds = new Rect2(center, Vector2.Zero);
            for (int edge = -1; edge <= 1; edge += 2)
            {
                float y = edge * View.Y;
                float along = y * View.Z / (sin - y * cos);
                var middle = center + ahead * along;
                var side = right * (View.Z + along * cos);
                bounds = bounds.Expand(middle - side).Expand(middle + side);
            }
            return bounds.Grow(1f);
        }

        private (ColorRect, ShaderMaterial, int) Sheet()
        {
            var look = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Ground } };
            look.SetShaderParameter("view", View);
            var sheet = new ColorRect { Material = look, MouseFilter = MouseFilterEnum.Ignore };
            _window.AddChild(sheet);
            sheet.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            return (sheet, look, -1);
        }

        private (Vector2 Foot, float Pin) Spot(Vector3 place, Vector3 here, float low, float sin, float cos)
        {
            var half = new Vector2(55f, 45f);
            var off = new Vector3(place.X - here.X, low, place.Z - here.Z);
            Vector3 Seen(Vector3 off)
            {
                float along = off.X * _ahead.X + off.Z * _ahead.Z, aside = off.X * _ahead.Z - off.Z * _ahead.X;
                return new Vector3(aside, off.Y * cos + along * sin, along * cos - off.Y * sin + Away);
            }
            var seen = Seen(off);
            if (seen.Z <= 0f) seen = Seen(off.Normalized() * Behind);
            var at = new Vector2(seen.X / (seen.Z * Wide) * half.X, -seen.Y / (seen.Z * Tall) * half.Y);
            if (MathF.Abs(at.X) > half.X) at *= half.X / MathF.Abs(at.X);
            if (MathF.Abs(at.Y) > half.Y) at *= half.Y / MathF.Abs(at.Y);
            float pin = (place.Y - low) * cos * Pin;
            return (at, pin is > -0.1f and < 0.1f ? 1f : pin);
        }

        public override void _Draw()
        {
            if (!_hud._story.Hero.Valid || _hud.Panel("MINI_MAP_ITEMS") is not { } items) return;
            var here = _hud._story.Hero.Place;
            float low = _hud._hoods?.Low(here) ?? 0f;
            var (sin, cos) = MathF.SinCos(_hud.Lean());
            float zoom = Size.Y / 90f;
            var middle = Size * 0.5f;
            Texture2D? face = null;
            void Mark(string picture, Vector3 place, Color tint, int ring)
            {
                var (foot, pin) = Spot(place, here, low, sin, cos);
                foot = middle + foot * zoom;
                var head = foot - new Vector2(0f, pin * zoom);
                var (from, tall) = (Math.Min(head.Y, foot.Y), MathF.Abs(foot.Y - head.Y));
                DrawRect(new Rect2(foot.X - 1.5f * zoom, from, zoom, tall), Colors.Black);
                DrawRect(new Rect2(foot.X + 0.5f * zoom, from, zoom, tall), Colors.Black);
                items.Stamp(this, picture, head, Vector2.Right * zoom, Vector2.Down * zoom, tint, face);
                DrawRect(new Rect2(foot.X - 0.5f * zoom, from, zoom, tall), tint);
                if (ring <= 0) return;
                float grow = ((ring % 4) switch { 0 => 0.5f, 1 => 0.83f, 2 => 1.16f, _ => 1.5f }) * zoom;
                items.Stamp(this, "minimap_ring", head, Vector2.Right * grow, Vector2.Down * grow, new Color(tint, 1f - ring % 4 / 3f));
            }
            bool sable = _hud._city.Role == Player.HeroRole.Sable, rhino = _hud._city.Role == Player.HeroRole.Rhino, goblin = _hud._city.Role == Player.HeroRole.Goblin;
            if (rhino) face = RhinoMark.Pin(_hud.Panel, items.Picture("map_icon_spidey"));
            Mark(sable ? "map_icon_others" : "map_icon_spidey", here, sable ? SableMark.Light : rhino ? RhinoMark.Light : goblin ? GoblinMark.Light : _hud._city.Role == Player.HeroRole.Electro ? ElectroMark.Light : _hud._city.Role == Player.HeroRole.Octopus ? OctopusMark.Light : _hud._city.Role == Player.HeroRole.Boomerang ? BoomerangMark.Light : _hud._city.Role == Player.HeroRole.Shocker ? ShockerMark.Light : _hud._city.Role == Player.HeroRole.Agent ? ShieldMark.Light : _hud._city.Role is { Hired: true } ? MercMark.Light : _hud._city.Role is { Ganged: true } gang ? GangMark.Light(gang) : _hud._city.Role == Player.HeroRole.Officer ? CopMark.Light : _hud._city.Role == Player.HeroRole.Torch ? TorchMark.Light : _hud._city.Role == Player.HeroRole.Carnage ? CarnageMark.Light : _hud._city.Role == Player.HeroRole.Wolverine ? WolverineMark.Light : _hud._city.Role == Player.HeroRole.Beetle ? BeetleMark.Light : Marks[0], 0);
            face = null;
            _marked.Clear();
            void Add(Vector3 place, int icon, int ring) =>
                _marked.Add((place, icon, ring, place.DistanceSquaredTo(here), _marked.Count));
            var trackers = _hud._story.Trackers;
            for (int i = 0; i < trackers.Count; ++i)
                if (trackers[i] is { Gone: false, Mapped: true, Target.Valid: true } tracker)
                    Add(tracker.Target.Place, tracker.Icon, tracker.Ring);
            var alarms = _hud._story.Alarms;
            for (int i = 0; i < alarms.Count; ++i) Add(alarms[i].Place, StoryTracker.Danger, 0);
            if (_hud._story.Calling is { } call) Add(call, StoryTracker.Danger, _hud._story.Rings);
            if (_hud._city.Life is { } life)
                foreach (var place in life.Marked) Add(place, StoryTracker.Enemy, 0);
            _marked.Sort(static (a, b) =>
            {
                int distance = a.Distance.CompareTo(b.Distance);
                return distance != 0 ? distance : a.Order.CompareTo(b.Order);
            });
            for (int i = _marked.Count - 1; i >= 0; --i)
            {
                var point = _marked[i];
                if (i < Most || point.Place.DistanceTo(here) <= Near)
                    Mark("map_icon_others", point.Place, Marks[Math.Clamp(point.Icon, 0, Marks.Length - 1)], point.Ring);
            }
            foreach (var mate in _hud._city.Others)
            {
                var (spot, up) = Spot(GameSpace.ToGodot(mate.Place), here, low, sin, cos);
                spot = middle + spot * zoom;
                var top = spot - new Vector2(0f, up * zoom);
                DrawLine(spot, top, Colors.Black, 3f * zoom);
                DrawLine(spot, top, CombatHud.Tint(mate.Role), zoom);
                _hud._hud.Head(this, new Transform2D(0f, top), mate.Role, Vector2.Zero, MapHead * zoom);
            }
        }
    }

    private float Lean()
    {
        float up = GetViewport()?.GetCamera3D()?.GlobalBasis.Y.Y ?? 1f;
        return Math.Clamp(MathF.PI * 0.5f - MathF.Asin(Math.Clamp(up, -1f, 1f)), MathF.PI * 0.25f, MathF.PI * 0.5f);
    }
}
