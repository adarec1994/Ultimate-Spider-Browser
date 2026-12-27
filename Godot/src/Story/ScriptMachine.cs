using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

internal sealed class ScriptModule
{
    public required ScriptFile File { get; init; }
    public object? Mission { get; init; }
    public Archive.GameEntry? Pack { get; set; }
    public Dictionary<ScriptClass, int[]> Statics { get; } = [];
    public Dictionary<ScriptClass, List<ScriptInstance>> Instances { get; } = [];
    public ScriptInstance Global = null!;
    public bool Bare { get; init; }
    public bool Gone;
    public bool Running => Instances.Values.Any(l => l.Any(i => i.Threads.Count > 0));
}

internal sealed class ScriptInstance
{
    public required ScriptModule Module { get; init; }
    public required ScriptClass Class { get; init; }
    public required string Name { get; init; }
    public required int[] Fields { get; init; }
    public List<ScriptThread> Threads { get; } = [];
    public ScriptFunction? Arguments;
    public string Omits = "";
    public bool Starts(ScriptFunction function) => Omits == "" || !function.Name.Contains(Omits, StringComparison.OrdinalIgnoreCase);
}

internal sealed class ScriptThread
{
    public required ScriptInstance Instance { get; init; }
    public required ScriptFunction Entry { get; init; }
    public ScriptThread? Parent { get; init; }
    public readonly int[] Cells = new int[512];
    public int Top;
    public int At;
    public ScriptFunction? Code;
    public readonly Stack<(ScriptFunction Code, int At)> Calls = new();
    public int Signaller;
    public object? Memory;
    public bool Waiting, Ended;
    public string Where => Code == null ? "" : $"{Instance.Module.File.Name}:{Code.Name}@{At}";
}

internal sealed class ScriptCall(ScriptMachine machine)
{
    internal ScriptThread Thread = null!;
    internal int Next, Count;
    internal readonly int[] Result = new int[4];
    internal int Results;
    public ScriptMachine Machine => machine;
    public bool First { get; internal set; }
    public ref object? Memory => ref Thread.Memory;

    public int Raw() => Thread.Cells[Next++];
    public float Number() => BitConverter.Int32BitsToSingle(Raw());
    public int Whole() => (int)Number();
    public bool Flag() => Number() != 0f;
    public string Text() => machine.TextOf(Raw());
    public Vector3 Point() => new(Number(), Number(), Number());
    public object? Thing() => machine.ThingOf(Raw());
    public T? Thing<T>() where T : class => Thing() as T;

    public void Return(int raw) => Result[Results++] = raw;
    public void Return(float value) => Return(BitConverter.SingleToInt32Bits(value));
    public void Return(bool value) => Return(value ? 1f : 0f);
    public void Return(string text) => Return(machine.TextId(text));
    public void Return(Vector3 value)
    {
        Return(value.X);
        Return(value.Y);
        Return(value.Z);
    }
    public void ReturnThing(object? thing) => Return(machine.IdOf(thing));
}

internal delegate bool ScriptAction(ScriptCall call);

internal sealed class ScriptLink
{
    public required string Name { get; init; }
    public int Cells, Returns;
    public bool Open;
    public ScriptAction? Action;
}

internal sealed class ScriptMachine
{
    private const int TextBase = 0x10000000;
    private const int Patience = 2_000_000;

    private sealed record Watch(int Source, string Event, ScriptInstance Instance, ScriptFunction Function, int[] Arguments, bool Once);

    public ScriptVariables Shared { get; }
    public ScriptVariables Saved { get; }
    public IReadOnlyList<ScriptModule> Modules => _modules;
    public float Step { get; private set; }
    public event Action<string, object?>? Raised;

    private readonly List<ScriptModule> _modules = [];
    private readonly List<string> _texts = [""];
    private readonly Dictionary<string, int> _textIds = new(StringComparer.Ordinal);
    private readonly List<object?> _things = [null];
    private readonly Dictionary<object, int> _ids = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, List<Watch>> _watches = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _missed = [];
    private readonly Stack<ScriptCall> _calls = [];
    private bool _indexed;
    private int _elementSize, _element;

    internal ScriptMachine(ScriptVariables shared, ScriptVariables saved) => (Shared, Saved) = (shared, saved);

