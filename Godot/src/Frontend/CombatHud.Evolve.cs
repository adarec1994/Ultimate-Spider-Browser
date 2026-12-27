using Godot;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Frontend;

public partial class CombatHud
{
    private const float NodeSize = 25f, RingIn = 28f, RingOut = 33.5f, Opens = 0.22f, Grab = 40f, Ticks = 2.6f;
    private const int Armoury = (int)Gene.Power;
    private static readonly Vector2[] Hearts = [new(320f, 200f), new(320f, 118f)];
    private static readonly Vector2[] Nodes =
    [
        new(206f, 128f), new(122f, 206f), new(434f, 128f), new(518f, 206f), new(206f, 300f), new(320f, 322f), new(434f, 300f),
        new(61f, 306f), new(135f, 306f), new(98f, 204f), new(246f, 204f), new(209f, 306f), new(283f, 306f), new(394f, 204f), new(357f, 306f), new(431f, 306f), new(542f, 204f), new(505f, 306f), new(579f, 306f)
    ];
    private static readonly (string Name, Vector2 At)[] Branches = [("BODY", new(118f, 134f)), ("MOVEMENT", new(532f, 134f)), ("SKILLS", new(108f, 300f))];
    private static readonly string[] Pages = ["SYMBIOTE", "ARMORY"];
    private static readonly Color Flesh = new("4a1770"), Glow = new("c47cff"), Vein = new("7a34ad"), Dim = new("5c6272");
    private int _leaf;
    private float _turned = 1f;
    private Vector2 Heart => Hearts[_leaf];
    private static int LeafOf(int node) => node >= Armoury ? 1 : 0;
    private AgentVenom? _grown;
    private bool _growing;
    private float _growth, _clock, _gained, _denied, _pulse;
    private int _picked, _gains;
    private float _counted = -1f;
    private readonly float[] _bought = new float[Nodes.Length], _raised = new float[Nodes.Length];
    private Vector2 _cursor;
    private bool _points, _leant;
    private (bool Left, bool Right) _tugs;

    public bool Growing => _growing;
    public string Picked => Evolution.Traits[_picked].Gene.ToString();

    internal void Grow(AgentVenom hero)
    {
        if (_growing || _boxOn || GetTree().Paused || hero.Growth == null) return;
        Hold();
        _tugs = (true, true);
        (_growing, _grown, _cursor, _points, _leant, _denied) = (true, hero, Nodes[_picked], false, true, 0f);
        Play("FE_BIGBOX_TEXT_IN");
        QueueRedraw();
    }

    private void Shrink()
    {
        if (!_growing) return;
        _growing = false;
        Play("FE_BIGBOX_TEXT_OUT");
        LetGo();
    }

    internal void Earns(int points)
    {
        if (_gained <= 0f) _gains = 0;
        (_gains, _gained) = (_gains + points, Ticks);
        Play("fx_powerup");
    }

    private bool Tends(float dt)
    {
        dt /= (float)Math.Max(0.05, Engine.TimeScale);
        _clock += dt;
        _growth = Mathf.MoveToward(_growth, _growing ? 1f : 0f, dt / Opens);
        _gained = MathF.Max(0f, _gained - dt);
        _denied = MathF.Max(0f, _denied - dt);
        _turned = MathF.Min(1f, _turned + dt / 0.3f);
        if ((_city.ActiveHero as AgentVenom)?.Growth is { } mine)
        {
            if (_counted < 0f) _counted = mine.Evo;
            _counted = Mathf.MoveToward(_counted, mine.Evo, dt * MathF.Max(30f, 5f * MathF.Abs(mine.Evo - _counted)));
        }
        else _counted = -1f;
        if (_growing && (_grown is not { } hero || !IsInstanceValid(hero) || _city.ActiveHero != hero)) Shrink();
        for (int i = 0; i < Nodes.Length; ++i)
        {
            _bought[i] = MathF.Max(0f, _bought[i] - dt / 0.7f);
            _raised[i] = Mathf.MoveToward(_raised[i], _growing && i == _picked ? 1f : 0f, dt / 0.09f);
        }
        if (_growing)
        {
            bool left = Pads.InUse && Pads.Pulled(JoyAxis.TriggerLeft), right = Pads.InUse && Pads.Pulled(JoyAxis.TriggerRight);
            if (left && !_tugs.Left) Leaf(0);
            if (right && !_tugs.Right) Leaf(1);
            _tugs = (left, right);
            var lean = Pads.Left.Length() > Pads.Right.Length() ? Pads.Left : Pads.Right;
            if (lean.Length() < 0.4f) _leant = false;
            else if (!_leant && lean.Length() > 0.6f)
            {
                _leant = true;
                Shift(lean.Normalized());
            }
        }
        return _growth > 0f || _gained > 0f;
    }

