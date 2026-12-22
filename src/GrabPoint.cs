// What the Mercator's clamp takes hold of on a Hammerhead's back. In flight there is only a low, smooth fairing in the drone's
// own skin. Coming home, two doors in it open to the sides, as over an aircraft's refuelling receptacle, and a slim mast,
// shaped like a wing on edge, swings up out of it from lying aft, with a short bar in the yoke on top. The drones in the bays
// have it too. The model is built by tools/arm_model.py.
using System.Linq;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class GrabPoint : MonoBehaviour
    {
        // as in tools/arm_model.py
        internal const float High = 0.413f;                                      // the bar over the mast's hinge, raised
        internal static readonly Vector3 At = new Vector3(0f, 0.485f, -0.3f);    // that hinge, from the drone's origin: just under its skin, over the wings
        private static readonly Vector3 DoorHinge = new Vector3(0.092f, 0.0761f, -0.18f);
        private const float DoorSlope = 4.42f, DoorOpen = 104f, Lying = -90f, Seconds = 1.7f;

        /// <summary>The middle of the raised bar, in the world: what the clamp takes hold of.</summary>
        internal Vector3 Bar => transform.TransformPoint(0f, High, 0f);
        /// <summary>0 shut .. 1 up.</summary>
        internal float Up { get; private set; }

        private Transform _mast = null!, _left = null!, _right = null!;
        private MeshRenderer? _hull;
        private MeshRenderer[] _skins = new MeshRenderer[0];
        private float _to, _from, _look;

        /// <summary>The grab point of this drone; given one if it has none.</summary>
        internal static GrabPoint Fit(Transform drone, Vector3 origin = default)
        {
            var had = drone.GetComponentInChildren<GrabPoint>(true);
            if (had != null) return had;
            var go = new GameObject("Grab point") { layer = PhysicsLayers.CockpitAndExternal };
            go.transform.SetParent(drone, false);
            go.transform.localPosition = origin + At;
            var g = go.AddComponent<GrabPoint>();
            var fairing = Model.Piece("grab_fairing", go.transform);
            (g._left, g._right, g._mast) = (Model.Piece("grab_door_l", go.transform), Model.Piece("grab_door_r", go.transform), Model.Piece("grab_mast", go.transform));
            g._left.localPosition = Vector3.Scale(DoorHinge, new Vector3(-1f, 1f, 1f));
            g._right.localPosition = DoorHinge;
            // the drone's own skin on it, whichever livery it wears
            g._hull = drone.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.sharedMesh != null && m.sharedMesh.name.StartsWith("UCAV1_fuselage") && m.GetComponent<MeshRenderer>() is MeshRenderer r && r.sharedMaterials.Any(IsSkin))?.GetComponent<MeshRenderer>();
            g._skins = new[] { fairing, g._left, g._right }.Select(t => t.GetComponent<MeshRenderer>()).ToArray();
            g.Dress();
            g.Pose();
            return g;
        }

        private static bool IsSkin(Material? m) => m != null && m.name.StartsWith("UCAV1_skin");

        private void Dress()
        {
            var skin = _hull != null ? _hull.sharedMaterials.FirstOrDefault(IsSkin) : null;
            if (skin == null) return;
            foreach (var r in _skins)
            {
                var all = r.sharedMaterials;
                int k = System.Array.FindIndex(all, m => IsSkin(m) || m == Model.Skin);
                if (k < 0 || all[k] == skin) continue;
                all[k] = skin;
                r.sharedMaterials = all;
            }
        }

        internal void Set(bool raised, bool instant = false, float delay = 0f)
        {
            _to = raised ? 1f : 0f;
            _from = Time.time + delay;
            if (instant) { Up = _to; Pose(); }
        }

        private void Update()
        {
            if (Time.time > _look) { _look = Time.time + 1f; Dress(); }          // the game puts a livery on a while after the drone is there
            if (Up == _to || Time.time < _from) return;
            Up = Mathf.MoveTowards(Up, _to, Time.deltaTime / Seconds);
            Pose();
        }

        /// <summary>The doors first, the mast as soon as it has room; down the other way round.</summary>
        private void Pose()
        {
            float doors = Mathf.SmoothStep(0f, 1f, Up / 0.4f) * DoorOpen, mast = Mathf.SmoothStep(0f, 1f, (Up - 0.3f) / 0.7f);
            _mast.localRotation = Quaternion.Euler(Mathf.Lerp(Lying, 0f, mast), 0f, 0f);
            _left.localRotation = Quaternion.Euler(-DoorSlope, 0f, 0f) * Quaternion.Euler(0f, 0f, doors);
            _right.localRotation = Quaternion.Euler(-DoorSlope, 0f, 0f) * Quaternion.Euler(0f, 0f, -doors);
        }
    }
}
