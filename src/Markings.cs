// Every Hammerhead of a Mercator has its number on it, the one it has on its pilot's list, and the sign of its class, the one on the wheel of
// orders: large on the wings, above and below, the number on the fins, the sign beside the nose. Stencils, dark on light paint and light on
// dark. They lie on the skin as decals do: cut to its shape out of the skin itself, a hair above it, on the part they belong to. So they fold
// with the wings, and go with a wing that is shot off. The drones still aboard have theirs, too: which number each will have is known before.
// The picture is drawn by tools/markings.py.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace MercatorStealthPods
{
    internal sealed class Markings : MonoBehaviour
    {
        private const int Across = 8, Down = 4, MostNumber = 19;
        private const float Above = 0.0025f;                                     // of the skin (m)
        /// <summary>After the numbers, in the picture.</summary>
        private static readonly string[] Signs = { Hammerheads.A2A, Hammerheads.A2G, Hammerheads.Gunfighter, Hammerheads.Strike, Hammerheads.Jammer, Hammerheads.Guardian, Hammerheads.Hunter, Hammerheads.Ships, Hammerheads.Swarm, Hammerheads.Scout, Hammerheads.Interceptor, Hammerheads.Decoy, Hammerheads.Hive };
        private static readonly int BaseColour = Shader.PropertyToID("_BaseColor"), HitPoints = Shader.PropertyToID("_HitPoints");
        private static readonly Color Dark = new Color(0.15f, 0.16f, 0.17f, 0.86f), Light = new Color(0.74f, 0.75f, 0.73f, 0.80f);

        /// <summary>One place on the drone, as it is in the game's files: its wings folded up. (metres from its origin; the way the skin faces there, and which way is up in the picture)</summary>
        private sealed class Place
        {
            public string Part = ""; public bool Number; public Vector3 At, Up, Face; public float Size;
            // cut out of the skin, in the part's own space: three corners after another, where each is on the stencil (0..1), and in the drone's texture
            public readonly List<Vector3> P = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> On = new List<Vector2>(), Skin = new List<Vector2>();
            public readonly Dictionary<int, Mesh> Meshes = new Dictionary<int, Mesh>();
        }
        private static readonly List<Place> Places = new List<Place>();

        private static void Both(string part, bool leftNumber, bool rightNumber, Vector3 at, Vector3 up, Vector3 face, float size)
        {
            Vector3 Other(Vector3 v) => new Vector3(-v.x, v.y, v.z);
            Places.Add(new Place { Part = part + "_L", Number = leftNumber, At = at, Up = up, Face = face.normalized, Size = size });
            Places.Add(new Place { Part = part + "_R", Number = rightNumber, At = Other(at), Up = up, Face = Other(face).normalized, Size = size });
        }

        private sealed class Worn
        {
            public int Number; public string Kind = ""; public float Again;
            public readonly List<(MeshRenderer on, Place place, MeshFilter mesh, MeshRenderer mark)> Marks = new List<(MeshRenderer, Place, MeshFilter, MeshRenderer)>();
        }
        private readonly Dictionary<Component, Worn> _all = new Dictionary<Component, Worn>();
        private static Material? _dark, _light;
        private bool _failed, _ready;
        private float _tidy;

        /// <summary>For the tests: what is on that drone, or on that one aboard; "" if nothing.</summary>
        internal static string On(Component who) => _me != null && _me._all.TryGetValue(who, out var w) && w.Marks.Count > 0 ? $"{w.Number} {Hammerheads.ShortName(w.Kind)}, {w.Marks.Count(m => m.mark != null && m.mesh.sharedMesh != null)} marks, {w.Marks.Count(m => m.mark != null && m.mark.sharedMaterial == _light)} light" : "";
        /// <summary>For the tests: how many are drawn, how many of them not where the skin is; and all of them put out of sight.</summary>
        internal static (int shown, int loose) Seen(Component who) => _me != null && _me._all.TryGetValue(who, out var w) ? (w.Marks.Count(m => m.mark != null && m.mark.gameObject.activeInHierarchy && m.mark.enabled), w.Marks.Count(m => m.mark != null && m.on != null && m.mark.forceRenderingOff != m.on.forceRenderingOff)) : (0, 0);
        internal static void Hide(Component who) { if (_me != null && _me._all.TryGetValue(who, out var w)) foreach (var m in w.Marks) if (m.mark != null) m.mark.gameObject.SetActive(false); }
        /// <summary>For the pictures: one that nobody has launched gets this number and sign; and they are drawn however far off the player's own camera is.</summary>
        internal static void Wear(Aircraft who, int number, string kind) { if (_me != null) _me.Mark(who, number, kind, Time.unscaledTime); }
        /// <summary>For the tests: a paint that is as light as this, whatever it is; and how light it is where the marks are.</summary>
        internal static float? TestTone;
        internal static string Tones(Component who) => _me != null && _me._all.TryGetValue(who, out var w) ? string.Join(" ", w.Marks.Where(m => m.on != null).Select(m => $"{m.place.Part.Substring(6)} {Tone(m.on, m.place, out _):0}")) : "";
        private static Markings? _me;
        private void Awake() => _me = this;

        private void LateUpdate()
        {
            if (GameManager.IsHeadless || _failed || !Loaded.Done) return;
            try
            {
                if (!_ready) { _ready = true; Begin(); }
                if (Plugin.DroneMarkings.Value) Work(); else if (_all.Count > 0) Off();
            }
            catch (Exception e) { _failed = true; Off(); Plugin.Log.LogWarning($"No markings on the Hammerheads: {e}"); }
        }

        private void Work()
        {
            float now = Time.unscaledTime;
            foreach (var f in Flight.Flights)
            {
                if (f == null) continue;
                foreach (var d in f.Out) if (d.Craft != null) Mark(d.Craft, d.Number, d.Kind, now);
                if (f.Mother == null || !f.TryGetComponent<Deck>(out var deck)) continue;
                foreach (var b in deck.Bays)
                    if (b.Unit != null && b.Unit.gameObject.activeSelf) Mark(b.Unit, b.Number > 0 ? b.Number : b.Planned, b.Loading && b.Came != "" ? b.Came : b.Kind, now);
            }
            if (!Deck.Server) Newcomers(now);
            // those that are on nobody's list any more, their Mercator lost or they themselves: as they were
            foreach (var k in _all) if (k.Key is Aircraft craft && craft != null) Mark(craft, k.Value.Number, k.Value.Kind, now);
            if (now < _tidy) return;
            _tidy = now + 5f;
            foreach (var k in _all.Keys.Where(k => k == null).ToList()) _all.Remove(k);
            _met.RemoveWhere(a => a == null);
        }

        private readonly HashSet<Aircraft> _met = new HashSet<Aircraft>();

        /// <summary>
        /// On another player's machine: one that has just come out, before the host has said whose it is and which. It is marked as what hung a moment ago where it is now.
        /// </summary>
        private void Newcomers(float now)
        {
            foreach (var a in UnitRegistry.allAircraft)
            {
                if (a == null || a.definition == null || _met.Contains(a)) continue;
                _met.Add(a);
                if (a.definition.jsonKey != Plugin.DroneKey || _all.ContainsKey(a)) continue;
                Worn? from = null; float near = 15f;
                foreach (var f in Flight.Flights)
                {
                    if (f == null || f.Mother == null || !f.TryGetComponent<Deck>(out var deck)) continue;
                    foreach (var b in deck.Bays)
                        if (b.Unit != null && !b.Loaded && !b.Loading && _all.TryGetValue(b.Unit, out var w) && Vector3.Distance(b.Unit.transform.position, a.transform.position) is float far && far < near) (from, near) = (w, far);
                }
                if (from != null) Mark(a, from.Number, from.Kind, now);
            }
        }

        private void Off()
        {
            foreach (var w in _all.Values) foreach (var m in w.Marks) if (m.mark != null) Destroy(m.mark.gameObject);
            _all.Clear();
        }

        private void Mark(Component who, int number, string kind, float now)
        {
            if (!_all.TryGetValue(who, out var w)) _all[who] = w = new Worn();
            bool other = w.Number != number || w.Kind != kind;
            if (!other && now < w.Again) return;
            w.Again = now + 0.3f;
            if (w.Marks.Count == 0 || w.Marks.Any(m => m.mark == null && m.on != null)) { Fit(who, w); other = true; }
            (w.Number, w.Kind) = (number, kind);
            var cams = SceneSingleton<CameraStateManager>.i;
            var cam = cams != null ? cams.mainCamera : null;
            foreach (var (on, place, mesh, mark) in w.Marks)
            {
                if (on == null || mark == null) continue;
                if (other) mesh.sharedMesh = Cut(place, place.Number ? number >= 1 && number <= MostNumber ? number - 1 : -1 : Array.IndexOf(Signs, kind) is int i && i >= 0 ? MostNumber + i : -1);
                // too small to be seen: not drawn (a camera in the menus is another one: there it is near)
                bool seen = mesh.sharedMesh != null && (SelfTest.Filming || cam == null || !cam.isActiveAndEnabled || place.Size * cam.pixelHeight > 0.4f * 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * Vector3.Distance(cam.transform.position, on.transform.position));
                if (mark.gameObject.activeSelf != seen) mark.gameObject.SetActive(seen);
                if (!seen) continue;
                mark.enabled = on.enabled;
                Ink(on, place, mark);
            }
        }

        private static bool Is(Mesh mesh, string part) => mesh.name == part || mesh.name == part + " Instance";

        /// <summary>Its marks, on the parts it has. (In flight they aren't under it.)</summary>
        private static void Fit(Component who, Worn w)
        {
            foreach (var m in w.Marks) if (m.mark != null) Destroy(m.mark.gameObject);
            w.Marks.Clear();
            var filters = who.GetComponentsInChildren<MeshFilter>(true).AsEnumerable();
            if (who is Unit unit) filters = filters.Concat(unit.partLookup.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<MeshFilter>(true))).Distinct();
            var hand = who.GetComponent<Handover>();
            foreach (var f in filters.ToList())
            {
                // (what it is hit on has names like those, and isn't drawn)
                if (f.sharedMesh == null || !f.TryGetComponent<MeshRenderer>(out var on) || !on.sharedMaterials.Any(m => m != null && m.name.StartsWith(DronePaint.Skin))) continue;
                foreach (var place in Places.Where(p => p.P.Count > 0 && Is(f.sharedMesh, p.Part)))
                {
                    var go = new GameObject(place.Number ? "Number" : "Class sign") { layer = f.gameObject.layer };
                    go.transform.SetParent(f.transform, false);
                    var mesh = go.AddComponent<MeshFilter>();
                    var mark = go.AddComponent<MeshRenderer>();
                    (mark.shadowCastingMode, mark.sharedMaterial, mark.renderingLayerMask) = (ShadowCastingMode.Off, _dark, on.renderingLayerMask);
                    w.Marks.Add((on, place, mesh, mark));
                    // (just launched it is drawn a little off its place: its marks with it)
                    if (hand != null && on.forceRenderingOff) hand.Add(mark, mesh);
                }
            }
        }

        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();

        private static float Tone(MeshRenderer on, Place place, out Material? skin)
        {
            skin = on.sharedMaterials.FirstOrDefault(m => m != null && m.name.StartsWith(DronePaint.Skin));
            if (TestTone is float t) return t;
            var tones = skin != null ? DronePaint.Tones(skin) : null;
            if (tones == null) return 150f;                                     // the game's own grey
            return place.Skin.Average(uv => (float)tones[Mathf.Clamp((int)(uv.y * PaintShop.Coarse), 0, PaintShop.Coarse - 1) * PaintShop.Coarse + Mathf.Clamp((int)(uv.x * PaintShop.Coarse), 0, PaintShop.Coarse - 1)]);
        }

        /// <summary>Light or dark, as the paint below needs it; and burnt away with that.</summary>
        private static void Ink(MeshRenderer on, Place place, MeshRenderer mark)
        {
            float tone = Tone(on, place, out var skin);
            // (on a paint between the two it stays what it is)
            var ink = tone < 84f ? _light! : tone > 92f || mark.sharedMaterial == null ? _dark! : mark.sharedMaterial;
            if (mark.sharedMaterial != ink) mark.sharedMaterial = ink;
            float left = 100f;
            if (on.HasPropertyBlock()) { on.GetPropertyBlock(Block); if (Block.HasFloat(HitPoints)) left = Block.GetFloat(HitPoints); }
            else if (skin != null && skin.HasProperty(HitPoints)) left = skin.GetFloat(HitPoints);
            if (left > 97f) { if (mark.HasPropertyBlock()) mark.SetPropertyBlock(null); return; }
            Block.Clear();
            var c = ink == _light ? Light : Dark;
            c.a *= Mathf.Lerp(0.15f, 1f, left / 100f);
            Block.SetColor(BaseColour, c);
            mark.SetPropertyBlock(Block);
        }

        // ---------- once ----------

        private static void Begin()
        {
            var px = Picture.Read("marks.png", out int w, out int h);
            var sheet = Picture.Make("Hammerhead markings", Picture.Map(px, c => new Color32(255, 255, 255, c.r)), w, h, false);
            // lit, see-through, fogged and clouded as everything else: the Mercator's own fan is drawn that way
            var from = Resources.FindObjectsOfTypeAll<Material>().Where(m => m.HasProperty("_BaseMap") && m.HasProperty(BaseColour) && m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") && !m.IsKeywordEnabled("_EMISSION") && !m.IsKeywordEnabled("_NORMALMAP")
                                                                          && !m.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON") && !m.IsKeywordEnabled("_METALLICSPECGLOSSMAP") && m.shader.name.EndsWith("/Lit") && !m.shader.name.Contains("Particles"))
                                .OrderBy(m => m.name == "cargoJet1_fan_fast" ? 0 : m.shader.name.StartsWith("CloudAware") ? 1 : 2).FirstOrDefault() ?? throw new InvalidOperationException("the game has no material for them");
            Material Of(string name, Color colour)
            {
                var m = new Material(from) { name = name, hideFlags = HideFlags.HideAndDontSave };
                foreach (var t in new[] { "_BaseMap", "_MainTex" }) if (m.HasProperty(t)) { m.SetTexture(t, sheet); m.SetTextureScale(t, Vector2.one); m.SetTextureOffset(t, Vector2.zero); }
                if (m.HasProperty("_OcclusionMap")) m.SetTexture("_OcclusionMap", Texture2D.whiteTexture);
                foreach (var c in new[] { "_BaseColor", "_Color" }) if (m.HasProperty(c)) m.SetColor(c, colour);
                foreach (var (f, v) in new[] { ("_Metallic", 0f), ("_Smoothness", 0.35f), ("_Glossiness", 0.35f) }) if (m.HasProperty(f)) m.SetFloat(f, v);
                return m;
            }
            (_dark, _light) = (Of("Hammerhead markings, dark", Dark), Of("Hammerhead markings, light", Light));

            Places.Clear();
            Vector3 left = Vector3.left, right = Vector3.right, up = Vector3.up, ahead = Vector3.forward;
            // (folded up, the left wing's upper side faces right)
            Both("UCAV1_wing", true, false, new Vector3(-1.36f, 0.62f, -1.2f), ahead, right, 0.7f);
            Both("UCAV1_wing", false, true, new Vector3(-1.36f, 0.62f, -1.2f), ahead, left, 0.7f);
            Both("UCAV1_vstab", true, true, new Vector3(-0.64f, 0.43f, -2.79f), up, new Vector3(-0.8f, -0.6f, 0f), 0.4f);
            foreach (int side in new[] { -1, 1 }) Places.Add(new Place { Part = "UCAV1_nose", At = new Vector3(side * 0.5f, 0.01f, 2.66f), Up = up, Face = new Vector3(side * 0.8f, 0.6f, 0f), Size = 0.32f });
            var prefab = Encyclopedia.Lookup.TryGetValue(Plugin.DroneKey, out var u) ? u.unitPrefab : throw new InvalidOperationException("the game has no Hammerhead");
            var said = new List<string>();
            foreach (var g in Places.GroupBy(p => p.Part))
            {
                var r = prefab.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(x => x.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null && Is(f.sharedMesh, g.Key) && x.sharedMaterials.Any(m => m != null && m.name.StartsWith(DronePaint.Skin)));
                if (r == null) { said.Add($"no {g.Key}"); continue; }
                var c = MeshCopy.Read(r.GetComponent<MeshFilter>().sharedMesh);
                var tris = c.subs[Mathf.Min(Array.FindIndex(r.sharedMaterials, m => m != null && m.name.StartsWith(DronePaint.Skin)), c.subs.Count - 1)];
                foreach (var p in g) { Lay(p, c, tris, prefab.transform.worldToLocalMatrix * r.transform.localToWorldMatrix); said.Add($"{g.Key} {p.P.Count / 3}"); }
            }
            Plugin.Log.LogInfo($"The Hammerheads' markings, drawn as {from.name} ({from.shader.name}), triangles: {string.Join(", ", said)}");
        }

        private struct Corner { public Vector3 P, N; public Vector2 On, Skin; }

        /// <summary>The skin's triangles under a square, cut off at its edges.</summary>
        private static void Lay(Place place, MeshCopy c, int[] tris, Matrix4x4 to)
        {
            // up in the picture is along the skin; to the right is what is on the right of somebody who looks at it
            var up = Vector3.ProjectOnPlane(place.Up, place.Face).normalized;
            var right = Vector3.Cross(up, -place.Face);
            var poly = new List<Corner>();
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                poly.Clear();
                Vector3 a = to.MultiplyPoint3x4(c.p[tris[t]]), b = to.MultiplyPoint3x4(c.p[tris[t + 1]]), d = to.MultiplyPoint3x4(c.p[tris[t + 2]]);
                if (Vector3.Dot(Vector3.Cross(b - a, d - a).normalized, place.Face) < 0.5f) continue;
                for (int k = 0; k < 3; k++)
                {
                    int i = tris[t + k];
                    var v = to.MultiplyPoint3x4(c.p[i]) - place.At;
                    if (Mathf.Abs(Vector3.Dot(v, place.Face)) > 0.6f) { poly.Clear(); break; }      // (another surface that faces the same way)
                    poly.Add(new Corner { P = c.p[i], N = c.n[i], Skin = c.uv[i], On = new Vector2(Vector3.Dot(v, right) / place.Size + 0.5f, Vector3.Dot(v, up) / place.Size + 0.5f) });
                }
                for (int edge = 0; edge < 4 && poly.Count > 0; edge++) poly = Clip(poly, edge);
                for (int k = 1; k + 1 < poly.Count; k++)
                    foreach (int i in new[] { 0, k, k + 1 }) { place.P.Add(poly[i].P + poly[i].N.normalized * Above); place.N.Add(poly[i].N.normalized); place.On.Add(poly[i].On); place.Skin.Add(poly[i].Skin); }
            }
        }

        private static List<Corner> Clip(List<Corner> poly, int edge)
        {
            float Inside(Corner c) => edge switch { 0 => c.On.x, 1 => 1f - c.On.x, 2 => c.On.y, _ => 1f - c.On.y };
            var left = new List<Corner>();
            for (int i = 0; i < poly.Count; i++)
            {
                Corner a = poly[i], b = poly[(i + 1) % poly.Count];
                float x = Inside(a), y = Inside(b);
                if (x >= 0f) left.Add(a);
                if (x >= 0f == y >= 0f) continue;
                float s = x / (x - y);
                left.Add(new Corner { P = Vector3.Lerp(a.P, b.P, s), N = Vector3.Lerp(a.N, b.N, s), On = Vector2.Lerp(a.On, b.On, s), Skin = Vector2.Lerp(a.Skin, b.Skin, s) });
            }
            return left;
        }

        /// <summary>One of the picture's tiles there; none for -1.</summary>
        private static Mesh? Cut(Place place, int tile)
        {
            if (tile < 0) return null;
            if (place.Meshes.TryGetValue(tile, out var had) && had != null) return had;
            var corner = new Vector2(tile % Across, Down - 1 - tile / Across);
            const float Edge = 0.004f;                                           // (nothing of the next one, small and far away)
            var m = new Mesh { name = $"Hammerhead marking {tile}", hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices(place.P); m.SetNormals(place.N);
            m.SetUVs(0, place.On.Select(o => new Vector2((corner.x + Mathf.Lerp(Edge, 1f - Edge, o.x)) / Across, (corner.y + Mathf.Lerp(Edge, 1f - Edge, o.y)) / Down)).ToList());
            m.SetTriangles(Enumerable.Range(0, place.P.Count).ToArray(), 0);
            m.RecalculateBounds();
            m.UploadMeshData(true);
            return place.Meshes[tile] = m;
        }
    }
}
