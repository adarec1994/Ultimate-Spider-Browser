using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Scenes;

internal sealed record SceneActor(uint Name, uint Kind, string Path, uint Costume, int Look, bool Stays, (Vector3 At, Vector3 Facing)? End, string Face, string Part,
    (uint Lips, int Frame)[] Lines);

internal sealed record SceneEye(string Name, string On);

internal sealed record SceneClose(string Of, uint Bone, uint Panel, int Eye, float In, float Stays, float Out, float Rush, float Edge, Vector3 At, Vector2 Size, Vector2 First, Vector3 Side, float Width);

internal sealed record SceneShot(bool Black, bool PanelsEnd, bool PanelsBegin, bool Traffic, bool People, bool HoldsHero, int Hour, uint[] Reels, string[] Districts,
    string[][] Layers, SceneEye[] Eyes, SceneClose[] Closes, SceneActor[] Voices, uint Sound, string Listener);

internal sealed class SceneFile
{
    public required SceneActor[] Actors { get; init; }
    public required SceneShot[] Shots { get; init; }
    public required string Around { get; init; }
    public required bool Skippable { get; init; }
    public required bool StopsWorld { get; init; }
    public required bool HidesHud { get; init; }
    public required bool HidesMarks { get; init; }
    public required bool OverGame { get; init; }

    public static SceneFile Read(byte[] data) => new Reader(data).Scene();

    private sealed class Reader(byte[] data)
    {
        private int _at;

        private int I(int at) => BitConverter.ToInt32(data, at);
        private uint U(int at) => BitConverter.ToUInt32(data, at);
        private float F(int at) => BitConverter.ToSingle(data, at);
        private bool B(int at) => data[at] != 0;

        private int Take(int size)
        {
            int at = _at + 3 & ~3;
            if (size < 0 || at + size > data.Length) throw new InvalidDataException("the scene is cut short");
            _at = at + size;
            return at;
        }

        private string Text(int at)
        {
            int length = I(at + 4);
            if (length <= 0) return "";
            int from = _at;
            if (from + length + 1 > data.Length) throw new InvalidDataException("the scene is cut short");
            _at = from + length + 1 + 3 & ~3;
            return Encoding.Latin1.GetString(data, from, length);
        }

        private T[] List<T>(int at, int size, Func<int, T> read)
        {
            int count = I(at + 4);
            if (U(at + 8) == 0 || count <= 0) return [];
            Take(4 * count);
            var all = new T[count];
            for (int i = 0; i < count; ++i) all[i] = read(Take(size));
            return all;
        }

        private uint[] Hashes(int at)
        {
            int count = I(at + 4);
            if (U(at + 8) == 0 || count <= 0) return [];
            int from = Take(4 * count);
            return [.. Enumerable.Range(0, count).Select(i => U(from + 4 * i))];
        }

        private SceneActor[] Cast(int at)
        {
            var all = new List<SceneActor>();
            for (int i = I(at + 4); i > 0; --i)
                if (U(Take(20)) != 0) all.Add(Actor(Take(136)));
            return [.. all];
        }

        private SceneActor Actor(int at)
        {
            Vector3 V(int from) => new(F(from), F(from + 4), F(from + 8));
            string path = Text(at + 8), face = Text(at + 68), part = Text(at + 84);
            Text(at + 100);
            var lines = List(at + 116, 8, e => (U(e), I(e + 4)));
            return new SceneActor(U(at), U(at + 4), path, U(at + 32), I(at + 64), B(at + 36), B(at + 37) ? (V(at + 40), V(at + 52)) : null, face[(face.LastIndexOf('\\') + 1)..], part, lines);
        }

        private SceneEye Eye(int at) => new(Text(at), Text(at + 16));

        private SceneClose Close(int at)
        {
            Vector3 V(int from) => new(F(at + from), F(at + from + 4), F(at + from + 8));
            return new SceneClose(Text(at), U(at + 16), U(at + 24), I(at + 28), F(at + 32), F(at + 36), F(at + 40), F(at + 44), F(at + 48), V(64),
                new Vector2(F(at + 76), F(at + 80)), new Vector2(F(at + 84), F(at + 88)), V(92), F(at + 104));
        }

        private SceneShot Shot(int at)
        {
            var reels = Hashes(at + 16);
            List(at + 32, 8, U);
            var districts = List(at + 52, 16, Text);
            var layers = List(at + 72, 20, l => List(l, 16, Text));
            var eyes = List(at + 92, 56, Eye);
            var closes = List(at + 112, 124, Close);
            var voices = Cast(at + 132);
            string listener = Text(at + 152);
            if (U(at + 12) != 0) Take(4);
            return new SceneShot(B(at), B(at + 1), B(at + 2), B(at + 4), B(at + 5), B(at + 6), I(at + 8), reels, districts, layers, eyes, closes, voices, U(at + 148), listener);
        }

        public SceneFile Scene()
        {
            int at = Take(84);
            var actors = Cast(at);
            var shots = List(at + 16, 176, Shot);
            return new SceneFile { Actors = actors, Shots = shots, Around = Text(at + 60), Skippable = B(at + 36), StopsWorld = B(at + 38), HidesHud = B(at + 39), HidesMarks = B(at + 40), OverGame = B(at + 41) };
        }
    }
}
