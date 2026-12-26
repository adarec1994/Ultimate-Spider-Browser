using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Combat;

internal enum Word
{
    Leave, Success, Failure, Interrupt, Threat, Patrol, Jump, Jump1, Jump2, Jump3, Jump4, Jump5, Webzip, Webzip1, Webzip2,
    Melee, Melee1, Melee2, Melee3, Melee4, Melee5, Melee6, Melee7, Melee8, Melee9, Melee10, Melee11,
    Ranged, Ranged1, Ranged2, Ranged3, Ranged4, Ranged5, Ranged6, Ranged7, Ranged8, Ranged9, Ranged10, Ranged11,
    Grab, Grab1, Grab2, Teleport, Retaliate1, Retaliate2, Chase, Chase1, ChangedTarget, Launch, Land, Dodge, Dodge2, React, Recharge,
    FleeNear, FleeNear1, FleeNear2, FleeNear3, FleeFar, Wait, Point, Spot, Freeze, Taunt, Cheer, Subdued, Reset, Attach, Obstacle, NavJump, Feed,
    Stand, Fall, Crawl, Transition, Stay
}

internal sealed partial class Mind
{
    private static readonly string[] Endings =
    [
        "exit_request", "success", "failure", "interrupt", "threat", "patrol", "jump", "jump_1", "jump_2", "jump_3", "jump_4", "jump_5", "webzip", "webzip_1", "webzip_2",
        "melee", "melee_1", "melee_2", "melee_3", "melee_4", "melee_5", "melee_6", "melee_7", "melee_8", "melee_9", "melee_10", "melee_11",
        "ranged", "ranged_1", "ranged_2", "ranged_3", "ranged_4", "ranged_5", "ranged_6", "ranged_7", "ranged_8", "ranged_9", "ranged_10", "ranged_11",
        "grab", "grab_1", "grab_2", "teleport", "retaliate_1", "retaliate_2", "chase", "chase_1", "changed_tgt", "launch", "land", "dodge", "dodge_2", "react", "recharge",
        "flee_near", "flee_near_1", "flee_near_2", "flee_near_3", "flee_far", "wait", "point", "spot", "freeze", "taunt", "cheer", "subdued", "reset", "attach", "obstacle",
        "nav_jump", "feed", "stand", "fall", "crawl", "transition"
    ];

    internal static bool Watched { get; set; } = OS.GetCmdlineUserArgs().Contains("--watch-minds");
    private readonly Func<string, MindGraph?> _graphs;
    private readonly Layer _base;
    public Brawler Body { get; }
    public IBrawlWorld World { get; }
    public string Machine => _base.Graph.Name;
    public bool Reacts { get; }
    public string State => string.Join('/', Layers().Select(l => l.State.Name));

    private readonly Dictionary<string, object> _set;

    public Mind(Brawler body, IBrawlWorld world, MindGraph graph, Dictionary<string, object> set, Func<string, MindGraph?> graphs, Mind? before = null)
    {
        (Body, World, _set, _graphs) = (body, world, set, graphs);
        if (before != null)
        {
            (_venom, _shocker, _rhino, _wolverine, _electro) = (before._venom, before._shocker, before._rhino, before._wolverine, before._electro);
            (_goblin, _sable, _beetle, _carnage, _copter) = (before._goblin, before._sable, before._beetle, before._carnage, before._copter);
            _venom?.Into(this);
            _shocker?.Into(this);
            _rhino?.Into(this);
            _wolverine?.Into(this);
            _electro?.Into(this);
            _goblin?.Into(this);
            _sable?.Into(this);
            _beetle?.Into(this);
            _carnage?.Into(this);
            _copter?.Into(this);
        }
        Reacts = graph.States.Keys.Any(s => s.ToLowerInvariant() is "hit_react" or "unconscious" or "subdued");
        body.Careful = _soldier = graph.States.Values.Any(s => s.Kind == 0x1AB);
        _police = graph.States.ContainsKey("arrest_thug");
        _arrests = Often();
        _nerve = before?._nerve ?? (graph.States.ContainsKey("flee") && _soldier || graph.States.ContainsKey("flee_reaction") ? new Nerve { Scolds = 5f + 10f * Chance } : null);
        if (graph.States.Values.Any(s => s.Kind is 0xDE or 0xDF or 0xEF))
        {
            _sable ??= new SableMemory(this);
            _sable.Arrive(!graph.States.Values.Any(s => s.Kind == 0xEF));
        }
        if (graph.States.Values.Any(s => s.Kind is 0x56 or 0x5A)) (_copter, body.Flies) = (_copter ?? new CopterMemory(this), true);
        if (graph.States.Values.Any(s => s.Kind is >= 0x11 and <= 0x2D)) _beetle ??= new BeetleMemory(this);
        if (graph.States.Values.Any(s => s.Kind is 0x34 or 0x3B or 0x3C or 0x3D or 0x4C)) _carnage ??= new CarnageMemory(this);
        _base = new Layer(this, graph);
        _base.Enter(graph.First, Word.Stay);
    }

