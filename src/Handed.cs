// What a drone brings along when the clamp takes it. From that moment the bay's own copy hangs there in its place, new and silent: so the engine runs down beside it, and the
// holes it came home with are still there, until it has been made ready.
using System.Linq;
using UnityEngine;

namespace MercatorStealthPods
{
    /// <summary>The engine of a drone that was just taken aboard, running down.</summary>
    internal sealed class RunDown : MonoBehaviour
    {
        private const float Seconds = 2.8f;
        private (AudioSource source, float volume, float pitch)[] _all = new (AudioSource, float, float)[0];
        private float _t;
        /// <summary>For the self-test: how many sounds the last one had.</summary>
        internal static int Last;

        internal static void Take(Unit drone, Transform to)
        {
            Last = 0;
            if (GameManager.IsHeadless) return;
            // (in flight its parts aren't under it)
            var playing = drone.partLookup.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<AudioSource>()).Concat(drone.GetComponentsInChildren<AudioSource>()).Distinct()
                               .Where(s => s.isPlaying && s.loop && s.clip != null && s.volume > 0.01f).ToList();
            if (playing.Count == 0) return;
            var go = new GameObject("Engine running down");
            go.transform.SetParent(to, false);
            var run = go.AddComponent<RunDown>();
            run._all = playing.Select(s =>
            {
                var its = new GameObject(s.name);
                its.transform.SetParent(go.transform, false);
                its.transform.position = s.transform.position;
                var c = its.AddComponent<AudioSource>();
                (c.playOnAwake, c.loop, c.clip, c.volume, c.pitch, c.dopplerLevel, c.spatialBlend, c.spread, c.priority) = (false, true, s.clip, s.volume, s.pitch, 0f, s.spatialBlend, s.spread, s.priority);
                (c.minDistance, c.maxDistance, c.rolloffMode, c.outputAudioMixerGroup, c.bypassListenerEffects, c.bypassEffects) = (s.minDistance, s.maxDistance, s.rolloffMode, s.outputAudioMixerGroup, s.bypassListenerEffects, s.bypassEffects);
                if (s.rolloffMode == AudioRolloffMode.Custom) c.SetCustomCurve(AudioSourceCurveType.CustomRolloff, s.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
                c.time = Mathf.Min(s.time, s.clip.length * 0.99f);
                c.Play();
                return (c, s.volume, s.pitch);
            }).ToArray();
            Last = run._all.Length;
        }

        private void Update()
        {
            _t += Time.deltaTime / Seconds;
            if (_t >= 1f) { Destroy(gameObject); return; }
            foreach (var (s, volume, pitch) in _all) (s.volume, s.pitch) = (volume * (1f - _t) * (1f - _t), pitch * Mathf.Lerp(1f, 0.35f, _t));
        }

        private void OnDisable() => Destroy(gameObject);
    }

    /// <summary>The damage on its skin, on the copy that hangs in the bay.</summary>
    internal static class Scars
    {
        private static readonly int HitPoints = Shader.PropertyToID("_HitPoints");

        /// <summary>How many parts of it show some.</summary>
        internal static int Put(Unit drone, MountedUnit copy)
        {
            if (GameManager.IsHeadless) return 0;
            int n = 0;
            var skins = copy.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var r in drone.partLookup.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<MeshRenderer>()).Distinct())
            {
                var m = r.sharedMaterial;
                if (m == null || !m.HasProperty(HitPoints) || m.GetFloat(HitPoints) > 97f) continue;
                // (left and right can have the same name: the one on that side)
                var at = drone.transform.InverseTransformPoint(r.transform.position);
                var same = skins.Where(s => s.name == r.name).OrderBy(s => Vector3.Distance(copy.transform.InverseTransformPoint(s.transform.position), at)).FirstOrDefault();
                if (same == null) continue;
                var block = new MaterialPropertyBlock();
                block.SetFloat(HitPoints, m.GetFloat(HitPoints));
                same.SetPropertyBlock(block);
                n++;
            }
            return n;
        }

        internal static void Clear(MountedUnit copy) { foreach (var r in copy.GetComponentsInChildren<MeshRenderer>(true)) if (r.HasPropertyBlock()) r.SetPropertyBlock(null); }
    }
}
