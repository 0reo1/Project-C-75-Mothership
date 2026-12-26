// The self-test's part "turrets": the Guardian's two lasers sit in its skin. Measured on the models that are drawn, all round each turret's
// foot, in level flight and in turns; pictures of both from near by. And the lower one goes with the nose it sat on.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private IEnumerator TurretsTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Pods(sets, Hammerheads.Guardian, Hammerheads.Guardian), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            var d = f.Out.FirstOrDefault(x => x.Kind == Hammerheads.Guardian);
            if (d == null || d.Lasers.Length != 2) { Fail("no Guardian with two lasers"); yield break; }
            var craft = d.Craft;
            for (float t0 = Time.time; Time.time - t0 < 20f && d.Lasers.Any(l => l.Out < 1f);) yield return null;
            if (d.Lasers.Any(l => l.Out < 1f)) Fail("a laser doesn't come out");

            // what is drawn of the drone, and the foot of each turret: the lowest ring of its model, and the top of the bevel above that
            var skin = craft.partLookup.Where(p => p != null).Select(p => p.GetComponent<MeshFilter>()).Where(m => m != null && m.sharedMesh != null).Select(m => (at: m.transform, mesh: Read(m.sharedMesh))).ToList();
            Vector3[] Ring(LaserBall l, float from, float to)
            {
                var turret = l.GetComponentInChildren<Turret>(true).transform;
                var model = turret.GetComponentsInChildren<MeshFilter>(true).First(m => m.transform.parent == turret);
                float low = float.MaxValue;
                var points = Read(model.sharedMesh).points.Select(p => turret.InverseTransformPoint(model.transform.TransformPoint(p))).ToArray();
                foreach (var p in points) low = Mathf.Min(low, p.z);
                return points.Where(p => p.z >= low + from - 0.001f && p.z <= low + to + 0.001f && new Vector2(p.x, p.y).magnitude > 0.15f).ToArray();
            }
            // how far a point is above the skin, along the way the turret comes out (m); less than nothing: inside
            float Above(Vector3 p, Vector3 up)
            {
                float best = float.MaxValue;
                Vector3 from = p + up * 0.5f;
                foreach (var (at, mesh) in skin)
                {
                    if (at == null) continue;
                    Vector3 o = at.InverseTransformPoint(from), w = at.InverseTransformDirection(-up);
                    for (int i = 0; i < mesh.triangles.Length; i += 3)
                    {
                        Vector3 v = mesh.points[mesh.triangles[i]], e = mesh.points[mesh.triangles[i + 1]] - v, g = mesh.points[mesh.triangles[i + 2]] - v, h = Vector3.Cross(w, g);
                        float det = Vector3.Dot(e, h);
                        if (det > -1e-10f && det < 1e-10f) continue;
                        Vector3 s = o - v, q = Vector3.Cross(s, e);
                        float x = Vector3.Dot(s, h) / det, y = Vector3.Dot(w, q) / det, t = Vector3.Dot(g, q) / det;
                        if (x >= 0f && y >= 0f && x + y <= 1f && t > 0f && t < best) best = t;
                    }
                }
                return best - 0.5f;
            }
            var feet = d.Lasers.Select(l => (l, foot: Ring(l, 0f, 0f), bevel: Ring(l, 0.03f, 0.03f))).ToList();
            var worst = new Dictionary<LaserBall, float>();
            void Measure(string when)
            {
                foreach (var (l, foot, bevel) in feet)
                {
                    var turret = l.GetComponentInChildren<Turret>(true).transform;
                    float[] Off(Vector3[] ring) => ring.Select(p => Above(turret.TransformPoint(p), turret.forward) * 100f).ToArray();
                    float[] low = Off(foot), high = Off(bevel);
                    if (low.Length == 0 || high.Length == 0) { Fail("the turret's foot isn't found"); continue; }
                    worst[l] = Mathf.Max(worst.TryGetValue(l, out float was) ? was : -100f, low.Max());
                    Line($"  {when}, {(l.Top ? "upper" : "lower")}: foot {low.Min():0.0} to {low.Max():0.0} cm from the skin, the bevel's top {high.Min():0.0} to {high.Max():0.0} ({low.Length} and {high.Length} points)");
                }
            }
            Measure("level");
            foreach (var l in d.Lasers)
            {
                string which = l.Top ? "upper" : "lower";
                var at = craft.transform.InverseTransformPoint(l.Lens);
                var ways = l.Top ? new[] { ("left", -1.5f, 0.12f, 0.2f), ("right", 1.5f, 0.12f, 0.2f), ("ahead", 0.5f, 0.25f, 1.6f), ("behind", -0.6f, 0.3f, -1.5f) }
                                 : new[] { ("left", -1.5f, -0.06f, 0.1f), ("right", 1.5f, -0.06f, 0.1f), ("ahead", 0.5f, -0.2f, 1.6f), ("behind", -0.6f, -0.25f, -1.5f) };
                foreach (var (name, x, y, z) in ways) yield return Still($"turret {which} {name}", craft.transform, at + new Vector3(x, y, z), at, 34f);
            }
            yield return Still("turrets both", craft.transform, new Vector3(-5.5f, 0.3f, 3.6f), new Vector3(0f, 0f, 1.9f), 42f);

            // hard turns: the nose is a body of its own on a joint
            for (int k = 0; k < 8 && craft != null && !craft.disabled; k++)
            {
                if (k % 4 == 0) Stick = new Vector3(0f, 0f, k == 0 ? 55f : -55f);
                yield return new WaitForSeconds(2.5f);
                Measure($"turning, {craft.gForce:0.0} g");
            }
            Stick = Course.Free;
            foreach (var w in worst) if (w.Value > -0.5f) Fail($"the {(w.Key.Top ? "upper" : "lower")} laser isn't in the skin: {w.Value:0.0} cm");

            // the nose comes off: nothing may stay where it was
            var lower = d.Lasers.First(l => !l.Top);
            var nose = craft!.partLookup.FirstOrDefault(p => p != null && p.name == "nose");
            if (nose == null) { Fail("the Hammerhead has no nose"); yield break; }
            craft.BreakPart(nose.id, craft.rb.linearVelocity, Vector3.up);
            yield return new WaitForSeconds(0.5f);
            bool drawn = lower != null && lower.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && r.name.EndsWith(" model"));
            Line($"  without its nose: the lower laser is {(lower == null ? "gone" : drawn ? "still THERE" : "not drawn")}{(lower != null && lower.Ready ? ", and would shoot" : "")}");
            if (drawn || lower != null && lower.Ready) Fail("the lower laser stays in the air without the nose");
            if (craft != null && lower != null) yield return Still("turret without nose", craft.transform, new Vector3(-3.5f, -0.4f, 5f), new Vector3(0f, -0.3f, 2.4f), 45f);
            Release();
        }
    }
}