    private IEnumerable<Layer> Layers()
    {
        foreach (var layer in All(_base).ToArray()) yield return layer;

        static IEnumerable<Layer> All(Layer layer) => [layer, .. layer.Below == null ? [] : All(layer.Below), .. layer.Beside.SelectMany(All)];
    }

    private Foe? _foe;
    private Chain? _next;
    private Vector3? _aim;
    private float Distance => _foe is { } foe ? foe.Position.DistanceTo(Body.Position) : float.MaxValue;
    private float Chance => World.Random.NextSingle();

    private const string Puppet = "puppet_inode", Flying = "flight_layer", Humming = "ai_flying_sound";
    private static readonly uint OnFoot = GameAssets.Hash("Idle_Walk_Run");

    public static string Of(string part, string name) => part.ToLowerInvariant() is Puppet or Flying or Humming ? $"{part.ToLowerInvariant()}.{name}" : name;
    public bool Hums => _set.GetValueOrDefault(Humming + ".enabled") is not (0f or 0);

    public float Number(string name, float fallback = 0f) => Coop.Sooner(name, _set.GetValueOrDefault(name) switch
    {
        float real => real,
        int whole => whole,
        _ => Body.Moves.Number(name, fallback)
    });

    private Vector3? Point(string name) => _set.GetValueOrDefault(name) as Vector3?;
    public Vector3? Errand => Point(Puppet + ".goto_destination");
    private string Text(string name) => _set.GetValueOrDefault(name) as string ?? "";

    public void Request(string state)
    {
        if (_base.Graph.States.TryGetValue(state, out var found)) _base.Enter(found, Word.Interrupt);
    }

    public void Again() => _base.Again();

    public void Advance(Foe? foe, float dt)
    {
        _foe = foe;
        if ((_nerve is not { } nerve || !Bolts(nerve)) && !TakesCover() && !Cuffs() && _nerve != null) Scolds(_nerve, dt);
        _base.Advance(dt);
    }

    public void Settle(float dt)
    {
        _marks.Clear();
        _felt = 0;
        _base.Outlast(dt);
        Tick(dt);
        if (Body.Asleep || !Keeps) return;
        _foe = Body.Peaceful ? null : World.FoeOf(Body);
        Remember(dt);
    }

    public void Interrupt() => _base.Interrupt();
    public void Quit() => _base.Quit();

    private void Note(string name, float value) => _set[name] = value;

    private readonly HashSet<string> _marks = new(StringComparer.OrdinalIgnoreCase);
    private int _felt;

    public void Mark(string signal) => _marks.Add(signal);
    public void Feel(float share)
    {
        _felt++;
        _goblin?.Feel();
        if (!Body.Health.Gone) Daunt(Fright.Hurt, share);
    }

