// The arrestor arm's model: src/arm.bin, written by tools/arm_model.py (which has the format), and its texture, painted by
// tools/arm_skin.py in the colours of the C-75's hold and gear. The material is a copy of the hold's own, so the arm is lit,
// shaded and fogged as the bay around it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class Model
    {
        private static readonly Dictionary<string, (Mesh mesh, Material[] materials)> Pieces = new Dictionary<string, (Mesh, Material[])>();

        /// <summary>Stands in for the drone's own skin until a grab point is on a drone.</summary>
        internal static Material? Skin;

        internal static Transform Piece(string name, Transform parent)
        {
            var (mesh, materials) = Pieces[name];
            var go = new GameObject(name) { layer = PhysicsLayers.CockpitAndExternal };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            return go.transform;
        }

        internal static void Load(GameObject mercator)
        {
            if (Pieces.Count > 0) return;
            var paints = Paints(mercator);
            using var stream = typeof(Model).Assembly.GetManifestResourceStream("arm.bin") ?? throw new InvalidOperationException("the arrestor arm's model isn't in the plugin");
            using var r = new BinaryReader(stream);
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                string name = Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
                int count = r.ReadInt32();
                var p = new Vector3[count]; var nrm = new Vector3[count]; var uv = new Vector2[count];
                for (int i = 0; i < count; i++)
                {
                    p[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    nrm[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                }
                var subs = new List<int[]>(); var mats = new List<Material>();
                for (int m = 0; m < paints.Length; m++)                          // on the arm's texture, and in the drone's skin
                {
                    var t = new int[r.ReadInt32()];
                    for (int i = 0; i < t.Length; i++) t[i] = r.ReadUInt16();
                    if (t.Length > 0) { subs.Add(t); mats.Add(paints[m]); }
                }
                var mesh = new Mesh { name = "Arrestor arm " + name, vertices = p, normals = nrm, uv = uv, subMeshCount = subs.Count, hideFlags = HideFlags.HideAndDontSave };
                for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                Pieces[name] = (mesh, mats.ToArray());
            }
        }

        /// <summary>The arm's own material, and what stands in for the drone's skin: the order of the model's two lists of triangles.</summary>
        private static Material[] Paints(GameObject mercator)
        {
            if (GameManager.IsHeadless) return new Material[2];                 // a server without a screen has no paint, and needs none
            var all = mercator.GetComponentsInChildren<MeshRenderer>(true).SelectMany(x => x.sharedMaterials).Where(m => m != null).Distinct().ToList();
            // one that is lit with a normal, a metal and a shade picture, as this one is: the hold's
            string[] needs = { "_NORMALMAP", "_METALLICSPECGLOSSMAP", "_OCCLUSIONMAP" };
            var from = all.Where(m => m.HasProperty("_BaseMap") && needs.All(m.IsKeywordEnabled) && !m.IsKeywordEnabled("_ALPHATEST_ON")).OrderBy(m => m.name.StartsWith("CargoHold") ? 0 : 1).FirstOrDefault() ?? throw new InvalidOperationException("the Mercator has no material to make the arm's from");
            var b = Picture.Read("arm_base.jpg", out int w, out int h);
            var n = Picture.Read("arm_normal.jpg", out int wn, out int hn);
            var s = Picture.Read("arm_surface.jpg", out int ws, out int hs);
            var arm = new Material(from) { name = "Arrestor arm", hideFlags = HideFlags.HideAndDontSave };
            void Put(string property, Texture2D t) { if (!arm.HasProperty(property)) return; arm.SetTexture(property, t); arm.SetTextureScale(property, Vector2.one); arm.SetTextureOffset(property, Vector2.zero); }
            var colour = Picture.Make("Arrestor arm colour", b, w, h, false);
            Put("_BaseMap", colour); Put("_MainTex", colour);
            Put("_BumpMap", Picture.Make("Arrestor arm normal", Picture.Map(n, Picture.Normal), wn, hn, true));
            Put("_OcclusionMap", Picture.Make("Arrestor arm shade", Picture.Map(n, c => new Color32(c.b, c.b, c.b, 255)), wn, hn, true));
            Put("_MetallicGlossMap", Picture.Make("Arrestor arm metal", Picture.Map(s, c => new Color32(c.r, c.r, c.r, c.g)), ws, hs, true));
            foreach (var c in new[] { "_BaseColor", "_Color" }) if (arm.HasProperty(c)) arm.SetColor(c, Color.white);
            foreach (var f in new[] { "_Smoothness", "_BumpScale", "_OcclusionStrength" }) if (arm.HasProperty(f)) arm.SetFloat(f, 1f);
            Skin = new Material(arm) { name = "Arrestor arm skin", hideFlags = HideFlags.HideAndDontSave };
            return new[] { arm, Skin };
        }
    }
}
