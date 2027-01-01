using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal static class Layered
{
    private const float Within = 0.05f, Beyond = 0.1f, Under = 0.014f, Weld = 2000f, Wrist = 0.55f, Throat = 0.17f, Chest = 0.36f;
    private const int Rings = 3, Most = 4;

    private sealed class Piece
    {
        internal required string Name;
        internal required Material Paint;
        internal required Vector3[] Points, Normals, Live;
        internal required Vector2[] Uv;
        internal required Color[] Tones;
        internal required int[] Index, Bones;
        internal required float[] Pulls;
    }

    private readonly record struct Cloth(Piece Of, int A, int B, int C);

    internal static ArrayMesh Join(ArrayMesh suit, ArrayMesh man, int bones, Transform3D[] stands, bool masked)
    {
        var clothes = new List<Piece>();
        for (int i = 0; i < man.GetSurfaceCount(); ++i)
            if (man.SurfaceGetName(i).ToLowerInvariant() is "peter_jacket" || masked && man.SurfaceGetName(i).ToLowerInvariant() is "peter_shirt" or "peter_pants") clothes.Add(Read(man, i, bones, stands));
        var covers = new List<Cloth>();
        foreach (var cloth in clothes)
            if (!cloth.Name.Equals("peter_pants", StringComparison.OrdinalIgnoreCase))
                for (int i = 0; i + 2 < cloth.Index.Length; i += 3) covers.Add(new(cloth, cloth.Index[i], cloth.Index[i + 1], cloth.Index[i + 2]));

        var pieces = new List<Piece>();
        for (int i = 0; i < suit.GetSurfaceCount(); ++i) pieces.Add(Read(suit, i, 0, stands));
        var spots = new Dictionary<Vector3I, int>();
        var (at, out_, near) = (new List<Vector3>(), new List<Vector3>(), new List<HashSet<int>>());
        var known = pieces.ConvertAll(p =>
        {
            var ids = new int[p.Live.Length];
            for (int i = 0; i < ids.Length; ++i)
            {
                var key = new Vector3I(Mathf.RoundToInt(p.Live[i].X * Weld), Mathf.RoundToInt(p.Live[i].Y * Weld), Mathf.RoundToInt(p.Live[i].Z * Weld));
                if (!spots.TryGetValue(key, out int id))
                {
                    spots[key] = id = at.Count;
                    at.Add(p.Live[i]);
                    out_.Add(Vector3.Zero);
                    near.Add([]);
                }
                out_[id] += p.Normals[i];
                ids[i] = id;
            }
            for (int i = 0; i + 2 < p.Index.Length; i += 3)
                for (int k = 0; k < 3; ++k)
                {
                    near[ids[p.Index[i + k]]].Add(ids[p.Index[i + (k + 1) % 3]]);
                    near[ids[p.Index[i + (k + 1) % 3]]].Add(ids[p.Index[i + k]]);
                }
            return ids;
        });

        var meets = new (Cloth Cloth, float Far)?[at.Count];
        for (int i = 0; i < at.Count; ++i)
            if (!out_[i].IsZeroApprox()) meets[i] = Meet(covers, at[i], out_[i].Normalized());
        var depth = new int[at.Count];
        for (int i = 0; i < depth.Length; ++i) depth[i] = meets[i] == null ? 0 : int.MaxValue;
        for (int ring = 0; ring < Rings; ++ring)
            for (int i = 0; i < depth.Length; ++i)
                if (depth[i] == ring)
                    foreach (int other in near[i]) depth[other] = Math.Min(depth[other], ring + 1);

        var made = new ArrayMesh { ResourceName = masked ? "Masked" : "Jacket" };
        for (int n = 0; n < pieces.Count; ++n)
        {
            var (piece, ids) = (pieces[n], known[n]);
            var kept = new List<int>(piece.Index.Length);
            for (int i = 0; i + 2 < piece.Index.Length; i += 3)
            {
                bool deep = true, bare = true;
                for (int k = 0; k < 3; ++k)
                {
                    int id = ids[piece.Index[i + k]];
                    deep &= depth[id] > Rings;
                    bare &= Shows(at[id]);
                }
                if (!deep && (!masked || bare)) kept.AddRange([piece.Index[i], piece.Index[i + 1], piece.Index[i + 2]]);
            }
            for (int i = 0; i < ids.Length; ++i)
                if (meets[ids[i]] is { } meet) Tuck(piece, i, at[ids[i]] + out_[ids[i]].Normalized() * Math.Min(0f, meet.Far - Under), meet.Cloth, stands);
            Put(made, piece, [.. kept]);
        }
        foreach (var cloth in clothes) Put(made, cloth, cloth.Index);
        return made;
    }

    private static bool Shows(Vector3 at) => MathF.Abs(at.X) > Wrist || at.Y > Chest && MathF.Abs(at.X) < Throat;

    private static (Cloth, float)? Meet(List<Cloth> covers, Vector3 at, Vector3 way)
    {
        (Cloth, float)? found = null;
        float best = Beyond;
        var from = at - way * Within;
        foreach (var cloth in covers)
        {
            var (a, b, c) = (cloth.Of.Live[cloth.A], cloth.Of.Live[cloth.B], cloth.Of.Live[cloth.C]);
            var (one, two) = (b - a, c - a);
            var side = way.Cross(two);
            float turn = one.Dot(side);
            if (MathF.Abs(turn) < 1e-9f) continue;
            var off = from - a;
            float u = off.Dot(side) / turn;
            if (u is < 0f or > 1f) continue;
            var lean = off.Cross(one);
            float v = way.Dot(lean) / turn;
            if (v < 0f || u + v > 1f) continue;
            float far = two.Dot(lean) / turn - Within;
            if (far < -Within || far >= best) continue;
            (best, found) = (far, (cloth, far));
        }
        return found;
    }

    private static void Tuck(Piece piece, int i, Vector3 to, Cloth cloth, Transform3D[] stands)
    {
        int close = cloth.A;
        foreach (int other in (int[])[cloth.B, cloth.C])
            if (cloth.Of.Live[other].DistanceSquaredTo(to) < cloth.Of.Live[close].DistanceSquaredTo(to)) close = other;
        for (int k = 0; k < Most; ++k) (piece.Bones[i * Most + k], piece.Pulls[i * Most + k]) = (cloth.Of.Bones[close * Most + k], cloth.Of.Pulls[close * Most + k]);
        piece.Points[i] = Stance(piece, i, stands).AffineInverse() * to;
    }

    private static Transform3D Stance(Piece piece, int i, Transform3D[] stands)
    {
        var (x, y, z, o) = (Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        float all = 0f;
        for (int k = 0; k < Most; ++k)
        {
            float pull = piece.Pulls[i * Most + k];
            if (pull <= 0f) continue;
            var stand = stands[piece.Bones[i * Most + k]];
            (x, y, z, o) = (x + stand.Basis.X * pull, y + stand.Basis.Y * pull, z + stand.Basis.Z * pull, o + stand.Origin * pull);
            all += pull;
        }
        return all <= 0f ? Transform3D.Identity : new Transform3D(new Basis(x / all, y / all, z / all), o / all);
    }

    private static Piece Read(ArrayMesh from, int surface, int shift, Transform3D[] stands)
    {
        using var arrays = from.SurfaceGetArrays(surface);
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
        var tones = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
        if (tones.Length == 0) Array.Fill(tones = new Color[points.Length], Colors.White);
        var piece = new Piece
        {
            Name = from.SurfaceGetName(surface), Paint = from.SurfaceGetMaterial(surface), Points = points, Normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array(), Live = new Vector3[points.Length],
            Uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array(), Tones = tones, Index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array(),
            Bones = Array.ConvertAll(bones, b => b + shift), Pulls = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array()
        };
        for (int i = 0; i < points.Length; ++i) piece.Live[i] = Stance(piece, i, stands) * points[i];
        return piece;
    }

    private static void Put(ArrayMesh made, Piece piece, int[] index)
    {
        if (index.Length == 0) return;
        using var mixed = new Godot.Collections.Array();
        mixed.Resize((int)Mesh.ArrayType.Max);
        mixed[(int)Mesh.ArrayType.Vertex] = piece.Points;
        mixed[(int)Mesh.ArrayType.Normal] = piece.Normals;
        mixed[(int)Mesh.ArrayType.TexUV] = piece.Uv;
        mixed[(int)Mesh.ArrayType.Color] = piece.Tones;
        mixed[(int)Mesh.ArrayType.Bones] = piece.Bones;
        mixed[(int)Mesh.ArrayType.Weights] = piece.Pulls;
        mixed[(int)Mesh.ArrayType.Index] = index;
        made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, mixed);
        int last = made.GetSurfaceCount() - 1;
        made.SurfaceSetName(last, piece.Name);
        made.SurfaceSetMaterial(last, piece.Paint);
    }
}
