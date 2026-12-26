// The pylon: the Alkyon AB-4 bomber's own wing pylon, sized for the pod and painted from the Mercator's wing. Its mesh is
// copied (from the GPU: the game keeps no copy that can be read) and given texture coordinates that continue the wing's
// underside beside it, so it wears the wing's paint in every livery.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace MercatorStealthPods
{
    internal static class Pylon
    {
        /// <summary>In the pod's frame (metres; the right wing's pod at <paramref name="at"/> in the Mercator's frame).</summary>
        internal static GameObject Make(GameObject mercator, Transform wing, Vector3 at, float top, float bottom, float front, float back, float width, out string note)
        {
            if (GameManager.IsHeadless)                                         // nothing to see, and no graphics card to read the shape back from
            {
                var bare = new GameObject("Pylon", typeof(MeshFilter), typeof(MeshRenderer)) { layer = PhysicsLayers.CockpitAndExternal };
                bare.transform.SetParent(Shelf(), false);
                note = "without a screen, so without paint";
                return bare;
            }
            var bomber = Encyclopedia.Lookup.TryGetValue("FastBomber1", out var d) && d.unitPrefab != null ? d.unitPrefab : throw new InvalidOperationException("the Alkyon AB-4 wasn't found");
            var filter = bomber.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh != null && f.sharedMesh.name.StartsWith("fastBomber1_wingPylon")) ?? throw new InvalidOperationException("the AB-4 has no wing pylon");
            var shape = MeshCopy.Read(filter.sharedMesh);
            var skin = wing.GetComponent<MeshRenderer>();
            var wingMesh = MeshCopy.Read(wing.GetComponent<MeshFilter>().sharedMesh);

            // the pylon's mesh frame has its length along z and its height along y, as the aircraft's
            var b = new Bounds(shape.p[0], Vector3.zero);
            foreach (var v in shape.p) b.Encapsulate(v);
            var scale = new Vector3(width / b.size.x, (top - bottom) / b.size.y, (front - back) / b.size.z);
            var centre = new Vector3(0f, (top + bottom) / 2f, (front + back) / 2f);
            var points = shape.p.Select(v => centre + Vector3.Scale(v - b.center, scale)).ToArray();

            // the wing's paint: how its texture runs over the underside beside the pylon (from the triangle under mid chord)
            var toMercator = mercator.transform.worldToLocalMatrix * wing.localToWorldMatrix;
            var w = wingMesh.p.Select(v => toMercator.MultiplyPoint3x4(v)).ToArray();
            var spot = new Vector2(at.x + 0.9f, at.z - 0.9f);
            int[]? tri = null; float low = float.MaxValue;
            for (int i = 0; i + 2 < wingMesh.skin.Length; i += 3)
            {
                Vector3 a = w[wingMesh.skin[i]], c = w[wingMesh.skin[i + 1]], e = w[wingMesh.skin[i + 2]];
                if (!Inside(spot, a, c, e, out float y) || y >= low) continue;
                low = y; tri = new[] { wingMesh.skin[i], wingMesh.skin[i + 1], wingMesh.skin[i + 2] };
            }
            if (tri == null) throw new InvalidOperationException("the wing's underside wasn't found over the pod");
            Vector3 A = w[tri[0]], B = w[tri[1]], C = w[tri[2]];
            Vector2 ua = wingMesh.uv[tri[0]], ub = wingMesh.uv[tri[1]], uc = wingMesh.uv[tri[2]];
            // uv = u0 + dx * du/dx + dz * du/dz
            float det = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z);
            Vector2 dx = ((ub - ua) * (C.z - A.z) - (uc - ua) * (B.z - A.z)) / det, dz = ((uc - ua) * (B.x - A.x) - (ub - ua) * (C.x - A.x)) / det;
            Vector2 u0 = ua + dx * (spot.x - A.x) + dz * (spot.y - A.z);
            const float patch = 0.4f;                                                         // a small patch of plain paint
            var uv = points.Select(v => u0 + patch * (dx * (v.x + Mathf.Sign(v.x) * (top - v.y)) + dz * v.z)).ToArray();

            var mesh = new Mesh { name = "Mercator pod pylon", hideFlags = HideFlags.DontUnloadUnusedAsset };
            var tris = shape.tris.ToList();
            Close(ref points, ref uv, tris);
            mesh.vertices = points;
            mesh.uv = uv;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            var go = new GameObject("Pylon") { layer = PhysicsLayers.CockpitAndExternal };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = skin.sharedMaterials[0];
            go.transform.SetParent(Shelf(), false);
            note = $"pylon from {filter.sharedMesh.name}, {width:0.00} x {top - bottom:0.00} x {front - back:0.00} m, painted from {skin.name} ({skin.sharedMaterials[0].name}), whose underside is {low - at.y:0.00} m over the pod's origin";
            return go;
        }

        /// <summary>The bomber's pylon is open where its wing covers it. The outer pod's stands out ahead of the wing: one could look into it from above.</summary>
        private static void Close(ref Vector3[] points, ref Vector2[] uv, List<int> tris)
        {
            // the edges that only one triangle has, by place: the same corner may be there several times
            var place = new Dictionary<Vector3Int, int>();
            var at = points.Select((p, i) => { var k = Vector3Int.RoundToInt(p * 2000f); if (!place.TryGetValue(k, out int first)) place[k] = first = i; return first; }).ToArray();
            var edges = new Dictionary<(int, int), int>();
            for (int i = 0; i < tris.Count; i += 3)
                for (int k = 0; k < 3; k++) { var e = (at[tris[i + k]], at[tris[i + (k + 1) % 3]]); edges[e] = edges.TryGetValue(e, out int n) ? n + 1 : 1; }
            var open = edges.Keys.Where(e => e.Item1 != e.Item2 && !edges.ContainsKey((e.Item2, e.Item1))).ToList();
            if (open.Count < 3) return;
            var p2 = points.ToList(); var uv2 = uv.ToList();
            int Add(Vector3 p, Vector2 t) { p2.Add(p); uv2.Add(t); return p2.Count - 1; }
            Vector3 mid = Vector3.zero; Vector2 midUv = Vector2.zero;
            foreach (var (a, _) in open) { mid += points[a] / open.Count; midUv += uv[a] / open.Count; }
            int centre = Add(mid, midUv);
            var own = new Dictionary<int, int>();                                              // corners of its own: a hard edge
            int Own(int i, Vector3[] p, Vector2[] t) => own.TryGetValue(i, out int k) ? k : own[i] = Add(p[i], t[i]);
            foreach (var (a, b) in open) tris.AddRange(new[] { Own(b, points, uv), Own(a, points, uv), centre });
            (points, uv) = (p2.ToArray(), uv2.ToArray());
        }

        private static Transform Shelf()
        {
            var g = new GameObject("MercatorStealthPods pylon") { hideFlags = HideFlags.HideAndDontSave };
            g.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(g);
            return g.transform;
        }

        private static bool Inside(Vector2 p, Vector3 a, Vector3 b, Vector3 c, out float y)
        {
            y = 0f;
            float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(den) < 1e-6f) return false;
            float u = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.y - c.z)) / den, v = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.y - c.z)) / den, t = 1f - u - v;
            if (u < 0f || v < 0f || t < 0f) return false;
            y = u * a.y + v * b.y + t * c.y;
            return true;
        }
    }

    /// <summary>A mesh's vertices, texture coordinates and triangles, from the CPU copy or read back from the GPU.</summary>
    internal sealed class MeshCopy
    {
        internal Vector3[] p = null!, n = null!;
        internal Vector2[] uv = null!;
        /// <summary>The second texture coordinates and the vertex colours, if the mesh has them.</summary>
        internal Vector2[]? uv2;
        internal Color[]? colours;
        internal readonly List<int[]> subs = new List<int[]>();
        /// <summary>All triangles, and those of the first submesh (the painted skin).</summary>
        internal int[] tris = null!, skin = null!;

        internal static MeshCopy Read(Mesh src)
        {
            int n = src.vertexCount;
            var c = new MeshCopy { p = new Vector3[n], n = new Vector3[n], uv = new Vector2[n] };
            if (src.isReadable)
            {
                c = new MeshCopy { p = src.vertices, n = src.normals.Length == n ? src.normals : new Vector3[n], uv = src.uv.Length == n ? src.uv : new Vector2[n], tris = src.triangles, skin = src.GetTriangles(0) };
                if (src.uv2.Length == n) c.uv2 = src.uv2;
                if (src.colors.Length == n) c.colours = src.colors;
                for (int s = 0; s < src.subMeshCount; s++) c.subs.Add(src.GetTriangles(s));
                return c;
            }
            var streams = new Dictionary<int, (byte[] data, int stride)>();
            void Attribute(VertexAttribute a, Action<int, Vector4> set)
            {
                if (!src.HasVertexAttribute(a)) return;
                int s = src.GetVertexAttributeStream(a), offset = src.GetVertexAttributeOffset(a), dim = src.GetVertexAttributeDimension(a);
                var format = src.GetVertexAttributeFormat(a);
                if (!streams.TryGetValue(s, out var have))
                {
                    using var buffer = src.GetVertexBuffer(s);
                    var bytes = new byte[buffer.count * buffer.stride];
                    buffer.GetData(bytes);
                    streams[s] = have = (bytes, buffer.stride);
                }
                for (int i = 0; i < n; i++)
                {
                    var v = Vector4.zero;
                    for (int k = 0; k < dim && k < 4; k++) v[k] = Component(have.data, i * have.stride + offset, format, k);
                    set(i, v);
                }
            }
            Attribute(VertexAttribute.Position, (i, v) => c.p[i] = v);
            Attribute(VertexAttribute.Normal, (i, v) => c.n[i] = v);
            Attribute(VertexAttribute.TexCoord0, (i, v) => c.uv[i] = v);
            if (src.HasVertexAttribute(VertexAttribute.TexCoord1)) { var second = c.uv2 = new Vector2[n]; Attribute(VertexAttribute.TexCoord1, (i, v) => second[i] = v); }
            if (src.HasVertexAttribute(VertexAttribute.Color)) { var paint = c.colours = new Color[n]; Attribute(VertexAttribute.Color, (i, v) => paint[i] = v); }
            var check = new Bounds(c.p[0], Vector3.zero);
            foreach (var v in c.p) check.Encapsulate(v);
            if ((check.size - src.bounds.size).magnitude > 0.01f) throw new InvalidOperationException($"the copy of {src.name} doesn't match the mesh");
            using var ib = src.GetIndexBuffer();
            int size = ib.stride;
            var raw = new byte[ib.count * size];
            ib.GetData(raw);
            var all = new List<int>();
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var d = src.GetSubMesh(s);
                int first = all.Count;
                if (d.topology == MeshTopology.Triangles)
                    for (int k = d.indexStart; k < d.indexStart + d.indexCount; k++)
                        all.Add((size == 2 ? BitConverter.ToUInt16(raw, k * 2) : BitConverter.ToInt32(raw, k * 4)) + d.baseVertex);
                c.subs.Add(all.GetRange(first, all.Count - first).ToArray());
                if (s == 0) c.skin = c.subs[0];
            }
            c.tris = all.ToArray();
            return c;
        }

        private static float Component(byte[] b, int o, VertexAttributeFormat f, int k)
        {
            switch (f)
            {
                case VertexAttributeFormat.Float32: return BitConverter.ToSingle(b, o + k * 4);
                case VertexAttributeFormat.Float16: return Mathf.HalfToFloat(BitConverter.ToUInt16(b, o + k * 2));
                case VertexAttributeFormat.UNorm8: return b[o + k] / 255f;
                case VertexAttributeFormat.SNorm8: return Mathf.Max((sbyte)b[o + k] / 127f, -1f);
                case VertexAttributeFormat.UNorm16: return BitConverter.ToUInt16(b, o + k * 2) / 65535f;
                case VertexAttributeFormat.SNorm16: return Mathf.Max(BitConverter.ToInt16(b, o + k * 2) / 32767f, -1f);
                default: throw new NotSupportedException($"vertex format {f}");
            }
        }
    }
}
