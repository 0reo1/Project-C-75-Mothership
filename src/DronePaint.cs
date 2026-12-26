// The Hammerheads of a Mercator wear its livery, as its pods do: out there, in the pods and in the bays. The paint is the same cloth
// from the Mercator's engine nacelles (Paintwork.cs), one piece of it over the whole upper side and what is under the nacelles below
// (DroneCut.cs), in the drone's own texture, and made lighter and darker by what is drawn there: seams, hatches, wear. Which livery the Mercator wears is read off its wing. A drone gets
// the paint of the Mercator it comes out of, and keeps it. One picture for each livery, for all of its drones.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace MercatorStealthPods
{
    internal sealed class DronePaint : MonoBehaviour
    {
        internal const int Place = 4;                                           // after the four pods', in the paint shop
        internal const string Skin = "UCAV1_skin";

        /// <summary>The drone laid flat in its own texture (DroneCut.cs); null until that is worked out.</summary>
        internal static DroneCut.Skin? Shape => _shape != null && _light != null && _bare != null && _shape.IsCompleted && !_shape.IsFaulted ? _shape.Result : null;
        internal static byte[] Light => _light!;
        /// <summary>Its own colours, and how much of each pixel is bare metal: the exhaust, the lamps. No paint goes there.</summary>
        internal static byte[] Bare => _bare!;
        private static Task<DroneCut.Skin>? _shape;
        private static byte[]? _light, _bare;
        private static bool _begun, _failed, _told;
        /// <summary>For trying the paint out without the game (Paintwork.cs needs nothing of it): the self-test keeps what goes into it.</summary>
        internal static Action<string, float[]>? Dump;

        private readonly Dictionary<Aircraft, Aircraft?> _of = new Dictionary<Aircraft, Aircraft?>();
        private readonly Dictionary<Texture, Material> _materials = new Dictionary<Texture, Material>();
        private readonly Dictionary<Material, PaintShop.Pod> _from = new Dictionary<Material, PaintShop.Pod>();
        private readonly Dictionary<Aircraft, Material> _wears = new Dictionary<Aircraft, Material>();
        private readonly Dictionary<GameObject, (Material paint, float again)> _on = new Dictionary<GameObject, (Material, float)>();
        private float _next;
        /// <summary>For the tests: drones that wear a Mercator's paint.</summary>
        internal static int Painted { get; private set; }

        /// <summary>Just let go, and until when it is looked after in every picture: the game puts its own paint on it only when it is an aircraft, and it would come out of a painted pod dark.</summary>
        private readonly Dictionary<Aircraft, float> _fresh = new Dictionary<Aircraft, float>();
        private int _aircraft;

        private void LateUpdate()
        {
            if (GameManager.IsHeadless || _failed || !Loaded.Done || (!Plugin.DroneLivery.Value && _on.Count == 0)) return;
            float now = Time.unscaledTime;
            bool more = UnitRegistry.allAircraft.Count != _aircraft;
            _aircraft = UnitRegistry.allAircraft.Count;
            if (now < _next && !more && _fresh.Count == 0) return;
            try
            {
                if (now >= _next || more) { _next = now + 0.2f; if (Plugin.DroneLivery.Value) Work(); else Off(); }
                if (_fresh.Count == 0) return;
                foreach (var a in _fresh.Where(f => f.Key == null || now > f.Value).Select(f => f.Key).ToList()) _fresh.Remove(a);
                foreach (var a in _fresh.Keys) if (_wears.TryGetValue(a, out var paint) && paint != null) { Put(a.gameObject, paint); foreach (var p in a.partLookup) if (p != null && !p.transform.IsChildOf(a.transform)) Put(p.gameObject, paint); }
            }
            catch (Exception e) { _failed = true; Plugin.Log.LogWarning($"The Hammerheads can't wear the Mercator's livery: {e}"); }
        }

        /// <summary>For the tests: how many pieces of it are in the game's own paint.</summary>
        internal static int Unpainted(Aircraft a) => Each<MeshRenderer>(a).Count(r => r.enabled && r.sharedMaterials.Any(m => m != null && m.name.StartsWith(Skin) && m.HasProperty(PodSkin.Livery) && !(m.GetTexture(PodSkin.Livery) is Texture t && t.name.StartsWith(PaintShop.Ours))));

        /// <summary>Switched off while they fly: all of them in the game's own paint again, not only those that come after.</summary>
        private void Off()
        {
            if (Own() is { } own) foreach (var o in _on.Keys) if (o != null) Put(o, own);
            _on.Clear(); _of.Clear(); _wears.Clear(); _fresh.Clear();
            Painted = 0;
        }

        private void Work()
        {
            foreach (var k in _of.Keys.Where(k => k == null).ToList()) { _of.Remove(k); _wears.Remove(k); }
            if (_on.Count > 200) foreach (var k in _on.Keys.Where(k => k == null).ToList()) _on.Remove(k);
            if (UnitRegistry.allAircraft.Count == 0) return;
            var mothers = UnitRegistry.allAircraft.Where(a => a != null && !a.disabled && a.TryGetComponent<Deck>(out var d) && d.Bays.Count > 0).ToList();
            if (mothers.Count == 0 && _of.Count == 0) return;
            if (!_begun) Begin();
            if (_shape != null && _shape.IsFaulted) throw _shape.Exception!.InnerException ?? _shape.Exception;
            if (!_told && Shape != null) { _told = true; Plugin.Log.LogInfo($"The Hammerhead's skin is laid out: {Shape.Side.Count(s => s != 0)} of {Paintwork.Size * Paintwork.Size} pixels"); }
            // whose each new one is: the Mercator it is right beside when it is first seen
            foreach (var a in UnitRegistry.allAircraft)
            {
                if (a == null || a.definition == null || a.definition.jsonKey != Plugin.DroneKey || (_of.TryGetValue(a, out var known) && known != null)) continue;
                if (!_of.ContainsKey(a)) _fresh[a] = Time.unscaledTime + 1.5f;
                // (somebody who joined later has never seen it there, but is told whose it is)
                if (Flight.Find(a, out var flight, out _) && flight.Mother != null) { _of[a] = flight.Mother; continue; }
                if (_of.ContainsKey(a)) continue;
                var near = mothers.OrderBy(m => Vector3.Distance(m.transform.position, a.transform.position)).FirstOrDefault();
                _of[a] = near != null && Vector3.Distance(near.transform.position, a.transform.position) < 150f ? near : null;
            }
            foreach (var m in mothers)
            {
                var paint = Paint(m);
                if (paint == null) continue;
                foreach (var b in m.GetComponent<Deck>().Bays) if (b.Unit != null) Wear(b.Unit.gameObject, paint);
                foreach (var d in _of.Where(d => d.Value == m && d.Key != null).Select(d => d.Key).ToList()) _wears[d] = paint;
            }
            int n = 0;
            foreach (var w in _wears) if (w.Key != null && w.Value != null) { Wear(w.Key.gameObject, w.Value); foreach (var p in w.Key.partLookup) if (p != null && !p.transform.IsChildOf(w.Key.transform)) Wear(p.gameObject, w.Value); n++; }
            Painted = n;
            // (as long as anybody wears it the picture stays, also when their Mercator is long gone)
            foreach (var o in _on) if (o.Key != null && o.Value.paint != null && _from.TryGetValue(o.Value.paint, out var pod)) pod.Seen = Time.unscaledTime;
        }

        /// <summary>The drones' material for the livery that Mercator wears; none yet if it isn't dry.</summary>
        private Material? Paint(Aircraft mother)
        {
            // (in flight its wings are no longer below it: each part is on its own; and the Hammerheads in its bays have wings of that name, too)
            var from = Each<PodPaint>(mother).Select(p => p.Pylon != null ? p.Pylon.sharedMaterial : null).FirstOrDefault(m => m != null)
                    ?? Each<MeshRenderer>(mother).Where(r => r.name.StartsWith("wing")).Select(r => PodSkin.Slot(r) is int k && k >= 0 ? r.sharedMaterials[k] : null).FirstOrDefault(m => m != null && !m.name.StartsWith(Skin));
            var livery = from != null ? from.GetTexture(PodSkin.Livery) : null;
            if (livery == null) return null;
            var job = PaintShop.Order(livery, Place);
            if (job?.Paint == null) return null;
            if (_materials.TryGetValue(job.Paint, out var have) && have != null) return have;
            var own = Own();
            if (own == null) return null;
            foreach (var old in _materials.Keys.Where(k => k == null).ToList()) { if (_materials[old] is { } gone) { _from.Remove(gone); Destroy(gone); } _materials.Remove(old); }
            var made = new Material(own) { name = Skin + " (Mercator's livery)", hideFlags = HideFlags.HideAndDontSave };
            made.SetTexture(PodSkin.Livery, job.Paint);
            if (made.HasProperty("_Basecolor")) made.SetTexture("_Basecolor", job.Paint);
            if (made.HasProperty(PodSkin.Gloss)) made.SetFloat(PodSkin.Gloss, from!.GetFloat(PodSkin.Gloss));
            _from[made] = job;
            return _materials[job.Paint] = made;
        }

        private static IEnumerable<T> Each<T>(Aircraft a) where T : Component =>
            a.GetComponentsInChildren<T>(true).Concat(a.partLookup.Where(p => p != null && !p.transform.IsChildOf(a.transform)).SelectMany(p => p.GetComponentsInChildren<T>(true)));

        /// <summary>What a drone lets go wears what the drone wears (its Wasps).</summary>
        internal static void Dress(GameObject on, Aircraft of) { if (_me != null && of != null && _me._wears.TryGetValue(of, out var paint) && paint != null) _me.Wear(on, paint); }
        /// <summary>How light its paint is, all over it (PaintShop.Coarse); null: the game's own.</summary>
        internal static byte[]? Tones(Material skin)
        {
            if (_me == null || _me._from.Count == 0) return null;
            var paint = skin.GetTexture(PodSkin.Livery);
            foreach (var f in _me._from) if (ReferenceEquals(f.Value.Paint, paint)) return f.Value.Tones;
            return null;
        }

        private static DronePaint? _me;
        private void Awake() => _me = this;

        private void Wear(GameObject on, Material paint)
        {
            // (once it is on, now and then is enough: the game may put its own on again)
            float now = Time.unscaledTime;
            if (_on.TryGetValue(on, out var had) && had.paint == paint && now < had.again) return;
            _on[on] = (paint, now + (had.paint == paint ? 2f : 0.5f));
            Put(on, paint);
        }

        /// <summary>One that has been hit has a copy of the material to itself, and how badly it was hit is written on that: such a one keeps it, and only the paint on it changes.</summary>
        private static void Put(GameObject on, Material paint)
        {
            foreach (var r in on.GetComponentsInChildren<MeshRenderer>(true))
            {
                var all = r.sharedMaterials;
                bool any = false;
                for (int i = 0; i < all.Length; i++)
                {
                    var m = all[i];
                    if (m == null || m == paint || !m.name.StartsWith(Skin)) continue;
                    if (!m.name.EndsWith("(Instance)")) { all[i] = paint; any = true; continue; }
                    if (m.GetTexture(PodSkin.Livery) == paint.GetTexture(PodSkin.Livery)) continue;
                    m.SetTexture(PodSkin.Livery, paint.GetTexture(PodSkin.Livery));
                    if (paint.HasProperty("_Basecolor")) m.SetTexture("_Basecolor", paint.GetTexture("_Basecolor"));
                    if (paint.HasProperty(PodSkin.Gloss)) m.SetFloat(PodSkin.Gloss, paint.GetFloat(PodSkin.Gloss));
                }
                if (any) r.sharedMaterials = all;
            }
        }

        // ---------- the drone laid flat, once ----------

        private static GameObject? Prefab() => Encyclopedia.Lookup.TryGetValue(Plugin.DroneKey, out var u) ? u.unitPrefab : null;
        private static Material? Own() => Prefab()?.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m != null && m.name.StartsWith(Skin) && m.HasProperty(PodSkin.Livery));

        private static void Begin()
        {
            _begun = true;
            var prefab = Prefab() ?? throw new InvalidOperationException("the game has no Hammerhead");
            var own = Own() ?? throw new InvalidOperationException("the Hammerhead's skin takes no livery");
            List<float> p = new List<float>(), uv = new List<float>();
            // the game has it with its wings folded up: they are painted as they are in flight, turned about their hinges
            var spread = new Dictionary<MeshRenderer, Matrix4x4>();
            foreach (var f in prefab.GetComponentsInChildren<FoldingWing>(true))
            {
                T Get<T>(string field) => (T)AccessTools.Field(typeof(FoldingWing), field).GetValue(f);
                if (!(Get<AeroPart>("part") is AeroPart wing) || wing == null || !(Get<Transform>("anchor") is Transform anchor) || anchor == null) continue;
                var at = prefab.transform.InverseTransformPoint(anchor.position);
                var turn = Matrix4x4.Translate(at) * Matrix4x4.Rotate(Quaternion.AngleAxis(Get<float>("maxAngle"), prefab.transform.InverseTransformDirection(anchor.forward))) * Matrix4x4.Translate(-at);
                foreach (var r in wing.GetComponentsInChildren<MeshRenderer>(true)) spread[r] = turn;
            }
            foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                int k = Array.FindIndex(r.sharedMaterials, m => m != null && m.name.StartsWith(Skin));
                var mesh = k >= 0 ? r.GetComponent<MeshFilter>()?.sharedMesh : null;
                if (mesh == null) continue;
                var c = MeshCopy.Read(mesh);
                var to = prefab.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                if (spread.TryGetValue(r, out var turn)) to = turn * to;
                var corners = c.subs[Mathf.Min(k, c.subs.Count - 1)].ToArray();
                bool mirrored = to.determinant < 0f;                             // one of each two doors: its triangles run the other way round
                for (int n = 0; n + 2 < corners.Length; n += 3)
                    for (int o = 0; o < 3; o++) { int i = corners[n + (mirrored ? 2 - o : o)]; var v = to.MultiplyPoint3x4(c.p[i]); p.Add(v.x); p.Add(v.y); p.Add(v.z); uv.Add(c.uv[i].x); uv.Add(c.uv[i].y); }
            }
            if (p.Count == 0) throw new InvalidOperationException("the Hammerhead has no skin");
            float[] points = p.ToArray(), flat = uv.ToArray();
            Dump?.Invoke("shape", points); Dump?.Invoke("uv", flat);
            _shape = Task.Run(() => DroneCut.Lay(points, flat));
            var picture = own.GetTexture(PodSkin.Livery);
            if (picture == null) picture = own.HasProperty("_Basecolor") ? own.GetTexture("_Basecolor") : null;
            if (picture == null) { _light = Enumerable.Repeat((byte)204, Paintwork.Size * Paintwork.Size).ToArray(); _bare = new byte[_light.Length * 4]; return; }
            Fetch(picture, GraphicsFormat.R8G8B8A8_SRGB, colours =>
            {
                _light = colours == null ? Enumerable.Repeat((byte)204, Paintwork.Size * Paintwork.Size).ToArray() : Paintwork.Shades(colours);
                Dump?.Invoke("light", _light.Select(b => (float)b).ToArray());
                var metal = colours != null && own.HasProperty("_Metallic") ? own.GetTexture("_Metallic") : null;
                if (metal == null) { _bare = new byte[_light.Length * 4]; return; }
                Fetch(metal, GraphicsFormat.R8G8B8A8_UNorm, map =>
                {
                    for (int n = 0; n < colours!.Length; n += 4) colours[n + 3] = map != null ? map[n] : (byte)0;
                    _bare = colours;
                    Dump?.Invoke("bare", colours.Select(b => (float)b).ToArray());
                });
            });
            Plugin.Log.LogInfo($"The Hammerhead's skin, with {spread.Count} parts of its wings spread: {p.Count / 9} triangles, picture {picture.name} {picture.width}x{picture.height}");
        }

        /// <summary>One of its pictures in the size of the paint, a few frames later; null if that fails.</summary>
        private static void Fetch(Texture from, GraphicsFormat format, Action<byte[]?> then)
        {
            var rt = RenderTexture.GetTemporary(Paintwork.Size, Paintwork.Size, 0, format);
            Graphics.Blit(from, rt);
            AsyncGPUReadback.Request(rt, 0, format, got => { RenderTexture.ReleaseTemporary(rt); then(got.hasError ? null : got.GetData<byte>().ToArray()); });
        }
    }
}
