// The self-test's part "trailer": the takes for a short film about the mod (with "film" among the parts; "draft" for a quick look). One by one: "trailer opening",
// "trailer wedge", "trailer loadouts" and so on, or all of them. What flies in them flies as it does in the game, but where it says "puppets": those are held in their
// places for the camera, as in a picture. tools/film.py cuts them together.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        /// <summary>Held where they are wanted, looked up anew for each drawing.</summary>
        private readonly List<(Aircraft craft, Func<(Vector3 at, Quaternion look)> where)> _puppets = new List<(Aircraft, Func<(Vector3, Quaternion)>)>();

        private readonly List<(Transform what, Func<(Vector3 at, Quaternion look)> where)> _posed = new List<(Transform, Func<(Vector3, Quaternion)>)>();
        private void Pull()
        {
            foreach (var (craft, where) in _puppets) if (craft != null) { var (at, look) = where(); craft.transform.SetPositionAndRotation(at, look); }
            foreach (var (what, where) in _posed) if (what != null) { var (at, look) = where(); what.SetPositionAndRotation(at, look); }
        }

        /// <summary>A little unrest, as in real air: slow, never the same, for each its own.</summary>
        private static Vector3 Air(int which, float t, float size) => new Vector3(Mathf.PerlinNoise(t * 0.35f, which * 7.3f) - 0.5f, Mathf.PerlinNoise(t * 0.42f, which * 3.1f + 50f) - 0.5f, Mathf.PerlinNoise(t * 0.25f, which * 5.7f + 90f) - 0.5f) * 2f * size;

        private static bool Wants(string take)
        {
            string parts = Plugin.SelfTestParts.Value;
            return !parts.Contains("trailer ") || parts.Contains("trailer " + take);
        }

        private IEnumerator Trailer(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            if (Wants("opening") || Wants("wedge") || Wants("loadouts")) yield return Shows(def, hq, home, sets);
            if (Plugin.SelfTestParts.Value.Contains("trailer music")) { yield return Music(); yield break; }
            if (Wants("launch")) yield return Leaves(def, hq, home, sets);
            if (Wants("home") || Wants("everybody")) yield return Returns(def, hq, home, sets);
        }

        /// <summary>A pod opens, and its drone drops out and flies.</summary>
        private IEnumerator Leaves(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; float o = 1f;
            Sky(17.3f, 0.35f);
            yield return Star(def, hq, home, sets, 900f, (x, s) => (a, o) = (x, s));
            if (a == null) yield break;
            Sky(17.3f, 0.35f, a.GlobalPosition().y - 900f);
            yield return new WaitForSeconds(1.5f);
            var t = a.transform;
            var bay = a.GetComponent<Deck>().Bays.Where(b => b.Pod != null).OrderBy(b => t.InverseTransformPoint(b.Hardpoint.transform.position).x * -o).First();
            Aircraft? drone = null;
            IEnumerator Go()
            {
                yield return new WaitForSeconds(1.1f);
                a.weaponStations.First(s => s.Weapons.Contains(bay.Unit)).LaunchMount(a, null, a.GlobalPosition() + t.forward * 50000f);
                while (drone == null) { drone = Flight.Of(a)?.Out.LastOrDefault()?.Craft; yield return null; }
            }
            StartCoroutine(Go());
            Vector3 seen = bay.Hardpoint.transform.position - t.position;
            yield return Take("launch", 6.5f, s =>
            {
                // first the pod; then it drops along with the drone, the mothership above them
                var pod = bay.Hardpoint.transform.position;
                float k = Ease(s / 7f), with = drone == null ? 0f : Ease((s - 1.9f) / 2.2f);
                var c = drone != null ? drone.transform.position : pod;
                var eye = Vector3.Lerp(pod + t.right * (o * 12.5f) - t.up * Mathf.Lerp(1.5f, 2.5f, k) + t.forward * 12f, c + t.right * (o * Mathf.Lerp(12f, 16f, k)) + Vector3.up * Mathf.Lerp(-1.5f, -2.5f, k) + t.forward * Mathf.Lerp(10f, 7f, k), with);
                return new View(eye, Vector3.Lerp(pod - t.up * 0.9f, c + Vector3.up * 2.2f, with), Mathf.Lerp(42f, 50f, k), o * Mathf.Lerp(0f, 3f, k));
            }, shadows: 160f);
            Release();
        }

        /// <summary>Back to the mothership: one under its clamp, in the clamp, and up into the pod; or all of them at once, at dusk.</summary>
        private IEnumerator Returns(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; float o = 1f;
            Sky(17.5f, 0.35f);
            yield return Star(def, hq, home, sets, 900f, (x, s) => (a, o) = (x, s));
            if (a == null) yield break;
            Sky(17.5f, 0.35f, a.GlobalPosition().y - 900f);
            var deck = a.GetComponent<Deck>();
            Deck.TestReload = 12f;
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            yield return new WaitForSeconds(6f);
            Empty(drones, null);
            var t = a.transform;
            var done = new HashSet<string>();
            Deck.Lane? filmed = null;
            for (float wall = Time.realtimeSinceStartup + (Draft ? 300f : 3000f); Time.realtimeSinceStartup < wall && deck.Aboard < InAll && !a.disabled;)
            {
                // the pod on the side the sun is on
                var lane = filmed ?? deck.Lanes.Where(l => l.Pods && l.For != null && l.For.Arm.Out).OrderByDescending(l => t.InverseTransformPoint(l.For!.Arm.ClampAt).x * o).FirstOrDefault(l => t.InverseTransformPoint(l.For!.Arm.ClampAt).x * o > 0f);
                var pod = lane?.For;
                bool busy = pod != null && pod.Arm.Out;
                Time.timeScale = busy ? 1f : 2.5f;
                if (busy && Wants("home"))
                {
                    float side = Mathf.Sign(t.InverseTransformPoint(pod!.Arm.ClampAt).x);
                    var pilot = lane!.Active;
                    Vector3 G(float x, float y, float z) => pod.Arm.ClampAt + t.right * (side * x) + t.up * y + t.forward * z;
                    if (pilot != null && pilot.Leg == 1 && pilot.Off < 2.5f && t.InverseTransformPoint(pilot.Drone.transform.position).z > -52f && done.Add("approach"))
                    {
                        filmed = lane;
                        var c = pilot.Drone.transform;
                        yield return Take("home_approach", 5.5f, s =>
                        {
                            float k = Ease(s / 5.5f);
                            return new View(c.position + t.right * (side * Mathf.Lerp(9f, 14f, k)) + t.up * Mathf.Lerp(3.6f, -0.6f, k) + t.forward * Mathf.Lerp(-15f, 9f, k), Vector3.Lerp(c.position, pod.Arm.ClampAt, 0.4f), Mathf.Lerp(52f, 44f, k));
                        }, until: () => lane.Active == null || (lane.Active.Leg >= 2 && lane.Active.Off < 0.4f && Vector3.Distance(c.position, pod.Arm.ClampAt) < 3f), shadows: 220f);
                    }
                    else if (done.Contains("approach") && pilot != null && pilot.Leg >= 2 && pilot.Off < 0.6f && Vector3.Distance(pilot.Drone.transform.position, pod.Arm.ClampAt) < 2.6f && done.Add("clamp"))
                    {
                        float caught = -1f;
                        yield return Take("home_clamp", 8f, s =>
                        {
                            float k = Ease(s / 4.5f);
                            return new View(G(Mathf.Lerp(5.6f, 2.5f, k), Mathf.Lerp(-0.2f, 0.75f, k), Mathf.Lerp(5.2f, 2.3f, k)), G(0f, 0.15f, -0.1f), Mathf.Lerp(46f, 42f, k), 0f, 0.012f);
                        }, until: () => { if (caught < 0f && pod.Arm.Now == RecoveryArm.Phase.Carrying) caught = Time.time; return caught > 0f && Time.time - caught > 1.1f; }, shadows: 60f);
                    }
                    else if (done.Contains("clamp") && done.Add("lift"))
                        yield return Take("home_lift", 8.5f, s =>
                        {
                            float k = Ease(s / 8.5f);
                            var place = pod.Hardpoint.transform.position;
                            return new View(place + t.right * (side * Mathf.Lerp(11f, 14f, k)) + t.up * Mathf.Lerp(-4.5f, -3.5f, k) + t.forward * Mathf.Lerp(12f, 17f, k), Vector3.Lerp(pod.Arm.ClampAt, place, 0.35f), 44f);
                        }, until: () => !pod.Arm.Out, shadows: 160f);
                    if (done.Contains("lift")) break;
                }
                int near = deck.Coming.Count(c => c.Guided && c.Leg >= 1 && c.Off < 3f) + deck.Bays.Count(b => b.Arm.Now == RecoveryArm.Phase.Carrying);
                if (near >= 4 && Wants("everybody") && done.Add("everybody"))
                {
                    yield return Take("everybody", 7.5f, s =>
                    {
                        float k = Ease(s / 7.5f), round = Mathf.Lerp(155f, 118f, k) * o * Mathf.Deg2Rad, off = Mathf.Lerp(88f, 78f, k);
                        return new View(a.transform.TransformPoint(new Vector3(Mathf.Sin(round) * off, Mathf.Lerp(-17f, -11f, k), Mathf.Cos(round) * off)), a.transform.TransformPoint(new Vector3(o * 6f, -2.5f, -6f)), Mathf.Lerp(54f, 48f, k), o * 2f);
                    });
                    break;
                }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Deck.TestReload = 0f;
            Release();
        }

        /// <summary>The side the light is on, seen from something that flies.</summary>
        private static float Sunny(Transform of) => RenderSettings.sun != null && Vector3.Dot(-RenderSettings.sun.transform.forward, Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(of.forward, Vector3.up))) < 0f ? -1f : 1f;

        /// <summary>A drone, and what it has just let go of.</summary>
        private IEnumerator Fires(string name, Aircraft by, Missile m)
        {
            float o = Sunny(by.transform);
            Hour(17.2f);
            var last = m.transform.position;
            yield return Take(name.Replace(' ', '_'), 3f, s =>
            {
                if (by == null) return new View(last + Vector3.up * 30f, last, 50f);
                if (m != null) last = m.transform.position;
                Vector3 c = by.transform.position, along = Vector3.ProjectOnPlane(by.transform.forward, Vector3.up).normalized, beside = Vector3.Cross(Vector3.up, along) * o;
                float k = Ease(s / 4f);
                return new View(c + beside * Mathf.Lerp(12.5f, 17f, k) + along * Mathf.Lerp(10f, -6f, k) + Vector3.up * Mathf.Lerp(0.2f, 2.5f, k), c + Vector3.ClampMagnitude(last - c, 11f) * 0.42f, 50f);
            }, shadows: 160f);
        }

        /// <summary>A Hive lets its Wasps go: the camera goes with it.</summary>
        private IEnumerator HiveLetsGo(Aircraft hive)
        {
            float o = Sunny(hive.transform);
            yield return Take("hive_release", 5.5f, s =>
            {
                Vector3 c = hive.transform.position, along = Vector3.ProjectOnPlane(hive.transform.forward, Vector3.up).normalized, beside = Vector3.Cross(Vector3.up, along) * o;
                float k = Ease(s / 7f);
                return new View(c + beside * Mathf.Lerp(9f, 17f, k) + along * Mathf.Lerp(8f, -11f, k) + Vector3.up * Mathf.Lerp(-3.2f, -0.5f, k), c + along * Mathf.Lerp(-0.3f, 3f, k) - Vector3.up * Mathf.Lerp(0.9f, 3.2f, k), Mathf.Lerp(46f, 52f, k));
            }, shadows: 160f);
        }

        /// <summary>Among the Wasps, low over the land.</summary>
        private IEnumerator WaspsOnTheirWay()
        {
            // behind the one that has the most of the others ahead of it
            var all = Wasp.Flying.Where(w => w != null).ToList();
            Vector3 Way(Wasp w) => Vector3.ProjectOnPlane(w.transform.forward, Vector3.up).normalized;
            var it = all.OrderByDescending(w => all.Count(x => x != w && Vector3.Distance(x.transform.position, w.transform.position) < 260f && Vector3.Angle(x.transform.position - w.transform.position, Way(w)) < 24f)).First();
            float o = Sunny(it.transform);
            Vector3 last = it.transform.position, way = Way(it);
            yield return Take("wasps_low", 5f, s =>
            {
                if (it != null) { last = it.transform.position; way = Vector3.Slerp(way, Way(it), 0.04f); }
                var beside = Vector3.Cross(Vector3.up, way) * o;
                float k = Ease(s / 6f);
                return new View(last - way * Mathf.Lerp(3.4f, 2.1f, k) + beside * Mathf.Lerp(1.6f, 1.1f, k) + Vector3.up * Mathf.Lerp(0.75f, 0.5f, k), last + way * 9f - Vector3.up * 0.25f, 58f, o * -3f);
            }, shadows: 500f);
        }

        /// <summary>A Guardian's laser on a missile that comes for the Mercator.</summary>
        private IEnumerator Burns(LaserBall by, Missile m, string name)
        {
            // slowly: it takes no more than half a second
            var craft = by.Craft;
            Vector3 last = m.transform.position, c = craft.transform.position;
            yield return Take(name, 4f, s =>
            {
                if (m != null && !m.disabled) last = m.transform.position;
                if (craft != null) c = craft.transform.position;
                Vector3 aim = (last - c).normalized, side = Vector3.Cross(Vector3.up, aim).normalized;
                float k = Ease(s / 4f);
                return new View(c - aim * Mathf.Lerp(12f, 15f, k) + side * Mathf.Lerp(6.5f, 4.5f, k) + Vector3.up * Mathf.Lerp(1.6f, 3f, k), c + aim * 30f, 50f);
            }, 0.25f, shadows: 120f);
        }

        /// <summary>Behind a missile that skims the waves, to the ship.</summary>
        private IEnumerator Skims(Missile m, Unit ship)
        {
            float o = Sunny(m.transform);
            GlobalPosition eye = default, last = m.transform.position.ToGlobalPosition();
            Vector3 way = Vector3.ProjectOnPlane(m.transform.forward, Vector3.up).normalized;
            float over = -1f, now = 0f;
            yield return Take("ship_run", 10f, s =>
            {
                now = s;
                if (m != null && !m.disabled)
                {
                    last = m.transform.position.ToGlobalPosition();
                    way = Vector3.Slerp(way, Vector3.ProjectOnPlane(m.transform.forward, Vector3.up).normalized, 0.05f);
                    var at = m.transform.position;
                    eye = (at - way * 9f + Vector3.Cross(Vector3.up, way) * (o * 2.6f) + Vector3.up * 2.2f).ToGlobalPosition();
                    return new View(eye.ToLocalPosition(), at + way * 40f, 52f);
                }
                if (over < 0f) over = s;
                // it stays behind, and sees what becomes of the ship
                var stays = eye.ToLocalPosition() - way * (120f * Ease((s - over) / 1.2f)) + Vector3.up * (16f * Ease((s - over) / 1.5f));
                return new View(stays, Vector3.Lerp(last.ToLocalPosition(), ship != null ? ship.transform.position + Vector3.up * 8f : last.ToLocalPosition(), Ease((s - over) / 0.8f)), 52f);
            }, until: () => over >= 0f && now - over > 3f, shadows: 600f);
        }

        /// <summary>Where they arrive: seen from the ground beside it, more slowly.</summary>
        private IEnumerator Arrives(string name, Unit at, Vector3 from, float seconds, float slow, float wide = 1f)
        {
            Sky(16.4f, 0.2f, 2600f);
            var place = at.transform.position.ToGlobalPosition();
            Vector3 way = Vector3.ProjectOnPlane(from - at.transform.position, Vector3.up).normalized;
            float o = RenderSettings.sun != null && Vector3.Dot(-RenderSettings.sun.transform.forward, Vector3.Cross(Vector3.up, way)) < 0f ? -1f : 1f;
            var beside = Vector3.Cross(Vector3.up, way) * o;
            yield return Take(name, seconds, s =>
            {
                float k = s / seconds;
                var c = place.ToLocalPosition();
                var eye = c + beside * Mathf.Lerp(40f, 34f, k) * wide - way * Mathf.Lerp(24f, 15f, k) * wide + Vector3.up * 7f * wide;
                if (Land(eye, out var hit)) eye.y = Mathf.Max(eye.y, hit.point.y + 4.5f);
                return new View(eye, c + Vector3.up * 4f + way * 7f, 48f);
            }, slow, shadows: 700f);
        }

        /// <summary>The Mercator by itself; with all the classes in a wedge ahead of it; and the new ones, one after the other.</summary>
        private IEnumerator Shows(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; float o = 1f;
            Sky(17.3f, 0.35f);
            yield return Star(def, hq, home, sets, 900f, (x, s) => (a, o) = (x, s));
            if (a == null) yield break;
            float level = a.GlobalPosition().y;
            Vector3 W(Vector3 v) => a.transform.TransformPoint(v);
            Vector3 P(float x, float y, float z) => a.transform.TransformPoint(new Vector3(x, y, z));

            if (Wants("opening"))
            {
                Sky(17.4f, 0.35f, level - 900f);
                yield return new WaitForSeconds(2f);
                // from behind and above, past it, to its nose
                yield return Take("opening", 7.5f, t =>
                {
                    float k = Ease(t / 7.5f), round = Mathf.Lerp(152f, 38f, k) * o * Mathf.Deg2Rad, off = Mathf.Lerp(88f, 60f, k);
                    return new View(P(Mathf.Sin(round) * off, Mathf.Lerp(20f, 2.5f, k), Mathf.Cos(round) * off), P(o * 3f, Mathf.Lerp(0f, -0.5f, k), Mathf.Lerp(4f, -2f, k)), Mathf.Lerp(48f, 40f, k), o * Mathf.Lerp(-3f, 2f, k));
                });
            }
            if (!Wants("wedge") && !Wants("loadouts")) { Release(); yield break; }

            var kinds = Hammerheads.All.ToList();
            var drones = new List<Aircraft>();
            for (int i = 0; i < kinds.Count; i++) { drones.Add(Extra(kinds[i], P((i % 2 == 0 ? 1f : -1f) * (90f + 30f * (i / 2)), 25f, -60f - 25f * (i / 2)), a.transform.rotation, hq)); yield return null; }
            yield return new WaitForSeconds(7f);
            // (with the whole of its physics it would be torn apart: near the camera the game goes back to that)
            foreach (var d in drones) if (d != null) { if (!d.simplePhysics) d.SetSimplePhysics(); RecoveryPilot.GuidedNow.Add(d); }
            Alike(drones);
            float now = Time.time;
            void Aside(int i) => _puppets.Add((drones[i], () => (P(-o * 400f, -500f - 30f * i, -2500f), a.transform.rotation)));

            if (Wants("wedge"))
            {
                Sky(17.4f, 0.35f, level - 1100f);
                for (int i = 0; i < kinds.Count; i++)
                {
                    int me = i, row = (i + 1) / 2; float side = i == 0 ? 0f : i % 2 == 0 ? 1f : -1f;
                    _puppets.Add((drones[kinds.Count - 1 - i], () =>
                    {
                        float t = Time.time - now;
                        var stir = Air(me, t, 0.55f);
                        return (W(new Vector3(side * 12.5f * row, -9f + 0.8f * row, 62f - 10f * row) + stir), a.transform.rotation * Quaternion.Euler(-1.5f + stir.y * 1.5f, 0f, -side * 3f - stir.x * 5f));
                    }));
                }
                yield return null;
                yield return Take("wedge", 6.5f, t =>
                {
                    float k = Ease(t / 6.5f);
                    return new View(P(o * Mathf.Lerp(58f, 34f, k), Mathf.Lerp(6f, 24f, k), Mathf.Lerp(70f, 104f, k)), P(0f, Mathf.Lerp(-7f, -7f, k), Mathf.Lerp(30f, 20f, k)), Mathf.Lerp(46f, 54f, k), o * Mathf.Lerp(3f, -1f, k));
                }, shadows: 500f);
                _puppets.Clear();
            }

            if (Wants("loadouts"))
            {
                Sky(16.8f, 0.35f, level - 800f);
                yield return new WaitForSeconds(0.5f);
                var sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up;
                var beside = Vector3.ProjectOnPlane(sun, Vector3.up).normalized;
                var along = Vector3.Cross(beside, Vector3.up).normalized;
                foreach (string key in new[] { Hammerheads.Ships, Hammerheads.Swarm, Hammerheads.Interceptor, Hammerheads.Scout, Hammerheads.Decoy, Hammerheads.Hive })
                {
                    int me = kinds.FindIndex(k => k.jsonKey == key);
                    if (me < 0) continue;
                    _puppets.Clear();
                    for (int i = 0; i < drones.Count; i++) if (i != me) Aside(i);
                    var d = drones[me];
                    float from = Time.time, length = key == Hammerheads.Hive ? 5f : 3f;
                    // it rolls over to show its bay, and the doors open
                    _puppets.Add((d, () =>
                    {
                        float t = Time.time - from, k = Ease((t + 0.25f) / 1.1f);
                        return (a.transform.position - beside * 420f + Vector3.up * 160f + Air(me, t, 0.25f), Quaternion.LookRotation(Quaternion.AngleAxis(-26f - 3f * t, Vector3.up) * along, Vector3.up) * Quaternion.Euler(-3f, 0f, Mathf.Lerp(18f, 78f, k)));
                    }));
                    yield return new WaitForSeconds(0.3f);
                    from = Time.time;
                    IEnumerator Doors() { yield return new WaitForSeconds(0.55f); while (Time.time - from < length + 1f) { Open(new[] { d }); yield return null; } }
                    StartCoroutine(Doors());
                    Vector3 D(float x, float y, float z) => d.transform.TransformPoint(new Vector3(x, y, z));
                    Vector3? eye = null;
                    yield return Take("loadout_" + Hammerheads.ShortName(key).ToLowerInvariant().Replace(' ', '_'), length, t =>
                    {
                        // the camera stands in the air beside it, and comes nearer
                        var middle = a.transform.position - beside * 420f + Vector3.up * 160f;
                        float k = Ease(t / length);
                        var at = Vector3.Lerp(D(0f, -0.2f, 0.4f), D(0f, -0.35f, -0.2f), k);
                        eye = middle + beside * Mathf.Lerp(12f, 6.6f, k) + Vector3.up * Mathf.Lerp(-1.6f, 0.4f, k) + along * Mathf.Lerp(-2.2f, 0.6f, k);
                        return new View(eye.Value, at, Mathf.Lerp(42f, 40f, k), 0f, 0.03f);
                    });
                }
            }
            _puppets.Clear();
            // (held to the last: with its parts gone the game would still want to give it the whole of its physics back)
            foreach (var d in drones) if (d != null) { foreach (var p in d.partLookup) if (p != null) Destroy(p.gameObject); Destroy(d.gameObject); }
            yield return null; yield return null;
            RecoveryPilot.GuidedNow.RemoveWhere(d => d == null || drones.Contains(d));
            Release();
        }
    }
}
