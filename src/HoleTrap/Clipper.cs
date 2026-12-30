using System.Collections.Generic;

namespace SlipSkidHoleTrap
{
    /// <summary>
    /// Removes a convex solid from a triangle. The solid is a set of planes; a point is inside when its signed
    /// distance to every plane is negative. Points are barycentric weights of the source triangle, so the caller
    /// can blend any vertex attribute with them.
    /// </summary>
    public static class Clipper
    {
        public struct Bary
        {
            public float A, B, C;
            public Bary(float a, float b, float c) { A = a; B = b; C = c; }
        }

        /// <param name="dist">dist[plane * 3 + corner]: signed distance of each triangle corner to each plane.</param>
        /// <returns>Null when the triangle is wholly outside (keep it as is); else the convex polygons left over.</returns>
        public static List<List<Bary>> Subtract(float[] dist, int planes)
        {
            for (int p = 0; p < planes; p++)
                if (dist[p * 3] >= 0 && dist[p * 3 + 1] >= 0 && dist[p * 3 + 2] >= 0) return null;

            var result = new List<List<Bary>>();
            var rest = new List<Bary> { new Bary(1, 0, 0), new Bary(0, 1, 0), new Bary(0, 0, 1) };
            for (int p = 0; p < planes && rest.Count >= 3; p++)
            {
                var inside = new List<Bary>();
                var outside = new List<Bary>();
                for (int i = 0; i < rest.Count; i++)
                {
                    Bary a = rest[i], b = rest[(i + 1) % rest.Count];
                    float da = At(dist, p, a), db = At(dist, p, b);
                    (da < 0 ? inside : outside).Add(a);
                    if ((da < 0) != (db < 0))
                    {
                        float t = da / (da - db);
                        var m = new Bary(a.A + (b.A - a.A) * t, a.B + (b.B - a.B) * t, a.C + (b.C - a.C) * t);
                        inside.Add(m);
                        outside.Add(m);
                    }
                }
                if (outside.Count >= 3) result.Add(outside);
                rest = inside;
            }
            // Nothing of the triangle was inside every plane: keep it whole instead of in slivers.
            return rest.Count < 3 ? null : result;
        }

        private static float At(float[] dist, int p, Bary w) => dist[p * 3] * w.A + dist[p * 3 + 1] * w.B + dist[p * 3 + 2] * w.C;
    }
}