    private void Leaf(int leaf)
    {
        if (leaf == _leaf) return;
        (_leaf, _turned, _picked) = (leaf, 0f, leaf == 0 ? 0 : (int)Gene.Rifle);
        _cursor = Nodes[_picked];
        Play("FE_GENERIC_LRSCROLL");
    }

    private void Choose(int node)
    {
        if (node == _picked) return;
        _picked = node;
        Play("FE_GENERIC_LRSCROLL");
    }

    private void Crosses(bool right)
    {
        float tall = Nodes[_picked].Y;
        Leaf(1 - _leaf);
        int best = _picked;
        for (int i = 0; i < Nodes.Length; ++i)
            if (LeafOf(i) == _leaf && Cost(i) < Cost(best)) best = i;
        (_picked, _cursor) = (best, Nodes[best]);

        float Cost(int node) => (right ? Nodes[node].X : 640f - Nodes[node].X) + 0.7f * MathF.Abs(Nodes[node].Y - tall);
    }

    private void Shift(Vector2 way)
    {
        int best = -1;
        float least = float.MaxValue;
        for (int i = 0; i < Nodes.Length; ++i)
        {
            var gap = Nodes[i] - Nodes[_picked];
            float far = gap.Length();
            if (i == _picked || LeafOf(i) != _leaf) continue;
            float ahead = gap.Dot(way) / far, cost = far / (ahead * ahead);
            if (ahead > 0.35f && cost < least) (best, least) = (i, cost);
        }
        _points = false;
        if (best < 0)
        {
            if (MathF.Abs(way.X) > 0.7f) Crosses(way.X > 0f);
            return;
        }
        Choose(best);
        _cursor = Nodes[best];
    }

    public bool Buy()
    {
        if (_grown?.Growth is not { } growth) return false;
        if (!growth.Buy(Evolution.Traits[_picked].Gene))
        {
            _denied = 0.35f;
            Play("FE_MNIBOX_TEXT_OUT");
            return false;
        }
        _bought[_picked] = 1f;
        Play("fx_powerup");
        Pads.Shake(0.5f, 0.7f, 0.2f);
        return true;
    }

