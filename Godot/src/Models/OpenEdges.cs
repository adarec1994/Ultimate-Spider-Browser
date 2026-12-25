using Godot;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal static class OpenEdges
{
    private const float Hair = 0.006f;

    public static void LetOut(Vector3[] points, List<int> triangles)
    {
        var corners = new Dictionary<Vector3, int>(points.Length);
        var corner = new int[points.Length];
        for (int i = 0; i < points.Length; ++i)
        {
            if (!corners.TryGetValue(points[i], out corner[i])) corners[points[i]] = corner[i] = corners.Count;
        }

        var edges = new Dictionary<(int, int), int>(triangles.Count);
        static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);
        for (int i = 0; i < triangles.Count; i += 3)
            for (int k = 0; k < 3; ++k)
            {
                var key = Key(corner[triangles[i + k]], corner[triangles[i + (k + 1) % 3]]);
                edges[key] = edges.GetValueOrDefault(key) + 1;
            }

        var shift = new Vector3[corners.Count];
        var first = new Vector3[corners.Count];
        for (int i = 0; i < triangles.Count; i += 3)
            for (int k = 0; k < 3; ++k)
            {
                int a = triangles[i + k], b = triangles[i + (k + 1) % 3], c = triangles[i + (k + 2) % 3];
                if (edges[Key(corner[a], corner[b])] != 1) continue;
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
