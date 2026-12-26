// What a wing pod does when its Hammerhead goes.
//   1. The doors open (the game's rail launch starts them; they are held open until the pod itself goes).
//   2. The drone falls out as a dropped store does: a small push, then gravity's pace, 9.6 m/s when it is clear, the nose
//      easing down to just under the airflow, so it keeps sinking until its wings have unfolded and its pilot takes over.
//   3. The pod has supplies aboard for one more flight: it shuts and waits for a drone to come back into it (Recovery.cs).
//   4. When that one goes too, the pod is empty. A second and a half later, with the drone some 25 m below, the pylon lets
//      it go. It drops free as one, then comes apart along its centre line: the two halves of the shell, the two doors and
//      the arm that was in it, each tumbling back and down on its own. By the time they spread they are well under the pod
//      beside it, and the tail reaches 14 m out from the fuselage, the pods hang at 24 and 31: nothing can hit it. The
//      pieces meet the ground only, never aircraft. While a drone is coming into the pod beside it, it waits.
// The Mercator loses the pod's weight, drag and radar signature with it; the slim pylon stays. Re-armed at a base, the
// station gets a new pod with its new drone.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class PodRelease : MonoBehaviour
    {
        public MountedUnit Drone = null!;
        public Transform Pod = null!;
        public GameObject Debris = null!;            // the pieces, on the shelf (inactive)
        public float Mass, Drag, Rcs;
        /// <summary>The pod as a place for a drone to come back to; what it has aboard is counted there.</summary>
        internal Deck.Bay? Bay;

        private const float PushOff = 1.5f, HoldAfter = 1.5f;
        private static readonly AccessTools.FieldRef<MountedUnit, float> RailSpeed = AccessTools.FieldRefAccess<MountedUnit, float>("railSpeed");
        private Hardpoint? _hardpoint;
        private Aircraft? _aircraft;
        private Vector3 _home;
        private float _moving, _goneAt = -1f;
        private bool _launched;

        /// <summary>The pod has been let go.</summary>
        internal bool Gone { get; private set; }
        internal float GoneAt => _goneAt;
        internal UnitPart? On => _hardpoint != null && _hardpoint.part != null && _hardpoint.part.parentUnit != null ? _hardpoint.part : null;

        internal void Attach(Aircraft aircraft, Hardpoint hardpoint)
        {
            _aircraft = aircraft;
            _hardpoint = hardpoint;
            _home = Drone.transform.localPosition;
        }

        private void Update()
        {
            if (_hardpoint == null || Drone == null) return;
            var d = Drone.transform;
            float fallen = _home.y - d.localPosition.y;
            // a drone on the arm, or in the pod being made ready: the arm moves it
            if (Bay != null && (Bay.Arm.Out || Bay.Loading)) { _launched = false; _goneAt = -1f; return; }
            if (Drone.gameObject.activeSelf)
            {
                if (Gone) Restore();
                if (Drone.GetAmmoLoaded() > 0) { _moving = 0f; _launched = false; _goneAt = -1f; return; }
                if (fallen < 0.001f) { RailSpeed(Drone) = PushOff; return; }
                _moving += Time.deltaTime;
                RailSpeed(Drone) = PushOff + 9.81f * _moving;
                d.localRotation = Quaternion.Euler(NoseDown() * Mathf.SmoothStep(0f, 1f, (fallen - 1.8f) / (StealthPods.RailLength - 1.8f)), 0f, 0f);
                _launched |= fallen > 1f;
                return;
            }
            if (!_launched || Gone) return;          // taken off some other way (a mission's ammunition setting, a lost wing): the pod stays shut
            if (_goneAt < 0f) _goneAt = Time.time;
            if (Bay == null) { if (Time.time - _goneAt >= HoldAfter) LetGo(); else _hardpoint.SpringOpenBayDoors(); return; }
            if (!Deck.Server) return;                // the host says when
            if (Bay.Supplies > 0 && Plugin.Recovery.Value) return;       // something left in it for another flight
            if (Time.time - _goneAt < HoldAfter || Bay.Deck.InTheWay(Bay)) _hardpoint.SpringOpenBayDoors(); else Bay.Deck.Drop(Bay);
        }

        /// <summary>From the pod's own line down to 3 degrees under the airflow.</summary>
        private float NoseDown()
        {
            var rb = _hardpoint!.part != null ? _hardpoint.part.rb : null;
            if (rb == null) return 5f;
            var v = transform.InverseTransformDirection(rb.linearVelocity);
            return v.z < 30f ? 5f : Mathf.Clamp(Mathf.Atan2(-v.y, v.z) * Mathf.Rad2Deg + 3f, 2f, 14f);
        }

        /// <summary>(Quiet: it went long ago, before this player came.)</summary>
        internal void LetGo(bool quiet = false)
        {
            if (Gone || _hardpoint == null || _hardpoint.part == null) return;
            Gone = true;
            var rb = _hardpoint.part.rb;
            if (!quiet) BaySound.Once(gameObject, _hardpoint, "pod", 0.9f, 1f);
            var pieces = Instantiate(Debris, transform.position, transform.rotation, Datum.origin);
            pieces.SetActive(true);
            var debris = pieces.GetComponent<PodDebris>();
            if (GetComponent<PodPaint>()?.Mine is Material paint) debris.Wear(paint);
            if (Bay != null && Bay.Arm != null) debris.Add(Bay.Arm.gameObject);
            debris.Fall(rb != null ? rb.GetPointVelocity(transform.position) : Vector3.zero, transform.up, transform.right, transform.forward, _aircraft != null ? _aircraft.airDensity : 1f, Pod.GetComponentsInChildren<BayDoor>(true));
            Pod.gameObject.SetActive(false);
            if (Bay != null && Bay.Arm != null) Bay.Arm.gameObject.SetActive(false);
            _hardpoint.ModifyMass(-Mass);
            _hardpoint.ModifyDrag(-Drag);
            _hardpoint.ModifyRCS(-Rcs);
        }

        private void Restore()
        {
            Gone = false;
            foreach (var door in Pod.GetComponentsInChildren<BayDoor>(true)) door.SetOpenInstant(false);
            Drone.transform.localRotation = Quaternion.identity;
            Pod.gameObject.SetActive(true);
            if (Bay != null && Bay.Arm != null) Bay.Arm.gameObject.SetActive(true);
            PutBack();
        }

        private void PutBack()
        {
            if (_hardpoint == null || _hardpoint.part == null || _hardpoint.part.parentUnit == null) return;
            _hardpoint.ModifyMass(Mass);
            _hardpoint.ModifyDrag(Drag);
            _hardpoint.ModifyRCS(Rcs);
        }

        /// <summary>The game takes the whole mount's weight off when it removes it: what already left is put back for that.</summary>
        private void OnDestroy() { if (Gone) PutBack(); }
    }

    /// <summary>The game's carried drones shrug off everything: a loaded pod would be a shield for the wing. So what goes into a pod goes on into the wing it hangs on. (Not a
    /// blast: that reaches the wing by itself, and would count once more for every pod.)</summary>
    [HarmonyPatch(typeof(MountedUnit), nameof(MountedUnit.TakeDamage))]
    internal static class PodHitPatch
    {
        private static bool Prefix(MountedUnit __instance, float pierceDamage, float fireDamage, PersistentID dealerID)
        {
            var pod = __instance.GetComponentInParent<PodRelease>();
            if (pod == null || !(pod.On is UnitPart part)) return true;
            part.TakeDamage(pierceDamage, 0f, 0f, fireDamage, 0f, dealerID);
            return false;
        }
    }

    /// <summary>One piece of it: where it comes down there is dust and a thud, or a splash.</summary>
    internal sealed class PodPiece : MonoBehaviour
    {
        private bool _down;
        private void OnCollisionEnter(Collision c)
        {
            if (_down || c.contactCount == 0) return;
            _down = true;
            BaySound.Once(gameObject, null, "lands", 0.9f, 1f);
            var m = SceneSingleton<ParticleEffectManager>.i;
            if (m == null || GameManager.IsHeadless) return;
            var v = c.relativeVelocity;
            m.EmitParticles(m.GetSystemID("ContactDust"), 10, c.GetContact(0).point.ToGlobalPosition(), new Vector3(v.x, 0f, v.z) * 0.1f + Vector3.up * 2f, 1.5f, 2.5f, 0.8f, 3.5f, 1.5f, 3f, 0.5f, 0.2f);
        }
        internal static void Splash(Vector3 at)
        {
            if (GameManager.IsHeadless || SceneSingleton<ParticleEffectManager>.i == null || GameAssets.i.splash_large == null) return;
            SceneSingleton<ParticleEffectManager>.i.GetPrefabEffect(GameAssets.i.splash_large).Play(new Vector3(at.x, Datum.LocalSeaY, at.z), Quaternion.LookRotation(Vector3.up));
        }
    }

    /// <summary>The empty pod after the pylon let go: together for a moment, then in pieces.</summary>
    internal sealed class PodDebris : MonoBehaviour
    {
        public Rigidbody[] Pieces = new Rigidbody[0];   // left shell, right shell, left door, right door; the arm
        private const float Together = 0.35f, Life = 55f;           // (less than a minute: so long at least their paint is kept)
        private float _t, _density;
        private bool _apart;
        private Vector3 _right, _up, _forward;

        private Material? _paint;

        /// <summary>In the paint the pod wore; its own copy, as the aircraft may be gone before the pieces are.</summary>
        internal void Wear(Material paint)
        {
            _paint = new Material(paint);
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true)) PodSkin.Put(r, _paint);
        }

        private void OnDestroy() { if (_paint != null) Destroy(_paint); }

        /// <summary>The arm goes with the pod: a likeness of it as it lies there, in one piece.</summary>
        internal void Add(GameObject arm)
        {
            var go = new GameObject("Arrestor arm") { layer = PhysicsLayers.CockpitAndExternal };
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(arm.transform.TransformPoint(0f, 2.5f, 1.8f), arm.transform.rotation);
            foreach (var r in arm.GetComponentsInChildren<MeshRenderer>()) Instantiate(r.gameObject, r.transform.position, r.transform.rotation, go.transform);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(0.6f, 0.5f, 4.2f);
            box.excludeLayers = ~(int)PhysicsLayers.StaticsMask;
            box.layerOverridePriority = 100;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 180f;
            rb.angularDamping = 0.25f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            Pieces = Pieces.Concat(new[] { rb }).ToArray();
        }

        internal void Fall(Vector3 velocity, Vector3 up, Vector3 right, Vector3 forward, float density, BayDoor[] doors)
        {
            (_up, _right, _forward, _density) = (up, right, forward, Mathf.Max(density, 0.1f));
            // the doors as they hang on the pod
            for (int i = 2; i < Mathf.Min(4, Pieces.Length); i++)
                foreach (var door in doors)
                    if (door.name.EndsWith(i == 2 ? "_L" : "_R")) Pieces[i].transform.SetPositionAndRotation(door.transform.position, door.transform.rotation);
            foreach (var p in Pieces) { p.linearVelocity = velocity - up * 3.5f; p.gameObject.AddComponent<PodPiece>(); }
            Puff(transform.position + up * 0.1f, velocity, 3);
        }

        private void FixedUpdate()
        {
            _t += Time.fixedDeltaTime;
            if (!_apart && _t >= Together) ComeApart();
            float open = _apart ? Mathf.Clamp01((_t - Together) / 1.2f) : 0f;
            for (int i = 0; i < Pieces.Length; i++)
            {
                var p = Pieces[i];
                if (p == null) continue;
                // edge on at first, broadside once it tumbles
                float area = i < 2 ? Mathf.Lerp(0.35f, 1.3f, open) : i < 4 ? Mathf.Lerp(0.11f, 0.7f, open) : Mathf.Lerp(0.2f, 0.6f, open), v = p.linearVelocity.magnitude;
                p.AddForce(-0.5f * _density * area * v * p.linearVelocity);
                if (p.position.y < Datum.LocalSeaY - 1f) { PodPiece.Splash(p.position); Destroy(p.gameObject); }
            }
            if (_t > Life) Destroy(gameObject);
        }

        private void ComeApart()
        {
            _apart = true;
            if (Pieces.Length > 0 && Pieces[0] != null) BaySound.Once(Pieces[0].gameObject, null, "apart", 0.8f, 1f);
            for (int i = 4; i < Pieces.Length; i++)                              // out of the middle, nose first
            {
                Pieces[i].linearVelocity -= _up * 2.2f;
                Pieces[i].angularVelocity = _right * Random.Range(0.5f, 1f) + Random.insideUnitSphere * 0.3f;
            }
            for (int i = 0; i < Mathf.Min(4, Pieces.Length); i++)
            {
                float side = i % 2 == 0 ? -1f : 1f, vary = Random.Range(0.6f, 1.5f);   // no two pieces go alike
                bool shell = i < 2;
                Pieces[i].linearVelocity += _right * (side * (shell ? 3.2f : 5.5f) * vary) + _up * (shell ? 0.4f : -1.5f);
                // the shell halves roll open like a book, the doors flick over faster; both start to swap ends
                Pieces[i].angularVelocity = _forward * (side * (shell ? -1.1f : -3.2f) * vary) + _right * ((shell ? -0.5f : -1.4f) * vary) + _up * (side * (shell ? 0.35f : 0.8f) * vary)
                                          + Random.insideUnitSphere * (shell ? 0.35f : 0.9f);
            }
            foreach (float z in new[] { -4f, 0f, 4f }) Puff((Pieces[0].worldCenterOfMass + Pieces[1].worldCenterOfMass) * 0.5f + _forward * z, Pieces[0].linearVelocity, 2);
        }

        /// <summary>A wisp of smoke from the latches.</summary>
        private static void Puff(Vector3 at, Vector3 velocity, int number)
        {
            var m = SceneSingleton<ParticleEffectManager>.i;
            if (m == null) return;
            m.EmitParticles(m.GetSystemID("ContactSmoke"), number, at.ToGlobalPosition(), velocity * 0.9f, 0.6f, 0.8f, 0.3f, 1.2f, 0.4f, 2f, 0.35f, 0.2f);
        }
    }

    /// <summary>Builds the pieces from the pod's own model: the hull cut along its centre line, and the doors.</summary>
    internal static class PodPieces
    {
        internal static GameObject Make(GameObject pod, Transform shelf)
        {
            var root = new GameObject("Stealth pod pieces");
            root.transform.SetParent(shelf, false);
            root.SetActive(false);
            var hull = StealthPods.Hull(pod)!;
            var skin = hull.GetComponent<MeshRenderer>().sharedMaterials;
            var toPod = pod.transform.parent.worldToLocalMatrix * hull.transform.localToWorldMatrix;
            var mesh = MeshCopy.Read(hull.sharedMesh);
            var pieces = new List<Rigidbody>();
            foreach (float side in new[] { -1f, 1f })
            {
                var half = Cut(mesh, toPod, side, out var centre);
                var go = Piece(root.transform, side < 0f ? "Shell half L" : "Shell half R", half, skin, centre, 300f);
                pieces.Add(go);
            }
            foreach (string end in new[] { "_L", "_R" })
                foreach (var door in pod.GetComponentsInChildren<BayDoor>(true))
                {
                    if (!door.name.EndsWith(end)) continue;
                    var f = door.GetComponent<MeshFilter>();
                    var copy = MeshCopy.Read(f.sharedMesh);
                    // about its hinge, in metres: placed on the hanging door when the pod goes
                    var m = Baked(copy, Matrix4x4.Scale(door.transform.lossyScale), door.name + " piece");
                    pieces.Add(Piece(root.transform, "Door" + end, m, door.GetComponent<MeshRenderer>().sharedMaterials, Vector3.zero, 150f));
                    break;
                }
            root.AddComponent<PodDebris>().Pieces = pieces.ToArray();
            return root;
        }

        private static Rigidbody Piece(Transform root, string name, Mesh mesh, Material[] skin, Vector3 at, float mass)
        {
            var go = new GameObject(name) { layer = PhysicsLayers.CockpitAndExternal };
            go.transform.SetParent(root, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var materials = new Material[mesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++) materials[i] = skin[Mathf.Min(i, skin.Length - 1)];
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            var box = go.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = mesh.bounds.size;
            box.excludeLayers = ~(int)PhysicsLayers.StaticsMask;       // the ground only
            box.layerOverridePriority = 100;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.angularDamping = 0.25f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.maxAngularVelocity = 10f;
            return rb;
        }

        /// <summary>One side of the hull (x under or over 0), its cut edge showing metal, not holes: every face has a back.</summary>
        private static Mesh Cut(MeshCopy hull, Matrix4x4 m, float side, out Vector3 centre)
        {
            var v = new Builder(hull, m);
            for (int s = 0; s < hull.subs.Count; s++)
                for (int i = 0; i + 2 < hull.subs[s].Length; i += 3)
                {
                    var poly = new List<int> { v.Take(hull.subs[s][i]), v.Take(hull.subs[s][i + 1]), v.Take(hull.subs[s][i + 2]) };
                    var kept = new List<int>();
                    for (int k = 0; k < poly.Count; k++)
                    {
                        int a = poly[k], b = poly[(k + 1) % poly.Count];
                        float da = v.P[a].x * side, db = v.P[b].x * side;
                        if (da >= 0f) kept.Add(a);
                        if (da >= 0f != db >= 0f) kept.Add(v.Between(a, b, da / (da - db)));
                    }
                    for (int k = 1; k + 1 < kept.Count; k++) v.Triangle(s, kept[0], kept[k], kept[k + 1]);
                }
            return v.Mesh("Stealth pod half", hull.subs.Count, true, out centre);
        }

        private static Mesh Baked(MeshCopy src, Matrix4x4 m, string name)
        {
            var v = new Builder(src, m);
            for (int s = 0; s < src.subs.Count; s++)
                for (int i = 0; i + 2 < src.subs[s].Length; i += 3) v.Triangle(s, v.Take(src.subs[s][i]), v.Take(src.subs[s][i + 1]), v.Take(src.subs[s][i + 2]));
            return v.Mesh(name, src.subs.Count, false, out _);
        }

        private sealed class Builder
        {
            internal readonly List<Vector3> P = new List<Vector3>();
            private readonly List<Vector3> _n = new List<Vector3>();
            private readonly List<Vector2> _uv = new List<Vector2>(), _uv2 = new List<Vector2>();
            private readonly List<Color> _colours = new List<Color>();
            private readonly Dictionary<int, int> _taken = new Dictionary<int, int>();
            private readonly Dictionary<int, List<int>> _subs = new Dictionary<int, List<int>>();
            private readonly MeshCopy _src;
            private readonly Matrix4x4 _m, _nm;

            internal Builder(MeshCopy src, Matrix4x4 m) { _src = src; _m = m; _nm = m.inverse.transpose; }

            internal int Take(int i)
            {
                if (_taken.TryGetValue(i, out int k)) return k;
                _taken[i] = k = P.Count;
                P.Add(_m.MultiplyPoint3x4(_src.p[i])); _n.Add(_nm.MultiplyVector(_src.n[i]).normalized); _uv.Add(_src.uv[i]);
                if (_src.uv2 != null) _uv2.Add(_src.uv2[i]);
                if (_src.colours != null) _colours.Add(_src.colours[i]);
                return k;
            }

            internal int Between(int a, int b, float t)
            {
                P.Add(Vector3.Lerp(P[a], P[b], t)); _n.Add(Vector3.Lerp(_n[a], _n[b], t).normalized); _uv.Add(Vector2.Lerp(_uv[a], _uv[b], t));
                if (_uv2.Count > 0) _uv2.Add(Vector2.Lerp(_uv2[a], _uv2[b], t));
                if (_colours.Count > 0) _colours.Add(Color.Lerp(_colours[a], _colours[b], t));
                return P.Count - 1;
            }

            internal void Triangle(int sub, int a, int b, int c)
            {
                if (!_subs.TryGetValue(sub, out var l)) _subs[sub] = l = new List<int>();
                l.Add(a); l.Add(b); l.Add(c);
            }

            internal Mesh Mesh(string name, int subs, bool backs, out Vector3 centre)
            {
                var b = new Bounds(P[0], Vector3.zero);
                foreach (var l in _subs.Values) foreach (int i in l) b.Encapsulate(P[i]);
                centre = backs ? b.center : Vector3.zero;                                    // the doors turn about their hinge line's frame
                for (int i = 0; i < P.Count; i++) P[i] -= centre;
                int count = P.Count;
                if (backs) for (int i = 0; i < count; i++) { P.Add(P[i]); _n.Add(-_n[i]); _uv.Add(_uv[i]); if (_src.uv2 != null) _uv2.Add(_uv2[i]); if (_src.colours != null) _colours.Add(_colours[i]); }
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset };
                mesh.SetVertices(P); mesh.SetNormals(_n); mesh.SetUVs(0, _uv);
                if (_src.uv2 != null) mesh.SetUVs(1, _uv2);
                if (_src.colours != null) mesh.SetColors(_colours);
                mesh.subMeshCount = subs;
                for (int s = 0; s < subs; s++)
                {
                    var l = _subs.TryGetValue(s, out var have) ? new List<int>(have) : new List<int>();
                    if (backs && s == subs - 1)                                              // the backs in the last material: bare structure
                        foreach (var from in _subs.Values) for (int i = 0; i + 2 < from.Count; i += 3) { l.Add(from[i] + count); l.Add(from[i + 2] + count); l.Add(from[i + 1] + count); }
                    mesh.SetTriangles(l, s);
                }
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