    public string TextOf(int id) => id >= TextBase && id - TextBase < _texts.Count ? _texts[id - TextBase] : "";
    public int TextId(string text)
    {
        if (_textIds.TryGetValue(text, out int id)) return id;
        _texts.Add(text);
        return _textIds[text] = TextBase + _texts.Count - 1;
    }
    public object? ThingOf(int id) => id > 0 && id < _things.Count ? _things[id] : null;
    public int IdOf(object? thing)
    {
        if (thing == null) return 0;
        if (_ids.TryGetValue(thing, out int id)) return id;
        _things.Add(thing);
        return _ids[thing] = _things.Count - 1;
    }
    public void Forget(object thing)
    {
        if (!_ids.Remove(thing, out int id)) return;
        _things[id] = null;
        foreach (var list in _watches.Values) list.RemoveAll(w => w.Source == id);
    }

    public ScriptModule Load(ScriptFile file, object? mission = null, bool bare = false)
    {
        var module = new ScriptModule { File = file, Mission = mission, Bare = bare };
        foreach (var type in file.Classes)
        {
            module.Statics[type] = new int[type.Statics];
            module.Instances[type] = [];
        }
        var shared = module.Statics[file.Global];
        module.Global = Build(module, file.Global, file.Global.Name, bare: bare);
        foreach (var start in file.Starts)
        {
            shared[start.Offset] = start.Kind switch
            {
                -3 or -1 => IdOf(Build(module, start.Class, start.Name, bare ? null : start.Arguments, bare)),
                -2 => IdOf(Build(module, start.Class, start.Name, bare: true)),
                >= 0 => TextId(file.Texts[start.Kind]),
                _ => start.Value
            };
        }
        _modules.Add(module);
        return module;
    }

    public void Unload(ScriptModule module, bool quiet = false)
    {
        const int Rounds = 100;
        if (!quiet && !module.Gone && !module.Bare)
        {
            foreach (var list in _watches.Values) list.RemoveAll(w => w.Instance.Module == module);
            foreach (var type in module.File.Classes)
                foreach (var instance in module.Instances[type])
                {
                    foreach (var thread in instance.Threads) thread.Ended = true;
                    bool built = instance.Arguments == null;
                    instance.Threads.Clear();
                    instance.Arguments = null;
                    if (built && type.Farewell is { } last) Start(instance, last, [IdOf(instance)], null);
                }
            for (int round = 0; round < Rounds && module.Running; ++round)
                for (int i = module.File.Classes.Length - 1; i >= 0; --i)
                    foreach (var instance in module.Instances[module.File.Classes[i]].ToArray()) Advance(instance);
        }
        module.Gone = true;
        foreach (var list in module.Instances.Values)
            foreach (var instance in list)
                foreach (var thread in instance.Threads) thread.Ended = true;
        foreach (var list in _watches.Values) list.RemoveAll(w => w.Instance.Module == module);
        _modules.Remove(module);
    }

    public void Collect()
    {
        var live = new bool[_things.Count];
        void Mark(ReadOnlySpan<int> cells)
        {
            foreach (int cell in cells)
                if ((uint)cell < (uint)live.Length) live[cell] = true;
        }
        Mark(Shared.Cells);
        Mark(Saved.Cells);
        foreach (var module in _modules)
        {
            foreach (var cells in module.Statics.Values) Mark(cells);
            foreach (var list in module.Instances.Values)
                foreach (var instance in list)
                {
                    Mark([_ids.GetValueOrDefault(instance)]);
                    Mark(instance.Fields);
                    foreach (var thread in instance.Threads)
                    {
                        Mark(thread.Cells);
                        Mark([thread.Signaller]);
                    }
                }
        }
        foreach (var list in _watches.Values)
            foreach (var watch in list)
            {
                Mark([watch.Source]);
                Mark(watch.Arguments);
            }
        for (int id = 1; id < live.Length; ++id)
        {
            if (live[id] || _things[id] is not { } thing) continue;
            _ids.Remove(thing);
            _things[id] = null;
        }
    }

    public bool Runs(string[] functions)
    {
        foreach (var module in _modules)
            foreach (var list in module.Instances.Values)
                foreach (var instance in list)
                    foreach (var thread in instance.Threads)
                        if (!thread.Ended && Array.IndexOf(functions, thread.Code?.Name) >= 0) return true;
        return false;
    }

    public bool Alive(ScriptModule module) => module.Running || _watches.Values.Any(l => l.Any(w => w.Instance.Module == module));

