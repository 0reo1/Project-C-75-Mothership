// What a Wasp looks like: a Hammerhead, a ninth as long, and slimmer, so that three of them lie one behind the other in a slot of its bay. It is cut
// from the game's own Hammerhead when the game starts: the skin of its nose, body, tail, fins, canards and wings, in its own paint and with its own seams.
// What nobody can see from outside is left out, and from further off a simple one stands in for it: there may be dozens in the air. The outer wings are
// parts of their own, on the Hammerhead's own hinges, longer than its: they are folded up in the bay, and the game's own folding fins spread them.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class WaspModel
    {
        internal const float Long = 1.2f, Wide = 0.29f;
        /// <summary>Of the Hammerhead: across, up, along. And how much longer its outer wings are than that.</summary>
        private static readonly Vector3 Scale = new Vector3(0.1f, 0.128f, 0.133f);
        private const float Reach = 1.35f;
        private static readonly Vector2 Dark = new Vector2(371.5f / 1024f, 743.5f / 1024f);      // on the Hammerhead's picture: burnt metal, in the exhaust
        private const float Coarse = 0.055f;                                    // the corners of the simple one (m)

        private sealed class Piece { public Mesh Fine = null!, Far = null!; public Vector3 At; }
        private static Piece _body = null!, _left = null!, _right = null!;
        private static Material _skin = null!;
        /// <summary>For the log and the tests.</summary>
        internal static string Told = "";

        // ---------- cut from the Hammerhead ----------

        private struct Corner { public Vector3 P, N; public Vector2 Uv; }

        internal static void Cut()
        {
            if (_body != null) return;
            if (Plugin.SelfTestParts.Value.Contains("waspless")) throw new System.NotSupportedException("the self-test wants to see how the others get on without");
            if (GameManager.IsHeadless)                                         // nothing to see, and no graphics card to read the shape back from
            {
                Piece Unseen() { var none = new Mesh { name = "Wasp, unseen", hideFlags = HideFlags.DontUnloadUnusedAsset }; return new Piece { Fine = none, Far = none }; }
                (_body, _left, _right, Told) = (Unseen(), Unseen(), Unseen(), "nobody sees it here");
                return;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var drone = Encyclopedia.Lookup[Plugin.DroneKey].unitPrefab;
            var folding = drone.GetComponentsInChildren<FoldingWing>(true);
            var hinge = new Dictionary<Transform, (Matrix4x4 spread, Vector3 at, int side)>();
            foreach (var f in folding)
            {
                T Get<T>(string field) => (T)AccessTools.Field(typeof(FoldingWing), field).GetValue(f);
                var part = Get<AeroPart>("part"); var anchor = Get<Transform>("anchor");
                if (part == null || anchor == null) continue;
                var at = drone.transform.InverseTransformPoint(anchor.position);
                hinge[part.transform] = (Matrix4x4.Translate(at) * Matrix4x4.Rotate(Quaternion.AngleAxis(Get<float>("maxAngle"), drone.transform.InverseTransformDirection(anchor.forward))) * Matrix4x4.Translate(-at), at, at.x < 0f ? -1 : 1);
            }
            if (hinge.Count != 2) throw new InvalidOperationException($"the Hammerhead has {hinge.Count} folding wings");
            var parts = new Dictionary<int, List<Corner>> { [0] = new List<Corner>(), [-1] = new List<Corner>(), [1] = new List<Corner>() };
            foreach (var r in drone.GetComponentsInChildren<MeshRenderer>(true))
            {
                int k = Array.FindIndex(r.sharedMaterials, m => m != null && m.name.StartsWith(DronePaint.Skin));
                var mesh = k >= 0 ? r.GetComponent<MeshFilter>()?.sharedMesh : null;
                if (mesh == null) continue;
                _skin ??= r.sharedMaterials[k];
                var wing = hinge.Keys.FirstOrDefault(w => r.transform == w || r.transform.IsChildOf(w));
                int side = wing != null ? hinge[wing].side : 0;
                var to = drone.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                if (wing != null) to = hinge[wing].spread * to;
                var turn = to.inverse.transpose;
                var c = MeshCopy.Read(mesh);
                bool mirrored = to.determinant < 0f;
                for (int s = 0; s < c.subs.Count; s++)
                {
                    // what isn't painted (the intake, slots, lamps) is as dark as the exhaust: from there on the same picture, so that one material does
                    bool painted = s == Mathf.Min(k, c.subs.Count - 1); var corners = c.subs[s];
                    for (int n = 0; n + 2 < corners.Length; n += 3)
                        for (int o = 0; o < 3; o++) { int i = corners[n + (mirrored ? 2 - o : o)]; parts[side].Add(new Corner { P = to.MultiplyPoint3x4(c.p[i]), N = turn.MultiplyVector(c.n[i]).normalized, Uv = painted ? c.uv[i] : Dark }); }
                }
            }
            int all = parts.Values.Sum(p => p.Count / 3);
            var seen = Outside(parts.Values.SelectMany(p => p).ToArray());
            int from = 0;
            foreach (int side in new[] { 0, -1, 1 })
            {
                var from_ = parts[side]; var kept = new List<Corner>();
                for (int n = 0; n < from_.Count; n += 3) if (seen[from + n / 3]) { kept.Add(from_[n]); kept.Add(from_[n + 1]); kept.Add(from_[n + 2]); }
                from += from_.Count / 3;
                parts[side] = kept;
            }
            // the middle of its length on the missile's own middle, and its belly line at the height of its axis
            var middle = new Vector3(0f, -0.1f, (parts[0].Min(c => c.P.z) + parts[0].Max(c => c.P.z)) / 2f);
            Piece Make(int side)
            {
                var about = side == 0 ? middle : hinge.Values.First(h => h.side == side).at;
                var small = side == 0 ? Scale : new Vector3(Scale.x * Reach, Scale.y, Scale.z);
                Vector3 Size(Vector3 v) => Vector3.Scale(v - about, small);
                Vector3 Lean(Vector3 v) => new Vector3(v.x / small.x, v.y / small.y, v.z / small.z).normalized;
                var piece = parts[side].Select(c => new Corner { P = Size(c.P), N = Lean(c.N), Uv = c.Uv }).ToList();
                return new Piece { Fine = Fine(piece, $"Wasp {side}"), Far = Far(piece, $"Wasp {side}, from afar"), At = side == 0 ? Vector3.zero : Vector3.Scale(about - middle, Scale) };
            }
            (_body, _left, _right) = (Make(0), Make(-1), Make(1));
            string Many(Func<Piece, Mesh> of) => $"{new[] { _body, _left, _right }.Sum(p => of(p).triangles.Length / 3)}";
            Told = $"{all} triangles of the Hammerhead's skin, {Many(p => p.Fine)} to be seen, {Many(p => p.Far)} from afar; {_body.Fine.bounds.size.x:0.00} x {_body.Fine.bounds.size.y:0.00} x {_body.Fine.bounds.size.z:0.00} m, {2f * (_right.At.x + _right.Fine.bounds.max.x):0.00} m across its wings; {clock.ElapsedMilliseconds} ms";
            Plugin.Log.LogInfo("The Wasp is cut out: " + Told);
        }

        /// <summary>
        /// Which triangles can be seen from anywhere outside: looked at from 98 sides. Many are there twice, one of them turned inwards: that isn't seen.
        /// </summary>
        private static bool[] Outside(Corner[] corners)
        {
            var p = corners.Select(c => c.P).ToArray(); var turned = Enumerable.Range(0, corners.Length / 3).Select(n => corners[n * 3].N + corners[n * 3 + 1].N + corners[n * 3 + 2].N).ToArray();
            var seen = new bool[p.Length / 3];
            var ways = new List<Vector3>();
            for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++) for (int z = -2; z <= 2; z++) if (Mathf.Max(Mathf.Abs(x), Mathf.Max(Mathf.Abs(y), Mathf.Abs(z))) == 2) ways.Add(new Vector3(x, y, z).normalized);
            Parallel.ForEach(ways, way =>
            {
                const float dot = 0.02f;
                Vector3 right = Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.forward : Vector3.up).normalized, up = Vector3.Cross(right, way);
                float left = float.MaxValue, low = float.MaxValue, far = float.MinValue, high = float.MinValue;
                foreach (var v in p) { float a = Vector3.Dot(v, right), b = Vector3.Dot(v, up); left = Mathf.Min(left, a); far = Mathf.Max(far, a); low = Mathf.Min(low, b); high = Mathf.Max(high, b); }
                int w = (int)((far - left) / dot) + 2, h = (int)((high - low) / dot) + 2;
                var depth = new float[w * h]; var who = new int[w * h];
                for (int i = 0; i < depth.Length; i++) (depth[i], who[i]) = (float.MinValue, -1);
                for (int n = 0; n < seen.Length; n++)
                {
                    if (Vector3.Dot(turned[n], way) <= 0f) continue;
                    Vector3 a = p[n * 3], b = p[n * 3 + 1], c = p[n * 3 + 2];
                    float x0 = (Vector3.Dot(a, right) - left) / dot, y0 = (Vector3.Dot(a, up) - low) / dot, x1 = (Vector3.Dot(b, right) - left) / dot, y1 = (Vector3.Dot(b, up) - low) / dot, x2 = (Vector3.Dot(c, right) - left) / dot, y2 = (Vector3.Dot(c, up) - low) / dot;
                    float d = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                    if (Mathf.Abs(d) < 1e-6f) continue;
                    float za = Vector3.Dot(a, way), zb = Vector3.Dot(b, way), zc = Vector3.Dot(c, way);
                    int xa = Mathf.Max((int)Mathf.Min(x0, Mathf.Min(x1, x2)), 0), xb = Mathf.Min((int)Mathf.Max(x0, Mathf.Max(x1, x2)) + 1, w - 1), ya = Mathf.Max((int)Mathf.Min(y0, Mathf.Min(y1, y2)), 0), yb = Mathf.Min((int)Mathf.Max(y0, Mathf.Max(y1, y2)) + 1, h - 1);
                    for (int j = ya; j <= yb; j++)
                        for (int i = xa; i <= xb; i++)
                        {
                            float gx = i + 0.5f, gy = j + 0.5f, v = ((gx - x0) * (y2 - y0) - (x2 - x0) * (gy - y0)) / d, u = ((x1 - x0) * (gy - y0) - (gx - x0) * (y1 - y0)) / d;
                            if (v < -0.01f || u < -0.01f || v + u > 1.01f) continue;
                            float z = za + v * (zb - za) + u * (zc - za);
                            if (z > depth[j * w + i]) (depth[j * w + i], who[j * w + i]) = (z, n);
                        }
                }
                foreach (int n in who) if (n >= 0) seen[n] = true;
            });
            return seen;
        }

        private static Mesh Fine(List<Corner> from, string name)
        {
            var at = new Dictionary<(Vector3, Vector3, Vector2), int>(); var p = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            foreach (var c in from)
            {
                if (!at.TryGetValue((c.P, c.N, c.Uv), out int i)) { at[(c.P, c.N, c.Uv)] = i = p.Count; p.Add(c.P); n.Add(c.N); uv.Add(c.Uv); }
                tris.Add(i);
            }
            return Mesh_(name, p, n, uv, tris);
        }

        /// <summary>The corners drawn together to a few; each triangle in the one colour it has in its middle.</summary>
        private static Mesh Far(List<Corner> from, string name)
        {
            (int, int, int) Cell(Vector3 v) => (Mathf.RoundToInt(v.x / Coarse * 1.6f), Mathf.RoundToInt(v.y / Coarse * 1.6f), Mathf.RoundToInt(v.z / Coarse));
            var sum = new Dictionary<(int, int, int), (Vector3 p, int n)>();
            foreach (var c in from) { var k = Cell(c.P); sum.TryGetValue(k, out var s); sum[k] = (s.p + c.P, s.n + 1); }
            var p = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>(); var had = new HashSet<((int, int, int), (int, int, int), (int, int, int))>();
            for (int i = 0; i + 2 < from.Count; i += 3)
            {
                var cells = new[] { Cell(from[i].P), Cell(from[i + 1].P), Cell(from[i + 2].P) };
                if (cells[0] == cells[1] || cells[1] == cells[2] || cells[0] == cells[2]) continue;
                int first = cells[0].CompareTo(cells[1]) < 0 ? cells[0].CompareTo(cells[2]) < 0 ? 0 : 2 : cells[1].CompareTo(cells[2]) < 0 ? 1 : 2;
                if (!had.Add((cells[first], cells[(first + 1) % 3], cells[(first + 2) % 3]))) continue;
                var corners = cells.Select(k => sum[k].p / sum[k].n).ToArray();
                var normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]).normalized; var middle = (from[i].Uv + from[i + 1].Uv + from[i + 2].Uv) / 3f;
                for (int o = 0; o < 3; o++) { tris.Add(p.Count); p.Add(corners[o]); n.Add(normal); uv.Add(middle); }
            }
            return Mesh_(name, p, n, uv, tris);
        }

        private static Mesh Mesh_(string name, List<Vector3> p, List<Vector3> n, List<Vector2> uv, List<int> tris)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave, indexFormat = p.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(p); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tris, 0);
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        // ---------- put on ----------

        private static Renderer Show(GameObject on, Mesh mesh)
        {
            var f = on.GetComponent<MeshFilter>() ?? on.AddComponent<MeshFilter>(); var r = on.GetComponent<MeshRenderer>() ?? on.AddComponent<MeshRenderer>();
            f.sharedMesh = mesh;
            r.sharedMaterials = new[] { _skin };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return r;
        }

        private static GameObject Child(Transform of, string name) { var g = new GameObject(name) { layer = of.gameObject.layer }; g.transform.SetParent(of, false); return g; }

        /// <summary>Body and wings on that object, whatever was on it before; the wings on their hinges, folded or spread. Returns them, left and right.</summary>
        internal static (Transform left, Transform right) Put(GameObject on, bool folded)
        {
            foreach (var old in on.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToList())
                if (old.gameObject == on) { UnityEngine.Object.DestroyImmediate(on.GetComponent<MeshFilter>()); UnityEngine.Object.DestroyImmediate(old); } else UnityEngine.Object.DestroyImmediate(old.gameObject);
            var near = new List<Renderer> { Show(Child(on.transform, "body"), _body.Fine) }; var far = new List<Renderer> { Show(Child(on.transform, "body from afar"), _body.Far) };
            Transform Wing(Piece w, string name)
            {
                var g = Child(on.transform, name);
                g.transform.localPosition = w.At;
                g.transform.localEulerAngles = folded ? Fold(w == _left) : Vector3.zero;
                near.Add(Show(g, w.Fine)); far.Add(Show(Child(g.transform, name + " from afar"), w.Far));
                return g.transform;
            }
            var wings = (Wing(_left, "wing_L"), Wing(_right, "wing_R"));
            var lod = on.GetComponent<LODGroup>() ?? on.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.06f, near.ToArray()), new LOD(0.0015f, far.ToArray()) });
            lod.localReferencePoint = Vector3.zero; lod.size = Long;
            return wings;
        }
        internal static Vector3 Fold(bool left) => new Vector3(0f, 0f, left ? -90f : 90f);
    }
}
