using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

internal sealed partial class TubeMesh : MeshInstance3D
{
    private sealed class Sway
    {
        public Vector3 Rest, Way;
        public float Reach, Time, Clock;
        public bool Random;
    }

    private readonly Dictionary<int, Sway> _sways = [];
    private readonly ImmediateMesh _shape = new();
    private readonly StandardMaterial3D _look = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha
    };
    public List<Vector3> Points { get; } = [];
    public float Radius = 0.05f, Tiles = 1f, Longest;
    public int Sides = 4, Steps = 4, Curve = 1;
    public bool Whole;
    public Color Tint = Colors.White;
    private (StoryEntity From, StoryEntity To, float Length)? _tether;
    private bool _changed = true;

    public TubeMesh() => (Mesh, MaterialOverride, CastShadow) = (_shape, _look, ShadowCastingSetting.Off);

    public void Changed() => _changed = true;
    public void Texture(Texture2D? texture) => (_look.AlbedoTexture, _film) = (texture, []);
    public void Additive(bool on) => _look.BlendMode = on ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix;

    public void Set(int index, Vector3 point)
    {
        if (index < 0 || index >= Points.Count) return;
        Points[index] = point;
        if (_sways.TryGetValue(index, out var sway)) sway.Rest = point;
        _changed = true;
    }

    public void Swing(int index, Vector3 way, float time, bool random)
    {
        if (index < 0 || index >= Points.Count) return;
        _sways.Remove(index);
        if (time <= 0f) return;
        _sways[index] = new Sway { Rest = Points[index], Way = way.Normalized(), Reach = way.Length(), Time = time, Random = random };
    }

    public void Slacken(Vector3 from, Vector3 to, float length)
    {
        int count = Points.Count;
        if (count < 2) return;
        GlobalTransform = new Transform3D(Basis.Identity, GameSpace.ToGodot(from));
        Points[0] = Vector3.Zero;
        Points[^1] = to - from;
        float slack = length - from.DistanceTo(to), step = slack > 0.1f ? 0.5f * slack / ((count - 3) * 0.5f + 1f) : 0f;
        for (int i = 1; i < count - 1; ++i) Points[i] = Points[^1] * (i / (count - 1f)) + Vector3.Down * (step * Math.Min(i, count - 1 - i));
        _changed = true;
    }

    public void Tether(StoryEntity? from, StoryEntity? to, float length) => _tether = from == null || to == null ? null : (from, to, MathF.Max(length, 0.1f));

    public override void _PhysicsProcess(double delta)
    {
        if (_tether is { } tether)
        {
            if (tether.From.Valid && tether.To.Valid) Slacken(tether.From.Place, tether.To.Place, tether.Length);
            else _tether = null;
        }
        foreach (var (index, sway) in _sways)
        {
            sway.Clock += (float)delta;
            if (sway.Clock >= 2f * sway.Time)
            {
                sway.Clock %= 2f * sway.Time;
                if (sway.Random)
                {
                    var way = new Vector3(GD.Randf() - 0.5f, GD.Randf() - 0.5f, GD.Randf() - 0.5f);
                    if (!way.IsZeroApprox()) sway.Way = way.Normalized();
                }
            }
            float share = sway.Clock / sway.Time;
            Points[index] = sway.Rest + sway.Way * (sway.Reach * (share > 1f ? 2f - share : share));
            _changed = true;
        }
    }

    private IEnumerable<Vector3> Line()
    {
        var points = Points;
        if (Curve == 1 || Steps <= 1 || points.Count + (Whole ? 2 : 0) < 4) return points;
        if (Curve != 4 && Whole) points = [2f * points[0] - points[1], .. points, 2f * points[^1] - points[^2]];
        var line = new List<Vector3>();
        for (int i = 0; i + 3 < points.Count; i += Curve == 4 ? 3 : 1)
        {
            var (a, b, c, d) = (points[i], points[i + 1], points[i + 2], points[i + 3]);
            for (int k = line.Count == 0 ? 0 : 1; k < Steps; ++k)
            {
                float t = k / (Steps - 1f), t2 = t * t, t3 = t2 * t;
                line.Add(Curve switch
                {
                    2 => 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t2 + (3f * b - a - 3f * c + d) * t3),
                    3 => ((1f - 3f * t + 3f * t2 - t3) * a + (4f - 6f * t2 + 3f * t3) * b + (1f + 3f * t + 3f * t2 - 3f * t3) * c + t3 * d) / 6f,
                    _ => a.BezierInterpolate(b, c, d, t)
                });
            }
        }
        return line;
    }

    private void Draw(Vector3 eye)
    {
        _shape.ClearSurfaces();
        var line = Line().Select(GameSpace.ToGodot).ToArray();
        if (line.Length < 2 || Radius <= 0f) return;
        int count = Sides > 2 ? Math.Min(Sides, 16) + 1 : 2;
        Span<Vector2> ring = stackalloc Vector2[17];
        for (int k = 0; k < count; ++k)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * k / Math.Max(1, count - 1));
            ring[k] = Sides > 2 ? new Vector2(cos, sin) * Radius : new Vector2((k - 0.5f) * Radius, 0f);
        }
        bool begun = false, fresh = true;
        Vector3 side = default, up = default;
        float along = 0f, gone = 0f;
        for (int i = 1; i < line.Length; ++i)
        {
            var step = line[i] - line[i - 1];
            float length = step.Length();
            if (length < 1e-5f)
            {
                fresh = i == 1;
                (side, up) = (Vector3.Zero, Vector3.Zero);
                continue;
            }
            var way = step / length;
            Vector3 across = way.Cross(line[i] - eye).Normalized(), above = across.Cross(way);
            if (fresh) (side, up) = (across, above);
            fresh = false;
            float next = along - length * Tiles, room = Longest > 0f && gone + length > Longest ? (Longest - gone) / length : 1f;
            var end = line[i - 1] + step * room;
            if (side != Vector3.Zero)
                for (int k = 0; k + 1 < count; ++k)
                {
                    if (!begun) _shape.SurfaceBegin(Mesh.PrimitiveType.Triangles);
                    begun = true;
                    float u = k / (count - 1f), v = (k + 1) / (count - 1f);
                    Vector3 a = line[i - 1] + side * ring[k].X + up * ring[k].Y, b = line[i - 1] + side * ring[k + 1].X + up * ring[k + 1].Y,
                        c = end + across * ring[k].X + above * ring[k].Y, d = end + across * ring[k + 1].X + above * ring[k + 1].Y;
                    Corner(a, u, along);
                    Corner(b, v, along);
                    Corner(c, u, next);
                    Corner(b, v, along);
                    Corner(d, v, next);
                    Corner(c, u, next);
                }
            (side, up, along) = (across, above, next);
            if ((gone += length) > Longest && Longest > 0f) break;
        }
        if (begun) _shape.SurfaceEnd();

        void Corner(Vector3 at, float u, float v)
        {
            _shape.SurfaceSetColor(Tint);
            _shape.SurfaceSetUV(new Vector2(u, v));
            _shape.SurfaceAddVertex(at);
        }
    }

    private Texture2D?[] _film = [];
    private int _frame;
    private bool _still;

    public void Film(Texture2D?[] pictures)
    {
        (_film, _frame, _still) = (pictures, -1, false);
        _look.AlbedoTexture = pictures.FirstOrDefault();
    }

    public void Hold(int frame) => (_frame, _still) = (frame, true);
    public void Go() => _still = false;

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || GetViewport()?.GetCamera3D() is not { } camera) return;
        if (_film.Length > 1)
        {
            _look.AlbedoTexture = _film[(_frame < 0 ? FilmReel.Clock : _frame) % _film.Length];
            if (!_still && _frame >= 0 && ++_frame == _film.Length) _frame = 0;
        }
        var eye = GlobalTransform.AffineInverse() * camera.GlobalPosition;
        if (!_changed && eye.IsEqualApprox(_seen)) return;
        (_changed, _seen) = (false, eye);
        Draw(eye);
    }

    private Vector3 _seen = Vector3.Inf;
}