    public ScriptInstance? Make(ScriptModule module, string type) =>
        Array.Find(module.File.Classes, c => c.Name.Equals(type, StringComparison.OrdinalIgnoreCase)) is { } found ? Build(module, found, "auto", bare: true) : null;

    public ScriptInstance? Make(ScriptModule module, string type, params int[] arguments)
    {
        if (Make(module, type) is not { } made || made.Class.Functions.Length == 0) return null;
        var first = made.Class.Functions[0];
        var cells = new int[first.Arguments];
        if (cells.Length > 0) cells[0] = IdOf(made);
        for (int i = 0; i < arguments.Length && i + 1 < cells.Length; ++i) cells[i + 1] = arguments[i];
        Start(made, first, cells, null);
        return made;
    }

    private ScriptInstance Build(ScriptModule module, ScriptClass type, string name, ScriptFunction? arguments = null, bool bare = false)
    {
        var made = new ScriptInstance { Module = module, Class = type, Name = name, Fields = new int[type.Fields], Arguments = arguments };
        module.Instances[type].Insert(0, made);
        if (bare || type.Functions.Length == 0) return made;
        var first = type.Functions[0];
        var cells = new int[first.Arguments];
        if (!type.Global && cells.Length > 0) cells[0] = IdOf(made);
        Start(made, first, cells, null);
        return made;
    }

    public ScriptThread Start(ScriptInstance instance, ScriptFunction function, ReadOnlySpan<int> arguments, ScriptThread? parent)
    {
        var thread = new ScriptThread { Instance = instance, Entry = function, Code = function, Parent = parent };
        arguments.CopyTo(thread.Cells);
        thread.Top = arguments.Length;
        instance.Threads.Add(thread);
        return thread;
    }

    public bool Invoke(ScriptModule module, string name, params int[] arguments)
    {
        if (module.File.Global.Find(name) is not { } function) return false;
        var cells = new int[function.Arguments];
        Array.Copy(arguments, cells, Math.Min(arguments.Length, cells.Length));
        Start(module.Global, function, cells, null);
        return true;
    }

    public bool Perform(ScriptModule module, string name)
    {
        if (module.Gone || !Invoke(module, name)) return false;
        Run(module.Global.Threads[^1]);
        return true;
    }

    public bool Call(ScriptInstance made, string name, params int[] arguments)
    {
        if (made.Module.Gone || made.Class.Find(name) is not { } function) return false;
        var cells = new int[function.Arguments];
        if (cells.Length > 0) cells[0] = IdOf(made);
        Array.Copy(arguments, 0, cells, 1, Math.Min(arguments.Length, cells.Length - 1));
        Start(made, function, cells, null);
        return true;
    }

    public void Perform(ScriptInstance made, string name, params int[] arguments)
    {
        if (made.Threads is [{ At: 0, Ended: false } first, ..] && first.Entry == made.Class.Functions[0]) Run(first);
        if (Call(made, name, arguments)) Run(made.Threads[^1]);
    }

    public void Dismiss(ScriptInstance made)
    {
        if (made.Module.Gone || !made.Module.Instances.TryGetValue(made.Class, out var list)) return;
        made.Threads.Clear();
        foreach (var watches in _watches.Values) watches.RemoveAll(w => w.Instance == made);
        if (made.Class.Farewell is { } last)
        {
            Call(made, last.Name);
            Advance(made);
        }
        list.Remove(made);
    }

    public void Advance(float step, ScriptModule? only = null)
    {
        Step = step;
        foreach (var module in only != null ? [only] : _modules.ToArray())
            foreach (var type in module.File.Classes)
            {
                var list = module.Instances[type];
                for (int i = 0; i < list.Count && !module.Gone; ++i) Advance(list[i]);
            }
    }

    private void Advance(ScriptInstance instance)
    {
        if (instance.Arguments is { } arguments)
        {
            instance.Arguments = null;
            var scratch = new ScriptThread { Instance = instance.Module.Global, Entry = arguments, Code = arguments };
            Run(scratch);
            int count = Math.Min(scratch.Top, instance.Class.Functions[0].Arguments - 1);
            Array.Copy(scratch.Cells, 0, instance.Threads[0].Cells, 1, count);
        }
        for (int i = 0; i < instance.Threads.Count; ++i)
        {
            var thread = instance.Threads[i];
            if (!thread.Ended && !instance.Module.Gone) Run(thread);
        }
        instance.Threads.RemoveAll(t => t.Ended);
    }

