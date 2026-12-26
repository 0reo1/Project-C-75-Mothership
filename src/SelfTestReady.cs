// The self-test: orders for drones that stand ready aboard, or are just leaving; drones whose own Mercator was lost; two Guardians out of
// the drop bays; and the aircraft that turns in the menu of a host.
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
        /// <summary>These classes in the pods, one after the other, and that one in both drop bays.</summary>
        private static Loadout Mixed(HardpointSet[] sets, string bays, params string[] pods)
        {
            Loadout l = Loadout(sets, full: true), p = Pods(sets, pods);
            for (int i = 0; i < sets.Length; i++)
                if (StealthPods.Is(sets[i])) l.mounts[i] = p.mounts[i]; else if (sets[i].name == "Rear Drop Bays") l.mounts[i] = new Loadout.Mount(Mount(bays)!);
            return l;
        }

        private IEnumerator ReadyTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Mixed(sets, Hammerheads.Gunfighter, Hammerheads.Strike, Hammerheads.Ships, Hammerheads.Guardian, Hammerheads.A2A), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            var deck = a.GetComponent<Deck>();
            int N(string kind, int which = 0) => f.Out.Where(d => d.Kind == kind).OrderBy(d => d.Number).Skip(which).First().Number;
            int strike = N(Hammerheads.Strike), ships = N(Hammerheads.Ships), guard = N(Hammerheads.Guardian), a2a = N(Hammerheads.A2A), one = N(Hammerheads.Gunfighter), two = N(Hammerheads.Gunfighter, 1);
            Line($"Ready aboard: {strike} Strike, {ships} Ships, {guard} Guardian, {a2a} A2A, {one} and {two} Gunfighters");
            var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var truck = new[] { 0f, 45f, -45f, 90f, -90f, 135f, 180f }.Select(b => Trucks(a, foe, 1, out _, b).FirstOrDefault()).FirstOrDefault(t => t != null);
            if (truck == null) { Fail("no target to try it with"); yield break; }
            // what a class is said to carry is what its drones carry, and says the same about a target
            foreach (var d in f.Out)
            {
                var said = Deck.Arms(d.Kind).Distinct().Select(w => w.weaponName).OrderBy(w => w).ToList(); var has = d.Craft.weaponStations.Where(s => s.WeaponInfo != null).Select(s => s.WeaponInfo.weaponName).Distinct().OrderBy(w => w).ToList();
                bool fits = Flight.Fits(d.Kind, truck), can = Flight.CanHurt(d, truck, full: true);
                Line($"  {d.Number} {d.Name}: {string.Join(", ", has)}{(said.SequenceEqual(has) ? "" : " BUT IT SAYS " + string.Join(", ", said))}; against the {truck.definition.unitName}: aboard {fits}, out there {can}");
                if (!said.SequenceEqual(has)) Fail($"the {d.Name}'s weapons aren't known aboard");
                if (can && !fits) Fail($"a {d.Name} aboard would refuse what it can do");
            }
            Deck.TestReload = 200f;
            f.Give(Order.Escort, again: true);
            yield return new WaitForSeconds(4f);
            foreach (var d in f.Out) Spend(d);
            // (a Guardian has its laser still: that one comes for fuel)
            void Fuel(IEnumerable<Drone> l, float level) { foreach (var d in l) { float now = d.Craft.GetFuelLevel(); foreach (var t in d.Craft.GetFuelTanks()) if (t != null) t.fuelMass *= level / Mathf.Max(now, 0.001f); } }
            Fuel(f.Out.Where(d => d.Number == guard), 0.05f);
            for (float t0 = Time.time, next = 0f; Time.time - t0 < 260f && f.Out.Count > 0;) { if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {List(f)}"); } yield return new WaitForSeconds(0.5f); }
            if (f.Out.Count > 0) { Fail("they don't all come aboard"); yield break; }
            // too low to launch: they are made ready, and wait
            Deck.TestLow = true;
            foreach (var b in deck.Bays) if (b.Loading) b.ReadyAt = Time.timeSinceLevelLoad + 2f;
            for (float end = Time.time + 25f; Time.time < end && deck.OnTheWay.Count() < InAll;) yield return new WaitForSeconds(0.25f);
            yield return new WaitForSecondsRealtime(0.6f);
            int lines = StatusPanel.Shown.Split('\n').Count(l => l.Contains("GOES OUT AGAIN"));
            Line($"  ready and waiting: {string.Join(", ", deck.OnTheWay.Select(w => w.number).OrderBy(n => n))}; {lines} on the screen say so");
            if (deck.OnTheWay.Count() != InAll || lines != InAll) { Fail("they aren't all ready to go out again"); Line(StatusPanel.Shown); }
            Deck.Duty? For(int n) => deck.Bays.FirstOrDefault(b => b.Number == n)?.Duty;
            string Told(int n, Order order, bool again = false, string kind = "") { PickOne(f, n); string pick = f.PickName; string said = f.Give(order, kind, again).Replace('\n', ';'); Line($"  \"{pick}\", {order}{(again ? " non-stop" : "")}: \"{said}\""); if (!pick.StartsWith(n + " ")) Fail($"{n} can't be picked while it is ready aboard"); return said; }
            // all of them against the truck, non-stop: the Guardian stays the Mercator's, and who has nothing against it says so
            hq.RpcUpdateTrackingInfo(truck.persistentID);
            a.weaponManager.ClearTargetList(); a.weaponManager.AddTargetList(truck);
            string all = f.Give(Order.Attack, again: true).Replace('\n', ';');
            a.weaponManager.ClearTargetList();
            var sent = deck.Bays.Where(b => b.Duty != null && b.Duty.Targets.Contains(truck)).Select(b => b.Number).OrderBy(n => n).ToList();
            Line($"  all of them, attack the {truck.definition.unitName} non-stop: \"{all}\"; for it: {string.Join(", ", sent)}");
            if (sent.Contains(guard) || For(guard) == null) Fail("a Guardian aboard is sent away by an order to all of them");
            if (sent.Contains(a2a) != Flight.Fits(Hammerheads.A2A, truck)) Fail("the A2A drone aboard takes an order it can't follow, or not one that it can");
            if (!sent.Contains(strike) || !sent.Contains(one) || !sent.Contains(two)) Fail("those ready aboard don't take an order to attack");
            if (!Flight.Fits(Hammerheads.A2A, truck) && !all.Contains($"{a2a}: nothing against that target")) Fail("it isn't said who can't");
            // each something else
            string home_ = Told(strike, Order.Home), plain = Told(ships, Order.Escort), hold = Told(a2a, Order.Hold, again: true), other = Told(one, Order.Home, kind: Hammerheads.Strike);
            if (!home_.Contains("come home") || For(strike) != null) Fail("one that is ready aboard can't be called off");
            if (!plain.Contains("escort me") || !(For(ships) is { Once: true, Standing: Order.Escort })) Fail("a plain order doesn't reach the one that is ready");
            if (!hold.Contains("hold here, non-stop") || !(For(a2a) is { Once: false, Standing: Order.Hold })) Fail("a non-stop order doesn't reach the one that is ready");
            if (!other.Contains("is rearmed already") || For(one) == null) Fail("one that is ready says the wrong thing about another class");
            yield return new WaitForSecondsRealtime(0.6f);
            var row = StatusPanel.Shown.Split('\n').FirstOrDefault(l => l.Contains(ships + " ") && l.Contains("GOES OUT AGAIN") && l.Contains("SHIP")) ?? "";
            Line("The list on the screen:\n" + StatusPanel.Shown);
            if (row.Contains(ships + "*")) Fail("one that goes out only once more still has its star");
            // up again: they go, and one is called back on its way out
            Deck.TestLow = false;
            string back = ""; var went = new Dictionary<int, string>(); float left = -1f, came = -1f;
            for (float t0 = Time.time; Time.time - t0 < 60f && went.Count < InAll - 1;)
            {
                var b = deck.Bays.FirstOrDefault(x => x.Number == two);
                if (back == "" && b != null && !b.Loaded && !b.Loading && b.Duty != null) { left = Time.time; back = Told(two, Order.Home); }
                foreach (var d in f.Out) if (d.Craft != null && !went.ContainsKey(d.Number)) { if (d.Number == two) came = Time.time; went[d.Number] = $"{d.Name} {d.Standing}{(d.Again ? " non-stop" : "")}{(d.Homeward ? " homeward" : "")}, {d.Targets.Count} targets"; Line($"  {Time.time - t0:0.0} s: {d.Number} is out: {went[d.Number]}"); }
                yield return new WaitForFixedUpdate();
            }
            Line($"  {two} was called home {(left < 0f ? "NEVER" : $"{came - left:0.0} s before it was out")}; {strike}: {(deck.Bays.Any(b => b.Number == strike && b.Loaded) ? "stays aboard" : "NOT ABOARD")}");
            if (went.ContainsKey(strike) || !deck.Bays.Any(b => b.Number == strike && b.Loaded)) Fail("the one that was called off went out all the same");
            string State(int n) => went.TryGetValue(n, out string s) ? s : "";
            if (!State(ships).Contains("Escort,")) Fail("the one with a plain order didn't go for it, or stays non-stop");
            if (!State(a2a).Contains("Hold non-stop")) Fail("the one told to hold didn't go for it");
            if (!State(guard).Contains("Escort non-stop") || !State(one).Contains("non-stop, 1 targets")) Fail("the Guardian or the Gunfighter lost its order");
            if (back == "" || !back.Contains("come home") || !State(two).Contains("homeward") || State(two).Contains("non-stop")) Fail("one can't be called home while it leaves");
            // both come home for good; and while the arm is down for one, that place is its own, however full it is
            // (without weapons it stays beside the Mercator, as it was told: it has to be called)
            if (f.Out.FirstOrDefault(d => d.Number == ships) is Drone last) { Spend(last); Told(ships, Order.Home); }
            bool asked = false; var stays = new HashSet<int>();
            for (float t0 = Time.time, next = 0f; Time.time - t0 < 240f && stays.Count < 2;)
            {
                foreach (var b in deck.Bays)
                {
                    if (!asked && b.Arm.Out && !b.Loading && b.Coming is Aircraft its && !its.disabled && f.Out.Any(d => d.Craft == its))
                    {
                        asked = true;
                        var extra = new List<Deck.Stored>();
                        while (deck.Aboard < deck.Capacity) { extra.Add(new Deck.Stored { ReadyAt = float.PositiveInfinity }); deck.Hold.Add(extra[extra.Count - 1]); }
                        string own = Deck.Never(its, a) ?? "", others = f.Out.FirstOrDefault(d => d.Craft != null && d.Craft != its) is Drone o ? Deck.Never(o.Craft, a) ?? "" : "nobody else out";
                        foreach (var e in extra) deck.Hold.Remove(e);
                        Line($"  the arm is down for {f.Out.First(d => d.Craft == its).Number}, and with {extra.Count} more in the hold it would be the last place: {(own == "" ? "it comes aboard" : own)}; anybody else: {others}");
                        if (own != "") Fail("the drone the arm is down for is told that there is no place");
                        if (others == "") Fail("somebody else is promised that place");
                    }
                    if ((b.Number == two || b.Number == ships) && b.Loading) { if (stays.Add(b.Number)) Line($"  {Time.time - t0:0} s: {b.Number} is aboard, {(b.Duty == null ? "for good" : "AND GOES OUT AGAIN")}"); if (b.Duty != null) Fail($"{b.Number} would go out again"); }
                }
                if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {List(f)}"); }
                yield return new WaitForFixedUpdate();
            }
            if (stays.Count < 2) Fail("the two that were to come home for good didn't");
            if (!asked) Fail("no arm came down to look at");
            // nothing left to rearm it with, and an order from before: it goes on with that after a stop at a base, unless it is called off
            if (deck.Bays.FirstOrDefault(b => b.Number == two && b.Loading) is Deck.Bay spent)
            {
                (spent.ReadyAt, spent.Duty) = (float.PositiveInfinity, new Deck.Duty { Standing = Order.Hunt });
                Line($"  {two} waits for a base, with an order: \"{f.Give(Order.Home).Replace('\n', ';')}\"");
                if (spent.Duty != null) Fail("one that waits for a base can't be called off");
            }
            Deck.TestReload = 0f;
            if (truck != null) Destroy(truck.gameObject);
            Release();
        }

        /// <summary>Their Mercator is lost: they come aboard another one, stay what they are, and are on its list.</summary>
        private IEnumerator Strays(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Mixed(sets, Hammerheads.Gunfighter, Hammerheads.Strike, Hammerheads.Ships, Hammerheads.Jammer, Hammerheads.A2A), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            bool computers = Plugin.ComputerCarriers.Value;
            Plugin.ComputerCarriers.Value = false;                              // (or the second one sends its own out)
            var forward = home != null ? Vector3.ProjectOnPlane(home.transform.forward, Vector3.up).normalized : Vector3.forward;
            var at = home != null ? home.transform.position + Vector3.up * 1800f - forward * 1500f : new Vector3(0f, Datum.LocalSeaY + 1800f, 0f);
            Aircraft? b = null;
            yield return Spawn(def, null, hq, home, Mixed(sets, Hammerheads.Guardian, Hammerheads.Guardian, Hammerheads.Guardian, Hammerheads.Guardian, Hammerheads.Guardian), x => b = x, Quaternion.Inverse(Quaternion.LookRotation(forward, Vector3.up)) * (a.transform.position + a.transform.right * 2500f + Vector3.up * 300f - at));
            if (b == null) { Fail("no second Mercator"); yield break; }
            Hold(b);
            TestPilot.Take(b).Speed = 170f;
            yield return new WaitForSeconds(4f);
            var deck = b.GetComponent<Deck>();
            foreach (var bay in deck.Bays) bay.Unit.ForceRemoval();
            foreach (var s in b.weaponStations) s.AccountAmmo();
            Deck.TestReload = 6f;
            var strays = f.Out.Where(d => d.Craft != null && !d.Craft.disabled).Select(d => (d.Craft, d.Kind, d.Name)).ToList();
            Line($"Their Mercator is lost with {strays.Count} drones out ({string.Join(", ", strays.Select(s => s.Name))}); another one is near, fitted for Guardians");
            if (strays.Count == 0) { Fail("nobody was out"); yield break; }
            // (none of them on its way in: those would go to a base)
            f.Give(Order.Escort);
            yield return new WaitForSeconds(8f);
            foreach (var d in f.Out) Spend(d);
            var cam = SceneSingleton<CameraStateManager>.i;
            cam.SetFollowingUnit(b);
            a.NetworkunitState = Unit.UnitState.Destroyed; a.Networkdisabled = true;
            var seen = new Dictionary<Deck.Bay, (string came, int number)>(); var ready = new List<string>(); var had = new HashSet<Deck.Bay>();
            for (float t0 = Time.time, next = 0f; Time.time - t0 < 300f && ready.Count < strays.Count;)
            {
                if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {string.Join("; ", strays.Select(x => x.Craft == null || x.Craft.disabled ? $"{x.Name} gone" : $"{x.Name} {x.Craft.pilots[0]?.currentState?.GetType().Name} {Vector3.Distance(x.Craft.transform.position, b.transform.position) / 1000f:0.0} km off, {x.Craft.radarAlt:0} m up"))}; the other one {(deck.CanTakeAnother ? "has room" : "TAKES NOBODY")}"); }
                foreach (var bay in deck.Bays)
                {
                    if (bay.Loading && !seen.ContainsKey(bay)) { seen[bay] = (bay.Came, bay.Number); Line($"  {Time.time - t0:0} s: aboard as {Hammerheads.ShortName(bay.Came)}, number {bay.Number}; on the list: {deck.InWork.Any(w => w.number == bay.Number)}"); if (bay.Number == 0) Fail("a drone from elsewhere has no number"); }
                    if (bay.Loaded && !bay.Loading && seen.TryGetValue(bay, out var was) && had.Add(bay)) { ready.Add(bay.Kind); if (bay.Kind != was.came) Fail("it isn't rearmed as what it came as"); }
                }
                yield return new WaitForSeconds(0.25f);
            }
            Line($"  ready again: {string.Join(", ", ready.Select(Hammerheads.ShortName))}");
            if (!ready.OrderBy(k => k).SequenceEqual(strays.Select(s => s.Kind).OrderBy(k => k))) Fail("drones whose Mercator was lost don't stay what they were");
            Plugin.ComputerCarriers.Value = computers;
            Deck.TestReload = 0f;
            Release();
        }

        /// <summary>A side's limit of computer aircraft: the drones don't count, but for those of its third computer mothership; the Mercators themselves do.</summary>
        private IEnumerator LimitTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            bool computers = Plugin.ComputerCarriers.Value;
            Plugin.ComputerCarriers.Value = false;                              // (they are to fly straight on)
            var list = HarmonyLib.AccessTools.FieldRefAccess<FactionHQ, List<Aircraft>>("activeAIAircraft");
            var send = HarmonyLib.AccessTools.Method(typeof(FactionHQ), "DeployAIAircraft");
            f.Give(Order.Escort);                                               // (or the first of them are home before the last Mercator is there)
            int limit = hq.AIAircraftLimit;
            hq.AIAircraftLimit = 0;                                             // (it looks, and sends nobody)
            var theirs = new List<Aircraft>();
            for (int i = 0; i < 3; i++)
            {
                Aircraft? b = null;
                yield return Spawn(def, null, hq, home, Loadout(sets, full: true), x => b = x, new Vector3(1500f * (i + 1), 1500f, 0f));
                if (b == null) { Fail("no Mercator of the computer's"); break; }
                Hold(b);
                TestPilot.Take(b).Speed = 170f;
                theirs.Add(b);
                yield return new WaitForSeconds(2f);
                yield return LaunchAll(b);
            }
            yield return new WaitForSeconds(4f);
            int On(Aircraft? m) => Flight.Of(m) is Flight its ? its.Out.Count(d => list(hq).Contains(d.Craft)) : 0;
            // (it has looked by itself meanwhile: all of them on the list again, as the game has it)
            foreach (var m in theirs.Append(a)) if (Flight.Of(m) is Flight its) foreach (var d in its.Out) if (!list(hq).Contains(d.Craft)) list(hq).Add(d.Craft);
            string Say() => $"{list(hq).Count} count: {On(a)} drones of the player's, {string.Join(", ", theirs.Select(On))} of the computer's three; Mercators of the computer's: {theirs.Count(list(hq).Contains)}";
            int others = list(hq).Count - theirs.Append(a).Sum(On);
            Line("  as the game has it: " + Say());
            Line($"  the player's: {List(f)}");
            if (On(a) != f.Out.Count || f.Out.Count < 6 || theirs.Any(m => On(m) < 6)) Fail("they aren't all out, or the game doesn't count them");
            send.Invoke(hq, null);
            Line("  with the mod: " + Say());
            if (On(a) != 0 || On(theirs[0]) != 0 || On(theirs[1]) != 0) Fail("drones count towards the side's limit");
            if (On(theirs[2]) < 6) Fail("the third mothership's drones don't count");
            if (list(hq).Count != others + On(theirs[2]) || !theirs.All(list(hq).Contains)) Fail("somebody else was taken off the list");
            // one is lost: the third is the second now. And one whose drones went out just before, so that the game hasn't looked since
            foreach (var d in Flight.Of(theirs[0])!.Out) if (!list(hq).Contains(d.Craft)) list(hq).Add(d.Craft);
            var strays = Flight.Of(theirs[0])!.Out.Select(d => d.Craft).ToList();
            theirs[0].NetworkunitState = Unit.UnitState.Destroyed; theirs[0].Networkdisabled = true;
            yield return new WaitForSeconds(1f);
            send.Invoke(hq, null);
            Line($"  the first of them is lost: {Say()}; of its {strays.Count} drones {strays.Count(list(hq).Contains)}");
            if (strays.Count < 6 || strays.Any(list(hq).Contains)) Fail("drones whose Mercator is lost count");
            if (On(theirs[2]) != 0) Fail("the drones of the second one left count");
            hq.AIAircraftLimit = limit;
            Plugin.ComputerCarriers.Value = computers;
            Release();
        }

        /// <summary>Two Guardians in the drop bays: a missile comes, and the second goes right behind the first.</summary>
        private IEnumerator GuardBaysTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft? made = null;
            Release();
            yield return Spawn(def, _player, hq, home, Mixed(sets, Hammerheads.Guardian), x => made = x, new Vector3(0f, 1500f, 0f));
            if (made == null) { Fail("no Mercator for the Guardians"); yield break; }
            var a = made;
            Hold(a);
            TestPilot.Take(a).Speed = 170f;
            yield return Level(8f);
            var f = Flight.Of(a)!; var deck = a.GetComponent<Deck>();
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Encyclopedia.Lookup.TryGetValue("trainer", out var from);
            var owner = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, ((AircraftDefinition)from).unitPrefab, new Loadout(), 0.6f, default, (a.transform.position + a.transform.forward * 26000f + Vector3.up * 2000f).ToGlobalPosition(), a.transform.rotation, a.transform.forward * 200f, null!, enemy, "Self-test shooter", 1f, 0.5f);
            var at = a.transform.position + a.transform.forward * 14000f + Vector3.up * 700f;
            enemy.RpcUpdateTrackingInfo(a.persistentID);
            var m = NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup["AAM2"], at, Quaternion.LookRotation(a.transform.position - at, Vector3.up), (a.transform.position - at).normalized * 350f, a, owner);
            var outs = new List<float>();
            for (float t0 = Time.time, told = 0f; Time.time - t0 < 20f && outs.Count < 2;)
            {
                if (Time.time > told) { told = Time.time + 1f; enemy.RpcUpdateTrackingInfo(a.persistentID); }
                if (m != null && Vector3.Distance(m.transform.position, a.transform.position) < 150f) { Away(m); m = null; }
                while (outs.Count < f.Out.Count(d => d.Kind == Hammerheads.Guardian)) outs.Add(Time.time - t0);
                yield return new WaitForFixedUpdate();
            }
            Line($"Two Guardians in the drop bays ({deck.Bays.Count(b => b.Kind == Hammerheads.Guardian)} aboard), a missile comes: out after {string.Join(" and ", outs.Select(t => $"{t:0.0} s"))}");
            if (outs.Count == 0) Fail("no Guardian went");
            else if (outs.Count < 2) Line("  (the first one had the missile before the second was needed)");
            else if (outs[1] - outs[0] > 3.6f) Fail($"the second Guardian comes {outs[1] - outs[0]:0.0} s after the first");
            if (m != null) Away(m);
            if (owner != null) { foreach (var part in owner.partLookup) if (part != null) Destroy(part.gameObject); Destroy(owner.gameObject); }
            Release();
        }

        /// <summary>The host looks at a Mercator in the menu: that one belongs to nobody else, and must not try to tell the others about its bays.</summary>
        private IEnumerator MenuCopy(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets, Vector3 at)
        {
            var tell = AccessTools.Method(typeof(Deck), "TellTable"); var next = AccessTools.Field(typeof(Deck), "_tellTable");
            var go = Instantiate(def.unitPrefab, at, Quaternion.identity);
            var craft = go.GetComponentInChildren<Aircraft>();
            craft.networked = false;
            craft.NetworkHQ = hq;
            craft.SetComplexPhysics();
            var with = Loadout(sets, full: true); var its = craft.weaponManager.hardpointSets;
            for (int i = 0; i < its.Length; i++) if (with.mounts[i].WeaponMount != null) its[i].SpawnMounts(craft, with.mounts[i]);
            yield return new WaitForSeconds(1f);
            var deck = craft.GetComponent<Deck>();
            if (deck == null) { Fail("the one in the menu has no deck"); Destroy(go); yield break; }
            string Try() { next.SetValue(deck, 0f); try { tell.Invoke(deck, null); return "nothing said"; } catch (System.Reflection.TargetInvocationException e) { return e.InnerException!.GetType().Name + ": " + e.InnerException.Message; } }
            string now = Try();
            craft.networked = true; string before = Try(); craft.networked = false;
            Line($"  a Mercator in the host's menu, {deck.Bays.Count} bays: {now} (as it was: {before})");
            if (now != "nothing said") Fail("the one in the menu tells the others about its bays");
            yield return new WaitForSeconds(6f);
            foreach (var p in craft.partLookup) if (p != null) Destroy(p.gameObject);
            Destroy(go);
        }
    }
}
