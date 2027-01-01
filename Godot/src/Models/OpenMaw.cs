using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal static class OpenMaw
{
    private const float Lip = 0.05f, Give = 0.16f, Below = 0.55f, Aside = 0.75f;

    internal static ArrayMesh Hold(ArrayMesh worn, int head)
    {
        var rim = new List<Vector3>();
        for (int i = 0; i < worn.GetSurfaceCount(); ++i)
        {
            if (!worn.SurfaceGetName(i).StartsWith("venom_mouth", StringComparison.OrdinalIgnoreCase)) continue;
            using var arrays = worn.SurfaceGetArrays(i);
            rim.AddRange(arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array());
        }
        var made = new ArrayMesh { ResourceName = "OpenMaw" };
        for (int i = 0; i < worn.GetSurfaceCount(); ++i)
        {
            string name = worn.SurfaceGetName(i);
            bool skin = name.StartsWith("venom body", StringComparison.OrdinalIgnoreCase);
            using var arrays = worn.SurfaceGetArrays(i);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
            var weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            for (int at = 0; at < points.Length; ++at)
            {
                float hold = skin ? Near(points[at], rim) : 1f;
                if (hold <= 0f) continue;
                int least = 0;
                for (int k = 1; k < 4; ++k) if (weights[at * 4 + k] < weights[at * 4 + least]) least = k;
                float rest = 1f - weights[at * 4 + least];
                for (int k = 0; k < 4; ++k) weights[at * 4 + k] = k == least ? hold : rest > 0f ? weights[at * 4 + k] / rest * (1f - hold) : 0f;
                bones[at * 4 + least] = head;
            }
            arrays[(int)Mesh.ArrayType.Bones] = bones;
            arrays[(int)Mesh.ArrayType.Weights] = weights;
            made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            made.SurfaceSetName(i, name);
            made.SurfaceSetMaterial(i, worn.SurfaceGetMaterial(i));
        }
        return made;
    }

    private static float Near(Vector3 at, List<Vector3> rim)
    {
        if (at.Y < Below || MathF.Abs(at.X) > Aside) return 0f;
        float near = float.MaxValue;
        foreach (var point in rim) near = MathF.Min(near, point.DistanceSquaredTo(at));
        return 1f - Mathf.SmoothStep(Lip, Give, MathF.Sqrt(near));
    }
}