    public void Raise(string name, object? source = null)
    {
        Raised?.Invoke(name, source);
        if (!_watches.TryGetValue(Bare(name), out var list)) return;
        int id = source == null ? 0 : _ids.GetValueOrDefault(source);
        if (source != null && id == 0) return;
        foreach (var watch in list.ToArray())
        {
            if (watch.Source != id || !list.Contains(watch)) continue;
            if (watch.Once) list.Remove(watch);
            Start(watch.Instance, watch.Function, watch.Arguments, null);
        }
    }

    public void ClearWatches(object? source, string? function = null)
    {
        if (source == null || !_ids.TryGetValue(source, out int id)) return;
        foreach (var list in _watches.Values)
            list.RemoveAll(w => w.Source == id && (function == null || w.Function.Name.Equals(function, StringComparison.OrdinalIgnoreCase) ||
                w.Function.Name.StartsWith(function + "(", StringComparison.OrdinalIgnoreCase)));
    }

    public bool Watched(string name, object? source = null) =>
        _watches.TryGetValue(Bare(name), out var list) && list.Any(w => w.Source == (source == null ? 0 : _ids.GetValueOrDefault(source)));

    public bool Watches(string name, string function) => _watches.TryGetValue(Bare(name), out var list) && list.Any(w => w.Function.Name == function);

    public void Unwatch(string name, string function)
    {
        if (_watches.TryGetValue(Bare(name), out var list)) list.RemoveAll(w => w.Function.Name == function);
    }

    private static string Bare(string name) => name[(name.LastIndexOf(':') + 1)..];

    private static float F(int cell) => BitConverter.Int32BitsToSingle(cell);
    private static int I(float value) => BitConverter.SingleToInt32Bits(value);
    private static int I(bool value) => I(value ? 1f : 0f);

    private void End(ScriptInstance instance, ScriptFunction? function, ScriptThread? spare, bool family)
    {
        foreach (var thread in instance.Threads)
        {
            if (thread == spare || function != null && thread.Entry != function) continue;
            thread.Ended = true;
            if (family) EndChildren(instance, thread);
        }
    }

    private static void EndChildren(ScriptInstance instance, ScriptThread parent)
    {
        foreach (var thread in instance.Threads)
        {
            if (thread.Parent != parent || thread.Ended) continue;
            thread.Ended = true;
            EndChildren(instance, thread);
        }
    }

    private int[] Block(ScriptThread thread, ref Step step, out int offset)
    {
        var module = thread.Instance.Module;
        switch (step.Kind)
        {
            case Operand.Static:
                offset = step.B;
                return module.Statics[module.File.Numbered[step.A]];
            case Operand.Variable:
                offset = step.B;
                return (step.A == 1 ? Saved : Shared).Cells;
            case Operand.Stack:
                offset = thread.Top + step.A;
                return thread.Cells;
            case Operand.Field:
                offset = step.A;
                return ThingOf(thread.Cells[--thread.Top]) is ScriptInstance instance ? instance.Fields : _void;
            default: throw new InvalidOperationException($"{thread.Where}: no block for {step.Kind}");
        }
    }

    private readonly int[] _void = new int[4096];

