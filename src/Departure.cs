// A Hammerhead's way clear of its Mercator. The game hands a launched drone to an AI pilot after four seconds, and that
// pilot knows nothing of the aircraft it dropped from: with no target it climbs, often straight up through the wing or in
// front of the nose. Drones a Mercator launches (from the wing pods and from its own bays) are steered out to their side
// and held below until they are well away, and for a minute and a half after turned aside if they would come back close.
// Only where they are going is changed: the AI pilot's own autopilot flies it. Runs where the drone is flown (the host).
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class Departure
    {
        private sealed class Way { public Aircraft Mother = null!; public float Side, Since; public bool Clear; }
        private static readonly Dictionary<Aircraft, Way> Out = new Dictionary<Aircraft, Way>();
        /// <summary>The self-test switches the steering off to compare.</summary>
        internal static bool Enabled = true;
        private const float ClearSideways = 260f, Watch = 90f, Below = 60f;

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
            Out[drone] = new Way { Mother = mother, Side = mother.transform.InverseTransformPoint(drone.transform.position).x < 0f ? -1f : 1f, Since = Time.timeSinceLevelLoad };
        }

        internal static void Forget(Aircraft drone) => Out.Remove(drone);

        /// <summary>Where the drone should go instead, while it isn't clear.</summary>
        internal static bool Turn(Aircraft drone, out GlobalPosition to)
        {
            to = default;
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
                    // 35 degrees off the Mercator's track, on its own side, 60 m under it (never down into the ground)
                    float down = drone.radarAlt > 250f ? Mathf.Clamp((m.position.y - Below - drone.transform.position.y) * 10f, -500f, 100f) : 100f;
                    to = (drone.transform.position + ahead * 1640f + right * (w.Side * 1150f) + Vector3.up * down).ToGlobalPosition();
                    return true;
                }
                w.Clear = true;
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

    [HarmonyPatch(typeof(AutopilotPlane), nameof(AutopilotPlane.AutoAim))]
    internal static class DepartureSteeringPatch
    {
        private static readonly AccessTools.FieldRef<Autopilot, Aircraft> Of = AccessTools.FieldRefAccess<Autopilot, Aircraft>("aircraft");

        private static void Prefix(AutopilotPlane __instance, ref GlobalPosition toDestination, ref bool aimVelocity, ref bool followTerrain, ref float effort, ref float bankAllowed, ref Vector3 targetVel)
        {
            var craft = Of(__instance);
            bool up = GroundGuard.Up(craft, out var to);
            if (!up && !Departure.Turn(craft, out to)) return;
            toDestination = to;
            aimVelocity = true;
            followTerrain = false;
            effort = up ? 1f : 0.9f;
            bankAllowed = up ? 25f : 75f;
            targetVel = Vector3.zero;
        }
    }
}
