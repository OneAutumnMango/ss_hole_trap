using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlipSkidHoleTrap
{
    public static class MeshCutter
    {
        /// <summary>A copy of <paramref name="source"/> without the solid, or null when no triangle touches it.</summary>
        /// <param name="toHole">Mesh space to hole space.</param>
        public static Mesh Cut(Mesh source, Matrix4x4 toHole, Vector4[] planes)
        {
            var read = source.isReadable ? source : ReadBack(source);
            try { return CutReadable(read, toHole, planes); }
            finally { if (read != source) Object.Destroy(read); }
        }

        private static Mesh CutReadable(Mesh m, Matrix4x4 toHole, Vector4[] planes)
        {
            var pos = new List<Vector3>(m.vertices);
            var nrm = new List<Vector3>(m.normals);
            var tan = new List<Vector4>(m.tangents);
            var col = new List<Color>(m.colors);
            var uvs = new List<Vector4>[4];
            for (int c = 0; c < uvs.Length; c++) { uvs[c] = new List<Vector4>(); m.GetUVs(c, uvs[c]); }

            var inHole = new Vector3[pos.Count];
            for (int i = 0; i < inHole.Length; i++) inHole[i] = toHole.MultiplyPoint3x4(pos[i]);

            var dist = new float[planes.Length * 3];
            var subs = new List<int[]>();
            bool changed = false;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var src = m.GetTriangles(s);
                var dst = new List<int>(src.Length);
                for (int t = 0; t < src.Length; t += 3)
                {
                    int a = src[t], b = src[t + 1], c = src[t + 2];
                    for (int p = 0; p < planes.Length; p++)
                    {
                        Vector3 n = planes[p];
                        dist[p * 3] = Vector3.Dot(n, inHole[a]) - planes[p].w;
                        dist[p * 3 + 1] = Vector3.Dot(n, inHole[b]) - planes[p].w;
                        dist[p * 3 + 2] = Vector3.Dot(n, inHole[c]) - planes[p].w;
                    }
                    var polys = Clipper.Subtract(dist, planes.Length);
                    if (polys == null) { dst.Add(a); dst.Add(b); dst.Add(c); continue; }
                    changed = true;
                    foreach (var poly in polys)
                    {
                        int first = pos.Count;
                        foreach (var w in poly)
                        {
                            pos.Add(pos[a] * w.A + pos[b] * w.B + pos[c] * w.C);
                            if (nrm.Count > 0) nrm.Add((nrm[a] * w.A + nrm[b] * w.B + nrm[c] * w.C).normalized);
                            if (tan.Count > 0) tan.Add(tan[a] * w.A + tan[b] * w.B + tan[c] * w.C);
                            if (col.Count > 0) col.Add(col[a] * w.A + col[b] * w.B + col[c] * w.C);
                            foreach (var uv in uvs)
                                if (uv.Count > 0) uv.Add(uv[a] * w.A + uv[b] * w.B + uv[c] * w.C);
                        }
                        for (int i = 1; i + 1 < poly.Count; i++) { dst.Add(first); dst.Add(first + i); dst.Add(first + i + 1); }
                    }
                }
                subs.Add(dst.ToArray());
            }
            if (!changed) return null;

            var cut = new Mesh { name = m.name + "_holed" };
            if (pos.Count > 65535) cut.indexFormat = IndexFormat.UInt32;
            cut.SetVertices(pos);
            if (nrm.Count > 0) cut.SetNormals(nrm);
            if (tan.Count > 0) cut.SetTangents(tan);
            if (col.Count > 0) cut.SetColors(col);
            for (int c = 0; c < uvs.Length; c++)
                if (uvs[c].Count > 0) cut.SetUVs(c, uvs[c]);
            cut.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) cut.SetTriangles(subs[s], s);
            cut.RecalculateBounds();
            return cut;
        }

        /// <summary>The game's tile meshes are not readable: copy them back from the GPU (as MapMaker's preview does).</summary>
        public static Mesh ReadBack(Mesh source)
        {
            var copy = new Mesh { name = source.name };
            copy.SetVertexBufferParams(source.vertexCount, source.GetVertexAttributes());
            for (int stream = 0; stream < source.vertexBufferCount; stream++)
                using (var buffer = source.GetVertexBuffer(stream))
                {
                    var data = new byte[buffer.count * buffer.stride];
                    buffer.GetData(data);
                    copy.SetVertexBufferData(data, 0, 0, data.Length, stream);
                }
            using (var buffer = source.GetIndexBuffer())
            {
                copy.SetIndexBufferParams(buffer.count, source.indexFormat);
                if (source.indexFormat == IndexFormat.UInt16)
                {
                    var data = new ushort[buffer.count];
                    buffer.GetData(data);
                    copy.SetIndexBufferData(data, 0, 0, data.Length);
                }
                else
                {
                    var data = new uint[buffer.count];
                    buffer.GetData(data);
                    copy.SetIndexBufferData(data, 0, 0, data.Length);
                }
            }
            copy.subMeshCount = source.subMeshCount;
            for (int s = 0; s < source.subMeshCount; s++) copy.SetSubMesh(s, source.GetSubMesh(s));
            return copy;
        }
    }
}
