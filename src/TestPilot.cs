// The self-test's hand on the stick. The game calls each pilot's state from its own physics step (switching the component
// off doesn't stop it), so the test flies by taking that step's place: an own state for AI pilots, a patch for the player's.
// Unless the stick is moved on purpose it holds height, speed and bank, looks ahead for high ground and climbs over it, and
// takes over from any stick that would fly it into the ground.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class Course
    {
        public float Speed = 190f, Level, Bank, Low;                             // m/s; metres above the sea; degrees right; metres over the ground to follow it
        public Vector3 Stick = Free;                                             // pitch (+ pulls), roll (+ right); NaN: held by the test pilot
        public float Trim, Throttle = 0.6f, MaxG, Top, TopAt, Lowest = 1e9f;
        public static readonly Vector3 Free = new Vector3(float.NaN, float.NaN, 0f);
    }

    internal sealed class TestPilot : PilotBaseState
    {
        private static readonly AccessTools.FieldRef<Pilot, PilotBaseState> State = AccessTools.FieldRefAccess<Pilot, PilotBaseState>("currentState");
        internal static readonly Dictionary<Aircraft, Course> Flown = new Dictionary<Aircraft, Course>();

        internal static Course Take(Aircraft a)
        {
            if (Flown.TryGetValue(a, out var c)) return c;
            Flown[a] = c = new Course { Level = a.transform.position.y - Datum.LocalSeaY };
            foreach (var p in a.pilots) if (p != null && State(p) != null && !(State(p) is PilotPlayerState)) p.SwitchState(new TestPilot());
            return c;
        }

        public override void EnterState(Pilot pilot) { this.pilot = pilot; Initialize(pilot); stateDisplayName = "Self-test"; }
        public override void LeaveState() { }
        public override void UpdateState(Pilot pilot) { }
        public override void FixedUpdateState(Pilot pilot) => Steer(pilot);

        internal static bool Steer(Pilot pilot)
        {
            var a = pilot.aircraft;
            if (a == null || !Flown.TryGetValue(a, out var f)) return false;
            if (a.disabled || a.pilots[0] != pilot) return true;
            var t = a.transform;
            var v = a.rb.linearVelocity;
            var c = a.GetInputs();
            float height = t.position.y - Datum.LocalSeaY, speed = Mathf.Max(a.speed, 60f), left = Mathf.DeltaAngle(0f, t.eulerAngles.z);
            if (Time.time > f.TopAt) { f.TopAt = Time.time + 0.4f; f.Top = Ground(t.position, v); }
            float floor = f.Top + (f.Low > 0f ? f.Low : 350f);
            bool danger = height < f.Top + 120f || (v.y < 0f && a.radarAlt + v.y * 9f < 150f);
            var stick = danger ? Course.Free : f.Stick;
            float level = f.Low > 0f ? floor : Mathf.Max(f.Level, floor);
            if (float.IsNaN(stick.x))
            {
                // the stick asks for a pitch rate: enough to bring the flight path to the climb wanted
                float rise = Mathf.Clamp((level - height) * 0.1f, -15f, level > f.Level ? 30f : 15f);
                float off = Mathf.Clamp((rise - v.y) / speed, -0.12f, 0.12f);
                f.Trim = Mathf.Clamp(f.Trim + off * 0.8f * Time.fixedDeltaTime, -0.5f, 0.5f);
                c.pitch = -Mathf.Clamp(off * 4f + f.Trim, -0.7f, danger ? 1f : 0.7f);    // the game's + is nose down
            }
            else { c.pitch = -stick.x; f.Trim = 0f; f.Level = height; }
            c.roll = float.IsNaN(stick.y) ? Mathf.Clamp(Mathf.DeltaAngle(danger ? 0f : -f.Bank, left) * 0.03f, -0.6f, 0.6f) : stick.y;
            c.yaw = 0f;
            c.brake = 0f;                                                       // left as the pilot before had it otherwise
            f.Throttle = Mathf.Clamp01(f.Throttle + (f.Speed - a.speed) * 0.01f * Time.fixedDeltaTime);
            c.throttle = Mathf.Clamp01(f.Throttle + (f.Speed - a.speed) * 0.05f);
            a.FilterInputs();
            f.MaxG = Mathf.Max(f.MaxG, a.gForce);
            f.Lowest = Mathf.Min(f.Lowest, a.radarAlt);
            return true;
        }

        /// <summary>The highest ground on the way over the next 24 seconds, in metres above the sea.</summary>
        private static float Ground(Vector3 from, Vector3 velocity)
        {
            float top = 0f;
            for (int k = 0; k <= 12; k++)
                if (Physics.Raycast(from + new Vector3(velocity.x, 0f, velocity.z) * (2f * k) + Vector3.up * 4000f, Vector3.down, out var hit, 12000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask)) top = Mathf.Max(top, hit.point.y - Datum.LocalSeaY);
            return top;
        }

        [HarmonyPatch(typeof(PilotPlayerState), nameof(PilotPlayerState.FixedUpdateState))]
        internal static class PlayerPatch
        {
            private static bool Prefix(Pilot pilot) => !Steer(pilot);
        }

        /// <summary>
        /// Far from the camera the game swaps an AI aircraft to simplified physics and back; a stock Mercator may break up at
        /// that (part "physics" of the self-test shows it). A player's own is never swapped, and the test's stand in for those.
        /// </summary>
        [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SetPhysicsMode))]
        internal static class FullPhysicsPatch
        {
            internal static bool Off;
            private static bool Prefix(Aircraft __instance, bool simplePhysics, ref Cysharp.Threading.Tasks.UniTask __result)
            {
                if (Off || !simplePhysics || !Flown.ContainsKey(__instance)) return true;
                __result = Cysharp.Threading.Tasks.UniTask.CompletedTask;
                return false;
            }
        }

        /// <summary>Who breaks a Mercator's part off, and on what grounds.</summary>
        [HarmonyPatch(typeof(Unit), nameof(Unit.BreakPart))]
        internal static class BreakPatch
        {
            internal static readonly List<(Unit unit, string what)> Seen = new List<(Unit, string)>();
            private static void Prefix(Unit __instance, DamageableIndex partID, Vector3 velocity)
            {
                if (__instance.definition == null || (__instance.definition.jsonKey != Plugin.MercatorKey && __instance.definition.jsonKey != "UCAV1") || Seen.Count > 200) return;
                var calls = new System.Diagnostics.StackTrace(1, false).GetFrames();
                string by = string.Join(" < ", System.Linq.Enumerable.Take(System.Linq.Enumerable.Select(calls, f => f.GetMethod()?.DeclaringType?.Name + "." + f.GetMethod()?.Name), 7));
                Seen.Add((__instance, $"{Time.time:0.00} s (frame {Time.frameCount}): {__instance.definition.jsonKey}#{__instance.persistentID} part {partID}{(__instance is Aircraft a ? $", {a.gForce:0.0} g, {(a.simplePhysics ? "simple" : "full")}, {a.transform.position.magnitude:0} m from the scene's origin" : "")}, {by}"));
            }
        }

        /// <summary>Whose missile goes off near a Mercator or a Hammerhead, and where.</summary>
        internal static readonly List<string> Blasts = new List<string>();

        /// <summary>For the film: something goes off there, with so much explosive (kg).</summary>
        internal static System.Action<Vector3, float>? Blown;

        [HarmonyPatch(typeof(Missile), nameof(Missile.Detonate))]
        internal static class BlastPatch
        {
            private static void Prefix(Missile __instance)
            {
                Blown?.Invoke(__instance.transform.position, __instance.GetYield());
                Unit? near = null; float least = 400f;
                foreach (var a in UnitRegistry.allAircraft)
                {
                    if (a == null || a.definition == null || (a.definition.jsonKey != Plugin.MercatorKey && a.definition.jsonKey != "UCAV1")) continue;
                    float d = Vector3.Distance(a.transform.position, __instance.transform.position);
                    if (d < least) { least = d; near = a; }
                }
                if (near == null || Blasts.Count > 60) return;
                string Of(Unit? u) => u == null ? "nobody" : $"{u.definition?.jsonKey ?? u.name}#{u.persistentID} of {(u.NetworkHQ != null && u.NetworkHQ.faction != null ? u.NetworkHQ.faction.factionName : "no side")}";
                UnitRegistry.TryGetUnit(__instance.targetID, out var target);
                Blasts.Add($"{Time.time:0.0} s: {__instance.definition?.jsonKey ?? __instance.name} fired by {Of(__instance.owner)} at {Of(target)} goes off {least:0} m from {Of(near)}");
            }
        }

        /// <summary>Shells that hit the aircraft that fired them, in every test. (The game doesn't write down who did that: "hurt by nobody".)</summary>
        internal static readonly List<string> OwnHits = new List<string>(), OthersOwnHits = new List<string>();   // (ours, and the game's own aircraft)
        internal static int FriendHits;

        [HarmonyPatch(typeof(Unit), nameof(Unit.RegisterHit))]
        internal static class OwnHitPatch
        {
            private static void Prefix(Unit __instance, Unit hitUnit, Vector3 relativePos, WeaponInfo weaponInfo)
            {
                if (!(__instance is Aircraft a)) return;
                if (hitUnit != a) { if (hitUnit is Aircraft && hitUnit.NetworkHQ == a.NetworkHQ && a.NetworkHQ != null) FriendHits++; return; }
                bool ours = Flight.Find(a, out _, out var d); string kind = ours ? d.Name : "the game's own " + (a.definition?.jsonKey ?? "?");
                (ours ? OwnHits : OthersOwnHits).Add($"{Time.time:0.0} s: {kind} #{a.persistentID} with its {weaponInfo?.weaponName} at {relativePos:0.0}, {(a.pilots.Length > 0 ? a.pilots[0]?.currentState?.stateDisplayName : "")}, {a.speed:0} m/s, {Vector3.Angle(a.transform.forward, a.rb.linearVelocity):0} deg off its nose");
            }
        }

        /// <summary>What hits a Hammerhead, and whose it was: the first few of each.</summary>
        internal static readonly Dictionary<Unit, List<string>> Hits = new Dictionary<Unit, List<string>>();
        internal static bool CountHits;

        private static void Hit(Unit? to, string what)
        {
            if (!CountHits || to == null || to.definition == null || to.definition.jsonKey != "UCAV1") return;
            if (!Hits.TryGetValue(to, out var list)) Hits[to] = list = new List<string>();
            if (list.Count < 5) list.Add($"{Time.time:0.00} s {what}");
        }

        [HarmonyPatch(typeof(UnitPart), nameof(UnitPart.TakeDamage))]
        internal static class DamagePatch
        {
            private static void Prefix(UnitPart __instance, float pierceDamage, float blastDamage, float fireDamage, float impactDamage, PersistentID dealerID)
            {
                if (!CountHits) return;
                string by = UnitRegistry.TryGetUnit(dealerID, out var u) && u != null ? $"{u.definition?.jsonKey} \"{u.unitName}\" of {u.NetworkHQ?.faction?.factionName ?? "nobody"}" : "nobody known";
                Hit(__instance.parentUnit, $"{__instance.name} damaged (pierce {pierceDamage:0}, blast {blastDamage:0}, fire {fireDamage:0}, impact {impactDamage:0}) by {by}");
            }
        }

        [HarmonyPatch(typeof(AeroPart), nameof(AeroPart.TakeShockwave))]
        internal static class ShockPatch { private static void Prefix(AeroPart __instance, Vector3 origin, float overpressure) => Hit(__instance.parentUnit, $"{__instance.name} shockwave {overpressure:0.0} from {Vector3.Distance(origin, __instance.transform.position):0} m"); }

        /// <summary>
        /// What hurts a Mercator's crew, and whose it was. They have hit points of their own, and when they are gone the game takes the aircraft out of the fight,
        /// whole as it is. Whose crew is not to die of enemy fire: a test about something else goes on.
        /// </summary>
        internal static readonly List<string> Crew = new List<string>();
        internal static int Shots, Jolts;
        private static float _blast = -9f;
        internal static Aircraft? Spared;

        [HarmonyPatch(typeof(Pilot), nameof(Pilot.TakeDamage))]
        internal static class CrewPatch
        {
            private static bool Prefix(Pilot __instance, float pierceDamage, float blastDamage, float fireDamage, float impactDamage, PersistentID dealerID)
            {
                var a = __instance.aircraft;
                if (a == null || a.definition == null || a.definition.jsonKey != Plugin.MercatorKey) return true;
                string by = UnitRegistry.TryGetUnit(dealerID, out var u) && u != null ? $"{u.definition?.jsonKey}#{u.persistentID}" : "nobody known";
                Shots++;
                if (blastDamage > 30f && dealerID.IsValid) _blast = Time.time;
                if (Crew.Count < 40) Crew.Add($"{Time.time:0.0} s pierce {pierceDamage:0}, blast {blastDamage:0}, fire {fireDamage:0}, impact {impactDamage:0} by {by}");
                return a != Spared;
            }
        }

        /// <summary>More than 20 g hurts them, too. That may be the mod's doing, so it isn't kept from them.</summary>
        [HarmonyPatch(typeof(Pilot), nameof(Pilot.TakeGForceDamage))]
        internal static class JoltPatch
        {
            private static void Prefix(Pilot __instance, float sqrGForces)
            {
                var a = __instance.aircraft;
                if (a == null || a.definition == null || a.definition.jsonKey != Plugin.MercatorKey) return;
                bool blown = Mathf.Abs(Time.time - _blast) < 0.3f;               // (an enemy's missile went off beside it: not the mod's doing)
                if (!blown) Jolts++;
                if (Crew.Count < 40) Crew.Add($"{Time.time:0.0} s a jolt of {Mathf.Sqrt(sqrGForces):0} g{(blown ? " from that blast" : "")}");
            }
        }

        /// <summary>The camera stands where the self-test put it for a picture.</summary>
        [HarmonyPatch]
        internal static class CameraPatch
        {
            internal static bool Still;
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods() =>
                System.Linq.Enumerable.Where(System.Linq.Enumerable.Select(new[] { "Update", "LateUpdate", "FixedUpdate" }, n => (System.Reflection.MethodBase)AccessTools.DeclaredMethod(typeof(CameraStateManager), n)), m => m != null);
            private static bool Prefix() => !Still;
        }

        // ---------- what touches what ----------

        /// <summary>Every contact of a Mercator's or a Hammerhead's parts (the game throws sparks at those), by the two names.</summary>
        internal static readonly Dictionary<string, (int n, float first, float speed)> Contacts = new Dictionary<string, (int, float, float)>();

        [HarmonyPatch(typeof(AeroPart), "OnCollisionStay")]
        internal static class StayPatch { private static void Prefix(AeroPart __instance, Collision collision) => Note("rubs", __instance, collision); }
        [HarmonyPatch(typeof(AeroPart), "OnCollisionEnter")]
        internal static class EnterPatch { private static void Prefix(AeroPart __instance, Collision collision) => Note("hits", __instance, collision); }

        private static void Note(string how, AeroPart part, Collision c)
        {
            string key = part?.parentUnit?.definition?.jsonKey ?? "";
            if (key != Plugin.MercatorKey && key != "UCAV1") return;
            var other = c.collider;
            var owner = other == null ? null : other.GetComponentInParent<UnitPart>()?.parentUnit;
            string name = $"{key}#{part!.parentUnit.persistentID} {part.name} {how} {(owner != null ? $"{owner.definition.jsonKey}#{owner.persistentID} " : "")}{(other != null ? other.name : "?")}{(other != null && !other.enabled ? " (off)" : "")}";
            Contacts.TryGetValue(name, out var had);
            Contacts[name] = (had.n + 1, had.n == 0 ? Time.time : had.first, Mathf.Max(had.speed, c.relativeVelocity.magnitude));
        }

        /// <summary>Whoever leaves its aircraft (a drone's "pilot" can't: the game then puts an error in its log).</summary>
        [HarmonyPatch(typeof(Aircraft), "StartEjectionSequence")]
        internal static class EjectPatch
        {
            private static void Prefix(Aircraft __instance) => SelfTest.Note($"ejecting from {__instance.definition?.jsonKey} #{__instance.persistentID}, {__instance.radarAlt:0} m over the ground at {__instance.speed:0} m/s, {(__instance.pilots.Length > 0 ? __instance.pilots[0]?.currentState?.GetType().Name : "")}, parts off: {string.Join(", ", __instance.partLookup.Where(p => p == null || p.IsDetached()).Select(p => p == null ? "gone" : p.name).Take(5))}; {Hurt(__instance)}{(__instance.definition?.jsonKey == Plugin.DroneKey && __instance.radarAlt > 30f && !__instance.partLookup.Any(p => p == null || p.IsDetached()) ? "; before: " + FlightRecorder.Read(__instance) : "")}");
        }

        private static readonly AccessTools.FieldRef<Unit, Dictionary<PersistentID, float>> Credit = AccessTools.FieldRefAccess<Unit, Dictionary<PersistentID, float>>("damageCredit");

        /// <summary>Whose drone: a Mercator's, or the game's own from a base.</summary>
        internal static string Whose(Aircraft a) => Flight.Find(a, out var f, out var d) ? $"no. {d.Number} of Mercator #{(f.Mother == null ? "?" : f.Mother.persistentID.ToString())}, {d.Now}" : FlightRecorder.Was(a);

        /// <summary>By whom, as the game counts it, and where.</summary>
        internal static string Hurt(Aircraft a)
        {
            var by = Credit(a);
            string who = by == null || by.Count == 0 ? "hurt by nobody" : "hurt by " + string.Join(", ", by.OrderByDescending(k => k.Value).Take(3).Select(k => $"{(UnitRegistry.TryGetPersistentUnit(k.Key, out var u) ? (k.Key == a.persistentID ? "itself" : u.definition != null ? u.definition.unitName : u.unitName) : "?")} {k.Value:0}"));
            string where = string.Join(", ", a.partLookup.Where(p => p != null && !p.IsDetached() && p.hitPoints < 99f).OrderBy(p => p.hitPoints).Take(5).Select(p => $"{p.name} {p.hitPoints:0}"));
            return who + (where.Length > 0 ? " (" + where + ")" : "");
        }
    }
}