    private Chain? Pick(string name)
    {
        var fitting = Body.Moves.Chains.Where(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        return fitting.Length > 0 ? fitting[World.Random.Next(fitting.Length)] : null;
    }

    private bool Reaches(Chain chain, float slack = 0f)
    {
        if (_foe == null) return false;
        float distance = Distance;
        return distance >= chain.Near - slack && distance <= chain.Far + slack;
    }

    private Chain? Choose(bool ready = false, uint? kind = null)
    {
        uint now = kind ?? OnFoot;
        if (_foe is not { } foe) return null;
        var gap = foe.Position - Body.Position;
        float flat = new Vector2(gap.X, gap.Z).Length(), distance = gap.Length();
        var fitting = Body.Moves.Chains.Where(c => c.Weight > 0f && distance >= c.From && distance <= c.Upto && (!ready || Reaches(c)) && c.Hits[0].Cue is var cue &&
            flat >= cue.Near && flat <= cue.Far && gap.Y >= cue.Low && gap.Y <= cue.High && (cue.After.Length == 0 || Array.Exists(cue.After, l => l.Kind == now))).ToArray();
        float draw = Chance * fitting.Sum(c => c.Weight);
        foreach (var chain in fitting)
            if ((draw -= chain.Weight) <= 0f) return chain;
        return fitting.LastOrDefault();
    }

    private sealed class Layer(Mind mind, MindGraph graph)
    {
        public MindGraph Graph => graph;
        public MindState State { get; private set; } = graph.First;
        public Layer? Below { get; private set; }
        public List<Layer> Beside { get; } = [];
        public bool Moving => _step.Moves;
        public bool Stands => Below?.Stands ?? _step is VenomStalks or GuardsHer or TurnsOnHer;
        private Step _step = new Pause();
        private bool _cut;
        private MindState _before = graph.First, _under = graph.First;

        public void Enter(MindState state, Word why)
        {
            Leave();
            if (state.Answers && !State.Answers) _under = State;
            _before = State;
            State = state;
            _step = Make(state);
            (_step.Mind, _step.State, _step.Past, _step.Why, _step.Time) = (mind, state, _before, why, 0f);
            if (Watched) GD.Print($"[Mind] {graph.Name}: {state.Name} ({why}) {string.Join(' ', state.Settings.Keys)}");
            _step.Begin();
        }

        public void Leave()
        {
            Below?.Leave();
            Below = null;
            if (_step.Mind != null && !_cut) _step.End();
            _cut = false;
        }

        public void Quit()
        {
            foreach (var layer in Beside.ToArray()) layer.Quit();
            Beside.Clear();
            Below?.Quit();
            Leave();
        }

        private bool Answers => graph.States.ContainsKey("hit_react") || Below?.Answers == true;
        private bool Cut => _cut || Below?.Cut == true;

        public void Outlast(float dt)
        {
            if (_cut || Below is not { Cut: true } below) return;
            _step.Time += dt;
            below.Outlast(dt);
        }

        public void Again()
        {
            if (_cut)
            {
                _cut = false;
                var step = Make(State);
                (step.Mind, step.State, step.Past, step.Why, step.Resumed) = (mind, State, _before, _step.Why, true);
                _step = step;
                _step.Begin();
            }
            else if (Below != null) Below.Again();
            else if (_step.Mind != null) _step.Again();
        }

        public void Interrupt()
        {
            if (Below is { Answers: true } below)
            {
                below.Interrupt();
                return;
            }
            if (_cut || _step.Mind == null) return;
            Below?.Leave();
            Below = null;
            _step.End();
            _cut = true;
        }

        public void Launch(MindGraph other, bool blocks)
        {
            var made = new Layer(mind, other);
            if (blocks) Below = made;
            else Beside.Add(made);
            made.Enter(other.First, Word.Stay);
        }

        public void Drop(string machine)
        {
            foreach (var layer in Beside.Where(l => l.Graph.Name.Equals(machine, StringComparison.OrdinalIgnoreCase)).ToArray())
            {
                layer.Leave();
                Beside.Remove(layer);
            }
        }

        public bool Signal(string name)
        {
            foreach (var layer in Beside.ToArray()) if (layer.Signal(name)) return true;
            for (int i = 1; i < Endings.Length; ++i)
            {
                if (!State.Text($"to_{Endings[i]}_on_signal").Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
                Follow((Word)i);
                return true;
            }
            return Below?.Signal(name) == true;
        }

        public void Glide(float dt)
        {
            foreach (var layer in Beside.ToArray()) layer.Glide(dt);
            if (Below != null)
            {
                _step.Time += dt;
                _step.Guide(dt);
                Below.Glide(dt);
            }
            else if (_step.Moves || _step is SelectNode) Advance(dt);
            else _step.Glide(dt);
        }

        public Word Advance(float dt)
        {
            _step.Time += dt;
            if (_step.Resumed && (State.Has("to_state_on_interrupt") || State.Has("exit_layer_on_interrupt"))) return Follow(Word.Interrupt);
            for (int i = Beside.Count - 1; i >= 0; --i)
                if (i < Beside.Count && Beside[i].Advance(dt) != Word.Stay) Beside.RemoveAt(i);
            var word = Word.Stay;
            if (Below != null)
            {
                word = _step.Watch();
                if (word != Word.Stay) Below.Leave();
                else word = Below.Advance(dt);
                if (word != Word.Stay) Below = null;
            }
            else word = _step.Advance(dt);
            if (word == Word.Stay)
                foreach (var (name, late) in new[] { ("timeout_with_success", Word.Success), ("timeout_with_failure", Word.Failure), ("timeout_with_interrupt", Word.Interrupt) })
                    if (State.Has(name) && _step.Time >= State.Number(name)) word = late;
            return word == Word.Stay ? word : Follow(word);
        }

        private Word Follow(Word word)
        {
            string next = _step.Detour(word);
            if (next != "" && graph.States.TryGetValue(next, out var away))
            {
                Enter(away, word);
                return Word.Stay;
            }
            next = State.Text("to_state_always");
            if (next == "" && State.Has("exit_layer_always")) return word;
            if (next == "") next = State.Text("to_state_on_" + Endings[(int)word]);
            if (next.Equals("previous_state", StringComparison.OrdinalIgnoreCase))
            {
                Enter(State.Answers ? _under : _before, Word.Transition);
                return Word.Stay;
            }
            if (next == "")
            {
                if (State.Has("exit_layer_on_" + Endings[(int)word])) return word;
                _step.Time = 0f;
                _step.Again();
                return Word.Stay;
            }
            if (graph.States.TryGetValue(next, out var found)) Enter(found, word);
            return Word.Stay;
        }
    }

    private abstract class Step
    {
        public Mind Mind = null!;
        public MindState State = null!;
        public MindState Past = null!;
        public Word Why;
        public float Time;
        public bool Resumed;
        protected Brawler Body => Mind.Body;
        protected Foe? Foe => Mind._foe;
        public virtual void Begin() { }
        public virtual Word Advance(float dt) => Word.Stay;
        public virtual void Again() => Begin();
        public virtual bool Moves => false;
        public virtual void Glide(float dt) { }
        public virtual void Guide(float dt) { }
        public virtual Word Watch() => Word.Stay;
        public virtual string Detour(Word word) => "";
        public virtual void End() { }
    }

    private static Step Make(MindState state)
    {
        if (Known.TryGetValue(state.Kind, out var known)) return known();
        if (state.Name.Equals("go_to_search_location", StringComparison.OrdinalIgnoreCase)) return new GoThere();
        if (state.Has("combo_to_use")) return new Prepare();
        if (state.Has("layer_to_launch")) return new Start();
        return state.Name.Contains("attack_target", StringComparison.OrdinalIgnoreCase) || state.Name.StartsWith("exec_", StringComparison.OrdinalIgnoreCase) ? new Strike() : new Guess();
    }

    private static readonly Dictionary<int, Func<Step>> Known = new()
    {
        [0x115] = () => new Prepare(), [0x4D] = () => new Prepare(),
        [0x10E] = () => new Strike(),
        [0x160] = () => new Target(), [0x163] = () => new Picks(), [0x217] = () => new Pause(),
        [0x14A] = () => new Start(), [0x1A0] = () => new Start("ai_std_webzip"),
        [0x151] = () => new Idle(), [0x14F] = () => new Once(), [0x5C] = () => new Idle(), [0x99] = () => new Idle(),
        [0x133] = () => new Hold(), [0x132] = () => new Turn(), [0x135] = () => new Walk(), [0x137] = () => new Play(), [0x139] = () => new Tell()
    };

    private sealed class Pause : Step
    {
        public override Word Advance(float dt)
        {
            if (!Body.Peaceful && Foe is { } foe) Body.Look(foe.Position, dt);
            Body.Wait();
            return Word.Stay;
        }
    }

    private sealed class Skip : Step
    {
        public override Word Advance(float dt) => Word.Success;
    }

    private class Prepare : Step
    {
        public override void Begin()
        {
            if (State.Number("RETALIATION") is > 0f and var which) Mind.Resents?.Forgives((int)which - 1);
        }

        public override Word Advance(float dt)
        {
            Mind._next = Mind.Pick(State.Text("combo_to_use"));
            return Mind._next != null ? Word.Success : Word.Failure;
        }
    }

    private class Strike : Step
    {
        private Chain? _chain;
        private bool _glanced;

        public override void Begin()
        {
            _glanced = Body.Glances;
            if (State.Number("allow_facing", -1f) is >= 0f and var free) Body.Glances = free > 0f;
            (_chain, Mind._next) = (Mind._next, null);
            var at = Mind._aim;
            Mind._aim = null;
            if (_chain == null) return;
            Mind.World.Begins(Body);
            Body.Strike(_chain, at);
        }

        public override Word Advance(float dt) => _chain != null ? Word.Success : Word.Failure;

        public override void End()
        {
            Mind._ready = Rest(_chain, Body);
            Body.Glances = _glanced;
            Mind.World.Yields(Body);
        }

        public override void Again() { }
    }

    private sealed class Target : Step
    {
        public override void Begin()
        {
            if (Mind._beetle != null) Mind._beetle.Mark = null;
            if (!Mind._strays) return;
            Mind._strays = false;
            Mind.World.Pursues(Body, Rival);
        }

        public override Word Advance(float dt) => Mind.World.Known(Body, "HERO") != null ? Word.Success : Word.Failure;
    }

    private sealed class Picks : Step
    {
        public override Word Advance(float dt) => Foe != null ? Word.Success : Word.Failure;
    }

    private class Start(string usual = "") : Step
    {
        private bool _started;
        protected virtual bool Blocks => State.Number("block_on_layer", 1f) != 0f;

        public override Word Advance(float dt)
        {
            if (_started) return Word.Failure;
            _started = true;
            if (Mind._graphs(State.Text("layer_to_launch") is { Length: > 0 } named ? named : usual) is not { } graph) return Word.Failure;
            Mind.Layers().Last(l => l.State == State).Launch(graph, Blocks);
            return Blocks ? Word.Stay : Word.Success;
        }

        public override void Again() { }
    }

    private sealed class Idle : Step
    {
        public override void Begin() => Body.Wait(State.Text("idle_als_category"));

        public override Word Advance(float dt)
        {
            Body.Wait(State.Text("idle_als_category"));
            return Word.Stay;
        }
    }

    private sealed class Once : Step
    {
        private bool _rounds;

        public override void Begin()
        {
            string clips = State.Text("idle_als_category");
            _rounds = Body.Rounds(clips);
            if (!_rounds && !Body.Perform(clips)) Body.Wait();
        }

        public override Word Advance(float dt) => _rounds && Body.Rounds(State.Text("idle_als_category")) ? Word.Stay : Word.Success;
        public override void Again() { }
    }

    private sealed class Hold : Step
    {
        public override Word Advance(float dt)
        {
            string asked = Mind.Text(Puppet + ".als_category");
            Body.Wait(asked != "" && State.Name.Contains("anim", StringComparison.OrdinalIgnoreCase) ? asked : State.Text("idle_als_category"));
            return Word.Stay;
        }
    }

    private sealed class Turn : Step
    {
        public override Word Advance(float dt)
        {
            if (Mind.Point(Puppet + ".facing_point") is not { } point) return Word.Failure;
            Body.Wait();
            Body.Look(point, dt);
            var way = (point - Body.Position) with { Y = 0f };
            return way.Length() < 0.1f || Body.Forward.Dot(way.Normalized()) > 0.98f ? Word.Success : Time > 3f ? Word.Failure : Word.Stay;
        }
    }

    private sealed class Walk : Step
    {
        private float _stuck;
        private Vector3 _last;

        public override Word Advance(float dt)
        {
            if (Mind.Point(Puppet + ".goto_destination") is not { } goal) return Word.Failure;
            if (Body.Go(goal, Mind.Number(Puppet + ".goto_speed", 4f), MathF.Max(0.2f, Mind.Number(Puppet + ".goto_radius", 1f)), dt)) return Body.Astray ? Word.Failure : Word.Success;
            _stuck = Body.Position.DistanceTo(_last) < 0.2f * dt ? _stuck + dt : 0f;
            _last = Body.Position;
            return _stuck > 4f ? Word.Failure : Word.Stay;
        }
    }

    private sealed class Play : Step
    {
        public override void Begin()
        {
            if (!Body.Perform(Mind.Text(Puppet + ".als_category"))) Body.Wait();
        }

        public override Word Advance(float dt) => Word.Success;
        public override void Again() { }
    }

    private sealed class Tell : Step
    {
        public override Word Advance(float dt)
        {
            Mind.World.Tells(Body, $"AI_PUPPET_{(int)State.Number("signal_num")}");
            return Word.Success;
        }
    }

    private sealed class Guess : Step
    {
        private float _wait;
        private bool _acted;

        public override void Begin()
        {
            bool thinks = State.Settings.Keys.Count(k => k.StartsWith("to_state_on_", StringComparison.Ordinal)) > 1;
            _wait = thinks ? Mind.Number("time_to_attack", Body.Moves.Recovery) * (0.6f + 0.8f * Mind.Chance) / (Mind._set.ContainsKey("time_to_attack") ? 1f : Body.Fierce) : 0f;
            _acted = false;
        }

        public override void Again() => _wait = MathF.Min(_wait, Time + 0.5f);

        public override Word Advance(float dt)
        {
            if (!_acted)
            {
                _acted = true;
                if (Body.Perform(State.Name)) return Word.Stay;
            }
            if (Foe is { } foe)
            {
                float far = Body.Moves.Chains.Where(c => c.Weight > 0f).Select(c => c.Far).DefaultIfEmpty(5f).Max(), near = Body.Moves.Chains.Where(c => c.Weight > 0f)
                    .Select(c => c.Near).DefaultIfEmpty(0f).Min();
                if (Mind.Distance > far * 0.9f) Body.Go(foe.Position, Mind.Number("move_to_attack_speed", 8f), MathF.Max(2f, MathF.Max(near, far * 0.7f)), dt, loose: true);
                else
                {
                    Body.Wait();
                    Body.Look(foe.Position, dt);
                }
            }
            else Body.Wait();
            if (Time < _wait) return Word.Stay;
            var ways = Enumerable.Range(1, Endings.Length - 1).Where(i => i != (int)Word.Failure && State.Has("to_state_on_" + Endings[i])).Select(i => (Word)i)
                .Where(w => Useful(State.Text("to_state_on_" + Endings[(int)w]))).ToArray();
            return ways.Length > 0 ? ways[Mind.World.Random.Next(ways.Length)] : State.Has("to_state_on_failure") || State.Has("exit_layer_on_failure") ? Word.Failure : Word.Success;
        }

        private bool Useful(string next)
        {
            var graph = Mind.Layers().Last().Graph;
            if (!graph.States.TryGetValue(next, out var state) || !state.Has("combo_to_use")) return true;
            string name = state.Text("combo_to_use");
            return Body.Moves.Chains.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && Mind.Reaches(c, 1f));
        }
    }

    partial void Remember(float dt);
    static partial void AddPaths();
    static partial void AddChase();
    static partial void AddFinale();
    static partial void AddShocker();
    static partial void AddLoads();
    static partial void AddRhino();
    static partial void AddSoldiers();
    static partial void AddWalks();
    static partial void AddWolverine();
    static partial void AddElectro();
    static partial void AddSable();
    static partial void AddCopters();
    static partial void AddGoblin();
    static partial void AddBeetle();
    static partial void AddCarnage();
    static partial void AddFear();
    static partial void AddNerve();
    static partial void AddCover();
}
