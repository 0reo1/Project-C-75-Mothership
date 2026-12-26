// The self-test's flight recorder: what each Hammerhead did in its last seconds. Written down when one is lost with nothing broken off it (its
// "pilot" leaves it when it flies backwards), or flies far off its nose for a while: that is no enemy's doing.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class FlightRecorder : MonoBehaviour
    {
        private sealed class Tape { public readonly Queue<string> Last = new Queue<string>(); public float Since = -1f, Said = -99f, Slow = -99f; public float From, Hangs; public bool Gone; public string Own = "NOBODY'S: the game's own from a base"; }
        private static readonly Dictionary<Aircraft, Tape> Tapes = new Dictionary<Aircraft, Tape>();
        internal static float Hung; internal static string HungWho = "nobody";                            // the longest that one of ours flew slowly with its nose far out of the wind
        internal static int Spins, Slows, Met, Touched;
        private static readonly HashSet<string> _noted = new HashSet<string>();
        private static readonly Dictionary<string, float> _last = new Dictionary<string, float>();
        private float _next;

        private static readonly HarmonyLib.AccessTools.FieldRef<Autopilot, Vector3> Wants = HarmonyLib.AccessTools.FieldRefAccess<Autopilot, Vector3>("waypointDelta");
        /// <summary>Which way its nose is off (+ is up), its stick (+ is down), and how steeply its autopilot wants up or down.</summary>
        private static string Stick(Aircraft a, Vector3 v, float pitch)
        {
            var w = Quaternion.Inverse(a.rb.rotation) * v; var to = a.autopilot != null ? Wants(a.autopilot) : Vector3.zero;
            return $", nose {Mathf.Atan2(-w.y, w.z) * Mathf.Rad2Deg:0}, stick {pitch:0.0}, wants {Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg:0}, path {Mathf.Atan2(v.y, new Vector2(v.x, v.z).magnitude) * Mathf.Rad2Deg:0}, terrain {(a.autopilot?.GetTerrainWarningSystem()?.Urgency ?? 0f):0.0}{(GroundGuard.Busy(a) ? ", GUARD" : "")}";
        }
        internal static string Was(Aircraft a) => Tapes.TryGetValue(a, out var t) ? t.Own : "whose is not known";

        private void FixedUpdate()
        {
            if (Time.time < _next && Time.time > _next - 2f) return;
            _next = Time.time + 0.25f;
            foreach (var a in UnitRegistry.allAircraft)
            {
                if (a == null || a.disabled || a.rb == null || a.definition == null || a.definition.jsonKey != Plugin.DroneKey || a.radarAlt < 5f) continue;
                if (!Tapes.TryGetValue(a, out var t)) Tapes[a] = t = new Tape { From = Time.time };
                var v = a.rb.linearVelocity; float off = v.sqrMagnitude > 4f ? Vector3.Angle(a.transform.forward, v) : 0f;
                var i = a.GetInputs(); var state = a.pilots.Length > 0 ? a.pilots[0]?.currentState : null;
                bool ours = Flight.Find(a, out _, out var of);
                if (off > 15f && a.speed < 200f && a.radarAlt > 5f) { if (t.Hangs == 0f) t.Hangs = Time.time; if (ours && Time.time - t.Hangs > Hung) { Hung = Time.time - t.Hangs; HungWho = $"Hammerhead #{a.persistentID}, {of.Now}, {a.speed:0} m/s, {a.radarAlt:0} m, {off:0} deg off its nose"; } }
                else t.Hangs = 0f;
                t.Last.Enqueue($"{Time.time - t.From:0.0} s {(state?.stateDisplayName is { Length: > 0 } n ? n : state?.GetType().Name)}: {a.speed:0} m/s, {a.radarAlt:0} m, climbing {v.y:0}, {off:0} deg off its nose, bank {Mathf.DeltaAngle(0f, a.transform.eulerAngles.z):0}, throttle {i.throttle:0.0}{(a.simplePhysics ? "" : ", full")}{(a.radarAlt < 500f ? Stick(a, v, i.pitch) : "")}");
                while (t.Last.Count > 60) t.Last.Dequeue();
                if (Flight.Find(a, out _, out _)) t.Own = TestPilot.Whose(a);
                // (nearly out of speed, long before it falls: under 100 m/s and still climbing)
                if (a.speed < 100f && v.y > 2f && a.radarAlt > 200f && state is AIPilotCombatModes && Time.time - t.From > 12f && Time.time - t.Slow > 60f)
                {
                    t.Slow = Time.time; Slows++;
                    SelfTest.Note($"too slow in a climb: Hammerhead #{a.persistentID}{(Flight.Find(a, out _, out var d) ? " " + d.Name : "")}, {TestPilot.Hurt(a)}; before: {Read(a)}");
                }
                if (off < 50f) { t.Since = -1f; continue; }
                if (t.Since < 0f) t.Since = Time.time;
                if (Time.time - t.Since < 1.4f || Time.time - t.Said < 20f) continue;
                t.Said = Time.time;
                Spins++;
                SelfTest.Note($"out of control: Hammerhead #{a.persistentID} ({TestPilot.Whose(a)}), {TestPilot.Hurt(a)}; before: {Read(a)}");
            }
            // (touched another aircraft, and not in the arms: what both were at)
            foreach (var c in TestPilot.Contacts.ToList())
            {
                if (_noted.Contains(c.Key) || Time.time - c.Value.first > 1.5f) continue;
                _noted.Add(c.Key);
                var two = System.Text.RegularExpressions.Regex.Matches(c.Key, @"(UCAV1|CargoJet1)#(\d+)").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[2].Value).Distinct().ToList();
                if (two.Count < 2 || (_last.TryGetValue(two[0] + "/" + two[1], out float said) && Time.time - said < 20f)) continue;
                var both = two.Select(n => UnitRegistry.allAircraft.FirstOrDefault(a => a != null && a.persistentID.ToString() == n)).Where(a => a != null).ToList();
                if (both.Count < 2 || both.Any(a => Deck.Gone.Contains(a!))) continue;
                bool guided = both.Any(a => RecoveryPilot.GuidedNow.Contains(a!));                  // (one on its way to its arm: left out before, so that nobody saw it)
                _last[two[0] + "/" + two[1]] = _last[two[1] + "/" + two[0]] = Time.time;
                Touched++;
                SelfTest.Note($"TOUCHED{(guided ? " (a guided one)" : "")} at {c.Value.speed:0} m/s: {c.Key}; {string.Join(" AND ", both.Select(a => $"#{a!.persistentID}: {Read(a)}"))}");
            }
            // (lost, and nobody else had a hand in it: into another one, for instance)
            foreach (var k in Tapes)
                if (k.Key != null && k.Key.disabled && !k.Value.Gone && !Deck.Gone.Contains(k.Key))
                {
                    k.Value.Gone = true;
                    string hurt = TestPilot.Hurt(k.Key), met = string.Join(", ", TestPilot.Contacts.Where(c => c.Value.first > Time.time - 3f && c.Key.Contains($"UCAV1#{k.Key.persistentID} ")).Select(c => $"{c.Key} at {c.Value.speed:0} m/s").Take(3));
                    bool other = System.Text.RegularExpressions.Regex.Matches(met, @"UCAV1#(\d+)").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).Distinct().Count() > 1;
                    if (met.Length > 0 && k.Value.Last.Count > 2) { if (other) Met++; SelfTest.Note($"{(other ? "met another one" : "came apart")}: Hammerhead #{k.Key.persistentID} ({k.Value.Own}), {hurt}; {met}; before: {Read(k.Key)}"); }
                }
            if (Tapes.Count > 60) foreach (var k in Tapes.Keys.Where(k => k == null).ToList()) Tapes.Remove(k);
        }

        internal static string Read(Aircraft a) => Tapes.TryGetValue(a, out var t) ? string.Join(" | ", t.Last) : "nothing written down";
    }

    /// <summary>What every bay did and every drone that came out of one, for "again" and the like: written down as it happens.</summary>
    internal static class BayDiary
    {
        internal static bool On;
        internal static void Start() { if (!On) foreach (var t in new[] { typeof(ActPatch), typeof(LaunchedPatch), typeof(SpawnPatch) }) new HarmonyLib.Harmony(Plugin.Guid + ".diary").CreateClassProcessor(t).Patch(); On = true; }
        private static System.Collections.IEnumerator Young(Aircraft a)
        {
            string id = a.persistentID.ToString(); string last = "", near = "nobody"; float least = 999f;
            for (float t0 = Time.time; Time.time - t0 < 6f;)
            {
                if (a == null || a.disabled)
                {
                    SelfTest.Note($"  {Time.time:0.0} s: #{id} GONE {Time.time - t0:0.00} s after it was made{(a == null ? "" : ", " + TestPilot.Hurt(a) + ", parts off: " + string.Join(", ", a.partLookup.Where(p => p == null || p.IsDetached()).Select(p => p == null ? "?" : p.name).Take(8)))}; {last}; touched: {string.Join("; ", TestPilot.Contacts.Where(c => c.Key.Contains("#" + id + " ") || c.Value.first > Time.time - 1f).Select(c => $"{c.Key} at {c.Value.speed:0} m/s").Take(10))}");
                    yield break;
                }
                last = $"at {a.speed:0} m/s, {(Flight.Find(a, out var f, out var d) ? $"no. {d.Number}, {Vector3.Distance(f.Mother.transform.position, a.transform.position):0} m from the Mercator" : "NOBODY'S")}";
                foreach (var o in UnitRegistry.allAircraft)
                    if (o != null && o != a && !o.disabled && o.definition != null && o.definition.jsonKey == "UCAV1")
                    {
                        float far = Vector3.Distance(o.transform.position, a.transform.position);
                        if (far < least) { least = far; near = $"{(Flight.Find(o, out var of, out var its) ? $"no. {its.Number} {its.Now}, {of.Mother.transform.InverseTransformPoint(o.transform.position):0} from the Mercator" : "NOBODY'S")}{(RecoveryPilot.GuidedNow.Contains(o) ? ", guided" : "")}, after {Time.time - t0:0.0} s"; }
                    }
                yield return new WaitForFixedUpdate();
            }
            SelfTest.Note($"  #{id} six seconds out: the nearest Hammerhead was {least:0} m away: {near}");
        }

        private static string Of(Deck.Bay b) => $"bay {b.Id}{(b.Pod != null ? b.Pod.Gone ? " (pod, gone)" : " (pod)" : "")}: no. {b.Number}, {(b.Loaded ? "loaded" : b.Loading ? "loading" : "empty")}, {(b.Unit.gameObject.activeSelf ? "there" : "away")}, arm {b.Arm.Now}, supplies {b.Supplies}, duty {b.Duty?.Standing.ToString() ?? "none"}";

        [HarmonyLib.HarmonyPatch(typeof(Deck), "Act")]
        private static class ActPatch { private static void Postfix(object what, Deck.Bay bay, Unit? drone) { if (On) SelfTest.Note($"  {Time.time:0.0} s {what}{(drone != null ? " #" + drone.persistentID : "")} -> {Of(bay)}; hold {bay.Deck.Hold.Count}, aboard {bay.Deck.Aboard}"); } }

        [HarmonyLib.HarmonyPatch(typeof(Flight), "Launched")]
        private static class LaunchedPatch { private static void Postfix(Flight __instance, Aircraft craft, MountedUnit? from) { if (On) SelfTest.Note($"  {Time.time:0.0} s out: #{craft.persistentID} as {(__instance.Out.Count > 0 ? __instance.Out[__instance.Out.Count - 1].Number.ToString() : "?")} from {(from != null ? from.transform.parent?.parent?.name : "nowhere")}"); } }

        [HarmonyLib.HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnAircraft))]
        private static class SpawnPatch { private static void Postfix(Aircraft __result) { if (On && __result != null) SelfTest.Note($"  {Time.time:0.0} s made: {__result.definition?.jsonKey} #{__result.persistentID}"); if (On && __result != null && SelfTest.Self != null) SelfTest.Self.StartCoroutine(Young(__result)); } }
    }
}
