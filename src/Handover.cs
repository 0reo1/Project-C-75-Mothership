// Seeing a Hammerhead leave its pod or bay without a jump.
// The game drops the drone in the mount down its rail, then takes it away and puts a real aircraft in its place. Two things
// show there. The drone in the mount stands still from the end of the rail to the next physics step. And everything that
// flies is drawn a step behind, between its last two places, but an aircraft that is new has no last place yet: for two or
// three frames it is drawn a whole step ahead of the Mercator, some three metres at 180 m/s, and then falls back.
//   RailEnd    keeps the drone in the mount falling until it is taken away
//   Handover   draws the new aircraft where the one in the mount would be by then, and lets it ease over to its own place
// Only what is drawn is changed, never where the drone is. Runs where the drone is made (the host).
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    /// <summary>On a drone's mount: how it moves down its rail, and on after the rail ends.</summary>
    [DefaultExecutionOrder(5000)]
    internal sealed class RailEnd : MonoBehaviour
    {
        internal MountedUnit Unit = null!;
        internal Deck.Bay Bay = null!;
        /// <summary>Its velocity down the rail, in the frame of what it hangs on (m/s), and when it was last moved.</summary>
        internal Vector3 Velocity;
        internal float At = -1f;
        private Vector3 _last;
        private int _frame = -1;

        private void LateUpdate()
        {
            var t = Unit.transform;
            if (Unit.ammo > 0 || Bay.Loading || Bay.Arm.Out) { Velocity = Vector3.zero; At = -1f; _last = t.localPosition; _frame = Time.frameCount; return; }
            if (_frame == Time.frameCount - 1 && Time.deltaTime > 0f)
            {
                var step = t.localPosition - _last;
                if (step.sqrMagnitude > 1e-10f) Velocity = step / Time.deltaTime;
                else if (Velocity != Vector3.zero) t.localPosition += Velocity * Time.deltaTime;         // the end of the rail: on as before
            }
            if (Velocity != Vector3.zero) At = Time.time;
            _last = t.localPosition;
            _frame = Time.frameCount;
        }
    }

    [DefaultExecutionOrder(6000)]
    internal sealed class Handover : MonoBehaviour
    {
        private const float Ease = 0.35f;
        private Transform _frame = null!;                               // what the mount hangs on
        private Vector3 _place, _velocity, _off;
        private float _at, _made, _settled = -1f;
        private readonly List<(MeshRenderer r, MeshFilter of, Matrix4x4 before, bool any)> _drawn = new List<(MeshRenderer, MeshFilter, Matrix4x4, bool)>();
        private readonly List<Material> _materials = new List<Material>();
        private MaterialPropertyBlock _block = null!;

        /// <summary>By how much it is drawn off its own place now (world; the self-test adds it).</summary>
        internal Vector3 Off { get; private set; }

        internal static void Begin(Aircraft drone, MountedUnit from)
        {
            var rail = from.GetComponent<RailEnd>();
            if (GameManager.IsHeadless || rail == null || rail.At < 0f || from.transform.parent == null) return;
            var h = drone.gameObject.AddComponent<Handover>();
            h._frame = from.transform.parent;
            h._place = h._frame.InverseTransformPoint(drone.transform.position);
            h._velocity = rail.Velocity;
            h._at = rail.At;
            h._made = Time.fixedTime;
        }

        private void Start()
        {
            _block = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<MeshRenderer>())
                if (r.enabled && r.sharedMaterial != null && r.sharedMaterial != GameAssets.i.LoDMat && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null)
                    Add(r, f);
        }

        /// <summary>One more thing on it that is drawn with it: what is put on it in the same moment, too (its markings).</summary>
        internal void Add(MeshRenderer r, MeshFilter of)
        {
            r.forceRenderingOff = true;
            _drawn.Add((r, of, default, false));
        }

        private void LateUpdate()
        {
            if (_frame == null) { Destroy(this); return; }
            var should = _frame.TransformPoint(_place + _velocity * (Time.time - _at));
            if (_settled < 0f)
            {
                Off = should - transform.position;
                if (Time.fixedTime - _made > Time.fixedDeltaTime * 1.5f)                               // it has its last two places
                {
                    _settled = Time.time;
                    _off = _frame.InverseTransformVector(Off);
                    if (_off.magnitude > 1.5f) { Destroy(this); return; }                              // something hit it: as it is
                }
            }
            else
            {
                float k = (Time.time - _settled) / Ease;
                if (k >= 1f) { Destroy(this); return; }
                Off = _frame.TransformVector(_off * (1f - Mathf.SmoothStep(0f, 1f, k)));
            }
            var move = Matrix4x4.Translate(Off);
            for (int i = 0; i < _drawn.Count; i++)
            {
                var (r, of, before, any) = _drawn[i];
                var mesh = of != null ? of.sharedMesh : null;
                if (r == null || mesh == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var now = move * r.localToWorldMatrix;
                r.GetSharedMaterials(_materials);
                r.GetPropertyBlock(_block);
                for (int m = 0; m < mesh.subMeshCount && _materials.Count > 0; m++)
                {
                    var material = _materials[Mathf.Min(m, _materials.Count - 1)];
                    if (material == null) continue;
                    var with = new RenderParams(material)
                    {
                        layer = r.gameObject.layer, renderingLayerMask = r.renderingLayerMask, shadowCastingMode = r.shadowCastingMode, receiveShadows = r.receiveShadows,
                        lightProbeUsage = r.lightProbeUsage, reflectionProbeUsage = r.reflectionProbeUsage, motionVectorMode = r.motionVectorGenerationMode, matProps = _block
                    };
                    Graphics.RenderMesh(with, mesh, m, now, any ? before : now);
                }
                _drawn[i] = (r, of!, now, true);
            }
        }

        private void OnDestroy()
        {
            Off = Vector3.zero;
            foreach (var d in _drawn) if (d.r != null) d.r.forceRenderingOff = false;
        }
    }
}
