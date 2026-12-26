// The self-test: do they obey? Six drones of five classes, with enemies all round that would draw them away, get every order there is, in
// every situation that once made them do something else. "obey": escort, hold, attack a truck, attack an aircraft, hunt, and orders in any
// order. "obeyhome": called home while the Mercator is too low for it, called back from under the arm, without weapons, almost without fuel.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private static readonly HashSet<Aircraft> Leaking = new HashSet<Aircraft>();
        /// <summary>
        /// What a drone does that it wasn't told to; nothing if it obeys. (One that is right above its target flies out first, to come in with
        /// its glide bombs: that is on its way there.)
        /// </summary>
        private static string Disobeys(Flight f, Drone d, Order order, Unit? target)
        {
            var state = d.Craft.pilots[0].currentState;
            bool dodges = state is AIPilotCombatModes && d.Craft.GetMissileWarningSystem().knownMissiles.Count > 0;
            string now = $"{d.Number} {d.Name}: {state?.GetType().Name} {state?.stateDisplayName}, {Vector3.Distance(d.Craft.transform.position, f.Mother.transform.position) / 1000f:0.0} km off, fuel {d.Craft.GetFuelLevel() * 100f:0} %, parts gone: {string.Join("+", d.Craft.partLookup.Where(p => p != null && p.IsDetached()).Select(p => p.name).DefaultIfEmpty("none"))}, hurt: {string.Join("+", d.Craft.partLookup.Where(p => p != null && p.hitPoints < 95f).Select(p => $"{p.name} {p.hitPoints:0}").DefaultIfEmpty("none"))}";
            if (dodges) return "";
            // shot at, with holes in its tanks: with its last fuel it may look for a base (noted, so that it is seen)
            if (d.Craft.GetFuelLevel() < 0.06f && order != Order.Home) { if (Leaking.Add(d.Craft)) _now?.Line("    its last fuel: " + now + "; hit by: " + (TestPilot.Hits.TryGetValue(d.Craft, out var hits) ? string.Join(" | ", hits) : "nothing noted")); return ""; }
            switch (order)
            {
                case Order.Attack: return target == null || target.disabled || (state is AIPilotCombatModes && Flight.PreyOf(d.Craft) == target) || (state is EscortPilot && (d.Around == target || !Flight.CanHurt(d, target))) ? "" : now + ", after " + (Flight.PreyOf(d.Craft) is Unit u ? Hammerheads.Called(u) : "nothing");
                case Order.Home: return state is RecoveryPilot || (state is EscortPilot && Flight.GoesHome(d)) || Deck.Never(d.Craft, f.Mother) != null ? "" : now;
                case Order.Hunt: return state is AIPilotCombatModes || state is EscortPilot || Flight.Unarmed(d.Craft) ? "" : now;       // (without weapons it comes home)
                // beside the Mercator or on the circle; or, once it has been there, after something that came near
                default: return d.Standing == order && !d.Homeward && (state is EscortPilot || (state is AIPilotCombatModes && d.Joined)) ? "" : now;
            }
        }

        private sealed class Bait
        {
            internal readonly List<Unit> All = new List<Unit>();
            private readonly Aircraft _a; private readonly FactionHQ _hq, _enemy; private readonly AircraftDefinition _plane;
            private float _seen, _next; private int _n;
            internal Bait(Aircraft a, FactionHQ hq, FactionHQ enemy) { (_a, _hq, _enemy) = (a, hq, enemy); Encyclopedia.Lookup.TryGetValue("trainer", out var t); _plane = (AircraftDefinition)t; }
            /// <summary>Trucks ahead and unarmed aircraft round about, always some, always known.</summary>
            internal void Keep(int trucks, int planes)
            {
                if (_a == null || _a.disabled) return;
                // (the planes shoot at the Mercator, which is not what this is about)
                foreach (var p in _a.partLookup) if (p != null) p.hitPoints = 1e7f;
                All.RemoveAll(u => u == null || u.disabled);
                foreach (var u in All.Where(u => Vector3.Distance(u.transform.position, _a.transform.position) > 24000f).ToList()) { All.Remove(u); Away(u); }
                if (Time.time > _next)
                {
                    _next = Time.time + 6f;
                    if (All.Count(u => u is GroundVehicle) < trucks) All.AddRange(Trucks(_a, _enemy, 3, out _));
                    if (All.Count(u => u is Aircraft) < planes)
                    {
                        var way = Quaternion.Euler(0f, 50f + 95f * _n++, 0f) * Vector3.ProjectOnPlane(_a.transform.forward, Vector3.up).normalized;
                        var p = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, _plane.unitPrefab, new Loadout(), 0.6f, default, (_a.transform.position + way * 12500f + Vector3.up * 500f).ToGlobalPosition(), Quaternion.LookRotation(_a.transform.forward, Vector3.up), _a.transform.forward * 170f, null!, _enemy, "Self-test bait", 0.1f, 0.1f);
                        if (p != null) All.Add(p);
                    }
                }
                if (Time.time > _seen) { _seen = Time.time + 1.5f; foreach (var u in All) _hq.RpcUpdateTrackingInfo(u.persistentID); }
            }
            internal void Clear() { foreach (var u in All) if (u != null) Away(u); All.Clear(); }
            private static void Away(Unit u) { if (u is Aircraft a) { foreach (var pilot in a.pilots) if (pilot != null && pilot.currentState != null) pilot.SwitchState(null); a.NetworkunitState = Unit.UnitState.Returned; a.Networkdisabled = true; foreach (var p in a.partLookup) if (p != null) Destroy(p.gameObject, 1f); } Destroy(u.gameObject, 1f); }
        }

        private static Loadout Mixed(HardpointSet[] sets) => new Loadout(sets.Select(x =>
        {
            string kind = x.name.StartsWith("Left Wingtip") ? Hammerheads.Strike : x.name.StartsWith("Right Wingtip") ? Hammerheads.Hunter : x.name.StartsWith("Left Inner") ? Hammerheads.Gunfighter : Hammerheads.Guardian;
            return new Loadout.Mount((StealthPods.Is(x) ? StealthPods.Mounts.First(m => m.jsonKey.StartsWith(kind)) : x.name == "Rear Drop Bays" ? Mount(Hammerheads.A2A) : null)!);
        }).ToList());

        private IEnumerator ObeyTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Aircraft a = null!; Flight f = null!;
            yield return Airborne(def, hq, home, Mixed(sets), 1200f, (x, y, _) => (a, f) = (x, y));
            if (f == null) yield break;
            Plugin.Recovery.Value = true;
            Deck.TestReload = 10f;
            TestPilot.CountHits = true;                                         // who shoots the drones that are lost
            var bait = new Bait(a, hq, enemy);
            // (the enemy's trainers have a gun, and now and then it hits the cockpit: that is the end of it, and this is about something else)
            TestPilot.Crew.Clear(); (TestPilot.Shots, TestPilot.Jolts, TestPilot.Spared) = (0, 0, a);
            bool Lost(string when)
            {
                if (a != null && !a.disabled) return false;
                Fail($"the Mercator was lost {when}: {(TestPilot.Crew.Count > 0 ? string.Join("; ", TestPilot.Crew.Skip(Math.Max(0, TestPilot.Crew.Count - 4))) : "nothing hit its crew")}");
                return true;
            }
            void Unhurt(string when)
            {
                Line($"  the Mercator's crew {when}: hit {TestPilot.Shots} times (that is kept from them here), {TestPilot.Jolts} jolts of more than 20 g{(TestPilot.Crew.Count > 0 ? ": " + string.Join("; ", TestPilot.Crew.Take(8)) : "")}");
                if (TestPilot.Jolts > 0) Fail("the Mercator was jolted hard enough to hurt its crew");
                TestPilot.Crew.Clear(); (TestPilot.Shots, TestPilot.Jolts) = (0, 0);
            }
            int asked = 0, not = 0;
            var course = new Dictionary<Drone, (float off, float time, float speed, float power, int fights)>();        // in the last attack, from 5 km away on: how far off the way to the target it flew
            var bearing = new Dictionary<Drone, List<(float at, float off, float speed, float high)>>();   // the same second by second, from the order on
            Time.timeScale = 2.5f;
            // the order, and from a moment later on for some seconds: does each do it?
            IEnumerator Told(string what, Order order, Unit? target, float seconds, Func<Drone, bool>? who = null)
            {
                a.weaponManager.ClearTargetList();
                if (target != null) a.weaponManager.AddTargetList(target);
                string said = f.Give(order);
                var to = f.Out.Where(d => who == null || who(d)).ToList();
                var wrong = new Dictionary<int, string>();
                var since = new Dictionary<int, float>();
                float t0 = Time.time, tell = 0f;
                course.Clear(); bearing.Clear();
                while (Time.time - t0 < seconds)
                {
                    bait.Keep(4, 2);
                    if (order == Order.Attack && target != null && Time.time - t0 > 15f)
                        foreach (var d in to)
                            if (d.Craft != null && !d.Craft.disabled && d.Around == null && d.Targets.Contains(target) && d.Craft.GetMissileWarningSystem().knownMissiles.Count == 0 && Flight.Across(d.Craft.GlobalPosition(), target.GlobalPosition()) > 5000f)
                            {
                                var way = target.transform.position - d.Craft.transform.position; way.y = 0f; var goes = d.Craft.rb.linearVelocity; goes.y = 0f;
                                if (!course.TryGetValue(d, out var c)) c.fights = d.Fights;
                                float dt = Time.fixedDeltaTime;
                                course[d] = (c.off + Vector3.Angle(way, goes) * dt, c.time + dt, c.speed + goes.magnitude * dt, c.power + d.Craft.GetInputs().throttle * dt, c.fights);
                            }
                    if (order == Order.Attack && target != null)
                        foreach (var d in to)
                            if (d.Craft != null && !d.Craft.disabled && d.Around == null)
                            {
                                if (!bearing.TryGetValue(d, out var b)) bearing[d] = b = new List<(float, float, float, float)>();
                                if (b.Count > 0 && Time.time - t0 - b[b.Count - 1].at < 1f) continue;
                                var way = target.transform.position - d.Craft.transform.position; way.y = 0f; var goes = d.Craft.rb.linearVelocity; goes.y = 0f;
                                b.Add((Time.time - t0, Vector3.Angle(way, goes), d.Craft.speed, d.Craft.radarAlt));
                            }
                    // an attack step by step: who is where, with what, and what keeps it
                    if (order == Order.Attack && target != null && Time.time - t0 > tell)
                    {
                        tell += 15f;
                        Line($"    {Time.time - t0:0} s: {string.Join("; ", to.Select(d => d.Craft == null || d.Craft.disabled ? $"{d.Number} LOST" : $"{d.Number} {d.Name} {Vector3.Distance(d.Craft.transform.position, target.transform.position) / 1000f:0.0} km from it, {d.Craft.transform.position.y - target.transform.position.y:0} m above, {(d.Around != null ? "flies out" : d.Craft.pilots[0].currentState?.stateDisplayName)}, {d.Craft.speed:0} m/s, {Flight.ArmsNow(d.Craft)}, targets {d.Targets.Count}{(d.Craft.GetMissileWarningSystem().knownMissiles.Count > 0 ? ", MISSILE after it" : "")}{(hq.IsTargetPositionAccurate(target, 100f) ? "" : ", target not seen exactly")}"))}");
                    }
                    if (target != null && !target.disabled && Time.frameCount % 30 == 0) hq.RpcUpdateTrackingInfo(target.persistentID);
                    if (Time.time - t0 > 1.2f) foreach (var d in to) if (d.Craft != null && !d.Craft.disabled && f.Out.Contains(d) && Time.timeSinceLevelLoad - d.LaunchedAt > 6f && !wrong.ContainsKey(d.Number) && !Flight.Unarmed(d.Craft))
                        {
                            string s = Disobeys(f, d, order, target);
                            if (s == "") since.Remove(d.Number);
                            else if (!since.ContainsKey(d.Number)) since[d.Number] = Time.time;
                            else if (Time.time - since[d.Number] > 0.6f) wrong[d.Number] = $"{Time.time - t0:0.0} s: {s}";
                        }
                    if (order == Order.Attack && (target == null || target.disabled)) break;
                    yield return new WaitForFixedUpdate();
                }
                asked += to.Count; not += wrong.Count;
                Line($"{what}: \"{said.Replace("\n", "; ")}\": {to.Count - wrong.Count} of {to.Count} obey{(target != null ? target.disabled ? $", target destroyed after {Time.time - t0:0} s" : ", target still there" : "")}{(wrong.Count > 0 ? "; NOT: " + string.Join(" | ", wrong.Values) : "")}");
                if (course.Count > 0) Line($"  on the way there: {string.Join(", ", course.Select(c => $"{c.Key.Number} {c.Key.Name} {c.Value.off / c.Value.time:0} degrees off at {c.Value.speed / c.Value.time:0} m/s with {c.Value.power / c.Value.time * 100f:0} % power for {c.Value.time:0} s, sent anew {c.Key.Fights - c.Value.fights} times"))}{(target is Aircraft fast && fast != null ? $"; the target flies {fast.speed:0} m/s" : "")}");
                // (one that was low and slow, with its back to the target, needs its time to turn round: it has to have done that by the end)
                foreach (var b in bearing) if (b.Value.Count > 0 && b.Value[0].off > 60f && b.Value.Count > 8) Line($"    {b.Key.Number} {b.Key.Name} turns to it: {string.Join(", ", b.Value.Where((x, i) => i % 4 == 0).Take(20).Select(x => $"{x.at:0} s {x.off:0} deg {x.speed:0} m/s {x.high:0} m"))}");
                bool Turned(Drone d) => bearing.TryGetValue(d, out var b) && b.Count > 8 && b[0].off > 60f && b.Skip(b.Count - 6).Average(x => x.off) < 30f;
                foreach (var c in course) if (c.Value.time > 20f && c.Value.off / c.Value.time > 45f && !Turned(c.Key)) Fail($"{c.Key.Number} {c.Key.Name} doesn't fly to what it was told to attack");
                foreach (var c in course) if (c.Value.time > 20f && c.Key.Fights - c.Value.fights > c.Value.time / 5f) Fail($"the pilot of {c.Key.Number} {c.Key.Name} is sent into its fight over and over");
            }
            for (float t0 = Time.time; Time.time - t0 < 15f;) { bait.Keep(4, 2); yield return new WaitForFixedUpdate(); }
            Line($"Obey: after 15 s on their own, {bait.All.Count} enemies round about: {List(f)}");

            yield return Told("Escort", Order.Escort, null, 100f);
            float far = f.Out.Max(d => Vector3.Distance(d.Craft.transform.position, a.transform.position));
            Line($"  after 100 s: {string.Join(", ", f.Out.Select(d => $"{d.Number} {Vector3.Distance(d.Craft.transform.position, a.transform.position) / 1000f:0.0} km {d.Now}{(d.Joined ? "" : ", NEVER in its place")}"))}");
            // (one that was fighting far off and down low may just be arriving)
            if (f.Out.Any(d => !d.Joined && Vector3.Distance(d.Craft.transform.position, a.transform.position) > 1500f) || far > 14000f) Fail("escorts don't come, or don't stay near");

            yield return Told("Hold", Order.Hold, null, 60f);
            var truck = bait.All.OfType<GroundVehicle>().OrderBy(u => Vector3.Distance(u.transform.position, a.transform.position)).FirstOrDefault();
            if (truck == null) { Fail("no truck to attack"); yield break; }
            // (a Gunfighter is for dogfights: it has to go there, but nobody promised that it hits a truck in the mountains)
            bool able = f.Out.Any(d => d.Kind != Hammerheads.Guardian && d.Kind != Hammerheads.Gunfighter && Flight.CanHurt(d, truck));
            yield return Told("Attack a truck", Order.Attack, truck, 160f, d => d.Kind != Hammerheads.Guardian && Flight.CanHurt(d, truck));
            if (truck != null && !truck.disabled) { if (able) Fail("the truck they were told to attack is still there"); else Line("  the truck is still there; only a Gunfighter was left to go for it"); }
            // one they were not told about stays out of it; and those that can do nothing to it say so
            var plane = bait.All.OfType<Aircraft>().Where(u => u != null && !u.disabled).OrderBy(u => Vector3.Distance(u.transform.position, a.transform.position)).FirstOrDefault();
            for (float end = Time.time + 20f; plane == null && Time.time < end;) { bait.Keep(4, 2); plane = bait.All.OfType<Aircraft>().FirstOrDefault(u => u != null && !u.disabled); yield return new WaitForFixedUpdate(); }
            if (plane == null) { Fail("no aircraft to attack"); yield break; }
            var cant = f.Out.Where(d => d.Kind != Hammerheads.Guardian && !Flight.CanHurt(d, plane)).ToList();
            yield return Told("Attack an aircraft", Order.Attack, plane, 200f, d => d.Kind != Hammerheads.Guardian && Flight.CanHurt(d, plane));
            if (Lost("while they were told to attack")) yield break;
            if (cant.Any(d => d.Targets.Count > 0)) Fail("a Strike drone was sent after a flying aircraft");
            if (cant.All(d => d.Kind != Hammerheads.Strike)) Fail("there was no Strike drone left to be told to attack a flying aircraft");
            if (plane != null && !plane.disabled)
            {
                // one that is far away and as fast as they are takes longer than this: then they have to be on their way to it still
                bool after = course.Any(c => c.Key.Craft != null && !c.Key.Craft.disabled && c.Value.time > 100f && c.Key.Targets.Contains(plane));
                if (after) Line($"  the aircraft is still there; they have been after it all the time"); else Fail("the aircraft they were told to attack is still there");
            }

            // whatever comes, one after the other, to all or to some; each time every one of them has to do just that
            Unhurt("so far");
            bait.Clear();
            yield return Airborne(def, hq, home, Mixed(sets), 1200f, (x, y, _) => (a, f) = (x, y));
            if (f == null) yield break;
            bait = new Bait(a, hq, enemy);
            TestPilot.Crew.Clear(); (TestPilot.Shots, TestPilot.Jolts, TestPilot.Spared) = (0, 0, a);
            Time.timeScale = 2.5f;
            var rolls = new System.Random(75);
            var last = f.Out.ToDictionary(d => d, _ => (Order.Hunt, (Unit?)null));
            foreach (var d in f.Out) f.Do(d, Order.Hunt, new List<Unit>(), a.GlobalPosition());
            var orders = new[] { Order.Escort, Order.Hold, Order.Hunt, Order.Attack, Order.Home, Order.Attack, Order.Hold };
            int kept = -1;
            var faults = new List<string>();
            int storm = 0;
            for (int k = 0; k < 30 && f.Out.Count > 0; k++)
            {
                // always armed; and those sent home get something else to do next, or there would soon be none left out here
                foreach (var d in f.Out) foreach (var st in d.Craft.weaponStations) if (st.Ammo < st.FullAmmo) st.SetAmmoLevel(1f);
                f.Pick = kept >= 0 ? kept : rolls.Next(f.Out.Count + 1);
                var order = kept >= 0 ? orders[rolls.Next(3)] : orders[rolls.Next(orders.Length)];
                kept = order == Order.Home ? f.Pick : -1;
                var target = order == Order.Attack ? bait.All.Where(u => u != null && !u.disabled).OrderBy(_ => rolls.Next()).FirstOrDefault() : null;
                var picked = f.Out.Where(d => f.Picked(d)).ToList();
                if (order == Order.Attack) picked.RemoveAll(d => target == null || !Flight.CanHurt(d, target) || (f.Pick == 0 && d.Kind == Hammerheads.Guardian));
                a.weaponManager.ClearTargetList();
                if (target != null) a.weaponManager.AddTargetList(target);
                string said = f.Give(order);
                if (order == Order.Hunt) picked.RemoveAll(d => Flight.Unarmed(d.Craft));
                foreach (var d in picked) last[d] = (order, target);
                for (float t0 = Time.time; Time.time - t0 < 3.5f;) { bait.Keep(4, 2); yield return new WaitForFixedUpdate(); }
                List<(Drone d, string s)> Look()
                {
                    var bad = new List<(Drone, string)>();
                    foreach (var d in f.Out)
                    {
                        if (!last.TryGetValue(d, out var l) || d.Craft == null || d.Craft.disabled || (l.Item1 == Order.Attack && (l.Item2 == null || l.Item2.disabled || Flight.Unarmed(d.Craft)))) continue;
                        storm++;
                        string s = Disobeys(f, d, l.Item1, l.Item2);
                        if (s != "") bad.Add((d, $"{k + 1}. ({said.Replace("\n", "; ")}): {s}, told to {l.Item1}"));
                    }
                    return bad;
                }
                var wrong = Look();
                // one that has just shaken a missile off needs a moment to go on
                if (wrong.Count > 0) { yield return new WaitForSeconds(0.8f); var still = Look(); faults.AddRange(wrong.Where(w => still.Any(s => s.d == w.d)).Select(w => w.s)); }
            }
            Line($"30 orders in a row to all or some of them: {storm - faults.Count} of {storm} times a drone was doing what it was last told{(faults.Count > 0 ? "; NOT: " + string.Join(" | ", faults.Take(8)) : "")}");
            Line($"  {asked - not} of {asked} obeyed the orders before; now {List(f)}");
            Lost("in the row of orders");
            Unhurt("in the row of orders");
            TestPilot.Spared = null;
            if (storm < 120) Fail($"only {storm} looks at drones in the row of orders");
            if (not > 0 || faults.Count > 0) Fail($"{not + faults.Count} times a drone didn't do what it was told");

            bait.Clear();
            Time.timeScale = 1f;
            Deck.TestReload = 0f;
            Release();
        }

        // ---------- the targets selected, and nothing else ----------

        private static readonly List<(Aircraft by, Unit? at, string what)> Shots = new List<(Aircraft, Unit?, string)>();
        private static readonly HashSet<Missile> Counted = new HashSet<Missile>();
        /// <summary>Who was selected; and the shots that went to one of them, noted when they were fired: later the target is gone.</summary>
        private static readonly HashSet<Unit> Chosen = new HashSet<Unit>();
        private static int Right;
        private static void CountShot(Missile __result, Unit target, Unit owner) { if (__result != null && owner is Aircraft a && Flight.Find(a, out _, out _) && Counted.Add(__result)) { bool right = target != null && Chosen.Contains(target); if (right) Right++; Shots.Add((a, target, (right ? "" : "wrong ") + (__result.definition != null ? __result.definition.unitName : __result.name))); } }

        /// <summary>
        /// Eight trucks close together, two of them selected, enemy aircraft about: every missile and bomb counts, and who it was fired at. Once as the
        /// game's pilot would do it, once as it has to be. Then the two are gone, the six still stand there: not a shot more, and all come back.
        /// </summary>
        private IEnumerator FocusTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var harmony = new Harmony(Plugin.Guid + ".shots");
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(Spawner)).Where(m => m.Name == nameof(Spawner.SpawnMissile))) harmony.Patch(m, postfix: new HarmonyMethod(AccessTools.Method(typeof(SelfTest), nameof(CountShot))));
            foreach (bool strict in new[] { false, true })
            {
                Flight.Strict = strict;
                Aircraft a = null!; Flight f = null!;
                var loadout = new Loadout(sets.Select(x => new Loadout.Mount((StealthPods.Is(x) ? StealthPods.Mounts.First(m => m.jsonKey.StartsWith(x.name.Contains("Wingtip") ? Hammerheads.A2G : x.name.StartsWith("Left") ? Hammerheads.Strike : Hammerheads.Hunter)) : x.name == "Rear Drop Bays" ? Mount(Hammerheads.Gunfighter) : null)!)).ToList());
                yield return Airborne(def, hq, home, loadout, 900f, (x, y, _) => (a, f) = (x, y));
                if (f == null) yield break;
                foreach (var d in f.Out) (d.Standing, d.Told, d.StandBy) = (Order.Hunt, false, false);
                var trucks = Trucks(a, enemy, 8, out var kind);
                if (trucks.Count < 6) { Fail("no ground for the trucks"); yield break; }
                var middle = trucks.OrderBy(t => trucks.Sum(o => Vector3.Distance(o.transform.position, t.transform.position))).Take(2).Cast<Unit>().ToList();
                var bait = new Bait(a, hq, enemy);
                void Known() { foreach (var t in trucks) if (t != null && !t.disabled) hq.RpcUpdateTrackingInfo(t.persistentID); }
                Known();
                a.weaponManager.ClearTargetList();
                foreach (var t in middle) a.weaponManager.AddTargetList(t);
                Shots.Clear(); Chosen.Clear(); Chosen.UnionWith(middle); Right = 0;
                float spread = trucks.Max(t => Vector3.Distance(t.transform.position, middle[0].transform.position));
                string said = f.Give(Order.Attack);
                Time.timeScale = 2f;
                float t0 = Time.time, seen = 0f, done = -1f; int looks = 0;
                var sent = f.Out.Where(d => d.Targets.Count > 0).ToList();
                while (Time.time - t0 < 170f && (done < 0f || Time.time - t0 < done + 70f))
                {
                    if (Time.time > seen) { seen = Time.time + 1.5f; Known(); }
                    bait.Keep(0, 2);
                    looks += sent.Count(d => d.Craft != null && !d.Craft.disabled && Flight.PreyOf(d.Craft) is Unit u && !u.disabled && !middle.Contains(u));
                    if (done < 0f && middle.All(t => t == null || t.disabled)) done = Time.time - t0;
                    yield return new WaitForFixedUpdate();
                }
                int right = Right, wrong = Shots.Count - Right, lost = trucks.Count(t => !middle.Contains(t) && (t == null || t.disabled));
                Line($"Two of {trucks.Count} {kind.unitName} selected, the others within {spread:0} m, {bait.All.Count} enemy aircraft about, {(strict ? "as it is now" : "only the choice of target narrowed down, as in 1.1.0")}: \"{said.Replace("\n", "; ")}\"");
                Line($"  the two {(done < 0f ? "are NOT destroyed" : $"destroyed after {done:0} s")}; {Shots.Count} missiles and bombs fired: {right} at them, {wrong} at others ({string.Join(", ", Shots.GroupBy(s => s.what).Select(g => $"{g.Count()} {g.Key}"))}); others lost: {lost}; looks at others: {looks}; 70 s later: {List(f)}");
                if (strict)
                {
                    if (done < 0f) Fail("the targets selected weren't destroyed");
                    if (wrong > 0 || lost > 0 || looks > 0) Fail($"distracted: {wrong} shots at others, {lost} of them lost");
                    if (sent.Any(d => f.Out.Contains(d) && !Flight.GoesHome(d) && d.Now != Doing.StandingBy)) Fail("a drone that has done what it was sent for doesn't wait for the next order");
                }
                foreach (var t in trucks) if (t != null) Destroy(t.gameObject);
                bait.Clear();
                Time.timeScale = 1f;
                Release();
            }
            Flight.Strict = true;
            harmony.UnpatchSelf();
        }

        private IEnumerator ObeyHomeTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!;
            yield return Airborne(def, hq, home, Mixed(sets), 900f, (x, y, _) => (a, f) = (x, y));
            if (f == null) yield break;
            Plugin.Recovery.Value = true;
            Deck.TestReload = 10f;
            var deck = a.GetComponent<Deck>();
            var course = TestPilot.Take(a);
            int all = f.Out.Count, bases = 0;
            // to a base, that is what none of them may do
            IEnumerator Watch(float seconds, Func<bool>? done = null) { for (float t0 = Time.time; Time.time - t0 < seconds && (done == null || !done());) { bases += f.Out.Count(d => d.Craft.pilots[0].currentState is AIPilotLandingState); yield return new WaitForFixedUpdate(); } }
            void Empty(IEnumerable<Drone> l) { foreach (var d in l) foreach (var s in d.Craft.weaponStations) { foreach (var w in s.Weapons) if (w is MountedMissile) w.ForceRemoval(); else w.SetAmmoLevel(0f); s.AccountAmmo(); } }
            void Fuel(IEnumerable<Drone> l, float level) { foreach (var d in l) { float now = d.Craft.GetFuelLevel(); foreach (var t in d.Craft.GetFuelTanks()) if (t != null) t.fuelMass *= level / Mathf.Max(now, 0.001f); } }
            Time.timeScale = 2.5f;
            // told to hunt, with nothing there to hunt: they stay out
            f.Give(Order.Hunt);
            yield return Watch(60f);
            Line($"Told to hunt with nothing to hunt, 60 s later: {string.Join(", ", f.Out.Select(d => $"{d.Number} {Vector3.Distance(d.Craft.transform.position, a.transform.position) / 1000f:0.0} km {d.Now}"))}");
            if (f.Out.Count != all || f.Out.Any(d => d.Homeward || Disobeys(f, d, Order.Hunt, null) != "")) Fail("drones told to hunt go home for want of a target");
            foreach (var d in f.Out) d.Told = false;                            // as if never told

            // without weapons they turn for home; told to stay, they stay; and so when they are low on fuel
            Empty(f.Out);
            yield return Watch(3f);
            string left = List(f);
            int off = f.Out.Count(d => Flight.GoesHome(d));
            string stay = f.Give(Order.Escort);
            yield return Watch(25f);
            var bad = f.Out.Select(d => Disobeys(f, d, Order.Escort, null)).Where(s => s != "").ToList();
            Line($"Out of weapons {off} of {f.Out.Count} turn for home by themselves ({left}); \"{stay}\", and 25 s later {f.Out.Count - bad.Count} of {all} do{(bad.Count > 0 ? "; NOT: " + string.Join(" | ", bad) : "")}");
            if (off < all - 1 || bad.Count > 0 || f.Out.Count != all) Fail("drones without weapons don't do what they are told");          // (a Guardian has its laser)
            string attack, hunt = f.Give(Order.Hunt);
            var truck = Trucks(a, FactionRegistry.HQLookup.Values.First(h => h != null && h != hq), 1, out _).FirstOrDefault();
            if (truck != null) { hq.RpcUpdateTrackingInfo(truck.persistentID); a.weaponManager.ClearTargetList(); a.weaponManager.AddTargetList(truck); }
            attack = f.Give(Order.Attack);
            Line($"  told to hunt: \"{hunt.Replace("\n", "; ")}\"; to attack: \"{attack.Replace("\n", "; ")}\"");
            if (!hunt.Contains("out of weapons") || !attack.Contains("out of weapons")) Fail("drones that can't do it don't say so");
            if (truck != null) Destroy(truck.gameObject);
            Fuel(f.Out, 0.15f);
            f.Give(Order.Hold);
            yield return Watch(25f);
            bad = f.Out.Select(d => Disobeys(f, d, Order.Hold, null)).Where(s => s != "").ToList();
            Line($"With 15% of fuel, told to hold: {f.Out.Count - bad.Count} of {all} do{(bad.Count > 0 ? "; NOT: " + string.Join(" | ", bad) : "")}; {List(f)}");
            if (bad.Count > 0 || f.Out.Count != all) Fail("drones low on fuel don't do what they are told");
            var one = f.Out[0];
            Fuel(new[] { one }, 0.05f);
            yield return Watch(3f);
            Line($"  with the last 5% one comes home: {one.Craft.pilots[0].currentState?.GetType().Name} {one.Now}; the others {List(f)}");
            if (!Flight.GoesHome(one) || !(one.Craft.pilots[0].currentState is RecoveryPilot || one.Now == Doing.Waiting)) Fail("a drone with its last fuel doesn't come home");
            Fuel(f.Out, 0.6f);
            Fuel(new[] { one }, 0.3f);

            // called home while the Mercator flies too low for it: they wait beside it; then it climbs, and they come aboard
            f.Give(Order.Escort);
            yield return Watch(15f);
            Deck.TestLow = true;                                                // as if too near the ground
            string low = f.Give(Order.Home);
            yield return Watch(110f);
            Line($"\"{low}\" while the Mercator is too low for it; 110 s later: {string.Join(", ", f.Out.Select(d => $"{d.Number} {Vector3.Distance(d.Craft.transform.position, a.transform.position):0} m {d.Now}"))}; on their way to a base: {bases} looks");
            int waited = f.Out.Count(d => d.Now == Doing.Waiting && Vector3.Distance(d.Craft.transform.position, a.transform.position) < 2500f);
            Deck.TestLow = false;
            // on the way in, one is called back from right under the Mercator: out again, and beside it
            Drone? called = null;
            yield return Watch(200f, () => (called = f.Out.FirstOrDefault(d => d.Craft.pilots[0].currentState is RecoveryPilot p && p.Guided && p.Leg >= 1 && p.Leg < 3)) != null);
            if (called == null) Fail("none came under the arm after the Mercator climbed");
            else
            {
                f.Do(called, Order.Escort, new List<Unit>(), a.GlobalPosition());
                TestPilot.Contacts.Clear();
                yield return Watch(45f);
                Line($"Called back from under the arm: {Vector3.Distance(called.Craft.transform.position, a.transform.position):0} m from the Mercator now, {called.Now}");
                if (Touched("on its way out")) Fail("a drone called back touched something");
                if (!f.Out.Contains(called) || Disobeys(f, called, Order.Escort, null) != "") Fail("a drone called back from under the arm doesn't obey");
                f.Do(called, Order.Home, new List<Unit>(), a.GlobalPosition());
            }
            float from = Time.time;
            yield return Watch(420f, () => f.Out.Count == 0);
            Line($"  all aboard {Time.time - from:0} s later: {deck.Recovered} of {all} recovered, {f.Out.Count} still out ({List(f)}); on their way to a base: {bases} looks");
            if (deck.Recovered != all || bases > 0 || waited != all) Fail($"called home while the Mercator was low, {deck.Recovered} of {all} came, {bases} looks at a base");
            Time.timeScale = 1f;
            Deck.TestReload = 0f;
            Release();
        }
    }
}
