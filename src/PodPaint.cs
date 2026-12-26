// The pods' surface. The pod's faces are laid out flat in a texture of its own (Paintwork.Lay), with seams, hatches and wear drawn
// for it (tools/pod_skin.py), and the paint comes from the Mercator it hangs on: whatever livery that wears, the game's own, a
// workshop one or one made after this mod (Paintwork.cs has how).
//
// Which livery that is, is read off the pylon: the game puts the livery on it as on the wing. Its picture is fetched from the
// graphics card, the rest is done beside the game, so that nothing stutters; a moment later the pods wear it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace MercatorStealthPods
{
    /// <summary>Pictures that came in the plugin.</summary>
    internal static class Picture
    {
        internal static Color32[] Read(string name, out int width, out int height)
        {
            using var s = typeof(Picture).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(name + " isn't in the plugin");
            using var m = new MemoryStream();
            s.CopyTo(m);
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!t.LoadImage(m.ToArray(), false)) throw new InvalidOperationException(name + " can't be read");
            (width, height) = (t.width, t.height);
            var px = t.GetPixels32();
            UnityEngine.Object.Destroy(t);
            return px;
        }

        internal static Texture2D Make(string name, Color32[] px, int width, int height, bool linear, TextureWrapMode wrap = TextureWrapMode.Clamp)
        {
            var t = new Texture2D(width, height, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = wrap, anisoLevel = 8, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels32(px);
            t.Apply(true, false);
            t.Compress(true);
            t.Apply(false, true);
            return t;
        }

        /// <summary>Each pixel anew, on all processors.</summary>
        internal static Color32[] Map(Color32[] px, Func<Color32, Color32> f)
        {
            var to = new Color32[px.Length];
            Parallel.For(0, 64, k => { for (int i = (int)((long)px.Length * k / 64), end = (int)((long)px.Length * (k + 1) / 64); i < end; i++) to[i] = f(px[i]); });
            return to;
        }

        /// <summary>As the game's shaders want a normal: x in alpha, y in green.</summary>
        internal static Color32 Normal(Color32 c) => new Color32(255, c.g, 255, c.r);
    }

    /// <summary>The pod's meshes laid out anew, and its material; the same for every pod until it wears a livery.</summary>
    internal static class PodSkin
    {
        internal static readonly int Livery = Shader.PropertyToID("_Livery"), Gloss = Shader.PropertyToID("_Glossiness");
        internal static Material? Skin;
        internal static byte[] Light = new byte[0];
        internal static Task<(float[] points, Paintwork.Unwrapped[] nacelles)>? Laid;
        private static readonly Dictionary<Mesh, Mesh> Meshes = new Dictionary<Mesh, Mesh>();

        /// <summary>The nacelles on each side of the aircraft, the outer one first: left, right.</summary>
        internal static readonly string[] Nacelles = { "engine1", "engine2", "engine4", "engine3" };

        /// <summary>
        /// Lays the pod's painted faces out in the new texture, in the frame of <paramref name="mount"/>. Every pod made after the first
        /// shares its meshes.
        /// </summary>
        internal static MeshRenderer[] Dress(GameObject mercator, Transform mount, GameObject pod)
        {
            if (GameManager.IsHeadless) return new MeshRenderer[0];
            var painted = pod.GetComponentsInChildren<MeshRenderer>(true).Where(r => Slot(r) >= 0 && r.GetComponent<MeshFilter>()?.sharedMesh != null).ToArray();
            if (painted.Length == 0) throw new InvalidOperationException("the pod has no painted skin");
            if (Skin == null)
            {
                var shape = new List<float>();
                foreach (var r in painted) Lay(r, mount, shape);
                Skin = Make(painted[0].sharedMaterials[Slot(painted[0])]);
                var skins = Nacelles.Select(n => Nacelle(mercator, n)).ToArray();
                var p = shape.ToArray();
                Laid = Task.Run(() => (Paintwork.Points(p), skins.Select(s => Paintwork.Unwrap(s.p, s.uv)).ToArray()));
            }
            foreach (var r in painted)
            {
                var f = r.GetComponent<MeshFilter>();
                f.sharedMesh = Meshes[f.sharedMesh];
                Put(r, Skin);
            }
            return painted;
        }

        /// <summary>Which of a renderer's materials takes liveries; -1: none.</summary>
        internal static int Slot(MeshRenderer r) => Array.FindIndex(r.sharedMaterials, m => m != null && m.HasProperty(Livery));

        internal static void Put(MeshRenderer r, Material skin)
        {
            int k = Slot(r);
            if (k < 0) return;
            var all = r.sharedMaterials;
            all[k] = skin;
            r.sharedMaterials = all;
        }

        private static void Lay(MeshRenderer r, Transform mount, List<float> shape)
        {
            var src = r.GetComponent<MeshFilter>().sharedMesh;
            if (Meshes.ContainsKey(src)) return;
            var c = MeshCopy.Read(src);
            var to = mount.worldToLocalMatrix * r.transform.localToWorldMatrix;
            int painted = Slot(r);
            var p = c.p.Select(v => to.MultiplyPoint3x4(v)).ToArray();
            List<Vector3> points = new List<Vector3>(c.p), normals = new List<Vector3>(c.n);
            List<Vector2> uv = new List<Vector2>(c.uv), uv2 = c.uv2 == null ? new List<Vector2>() : new List<Vector2>(c.uv2);
            var colours = c.colours == null ? new List<Color>() : new List<Color>(c.colours);
            var made = new Dictionary<(int, int), int>();
            var skin = c.subs[painted];
            for (int i = 0; i + 2 < skin.Length; i += 3)
            {
                Vector3 a = p[skin[i]], b = p[skin[i + 1]], d = p[skin[i + 2]], n = Vector3.Cross(b - a, d - a).normalized;
                int side = Paintwork.Side(n.x, n.y, n.z);
                for (int k = 0; k < 3; k++)
                {
                    int v = skin[i + k];
                    shape.Add(p[v].x); shape.Add(p[v].y); shape.Add(p[v].z);
                    if (!made.TryGetValue((v, side), out int at))
                    {
                        made[(v, side)] = at = points.Count;
                        Paintwork.Lay(side, p[v].x, p[v].y, p[v].z, out float tu, out float tv);
                        points.Add(c.p[v]); normals.Add(c.n[v]); uv.Add(new Vector2(tu, tv));
                        if (c.uv2 != null) uv2.Add(c.uv2[v]);
                        if (c.colours != null) colours.Add(c.colours[v]);
                    }
                    skin[i + k] = at;
                }
            }
            var mesh = new Mesh { name = src.name, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetUVs(0, uv);
            if (c.uv2 != null) mesh.SetUVs(1, uv2);
            if (c.colours != null) mesh.SetColors(colours);
            mesh.subMeshCount = c.subs.Count;
            for (int s = 0; s < c.subs.Count; s++) mesh.SetTriangles(c.subs[s], s);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            Meshes[src] = mesh;
        }

        private static Material Make(Material from)
        {
            var n = Picture.Read("pod_normal.png", out int w, out int h);
            var s = Picture.Read("pod_surface.jpg", out int w2, out int h2);
            if (w != Paintwork.Drawn || h != w || w2 != w || h2 != w) throw new InvalidOperationException("the pod's pictures aren't the size they should be");
            var m = new Material(from) { name = "Mercator pod skin", hideFlags = HideFlags.HideAndDontSave };
            m.SetTexture("_Normal", Picture.Make("Mercator pod normal", Picture.Map(n, Picture.Normal), w, h, true));
            m.SetTexture("_AO", Picture.Make("Mercator pod shade", Picture.Map(n, c => new Color32(c.b, c.b, c.b, 255)), w, h, true));
            m.SetTexture("_Metallic", Picture.Make("Mercator pod metal", Picture.Map(s, c => new Color32(c.g, c.g, c.g, c.b)), w, h, true));
            // how light the paint is, half as fine: as the paint itself is laid on
            const int size = Paintwork.Size;
            Light = new byte[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++) { int i = y * 2 * w + x * 2; Light[y * size + x] = (byte)((s[i].r + s[i + 1].r + s[i + w].r + s[i + w + 1].r + 2) / 4); }
            var plain = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "Mercator pod primer", hideFlags = HideFlags.HideAndDontSave };
            plain.SetPixels32(Enumerable.Repeat(new Color32(98, 101, 96, 255), 16).ToArray());
            plain.Apply();
            m.SetTexture("_Livery", plain); m.SetTexture("_Basecolor", plain);
            return m;
        }

        /// <summary>The painted skin of one engine's nacelle, in the Mercator's frame: triangles and where they are in its texture.</summary>
        private static (float[] p, float[] uv) Nacelle(GameObject mercator, string name)
        {
            List<float> p = new List<float>(), uv = new List<float>();
            foreach (var r in mercator.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name != name && r.name != name + "_aft") continue;
                var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                int k = Slot(r);
                if (mesh == null || k < 0) continue;
                var c = MeshCopy.Read(mesh);
                var to = mercator.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                foreach (int i in c.subs[k]) { var v = to.MultiplyPoint3x4(c.p[i]); p.Add(v.x); p.Add(v.y); p.Add(v.z); uv.Add(c.uv[i].x); uv.Add(c.uv[i].y); }
            }
            if (p.Count == 0) throw new InvalidOperationException($"the Mercator has no nacelle {name}");
            return (p.ToArray(), uv.ToArray());
        }
    }

    /// <summary>On every pod: keeps it in the paint of the aircraft it hangs on.</summary>
    internal sealed class PodPaint : MonoBehaviour
    {
        public MeshRenderer Pylon = null!;
        public MeshRenderer[] Skins = new MeshRenderer[0];
        /// <summary>Which of the four pods this is: no two have the same piece of the camouflage.</summary>
        internal int Place;

        private Material? _mine;
        private Texture? _livery;
        private float _gloss = -1f;
        private PaintShop.Pod? _wears;

        /// <summary>The livery this pod has on (the self-test compares), and its paint.</summary>
        internal Texture? Wears => _livery;
        internal Material? Mine => _mine;

        private void LateUpdate()
        {
            if (_wears != null) _wears.Seen = Time.unscaledTime;
            var from = Pylon != null ? Pylon.sharedMaterial : null;
            if (from == null || PodSkin.Skin == null) return;
            var livery = from.GetTexture(PodSkin.Livery);
            float gloss = from.GetFloat(PodSkin.Gloss);
            if (livery == null || (livery == _livery && gloss == _gloss)) return;
            var pod = PaintShop.Order(livery, Place);
            if (pod?.Paint == null) return;                                      // not dry yet
            if (_mine == null)
            {
                _mine = new Material(PodSkin.Skin) { name = "Mercator pod skin (livery)", hideFlags = HideFlags.HideAndDontSave };
                foreach (var r in Skins) if (r != null) PodSkin.Put(r, _mine);
            }
            _mine.SetTexture(PodSkin.Livery, pod.Paint);
            _mine.SetTexture("_Basecolor", pod.Paint);
            _mine.SetFloat(PodSkin.Gloss, gloss);
            (_livery, _gloss, _wears) = (livery, gloss, pod);
        }

        private void OnDestroy() { if (_mine != null) Destroy(_mine); }
    }

    /// <summary>Paints pods: one picture for each livery and place, kept for the next pod there.</summary>
    internal sealed class PaintShop : MonoBehaviour
    {
        internal sealed class Pod { public Texture2D? Paint; public byte[]? Tones; public float Seen; internal Task<byte[]>? Work; }

        private sealed class Job
        {
            public Texture Livery = null!; public string Name = ""; public float Since;
            public bool Fetched, Failed;
            public Task<(Paintwork.Cloth[] cloths, List<Paintwork.Coat> coats)>? Cloths;
            public readonly Pod?[] Pods = new Pod?[DronePaint.Place + 1];
        }

        private const int Fetch = 2048;
        /// <summary>How light the drones' paint is, in so many fields across and up.</summary>
        internal const int Coarse = 64;
        private static byte[] Lightness(byte[] px)
        {
            var tones = new byte[Coarse * Coarse];
            int step = Paintwork.Size / Coarse, every = Math.Max(1, step / 8);
            for (int f = 0; f < tones.Length; f++)
            {
                float sum = 0f; int n = 0;
                for (int y = every / 2; y < step; y += every) for (int x = every / 2; x < step; x += every, n++) { int i = ((f / Coarse * step + y) * Paintwork.Size + f % Coarse * step + x) * 4; sum += px[i] * 0.3f + px[i + 1] * 0.59f + px[i + 2] * 0.11f; }
                tones[f] = (byte)(sum / n);
            }
            return tones;
        }
        /// <summary>So many liveries are kept, and one that nobody wears so long goes (s). (The self-test has less patience.)</summary>
        internal static int Keep = 4;
        internal static float Unworn = 60f;
        internal const string Ours = "Mercator pod ";
        /// <summary>For the tests: how often somebody came with our own paint for a livery. Must stay 0.</summary>
        internal static int Refused { get; private set; }
        private float _clear;
        private static readonly List<Job> Jobs = new List<Job>();
        /// <summary>What was painted and how long it took (the self-test tells).</summary>
        internal static event Action<string>? Done;

        /// <summary>A pod's paint for a livery; it is started if it isn't there yet, and has no picture until it is done.</summary>
        internal static Pod? Order(Texture livery, int place)
        {
            if (livery.name.StartsWith(Ours)) { Refused++; return null; }        // never a paint made of our own paint, again and again
            var job = Jobs.FirstOrDefault(j => ReferenceEquals(j.Livery, livery));
            if (job == null)
            {
                job = new Job { Livery = livery, Name = livery.name, Since = Time.realtimeSinceStartup };
                Jobs.Add(job);
                try { Fetch_(job); } catch (Exception e) { Give(job, e); }
            }
            if (job.Failed) return null;
            var pod = job.Pods[place] ??= new Pod();
            pod.Seen = Time.unscaledTime;
            return pod;
        }

        private static void Give(Job job, Exception e)
        {
            job.Failed = true;
            Plugin.Log.LogWarning($"The pods can't wear \"{job.Name}\": {e}");
        }

        /// <summary>The livery's picture from the graphics card, no larger than needed.</summary>
        private static void Fetch_(Job job)
        {
            int size = Mathf.Min(Fetch, Mathf.Max(job.Livery.width, 256));
            var rt = RenderTexture.GetTemporary(size, size, 0, GraphicsFormat.R8G8B8A8_SRGB);
            Graphics.Blit(job.Livery, rt);
            AsyncGPUReadback.Request(rt, 0, GraphicsFormat.R8G8B8A8_SRGB, got =>
            {
                RenderTexture.ReleaseTemporary(rt);
                if (got.hasError) { Give(job, new InvalidOperationException("its picture couldn't be read")); return; }
                var px = got.GetData<byte>().ToArray();
                job.Fetched = true;
                job.Cloths = Task.Run(async () =>
                {
                    var (_, nacelles) = await PodSkin.Laid!;
                    var cloths = nacelles.Select(n => Paintwork.Cut(n, px, size, size)).ToArray();
                    var coats = Paintwork.Coats(cloths);
                    var clean = cloths.Select(c => Paintwork.Clean(c, coats)).ToArray();
                    for (int k = 0; k < clean.Length; k++) DronePaint.Dump?.Invoke($"{job.Name}_{coats.Count}_{k}", clean[k].C);
                    return (clean, coats);
                });
            });
        }

        private void Update()
        {
            for (int k = 0; k < Jobs.Count; k++)
            {
                var job = Jobs[k];
                if (job.Failed || job.Cloths == null || !job.Cloths.IsCompleted) continue;
                if (job.Cloths.IsFaulted) { Give(job, job.Cloths.Exception!.InnerException ?? job.Cloths.Exception); continue; }
                for (int place = 0; place < job.Pods.Length; place++)
                {
                    var pod = job.Pods[place];
                    if (pod == null || pod.Paint != null) continue;
                    if (pod.Work == null)
                    {
                        if (place == DronePaint.Place)
                        {
                            if (!(DronePaint.Shape is { } shape)) continue;        // not laid out yet
                            var (four, paints4) = job.Cloths.Result;
                            byte[] light = DronePaint.Light, bare = DronePaint.Bare;
                            pod.Work = Task.Run(() => { var px = DroneCut.Paint(shape, light, bare, four, paints4); pod.Tones = Lightness(px); return px; });
                            continue;
                        }
                        // left tip, right tip, left inner, right inner: each from the engines on its side, the nearer one first
                        int side = place % 2 * 2, near = place / 2, seed = place;
                        var (cloths, coats) = job.Cloths.Result;
                        var points = PodSkin.Laid!.Result.points;
                        pod.Work = Task.Run(() => Paintwork.Paint(points, PodSkin.Light, cloths[side + near], cloths[side + 1 - near], seed, coats.Count == 0));
                        continue;
                    }
                    if (!pod.Work.IsCompleted) continue;
                    if (pod.Work.IsFaulted) { Give(job, pod.Work.Exception!.InnerException ?? pod.Work.Exception); break; }
                    var t = new Texture2D(Paintwork.Size, Paintwork.Size, TextureFormat.RGBA32, true, false) { name = $"{Ours}{place}: {job.Name}", wrapMode = TextureWrapMode.Clamp, anisoLevel = 8, hideFlags = HideFlags.HideAndDontSave };
                    t.SetPixelData(pod.Work.Result, 0);
                    t.Apply(true, true);
                    pod.Paint = t;
                    pod.Work = null;
                    var paints = job.Cloths.Result.coats;
                    Done?.Invoke($"pod {place} painted for \"{job.Name}\" {(Time.realtimeSinceStartup - job.Since) * 1000f:0} ms after the livery was put on: {(paints.Count == 0 ? "not a few paints, taken as it is" : string.Join(", ", paints.Select(p => $"#{(int)(p.Red * 255f):x2}{(int)(p.Green * 255f):x2}{(int)(p.Blue * 255f):x2} {p.Share * 100f:0}%")))}");
                    return;                                                      // one a frame
                }
            }
            if (Time.unscaledTime < _clear) return;
            _clear = Time.unscaledTime + 5f;
            if (Jobs.Count > Keep || Jobs.Any(j => j.Livery == null)) Clear();
        }

        /// <summary>Liveries nothing has worn for a minute, the longest first (a minute: a pod that broke away may still be falling).</summary>
        private static void Clear()
        {
            var old = Jobs.Where(j => (j.Failed || j.Cloths != null && j.Cloths.IsCompleted) && j.Pods.All(p => p == null || p.Work == null && Time.unscaledTime - p.Seen > Unworn)).OrderBy(j => j.Pods.Max(p => p?.Seen ?? 0f)).FirstOrDefault();
            if (old == null) return;
            foreach (var p in old.Pods) if (p?.Paint != null) Destroy(p.Paint);
            Jobs.Remove(old);
        }
    }
}
