using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal static class Unmasked
{
    private const float Collar = 0.528f, Tuck = 0.03f, Slim = 0.016f, Lip = 0.006f, Ramp = 0.03f, Edge = 0.012f, Front = 0.65f, Back = 0.25f, Neck = 0.105f, Reach = 0.15f;

    private readonly record struct Corner(Vector3 At, Vector3 Normal, Vector2 Uv, Color Tone, int Bones);

    private static float Height(Vector3 at) => at.Y - (at.Z < 0f ? Front : Back) * at.Z - Collar;
    private static float Above(Vector3 at) => MathF.Abs(at.X) > Neck ? -1f : Height(at);

    internal static ArrayMesh Join(ArrayMesh suit, ArrayMesh man, int bones, int[] calm)
    {
        var made = new ArrayMesh { ResourceName = "Unmasked" };
        for (int i = 0; i < suit.GetSurfaceCount(); ++i) Take(made, suit, i, 0, calm, true);
        for (int i = 0; i < man.GetSurfaceCount(); ++i)
        {
            string name = man.SurfaceGetName(i).ToLowerInvariant();
            if (name.StartsWith("peter_skin", StringComparison.Ordinal) || name is "peter_hair" or "peter_parker_eye") Take(made, man, i, bones, calm, false);
        }
        return made;
    }

    private static void Take(ArrayMesh made, ArrayMesh from, int surface, int shift, int[] calm, bool clothes)
    {
        using var arrays = from.SurfaceGetArrays(surface);
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
        var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
        var weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
        var corners = new List<Corner>(points.Length);
        for (int i = 0; i < points.Length; ++i) corners.Add(new(points[i], normals[i], uv[i], colors.Length > i ? colors[i] : Colors.White, i));
        var kept = new List<int>(index.Length);
        var ring = new List<int>(5);
        for (int i = 0; i + 2 < index.Length; i += 3)
        {
            if (!clothes)
            {
                bool head = true;
                for (int k = 0; k < 3; ++k) head &= MathF.Abs(points[index[i + k]].X) < Reach && Height(points[index[i + k]]) > -Tuck;
                if (head) kept.AddRange([index[i], index[i + 1], index[i + 2]]);
                continue;
            }
            ring.Clear();
            for (int k = 0; k < 3; ++k)
            {
                int a = index[i + k], b = index[i + (k + 1) % 3];
                float up = Above(points[a]), next = Above(points[b]);
                if (up <= 0f) ring.Add(a);
                if (up <= 0f == next <= 0f) continue;
                float share = Math.Clamp(up / (up - next), 0f, 1f);
                ring.Add(corners.Count);
                var (one, two) = (corners[a], corners[b]);
                corners.Add(new(one.At.Lerp(two.At, share), one.Normal.Lerp(two.Normal, share).Normalized(), one.Uv.Lerp(two.Uv, share), one.Tone.Lerp(two.Tone, share), up <= 0f ? a : b));
            }
            for (int k = 2; k < ring.Count; ++k) kept.AddRange([ring[0], ring[k - 1], ring[k]]);
        }
        if (kept.Count == 0) return;
        int most = bones.Length / Math.Max(1, points.Length);
        var (at, turned, laid, tones, joints, pulls) = (new Vector3[corners.Count], new Vector3[corners.Count], new Vector2[corners.Count], new Color[corners.Count], new int[corners.Count * most], new float[corners.Count * most]);
        for (int i = 0; i < corners.Count; ++i)
        {
            var place = corners[i].At;
            float over = Height(place);
            bool still = clothes || over < 0f && MathF.Abs(place.X) < Reach;
            if (MathF.Abs(place.X) < Reach) place += corners[i].Normal * (clothes ? Lip * Math.Clamp(1f + over / Ramp, 0f, 1f) : -Slim * Math.Clamp((Edge - over) / Ramp, 0f, 1f));
            (at[i], turned[i], laid[i], tones[i]) = (place, corners[i].Normal, corners[i].Uv, corners[i].Tone);
            for (int k = 0; k < most; ++k) (joints[i * most + k], pulls[i * most + k]) = (still ? calm[bones[corners[i].Bones * most + k] + shift] : bones[corners[i].Bones * most + k] + shift, weights[corners[i].Bones * most + k]);
        }
        using var mixed = new Godot.Collections.Array();
        mixed.Resize((int)Mesh.ArrayType.Max);
        mixed[(int)Mesh.ArrayType.Vertex] = at;
        mixed[(int)Mesh.ArrayType.Normal] = turned;
        mixed[(int)Mesh.ArrayType.TexUV] = laid;
        mixed[(int)Mesh.ArrayType.Color] = tones;
        mixed[(int)Mesh.ArrayType.Bones] = joints;
        mixed[(int)Mesh.ArrayType.Weights] = pulls;
        mixed[(int)Mesh.ArrayType.Index] = kept.ToArray();
        made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, mixed);
        int last = made.GetSurfaceCount() - 1;
        made.SurfaceSetName(last, from.SurfaceGetName(surface));
        made.SurfaceSetMaterial(last, from.SurfaceGetMaterial(surface));
    }
}
