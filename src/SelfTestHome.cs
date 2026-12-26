// The heart of the film about 1.2, and its second half: they come home, are caught, hoisted in and rearmed; there is another mothership; the pilot goes through all the classes there are;
// and number 5, that came home as a Hive, goes out again as an Interceptor and shoots it down. One drone, one light, one thing after the other.
// "mission cold front,film,takes[,draft],story orders|home|list|classes|again|strike". Before a take there are looks ("look" among the parts): time stands still, and the camera
// is tried in many places. And whatever is filmed, the lens is watched: it may not be inside anything, or touch it (Lens).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        // ---------- the lens ----------

        /// <summary>What the lens is inside of on purpose (part of the mesh's name), a pod for one.</summary>
        private string _within = "";
        private readonly Dictionary<Mesh, MeshCopy?> _meshes = new Dictionary<Mesh, MeshCopy?>();
        private static readonly Vector3[] Round_ = Enumerable.Range(0, 26).Select(i => { float y = 1f - 2f * (i + 0.5f) / 26f, r = Mathf.Sqrt(1f - y * y), a = i * 2.39996f; return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }).ToArray();

        /// <summary>
        /// How near the lens is to what is drawn (m), to what, and whether it is inside of something: then most of what it sees first is seen from behind. (Once a whole shot was
        /// filmed from within a drone's nose: from there one sees right through it, and a strange blue thing.)
        /// </summary>
        private (float near, string what, bool inside) Lens(Vector3 eye)
        {
            var about = new List<(string name, MeshCopy m, Vector3 at, float size, bool mirrored, Transform of, bool round)>();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.sharedMaterial == null || r.sharedMaterial.renderQueue > 2600) continue;
                var b = r.bounds; float off = b.SqrDistance(eye); if (b.size.magnitude > 160f || off > 2.6f) continue;
                if (!r.TryGetComponent<MeshFilter>(out var f) || f.sharedMesh == null || (_within != "" && f.sharedMesh.name.Contains(_within))) continue;
                if (!_meshes.TryGetValue(f.sharedMesh, out var m)) { try { m = MeshCopy.Read(f.sharedMesh); } catch (Exception e) { Line($"    the mesh {f.sharedMesh.name} can't be read: {e.Message}"); m = null; } _meshes[f.sharedMesh] = m; }
                if (m == null) continue;
                var s = r.transform.lossyScale;
                about.Add((f.sharedMesh.name, m, r.transform.InverseTransformPoint(eye), (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f, s.x * s.y * s.z < 0f, r.transform, off <= 0f));
            }
            float near = 99f; string what = "nothing"; int behind = 0, hits = 0;
            foreach (var a in about)
            {
                var p = a.m.p; var t = a.m.tris;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    // (what is further off than the nearest so far by its first corner and its longest side needs no closer look)
                    Vector3 one = p[t[i]], two = p[t[i + 1]], three = p[t[i + 2]]; float side = Mathf.Sqrt(Mathf.Max((two - one).sqrMagnitude, (three - one).sqrMagnitude)); if (((one - a.at).magnitude - side) * a.size > near) continue;
                    float d = (Nearest(a.at, one, two, three) - a.at).sqrMagnitude * a.size * a.size;
                    if (d < near * near) (near, what) = (Mathf.Sqrt(d), a.name);
                }
            }
            // (inside of something one is only where it is round about one)
            if (about.Any(a => a.round)) foreach (var way in Round_)
            {
                float first = 40f; bool back = false;
                foreach (var a in about)
                {
                    if (!a.round) continue;
                    var w = a.of.InverseTransformVector(way); var p = a.m.p; var t = a.m.tris;
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 v0 = p[t[i]], e1 = p[t[i + 1]] - v0, e2 = p[t[i + 2]] - v0, h = Vector3.Cross(w, e2); float det = Vector3.Dot(e1, h);
                        if (det > -1e-12f && det < 1e-12f) continue;
                        float inv = 1f / det; var s = a.at - v0; float u = inv * Vector3.Dot(s, h); if (u < 0f || u > 1f) continue;
                        var q = Vector3.Cross(s, e1); float v = inv * Vector3.Dot(w, q); if (v < 0f || u + v > 1f) continue;
                        float far = inv * Vector3.Dot(e2, q); if (far <= 0.0005f || far >= first) continue;
                        (first, back) = (far, Vector3.Dot(Vector3.Cross(e1, e2), w) > 0f != a.mirrored);
                    }
                }
                if (first < 40f) { hits++; if (back) behind++; }
            }
            return (near, what, behind >= 10 && behind > hits * 0.45f);
        }

        /// <summary>The point of a triangle that is nearest to that one.</summary>
        private static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a; float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap); if (d1 <= 0f && d2 <= 0f) return a;
            var bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp); if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2; if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            var cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp); if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6; if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4; if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
            float n = 1f / (va + vb + vc); return a + ab * (vb * n) + ac * (vc * n);
        }

        // ---------- looking for the place ----------

        private static bool Looking => Plugin.SelfTestParts.Value.Split(',').Any(p => p.Trim() == "look");

        /// <summary>Time stands still, and the camera goes from one place to the next: small pictures, look_moment_place.jpg.</summary>
        private IEnumerator Look(string moment, params (string place, Func<View> at)[] views)
        {
            if (!Looking) yield break;
            yield return Outside();
            float scale = Time.timeScale;
            Time.timeScale = 0f;
            Finest(true, 420f);
            var plate = new Plate(960, 540, 1f); var rig = new Rig(plate.Seen);
            // (worked out anew for each drawing, when all is where it is drawn: also with the time standing still an aircraft is drawn up to three metres from where it is reckoned to be)
            Func<View> now = views[0].at; int which = 0; View v = default;
            void Place() { Pull(); v = now(); var (from, to) = Through(which, v.Eye, v.At, v.Fov, v.Roll, 0f, 10f, plate.H); rig.Point(from, to, v.Fov); }
            Application.onBeforeRender += Place;
            foreach (var (place, at) in views)
            {
                now = at;
                for (int i = 0; i < 6; i++) { for (int k = 0; k < 12; k++) ExposureController.UpdateExposure(); yield return new WaitForEndOfFrame(); }
                plate.Begin();
                for (which = 0; which < 4; which++) { yield return new WaitForEndOfFrame(); plate.Add(); }
                which = 0;
                plate.Frame(Path.Combine(_dir, $"look_{moment}_{place}.jpg"), 88);
                var (near, what, inside) = Lens(v.Eye);
                Line($"    look {moment} {place}: {(near < 90f ? $"{near:0.00} m from {what}" : "nothing near")}{(inside ? ", INSIDE of something" : "")}");
            }
            plate.Finish(88);
            Application.onBeforeRender -= Place;
            rig.GiveBack(); plate.Close();
            Finest(false, 0f);
            Time.timeScale = scale;
        }

        /// <summary>The number that goes through the film: whoever hangs in that bay gets it, and gives its own to the one that had it.</summary>
        private const int Hero = 5;
        private static void Named(Deck deck, Deck.Bay bay, int number = Hero)
        {
            int had = bay.Number > 0 ? bay.Number : bay.Planned; if (had == number) return;
            foreach (var b in deck.Bays) if (b != bay && (b.Number > 0 ? b.Number : b.Planned) == number) { if (b.Number > 0) b.Number = had; else b.Planned = had; }
            if (bay.Number > 0) bay.Number = number; else bay.Planned = number;
        }

        // ---------- inside the pod ----------

        /// <summary>A place in a pod, in its own frame: to the right, up, ahead of where it hangs (m).</summary>
        private static Vector3 InPod(Transform hang, float x, float y, float z) => hang.position + hang.right * x + hang.up * y + hang.forward * z;

        private IEnumerator LookIntoThePod(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(43f, 12f, 2700f), Compass(Turned(Sunward, 90f)), Hives_(sets), x => a = x);
            if (a == null) yield break;
            yield return Level(4f);
            var t = a.transform; var deck = a.GetComponent<Deck>(); float o = Sunny(t);
            var pod = deck.Bays.Where(b => b.Pod != null && t.InverseTransformPoint(b.Hardpoint.transform.position).x * o > 0f).OrderByDescending(b => Mathf.Abs(t.InverseTransformPoint(b.Hardpoint.transform.position).x)).First();
            var hang = pod.Hardpoint.transform; Named(deck, pod);
            Line($"  the pod hangs at {t.InverseTransformPoint(hang.position)}, turned {(Quaternion.Inverse(t.rotation) * hang.rotation).eulerAngles}, the sun is on side {o:0}");
            (string, Func<View>)[] Places() => new (string, Func<View>)[]
            {
                ("a_nose_middle", () => new View(InPod(hang, 0f, -0.95f, 5.5f), InPod(hang, 0f, -3.0f, 0.5f), 76f)),
                ("b_nose_left", () => new View(InPod(hang, -0.45f, -0.9f, 5.3f), InPod(hang, 0.05f, -2.6f, 0.4f), 80f)),
                ("d_nose_level", () => new View(InPod(hang, 0f, -1.2f, 5.75f), InPod(hang, 0f, -2.0f, 0f), 72f)),
                ("e_nose_low", () => new View(InPod(hang, 0.3f, -1.7f, 5.5f), InPod(hang, 0f, -1.6f, 0f), 78f)),
                ("f_nose_down", () => new View(InPod(hang, 0f, -0.85f, 5.2f), InPod(hang, 0f, -6f, 1.6f), 84f)),
                ("g_tail_middle", () => new View(InPod(hang, 0f, -0.85f, -5.0f), InPod(hang, 0f, -2.7f, 0f), 78f)),
                ("h_tail_high", () => new View(InPod(hang, 0f, -0.6f, -4.7f), InPod(hang, 0f, -4.2f, 0.5f), 82f)),
                ("i_tail_side", () => new View(InPod(hang, 0.4f, -0.95f, -4.9f), InPod(hang, -0.05f, -2.6f, 0f), 80f)),
            };
            yield return Look("bay1_shut", Places());
            StartCoroutine(LaunchOne(a, pod));
            float t0 = Time.time;
            foreach (var (name, at) in new[] { ("bay2_opening", 0.55f), ("bay3_open", 1.1f), ("bay4_falls", 1.75f), ("bay5_below", 2.3f), ("bay6_away", 3.1f) })
            {
                while (Time.time - t0 < at) yield return new WaitForFixedUpdate();
                var d = Flight.Of(a)!.Out.FirstOrDefault()?.Craft;
                Line($"  {name}: {Time.time - t0:0.00} s after the launch, the drone {(d == null ? "still in the pod" : $"at {hang.InverseTransformPoint(d.transform.position)}")}");
                yield return Look(name, Places());
            }
            Release();
        }

        // ---------- home, and out again as something else ----------

        /// <summary>
        /// Six Hives that have nothing left come home at dusk. Number 5 goes back into the outer pod on the side of the sun: it joins up, slides in under the arm, the clamp shuts, it folds its
        /// wings and is drawn in; is rearmed as an Interceptor, and out it goes again, out of the same pod. ("pick" one take at a time: while one is filmed the next is over.)
        /// </summary>
        private IEnumerator HomeAgain(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(43f, 9f, Said("up ", 2800f)), Compass(Turned(Sunward, Said("off ", 72f))), Hives_(sets), x => a = x);
            if (a == null) yield break;
            yield return Level(4f);
            var t = a.transform; var deck = a.GetComponent<Deck>(); float o = Sunny(t) * (Plugin.SelfTestParts.Value.Contains("shade") ? -1f : 1f);
            var pods = deck.Bays.Where(b => b.Pod != null && t.InverseTransformPoint(b.Hardpoint.transform.position).x * o > 0f).OrderByDescending(b => Mathf.Abs(t.InverseTransformPoint(b.Hardpoint.transform.position).x)).ToList();
            var pod = pods[0]; var hang = pod.Hardpoint.transform; Named(deck, pod);
            Deck.TestReload = 14f;
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            var f = Flight.Of(a)!; var five = f.Out.FirstOrDefault(d => d.Number == Hero)?.Craft;
            if (five == null) { Fail($"no number {Hero}: {string.Join(", ", f.Out.Select(d => d.Number))}"); yield break; }
            var c = five.transform; Vector3 last = c.position;
            Line($"  number {Hero} is a {f.Out.First(d => d.Number == Hero).Name}, marked {Markings.On(five)}; its pod hangs at {t.InverseTransformPoint(hang.position):0.0}, the sun is on side {o:0}");
            yield return new WaitForSeconds(5f);
            Empty(drones, null);
            Vector3 C() { if (five != null && !Deck.Gone.Contains(five)) last = c.position; return last; }
            Vector3 G(float x, float y, float z) => pod.Arm.ClampAt + t.right * (o * x) + t.up * y + t.forward * z;
            Vector3 H(float x, float y, float z) => hang.position + t.right * (o * x) + t.up * y + t.forward * z;
            Vector3 M(float x, float y, float z) => t.TransformPoint(new Vector3(o * x, y, z));
            RecoveryPilot? Pilot() => five == null ? null : deck.Lanes.Select(l => l.Active).FirstOrDefault(p => p != null && p.Drone == five);
            var done = new HashSet<string>(); bool caught = false; float shut = 0f, said = 0f, closed = 0f;
            for (float wall = Time.realtimeSinceStartup + (Draft ? 420f : 3000f); Time.realtimeSinceStartup < wall && !a.disabled;)
            {
                var pilot = Pilot(); int near = deck.Coming.Count(p => p.Guided && p.Distance < 120f);
                var arm = pod.Arm; bool busy = arm.Out || near >= 2;
                Time.timeScale = busy ? 1f : 2.5f;
                if (Time.realtimeSinceStartup > said) { said = Time.realtimeSinceStartup + 6f; Line($"    {near} near, number {Hero}: {(pilot == null ? "not on its way in" : $"leg {pilot.Leg}, {pilot.Off:0.0} m off, {pilot.Distance:0} m away")}, arm {arm.Now}"); }
                // the first of them arrive: from behind and below they come up to it, and its arms swing down
                if (near >= 1 && deck.Bays.Any(b => b.Arm.Out) && done.Add("arrive"))
                    yield return Take("home_arrive", 14f, s => { float k = s / 14f; return new View(Beside(t, o * Mathf.Lerp(74f, 58f, k), Mathf.Lerp(-15f, -11f, k), Mathf.Lerp(34f, 16f, k)), Beside(t, o * 14f, -7f, Mathf.Lerp(-26f, -12f, k)), Mathf.Lerp(40f, 34f, k), 0f, 0.03f); }, shadows: 500f, hand: 0.7f);
                // over the shoulder of number 5: the mothership ahead, its pods open, its arms down, and the others on their way in
                if (pilot != null && pilot.Guided && pilot.Leg == 1 && Vector3.Distance(C(), arm.ClampAt) < Said("from ", 54f) && arm.Ready && done.Add("shoulder"))
                    yield return Take("home_shoulder", 8f, s => { float k = Ease(s / 6.5f); return new View(C() - t.forward * Mathf.Lerp(19f, 13.5f, k) + t.up * Mathf.Lerp(6.4f, 5.6f, k) + t.right * (o * Mathf.Lerp(6.5f, 3.4f, k)), Vector3.Lerp(C(), arm.ClampAt, Mathf.Lerp(0.22f, 0.34f, k)), Mathf.Lerp(42f, 50f, k), 0f, 0.012f); }, until: () => arm.Now == RecoveryArm.Phase.Closing, shadows: 260f, hand: 0.45f);
                // from the side of the sun: under the arm it goes, and holds still
                if (pilot != null && pilot.Leg >= 1 && pilot.Off < 2.5f && Vector3.Distance(C(), arm.ClampAt) < 17f && done.Add("slide"))
                    yield return Take("home_slide", 7f, s => { float k = Ease(s / 6f); return new View(H(Mathf.Lerp(11.5f, 8.6f, k), Mathf.Lerp(-1.6f, -2.0f, k), Mathf.Lerp(9.5f, 8.2f, k)), Vector3.Lerp(C(), arm.ClampAt, 0.42f) - t.forward * 0.8f, Mathf.Lerp(46f, 44f, k), 0f, 0.012f); }, until: () => arm.Now == RecoveryArm.Phase.Carrying, shadows: 200f, hand: 0.4f);
                // the jaws (the camera hangs on the pod, not on the clamp: one sees that come down)
                if (arm.Now == RecoveryArm.Phase.Closing && done.Add("clamp"))
                {
                    var mark = hang.InverseTransformPoint(arm.ClampAt) - Vector3.up * RecoveryArm.Gap;
                    Vector3 K(float x, float y, float z) => hang.TransformPoint(mark + new Vector3(o * x, y, z));
                    yield return Take("home_clamp", 4.4f, s => { float k = Ease(s / 3.2f); return new View(K(Mathf.Lerp(3.9f, 2.7f, k), Mathf.Lerp(1.75f, 1.6f, k), Mathf.Lerp(3.3f, 2.3f, k)), K(Mathf.Lerp(0.5f, 0.45f, k), Mathf.Lerp(0.2f, 0.0f, k), Mathf.Lerp(-0.6f, -0.55f, k)), Mathf.Lerp(46f, 46f, k), 0f, 0.01f); }, shadows: 60f, hand: 0.22f);
                }
                // folded, and drawn up; from ahead, from the side, or from within; and all of them from far off
                if (near + deck.Bays.Count(b => b.Arm.Now == RecoveryArm.Phase.Carrying) >= 4 && deck.Bays.Count(b => b.Arm.Now == RecoveryArm.Phase.Carrying || b.Arm.Now == RecoveryArm.Phase.Closing) >= 2 && done.Add("many"))
                    yield return Take("home_many", 7f, s => { float k = s / 7f; return new View(Beside(t, o * Mathf.Lerp(150f, 128f, k), Mathf.Lerp(-27f, -20f, k), Mathf.Lerp(72f, 38f, k)), Beside(t, o * 10f, -5.5f, -6f), Mathf.Lerp(19.5f, 18f, k), 0f, 0.05f); }, shadows: 500f, hand: 0.9f);
                if (arm.Now == RecoveryArm.Phase.Carrying)
                {
                    if (!caught) { caught = true; Line($"    number {Hero} is caught"); }
                    if (done.Add("lift"))
                    {
                        yield return Take("home_face", 7.6f, s => { float k = Ease(s / 7.6f); return new View(H(Mathf.Lerp(1.9f, 1.0f, k), Mathf.Lerp(-6.0f, -4.2f, k), Mathf.Lerp(15f, 12.5f, k)), Vector3.Lerp(arm.ClampAt, hang.position, 0.38f) - t.up * 0.7f, Mathf.Lerp(42f, 45f, k), 0f, 0.01f); }, until: () => !arm.Out, shadows: 160f, hand: 0.3f);
                        yield return Take("home_lift", 7.6f, s => { float k = Ease(s / 7.6f); return new View(H(Mathf.Lerp(11.5f, 14f, k), Mathf.Lerp(-4.8f, -3.4f, k), Mathf.Lerp(12f, 17f, k)), Vector3.Lerp(arm.ClampAt, hang.position, 0.35f), 44f, 0f, 0.01f); }, until: () => !arm.Out, shadows: 160f, hand: 0.4f);
                        // from within: it comes up out of the light, and the doors shut under it
                        _within = "StealthPod";
                        yield return Take("home_in", 14f, s => { float up = Mathf.InverseLerp(5.2f, 0f, arm.Hanging.depth); return new View(InPod(hang, 0f, -0.95f, 5.5f), Vector3.Lerp(InPod(hang, 0f, -6.2f, 0.4f), InPod(hang, 0f, -2.9f, 0.5f), Ease(up)), Mathf.Lerp(62f, 65f, Ease(up))); }, until: () => !arm.Out && pod.Hardpoint.bayDoors.All(d => d == null || !d.IsOpen()) && (shut = shut > 0f ? shut : Time.time) > 0f && Time.time - shut > 2.2f, shadows: 90f, mount: 0.45f);
                        _within = ""; shut = 0f;
                    }
                }
                if (caught && !arm.Out && shut <= 0f)
                {
                    shut = Time.time; Line($"    number {Hero} is in its pod: {(pod.Loading ? $"being rearmed, {pod.ReadyAt - Time.timeSinceLevelLoad:0} s to go" : "NOT being rearmed")}");
                    deck.Wish(Hero, Hammerheads.Interceptor);
                    // the pod shuts, seen from where it will open again
                    if (!Looking && Picked("home_shut")) yield return Take("home_shut", 6f, s => { float k = Ease(s / 6f); return new View(H(Mathf.Lerp(12.2f, 13f, k), Mathf.Lerp(-3.1f, -2.6f, k), 12.5f), hang.position - t.up * Mathf.Lerp(1.9f, 1.6f, k), Mathf.Lerp(42f, 43f, k), 0f, 0.01f); }, until: () => pod.Hardpoint.bayDoors.All(d => d == null || !d.IsOpen()) && (closed = closed > 0f ? closed : Time.time) > 0f && Time.time - closed > 2.4f, shadows: 180f, hand: 0.45f);
                    if (Looking || !Picked("again")) break;
                }
                if (shut > 0f && pod.Loaded && !pod.Loading && Time.time - shut > 3f)
                {
                    Line($"    out again: number {pod.Number}, {Hammerheads.ShortName(pod.Kind)}, marked {Markings.On(pod.Unit)}");
                    break;
                }
                yield return new WaitForFixedUpdate();
            }
            if (shut > 0f && pod.Loaded && Picked("again") && !Looking)
            {
                // the doors open, and it is number 5 again; and now it carries something else
                Time.timeScale = 1f;
                var had = new HashSet<Aircraft>(UnitRegistry.allAircraft); Aircraft? six = null; Vector3 at6 = hang.position, was6 = default, gap6 = default; float out6 = -1f, said6 = -1f, own6 = -1f;
                IEnumerator Go() { yield return new WaitForSeconds(0.5f); yield return LaunchOne(a, pod); for (float end = Time.time + 6f; six == null && Time.time < end;) { six = UnitRegistry.allAircraft.FirstOrDefault(x => x != null && !had.Contains(x) && x.definition.jsonKey == Plugin.DroneKey && Vector3.Distance(x.transform.position, hang.position) < 40f); yield return null; } if (six != null) Line($"    it is out: {Markings.On(six)}"); }
                StartCoroutine(Go());
                // (nobody else in the picture: one on its way home once came up behind its tail, as if through it)
                var others = had.Where(x => x != null && x != a && x.definition.jsonKey == Plugin.DroneKey && !x.transform.IsChildOf(t)).SelectMany(x => x.GetComponentsInChildren<Renderer>(true)).Where(r => r.enabled).ToList();
                Line($"    {others.Count} pieces of others hidden"); foreach (var r in others) r.enabled = false;
                yield return Take("again", 6f, s =>
                {
                    // (it falls quicker than one thinks, and is an aircraft of its own only when it is well clear: until then whoever films it looks after what slides out of the pod, and goes down with it a little later)
                    if (six == null && pod.Unit != null && pod.Unit.gameObject.activeInHierarchy && !pod.Loaded) { at6 = pod.Unit.transform.position; if (out6 < 0f) out6 = s; }
                    if (six != null) { var now6 = six.transform.position + (six.GetComponent<Handover>() is Handover h6 && h6 != null ? h6.Off : Vector3.zero) - t.position;   // (where it is drawn)
                                       if (own6 < 0f) { own6 = s; gap6 = was6 - now6; } at6 = t.position + now6 + gap6 * (1f - Ease((s - own6) / 1.6f)); if (out6 < 0f) out6 = s; } else was6 = at6 - t.position;
                    if (s - said6 > 0.1f) { said6 = s; Line($"      {s:0.0} s: {(six != null ? "an aircraft" : pod.Loaded ? "in its pod" : "on its way")}, {hang.position.y - at6.y:0.0} m below"); }
                    float k = Ease(s / 6f), looks = out6 < 0f ? 0f : Ease((s - out6) / 0.6f), with = out6 < 0f ? 0f : Ease((s - out6 - 0.2f) / 1.9f);
                    var eye = Vector3.Lerp(H(Mathf.Lerp(13f, 12f, k), Mathf.Lerp(-2.6f, -4.5f, Ease(s / 2.2f)), 12.5f), at6 + t.right * (o * Mathf.Lerp(12f, 14f, k)) + Vector3.up * Mathf.Lerp(-0.4f, -1.4f, k) + t.forward * Mathf.Lerp(10.5f, 7f, k), with);
                    return new View(eye, Vector3.Lerp(hang.position - t.up * Mathf.Lerp(1.6f, 3f, Ease(s / 1.8f)), at6 + Vector3.up * Mathf.Lerp(1.8f, 0.7f, with), looks), Mathf.Lerp(43f, 47f, k), 0f, 0.01f);
                }, shadows: 180f, hand: 0.45f);
            }
            Time.timeScale = 1f; Deck.TestReload = 0f;
            Release();
        }

        // ---------- the other mothership ----------

        /// <summary>
        /// Number 5 behind their mothership, both in one picture, in the glow of the sun: it opens its bays and fires twice; the camera goes with the missiles, and sees them hit it, and it breaks up.
        /// All of it in one shot without a cut. Nearer than 850 m their long-range missiles fly past it, as they would for a player. (It was three once: whoever saw them thought that the missiles had missed, and that another aircraft blew up.)
        /// </summary>
        private IEnumerator Strikes(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            Aircraft a = null!, b = null!;
            yield return Mothership(def, hq, Km(40f, 27f, 3600f), 180f, Six(sets, Hammerheads.Interceptor, Hammerheads.Interceptor), x => a = x);
            if (a == null) yield break;
            float off = Said("off ", 25f);
            // (beside ours first: there it gets our colours)
            string kind = Plugin.SelfTestParts.Value.Contains("dogfighter") ? Hammerheads.A2A : Hammerheads.Interceptor;
            var five = Extra(Hammerheads.All.First(m => m.jsonKey == kind), a.transform.TransformPoint(new Vector3(0f, -40f, 60f)), a.transform.rotation, hq);
            Markings.Wear(five, Hero, kind);
            yield return new WaitForSeconds(7f);
            if (!five.simplePhysics) five.SetSimplePhysics();
            RecoveryPilot.GuidedNow.Add(five); StartCoroutine(Unhurt(five));
            yield return Mothership(def, foe, Km(41f, 15f, Said("up ", 2500f)), Compass(Turned(Sunward, off)), Six(sets, Hammerheads.Interceptor, Hammerheads.A2A), x => b = x, mine: false);
            if (b == null) yield break;
            TestPilot.Take(b).Speed = 165f; if (b.simplePhysics) b.SetComplexPhysics();
            // (its escorts stay aboard: they would come out as soon as something flies at it, and nobody would know what they are)
            IEnumerator Alone() { while (b != null) { foreach (var x in UnitRegistry.allAircraft.ToList()) if (x != null && x != b && x.NetworkHQ == foe) { Line($"    away with {x.definition.unitName}, {Vector3.Distance(x.transform.position, b.transform.position):0} m from their mothership"); foreach (var part in x.partLookup.ToList()) if (part != null) Destroy(part.gameObject); Destroy(x.gameObject); } yield return null; } }
            StartCoroutine(Alone());
            var cams = SceneSingleton<CameraStateManager>.i; cams.SetFollowingUnit(b);
            var t = b.transform; float now = Time.time, gap = Said("gap ", 850f);
            var course = new Soft(1.2f); var place = new Soft(0.5f); int drawn = -1; Vector3 at = default, way = Vector3.forward;
            void Frame() { if (drawn == Time.frameCount) return; drawn = Time.frameCount; if (b == null || b.rb == null) return; way = course.Way(Flatly(b.rb.linearVelocity)); at = place.At(t.position, b.rb.linearVelocity); }
            // from their mothership: that far round from straight behind it (degrees; the sun is to the left of its course by "off"), that far, that high
            Vector3 From(float round, float far, float up) { Frame(); return at - Turned(way, round) * far + Vector3.up * up; }
            float lead = 0f, mir = Said("mirror ", 1f);                             // (1: seen from the side of the sun; -1: against it)
            Vector3 Fives() { var stir = Air(4, Time.time - now, 3f); return From(Said("behind ", 12f) * mir, gap - lead, Said("over ", 26f)) + stir; }
            (Vector3, Quaternion) Held() { var p = Fives(); var stir = Air(4, Time.time - now, 3f); return (p, Quaternion.LookRotation(at + way * 120f - p, Vector3.up) * Quaternion.Euler(-1.5f - stir.y, stir.x * 0.6f, 5f - stir.x * 4f)); }
            _posed.Add((five.transform, Held));
            // (its body knows nothing of that: it would spin between two pictures, and what it lets go would start askew. So it is put right after every step, and told how fast it goes.)
            IEnumerator Steady() { while (five != null && b != null && _posed.Count > 0) { yield return new WaitForFixedUpdate(); if (five == null || b == null || _posed.Count == 0) yield break; var (p, q) = Held(); five.transform.SetPositionAndRotation(p, q); if (!five.rb.isKinematic) { five.rb.linearVelocity = b.rb.linearVelocity + way * 14f; five.rb.angularVelocity = Vector3.zero; } } }
            StartCoroutine(Steady());
            IEnumerator Bays() { while (five != null && _posed.Count > 0) { Open(new[] { five }); yield return new WaitForSeconds(0.3f); } }
            StartCoroutine(Bays());
            yield return new WaitForSeconds(3f);
            Line($"  number {Hero}: {Markings.On(five)}; their mothership flies {Vector3.SignedAngle(Sunward, way, Vector3.up):0} degrees off the sun, {b.GlobalPosition().y:0} m up");
            Vector3 five_ = default;
            (string, Func<View>)[] Fire() => new[] { -30f, -18f, -6f, 6f }.Select(r => ($"fire_{r:0}", (Func<View>)(() => { five_ = Fives(); var u = (at - five_).normalized; return new View(five_ - Quaternion.AngleAxis(r, Vector3.up) * u * 19f + Vector3.up * 4.4f, Vector3.Lerp(five_ + u * 40f, at, 0.2f), 34f); }))).ToArray();
            yield return Look("strike1", Fire());
            // their mothership, from everywhere round about: where the light is good
            yield return Look("strike2", new[] { -90f, -75f, -60f, -45f, -30f, -15f, 0f, 15f }.Select(r => ($"round_{r:0}", (Func<View>)(() => new View(From(r, 230f, 24f), at, 20f)))).ToArray());
            var aam = (MissileDefinition)Encyclopedia.Lookup[Missiles.Aam];
            if (Looking || !Picked("strike_one")) { Release(); yield break; }
            _mortal = b; yield return new WaitForSeconds(0.5f);
            Vector3 is_ = t.position, fast = b.rb.linearVelocity; float begun = Time.time, oo = -mir; int hits = 0; bool rolls = false; var flies = new List<Missile>();   // (oo: the side the camera is on)
            string When() => $"{Time.time - begun:0.00} s";
            // what a hit does to it: the first one tears the tail open, the second one breaks it
            void Tear(Vector3 where, int parts, float hard) { if (b == null) return; foreach (var p in b.partLookup) if (p != null) p.hitPoints = Mathf.Min(p.hitPoints, 100f); foreach (var p in b.partLookup.Where(p => p != null && !p.IsDetached()).OrderBy(p => Vector3.Distance(p.transform.position, where)).Take(parts).ToList()) p.TakeDamage(0f, hard, 1f, hard * 0.5f, 0f, a.persistentID); }
            IEnumerator Burns()
            {
                // its fuel, a moment later, from behind to the front
                foreach (var spot in new[] { new Vector3(oo * 4f, 1.5f, -8f), new Vector3(oo * 7f, 1.5f, -2f), new Vector3(oo * 3f, 1.5f, 2f) })
                {
                    yield return new WaitForSeconds(0.28f); if (b == null) yield break;
                    var m = NetworkSceneSingleton<Spawner>.i.SpawnMissile(aam, t.TransformPoint(spot), t.rotation, b.rb.linearVelocity, b, a); yield return new WaitForFixedUpdate(); if (b == null || m == null) yield break;
                    m.transform.position = t.TransformPoint(spot); m.rb.position = m.transform.position; m.Detonate(Vector3.up, true, false); Tear(t.TransformPoint(spot), 2, 400f);
                }
            }
            // each missile flies there by itself: it is only watched, how near it comes, and that it goes off there
            IEnumerator Meets(Missile m, int which)
            {
                float left = 9999f, said = 0f; var where = m.transform.position; bool own = false;
                while (b != null)
                {
                    if (m == null || m.disabled) { own = true; break; }
                    where = m.transform.position; float now_ = b.partLookup.Where(p => p != null && !p.IsDetached()).Select(p => Vector3.Distance(p.transform.position, where)).DefaultIfEmpty(9999f).Min();
                    if (now_ < 4f || (now_ > left + 0.5f && left < 40f)) { left = Mathf.Min(left, now_); break; }
                    if (Time.time > said) { said = Time.time + 0.3f; Line($"      missile {which}: {When()}, {now_:0} m, {m.speed:0} m/s, {Vector3.Angle(t.position - where, m.transform.forward):0} deg off, {m.seekerMode}"); }
                    left = now_; yield return new WaitForFixedUpdate();
                }
                hits++; Line($"    missile {which}: {When()}, {left:0.0} m from it, {(own ? "went off by itself" : "is made to go off")}");
                if (left > 25f) Fail($"missile {which} missed: {left:0} m");
                if (!own && m != null) m.Detonate(Vector3.up, true, false);
                Tear(where, which == 0 ? 1 : 3, which == 0 ? 60f : 400f); if (which == 1) StartCoroutine(Burns());
            }
            // it fires, twice, out of its bays, as it always does
            IEnumerator Fires_()
            {
                while (!rolls) yield return null;
                yield return new WaitForSeconds(Said("first ", 0.3f));
                var with = five.weaponStations.FirstOrDefault(x => x.WeaponInfo != null && x.Ammo > 0);
                Line($"    number {Hero} carries {string.Join(", ", five.weaponStations.Select(x => $"{x.WeaponInfo?.shortName} {x.Ammo}"))}");
                if (with == null) { Fail("nothing to fire"); yield break; }
                for (int i = 0; i < 2 && b != null && five != null; i++)
                {
                    var had = new HashSet<Missile>(UnitRegistry.allUnits.OfType<Missile>()); int which = i;
                    hq.RpcUpdateTrackingInfo(b.persistentID);
                    with.LaunchMount(five, b, b.GlobalPosition()); with.AccountAmmo();
                    IEnumerator Watched()
                    {
                        Missile? m = null; for (float end = Time.time + 1f; m == null && Time.time < end;) { yield return new WaitForFixedUpdate(); m = UnitRegistry.allUnits.OfType<Missile>().FirstOrDefault(x => x != null && !had.Contains(x) && !flies.Contains(x) && x.owner == five); }
                        if (m == null) { Fail($"missile {which} didn't come out"); yield break; }
                        flies.Add(m);
                        Line($"    missile {which} is out: {When()}"); yield return Meets(m, which);
                    }
                    StartCoroutine(Watched());
                    yield return new WaitForSeconds(Said("next ", 0.5f));
                }
            }
            StartCoroutine(Fires_());
            // (their side sees it all the time, with its radar; told once only where it was, they fly past it)
            IEnumerator Seen() { while (b != null) { hq.RpcUpdateTrackingInfo(b.persistentID); yield return new WaitForSeconds(0.1f); } }
            StartCoroutine(Seen());
            // (and it doesn't jam: with its jammer on, their radar finds nothing at this distance, and they fly past, as they should)
            foreach (var j in b.GetComponentsInChildren<RadarJammer>(true)) j.enabled = false;
            Line($"    {b.GetComponentsInChildren<RadarJammer>(true).Length} jammers off; it jams with {b.GetECMIntensity():0.0}"); b.AddECMIntensity(-b.GetECMIntensity());
            var heading = new Soft(1.2f); var on = new Soft(0.5f); float back = Said("back ", 31f), with = 0f, was = 0f, wide = -1f, ended = -1f, begins = -1f; Vector3 look_ = default, first_ = default;
            yield return Take("strike_one", 11f, s =>
            {
                if (s > 0f && !rolls) { rolls = true; begun = Time.time; }
                float dt = Mathf.Max(s - was, 0f); was = s;
                if (t != null && b != null) { is_ = t.position; if (b.rb != null) fast = b.rb.linearVelocity; }
                var w = heading.Way(Flatly(fast)); var it = on.At(is_, fast);
                // over the shoulder of the drone; then as far on as the first missile is, beside its way; and at last on round their mothership
                float k = Ease(s / 3f); lead = 14f * s; if (b != null) five_ = Fives(); var u = (it - five_).normalized;
                var m0 = flies.FirstOrDefault(x => x != null && !x.disabled); if (m0 != null) first_ = m0.transform.position; else if (hits == 0) first_ = five_ - Vector3.up * 2f; else first_ += fast * dt;
                if (hits > 0 && ended < 0f) ended = s;
                float left = Vector3.Distance(first_, it); if (m0 != null && begins < 0f) begins = left;
                float far = ended >= 0f ? 1f : begins < 0f ? 0f : Mathf.Clamp01(1f - (left - 30f) / (begins - 30f));
                with += (Mathf.Max(Ease(far), with) - with) * (1f - Mathf.Exp(-dt / 0.35f));
                float late = ended < 0f ? 0f : Ease((s - ended) / 4.5f);
                var over = five_ - Quaternion.AngleAxis(Mathf.Lerp(30f, 26f, k) * mir, Vector3.up) * u * back + Vector3.up * back * 0.15f;
                // (on its way there right beside the first missile, a little behind it: from further off it is only a spark)
                float chase = ended >= 0f ? 1f - Ease((s - ended) / 0.5f) : m0 == null ? 0f : 1f; chase *= Ease(Mathf.InverseLerp(0.10f, 0.42f, far)) * (1f - Ease(Mathf.InverseLerp(0.70f, 1.0f, far)));
                var its = (it - first_).normalized; var wing = Vector3.Cross(Vector3.up, its).normalized;
                var beside = it - Turned(w, Mathf.Lerp(Said("round ", 19f), 60f, late) * mir) * Mathf.Lerp(150f, 165f, late) + Vector3.up * Mathf.Lerp(12f, 32f, late);
                var eye = Vector3.Lerp(Vector3.Lerp(over, beside, with), first_ - its * 17f - wing * (mir * Said("wing ", 6f)) + Vector3.up * 2.6f, chase * Said("chase ", 1f));
                // both in the picture, what flies there and where it flies to; the nearer they are, the closer it looks
                var two = (it - eye).normalized; var one = ((hits > 0 ? it : first_) - eye).normalized; float between = Vector3.Angle(one, two);
                // (as it leaves the camera behind it is close to it and quick: there the camera looks at it rather than at the other one, and at once, or it would slip out of the picture)
                float leaves = ended >= 0f ? 0f : Ease(Mathf.InverseLerp(0.60f, 0.74f, far)) * (1f - Ease(Mathf.InverseLerp(0.94f, 1f, far)));
                float open = Mathf.Clamp(Mathf.Atan(Mathf.Tan(Mathf.Min(between * 0.5f + Mathf.Lerp(8f, 11f, with) + leaves * 2f, 50f) * Mathf.Deg2Rad) / 1.6f) * 2f * Mathf.Rad2Deg, Mathf.Lerp(18f, 24f, with), 52f), smooth = 1f - Mathf.Exp(-dt / Mathf.Lerp(0.3f, 0.10f, leaves));
                var to = Vector3.Slerp(one, two, Mathf.Lerp(0.47f, Said("weight ", 0.41f), leaves)); if (wide < 0f) (wide, look_) = (open, to); wide += (open - wide) * smooth; look_ = Vector3.Slerp(look_, to, smooth);
                return new View(eye, eye + look_ * 30f, wide, 0f, 0.015f, Mathf.Lerp(Mathf.Lerp(24f, 80f, k), Vector3.Distance(eye, it), with));
            }, shadows: 900f, hand: 0.7f);
            if (hits < 2) Fail($"{hits} of 2 missiles arrived");
            _posed.Clear(); RecoveryPilot.GuidedNow.Remove(five);
            _mortal = null;
            Release();
        }
    }
}