    private void Picks(InputEvent raw)
    {
        GetViewport().SetInputAsHandled();
        var input = Binds.Keys(raw);
        switch (input)
        {
            case InputEventMouseMotion motion:
                _cursor = (_cursor + motion.ScreenRelative / Math.Max(0.001f, Page().X.X)).Clamp(new Vector2(20f, 30f), new Vector2(620f, 450f));
                _points = true;
                for (int i = 0; i < Nodes.Length; ++i)
                    if (LeafOf(i) == _leaf && Nodes[i].DistanceTo(_cursor) < Grab) Choose(i);
                return;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }:
                if (_cursor.Y < 62f && _points) Leaf(_cursor.X < 320f ? 0 : 1);
                else Buy();
                return;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }: Shrink(); return;
            case InputEventJoypadButton { Pressed: true } push:
                switch (push.ButtonIndex)
                {
                    case JoyButton.A: Buy(); break;
                    case JoyButton.LeftShoulder or JoyButton.RightShoulder or JoyButton.Y or JoyButton.X: Leaf(1 - _leaf); break;
                    case JoyButton.B or JoyButton.Start or JoyButton.Back: Shrink(); break;
                    case JoyButton.DpadUp: Shift(Vector2.Up); break;
                    case JoyButton.DpadDown: Shift(Vector2.Down); break;
                    case JoyButton.DpadLeft: Shift(Vector2.Left); break;
                    case JoyButton.DpadRight: Shift(Vector2.Right); break;
                }
                return;
            case InputEventKey { Pressed: true, Echo: false } key:
                switch (key.PhysicalKeycode)
                {
                    case Key.Q: Leaf(0); break;
                    case Key.E: Leaf(1); break;
                    case Key.Tab: Leaf(1 - _leaf); break;
                    case Key.Space or Key.Enter or Key.KpEnter: Buy(); break;
                    case Key.Escape or Key.F or Key.Backspace or Key.G: Shrink(); break;
                    case Key.W or Key.Up: Shift(Vector2.Up); break;
                    case Key.S or Key.Down: Shift(Vector2.Down); break;
                    case Key.A or Key.Left: Shift(Vector2.Left); break;
                    case Key.D or Key.Right: Shift(Vector2.Right); break;
                }
                return;
        }
    }

    private Texture2D? _helix;
    private Texture2D? Helix => _helix ??= ResourceLoader.Exists(Evolution.Art + "evo.res") ? GD.Load<Texture2D>(Evolution.Art + "evo.res") : null;

    private void Stamp(Texture2D? art, Vector2 at, float size, Color? tint = null)
    {
        if (art != null) DrawTextureRect(art, new Rect2(at - Vector2.One * (0.5f * size), Vector2.One * size), false, tint ?? Colors.White);
    }

    private void DrawCore()
    {
        if (_city.ActiveHero is not AgentVenom { Growth: { } growth }) return;
        bool aimed = _wheel is { Aimed: < 0 };
        float beat = growth.Ready ? 0.5f + 0.5f * MathF.Sin(_clock * 6f) : 0f;
        if (growth.Ready || aimed) DrawArc(WheelAt, WheelIn - 8.2f, 0f, Mathf.Tau, 48, aimed && !growth.Ready ? LinkColor : Glow.Lerp(LinkColor, beat), 3f, true);
        Stamp(Helix, WheelAt - new Vector2(0f, 7f), 44f + 3f * beat);
        Digits?.Write(this, growth.Evo.ToString(), WheelAt + new Vector2(0f, 11f), 0.55f, LinkColor, true, 50f);
    }

    private void DrawEvo(Transform2D page)
    {
        if (_counted < 0f) return;
        DrawSetTransformMatrix(page);
        float pop = _gained > Ticks - 0.25f ? (_gained - Ticks + 0.25f) / 0.25f : 0f;
        Stamp(Helix, new Vector2(219f, 79f), 27f + 7f * pop);
        if (_title is { } font)
        {
            string count = MathF.Round(_counted).ToString("0");
            Inked(font, count, new Vector2(234f, 68f), 0.62f, LinkColor, false);
            if (_gained > 0f) Inked(_body ?? font, $"+{_gains}", new Vector2(242f + font.Width(count) * 0.62f, 70f), 0.8f, Glow with { A = MathF.Min(1f, _gained * 2f) }, false);
        }
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void Inked(MenuFont font, string text, Vector2 at, float size, Color color, bool centred, float most = 620f)
    {
        foreach (var off in (ReadOnlySpan<Vector2>)[new(-1.6f, 0f), new(1.6f, 0f), new(0f, -1.6f), new(0f, 1.8f)]) font.Write(this, text, at + off, size, Colors.Black with { A = color.A }, centred, most);
        font.Write(this, text, at, size, color, centred, most);
    }

    private void Limb(Vector2 from, Vector2 to, float share, float turn, bool fed)
    {
        const int Steps = 22;
        var path = new Vector2[Steps + 1];
        var way = to - from;
        var side = way.Orthogonal().Normalized();
        for (int i = 0; i <= Steps; ++i)
        {
            float along = share * i / Steps, bow = MathF.Sin(along * Mathf.Pi);
            path[i] = from + way * along + side * (bow * (7f * MathF.Sin(along * 7.5f + _clock * 1.7f + turn) + 5f * MathF.Sin(turn * 2.1f)));
        }
        for (int layer = 0; layer < 3; ++layer)
            for (int i = 0; i < Steps; ++i)
            {
                float thick = Mathf.Lerp(8.5f, 4.5f, share * i / Steps);
                var color = layer == 0 ? Colors.Black : layer == 1 ? fed ? Flesh : Dim.Darkened(0.45f) : fed ? Vein : Dim.Darkened(0.15f);
                float wide = layer == 0 ? thick + 5f : layer == 1 ? thick : thick * 0.36f;
                var lift = layer == 2 ? new Vector2(-0.9f, -1.1f) : Vector2.Zero;
                DrawLine(path[i] + lift, path[i + 1] + lift, color, wide, true);
                DrawCircle(path[i + 1] + lift, wide * 0.5f, color);
            }
    }

    private void DrawGrowth(Transform2D page)
    {
        if (_growth <= 0f || _grown is not { } hero || !IsInstanceValid(hero) || hero.Growth is not { } growth) return;
        float ease = 1f - MathF.Pow(1f - _growth, 3f), size = Mathf.Lerp(0.82f, 1f, ease);
        DrawSetTransformMatrix(Transform2D.Identity);
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.03f, 0.01f, 0.06f, 0.8f * ease));
        if (_growth < 0.25f && !_growing) return;
        DrawSetTransformMatrix(page * new Transform2D(new Vector2(size, 0f), new Vector2(0f, size), new Vector2(320f, 220f) * (1f - size)));
        var box = Panel("text_box_small");
        Texture2D? gold = box?.Picture("tb_small_gradient_text"), violet = box?.Picture("tb_small_gradient_reward"), dull = Dull();

        if (_title is { } heads)
        {
            if (_leaf == 0)
                foreach (var (name, at) in Branches) Inked(heads, name, at, 0.6f, TextColor, true);
            for (int i = 0; i < Pages.Length; ++i) Inked(heads, Pages[i], new Vector2(i == 0 ? 222f : 418f, 34f), i == _leaf ? 0.8f : 0.6f, i == _leaf ? LinkColor : TextColor, true);
            _body?.Write(this, Pads.InUse ? Pads.Draw(Sign.L1) : "\"Q\"", new Vector2(126f, 38f), 0.8f, TextColor, true);
            _body?.Write(this, Pads.InUse ? Pads.Draw(Sign.R1) : "\"E\"", new Vector2(512f, 38f), 0.8f, TextColor, true);
        }
        float grows = MathF.Min(ease, _turned);
        for (int i = 0; i < Nodes.Length; ++i)
        {
            if (LeafOf(i) != _leaf) continue;
            var gene = Evolution.Traits[i].Gene;
            int root = gene switch { Gene.Feed => (int)Gene.Health, Gene.Leap => (int)Gene.Speed, Gene.Power or Gene.Thrift => (int)Gene.Rifle, _ => Evolution.Traits[i].Needs is { } needs ? (int)needs : -1 };
            Limb(root < 0 ? Heart : Nodes[root], Nodes[i], Math.Clamp(grows * 1.6f - (root < 0 ? 0f : 0.6f), 0.02f, 1f), i * 1.9f, gene == Gene.Rifle || growth.Level(gene) > 0);
        }

        float beat = 0.5f + 0.5f * MathF.Sin(_clock * 4f);
        DrawCircle(Heart, 47f, Colors.Black);
        DrawCircle(Heart, 44.4f, Glow.Lerp(LinkColor, growth.Ready ? beat : 0f));
        DrawCircle(Heart, 41.6f, Colors.Black);
        DrawCircle(Heart, 40f, Flesh.Darkened(0.45f));
        Stamp(Helix, Heart - new Vector2(0f, 8f), 54f + 3f * beat);
        if (_title is { } digits) Inked(digits, MathF.Round(MathF.Max(0f, _counted)).ToString("0"), Heart + new Vector2(_denied > 0f ? 4f * MathF.Sin(_denied * 60f) : 0f, 10f), 0.66f, _denied > 0f ? new Color("ff5a4a") : LinkColor, true, 74f);

        for (int pass = 0; pass < 2; ++pass)
            for (int i = 0; i < Nodes.Length; ++i)
                if (LeafOf(i) == _leaf && i == _picked == (pass == 1)) DrawTrait(i, growth, gold, violet, dull, beat);
        DrawTold(growth, gold);
        if (_points)
        {
            DrawCircle(_cursor, 5.5f, Colors.Black);
            DrawCircle(_cursor, 3.6f, LinkColor);
        }
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void Disc(Vector2 at, float radius, Color color, Texture2D? art)
    {
        const int Steps = 40;
        var (points, uvs) = (new Vector2[Steps], new Vector2[Steps]);
        for (int i = 0; i < Steps; ++i)
        {
            var way = Vector2.FromAngle(i * Mathf.Tau / Steps);
            (points[i], uvs[i]) = (at + way * radius, new Vector2(0.5f + 0.49f * way.X, 0.5f + 0.44f * way.Y));
        }
        if (art == null) DrawColoredPolygon(points, color);
        else DrawColoredPolygon(points, color, uvs, art);
    }

    private void DrawTrait(int node, Evolution growth, Texture2D? gold, Texture2D? violet, Texture2D? dull, float beat)
    {
        var trait = Evolution.Traits[node];
        int level = growth.Level(trait.Gene);
        bool affords = growth.Affords(trait.Gene), owned = level > 0 || trait.Most == 0, barred = growth.Barred(trait.Gene);
        float raised = _raised[node], burst = _bought[node], big = (trait.Most <= 1 ? 1.18f : 1f) + 0.14f * raised + 0.25f * burst * burst;
        var at = Nodes[node];
        if (burst > 0f) DrawArc(at, RingOut * big + 30f * (1f - burst), 0f, Mathf.Tau, 48, Glow with { A = burst }, 7f * burst, true);
        DrawCircle(at, (RingOut + 3.4f) * big, Colors.Black);
        if (raised > 0f) DrawArc(at, (RingOut + 2.6f) * big, 0f, Mathf.Tau, 56, LinkColor with { A = raised }, 2.4f, true);
        int parts = Math.Max(1, trait.Most);
        float each = Mathf.Tau / parts, slit = parts == 1 ? 0f : 0.09f;
        for (int i = 0; i < parts; ++i)
        {
            float from = -Mathf.Pi / 2f + i * each + slit;
            bool next = i == level && affords;
            DrawArc(at, 0.5f * (RingIn + RingOut) * big, from, from + each - 2f * slit, 14, i < level || trait.Most == 0 ? Glow : next ? Dim.Lerp(LinkColor, beat) : Dim.Darkened(0.35f), (RingOut - RingIn) * big, true);
        }
        Disc(at, (NodeSize + 1.4f) * big, Colors.Black, null);
        Disc(at, NodeSize * big, !owned && raised < 0.5f ? (Slate * (barred ? 0.55f : 1f)) with { A = 1f } : Colors.White, raised > 0.5f && !barred ? gold : owned ? violet : dull);
        Stamp(trait.Icon, at, 41f * big, barred ? new Color(0.36f, 0.36f, 0.42f) : affords || owned || raised > 0.5f ? Colors.White : Unlit);
        if (_body is not { } font) return;
        Inked(font, trait.Name, at + new Vector2(0f, (RingOut + 1f) * big), 0.6f, raised > 0.5f ? LinkColor : TextColor, true);
    }

    private void DrawTold(Evolution growth, Texture2D? gold)
    {
        if (_title is not { } title || _body is not { } body) return;
        var trait = Evolution.Traits[_picked];
        int level = growth.Level(trait.Gene);
        bool full = growth.Full(trait.Gene), barred = growth.Barred(trait.Gene), affords = growth.Affords(trait.Gene);
        var plate = new Rect2(116f, 384f, 408f, 62f);
        DrawRect(plate.Grow(4.4f), Colors.Black);
        DrawRect(plate.Grow(2.2f), Rim);
        DrawRect(plate, Colors.Black);
        Inked(title, trait.Most > 1 && _leaf == 1 ? $"{trait.Branch}" : trait.Name, plate.Position + new Vector2(12f, 5f), 0.66f, LinkColor, false, 130f);
        body.Write(this, barred ? $"UNLOCK {trait.Branch} FIRST" : full ? trait.Most <= 1 ? "READY TO USE" : "FULLY EVOLVED" : trait.Most == 1 ? "LOCKED" : $"LEVEL {level} OF {trait.Most}", plate.Position + new Vector2(12f, 34f), 0.72f, TextColor, false, 130f);
        body.Write(this, trait.Most > 1 && _leaf == 1 ? $"{trait.Name}: {trait.Told}" : trait.Told, plate.Position + new Vector2(150f, 8f), 0.7f, TextColor, false, 252f);
        string now = trait.Shows(trait.Values[level]);
        body.Write(this, full ? now : $"{now}  >  {trait.Shows(trait.Values[level + 1])}", plate.Position + new Vector2(150f, 33f), 0.8f, Glow, false, full ? 250f : 168f);
        if (!full)
        {
            Stamp(Helix, new Vector2(plate.End.X - 66f, plate.Position.Y + 43f), 24f);
            Inked(title, growth.Cost(trait.Gene).ToString(), new Vector2(plate.End.X - 54f, plate.Position.Y + 30f), 0.62f, affords ? LinkColor : new Color("ff5a4a"), false, 48f);
        }
        body.Write(this, Binds.Told("\"SPACE\"") + (trait.Most == 1 ? " UNLOCK        " : " EVOLVE        ") + Binds.Told("\"F\"") + " BACK", new Vector2(320f, 454f), 0.78f, TextColor, true);
    }
}
