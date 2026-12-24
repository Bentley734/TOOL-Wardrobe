using System;
using System.Collections.Generic;
using System.Numerics;

namespace Atelier;

// Coincident garment panels sometimes carry slightly different, quantized
// print coordinates. The placement matrix magnifies a few UV steps into
// a visible jump. Run on the preview's copy of UV1 for one primitive.
internal static class SeamAlignment
{
    const float PositionTolerance = 0.00035f; // metres
    const float UvTolerance = 0.00052f;
    const float NormalThreshold = 0.96f;

    internal static int Align(Vector3[] positions, Vector3[] normals, Vector2[] uv1, int[] triangles)
    {
        int n = positions.Length;
        if (n < 2 || normals.Length != n || uv1.Length != n || triangles.Length % 3 != 0)
            return 0;

        // Linked lists of incident corners support checking every triangle
        // around a seam without rescanning the rest of the model.
        var first = new int[n];
        Array.Fill(first, -1);
        var next = new int[triangles.Length];
        for (int corner = 0; corner < triangles.Length; corner++)
        {
            int i = triangles[corner];
            if ((uint)i >= (uint)n) return 0;
            next[corner] = first[i];
            first[i] = corner;
        }

        bool Compatible(int i, int j)
        {
            if (Vector3.DistanceSquared(positions[i], positions[j]) > PositionTolerance * PositionTolerance ||
                Vector2.DistanceSquared(uv1[i], uv1[j]) > UvTolerance * UvTolerance ||
                Vector3.Dot(normals[i], normals[j]) < NormalThreshold)
                return false;

            // A short edge within the actual mesh is not a seam.
            for (int c = first[i]; c >= 0; c = next[c])
            {
                int t = c - c % 3;
                if (triangles[t] == j || triangles[t+1] == j || triangles[t+2] == j) return false;
            }
            return true;
        }

        static double Area(Vector2 a, Vector2 b, Vector2 c) =>
            ((double)b.X - a.X) * (c.Y - a.Y) - ((double)b.Y - a.Y) * (c.X - a.X);

        bool PreservesFaces(int i, Vector2 candidate)
        {
            for (int c = first[i]; c >= 0; c = next[c])
            {
                int t = c - c % 3;
                int j = triangles[t + (c+1)%3], k = triangles[t + (c+2)%3];
                double before = Area(uv1[i], uv1[j], uv1[k]);
                double after = Area(candidate, uv1[j], uv1[k]);
                // Reject degenerate UV triangles, inversions and large distortions.
                if (!(Math.Abs(before) > 1e-13 && Math.Abs(after / before - 1) <= 0.15))
                    return false;
            }
            return true;
        }

        var order = new int[n];
        for (int i = 0; i < n; i++) order[i] = i;
        Array.Sort(order, (i, j) => {
            int delta = positions[i].X.CompareTo(positions[j].X);
            return delta != 0 ? delta : i.CompareTo(j);
        });
        var used = new bool[n];
        var group = new List<int>(8);
        int adjusted = 0;
        for (int a = 0; a < n; a++)
        {
            int i = order[a];
            if (used[i] || first[i] < 0) continue;
            group.Clear();
            group.Add(i);
            bool differs = false;
            for (int b = a + 1; b < n; b++)
            {
                int j = order[b];
                if (positions[j].X - positions[i].X > PositionTolerance) break;
                if (used[j] || first[j] < 0) continue;
                // Test every pair so a chain of close vertices cannot bridge
                // unrelated UV islands or contain both ends of an edge.
                bool fits = true;
                foreach (int k in group)
                    if (!Compatible(k, j)) { fits = false; break; }
                if (!fits) continue;
                group.Add(j);
                differs |= uv1[j] != uv1[i];
            }
            if (group.Count < 2) continue;
            foreach (int k in group) used[k] = true;
            if (!differs) continue;
            double sumX = 0, sumY = 0;
            foreach (int k in group) { sumX += uv1[k].X; sumY += uv1[k].Y; }
            var average = new Vector2((float)(sumX / group.Count), (float)(sumY / group.Count));
            bool safe = true;
            foreach (int k in group)
                if (!PreservesFaces(k, average)) { safe = false; break; }
            if (!safe) continue;
            foreach (int k in group) uv1[k] = average;
            adjusted++;
        }
        return adjusted;
    }
}
