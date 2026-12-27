using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;

namespace SpiderBrowser.Story;

internal enum Operand : byte { None, Number, Swapped, Text, Amount, Jump, Stack, Field, Static, Function, Library, Object, Event = 15, EventOf, Variable }

internal struct Step
{
    public byte Code;
    public Operand Kind;
    public ushort Size;
    public int A;
    public int B;
    public float Number;
    public object? Target;
}

internal sealed class ScriptFunction
{
    public required ScriptClass Owner;
    public required string Name;
    public int Arguments;
    public Step[] Steps = [];
    public override string ToString() => $"{Owner.Name}::{Name}";
}

internal sealed class ScriptClass
{
    public required string Name;
    public bool Global;
    public int Statics, Fields;
    public ScriptFunction[] Functions = [];

    public ScriptFunction? Farewell => Array.Find(Functions, f => f.Name.StartsWith('~') || f.Name.Contains("::~", StringComparison.Ordinal));
    public ScriptFunction? Find(string name) => Array.Find(Functions, f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

internal sealed record ScriptStart(string Name, int Offset, int Kind, int Value, ScriptClass Class, ScriptFunction? Arguments);

internal sealed class ScriptFile
{
    public string Name { get; }
    public ScriptClass[] Classes { get; }
    public ScriptClass[] Numbered { get; }
    public ScriptClass Global { get; }
    public string[] Texts { get; }
    public ScriptStart[] Starts { get; }

    private readonly byte[] _data;
    private readonly List<(ScriptFunction Function, int Start, int Length)> _pending = [];

    internal ScriptFile(string name, byte[] data, IReadOnlyDictionary<uint, string> names, Func<int, int, object?> library)
    {
        (Name, _data) = (name, data);
        const int code = 0x6C;
        int codeSize = Int(0x34), classCount = Int(0x40), textCount = Int(0x4C), startCount = Int(0x68);
        if (codeSize < 0 || codeSize > data.Length - code || classCount is < 1 or > 256 || textCount is < 0 or > 4096) throw new InvalidDataException($"{name} is no script.");
        string Called(int at) => Word(at) is var hash && names.TryGetValue(hash, out var text) ? text : $"{hash:X8}";
        int p = Align(code + codeSize, 4) + 4 * classCount;
        Classes = new ScriptClass[classCount];
        for (int i = 0; i < classCount; ++i)
        {
            p = Align(p, 8);
            var made = Classes[i] = new ScriptClass { Name = Called(p), Statics = Int(p + 16) / 4, Fields = Int(p + 28) / 4, Global = (Int(p + 48) & 1) != 0 };
            int functions = Int(p + 36);
            p = Align(p + 52 + Int(p + 16), 4) + 4 * functions;
            made.Functions = new ScriptFunction[functions];
            for (int j = 0; j < functions; ++j, p += 36) made.Functions[j] = Function(made, Called(p + 4), p);
        }
        p = Align(p, 4);
        Numbered = new ScriptClass[classCount];
        for (int i = 0; i < classCount; ++i) Numbered[i] = Classes[Int(p + 4 * i)];
        p += 4 * (classCount + textCount);
        Texts = new string[textCount];
        for (int i = 0; i < textCount; ++i)
        {
            int size = Int(p);
            ReadOnlySpan<byte> text = data.AsSpan(p + 4, size);
            int end = text.IndexOf((byte)0);
            Texts[i] = Encoding.Latin1.GetString(end < 0 ? text : text[..end]);
            p = Align(p + 4 + size, 4);
        }
        int first = p;
        p += 28 * startCount;
        Starts = new ScriptStart[startCount];
        for (int i = 0; i < startCount; ++i)
        {
            int at = first + 28 * i;
            var type = Numbered[Int(at + 24)];
            ScriptFunction? arguments = null;
            if (Int(at + 16) == -1)
            {
                arguments = Function(type, Called(at), p);
                p += 36;
            }
            Starts[i] = new(Called(at), Int(at + 12) / 4, Int(at + 16), Int(at + 20), type, arguments);
        }
        Global = Array.Find(Classes, c => c.Global) ?? throw new InvalidDataException($"{name} has no global object.");
        var steps = new List<Step>();
        var offsets = new List<int>();
        foreach (var (function, start, length) in _pending)
            function.Steps = Decode(code + start, 2 * length, library, steps, offsets);
        _pending.Clear();
        _pending.TrimExcess();
        _data = [];
    }

    private int Int(int at) => BitConverter.ToInt32(_data, at);
    private uint Word(int at) => BitConverter.ToUInt32(_data, at);
    private int Half(int at) => BitConverter.ToUInt16(_data, at);
    private static int Align(int at, int to) => at + to - 1 & -to;

    private ScriptFunction Function(ScriptClass owner, string name, int at)
    {
        var made = new ScriptFunction { Owner = owner, Name = name, Arguments = Int(at + 12) / 4 };
        _pending.Add((made, Int(at + 16), Int(at + 20)));
        return made;
    }

    private Step[] Decode(int start, int size, Func<int, int, object?> library, List<Step> steps, List<int> offsets)
    {
        steps.Clear();
        offsets.Clear();
        for (int p = start; p < start + size;)
        {
            offsets.Add(p);
            int word = Half(p);
            p += 2;
            var step = new Step { Code = (byte)(word >> 8), Kind = (Operand)(word & 0x7F), Size = 1 };
            if ((word & 0x80) != 0)
            {
                step.Size = (ushort)(Half(p) / 4);
                p += 2;
            }
            switch (step.Kind)
            {
                case Operand.None: break;
                case Operand.Amount or Operand.Stack or Operand.Field:
                    step.A = (short)Half(p) / 4;
                    p += 2;
                    break;
                case Operand.Jump:
                    step.A = p + 2 + (short)Half(p);
                    p += 2;
                    break;
                default:
                    int high = Half(p), low = Half(p + 2);
                    p += 4;
                    switch (step.Kind)
                    {
                        case Operand.Number or Operand.Swapped: step.Number = BitConverter.Int32BitsToSingle(high << 16 | low); break;
                        case Operand.Text or Operand.Event or Operand.EventOf: step.Target = Texts[high]; break;
                        case Operand.Static: (step.A, step.B) = (high, low / 4); break;
                        case Operand.Function: step.Target = Numbered[high].Functions[low]; break;
                        case Operand.Library: step.Target = library(high, low); break;
                        case Operand.Object: (step.A, step.Target) = (high, Texts[low]); break;
                        case Operand.Variable: (step.A, step.B) = (low, high / 4); break;
                        default: throw new InvalidDataException($"{Name}: operand {step.Kind} at {p:X}.");
                    }
                    break;
            }
            steps.Add(step);
        }
        var result = steps.ToArray();
        for (int i = 0; i < result.Length; ++i)
        {
            if (result[i].Kind != Operand.Jump) continue;
            int target = offsets.BinarySearch(result[i].A);
            result[i].A = target < 0 ? result.Length : target;
        }
        return result;
    }
}

internal sealed class ScriptVariables
{
    public int[] Cells { get; }
    private readonly Dictionary<string, int> _offsets = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, int> Offsets => _offsets;

    internal ScriptVariables(byte[] data)
    {
        int size = BitConverter.ToInt32(data, 16), count = BitConverter.ToInt32(data, 32), p = 0x28 + size;
        Cells = new int[size / 4];
        for (int i = 0; i < Cells.Length; ++i) Cells[i] = BitConverter.ToInt32(data, 0x28 + 4 * i);
        Cells[0] = 0;
        p += 4;
        int names = p + 8 * count;
        for (int i = 0; i < count; ++i)
        {
            int length = BitConverter.ToInt32(data, names);
            _offsets.TryAdd(Encoding.ASCII.GetString(data, names + 4, length).Split('\0')[0], BitConverter.ToInt32(data, p + 8 * i + 4) / 4);
            names = names + 4 + length + 3 & ~3;
        }
    }

    public float this[string name, int index = 0]
    {
        get => BitConverter.Int32BitsToSingle(Cells[_offsets[name] + index]);
        set => Cells[_offsets[name] + index] = BitConverter.SingleToInt32Bits(value);
    }

    public bool Has(string name) => _offsets.ContainsKey(name);
    public string NameOf(int cell)
    {
        var (name, start) = _offsets.Where(o => o.Value <= cell).MaxBy(o => o.Value);
        return start == cell ? name : $"{name}[{cell - start}]";
    }
}
