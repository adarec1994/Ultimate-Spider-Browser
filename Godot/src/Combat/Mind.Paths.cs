using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private const string Rounds = "patrol_layer", Chases = "patrol_default_trans_layer";
    private PathGraph? _way;

    public PathGraph? Way
    {
        get => _way;
        set => _way = value;
    }

    public int WayStart { get; set; } = -1;

    public PathGraph.Node? Goal => Body.Course.Node;

    private float Usual(string name, float fallback) => Body.Flies && Number(Of(Flying, name), -1f) is > 0f and var flying ? flying : Number(name, fallback);

    private bool NextNode()
    {
        if (_way == null) return false;
        var course = Body.Course;
        if (course.Way?.Name != _way.Name) (course.Way, course.Node, course.From) = (_way, null, null);
        if (course.Node == null)
        {
            (course.Node, course.From) = (WayStart >= 0 && WayStart < _way.Nodes.Count ? _way.Nodes[WayStart] : _way.Nearest(Body.Position), null);
            return true;
        }
        if (_way.After(course.Node, course.From, World.Random) is not { } next) return false;
        (course.From, course.Node) = (course.Node, next);
        return true;
    }

    static partial void AddPaths()
    {
        Known[0x191] = () => new SelectNode();
        foreach (int kind in new[] { 0x18B, 0x1B1 }) Known[kind] = () => new GoToNode();
        Known[0x35] = () => new WaitAtNode();
        Known[0x18F] = () => new Start(Chases);
        Known[0x190] = () => new Start(Rounds);
        Known[0x2E] = () => new Skip();
        Known[0x149] = () => new Kill();
        Known[0x18E] = () => new Listen();
    }

    private sealed class SelectNode : Step
    {
        public override Word Advance(float dt) => Mind.NextNode() ? Word.Success : Word.Failure;
    }

    private class GoToNode : Step
    {
        public override bool Moves => true;

        public override Word Advance(float dt)
        {
            if (Mind.Goal is not { } node) return Word.Failure;
            float speed = node.Number("goto_speed") ?? Mind.Number("goto_speed", -1f), near = node.Number("goto_radius") ?? Mind.Number("goto_radius", -1f);
            if (speed < 0.01f) speed = Mind.Usual("default_goto_speed", 4f);
            if (near < 0.01f) near = Mind.Usual("default_goto_radius", 1.5f);
            return Body.Travel(node.Place, speed, MathF.Max(near, 0.25f), dt) ? Word.Success : Word.Stay;
        }

        public override string Detour(Word word)
        {
            if (word is not (Word.Success or Word.Failure) || Mind.Goal is not { } node) return "";
            if (node.Call != "") Mind.World.Tells(Body, "call:" + node.Call);
            return node.State;
        }

        public override void Again() { }
    }

    private sealed class WaitAtNode : Step
    {
        public override Word Advance(float dt)
        {
            Body.Wait(Body.Flies ? "Fly_Idle" : "");
            if (!Body.Peaceful && Foe is { } foe) Body.Look(foe.Position, dt);
            if (Mind.Goal is not { } node) return Word.Success;
            foreach (var (name, value) in node.Settings)
            {
                if (name.StartsWith("goto_", StringComparison.OrdinalIgnoreCase) || value is string) continue;
                if (MathF.Abs(Mind.Number(name, 0f) - (value is float real ? real : value is int whole ? whole : 0f)) > 0.001f) return Word.Stay;
            }
            return Word.Success;
        }

        public override void Again() { }
    }

    private sealed class Kill : Step
    {
        public override Word Advance(float dt)
        {
            foreach (var layer in Mind.Layers()) layer.Drop(State.Text("layer_to_kill"));
            return Word.Success;
        }
    }

    private sealed class Listen : Step
    {
        public override Word Advance(float dt)
        {
            if (!Body.Flies || Mind.Layers().All(l => !l.Moving)) Body.Wait(Body.Flies ? "Fly_Idle" : "");
            return Word.Stay;
        }

        public override void Again() { }
    }

    public void Signal(string name) => _base.Signal(name);

    public void Glide(float dt) => _base.Glide(dt);
}
