using Godot;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SpiderBrowser.Models;

internal static class OpenEdges
{
    private const float Hair = 0.006f;

    private sealed class Scratch
    {
        public readonly Dictionary<Vector3, int> Corners = [];
        public readonly Dictionary<long, int> Edges = [];
        public int[] Corner = [];
        public bool[] Outside = [];
        public Vector3[] Shift = [], First = [];

        public void Reset(int points, int indices)
        {
            Corners.Clear();
            Edges.Clear();
            Corners.EnsureCapacity(points);
            Edges.EnsureCapacity(indices);
            if (Outside.Length < indices) Outside = new bool[Math.Max(indices, Outside.Length * 2)];
            if (Corner.Length < points)
            {
                int length = Math.Max(points, Corner.Length * 2);
                Corner = new int[length];
                First = new Vector3[length];
                Shift = new Vector3[length];
            }
            else
            {
                Array.Clear(First, 0, points);
                Array.Clear(Shift, 0, points);
            }
        }
    }

    [ThreadStatic] private static Scratch? _scratch;

    public static void LetOut(Span<Vector3> points, List<int> triangles)
    {
        var data = points.Length <= 2048 && triangles.Count <= 8192 ? _scratch ??= new() : new Scratch();
        data.Reset(points.Length, triangles.Count);
        var corner = data.Corner;
        var corners = data.Corners;
        for (int i = 0; i < points.Length; ++i)
        {
            ref int at = ref CollectionsMarshal.GetValueRefOrAddDefault(corners, points[i], out bool found);
            if (!found) at = corners.Count - 1;
            corner[i] = at;
        }

        var edges = data.Edges;
        var outside = data.Outside;
        for (int i = 0; i < triangles.Count; i += 3)
            for (int k = 0; k < 3; ++k)
            {
                int a = corner[triangles[i + k]], b = corner[triangles[i + (k + 1) % 3]];
                if (a > b) (a, b) = (b, a);
                long key = a * (long)points.Length + b;
                ref int edge = ref CollectionsMarshal.GetValueRefOrAddDefault(edges, key, out bool found);
                outside[i + k] = !found;
                if (found) outside[edge] = false;
                else edge = i + k;
            }

        var shift = data.Shift;
        var first = data.First;
        for (int index = 0; index < triangles.Count; ++index)
        {
            if (!outside[index]) continue;
            int k = index % 3, i = index - k;
            int a = triangles[index], b = triangles[i + (k + 1) % 3], c = triangles[i + (k + 2) % 3];
            Vector3 along = (points[b] - points[a]).Normalized(), inside = points[c] - points[a];
            Vector3 outward = (along * inside.Dot(along) - inside).Normalized();
            if (outward == Vector3.Zero) continue;
            Push(corner[a], outward);
            Push(corner[b], outward);
        }
        for (int i = 0; i < points.Length; ++i) points[i] += shift[corner[i]] * Hair;

        void Push(int at, Vector3 outward)
        {
            if (first[at] == Vector3.Zero) first[at] = shift[at] = outward;
            else if (shift[at].Dot(outward) < 0.99f)
                shift[at] = ((shift[at] + outward) / Mathf.Max(1f + first[at].Dot(outward), 0.5f)).LimitLength(2f);
        }
    }
}
