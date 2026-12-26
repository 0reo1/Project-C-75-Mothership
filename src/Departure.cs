// A Hammerhead's way clear of its Mercator. The game hands a launched drone to an AI pilot after four seconds, and that
// pilot knows nothing of the aircraft it dropped from: with no target it climbs, often straight up through the wing or in
// front of the nose. Drones a Mercator launches (from the wing pods and from its own bays) first go well below it with level
// wings, slide out to their side down there until they are clear of its wing, then turn away and are held below until they are
// well away, and for a minute and a half after they are turned aside if they would come back close. None turns back while others are
// still on their way out behind it. For those four seconds the game
// also locks the drone's controls, and leaves it to fall clear; under a Mercator that noses down it doesn't, and gets its controls sooner.
// Only where they are going is changed: the AI pilot's own autopilot flies it. Runs where the drone is flown (the host).
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class Departure
    {
        private sealed class Way { public Aircraft Mother = null!; public float Side, Since; public bool Clear, Low, Free, Middle; }
        private static readonly Dictionary<Aircraft, Way> Out = new Dictionary<Aircraft, Way>();
        /// <summary>The self-test switches the steering off to compare.</summary>
        internal static bool Enabled = true, Stairs = true;
        private const float ClearSideways = 260f, Watch = 90f, Below = 60f;
        // seconds one waits for the others at most, and counts as on its way out; how near an enemy is that can't wait (m)
        private const float Patience = 24f, Outward = 13f, Near = 5000f;
        private const float Room = 32f, Least = 20f, Wide = 50f, Locked = 4.1f;     // metres below the Mercator before it slides out, and while it does; how far out its wings and engines matter; seconds
        /// <summary>How often a drone got its controls before the game would have given them back (the self-test counts).</summary>
        internal static int Freed;

        internal static void Launched(Aircraft drone)
        {
            Aircraft? mother = null;
            float near = 45f;
            foreach (var a in UnitRegistry.allAircraft)
                if (a != null && a != drone && a.definition != null && a.definition.jsonKey == Plugin.MercatorKey && !a.disabled)
                {
                    float d = Vector3.Distance(a.transform.position, drone.transform.position);
                    if (d < near) { near = d; mother = a; }
                }
            if (mother == null) return;
            var gone = new List<Aircraft>();
            foreach (var k in Out) if (k.Key == null || k.Key.disabled || Time.timeSinceLevelLoad - k.Value.Since > Watch || Time.timeSinceLevelLoad < k.Value.Since) gone.Add(k.Key!);
            foreach (var k in gone) Out.Remove(k);
            Deck.Launched(drone, mother);
            float x = mother.transform.InverseTransformPoint(drone.transform.position).x;
            Out[drone] = new Way { Mother = mother, Side = x < 0f ? -1f : 1f, Middle = Mathf.Abs(x) < 6f, Since = Time.timeSinceLevelLoad };
        }

        internal static void Forget(Aircraft drone) => Out.Remove(drone);

        /// <summary>Let go a while ago; and it still sees to it that it doesn't pass the Mercator too near.</summary>
        internal static bool Watched(Aircraft drone) => drone != null && Out.ContainsKey(drone);
        /// <summary>Not clear of the Mercator yet, just let go.</summary>
        internal static bool Turning(Aircraft drone) => drone != null && Out.TryGetValue(drone, out var w) && !w.Clear;

        /// <summary>Whether some are still on their way out behind it. It doesn't wait for them with a missile after it, or an enemy near.</summary>
        private static bool Others(Aircraft drone, Way w)
        {
            float now = Time.timeSinceLevelLoad;
            if (!Clearance.On || now - w.Since > Patience) return false;
            bool any = false;
            foreach (var o in Out) any |= o.Value != w && o.Value.Mother == w.Mother && o.Value.Side == w.Side && o.Value.Since > w.Since && !o.Value.Clear && now - o.Value.Since < Outward && o.Key != null && !o.Key.disabled;
            if (!any || (drone.GetMissileWarningSystem() is MissileWarning alarm && alarm.knownMissiles.Count > 0)) return false;
            return !(Flight.PreyOf(drone) is Unit prey && FastMath.InRange(prey.GlobalPosition(), drone.GlobalPosition(), Near));
        }

        /// <summary>
        /// How many are coming down right above it, let go after it. (Under a Mercator that gathers speed a drone doesn't get ahead of it: the first
        /// one levelled off below it, and the next one fell onto it.)
        /// </summary>
        private static int Above(Aircraft drone, Way w, Vector3 ahead, Vector3 right)
        {
            if (!Stairs) return 0;
            int n = 0; float now = Time.timeSinceLevelLoad;
            foreach (var o in Out)
            {
                if (o.Value == w || o.Value.Mother != w.Mother || o.Value.Clear || o.Value.Since <= w.Since || now - o.Value.Since > 9f || o.Key == null || o.Key.disabled) continue;
                var rel = o.Key.transform.position - drone.transform.position;
                if (rel.y > -8f && Mathf.Abs(Vector3.Dot(rel, ahead)) < 70f && Mathf.Abs(Vector3.Dot(rel, right)) < 45f) n++;
            }
            return n;
        }

        /// <summary>Where the drone should go instead, while it isn't clear.</summary>
        internal static bool Turn(Aircraft drone, out GlobalPosition to, out float bank)
        {
            to = default; bank = 75f;
            if (!Enabled || drone == null || !Out.TryGetValue(drone, out var w)) return false;
            if (w.Mother == null || w.Mother.disabled || Time.timeSinceLevelLoad - w.Since > Watch) { Out.Remove(drone); return false; }
            var m = w.Mother.transform;
            Vector3 track = w.Mother.rb.linearVelocity, rel = drone.transform.position - m.position;
            track.y = 0f;
            if (track.sqrMagnitude < 100f) { Out.Remove(drone); return false; }
            var ahead = track.normalized;
            var right = Vector3.Cross(Vector3.up, ahead);
            float sideways = Vector3.Dot(rel, right);
            if (!w.Clear)
            {
                if (sideways * w.Side < ClearSideways && rel.magnitude < 1200f)
                {
                    // (in a turn one of its wings hangs lower)
                    float lean = Mathf.DeltaAngle(0f, m.eulerAngles.z), under = -rel.y - 18f * Mathf.Abs(Mathf.Sin(lean * Mathf.Deg2Rad)), age = Time.timeSinceLevelLoad - w.Since;
                    if (Mathf.Abs(sideways) < Wide && Mathf.Abs(Vector3.Dot(rel, ahead)) < Wide && under > -10f)
                    {
                        // under it: down first, below its path, wings level; a turn would lift it into the wing
                        float opening = w.Mother.rb.linearVelocity.y - drone.rb.linearVelocity.y;
                        if (!w.Free && age > 0.7f && age < Locked && under > 8f && under + opening * (Locked - age) < Room - 2f)
                        {
                            w.Free = true; Freed++;
                            drone.GetControlsFilter()?.GetFlyByWire()?.SetControlsLocked(false);
                        }
                        var v = w.Mother.rb.linearVelocity;
                        bool low = under > (w.Low ? Least : Room);
                        // one from a bay goes to the outside of the turn
                        if (low && !w.Low && w.Middle && Mathf.Abs(lean) > 6f) w.Side = Mathf.Sign(lean);
                        w.Low = low;
                        if (age < 20f && drone.radarAlt > 80f)
                        {
                            // (a hard turn down here would lift it into the wing: it pulls. With another one coming down above it, it goes on down, and out faster)
                            int above = Above(drone, w, ahead, right);
                            float deep = Mathf.Max(Room + 16f, Mathf.Min(Room + 16f + 45f * above, under + drone.radarAlt - 90f));
                            var way = low ? v + right * (w.Side * (above > 0 ? 50f : 30f)) + Vector3.down * Mathf.Clamp((deep - under) * 0.8f, -4f, above > 0 ? 32f : 20f) : v + Vector3.down * Mathf.Clamp((Room + 8f - under) * 0.8f, 8f, 22f);
                            to = (drone.transform.position + way * 8f).ToGlobalPosition();
                            bank = low ? 35f : 5f;
                            return true;
                        }
                    }
                    // 35 degrees off the Mercator's track, on its own side, 60 m under it (never down into the ground)
                    float down = drone.radarAlt > 250f ? Mathf.Clamp((m.position.y - Below - drone.transform.position.y) * 10f, -500f, 100f) : 100f;
                    to = (drone.transform.position + ahead * 1640f + right * (w.Side * 1150f) + Vector3.up * down).ToGlobalPosition();
                    return true;
                }
                w.Clear = true;
            }
            // clear, but others are still coming out behind it on this side: on straight out until they are clear, too. (The first one turned back
            // while the third was still on its way out where it had come from: they met there head on, at 200 m/s, and no look-out was quick enough.)
            if (Others(drone, w))
            {
                float up = Mathf.Clamp((m.position.y - drone.transform.position.y) * 0.3f, -15f, 15f) / Mathf.Max(drone.speed, 100f);
                to = (drone.transform.position + (ahead * 1640f + right * (w.Side * 1150f)) + Vector3.up * (2000f * (drone.radarAlt > 250f ? up : Mathf.Max(up, 0f)))).ToGlobalPosition();
                return true;
            }
            // later: about to pass close by?
            Vector3 closing = drone.rb.linearVelocity - w.Mother.rb.linearVelocity;
            float t = Mathf.Clamp(-Vector3.Dot(rel, closing) / Mathf.Max(closing.sqrMagnitude, 1f), 0f, 8f);
            if (rel.magnitude > 1500f || (rel + closing * t).magnitude > 110f) return false;
            float side = Mathf.Abs(sideways) > 5f ? Mathf.Sign(sideways) : w.Side;
            to = (drone.transform.position + ahead * 300f + right * (side * 1500f) + Vector3.up * (rel.y > 25f ? 200f : drone.radarAlt > 250f ? -200f : 0f)).ToGlobalPosition();
            return true;
        }
    }

    [HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnAircraft))]
    internal static class DroneLaunchedPatch
    {
        private static void Postfix(Aircraft __result, Hangar spawningHangar)
        {
            if (__result != null && spawningHangar == null && __result.definition != null && __result.definition.jsonKey == "UCAV1") Departure.Launched(__result);
        }
    }

    /// <summary>The game plays a drone's launch sound a moment after it was let go, also when the carrier has been taken out of the game in between: an error in the log.</summary>
    [HarmonyPatch(typeof(MountedUnit), "PlayLaunchSound")]
    internal static class LaunchSoundPatch
    {
        private static bool Prefix(MountedUnit __instance) => __instance != null;
    }

    /// <summary>
    /// Near the camera the game takes an aircraft apart into jointed bodies, a drone's a moment after its launch. And every kilometre it
    /// moves the whole world back to the middle, each body from where it is drawn. Both in the same frame: the hull was drawn a few metres
    /// behind already, its new parts weren't yet, and they were put into each other. The drone broke up on the spot, with nobody near
    /// (once in some hundred launches). So the world waits a few steps of the physics after such a switch, never longer than a second.
    /// </summary>
    [HarmonyPatch]
    internal static class StillWorldPatch
    {
        /// <summary>The self-test switches it off to compare, and counts.</summary>
        internal static bool Enabled = true;
        internal static int Switched, Waited;
        private static float _switched = -9f, _since = -9f;

        [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SetComplexPhysics)), HarmonyPostfix]
        private static void Apart() { _switched = Time.fixedTime; Switched++; }

        [HarmonyPatch(typeof(FloatingOrigin), nameof(FloatingOrigin.OriginShift)), HarmonyPrefix]
        private static bool Shift()
        {
            float since = Time.fixedTime - _switched;                                       // (below nought: another mission since)
            if (!Enabled || since < 0f || since > 3.5f * Time.fixedDeltaTime) { _since = -9f; return true; }
            if (_since < 0f || _since > Time.unscaledTime) _since = Time.unscaledTime;
            if (Time.unscaledTime - _since > 1f) return true;
            Waited++;
            return false;
        }
    }

    [HarmonyPatch(typeof(AutopilotPlane), nameof(AutopilotPlane.AutoAim))]
    internal static class DepartureSteeringPatch
    {
        private static readonly AccessTools.FieldRef<Autopilot, Aircraft> Of = AccessTools.FieldRefAccess<Autopilot, Aircraft>("aircraft");

        private static bool Prefix(AutopilotPlane __instance, ref GlobalPosition toDestination, ref bool aimVelocity, ref bool followTerrain, ref float effort, ref float bankAllowed, ref float altitudeHold, ref Vector3 targetVel)
        {
            var craft = Of(__instance);
            bool up = GroundGuard.Up(craft, out var to);
            float bank = 75f;
            if (!up && Catch.Falls(craft)) return false;
            if (!up && !Departure.Turn(craft, out to, out bank)) { Catch.Ease(craft, ref toDestination, ref bankAllowed); Clearance.Steer(craft, ref toDestination, ref aimVelocity, ref followTerrain, ref bankAllowed, ref altitudeHold, ref targetVel); return true; }
            toDestination = to;
            aimVelocity = true;
            followTerrain = false;
            effort = up ? 1f : 0.9f;
            bankAllowed = up ? 25f : bank;
            if (!up) Catch.Ease(craft, ref toDestination, ref bankAllowed);
            targetVel = Vector3.zero;
            if (!up && !Departure.Turning(craft)) Clearance.Steer(craft, ref toDestination, ref aimVelocity, ref followTerrain, ref bankAllowed, ref altitudeHold, ref targetVel);       // (out of the Mercator's way, and not into another one's)
            return true;
        }
    }
}
