// The stealth pod: this mod's own model, src/pod.bin, written by tools/pod_model.py (which has the format), drawn round the folded
// Hammerhead. Everything on it is the game's: the paint is the Mercator's skin (PodPaint.cs puts the livery on), the inside is
// the structure the Mercator's own bays are lined with, the doors are the game's bay doors with the Mercator's sounds.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class PodModel
    {
        internal const string HullName = "Mercator StealthPod";

        private static GameObject? _first;

        /// <summary>A pod with its doors shut, its origin where the pylon meets it; all share their meshes.</summary>
        internal static GameObject Make(GameObject mercator, Transform shelf, Transform parent, float open, float close)
        {
            if (_first == null) _first = Build(mercator, shelf, open, close);
            var pod = UnityEngine.Object.Instantiate(_first, parent);
            pod.name = "Stealth pod";
            pod.transform.localPosition = Vector3.zero;
            pod.transform.localRotation = Quaternion.identity;
            return pod;
        }

        private static GameObject Build(GameObject mercator, Transform parent, float open, float close)
        {
            var materials = mercator.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().ToList();
            bool seen = !GameManager.IsHeadless;                                // a server without a screen has no paint, and needs none
            var skin = seen ? materials.FirstOrDefault(m => m.HasProperty("_Livery")) ?? throw new InvalidOperationException("the Mercator has no painted skin") : null;
            var inside = seen ? materials.FirstOrDefault(m => m.name.StartsWith("aircraft_structure")) ?? throw new InvalidOperationException("the Mercator's bay lining wasn't found") : null;
            var pod = new GameObject("Stealth pod") { layer = PhysicsLayers.CockpitAndExternal };
            pod.transform.SetParent(parent, false);

            var like = mercator.GetComponentsInChildren<BayDoor>(true).FirstOrDefault(d => Field<AudioClip>(d, "openStartSound") != null && Field<AudioSource>(d, "doorAudioSource") != null);
            AudioSource? sound = null;
            if (like != null)
            {
                var from = Field<AudioSource>(like, "doorAudioSource")!;
                sound = pod.AddComponent<AudioSource>();
                (sound.playOnAwake, sound.loop, sound.outputAudioMixerGroup, sound.volume, sound.pitch, sound.spatialBlend) = (false, false, from.outputAudioMixerGroup, from.volume * 0.8f, 1.15f, from.spatialBlend);
                (sound.minDistance, sound.maxDistance, sound.rolloffMode, sound.dopplerLevel, sound.spread) = (from.minDistance, from.maxDistance, from.rolloffMode, from.dopplerLevel, from.spread);
            }

            using var stream = typeof(PodModel).Assembly.GetManifestResourceStream("pod.bin") ?? throw new InvalidOperationException("the pod's model isn't in the plugin");
            using var r = new BinaryReader(stream);
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                string name = Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
                var at = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                int count = r.ReadInt32();
                var p = new Vector3[count]; var nrm = new Vector3[count]; var uv = new Vector2[count]; var light = new Color[count];
                for (int i = 0; i < count; i++)
                {
                    p[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    nrm[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    float s = r.ReadSingle();
                    light[i] = new Color(s, s, s, 1f);
                }
                bool door = name != "hull";
                var mesh = new Mesh { name = door ? "Mercator pod door" : HullName, vertices = p, normals = nrm, uv = uv, colors = light, subMeshCount = 2, hideFlags = HideFlags.HideAndDontSave };
                for (int m = 0; m < 2; m++)
                {
                    var t = new int[r.ReadInt32()];
                    for (int i = 0; i < t.Length; i++) t[i] = r.ReadUInt16();
                    mesh.SetTriangles(t, m);
                }
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                var go = new GameObject(name == "door_l" ? "Door_L" : name == "door_r" ? "Door_R" : "Hull") { layer = PhysicsLayers.CockpitAndExternal };
                go.transform.SetParent(pod.transform, false);
                go.transform.localPosition = at;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { skin!, inside! };
                if (!door) continue;
                var d = go.AddComponent<BayDoor>();
                Set(d, "hingeAngle", at.x < 0f ? -90f : 90f);
                Set(d, "openSpeed", open);
                Set(d, "closeSpeed", close);
                if (sound == null) continue;
                Set(d, "doorAudioSource", sound);
                Set(d, "openStartSound", Field<AudioClip>(like!, "openStartSound")!);
                Set(d, "closeStartSound", Field<AudioClip>(like!, "closeStartSound") ?? Field<AudioClip>(like!, "openStartSound")!);
            }
            return pod;
        }

        private static T? Field<T>(BayDoor d, string name) where T : class => AccessTools.Field(typeof(BayDoor), name).GetValue(d) as T;
        private static void Set(BayDoor d, string name, object value) => AccessTools.Field(typeof(BayDoor), name).SetValue(d, value);
    }
}