    internal void Run(ScriptThread thread)
    {
        var cells = thread.Cells;
        int arrayAt = 0, shift = 0;
        int[]? array = null;
        _indexed = false;
        for (int budget = Patience; ; --budget)
        {
            if (thread.Ended) return;
            if (thread.Code is not { } code || thread.At >= code.Steps.Length)
            {
                thread.Ended = true;
                return;
            }
            if (budget == 0)
            {
                GD.PushWarning($"[Story] {thread.Where} never waits.");
                thread.Ended = true;
                return;
            }
            ref var step = ref code.Steps[thread.At++];
            ref int top = ref thread.Top;
            switch (step.Code)
            {
                case 0 or 1 or 9 or 11 or 12 or 13 or 16 or 20 or 21 or 22 or 23 or 27 or 31 or 32 or 34 or 35:
                {
                    int right = step.Kind == Operand.None ? cells[--top] : I(step.Number);
                    int left = cells[top - 1];
                    if (step.Kind == Operand.Swapped) (left, right) = (right, left);
                    cells[top - 1] = Combine(step.Code, F(left), F(right));
                    break;
                }
                case 2:
                    if (F(cells[--top]) == 0f) thread.At = step.A;
                    break;
                case 3: thread.At = step.A; break;
                case 50:
                    if (F(cells[top - 1]) == 0f) thread.At = step.A;
                    break;
                case 4:
                    if (!Call(thread, (ScriptLink)step.Target!)) return;
                    if (thread.Instance.Module.Gone) return;
                    break;
                case 5:
                    thread.Calls.Push((code, thread.At));
                    thread.Code = (ScriptFunction)step.Target!;
                    thread.At = 0;
                    break;
                case 6 or 7:
                {
                    var target = step.Code == 7 ? ThingOf(cells[--top]) as ScriptInstance : thread.Instance;
                    var function = (ScriptFunction)step.Target!;
                    top -= function.Arguments;
                    if (target != null && target.Starts(function)) Start(target, function, cells.AsSpan(top, function.Arguments), thread);
                    break;
                }
                case 8: cells[top - 1] = I(F(cells[top - 1]) - 1f); break;
                case 14: cells[top - 1] = I(F(cells[top - 1]) + 1f); break;
                case 18: cells[top - 1] = I(F(cells[top - 1]) == 0f); break;
                case 24: cells[top - 1] = I(-F(cells[top - 1])); break;
                case 26: cells[top - 1] = I(~(int)F(cells[top - 1])); break;
                case 10:
                    if (step.Kind == Operand.None)
                    {
                        Array.Copy(cells, top - step.Size, cells, top, step.Size);
                        top += step.Size;
                    }
                    else
                    {
                        var block = Block(thread, ref step, out int offset);
                        Array.Copy(cells, top - step.Size, block, offset, step.Size);
                    }
                    break;
                case 15:
                    if (step.Kind == Operand.None)
                    {
                        thread.Ended = true;
                        return;
                    }
                    End(thread.Instance, (ScriptFunction)step.Target!, thread, false);
                    if (thread.Entry == step.Target) thread.Ended = true;
                    break;
                case 49 or 55:
                {
                    if (ThingOf(cells[--top]) is not ScriptInstance target) break;
                    End(target, (ScriptFunction)step.Target!, thread, step.Code == 55);
                    if (target == thread.Instance && thread.Entry == step.Target) thread.Ended = true;
                    break;
                }
                case 54:
                    End(thread.Instance, step.Target as ScriptFunction, thread, true);
                    if (step.Kind == Operand.None) thread.Ended = true;
                    break;
                case 28:
                {
                    if (step.Kind == Operand.None)
                    {
                        top -= step.Size;
                        break;
                    }
                    var block = Block(thread, ref step, out int offset);
                    int size = step.Size;
                    if (_indexed)
                    {
                        _indexed = false;
                        size = _elementSize;
                        offset += size * _element;
                    }
                    if (offset >= 0 && offset + size <= block.Length) Array.Copy(cells, top - size, block, offset, size);
                    top -= size;
                    break;
                }
                case 29:
                    switch (step.Kind)
                    {
                        case Operand.Number: cells[top++] = I(step.Number); break;
                        case Operand.Text: cells[top++] = TextId((string)step.Target!); break;
                        case Operand.Object: cells[top++] = Standing(step.A, (string)step.Target!); break;
                        case Operand.Event:
                            thread.Signaller = 0;
                            cells[top++] = TextId((string)step.Target!);
                            break;
                        case Operand.EventOf:
                            thread.Signaller = cells[top - 1];
                            cells[top - 1] = TextId((string)step.Target!);
                            break;
                        default:
                            var block = Block(thread, ref step, out int offset);
                            (array, arrayAt, shift) = (block, offset, step.A);
                            if (offset >= 0 && offset + step.Size <= block.Length) Array.Copy(block, offset, cells, top, step.Size);
                            else Array.Clear(cells, top, step.Size);
                            top += step.Size;
                            break;
                    }
                    break;
                case 30:
                    if (!thread.Calls.TryPop(out var back))
                    {
                        thread.Ended = true;
                        return;
                    }
                    (thread.Code, thread.At) = back;
                    break;
                case 33: top += step.A; break;
                case 37 or 38:
                {
                    string right = step.Kind == Operand.Text ? (string)step.Target! : TextOf(cells[--top]);
                    cells[top - 1] = I(TextOf(cells[top - 1]) == right == (step.Code == 37));
                    break;
                }
                case 43 or 44 or 45 or 46:
                {
                    var target = step.Code is 43 or 45 ? ThingOf(cells[--top]) as ScriptInstance : thread.Instance;
                    var function = (ScriptFunction)step.Target!;
                    top -= function.Arguments;
                    var arguments = cells.AsSpan(top, function.Arguments).ToArray();
                    string name = Bare(TextOf(cells[--top]));
                    if (target == null) break;
                    if (!_watches.TryGetValue(name, out var list)) _watches[name] = list = [];
                    list.Add(new(thread.Signaller, name, target, function, arguments, step.Code >= 45));
                    break;
                }
                case 47:
                {
                    int source = step.Kind == Operand.EventOf ? cells[--top] : 0;
                    if (step.Kind != Operand.EventOf) Raise((string)step.Target!);
                    else if (ThingOf(source) is { } thing) Raise((string)step.Target!, thing);
                    break;
                }
                case 48: break;
                case 51: cells[top - 1] = TextId(((int)F(cells[top - 1])).ToString()); break;
                case 52: cells[top - 1] = TextId(F(cells[top - 1]).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)); break;
                case 53:
                {
                    string right = TextOf(cells[--top]);
                    cells[top - 1] = TextId(TextOf(cells[top - 1]) + right);
                    break;
                }
                case 56 or 59:
                {
                    int size = step.A;
                    top -= size + 1;
                    int index = (int)F(cells[top]);
                    int from = step.Code == 56 ? top + size * (index + 1) + shift : arrayAt + size * index;
                    if (array != null && from >= 0 && from + size <= array.Length) Array.Copy(array, from, cells, top, size);
                    else Array.Clear(cells, top, size);
                    top += size;
                    break;
                }
                case 57:
                    (_indexed, _elementSize, _element) = (true, step.A, (int)F(cells[--top]));
                    break;
                case 58:
                {
                    int size = step.A;
                    var fields = ThingOf(cells[--top]) is ScriptInstance instance ? instance.Fields : _void;
                    int offset = (int)F(cells[--top]) / 4;
                    int from = offset + size * (int)F(cells[--top]);
                    if (from >= 0 && from + size <= fields.Length) Array.Copy(fields, from, cells, top, size);
                    else Array.Clear(cells, top, size);
                    top += size;
                    break;
                }
                default: throw new NotSupportedException($"{thread.Where}: step {step.Code}");
            }
        }
    }

    private static int Combine(int code, float left, float right) => code switch
    {
        0 => I(left + right),
        1 => I((long)left & (long)right),
        9 => I(left / right),
        11 => I(left == right),
        12 => I(left >= right),
        13 => I(left > right),
        16 => I(left <= right),
        20 => I(left < right),
        21 => I((int)right == 0 ? 0f : (int)left % (int)right),
        22 => I(left * right),
        23 => I(left != right),
        27 => I((long)left | (long)right),
        31 => I((long)left << (int)right),
        32 => I((int)left >> (int)right),
        34 => I(left - right),
        _ => I((long)left ^ (long)right)
    };

    internal Func<int, string, object?> Fixture { get; set; } = (_, _) => null;
    private int Standing(int type, string name) => IdOf(Fixture(type, name));

    private bool Call(ScriptThread thread, ScriptLink link)
    {
        var call = _calls.TryPop(out var free) ? free : new ScriptCall(this);
        int start = thread.Top, count = 0;
        if (link.Open)
        {
            count = (int)F(thread.Cells[--start]);
            start -= count;
        }
        start -= link.Cells;
        (call.Thread, call.Next, call.Count, call.Results, call.First) = (thread, start, count, 0, !thread.Waiting);
        if (call.First) thread.Memory = null;
        bool done = true;
        if (link.Action == null)
        {
            if (_missed.Add(link.Name)) GD.Print($"[Story] {link.Name} is not ported ({thread.Where}).");
        }
        else
        {
            try { done = link.Action(call); }
            catch (Exception e)
            {
                GD.PushError($"[Story] {link.Name} in {thread.Where}: {e}");
                call.Results = 0;
            }
        }
        if (done)
        {
            Array.Clear(call.Result, call.Results, 4 - call.Results);
            Array.Copy(call.Result, 0, thread.Cells, start, link.Returns);
            thread.Top = start + link.Returns;
            thread.Memory = null;
        }
        else --thread.At;
        thread.Waiting = !done;
        _calls.Push(call);
        return done;
    }

    internal IReadOnlyCollection<string> Missed => _missed;
}
