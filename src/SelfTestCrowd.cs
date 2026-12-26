// "crowd": all six in the same place at once, again and again: on their way home by themselves right after the launch; or sent at one target
// together, and called back together. How near do any two of them get to each other, before they are guided in? By turns with the look-out
// (Clearance.cs) and without it.
// ("rounds 12": so many.)
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private IEnumerator CrowdTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            string parts = Plugin.SelfTestParts.Value;
            int rounds = parts.Contains("rounds ") ? int.Parse(parts.Substring(parts.IndexOf("rounds ") + 7).Split(',')[0]) : 6;
            var near = new Dictionary<bool, List<float>> { [true] = new List<float>(), [false] = new List<float>() };
            var mother = new Dictionary<bool, List<float>> { [true] = new List<float>(), [false] = new List<float>() };
            var took = new Dictionary<bool, List<float>> { [true] = new List<float>(), [false] = new List<float>() };
            var gone = new Dictionary<bool, int> { [true] = 0, [false] = 0 };
            var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            for (int r = 0; r < rounds; r++)
            {
                bool with = Clearance.On = r % 2 == 0;
                // from the first launch on: they circle there close together, without anything to do
                var early = new Dictionary<(Aircraft, Aircraft), (float least, float at)>(); bool on = false; var all_ = new HashSet<Aircraft>(); var tapes = new Dictionary<(Aircraft, Aircraft), (float at, string what)>();
                IEnumerator Early(Aircraft m)
                {
                    float began = Time.time; var born = new Dictionary<Aircraft, float>();
                    while (!on && m != null && !m.disabled && Time.time - began < 60f)
                    {
                        var o = Flight.Of(m)?.Out.Where(d => d.Craft != null && !d.Craft.disabled).Select(d => d.Craft).ToList() ?? new List<Aircraft>();
                        foreach (var c in o) if (!born.ContainsKey(c)) { born[c] = Time.time; all_.Add(c); }
                        for (int i = 0; i < o.Count; i++)
                            for (int j = i + 1; j < o.Count; j++)
                            {
                                if (Time.time - Mathf.Max(born[o[i]], born[o[j]]) < 5f) continue;       // (side by side out of their pods, each its own way)
                                float d = Vector3.Distance(o[i].transform.position, o[j].transform.position);
                                if (!early.TryGetValue((o[i], o[j]), out var l) || d < l.least) early[(o[i], o[j])] = (d, Time.time - began);
                                if (d < 260f && (!tapes.TryGetValue((o[i], o[j]), out var tape) || Time.time - tape.at > 0.5f))
                                {
                                    var mt = m.transform; Aircraft x = o[i], y = o[j];
                                    var head = Quaternion.Inverse(Quaternion.LookRotation(Vector3.ProjectOnPlane(mt.forward, Vector3.up), Vector3.up));      // (right, up, ahead; level, however the Mercator lies)
                                    string One(Aircraft c) => Flight.Find(c, out _, out var n) ? $"{n.Number} {Time.time - born[c]:0.0} s out, {c.pilots[0].currentState?.GetType().Name}{(Departure.Turning(c) ? " turning away" : "")}{(Flight.PreyOf(c) is Unit u ? $" after {u.definition?.unitName} {Vector3.Distance(u.transform.position, c.transform.position) / 1000f:0.0} km" : "")} at {head * (c.transform.position - mt.position):0} flying {head * c.rb.linearVelocity:0}, gives way {head * n.Clear.Now:0}{(n.Tumbles ? ", TUMBLES" : "")}" : "?";
                                    tapes[(x, y)] = (Time.time, (tapes.TryGetValue((x, y), out var b4) ? b4.what + " | " : "") + $"{d:0} m: {One(x)}; {One(y)}");
                                }
                            }
                        yield return new WaitForFixedUpdate();
                    }
                }
                _aloft = Early;
                Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
                yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f + 400f * (r / 2 % 4), (x, y, z) => (a, f, drones) = (x, y, z));
                _aloft = null;
                if (f == null) { Clearance.On = true; yield break; }
                SceneSingleton<CameraStateManager>.i.SetFollowingUnit(a);
                var t = a.transform;
                Time.timeScale = 3f;

                // the least between any two that aren't both guided, until each has been guided once
                IEnumerator Coming(string how, float most, bool home_ = true)
                {
                    var film_ = new Dictionary<(Aircraft, Aircraft), (float at, string what)>();
                    var least = new Dictionary<(Aircraft, Aircraft), float>(); var past = new Dictionary<Aircraft, float>(); var guided = new HashSet<Aircraft>();
                    var all = f.Out.Where(d => d.Craft != null).Select(d => d.Craft).ToList(); float t0 = Time.time;
                    while (Time.time - t0 < most && a != null && !a.disabled && (!home_ || all.Any(x => x != null && !x.disabled && !guided.Contains(x))))
                    {
                        for (int i = 0; i < all.Count; i++)
                        {
                            var x = all[i];
                            if (x == null || x.disabled || Deck.Gone.Contains(x)) continue;
                            if (RecoveryPilot.GuidedNow.Contains(x)) guided.Add(x);
                            else { float m = Vector3.Distance(x.transform.position, t.position); if (!past.TryGetValue(x, out float p) || m < p) past[x] = m; }
                            for (int j = i + 1; j < all.Count; j++)
                            {
                                var y = all[j];
                                if (y == null || y.disabled || Deck.Gone.Contains(y) || (RecoveryPilot.GuidedNow.Contains(x) && RecoveryPilot.GuidedNow.Contains(y))) continue;
                                float d = Vector3.Distance(x.transform.position, y.transform.position);
                                if (!least.TryGetValue((x, y), out float l) || d < l) least[(x, y)] = d;
                                // (what those two were at, half a second at a time, while they are that near)
                                if (d < 45f && (!film_.TryGetValue((x, y), out var tape) || Time.time - tape.at > 0.5f))
                                {
                                    string One(Aircraft c) => Flight.Find(c, out _, out var m) ? $"{m.Number} {c.pilots[0].currentState?.GetType().Name}{(Departure.Turning(c) ? " turning away" : "")} {c.speed:0} m/s, gives way {t.InverseTransformDirection(m.Clear.Now):0}{(m.Tumbles ? ", TUMBLES" : "")}" : "?";
                                    var rel = t.InverseTransformDirection(y.transform.position - x.transform.position); var fast = t.InverseTransformDirection(y.rb.linearVelocity - x.rb.linearVelocity);
                                    film_[(x, y)] = (Time.time, (film_.TryGetValue((x, y), out var b4) ? b4.what + " | " : "") + $"{Time.time - t0:0.0} s {d:0} m, {rel:0} closing {fast:0}: {One(x)}; {One(y)}");
                                }
                            }
                        }
                        yield return new WaitForFixedUpdate();
                    }
                    foreach (var k in least.Where(k => k.Value < 25f)) Line($"    {k.Value:0} m apart: {(film_.TryGetValue(k.Key, out var how_) ? how_.what : "")}");
                    int lost = all.Count(x => x == null ? false : x.disabled && !Deck.Gone.Contains(x));
                    gone[with] += lost;
                    near[with].AddRange(least.Values); mother[with].AddRange(past.Values); if (home_) took[with].Add(Time.time - t0);
                    var closest = least.OrderBy(k => k.Value).Take(3).Select(k => $"{k.Value:0}");
                    Line($"  round {r + 1}, {(with ? "looking out" : "as before")}, {how}: {(home_ ? $"{guided.Count} of {all.Count} guided in after {Time.time - t0:0} s" : $"{all.Count} for {Time.time - t0:0} s")}; the nearest two were {string.Join(", ", closest)} m apart; to the Mercator {past.Values.DefaultIfEmpty(0f).Min():0} m{(lost > 0 ? $"; {lost} LOST: " + string.Join("; ", all.Where(x => x != null && x.disabled && !Deck.Gone.Contains(x)).Select(x => TestPilot.Hurt(x))) : "")}");
                }

                yield return new WaitForSeconds(6f);                            // (out from under the Mercator first)
                on = true;
                foreach (var k in early.Where(k => k.Value.least < 25f)) Line($"    {k.Value.least:0} m apart: {(tapes.TryGetValue(k.Key, out var t2) ? t2.what : "")}");
                int met = all_.Count(x => x != null && x.disabled && !Deck.Gone.Contains(x));
                gone[with] += met; near[with].AddRange(early.Values.Select(v => v.least));
                Line($"  round {r + 1}, {(with ? "looking out" : "as before")}, right after the launch: {all_.Count} drones; the nearest two were {string.Join(", ", early.Values.OrderBy(v => v.least).Take(3).Select(v => $"{v.least:0} m ({v.at:0} s)"))} apart{(met > 0 ? $"; {met} LOST" : "")}");
                GroundVehicle? truck = r / 2 % 2 == 0 ? null : new[] { 0f, 45f, -45f, 90f, -90f }.Select(b => Trucks(a, foe, 1, out _, b).FirstOrDefault()).FirstOrDefault(x => x != null);
                if (truck == null) yield return Coming("home by themselves", 80f);
                else
                {
                    IEnumerator Seeing() { while (truck != null && !truck.disabled && a != null) { hq.RpcUpdateTrackingInfo(truck.persistentID); yield return new WaitForSeconds(1.5f); } }
                    StartCoroutine(Seeing());
                    yield return new WaitForSeconds(0.5f);
                    a.weaponManager.ClearTargetList(); a.weaponManager.AddTargetList(truck);
                    f.Give(Order.Attack);
                    a.weaponManager.ClearTargetList();
                    yield return Coming("at one target together", 28f, false);
                    f.Give(Order.Home);
                    yield return new WaitForSeconds(0.5f);
                    yield return Coming("called back together", 130f);
                    if (truck != null) Destroy(truck.gameObject);
                }
                foreach (var c in TestPilot.Contacts.Where(c => c.Key.Split('#').Length > 2 && c.Key.Contains("hits UCAV1#") && c.Key.StartsWith("UCAV1#") && c.Key.Split(' ')[0] != c.Key.Substring(c.Key.IndexOf("hits ") + 5).Split(' ')[0]).Take(4)) Line($"    touched: {c.Key} at {c.Value.speed:0.0} m/s");
                Time.timeScale = 1f;
                Release();
            }
            Clearance.On = true;
            foreach (bool with in new[] { false, true })
            {
                var l = near[with];
                Line($"{(with ? "Looking out for each other" : "As before")}: {l.Count} pairs; nearer than 10 m {l.Count(d => d < 10f)}, than 20 m {l.Count(d => d < 20f)}, than 30 m {l.Count(d => d < 30f)}, than 45 m {l.Count(d => d < 45f)}; the nearest {l.DefaultIfEmpty(0f).Min():0} m; past the Mercator at {mother[with].DefaultIfEmpty(0f).Min():0} m; {gone[with]} lost; all guided in after {took[with].DefaultIfEmpty(0f).Average():0} s");
            }
            Line($"  out of control meanwhile: {FlightRecorder.Spins}; caught themselves: {Catch.Caught}");
            if (near[true].Any(d => d < 9f) || gone[true] > 0) Fail("two of them met on their way home");
        }

        /// <summary>
        /// "neighbours": two Motherships of the same side next to each other. The drones of both are sent at one target together, then to hold at one
        /// and the same place, then called home together. Do those of the one look out for those of the other? By turns with that and without.
        /// ("rounds 12": so many; "always": never without.)
        /// </summary>
        private IEnumerator NeighboursTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            string parts = Plugin.SelfTestParts.Value;
            int rounds = parts.Contains("rounds ") ? int.Parse(parts.Substring(parts.IndexOf("rounds ") + 7).Split(',')[0]) : 6;
            var phases = new[] { "attack", "hold", "home" };
            // for each phase, with and without: how near each two came, of different Motherships and of the same; and a drone to the neighbour itself
            var near = new Dictionary<(bool with, int phase), List<float>>(); var own = new Dictionary<(bool, int), List<float>>(); var past = new Dictionary<(bool, int), List<float>>();
            var gone = new Dictionary<bool, int> { [true] = 0, [false] = 0 };
            foreach (bool with in new[] { true, false }) for (int k = 0; k < 3; k++) (near[(with, k)], own[(with, k)], past[(with, k)]) = (new List<float>(), new List<float>(), new List<float>());
            var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            for (int r = 0; r < rounds; r++)
            {
                bool with = Clearance.Others = parts.Contains("always") || r % 2 == 0;
                Aircraft a = null!; Flight f = null!;
                yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f + 400f * (r / 2 % 3), (x, y, _) => (a, f) = (x, y));
                if (f == null) break;
                var t = a.transform;
                var b = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, def.unitPrefab, Loadout(sets, full: true), 0.6f, default, (t.position + t.right * 350f - t.forward * 150f).ToGlobalPosition(), t.rotation, t.forward * a.speed, null!, hq, "Self-test neighbour", 1f, 0.5f);
                for (float end = Time.unscaledTime + 20f; Time.unscaledTime < end && b != null && (b.weaponStations == null || b.weaponStations.Count == 0);) yield return null;
                yield return new WaitForSecondsRealtime(1.5f);
                if (b == null) { Fail("no second Mothership"); break; }
                Hold(b);
                TestPilot.Take(b).Speed = 170f;
                yield return Level(2f);
                yield return LaunchAll(b);
                yield return new WaitForSeconds(5f);
                var g = Flight.Of(b);
                if (g == null || g.Out.Count == 0) { Fail("the second Mothership let none go"); break; }
                SceneSingleton<CameraStateManager>.i.SetFollowingUnit(a);
                Time.timeScale = 3f;
                // (three close together: one alone is gone before the second dozen of shells)
                var trucks = new[] { 0f, 45f, -45f, 90f, -90f }.Select(w => Trucks(a, foe, 3, out _, w)).FirstOrDefault(x => x.Count > 0) ?? new List<GroundVehicle>();
                IEnumerator Seeing() { while (a != null && trucks.Any(x => x != null && !x.disabled)) { foreach (var x in trucks) if (x != null && !x.disabled) hq.RpcUpdateTrackingInfo(x.persistentID); yield return new WaitForSeconds(1.5f); } }
                StartCoroutine(Seeing());
                yield return new WaitForSeconds(0.5f);
                var mine = f.Out.Where(d => d.Craft != null).Select(d => d.Craft).ToList(); var its = g.Out.Where(d => d.Craft != null).Select(d => d.Craft).ToList();
                var said = new List<string>();
                bool Counts(Aircraft x) => x != null && !x.disabled && !Deck.Gone.Contains(x);
                string One(Aircraft c) => Flight.Find(c, out _, out var n) ? $"{(mine.Contains(c) ? "a" : "b")}{n.Number} {(RecoveryPilot.GuidedNow.Contains(c) ? "on its way to the arms" : c.pilots[0].currentState?.GetType().Name)} {c.speed:0} m/s, {c.radarAlt:0} m, gives way {n.Clear.Now:0}" : "?";
                // (who else is near, and where, seen from it: what it does may be for those)
                string Beside(Aircraft c, Aircraft but)
                {
                    var l = mine.Concat(its).Concat(new[] { a, b }).Where(o => o != c && o != but && o != null && !o.disabled && !Deck.Gone.Contains(o) && Vector3.Distance(o.transform.position, c.transform.position) < 110f).Select(o => $"{(o == a ? "A" : o == b ? "B" : (mine.Contains(o) ? "a" : "b") + (Flight.Find(o, out _, out var n) ? n.Number : 0))} at {o.transform.position - c.transform.position:0}").ToList();
                    return l.Count > 0 ? $" [beside it {string.Join(", ", l)}]" : "";
                }
                IEnumerator Watch(int phase, float most)
                {
                    var least = new Dictionary<(Aircraft, Aircraft), float>(); var tapes = new Dictionary<(Aircraft, Aircraft), (float at, string what)>();
                    var mothers = new Dictionary<Aircraft, float>(); var by = new Dictionary<Aircraft, string>(); float t0 = Time.time;
                    for (float end = Time.time + most; Time.time < end && a != null && b != null;)
                    {
                        var all = mine.Concat(its).ToList();
                        for (int i = 0; i < all.Count; i++)
                        {
                            var x = all[i];
                            if (!Counts(x)) continue;
                            var other = i < mine.Count ? b : a;
                            float m = Vector3.Distance(x.transform.position, other.transform.position);
                            if (!mothers.TryGetValue(x, out float p) || m < p)
                            {
                                mothers[x] = m;
                                if (m < 60f) by[x] = $"{Time.time - t0:0.0} s: {One(x)}; {m:0} m from the other's Mercator ({Vector3.Distance(x.transform.position, (i < mine.Count ? a : b).transform.position):0} from its own), closing {(x.rb.linearVelocity - other.rb.linearVelocity).magnitude:0}; the two Mercators {Vector3.Distance(a.transform.position, b.transform.position):0} m apart";
                            }
                            for (int j = i + 1; j < all.Count; j++)
                            {
                                var y = all[j];
                                if (!Counts(y) || (RecoveryPilot.GuidedNow.Contains(x) && RecoveryPilot.GuidedNow.Contains(y))) continue;
                                float d = Vector3.Distance(x.transform.position, y.transform.position);
                                if (!least.TryGetValue((x, y), out float l) || d < l) least[(x, y)] = d;
                                if (d < 45f && mine.Contains(x) != mine.Contains(y) && (!tapes.TryGetValue((x, y), out var tape) || Time.time - tape.at > 0.5f))
                                    tapes[(x, y)] = (Time.time, (tapes.TryGetValue((x, y), out var b4) ? b4.what + " | " : "") + $"{Time.time - t0:0.0} s {d:0} m, the first seen from the second {x.transform.position - y.transform.position:0}, moving {x.rb.linearVelocity - y.rb.linearVelocity:0}: {One(x)} flies {x.rb.linearVelocity:0}{Beside(x, y)}; {One(y)}{Beside(y, x)}");
                            }
                        }
                        yield return new WaitForFixedUpdate();
                    }
                    var between = least.Where(k => mine.Contains(k.Key.Item1) != mine.Contains(k.Key.Item2)).OrderBy(k => k.Value).ToList(); var among = least.Where(k => mine.Contains(k.Key.Item1) == mine.Contains(k.Key.Item2)).Select(k => k.Value).ToList();
                    near[(with, phase)].AddRange(between.Select(k => k.Value)); own[(with, phase)].AddRange(among); past[(with, phase)].AddRange(mothers.Values);
                    foreach (var how in by.Values) Line($"    {phases[phase]}, close by at {how}");
                    foreach (var k in between.Where(k => k.Value < 20f)) Line($"    {phases[phase]}, {k.Value:0} m apart: {(tapes.TryGetValue(k.Key, out var how) ? how.what : "")}");
                    said.Add($"{phases[phase]} {string.Join(", ", between.Take(3).Select(k => $"{k.Value:0}"))} (the same one's {among.DefaultIfEmpty(9999f).Min():0}, the neighbour itself {mothers.Values.DefaultIfEmpty(9999f).Min():0})");
                }
                if (trucks.Count > 0)
                {
                    foreach (var (m, l) in new[] { (a, f), (b, g) })
                    {
                        m.weaponManager.ClearTargetList(); foreach (var x in trucks) if (x != null && !x.disabled) m.weaponManager.AddTargetList(x);
                        l.Give(Order.Attack);
                        m.weaponManager.ClearTargetList();
                    }
                    yield return Watch(0, 40f);
                }
                // (both on one circle, in the same places on it, as high as their carriers are: these are as high as each other)
                var spot = (a.transform.position + a.transform.forward * 9000f).ToGlobalPosition();
                f.Give(Order.Hold, there: spot); g.Give(Order.Hold, there: spot);
                yield return Watch(1, 70f);
                f.Give(Order.Home); g.Give(Order.Home);
                yield return Watch(2, 60f);
                int lost = mine.Concat(its).Count(x => x != null && x.disabled && !Deck.Gone.Contains(x));
                gone[with] += lost;
                Line($"  round {r + 1}, {(with ? "looking out for the neighbour's" : "each for its own only")}: {mine.Count} and {its.Count} drones; the nearest of different Motherships (m): {string.Join("; ", said)}; back aboard {mine.Concat(its).Count(x => x == null || Deck.Gone.Contains(x))}{(lost > 0 ? $"; {lost} LOST" : "")}");
                foreach (var x in trucks) if (x != null) Destroy(x.gameObject);
                Time.timeScale = 1f;
                Release();
            }
            Time.timeScale = 1f;
            Clearance.Others = true;
            foreach (bool with in new[] { false, true })
                for (int k = 0; k < 3; k++)
                {
                    var l = near[(with, k)];
                    Line($"{(with ? "WITH" : "WITHOUT")} {phases[k]}: {l.Count} pairs of different Motherships; nearer than 10 m {l.Count(d => d < 10f)}, than 20 m {l.Count(d => d < 20f)}, than 30 m {l.Count(d => d < 30f)}, than 45 m {l.Count(d => d < 45f)}; the nearest {l.DefaultIfEmpty(0f).Min():0} m; of the same {own[(with, k)].DefaultIfEmpty(0f).Min():0} m; past the neighbour itself at {past[(with, k)].DefaultIfEmpty(0f).Min():0} m; lost {gone[with]}");
                }
            if (Enumerable.Range(0, 3).Any(k => near[(true, k)].Any(d => d < 9f)) || gone[true] > 0) Fail("drones of two Motherships met");
        }

        /// <summary>
        /// "bankdrop": all six let go in a turn, one every two and a half seconds as the game does it, or as the Mercator does it by itself, every
        /// three. Those from the bays slide out to the outside of the turn, under the pod there: does the next one fall onto one of them?
        /// </summary>
        private IEnumerator BankDrop(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            int all = 0, hurt = 0, before = FlightRecorder.Touched; float least = 999f;
            bool auto = Plugin.SelfTestParts.Value.Contains("auto"), fast = Plugin.SelfTestParts.Value.Contains("fast");
            if (Plugin.SelfTestParts.Value.Contains("flat")) Departure.Stairs = false;                 // (as it was, to compare)
            foreach (float bank in new[] { 18f, -18f, 27f, -27f, 10f, -10f, 18f, -18f })
            {
                Aircraft? a = null;
                Release();
                yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => a = x, new Vector3(0f, 2200f, 0f));
                if (a == null) { Fail("no Mercator"); yield break; }
                Hold(a);
                TestPilot.Take(a).Speed = fast ? 150f : 170f;
                yield return Level(3f);
                TestPilot.Take(a).Bank = fast && Mathf.Abs(bank) < 12f ? 0f : bank;
                yield return new WaitForSeconds(7f);
                if (fast) TestPilot.Take(a).Speed = 230f;                       // full throttle, as they are let go
                var had = new HashSet<Aircraft>(UnitRegistry.allAircraft); var near = new Dictionary<(Aircraft, Aircraft), float>(); bool done = false; float t0 = Time.time;
                IEnumerator Near()
                {
                    while (!done)
                    {
                        var o = UnitRegistry.allAircraft.Where(x => x != null && !had.Contains(x) && x.definition.jsonKey == Plugin.DroneKey && !x.disabled).ToList();
                        for (int i = 0; i < o.Count; i++) for (int j = i + 1; j < o.Count; j++) { float d = Vector3.Distance(o[i].transform.position, o[j].transform.position); if (!near.TryGetValue((o[i], o[j]), out float l) || d < l) near[(o[i], o[j])] = d; }
                        yield return new WaitForFixedUpdate();
                    }
                }
                StartCoroutine(Near());
                if (auto)
                {
                    var deck = a.GetComponent<Deck>();
                    foreach (var b in deck.Bays) b.Duty = new Deck.Duty { Standing = Order.Hunt };
                    for (float t = Time.time; Time.time - t < 90f && deck.Bays.Any(b => b.Usable && b.Duty != null && b.Loaded);) yield return new WaitForSeconds(0.2f);
                }
                else yield return LaunchAll(a);
                float took = Time.time - t0;
                yield return new WaitForSeconds(9f);
                done = true;
                var mine = UnitRegistry.allAircraft.Where(x => x != null && !had.Contains(x) && x.definition.jsonKey == Plugin.DroneKey).ToList();
                int bad = mine.Count(x => x.disabled || x.partLookup.Any(p => p == null || p.IsDetached() || p.hitPoints < 95f));
                all += mine.Count; hurt += bad; least = Mathf.Min(least, near.Values.DefaultIfEmpty(999f).Min());
                Line($"  bank {bank:0}: {mine.Count} let go in {took:0} s, {bad} damaged; the nearest two were {string.Join(", ", near.Values.OrderBy(v => v).Take(3).Select(v => $"{v:0.0} m"))} apart; the Mercator {(a.partLookup.Any(p => p == null || p.IsDetached() || p.hitPoints < 95f) ? "DAMAGED" : "whole")}");
                Release();
            }
            Departure.Stairs = true;
            Line($"Let go in a turn{(auto ? " by itself" : "")}{(fast ? " gathering speed" : "")}: {hurt} of {all} damaged, {FlightRecorder.Touched - before} times two touched, the nearest {least:0.0} m");
            if (hurt > 0 || FlightRecorder.Touched > before) Fail("one fell onto another");
        }

        /// <summary>A pilot that keeps turning after something beside it, now left, now right, as in a fight low over the ground.</summary>
        private sealed class TurnPilot : PilotBaseState
        {
            internal float Since, Side = 1f;
            public override void EnterState(Pilot pilot) { this.pilot = pilot; Initialize(pilot); stateDisplayName = "Turning"; aircraft.SetFlightAssist(enabled: true); Since = Time.time; }
            public override void LeaveState() { }
            public override void UpdateState(Pilot pilot) { }
            public override void FixedUpdateState(Pilot pilot)
            {
                if (Time.time - Since > 14f) { Since = Time.time; Side = -Side; }
                var ahead = Vector3.ProjectOnPlane(aircraft.rb.linearVelocity, Vector3.up).normalized;
                var at = aircraft.transform.position + Vector3.Cross(Vector3.up, ahead) * (Side * 1500f) - ahead * 300f + Vector3.up * 40f;
                controlInputs.throttle = 1f;
                controlInputs.customAxis1 = 1f;
                aircraft.autopilot.AutoAim(at.ToGlobalPosition(), aimVelocity: false, ignoreCollisions: false, runwayAlign: false, 1f, 180f, followTerrain: false, 100f, Vector3.zero);
            }
        }

        /// <summary>"slowlow": six drones at 135 m/s and 250 m over the ground that turn as hard as they may: three as the game lets them, three eased (Catch.Ease).</summary>
        private IEnumerator SlowLowTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var bad = new int[2]; var all = new int[2]; var round = new int[2];
            for (int go = 0; go < 3; go++)
            {
                Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
                yield return Airborne(def, hq, home, Loadout(sets, full: true), 900f, (x, y, z) => (a, f, drones) = (x, y, z));
                if (f == null) yield break;
                if (UnitRegistry.allUnits.Where(u => u is GroundVehicle && !u.disabled).OrderByDescending(u => Vector3.Distance(u.transform.position, a.transform.position)).FirstOrDefault() is Unit far) SceneSingleton<CameraStateManager>.i.SetFollowingUnit(far);
                yield return new WaitForSeconds(9f);
                f.Out.Clear();                                                  // nobody gives them another pilot meanwhile
                Catch.Steep.Clear();
                for (int i = 0; i < drones.Count; i++)
                {
                    var d = drones[i];
                    if (i == 0 && go == 0) Line("  its fly-by-wire: " + string.Join(" ", System.Array.ConvertAll(d.GetControlsFilter().GetFlyByWireParameters().Item2, x => x.ToString("0.###"))));
                    if ((i + go) % 2 == 0) Catch.Steep.Add(d);
                    d.SetSimplePhysics();
                    var way = Quaternion.Euler(0f, 60f * i, 0f) * Vector3.forward;
                    var at = a.transform.position + way * 2500f;
                    float ground = -9999f;                                      // (over the highest of the first two kilometres: not right in front of a hill)
                    for (int k = 0; k <= 10; k++) if (Physics.Raycast(at + way * (200f * k) + Vector3.up * 6000f, Vector3.down, out var hit, 15000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask)) ground = Mathf.Max(ground, hit.point.y);
                    if (ground > -9000f) at.y = ground + 250f;
                    d.rb.position = d.transform.position = at; d.rb.rotation = d.transform.rotation = Quaternion.LookRotation(way);
                    d.rb.linearVelocity = way * 135f; d.rb.angularVelocity = Vector3.zero;
                    d.velocityPrev = d.pilots[0].velocityPrev = Vector3.zero;       // (or the game takes the jump for a jolt of hundreds of g)
                    d.pilots[0].SwitchState(new TurnPilot { Side = i % 2 == 0 ? 1f : -1f });
                }
                var least = drones.ToDictionary(d => d, _ => 9999f); var slow = drones.ToDictionary(d => d, _ => 999f); var off = drones.ToDictionary(d => d, _ => 0f); var end = new Dictionary<Aircraft, float>(); var say = drones.ToDictionary(d => d, _ => 0f); var how = drones.ToDictionary(d => d, _ => "");
                yield return new WaitForSeconds(0.5f);
                if (drones.Any(d => d == null || d.disabled)) { Fail("a drone didn't survive being put there: this proves nothing"); Release(); yield break; }
                Time.timeScale = 2f;
                for (float t0 = Time.time; Time.time - t0 < 90f;)
                {
                    foreach (var d in drones)
                    {
                        if (end.ContainsKey(d)) continue;
                        if (d == null || d.disabled) { end[d!] = Time.time - t0; continue; }
                        least[d] = Mathf.Min(least[d], d.radarAlt); if (d.radarAlt < 400f) slow[d] = Mathf.Min(slow[d], d.speed);
                        if (d.radarAlt < 400f) off[d] = Mathf.Max(off[d], Vector3.Angle(d.transform.forward, d.rb.linearVelocity));
                        if (Time.time > say[d]) { say[d] = Time.time + 2f; how[d] += $"{Time.time - t0:0}s {d.speed:0}m/s {d.radarAlt:0}m v{d.rb.linearVelocity.y:0} off{Vector3.Angle(d.transform.forward, d.rb.linearVelocity):0} b{Mathf.DeltaAngle(0f, d.transform.eulerAngles.z):0}{(GroundGuard.Busy(d) ? " GUARD" : "")} | "; }
                    }
                    yield return new WaitForFixedUpdate();
                }
                Time.timeScale = 1f;
                foreach (var d in drones)
                {
                    int k = Catch.Steep.Contains(d) ? 0 : 1; all[k]++;
                    if (end.ContainsKey(d)) bad[k]++;
                    if (off[d] > 50f) round[k]++;
                    Line($"  {(k == 0 ? "as the game" : "eased")}: {(end.TryGetValue(d, out float t) ? $"LOST after {t:0} s" : "flying")}, {least[d]:0} m at the lowest, {slow[d]:0} m/s at the slowest below 400 m, nose there at most {off[d]:0} deg out of the wind");
                    Line("    " + how[d]);
                }
                Catch.Steep.Clear();
                Release();
            }
            Line($"Slow and low: {bad[0]} of {all[0]} lost and {round[0]} out of control as the game lets them turn; eased {bad[1]} of {all[1]} lost and {round[1]} out of control");
            if (bad[1] > 0) Fail($"{bad[1]} drones lost turning slow and low");
        }

        /// <summary>
        /// "tumble": all of them on their way to a target, and thrown round in the air until they fly backwards. The game's pilots leave an aircraft
        /// then; ours come round again (Catch.cs). With that and without it.
        /// </summary>
        private IEnumerator TumbleTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var lost = new Dictionary<bool, int>(); var thrown = new Dictionary<bool, int>();
            foreach (bool with in new[] { true, false, true })
            {
                Catch.On = with;
                Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
                yield return Airborne(def, hq, home, Loadout(sets, full: true), 2200f, (x, y, z) => (a, f, drones) = (x, y, z));
                if (f == null) { Catch.On = true; yield break; }
                // (in the simple physics, as they are far from the camera: one body, that can be turned round)
                if (UnitRegistry.allUnits.Where(u => u is GroundVehicle && !u.disabled).OrderByDescending(u => Vector3.Distance(u.transform.position, a.transform.position)).FirstOrDefault() is Unit far) SceneSingleton<CameraStateManager>.i.SetFollowingUnit(far);
                yield return new WaitForSeconds(7f);
                var truck = new[] { 0f, 45f, -45f, 90f, -90f }.Select(b => Trucks(a, foe, 1, out _, b).FirstOrDefault()).FirstOrDefault(x => x != null);
                if (truck == null) { Fail("no truck to send them at"); break; }
                IEnumerator Seeing() { while (truck != null && !truck.disabled && a != null) { hq.RpcUpdateTrackingInfo(truck.persistentID); yield return new WaitForSeconds(1.5f); } }
                StartCoroutine(Seeing());
                yield return new WaitForSeconds(0.5f);
                foreach (var d in f.Out.ToList()) f.Do(d, Order.Attack, new List<Unit> { truck }, a.GlobalPosition());
                yield return new WaitForSeconds(4f);
                var all = f.Out.Where(d => d.Craft != null).ToList(); var back = new Dictionary<Drone, float>(); var from = all.ToDictionary(d => d, d => d.Craft.transform.position.y); var least = all.ToDictionary(d => d, d => d.Craft.transform.position.y);
                int k = 0;
                foreach (var d in all)
                {
                    d.Craft.SetSimplePhysics();
                    var turn = Quaternion.AngleAxis(new[] { 170f, 140f, 110f, 175f, 150f, 120f }[k % 6], d.Craft.transform.rotation * new Vector3(1f, k % 2 == 0 ? 0f : 0.6f, 0f).normalized);
                    d.Craft.rb.rotation = turn * d.Craft.rb.rotation; d.Craft.transform.rotation = d.Craft.rb.rotation;
                    d.Craft.rb.angularVelocity = d.Craft.transform.right * (k % 2 == 0 ? -1.5f : 1.2f);
                    k++;
                }
                float t0 = Time.time, write = 0f; var how = all.ToDictionary(d => d, d => "");
                while (Time.time - t0 < 35f)
                {
                    bool now = Time.time > write; if (now) write = Time.time + 0.5f;
                    foreach (var d in all)
                    {
                        if (d.Craft == null || d.Craft.disabled) continue;
                        if (now && !back.ContainsKey(d)) { var i = d.Craft.GetInputs(); var w = Quaternion.Inverse(d.Craft.rb.rotation) * d.Craft.rb.angularVelocity; how[d] += $"{Vector3.Angle(d.Craft.transform.forward, d.Craft.rb.linearVelocity):0} deg {d.Craft.speed:0} m/s turning {w.x:0.0},{w.y:0.0},{w.z:0.0} stick {i.pitch:0.0},{i.yaw:0.0},{i.roll:0.0}{(d.Tumbles ? "" : " (free)")}{(d.Craft.simplePhysics ? "" : " full")} | "; }
                        least[d] = Mathf.Min(least[d], d.Craft.transform.position.y);
                        if (Time.time - t0 > 0.5f && !back.ContainsKey(d) && Vector3.Angle(d.Craft.transform.forward, d.Craft.rb.linearVelocity) < 15f) back[d] = Time.time - t0;
                    }
                    yield return new WaitForFixedUpdate();
                }
                int gone = all.Count(d => d.Craft == null || d.Craft.disabled || (bool)AccessTools.Field(typeof(Aircraft), "ejected").GetValue(d.Craft));
                lost[with] = (lost.TryGetValue(with, out int l) ? l : 0) + gone; thrown[with] = (thrown.TryGetValue(with, out int t) ? t : 0) + all.Count;
                Line($"  thrown round, {(with ? "catching themselves" : "as before")}: {gone} of {all.Count} given up; back in the wind after {string.Join(", ", all.Select(d => $"{d.Name} {(back.TryGetValue(d, out float s) ? $"{s:0.0} s" : "never")}, {from[d] - least[d]:0} m lower"))}");
                foreach (var d in all.Where(d => !back.TryGetValue(d, out float s) || s > 5f)) Line($"    {d.Number} {d.Name}: {how[d]}");
                if (truck != null) Destroy(truck.gameObject);
                Release();
            }
            Catch.On = true;
            Line($"Thrown round in the air: {lost[true]} of {thrown[true]} lost when they catch themselves, {(lost.TryGetValue(false, out int b4) ? b4 : 0)} of {(thrown.TryGetValue(false, out int of) ? of : 0)} as before");
            if (lost[true] > 0) Fail("a drone thrown out of the wind doesn't come round");
        }
    }
}
