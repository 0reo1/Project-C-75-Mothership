// The self-test for the carrier that keeps its drones flying by itself.
//   * again: orders for good: they come home when they are out of weapons, and go out again for the same; "come home" ends it;
//   * mapping: the drones on the open map, two of them clicked, told to hold there; then hunt there: what is near that place, and nothing else;
//   * carrier: a Mercator of the computer's: it goes to its place, sends its drones out, takes them back, sends them again, and lands;
//   * alarm: Guardians aboard, and a missile on its way: they go by themselves, two of them, and shoot it down or the next one.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private static void Spend(Drone d) { foreach (var s in d.Craft.weaponStations) { foreach (var w in s.Weapons) if (w is MountedMissile) w.ForceRemoval(); else w.SetAmmoLevel(0f); s.AccountAmmo(); } }

        /// <summary>
        /// Six drones that come home, are rearmed and go out again, over and over, for minutes. Where each of the numbers is must be known all the
        /// time: out there, in a bay, in the hold, or just on its way out. (One was gone after it had been rearmed, once in some fifty runs.)
        /// </summary>
        private IEnumerator ChurnTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            var deck = a.GetComponent<Deck>();
            BayDiary.Start();
            Deck.TestReload = 5f;
            f.Pick = 0;
            Line("  " + f.Give(Order.Escort, again: true));
            var numbers = f.Out.Select(d => d.Number).OrderBy(n => n).ToList();
            var last = f.Out.ToDictionary(d => d.Number, d => d.Craft);
            var seen = numbers.ToDictionary(n => n, n => Time.time); var lost = new List<int>(); int trips = 0;
            var spentAt = new Dictionary<Aircraft, float>();
            for (float t0 = Time.time, next = 0f; Time.time - t0 < 420f && a != null && !a.disabled;)
            {
                foreach (var b in deck.Bays) b.Supplies = b.Full;
                foreach (var d in f.Out.ToList())
                {
                    if (d.Craft == null) continue;
                    if (last.TryGetValue(d.Number, out var was) && !ReferenceEquals(was, d.Craft)) { trips++; last[d.Number] = d.Craft; }
                    seen[d.Number] = Time.time;
                    // (some at once, some much later: every order of coming and going)
                    if (!spentAt.TryGetValue(d.Craft, out float at)) spentAt[d.Craft] = at = Time.time + UnityEngine.Random.Range(8f, 30f);
                    if (at > 0f && Time.time > at) { spentAt[d.Craft] = -1f; Spend(d); }
                }
                foreach (var b in deck.Bays) if (b.Number > 0 && (b.Loading || b.Loaded || b.Unit.gameObject.activeSelf)) seen[b.Number] = Time.time;
                foreach (var h in deck.Hold) if (h.Number > 0) seen[h.Number] = Time.time;
                foreach (int n in numbers)
                    if (!lost.Contains(n) && Time.time - seen[n] > 2.5f)
                    {
                        lost.Add(n);
                        var its = last[n]; var id = ReferenceEquals(its, null) ? "?" : its == null ? "taken out of the game" : $"#{its.persistentID}{(its.disabled ? ", disabled" : "")}, {TestPilot.Hurt(its)}";
                        Line($"  {Time.time - t0:0} s: {n} IS GONE, last known craft {id}; before: {(ReferenceEquals(its, null) ? "" : FlightRecorder.Read(its))}");
                        Line("    lately touched: " + string.Join("; ", TestPilot.Contacts.Where(c => c.Value.first > Time.time - 8f).Select(c => $"{c.Key} at {c.Value.speed:0} m/s, {Time.time - c.Value.first:0.0} s ago").Take(12)));
                        Line("    Hammerheads about: " + string.Join("; ", UnitRegistry.allAircraft.Where(x => x != null && x.definition != null && x.definition.jsonKey == "UCAV1").Select(x => $"#{x.persistentID}{(x.disabled ? " disabled" : "")} {Vector3.Distance(x.transform.position, a.transform.position):0} m, {(Flight.Find(x, out _, out var i) ? "no. " + i.Number : "NOBODY'S")}")));
                        Line("    " + List(f));
                    }
                if (Time.time - t0 > next) { next += 60f; Line($"    {Time.time - t0:0} s, {trips} trips: {string.Join(", ", f.Out.Select(d => d.Number + " " + d.Now))} | being rearmed: {string.Join(", ", f.InWork.Select(w => $"{w.number} {w.left:0} s"))} | hold {deck.Hold.Count}"); }
                yield return new WaitForSeconds(0.1f);
            }
            Line($"Over and over: {trips} times out again, {lost.Count} of 6 gone{(lost.Count > 0 ? ": " + string.Join(", ", lost) : "")}");
            if (lost.Count > 0) Fail($"{lost.Count} gone for good: {string.Join(", ", lost)}");
            if (trips < 12) Fail($"only {trips} went out again");
            Deck.TestReload = 0f;
            Release();
        }

        /// <summary>
        /// The world is moved in every single frame here, and the drones are taken apart into jointed bodies over and over: what is one
        /// launch in hundreds otherwise is every one. With the mod's wait (StillWorldPatch) all stay whole; without it they break up.
        /// </summary>
        private IEnumerator OriginTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            Line("  " + f.Give(Order.Escort));
            var world = FloatingOrigin.Instance;
            var far = HarmonyLib.AccessTools.FieldRefAccess<FloatingOrigin, float>("threshold"); var step = HarmonyLib.AccessTools.FieldRefAccess<FloatingOrigin, float>("originShiftStep");
            var (far0, step0) = (far(world), step(world));
            bool Whole(Aircraft? d) => d != null && !d.disabled && d.partLookup.All(p => p != null && !p.IsDetached() && p.hitPoints > 99f);
            foreach (bool on in new[] { true, false })
            {
                var up = drones.Where(Whole).ToList(); int from = up.Count, switched = StillWorldPatch.Switched, waited = StillWorldPatch.Waited; var moved = Datum.originPosition; int moves = 0;
                if (from < 4) { Fail($"only {from} drones whole before the round {(on ? "with" : "without")} the wait"); break; }
                (far(world), step(world)) = (1f, 1f);
                StillWorldPatch.Enabled = on;
                for (int round = 0; round < (on ? 20 : 4); round++)
                {
                    foreach (var d in up) if (Whole(d) && !d.simplePhysics) d.SetSimplePhysics();
                    yield return new WaitForSeconds(0.5f);
                    foreach (var d in up) if (Whole(d) && d.simplePhysics) Cysharp.Threading.Tasks.UniTaskExtensions.Forget(d.SetPhysicsMode(false));   // (mostly the game has done it itself by now)
                    for (float t0 = Time.time; Time.time - t0 < 1f;) { if (Datum.originPosition != moved) { moved = Datum.originPosition; moves++; } yield return null; }
                }
                StillWorldPatch.Enabled = true;
                (far(world), step(world)) = (far0, step0);
                int whole = up.Count(Whole);
                Line($"World moved {(on ? "with" : "WITHOUT")} the wait: {StillWorldPatch.Switched - switched} switches, world moved {moves} times, held back {StillWorldPatch.Waited - waited} times: {whole} of {from} drones whole{(whole < from ? "; " + string.Join("; ", up.Where(d => !Whole(d)).Select(d => d == null ? "gone" : TestPilot.Hurt(d))) : "")}");
                if (on && whole < from) Fail($"{from - whole} of {from} drones broke up while the world was moved");
                if (on && StillWorldPatch.Switched - switched < 60) Fail($"only {StillWorldPatch.Switched - switched} switches: this proves nothing");
                if (moves < 20) Fail($"the world moved only {moves} times: this proves nothing");
                if (!on && whole == from) Line("  (they held without it, too: then this was not the cause)");
            }
            Release();
        }

        private IEnumerator AgainTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a);
            cams.SwitchState(cams.cockpitState);
            var deck = a.GetComponent<Deck>();
            BayDiary.Start();
            Deck.TestReload = 12f;
            // through the wheel: rest on "hunt freely" until it says so
            PickOne(f, 1);
            Wheel.TestHold = true;
            yield return new WaitForSecondsRealtime(0.3f);
            Wheel.TestPoint = new Vector2(Mathf.Sin(240f * Mathf.Deg2Rad), Mathf.Cos(240f * Mathf.Deg2Rad)) * 0.8f;
            yield return new WaitForSecondsRealtime(0.4f);
            string quick = Wheel.Text.Replace('\n', ' ');
            yield return new WaitForSecondsRealtime(1.5f);
            string rested = Wheel.Text.Replace('\n', ' ');
            yield return Screen("orders wheel non-stop");
            Wheel.TestHold = false;
            yield return new WaitForSecondsRealtime(0.3f);
            Wheel.TestPoint = null;
            Line($"  the wheel: \"{quick}\", after a moment \"{rested}\"; 1: {f.Out.First(d => d.Number == 1).Standing}, non-stop {f.Out.First(d => d.Number == 1).Again}; others non-stop: {f.Out.Count(d => d.Again) - 1}");
            if (!f.Out.First(d => d.Number == 1).Again || f.Out.Count(d => d.Again) != 1 || !rested.Contains("non-stop") || quick.Contains("size=60%>non-stop")) Fail("resting on an order doesn't make it non-stop");
            PickOne(f, 2); Line("  " + f.Give(Order.Hold, again: true));
            PickOne(f, 3); Line("  " + f.Give(Order.Escort, again: true));
            PickOne(f, 4); Line("  " + f.Give(Order.Escort));
            PickOne(f, 5); Line("  " + f.Give(Order.Hunt, again: true));
            PickOne(f, 6); Line("  " + f.Give(Order.Hold, again: true));
            var where = f.Out.First(d => d.Number == 2).Point;
            yield return new WaitForSeconds(6f);
            float late = Said("late3 ", 0f);                                    // (so that 3 is taken aboard after 2, and goes out right behind it)
            foreach (var d in f.Out) if (late <= 0f || d.Number != 3) Spend(d);
            Line("  all out of weapons: " + List(f));
            // 5 as something else, and it goes on; 6 told to come home: that is the end of it
            PickOne(f, 5); Line("  " + f.Give(Order.Home, Hammerheads.Hunter));
            PickOne(f, 6); Line("  " + f.Give(Order.Home));
            var back = new HashSet<int>(); var again = new Dictionary<int, string>(); bool shown = false;
            var first = f.Out.ToDictionary(d => d.Number, d => d.Craft);
            for (float t0 = Time.time, next = 0f; Time.time - t0 < 300f && !(again.Count >= 4 && deck.Bays.Any(b => b.Number == 6 && b.Loaded));)
            {
                if (late > 0f && Time.time - t0 > late) { late = 0f; foreach (var d in f.Out) if (d.Number == 3) Spend(d); }
                foreach (var w in f.InWork) back.Add(w.number);
                if (!shown && StatusPanel.Shown.Contains("REARMING") && StatusPanel.Shown.Contains("* NON-STOP")) { shown = true; Line("The list on the screen:\n" + StatusPanel.Shown); yield return Screen("non-stop list"); }
                foreach (var d in f.Out) if (d.Craft != null && first.TryGetValue(d.Number, out var was) && was != d.Craft && !again.ContainsKey(d.Number)) { again[d.Number] = $"{d.Name} {d.Standing}{(d.Told ? " told" : "")}{(d.Again ? " non-stop" : "")}"; Line($"  {Time.time - t0:0} s: {d.Number} is out again: {again[d.Number]}, {ArmsLeft(d.Craft)}"); if (d.Number == 2 && FastMath.Distance(d.Point, where) > 1f) Fail("it holds at another place than before"); }
                if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {List(f)} | being rearmed: {string.Join(", ", f.InWork.Select(w => $"{w.number}{(w.again ? "*" : "")} {w.left:0} s"))}"); }
                yield return new WaitForSeconds(0.25f);
            }
            yield return new WaitForSeconds(8f);
            Line($"  back aboard: {string.Join(", ", back.OrderBy(n => n))}; out again: {string.Join(", ", again.Keys.OrderBy(n => n))}; aboard {deck.Aboard}; {List(f)}");
            if (!again.TryGetValue(1, out string one) || !one.Contains("Hunt told non-stop")) Fail("1 didn't go out to hunt again");
            if (!again.TryGetValue(2, out string two) || !two.Contains("Hold told non-stop")) Fail("2 didn't go out to hold again");
            if (!again.TryGetValue(3, out string three) || !three.Contains("Escort told non-stop")) Fail("3 didn't go out to escort again");
            if (!again.TryGetValue(5, out string five) || !five.StartsWith("RADAR HUNTER Hunt told non-stop")) Fail("5 didn't go out again as a Radar Hunter");
            if (again.ContainsKey(6) || !deck.Bays.Any(b => b.Number == 6 && b.Loaded)) Fail("6 was told to come home and doesn't stay");
            if (again.ContainsKey(4)) Fail("4 went out again without being told");
            if (!shown) Fail("the list doesn't say who is non-stop");
            yield return Emptied(a, f, deck, hq);
            Deck.TestReload = 0f;
            Release();
        }

        /// <summary>
        /// Told something non-stop just when it has nothing left: it is rearmed first, and goes for it then. (It only said that it was out of
        /// weapons, and forgot about the order.) Without non-stop it says so and stays; and so it does when there is nothing to rearm it with.
        /// </summary>
        private IEnumerator Emptied(Aircraft a, Flight f, Deck deck, FactionHQ hq)
        {
            var foe = FactionRegistry.HQLookup.Values.FirstOrDefault(h => h != null && h != hq);
            Drone? One(int number) => f.Out.FirstOrDefault(d => d.Number == number && d.Craft != null);
            var truck = foe == null ? null : new[] { 0f, 45f, -45f, 90f, -90f, 135f, 180f }.Select(b => Trucks(a, foe, 1, out _, b).FirstOrDefault()).FirstOrDefault(t => t != null);
            if (One(4) == null || One(5) == null || truck == null) { Fail("nobody there to try it with"); yield break; }
            IEnumerator Seeing() { while (truck != null && !truck.disabled && a != null) { hq.RpcUpdateTrackingInfo(truck.persistentID); yield return new WaitForSeconds(1.5f); } }
            StartCoroutine(Seeing());
            PickOne(f, 5); f.Give(Order.Escort);
            foreach (int n in new[] { 4, 5 }) Spend(One(n)!);
            yield return new WaitForSeconds(2f);
            PickOne(f, 4); string plain = f.Give(Order.Hunt).Replace('\n', ';');
            bool stays = One(4)!.Standing == Order.Escort;
            var spot = new GlobalPosition(a.GlobalPosition().x + 9000f, 1500f, a.GlobalPosition().z);
            PickOne(f, 4); string hunt = f.Give(Order.Hunt, again: true, there: spot).Replace('\n', ';');
            a.weaponManager.ClearTargetList(); a.weaponManager.AddTargetList(truck);
            PickOne(f, 5); string attack = f.Give(Order.Attack, again: true).Replace('\n', ';');
            a.weaponManager.ClearTargetList();
            Line($"  nothing left, and told to hunt: \"{plain}\"; there, non-stop: \"{hunt}\"; to attack the {truck.definition.unitName}, non-stop: \"{attack}\"; {deck.Supplies} reloads left");
            if (!plain.Contains("out of weapons") || !stays) Fail("an order it can't follow isn't refused");
            if (!hunt.Contains("hunt there, non-stop") || !hunt.Contains("rearms first") || !attack.Contains("attack") || !attack.Contains("rearms first")) Fail("without weapons it doesn't take a non-stop order");
            var was = new Dictionary<int, Aircraft> { [4] = One(4)!.Craft, [5] = One(5)!.Craft }; var out_ = new Dictionary<int, string>(); bool after = false;
            for (float t0 = Time.time, next = 0f; Time.time - t0 < 240f && out_.Count < 2;)
            {
                foreach (int n in was.Keys)
                    if (!out_.ContainsKey(n) && One(n) is Drone d && d.Craft != was[n] && Time.timeSinceLevelLoad - d.LaunchedAt > 1f)
                    {
                        out_[n] = $"{d.Name} {d.Standing}{(d.Told ? " told" : "")}{(d.Again ? " non-stop" : "")}{(d.Area ? $" there ({Flight.Across(d.Point, spot):0} m off)" : "")}, {d.Targets.Count} targets, {d.Arms}";
                        if (n == 5) after = d.Targets.Contains(truck);
                        Line($"    {n} is out again after {Time.time - t0:0} s: {out_[n]}");
                    }
                if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {List(f)} | being rearmed: {string.Join(", ", f.InWork.Select(w => $"{w.number}{(w.again ? "*" : "")} {w.left:0} s"))}"); }
                yield return new WaitForSeconds(0.25f);
            }
            if (!out_.TryGetValue(4, out string four) || !four.Contains("Hunt told non-stop there (0 m off)")) Fail("4, told without weapons, didn't go out to hunt there");
            if (!out_.TryGetValue(5, out string five) || !five.Contains("non-stop") || !after) Fail("5, told without weapons, didn't go out for its target");
            // and when there is nothing aboard to rearm it with, it can only say so
            foreach (var b in deck.Bays) b.Supplies = 0;
            if (One(4) is Drone last) { Spend(last); yield return new WaitForSeconds(1f); PickOne(f, 4); string none = f.Give(Order.Hunt, again: true).Replace('\n', ';'); Line($"  and without a reload aboard: \"{none}\""); if (!none.Contains("out of weapons")) Fail("it takes a non-stop order that nobody can rearm it for"); }
        }

        private IEnumerator MapTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Pods(sets, Hammerheads.A2G, Hammerheads.Strike, Hammerheads.A2G, Hammerheads.Scout), Height(1200f), (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a);
            cams.SwitchState(cams.cockpitState);
            foreach (var d in f.Out) f.Do(d, Order.Escort, new List<Unit>(), a.GlobalPosition());
            yield return new WaitForSecondsRealtime(0.5f);
            var map = SceneSingleton<DynamicMap>.i;
            map.Maximize();
            yield return new WaitForSecondsRealtime(1.5f);
            Line($"Map: {MapOrders.Shown}");
            if (f.Out.Any(d => !MapOrders.Shown.Contains($"{d.Number} {d.Name}"))) Fail("not all drones are on the map");
            void Click(int number) { if (map.TryGetIcon(f.Out.First(d => d.Number == number).Craft, out var icon)) icon.ClickIcon(MapIcon.ClickSource.Controller); else Fail($"{number} has no icon on the map"); }
            Click(1); Click(3); Click(4);
            yield return new WaitForSecondsRealtime(0.3f);
            Click(4); Click(4);                                                  // (one click that arrives twice)
            yield return new WaitForSecondsRealtime(0.4f);
            string picked = f.PickName;
            Line($"  clicked 1, 3, and 4 twice: \"{picked}\"; {MapOrders.Shown}; targets selected: {a.weaponManager.GetTargetList().Count}");
            if (picked != "2 DRONES" || f.Out.Count(f.Picked) != 2 || a.weaponManager.GetTargetList().Count > 0) Fail("clicking on the drones doesn't pick them");
            // a gamepad's way: its button, with one of them under the cursor; also when the player's filters leave out one's own side
            var selector = SceneSingleton<TargetListSelector>.i;
            foreach (var t in (IEnumerable)HarmonyLib.AccessTools.Field(typeof(TargetListSelector), "toggleFactionItems").GetValue(selector)) ((TargetListSelector_ToggleButton)t).Set(false);
            void Press(int number)
            {
                if (!map.TryGetIcon(f.Out.First(d => d.Number == number).Craft, out var icon)) { Fail($"{number} has no icon on the map"); return; }
                MapButtonPatch.TestCursor = icon.transform.position;
                HarmonyLib.AccessTools.Method(typeof(DynamicMap), "SelectFromMap").Invoke(map, null);
                MapButtonPatch.TestCursor = null;
            }
            Press(2); yield return new WaitForSecondsRealtime(0.3f);
            string three = f.PickName;
            Press(2); yield return new WaitForSecondsRealtime(0.3f);
            selector.ResetFilters();
            Line($"  the gamepad's button on 2, with one's own side filtered out: \"{three}\", once more: \"{f.PickName}\"");
            if (three != "3 DRONES" || f.PickName != "2 DRONES") Fail("the gamepad's button doesn't pick the drones");
            // there: 14 km to the front left; and two camps, one there, one to the right
            Vector3 fore = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            // (where there is land, two places far enough from each other)
            List<GroundVehicle> there = new List<GroundVehicle>(), other = new List<GroundVehicle>();
            for (float b = 0f; b < 360f && other.Count == 0; b += 20f)
            {
                if (there.Count == 0) { there = Trucks(a, enemy, 3, out _, b); if (there.Count < 3) { foreach (var u in there) Destroy(u.gameObject); there.Clear(); } continue; }
                other = Trucks(a, enemy, 3, out _, b);
                if (other.Count < 3 || Vector3.Distance(other[0].transform.position, there[0].transform.position) < 14500f) { foreach (var u in other) Destroy(u.gameObject); other.Clear(); }
            }
            if (there.Count == 0 || other.Count == 0) { Fail("no ground for the two camps"); yield break; }
            var spot = there[0].transform.GlobalPosition();
            float between = Vector3.Distance(there[0].transform.position, other[0].transform.position);
            IEnumerator Order_(float way, string name)
            {
                MapOrders.TestSpot = spot;
                Wheel.TestHold = true; yield return new WaitForSecondsRealtime(0.3f);
                Wheel.TestPoint = new Vector2(Mathf.Sin(way * Mathf.Deg2Rad), Mathf.Cos(way * Mathf.Deg2Rad)) * 0.8f; yield return new WaitForSecondsRealtime(0.5f);
                string says = Wheel.Text.Replace('\n', ' ');
                yield return Screen($"map {name}");
                Wheel.TestHold = false; yield return new WaitForSecondsRealtime(0.3f);
                (Wheel.TestPoint, MapOrders.TestSpot) = (null, null);
                Line($"  the wheel over the map says \"{says}\"; it told: {Wheel.Said.Replace('\n', ';')}");
                if (!says.StartsWith(name)) Fail($"over the map the wheel says \"{says}\"");
            }
            yield return Order_(120f, "Hold there");
            var held = f.Out.Where(d => d.Standing == Order.Hold).ToList();
            Line($"  holding: {string.Join(", ", held.Select(d => $"{d.Number} at {FastMath.Distance(new GlobalPosition(d.Point.x, 0f, d.Point.z), new GlobalPosition(spot.x, 0f, spot.z)):0} m from there, {d.Point.y:0} m up"))}; on the map: {MapOrders.Shown}");
            if (held.Count != 2 || held.Any(d => d.Number != 1 && d.Number != 3) || held.Any(d => Mathf.Abs(d.Point.x - spot.x) > 2f || Mathf.Abs(d.Point.z - spot.z) > 2f)) Fail("they don't hold where they were told on the map");
            // all: hunt there
            f.Pick = 0;
            foreach (var u in there.Concat(other)) hq.RpcUpdateTrackingInfo(u.persistentID);
            yield return Order_(240f, "Hunt there");
            if (f.Out.Any(d => d.Standing != Order.Hunt || !d.Area)) Fail("not all hunt there");
            map.Minimize();
            Time.timeScale = 2.5f;
            float t0 = Time.time, seen = 0f, next = 0f; int looks = 0;
            while (Time.time - t0 < 200f && there.Any(u => u != null && !u.disabled))
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var u in there.Concat(other)) if (u != null && !u.disabled) hq.RpcUpdateTrackingInfo(u.persistentID); }
                foreach (var d in f.Out) if (d.Craft != null && Flight.PreyOf(d.Craft) is GroundVehicle v && other.Contains(v)) looks++;
                if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {there.Count(u => u != null && !u.disabled)} left there, {other.Count(u => u != null && !u.disabled)} at the other place; {List(f)}"); }
                yield return new WaitForFixedUpdate();
            }
            yield return new WaitForSeconds(20f);
            Time.timeScale = 1f;
            Line($"  hunt there: {there.Count(u => u == null || u.disabled)} of {there.Count} there destroyed after {Time.time - t0:0} s, {other.Count(u => u == null || u.disabled)} of {other.Count} at the other place, {between / 1000f:0.0} km off; looks at those: {looks}; {string.Join("; ", f.Out.Where(d => d.Craft != null).Select(d => $"{d.Number} {FastMath.Distance(d.Craft.GlobalPosition(), d.Point) / 1000f:0.0} km from there"))}");
            if (there.Any(u => u != null && !u.disabled)) Fail("they didn't destroy what was there");
            if (other.Any(u => u == null || u.disabled) || looks > 0) Fail("they went for the other place");
            foreach (var u in there.Concat(other)) if (u != null) Destroy(u.gameObject);
            Release();
        }

        private IEnumerator CarrierTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Release();
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var ours = def.aircraftParameters.StandardLoadouts;
            Line($"The computer's loadouts for it: {string.Join("; ", ours.Select(l => $"{l.Name}: {string.Join("+", l.loadout.mounts.Where(m => m.WeaponMount != null).Select(m => m.WeaponMount.mountName))}"))}");
            // the player looks on from somewhere else; it is the enemy's (and our side's air defence is not what this is about)
            Peace(enemy);
            Aircraft? me = null;
            yield return Spawn(def, _player, hq, home, Pods(sets), x => me = x, new Vector3(-30000f, 1500f, 0f));
            if (me == null) { Fail("no Mercator to look on from"); yield break; }
            Hold(me);
            TestPilot.Take(me).Speed = 170f;
            TestPilot.Take(me).Bank = 15f;
            yield return Level(3f);
            Deck.TestReload = 15f;
            var forward = home != null ? Vector3.ProjectOnPlane(home.transform.forward, Vector3.up).normalized : Vector3.forward;
            var preset = ours.First(l => l.Name.Contains("ground attack"));
            var a = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, def.unitPrefab, preset.loadout, 0.6f, default, (me.transform.position + Quaternion.LookRotation(forward, Vector3.up) * new Vector3(30000f, 1200f, 0f)).ToGlobalPosition(), Quaternion.LookRotation(forward, Vector3.up), forward * 180f, null!, enemy, "Self-test mothership", 1f, 0.8f);
            yield return new WaitForSeconds(4f);
            // our own trucks, 32 km ahead of it, which it knows of
            Vector3 ahead = default, right = default; GlobalPosition middle = default;
            Vector3 Way(float bearing) => Quaternion.Euler(0f, bearing, 0f) * forward;
            var trucks = new List<GroundVehicle>();
            var kind = Encyclopedia.i.vehicles.Where(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<GroundVehicle>() != null && v.roleIdentity.antiAir < 0.1f).OrderBy(v => v.armorTier).First();
            for (int b = 0; b < 24 && trucks.Count < 8; b++)
            {
                foreach (var t in trucks) if (t != null) Destroy(t.gameObject);
                trucks.Clear();
                ahead = Way((b + 1) / 2 * (b % 2 == 0 ? 15f : -15f)); right = Vector3.Cross(Vector3.up, ahead);
                for (int ring = 0; ring < 60 && trucks.Count < 8; ring++)
                    if (Land(a.transform.position + ahead * (32000f + Mathf.Cos(ring * 2.4f) * 330f * Mathf.Sqrt(ring)) + right * (Mathf.Sin(ring * 2.4f) * 330f * Mathf.Sqrt(ring)), out var hit)
                        && NetworkSceneSingleton<Spawner>.i.SpawnVehicle(kind.unitPrefab, (hit.point + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(right, Vector3.up), Vector3.zero, hq, $"Self-test ours {b}-{ring}", 0.5f, true, null!) is GroundVehicle one && one != null) trucks.Add(one);
            }
            if (trucks.Count < 4) { Fail("no ground for the mothership's targets"); yield break; }
            middle = trucks[0].GlobalPosition();
            for (float t1 = Time.time; Time.time - t1 < 20f && !(a.pilots[0].currentState is CarrierPilot);) yield return new WaitForSeconds(0.5f);
            var f = Flight.Of(a); var deck = a.GetComponent<Deck>();
            Line($"A mothership of the computer's: {a.pilots[0].currentState?.GetType().Name}, {deck.Bays.Count(b => b.Loaded)} drones aboard ({deck.Groups}), {trucks.Count} trucks {Vector3.Distance(trucks[0].transform.position, a.transform.position) / 1000f:0} km ahead");
            if (!(a.pilots[0].currentState is CarrierPilot) || f == null) { Fail("the computer flies its Mercator as before"); yield break; }
            int most = 0, launched = 0; float t0 = Time.time, seen = 0f, next = 0f, nearest = 1e9f, still = 0f, there = 0f; var had = new HashSet<Aircraft>(); bool shown = false, landing = false; string last = "";
            Time.timeScale = 3f;
            while (Time.time - t0 < 900f && a != null && !a.disabled)
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var t in trucks) if (t != null && !t.disabled) enemy.RpcUpdateTrackingInfo(t.persistentID); }
                foreach (var d in f.Out) if (d.Craft != null && had.Add(d.Craft)) launched++;
                most = Mathf.Max(most, f.Out.Count);
                if (a.pilots[0].currentState is CarrierPilot { Doing: "on station" }) { there += Time.fixedDeltaTime; if (deck.Steady) still += Time.fixedDeltaTime; }
                if (trucks.Any(t => t != null && !t.disabled)) nearest = Mathf.Min(nearest, FastMath.Distance(a.GlobalPosition(), middle));     // (then it goes on to the next)
                var pilot = a.pilots[0].currentState as CarrierPilot;
                string now = pilot != null ? pilot.Doing : a.pilots[0].currentState?.GetType().Name ?? "";
                if (now != last) { last = now; Line($"  {Time.time - t0:0} s: {now}, {FastMath.Distance(a.GlobalPosition(), middle) / 1000f:0} km from the trucks, {a.radarAlt:0} m up at {a.speed:0} m/s"); }
                if (pilot == null && a.pilots[0].currentState is AIPilotLandingState) { landing = true; foreach (var b in TestPilot.Blasts.Take(12)) Line("    " + b); break; }
                if (!shown && f.Out.Count >= 4 && deck.Bays.Any(b => b.Arm.Now == RecoveryArm.Phase.Down)) { shown = true; yield return Still("carrier of the enemy", a.transform, new Vector3(55f, 8f, 45f), new Vector3(0f, 0f, -20f), 55f); Time.timeScale = 3f; }
                if (Time.time - t0 > next) { next += 60f; Line($"    {Time.time - t0:0} s: {trucks.Count(t => t != null && !t.disabled)} trucks left; launched {launched}, recovered {deck.Recovered}, reloads {deck.Supplies}; bank {Bank(a):0}, {(deck.Steady ? "steady" : "NOT steady: " + deck.Unsteady)}; {List(f)}"); }
                if (deck.Recovered >= 6 && launched >= 10 && f.Score >= 4 && Time.time - t0 > 240f) break;
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Line($"  after {Time.time - t0:0} s: launched {launched}, at most {most} out at a time, recovered {deck.Recovered}, reloads left {deck.Supplies}, {trucks.Count(t => t == null || t.disabled)} of {trucks.Count} trucks destroyed, {f.Score} destroyed in all; steady for {still:0} of {there:0} s on station; never nearer than {nearest / 1000f:0} km{(landing ? "; it goes to land" : "")}{(a == null || a.disabled ? "; it is LOST" : "")}");
            if (a == null || a.disabled) Fail("the computer's mothership was lost without an enemy");
            if (launched < 6 || deck.Recovered < 3 || launched <= 6) Fail("the computer's mothership doesn't send its drones, take them back and send them again");
            if (f.Score < 4) Fail("its drones destroyed too little");
            if (nearest < 14000f) Fail("it flew too near to the enemy");
            if (there > 60f && still < there * 0.85f) Fail("it doesn't fly steadily enough to take drones aboard");
            // it goes home to land: nobody is sent out on the way, not from the hold either; and when it breaks that off, it still knows how full it was
            if (a != null && !a.disabled && a.pilots[0].currentState is CarrierPilot)
            {
                var stored = new Deck.Stored { Kind = Hammerheads.Strike, Number = 60, ReadyAt = Time.timeSinceLevelLoad + 60f, Duty = new Deck.Duty() };
                deck.Hold.Add(stored);
                float full = deck.SetOutWith;
                a.pilots[0].SwitchState(new AIPilotLandingState());
                string lands = a.pilots[0].currentState?.GetType().Name ?? ""; bool none = stored.Duty == null && deck.Bays.All(b => b.Duty == null);
                a.pilots[0].SwitchState(new CarrierPilot());
                float knows = (float)HarmonyLib.AccessTools.Field(typeof(CarrierPilot), "_tanks").GetValue(a.pilots[0].currentState);
                Line($"  told to land ({lands}): {(none ? "nobody goes out any more" : "SOMEBODY STILL GOES OUT")}; on its way again it knows of tanks {knows * 100f:0} % full (set out with {full * 100f:0} %, now {a.GetFuelLevel() * 100f:0} %)");
                if (!none) Fail("on its way to land the mothership still sends drones out");
                if (full <= 0f || Mathf.Abs(knows - full) > 0.001f) Fail("after a landing it broke off the mothership forgets how full its tanks were");
                deck.Hold.Remove(stored);
            }
            foreach (var t in trucks) if (t != null) Destroy(t.gameObject);
            if (a != null) { foreach (var d in f.Out.ToList()) if (d.Craft != null) { foreach (var p in d.Craft.partLookup) if (p != null) Destroy(p.gameObject); Destroy(d.Craft.gameObject); } foreach (var p in a.partLookup) if (p != null) Destroy(p.gameObject); Destroy(a.gameObject); }
            Deck.TestReload = 0f;
            Release();
        }

        /// <summary>
        /// An aircraft comes for one of the computer's motherships: it turns away, and its fighters go out, and nobody else. And a Decoy of the
        /// other side is a C-75 on the player's screen, also without other players.
        /// </summary>
        private IEnumerator ChasedTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Release();
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Peace(enemy); Peace(hq);
            Aircraft? me = null;
            yield return Spawn(def, _player, hq, home, Pods(sets, Hammerheads.Decoy), x => me = x, new Vector3(-70000f, 1500f, 0f));
            if (me == null) { Fail("no Mercator to look on from"); yield break; }
            Hold(me);
            TestPilot.Take(me).Speed = 170f;
            TestPilot.Take(me).Bank = 15f;
            yield return Level(3f);
            var forward = home != null ? Vector3.ProjectOnPlane(home.transform.forward, Vector3.up).normalized : Vector3.forward;
            Aircraft Theirs(string loadout, Vector3 at) => NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, def.unitPrefab, def.aircraftParameters.StandardLoadouts.First(l => l.Name.Contains(loadout)).loadout, 0.6f, default, (me!.transform.position + Quaternion.LookRotation(forward, Vector3.up) * at).ToGlobalPosition(), Quaternion.LookRotation(forward, Vector3.up), forward * 180f, null!, enemy, "Self-test mothership", 1f, 0.8f);
            void Take(Aircraft? one) { if (one == null) return; if (Flight.Of(one) is Flight its) foreach (var d in its.Out.ToList()) if (d.Craft != null) { foreach (var p in d.Craft.partLookup) if (p != null) Destroy(p.gameObject); Destroy(d.Craft.gameObject); } foreach (var p in one.partLookup) if (p != null) Destroy(p.gameObject); Destroy(one.gameObject); }
            var a = Theirs("air superiority", new Vector3(70000f, 1500f, 0f));
            for (float t1 = Time.time; Time.time - t1 < 20f && !(a.pilots[0].currentState is CarrierPilot);) yield return new WaitForSeconds(0.5f);
            yield return new WaitForSeconds(4f);
            var f = Flight.Of(a); var deck = a.GetComponent<Deck>();
            Line($"A mothership of the computer's with {deck.Groups}: {(a.pilots[0].currentState as CarrierPilot)?.Doing}, {f?.Out.Count} drones out");
            if (f == null || !(a.pilots[0].currentState is CarrierPilot)) { Fail("the computer flies its Mercator as before"); yield break; }
            int before = f.Out.Count; var had = new HashSet<Aircraft>(f.Out.Select(d => d.Craft));
            Encyclopedia.Lookup.TryGetValue("trainer", out var kind);
            var foe = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, ((AircraftDefinition)kind).unitPrefab, new Loadout(), 0.6f, default, (a.transform.position + forward * 13000f + Vector3.up * 600f).ToGlobalPosition(), Quaternion.LookRotation(-forward, Vector3.up), -forward * 190f, null!, hq, "Self-test foe", 0.3f, 0.3f);
            float t0 = Time.time, seen = 0f, went = -1f, turned = -1f, gone = -1f, next = 0f; var kinds = new HashSet<string>();
            Time.timeScale = 2f;
            while (Time.time - t0 < 150f && a != null && !a.disabled && (gone < 0f || Time.time - t0 < 40f))
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; if (foe != null && !foe.disabled) enemy.RpcUpdateTrackingInfo(foe.persistentID); }
                foreach (var d in f.Out) if (had.Add(d.Craft)) { kinds.Add(d.Name); if (went < 0f) went = Time.time - t0; }
                if (turned < 0f && a.pilots[0].currentState is CarrierPilot { Doing: "turning away" }) turned = Time.time - t0;
                if (gone < 0f && (foe == null || foe.disabled)) gone = Time.time - t0;
                if (Time.time - t0 > next) { next += 20f; Line($"    {Time.time - t0:0} s: {(a.pilots[0].currentState as CarrierPilot)?.Doing}, the foe {(foe == null || foe.disabled ? "is down" : $"{Vector3.Distance(foe.transform.position, a.transform.position) / 1000f:0.0} km away")}; {List(f)}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Line($"  {before} out before; it turned away after {turned:0} s, the next drone went after {went:0} s; {string.Join(", ", kinds)} went; the foe {(gone >= 0f ? $"was shot down after {gone:0} s" : "got away")}");
            if (a == null || a.disabled) Fail("the computer's mothership was lost to a trainer");
            if (turned < 0f || turned > 10f) Fail("it doesn't turn away from an aircraft that comes near");
            if (went < 0f || went > 45f) Fail("its fighters stay aboard while an aircraft comes for it");
            if (kinds.Any(k => k != "A2A" && k != "INTERCEPTOR" && k != "GUNFIGHTER" && k != "GUARDIAN")) Fail("others than its fighters went against an aircraft");
            if (gone < 0f) Fail("its fighters didn't shoot the aircraft down");
            if (foe != null) { foreach (var p in foe.partLookup) if (p != null) Destroy(p.gameObject); Destroy(foe.gameObject); }
            Take(a);
            yield return new WaitForSeconds(2f);

            var b = Theirs("against air defences", new Vector3(45000f, 800f, 4000f));
            yield return new WaitForSeconds(3f);
            foreach (var one in new[] { b, me })
            {
                var decks = one.GetComponent<Deck>();
                var bay = decks.Bays.First(x => x.Loaded && x.Kind == Hammerheads.Decoy);
                one.weaponStations.First(s => s.Weapons.Contains(bay.Unit)).LaunchMount(one, null, one.GlobalPosition() + one.transform.forward * 50000f);
            }
            yield return new WaitForSeconds(9f);
            // just out they are Hammerheads: another C-75 on top of the first would be seen through at once, and looks wrong. On from 4 km, off within 2.5
            Flight fb = Flight.Of(b)!, fm = Flight.Of(me)!;
            Drone theirs = fb.Out.First(d => d.Kind == Hammerheads.Decoy), mine = fm.Out.First(d => d.Kind == Hammerheads.Decoy);
            Aircraft hers = theirs.Craft, own = mine.Craft; float plain = hers.RCS, clean = own.RCS;
            bool Named(Aircraft d) => d.definition.unitName == def.unitName || d.unitName == def.unitName;
            string Say(Aircraft d, Aircraft from) => d == null ? "GONE" : $"{d.unitName} / {d.definition.unitName} / {d.definition.code}, radar signature {d.RCS:0.####}, {Vector3.Distance(d.transform.position, from.transform.position) / 1000f:0.0} km from its Mercator";
            Line($"  just out, a Decoy of theirs on this screen: {Say(hers, b)}; one of ours: {Say(own, me)}");
            if (Named(hers) || hers.RCS > 1f || own.RCS > 1f) Fail("a Decoy is a second C-75 on top of the Mercator it comes from");
            Time.timeScale = 2.5f;
            float herOn = -1f, ownOn = -1f, near = float.MaxValue;
            // one of theirs that is close to its Mercator and has its name: never
            void Watch() { if (b == null || b.disabled) return; foreach (var d in fb.Out) if (d.Craft != null && d.Kind == Hammerheads.Decoy && Named(d.Craft)) near = Mathf.Min(near, Vector3.Distance(d.Craft.transform.position, b.transform.position)); }
            for (float t1 = Time.time; Time.time - t1 < 260f && (herOn < 0f || ownOn < 0f) && hers != null && own != null;)
            {
                Watch();
                if (herOn < 0f && Named(hers) && hers.RCS > 1f) herOn = Time.time - t1 + 9f;
                if (ownOn < 0f && own.RCS > 1f) ownOn = Time.time - t1 + 9f;
                yield return new WaitForFixedUpdate();
            }
            Line($"  after {herOn:0} s and {ownOn:0} s: theirs {Say(hers!, b)}; ours {Say(own!, me)}");
            if (hers == null || herOn < 0f || hers.unitName != def.unitName) Fail("a Decoy of the other side doesn't pass for a C-75 on the player's screen");
            if (own == null || ownOn < 0f) Fail("the player's own Decoy has no disguise for radars");
            else if (Named(own)) Fail("the player's own Decoy passes for a C-75 on their own screen");
            // and back to them
            bool herOff = false, ownOff = false; float next2 = 0f;
            for (float t1 = Time.time; Time.time - t1 < 260f && !(herOff && ownOff) && hers != null && own != null;)
            {
                Watch();
                if (Time.time > next2) { next2 = Time.time + 2f; fb.Do(theirs, Order.Escort, new List<Unit>(), default); fm.Do(mine, Order.Escort, new List<Unit>(), default); }
                herOff |= !Named(hers) && Mathf.Abs(hers.RCS - plain) < 0.01f && hers.definition.jsonKey == own.definition.jsonKey;
                ownOff |= Mathf.Abs(own.RCS - clean) < 0.01f;
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Line($"  back beside them: theirs {Say(hers!, b)}; ours {Say(own!, me)}; nearest to its Mercator with a C-75's name: {near / 1000f:0.0} km");
            if (!herOff || !ownOff) Fail("a Decoy that comes back keeps its disguise on beside its Mercator");
            if (near < 2350f) Fail($"a Decoy had a C-75's name {near:0} m from its Mercator");
            Take(b);
            Release();
        }

        /// <summary>How high to fly a test: as usual, or "up 7000".</summary>
        private static float Height(float usual)
        {
            string parts = Plugin.SelfTestParts.Value;
            return parts.Contains("up ") ? float.Parse(parts.Substring(parts.IndexOf("up ") + 3).Split(',')[0], System.Globalization.CultureInfo.InvariantCulture) : usual;
        }

        /// <summary>Drones far out on every side of a Mercator that flies a circle are called home: how long until they are aboard.</summary>
        private IEnumerator HomingTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            // ("up 7000": as high as that, where the air is thin)
            float up = Height(1500f);
            yield return Airborne(def, hq, home, Loadout(sets, full: true), up, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            Line($"  the Mercator is {a.transform.position.y - Datum.LocalSeaY:0} m up at {a.speed:0} m/s");
            var deck = a.GetComponent<Deck>(); var ahead = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
            foreach (var d in f.Out) f.Do(d, Order.Hold, new List<Unit>(), (a.transform.position + ahead * 12000f + Quaternion.Euler(0f, 60f * d.Number, 0f) * ahead * 16000f).ToGlobalPosition());
            TestPilot.Take(a).Bank = 12f;
            Time.timeScale = 3f;
            yield return new WaitForSeconds(110f);
            Line("  called home: " + List(f));
            float t0 = Time.time, next = 30f; var back = new Dictionary<int, float>();
            var far = f.Out.ToDictionary(d => d.Number, d => (Vector3.Distance(d.Craft.transform.position, a.transform.position) / 1000f, Vector3.SignedAngle(Vector3.ProjectOnPlane(a.rb.linearVelocity, Vector3.up), Vector3.ProjectOnPlane(d.Craft.transform.position - a.transform.position, Vector3.up), Vector3.up)));
            foreach (var d in f.Out) f.Do(d, Order.Home, new List<Unit>(), a.GlobalPosition());
            while (Time.time - t0 < 420f && f.Out.Count > 0)
            {
                if (up > 5000f && Time.time - t0 > next - 0.02f) Line($"    the Mercator: {a.transform.position.y - Datum.LocalSeaY:0} m up at {a.speed:0} m/s, {(deck.Steady ? "steady" : "NOT steady: " + deck.Unsteady)}");
                foreach (int n in far.Keys) if (!back.ContainsKey(n) && f.Out.All(d => d.Number != n)) back[n] = Time.time - t0;
                if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {List(f)}"); }
                yield return new WaitForFixedUpdate();
            }
            foreach (int n in far.Keys) if (!back.ContainsKey(n) && f.Out.All(d => d.Number != n)) back[n] = Time.time - t0;
            Time.timeScale = 1f;
            Line($"  home from: {string.Join(", ", far.Select(k => $"{k.Value.Item1:0} km at {k.Value.Item2:0} degrees {(back.TryGetValue(k.Key, out float s) ? $"in {s:0} s" : "NOT")}"))}; recovered {deck.Recovered}");
            if (deck.Recovered < InAll) Fail($"only {deck.Recovered} of {InAll} came home");
            else if (back.Values.Max() > 345f) Fail($"the last one took {back.Values.Max():0} s to come home");
            Release();
        }

        /// <summary>
        /// Drones down low, as after an attack, under a Mercator that flies high: half of them are called home, the others beside it. Then the
        /// escorts from far off: how long until they are in their places, and whether they shoot past.
        /// </summary>
        private IEnumerator BelowTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            string parts = Plugin.SelfTestParts.Value;
            if (parts.Contains("slowing ")) EscortPilot.Slowing = float.Parse(parts.Substring(parts.IndexOf("slowing ") + 8).Split(',')[0], System.Globalization.CultureInfo.InvariantCulture);
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1900f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            var deck = a.GetComponent<Deck>(); var ahead = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
            TestPilot.Take(a).Bank = 12f;
            foreach (var d in f.Out)
            {
                var spot = a.transform.position + Quaternion.Euler(0f, 60f * d.Number, 0f) * ahead * 8000f;
                float ground = Physics.Raycast(spot + Vector3.up * 5000f, Vector3.down, out var hit, 20000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) ? hit.point.y : Datum.LocalSeaY;
                f.Do(d, Order.Hold, new List<Unit>(), new Vector3(spot.x, ground + 220f, spot.z).ToGlobalPosition());
            }
            Time.timeScale = 3f;
            for (float t1 = Time.time; Time.time - t1 < 190f && f.Out.Any(d => d.Craft != null && d.Craft.radarAlt > 470f);) yield return new WaitForFixedUpdate();
            string Where() => string.Join("; ", f.Out.Where(d => d.Craft != null).Select(d => $"{d.Number} {(d.Homeward ? "home" : "escort")} {d.Craft.radarAlt:0} m up, {Vector3.Distance(d.Craft.transform.position, a.transform.position) / 1000f:0.0} km off"));
            float t0 = 0f, next = 0f; var done = new Dictionary<int, float>(); var past = new Dictionary<int, float>(); var near = new Dictionary<int, float>(); int asked = 0; List<int> numbers = null!;
            IEnumerator Until(float most)
            {
                (t0, next, asked, numbers) = (Time.time, 30f, f.Out.Count, f.Out.Select(d => d.Number).ToList());
                done.Clear(); past.Clear(); near.Clear();
                while (Time.time - t0 < most && done.Count < asked)
                {
                    foreach (int n in numbers.Where(n => !done.ContainsKey(n)))
                    {
                        var d = f.Out.FirstOrDefault(o => o.Number == n);
                        if (d == null || d.Craft == null || (d.Joined && !d.Homeward)) { done[n] = Time.time - t0; continue; }
                        // how far it goes away again after it was near
                        float far = Vector3.Distance(d.Craft.transform.position, a.transform.position);
                        near[n] = Mathf.Min(near.TryGetValue(n, out float was) ? was : 1e9f, far);
                        if (near[n] < 2500f) past[n] = Mathf.Max(past.TryGetValue(n, out float p) ? p : 0f, far - near[n]);
                    }
                    if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {Where()}"); }
                    yield return new WaitForFixedUpdate();
                }
            }
            string Told(string what) => $"  {what}: {string.Join(", ", numbers.Select(n => $"{n} {(done.TryGetValue(n, out float s) ? $"in {s:0} s" : "NOT")}{(past.TryGetValue(n, out float p) && p > 300f ? $", {p / 1000f:0.0} km past it" : "")}"))}";
            Line($"  the Mercator is {a.transform.position.y - Datum.LocalSeaY:0} m up, {a.radarAlt:0} over the ground; the drones: {Where()}");
            if (f.Out.Count(d => d.Craft != null && d.Craft.radarAlt < 480f) < 2) Fail("the drones weren't down low, nothing to be seen here");
            foreach (var d in f.Out) f.Do(d, d.Number % 2 == 0 ? Order.Home : Order.Escort, new List<Unit>(), a.GlobalPosition());
            yield return Until(330f);
            Line(Told("from below (the even ones aboard, the others beside it)"));
            if (done.Count < asked) Fail($"{asked - done.Count} of {asked} didn't get up to the Mercator");
            // and those beside it from 20 km off
            foreach (var d in f.Out) f.Do(d, Order.Hold, new List<Unit>(), (a.transform.position + Quaternion.Euler(0f, 120f * d.Number, 0f) * ahead * 20000f).ToGlobalPosition());
            yield return new WaitForSeconds(85f);
            Line($"  sent away: {Where()}");
            foreach (var d in f.Out) f.Do(d, Order.Escort, new List<Unit>(), a.GlobalPosition());
            yield return Until(260f);
            Line(Told("from afar, beside it"));
            if (done.Count < asked) Fail($"{asked - done.Count} of {asked} escorts didn't get to their places");
            else if (past.Count > 0 && past.Values.Max() > 1500f) Fail($"an escort shot {past.Values.Max():0} m past the Mercator");
            Time.timeScale = 1f;
            Release();
        }

        /// <summary>
        /// Drones with nothing but glide bombs, each told to attack a truck: straight below it, 3, 6 and 12 km ahead. How long until it is gone.
        /// "up 5000": from as high as that; "swarm": the Swarm's.
        /// </summary>
        private IEnumerator RunInTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            string kind = Plugin.SelfTestParts.Value.Contains("small") ? Hammerheads.Swarm : Hammerheads.Strike;
            yield return Airborne(def, hq, home, Pods(sets, kind, kind, kind, kind), Height(1500f), (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            foreach (var d in drones) foreach (var s in d.weaponStations.Where(s => s.WeaponInfo != null && !s.WeaponInfo.glideBomb)) { foreach (var w in s.Weapons) if (w is MountedMissile) w.ForceRemoval(); s.AccountAmmo(); }
            var bomb = drones[0].weaponStations.First(s => s.WeaponInfo != null && s.WeaponInfo.glideBomb).WeaponInfo; var need = bomb.targetRequirements;
            Line($"  {bomb.shortName}: let go from {need.minRange:0} to {need.maxRange:0} m away, not more than {need.minAlignment:0} degrees off the nose; {drones.Count} drones with {Arms(drones[0]).arms}");
            foreach (var d in f.Out) f.Do(d, Order.Escort, new List<Unit>(), a.GlobalPosition());
            Time.timeScale = 3f;
            for (float t1 = Time.time; Time.time - t1 < 120f && f.Out.Any(d => !d.Joined);) yield return new WaitForFixedUpdate();
            var ahead = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized; var right = Vector3.Cross(Vector3.up, ahead);
            var type = Encyclopedia.i.vehicles.Where(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<GroundVehicle>() != null && v.roleIdentity.antiAir < 0.1f).OrderBy(v => v.armorTier).First();
            var each = new Dictionary<int, (GroundVehicle truck, float away)>(); var gone = new Dictionary<int, float>(); var rounds = new Dictionary<int, int>();
            var list = f.Out.OrderBy(d => d.Number).ToList();
            for (int k = 0; k < list.Count; k++)
            {
                float away = new[] { 0f, 3000f, 6000f, 12000f }[k % 4];
                for (int ring = 0; ring < 200 && !each.ContainsKey(list[k].Number); ring++)
                    if (Land(list[k].Craft.transform.position + ahead * (away + Mathf.Cos(ring * 2.4f) * 200f * Mathf.Sqrt(ring)) + right * (Mathf.Sin(ring * 2.4f) * 200f * Mathf.Sqrt(ring) + k * 400f), out var hit)
                        && NetworkSceneSingleton<Spawner>.i.SpawnVehicle(type.unitPrefab, (hit.point + Vector3.up * type.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(right, Vector3.up), Vector3.zero, enemy, $"Self-test truck {k}-{ring}", 1f, true, null!) is GroundVehicle one && one != null) each[list[k].Number] = (one, away);
            }
            if (each.Count < list.Count) { Fail("no ground for the trucks"); yield break; }
            foreach (var t in each.Values) hq.RpcUpdateTrackingInfo(t.truck.persistentID);
            yield return new WaitForFixedUpdate();
            foreach (var d in list) { rounds[d.Number] = Arms(d.Craft).rounds; f.Do(d, Order.Attack, new List<Unit> { each[d.Number].truck }, a.GlobalPosition()); }
            float t0 = Time.time, seen = 0f, next = 0f; var flown = new Dictionary<int, int>(); var was = new Dictionary<int, bool>(); var first = new Dictionary<int, float>();
            string How_(Drone d)
            {
                var truck = each[d.Number].truck;
                if (d.Craft == null) return $"{d.Number} LOST";
                if (truck == null || truck.disabled) return $"{d.Number} done";
                var way = truck.transform.position - d.Craft.transform.position;
                return $"{d.Number} {new Vector2(way.x, way.z).magnitude / 1000f:0.0} km off and {-way.y:0} m above it, {Vector3.Angle(way, d.Craft.transform.forward):0} deg, {(d.Around != null ? "flies out" : d.Craft.pilots[0].currentState?.stateDisplayName)}, {Arms(d.Craft).rounds} left";
            }
            while (Time.time - t0 < 420f && gone.Count < list.Count)
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var t in each.Values) if (t.truck != null && !t.truck.disabled) hq.RpcUpdateTrackingInfo(t.truck.persistentID); }
                foreach (var d in list)
                {
                    if (d.Craft != null && !first.ContainsKey(d.Number) && Arms(d.Craft).rounds < rounds[d.Number]) first[d.Number] = Time.time - t0;
                    if (!gone.ContainsKey(d.Number) && (each[d.Number].truck == null || each[d.Number].truck.disabled)) gone[d.Number] = Time.time - t0;
                    bool out_ = d.Around != null;
                    if (out_ && !(was.TryGetValue(d.Number, out bool o) && o)) flown[d.Number] = (flown.TryGetValue(d.Number, out int n) ? n : 0) + 1;
                    was[d.Number] = out_;
                }
                if (Time.time - t0 > next) { next += 20f; Line($"    {Time.time - t0:0} s: {string.Join("; ", list.Select(How_))}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Line($"  {string.Join(", ", list.Select(d => $"{d.Number} ({each[d.Number].away / 1000f:0} km ahead) {(first.TryGetValue(d.Number, out float s) ? $"let go after {s:0} s" : "NEVER let go")}, flew out {(flown.TryGetValue(d.Number, out int n) ? n : 0)} times, {(gone.TryGetValue(d.Number, out float g) ? $"gone after {g:0} s" : "STILL THERE")}"))}");
            if (gone.Count < list.Count) Fail($"{list.Count - gone.Count} of {list.Count} never got their truck with a glide bomb");
            else if (gone.Values.Max() > 200f) Fail($"the last truck stood for {gone.Values.Max():0} s");
            foreach (var t in each.Values) if (t.truck != null) Destroy(t.truck.gameObject);
            Release();
        }

        private IEnumerator AlarmTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft? made = null;
            Release();
            yield return Spawn(def, _player, hq, home, Pods(sets, Hammerheads.Guardian, Hammerheads.Guardian, Hammerheads.Guardian, Hammerheads.Strike), x => made = x, new Vector3(0f, 1500f, 0f));
            if (made == null) { Fail("no Mercator for the alarm"); yield break; }
            var a = made;
            Hold(a);
            TestPilot.Take(a).Speed = 170f;
            yield return Level(8f);
            var f = Flight.Of(a)!; var deck = a.GetComponent<Deck>();
            Line($"Alarm: {deck.Bays.Count(b => b.Loaded && b.Kind == Hammerheads.Guardian)} Guardians aboard, {f.Out.Count} drones out after 8 s of peace");
            if (f.Out.Count > 0) Fail("a drone went without a reason");
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Encyclopedia.Lookup.TryGetValue("trainer", out var from);
            Aircraft Shooter() => NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, ((AircraftDefinition)from).unitPrefab, new Loadout(), 0.6f, default, (a.transform.position + a.transform.forward * 26000f + Vector3.up * 2000f).ToGlobalPosition(), a.transform.rotation, a.transform.forward * 180f, null!, enemy, "Self-test shooter", 0.1f, 0.1f);
            var owner = Shooter();
            int through = 0;
            for (int k = 0; k < 4; k++)
            {
                var way = Quaternion.Euler(0f, new[] { 20f, 200f, -70f, 110f }[k], 0f) * Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
                var at = a.transform.position + way * 11000f + Vector3.up * 700f;
                enemy.RpcUpdateTrackingInfo(a.persistentID);
                if (owner == null || owner.disabled) owner = Shooter();
                var m = NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup["AAM2"], at, Quaternion.LookRotation(a.transform.position - at, Vector3.up), (a.transform.position - at).normalized * 350f, a, owner);
                float t0 = Time.time, went = -1f, told = t0; int out_ = f.Out.Count;
                while (Time.time - t0 < 30f && m != null && !m.disabled)
                {
                    if (Time.time - told > 1f) { told = Time.time; enemy.RpcUpdateTrackingInfo(a.persistentID); }
                    if (went < 0f && f.Out.Count > out_) went = Time.time - t0;
                    if (Vector3.Distance(m.transform.position, a.transform.position) < 120f) { through++; Away(m); break; }
                    yield return new WaitForFixedUpdate();
                }
                Line($"  missile {k + 1}: {Time.time - t0:0.0} s until {(m == null || m.disabled ? "it was gone" : "it was there")}{(went >= 0f ? $", the first Guardian out after {went:0.0} s" : "")}; out: {List(f)}");
                yield return new WaitForSeconds(3f);
            }
            Line($"  {f.Shield.Stopped} shot down by lasers, {through} came through; {f.Out.Count(d => d.Kind == Hammerheads.Guardian)} Guardians out, {deck.Bays.Count(b => b.Loaded && b.Kind == Hammerheads.Guardian)} still aboard, others out: {f.Out.Count(d => d.Kind != Hammerheads.Guardian)}");
            if (f.Out.Count(d => d.Kind == Hammerheads.Guardian) != 2 || f.Out.Any(d => d.Kind != Hammerheads.Guardian)) Fail("not two Guardians went, and nobody else");
            if (f.Shield.Stopped < 2) Fail("the Guardians that went didn't shoot down the later ones");
            if (owner != null) { foreach (var part in owner.partLookup) if (part != null) Destroy(part.gameObject); Destroy(owner.gameObject); }
            Release();
        }
    }
}