internal sealed class StoryTube : StoryEntity
{
    public TubeMesh Tube => (TubeMesh)Body!;

    public override void Paint(Vector3? tint, float? alpha)
    {
        base.Paint(tint, alpha);
        if (!Valid) return;
        Tube.Tint = new Color(Tint.X, Tint.Y, Tint.Z, Alpha);
        Tube.Changed();
    }
}

public partial class Story
{
    private void AddTubes()
    {
        StoryTube Create(ScriptCall call, string name = "")
        {
            var body = new TubeMesh();
            _things.AddChild(body);
            var made = new StoryTube { Name = name == "" ? $"polytube_{++_count}" : name, File = "", Owner = call.Thread.Instance.Module, Body = body };
            _entities.Add(made);
            return made;
        }
        void Add(string name, Action<TubeMesh, ScriptCall> action)
        {
            if (!_library.Has("polytube." + name)) return;
            _library.Add("polytube." + name, c =>
            {
                if (c.Thing<StoryTube>() is not { Valid: true } made) return;
                action(made.Tube, c);
                made.Tube.Changed();
            });
        }
        if (_library.Has("create_polytube()")) _library.Add("create_polytube()", c => c.ReturnThing(Create(c)));
        if (_library.Has("create_polytube(str)")) _library.Add("create_polytube(str)", c => c.ReturnThing(Create(c, c.Text())));
        Add("reserve_control_pts(num)", (_, _) => { });
        Add("add_control_pt(vector3d)", (t, c) => t.Points.Add(c.Point()));
        Add("set_control_pt(num,vector3d)", (t, c) => t.Set(c.Whole(), c.Point()));
        Add("build(num,num)", (t, c) => (t.Steps, t.Curve) = (c.Whole(), Math.Clamp(c.Whole(), 1, 4)));
        Add("set_num_sides(num)", (t, c) => t.Sides = c.Whole());
        Add("set_tube_radius(num)", (t, c) => t.Radius = c.Number());
        Add("set_tiles_per_meter(num)", (t, c) => t.Tiles = c.Number());
        Add("set_max_length(num)", (t, c) => t.Longest = c.Number());
        Add("set_force_start(num)", (t, c) => t.Whole = c.Flag());
        Add("set_additive(num)", (t, c) => t.Additive(c.Flag()));
        Add("set_blend_mode(num)", (t, c) => t.Additive(c.Whole() is 2 or 3));
        Add("set_material(str)", (t, c) => t.Texture(TubeTexture(c.Text())));
        Add("set_material_ifl(str)", (t, c) => t.Film(TubeFilm(c.Text())));
        Add("ifl_lock(num)", (t, c) => t.Hold(c.Whole()));
        Add("ifl_play()", (t, _) => t.Go());
        Add("set_pt_anim(num,vector3d,num,num)", (t, c) => t.Swing(c.Whole(), c.Point(), c.Number(), false));
        Add("set_random_pt_anim(num,num,num,num)", (t, c) =>
        {
            int index = c.Whole();
            t.Swing(index, new Vector3(c.Number(), 0f, 0f), c.Number(), true);
        });
        Add("simulate_slack(vector3d,vector3d,num)", (t, c) => t.Slacken(c.Point(), c.Point(), c.Number()));
        Add("simulate_tether(entity,entity,num)", (t, c) => t.Tether(c.Thing<StoryEntity>(), c.Thing<StoryEntity>(), c.Number()));
        Add("clear_simulations()", (t, _) => t.Tether(null, null, 0f));
        void Ask(string name, Action<TubeMesh?, ScriptCall> action)
        {
            if (_library.Has("polytube." + name)) _library.Add("polytube." + name, c => action(c.Thing<StoryTube>() is { Valid: true } made ? made.Tube : null, c));
        }
        Ask("get_control_pt(num)", (t, c) => c.Return(c.Whole() is var i && t != null && i >= 0 && i < t.Points.Count ? t.Points[i] : Vector3.Zero));
        Ask("get_num_control_pts()", (t, c) => c.Return((float)(t?.Points.Count ?? 0)));
        Ask("get_tube_radius()", (t, c) => c.Return(t?.Radius ?? 0f));
    }

    private Texture2D?[] TubeFilm(string path)
    {
        uint hash = GameAssets.Hash(path[(path.LastIndexOf('\\') + 1)..]);
        var list = Packs().Select(p => p.Children.FirstOrDefault(e => e.Type == 8 && e.Hash == hash)).FirstOrDefault(e => e != null) ??
            _assets.Resources.FirstOrDefault(e => e.Type == 8 && e.Hash == hash);
        return list == null ? [TubeTexture(path)] : _assets.Film(list, list);
    }

    private Texture2D? TubeTexture(string path)
    {
        uint hash = GameAssets.Hash(path[(path.LastIndexOf('\\') + 1)..]);
        foreach (var pack in Packs())
            if (pack.Children.FirstOrDefault(e => e.Type == 6 && e.Hash == hash) is { } entry) return _assets.Texture(entry);
        return _assets.Resources.FirstOrDefault(e => e.Type == 6 && e.Hash == hash) is { } anywhere ? _assets.Texture(anywhere) : null;
    }
}
