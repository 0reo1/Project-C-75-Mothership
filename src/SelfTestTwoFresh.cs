// The self-test's parts "twohost,fresh" and "twojoin,fresh": what is new in 1.2 with a second player. The one who joins flies the Mercator
// and gives the orders; the host plays for the other side, and looks at the guest's Decoy.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private static bool Fresh => Plugin.SelfTestParts.Value.Contains("fresh");

        /// <summary>What both must agree on, drone by drone.</summary>
        private static string Agreed(Flight f) => string.Join("; ", f.Out.OrderBy(d => d.Number).Select(d => $"{d.Number} {d.Name} {d.Standing}{(d.Again ? " non-stop" : "")}{(d.Area || d.Standing == Order.Hold ? $" at {d.Point.x / 1000f:0.0},{d.Point.z / 1000f:0.0}" : "")}"));
        private static string KillList(Flight f) => $"{f.Score} in all: {string.Join(", ", f.Out.OrderBy(d => d.Number).Select(d => $"{d.Number} {d.Kills}"))}";

        /// <summary>"twohost,fresh,hive" and "twojoin,fresh,hive": with a Hive in place of the Swarm.</summary>
        private static string Many => Plugin.SelfTestParts.Value.Contains("hive") ? Hammerheads.Hive : Hammerheads.Swarm;

        private static Loadout FreshLoad(HardpointSet[] sets)
        {
            var l = Pods(sets, Hammerheads.Guardian, Hammerheads.Decoy, Hammerheads.Scout, Many);
            for (int i = 0; i < sets.Length; i++) if (sets[i].name == "Rear Drop Bays") l.mounts[i] = new Loadout.Mount(Hammerheads.All.First(m => m.jsonKey == Hammerheads.Strike));
            return l;
        }

        private IEnumerator FreshHost(Player? me, Player other, FactionHQ hq, AircraftDefinition def, HardpointSet[] sets, Airbase? home)
        {
            var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Aircraft? made = null;
            yield return Spawn(def, other, hq, home, FreshLoad(sets), x => made = x, new Vector3(0f, 1500f, 0f));
            if (made == null) { Fail("no Mercator for the other player"); Finish(); yield break; }
            var a = made; var f = Flight.Make(a); var deck = a.GetComponent<Deck>();
            Deck.TestReload = 10f;
            Line($"The other player has a Mercator: {deck.Groups}; I am for {me?.HQ?.faction?.factionName ?? "nobody"}, they for {hq.faction.factionName}");
            IEnumerator Until(string what, System.Func<bool> so, float seconds)
            {
                float t0 = Time.time, next = 20f;
                while (!so() && Time.time - t0 < seconds && a != null && !a.disabled) { if (Time.time - t0 > next) { next += 30f; Line($"    waiting for {what}, {Time.time - t0:0} s: {List(f)}"); } yield return new WaitForSeconds(0.25f); }
                Line($"  {what}: {(so() ? $"after {Time.time - t0:0} s" : "NOT")}; {Agreed(f)}");
                if (!so()) Fail(what + " didn't happen");
            }
            yield return Until("six launched", () => f.Out.Count == InAll, 90f);
            // the Decoy, as the other side sees it: just out nothing but a Hammerhead
            yield return new WaitForSeconds(6f);
            Aircraft? Fooling() => f.Out.FirstOrDefault(d => d.Kind == Hammerheads.Decoy)?.Craft;
            string Seen(Aircraft? d) => $"\"{d?.unitName}\" ({d?.definition.unitName}), radar signature {d?.RCS:0.000}, {(d == null ? 0f : Vector3.Distance(d.transform.position, a.transform.position) / 1000f):0.0} km from its Mercator";
            Line($"  on the other side's screen the Decoy, just out, is {Seen(Fooling())}");
            if (Fooling() == null || Fooling()!.definition.unitName == def.unitName || Fooling()!.RCS > 1f) Fail("the Decoy is a second C-75 on top of the first");
            Spend(f.Out.Where(d => d.Kind == Hammerheads.Strike).OrderBy(d => d.Number).Last());       // (the other player tells this one something non-stop first)
            yield return Until("the orders of the other player", () => f.Out.Count(d => d.Area && d.Again) == 2 && f.Out.Count(d => d.Standing == Order.Hold) == 1, 90f);
            yield return new WaitForSeconds(3f);
            Line("SAME orders: " + Agreed(f));
            // something to hunt, there
            var spot = f.Out.First(d => d.Area).Point;
            var kind = Encyclopedia.i.vehicles.Where(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<GroundVehicle>() != null && v.roleIdentity.antiAir < 0.1f).OrderBy(v => v.armorTier).First();
            var trucks = new List<GroundVehicle>();
            for (int ring = 0; ring < 90 && trucks.Count < 8; ring++)
                if (Land(new GlobalPosition(spot.x + Mathf.Cos(ring * 2.4f) * 230f * Mathf.Sqrt(ring), 0f, spot.z + Mathf.Sin(ring * 2.4f) * 230f * Mathf.Sqrt(ring)).ToLocalPosition(), out var hit)
                    && NetworkSceneSingleton<Spawner>.i.SpawnVehicle(kind.unitPrefab, (hit.point + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), Quaternion.identity, Vector3.zero, foe, $"Self-test theirs {ring}", 0.5f, true, null!) is GroundVehicle v) trucks.Add(v);
            Line($"  {trucks.Count} trucks there");
            float seen = 0f;
            bool Hunted() { if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var t in trucks) if (t != null && !t.disabled) hq.RpcUpdateTrackingInfo(t.persistentID); } return f.Score >= 4; }
            if (trucks.Count >= 4) yield return Until("four of them destroyed", Hunted, 240f);
            var swarm = f.Out.FirstOrDefault(d => d.Kind == Hammerheads.Swarm)?.Craft;
            foreach (var t in trucks) if (t != null) Destroy(t.gameObject);
            yield return new WaitForSeconds(4f);
            foreach (var d in f.Out.Where(d => d.Again).ToList()) Spend(d);
            var gone = f.Out.Where(d => d.Again).ToDictionary(d => d.Number, d => d.Craft);
            yield return Until("the non-stop ones home and out again", () => gone.Keys.All(n => f.Out.Any(d => d.Number == n && d.Craft != null && !ReferenceEquals(d.Craft, gone[n]) && Time.timeSinceLevelLoad - d.LaunchedAt > 6f)), 420f);
            foreach (var d in f.Out.Where(d => gone.ContainsKey(d.Number))) if (!d.Again || !d.Area || Vector2.Distance(new Vector2(d.Point.x, d.Point.z), new Vector2(spot.x, spot.z)) > 50f) Fail($"{d.Number} went out again without its order");
            yield return new WaitForSeconds(3f);
            Line("SAME again: " + Agreed(f));
            Line("SAME kills: " + KillList(f));
            yield return Until("the Decoy's disguise", () => Fooling() != null && Fooling()!.RCS > 1f, 120f);
            var decoy = Fooling(); var plain = f.Out.First(d => d.Kind == Hammerheads.Scout).Craft;
            Line($"  on the other side's screen the Decoy is {Seen(decoy)}, a Scout {Seen(plain)}, the Mercator \"{a.unitName}\", {a.RCS:0.000}");
            if (me != null && (decoy == null || decoy.definition.unitName != def.unitName || plain.definition.unitName == def.unitName)) Fail("the other side isn't fooled by the Decoy");
            if (me != null && decoy != null)
            {
                // the host's books: a Hammerhead, not a C-75
                var stats = hq.missionStatsTracker; var drone = (AircraftDefinition)Encyclopedia.Lookup[Plugin.DroneKey];
                int here = stats.GetCurrentUnits(drone), strange = stats.currentUnits.Count(k => k.Key == null || !Encyclopedia.Lookup.TryGetValue(k.Key.jsonKey, out var known) || known != k.Key);
                Line($"  in the host's books: {here} Hammerheads, {strange} units it doesn't know");
                if (here != f.Out.Count || strange > 0) Fail("the Decoy upsets the host's books");
            }
            // the Guardian is called home by the other player; then a missile
            yield return Until("the Guardian aboard", () => deck.Bays.Any(b => b.Kind == Hammerheads.Guardian && b.Loaded), 300f);
            Encyclopedia.Lookup.TryGetValue("trainer", out var from);
            var owner = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, ((AircraftDefinition)from).unitPrefab, new Loadout(), 0.6f, default, (a.transform.position + a.transform.forward * 26000f + Vector3.up * 2000f).ToGlobalPosition(), Quaternion.LookRotation(a.transform.right, Vector3.up), a.transform.right * 200f, null!, foe, "Self-test shooter", 1f, 0.5f);
            foe.RpcUpdateTrackingInfo(a.persistentID);
            var at = a.transform.position + a.transform.forward * 14000f + Vector3.up * 600f;
            var m = NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup["AAM2"], at, Quaternion.LookRotation(a.transform.position - at, Vector3.up), (a.transform.position - at).normalized * 350f, a, owner);
            float shot = Time.time, told = 0f, out_ = -1f; bool through = false;
            while (Time.time - shot < 45f && m != null && !m.disabled)
            {
                if (Time.time > told) { told = Time.time + 1f; foe.RpcUpdateTrackingInfo(a.persistentID); }
                if (out_ < 0f && f.Out.Any(d => d.Kind == Hammerheads.Guardian)) out_ = Time.time - shot;
                if (Vector3.Distance(m.transform.position, a.transform.position) < 120f) { through = true; Away(m); break; }
                yield return new WaitForFixedUpdate();
            }
            Line($"  a missile from 14 km: the Guardian was out after {out_:0.0} s, shot down {f.Shield.Stopped}, {(through ? "it got THROUGH" : "none came through")}");
            if (out_ < 0f) Fail("the other player's Guardian didn't launch by itself");
            if (owner != null) { foreach (var part in owner.partLookup) if (part != null) Destroy(part.gameObject); Destroy(owner.gameObject); }
            yield return new WaitForSeconds(8f);
            Line("SAME at the end: " + Agreed(f));
            Line("SAME score: " + KillList(f));
            yield return new WaitForSecondsRealtime(12f);
            Close();
        }

        private IEnumerator FreshJoin(Aircraft a, Deck deck)
        {
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            yield return new WaitForSeconds(9f);
            var f = Flight.Of(a);
            if (f == null || f.Out.Count != InAll) { Fail($"{f?.Out.Count ?? 0} drones on my list"); Finish(); yield break; }
            var decoy = f.Out.First(d => d.Kind == Hammerheads.Decoy).Craft;
            Line($"  on my own screen the Decoy is \"{decoy.unitName}\" ({decoy.definition.unitName}); drones in my livery: {DronePaint.Painted}");
            if (decoy.definition.unitName == a.definition.unitName) Fail("to its own side the Decoy should be what it is");
            if (DronePaint.Painted < InAll) Fail("the drones don't wear the livery here");
            yield return Still("two livery", f.Out.First(d => d.Kind == Hammerheads.Strike).Craft.transform, new Vector3(4.5f, 5.5f, 6.5f), new Vector3(0f, 0f, -0.5f), 48f);
            // land some way ahead, to hunt over; and the orders, over the map
            var ahead = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized; GlobalPosition spot = default; bool found = false;
            for (int b = 0; b < 24 && !found; b++)
            {
                var way = Quaternion.Euler(0f, (b + 1) / 2 * (b % 2 == 0 ? 15f : -15f), 0f) * ahead;
                int good = 0;
                for (int k = 0; k < 12; k++) if (Land(a.transform.position + way * 13000f + Quaternion.Euler(0f, k * 137f, 0f) * Vector3.forward * (230f * Mathf.Sqrt(k)), out _)) good++;
                if (good >= 9) { found = true; spot = (a.transform.position + way * 13000f).ToGlobalPosition(); }
            }
            if (!found) Fail("no land for the hunt");
            int Of(string kind, int which = 0) => f.Out.Where(d => d.Kind == kind).OrderBy(d => d.Number).Skip(which).First().Number;
            var scout = f.Out.First(d => d.Kind == Hammerheads.Scout);
            // one of them has nothing left: told something non-stop it takes that all the same, and is rearmed first
            var bare = f.Out.Where(d => d.Kind == Hammerheads.Strike).OrderBy(d => d.Number).Last();
            for (float w = Time.time; Time.time - w < 12f && !Flight.Unarmed(bare.Craft);) yield return new WaitForSeconds(0.25f);
            bool told = Flight.Unarmed(bare.Craft);
            if (!told) Spend(bare);                                             // (what the test takes off it over there isn't fired, and isn't heard of here)
            PickOne(f, bare.Number); string said = f.Give(Order.Hunt, again: true).Replace('\n', ';');
            for (float w = Time.time; Time.time - w < 8f && !bare.Again;) yield return new WaitForSeconds(0.25f);
            Line($"  {bare.Number} has nothing left (heard of it: {told}); told to hunt, non-stop: \"{said}\"; on my list, which is the host's: {bare.Standing}{(bare.Again ? " non-stop" : "")}");
            if (!said.Contains("rearms first") || !bare.Again) Fail("without weapons it doesn't take another player's non-stop order");
            PickOne(f, Of(Many)); Line("  " + f.Give(Order.Hunt, again: true, there: spot)); yield return new WaitForSeconds(0.4f);
            PickOne(f, Of(Hammerheads.Strike)); Line("  " + f.Give(Order.Hunt, again: true, there: spot)); yield return new WaitForSeconds(0.4f);
            PickOne(f, Of(Hammerheads.Strike, 1)); Line("  " + f.Give(Order.Hold, there: spot)); yield return new WaitForSeconds(0.4f);
            PickOne(f, scout.Number); Line("  " + f.Give(Order.Escort)); yield return new WaitForSeconds(0.4f);
            PickOne(f, Of(Hammerheads.Decoy)); Line("  " + f.Give(Order.Hunt)); yield return new WaitForSeconds(0.4f);
            PickOne(f, Of(Hammerheads.Guardian)); Line("  " + f.Give(Order.Escort));
            yield return new WaitForSeconds(5f);
            Line("SAME orders: " + Agreed(f));
            if (f.Out.Count(d => d.Area && d.Again) != 2) Fail("my list doesn't show the orders over the map");
            SceneSingleton<DynamicMap>.i.Maximize(); yield return new WaitForSecondsRealtime(1f); yield return Screen("two map"); SceneSingleton<DynamicMap>.i.Minimize();
            var first = f.Out.Where(d => d.Again).ToDictionary(d => d.Number, d => d.Craft);
            float t0 = Time.time, next = 30f; bool Again(int n) => f.Out.Any(d => d.Number == n && d.Craft != null && !ReferenceEquals(d.Craft, first[n]) && Time.timeSinceLevelLoad - d.LaunchedAt > 6f);
            var wasps = new HashSet<Wasp>(); int painted = 0, spread = 0; bool looked = false;
            while (Time.time - t0 < 700f && !first.Keys.All(Again))
            {
                if (Many == Hammerheads.Hive)
                    foreach (var w in FindObjectsByType<Wasp>(FindObjectsSortMode.None))
                        if (w.GetComponent<Missile>() is Missile m && !m.disabled && m.timeSinceSpawn > 4f && wasps.Add(w))
                        {
                            if (w.GetComponentsInChildren<MeshRenderer>(true).All(r => r.sharedMaterial.name.Contains("livery"))) painted++;
                            if (w.GetComponentsInChildren<Transform>(true).Where(x => x.name is "wing_L" or "wing_R").All(x => Quaternion.Angle(x.localRotation, Quaternion.identity) < 2f)) spread++;
                            if (!looked && wasps.Count > 5) { looked = true; yield return Still("two wasp", w.transform, new Vector3(1.1f, 0.8f, -1.6f), Vector3.zero, 48f); }
                        }
                if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {List(f)}"); } yield return new WaitForSeconds(0.25f); }
            Line($"  after {Time.time - t0:0} s {first.Keys.Count(Again)} of 2 are out again");
            if (Many == Hammerheads.Hive) { Line($"  Wasps on this screen: {wasps.Count}, {painted} in the Mercator's livery, {spread} with their wings spread"); if (wasps.Count < 6 || painted < wasps.Count || spread < wasps.Count) Fail("the Wasps aren't here as they are for the host"); }
            if (!first.Keys.All(Again)) Fail("the non-stop ones didn't go out again, seen from here");
            yield return new WaitForSeconds(3f);
            Line("SAME again: " + Agreed(f));
            Line("SAME kills: " + KillList(f));
            // (told by the host which one it is, each player's game puts the disguise on by itself)
            Aircraft? Fooling() => f.Out.FirstOrDefault(d => d.Kind == Hammerheads.Decoy)?.Craft;
            for (float t1 = Time.time; Time.time - t1 < 60f && !(Fooling() is Aircraft it && it.RCS > 1f);) yield return new WaitForSeconds(0.25f);
            Line($"  the Decoy's radar signature here: {Fooling()?.RCS:0.000}; its name \"{Fooling()?.unitName}\"");
            if (!(Fooling() is Aircraft fooling && fooling.RCS > 1f)) Fail("the Decoy has no disguise in the other player's game");
            else if (fooling.definition.unitName == a.definition.unitName) Fail("to its own side the Decoy should be what it is, far out, too");
            Line("The list on my screen:\n" + StatusPanel.Shown);
            yield return Screen("two list");
            if (f.Score < 4) Fail("my list doesn't count the kills");
            // (right after one has gone out again: nobody may be on the list twice, or the choice gets stuck there)
            int guard = Of(Hammerheads.Guardian); PickOne(f, guard); string pick = f.PickName, called = f.Give(Order.Home); Line($"  \"{pick}\": {called}");
            if (!pick.StartsWith(guard + " ") || !called.StartsWith($"Hammerhead {guard}: come home")) Fail("the order went to somebody else");
            for (float t1 = Time.time; Time.time - t1 < 300f && !deck.Bays.Any(b => b.Kind == Hammerheads.Guardian && b.Loaded);) yield return new WaitForSeconds(0.25f);
            Line($"  the Guardian is aboard: {deck.Bays.Any(b => b.Kind == Hammerheads.Guardian && b.Loaded)}");
            float shot = Time.time; bool warned = false, out_ = false;
            while (Time.time - shot < 70f && !out_) { warned |= a.GetMissileWarningSystem() is MissileWarning w && w.knownMissiles.Count > 0; out_ = f.Out.Any(d => d.Kind == Hammerheads.Guardian); yield return null; }
            Line($"  warned of the missile here: {warned}; the Guardian went out by itself: {out_}");
            if (!out_) Fail("my Guardian didn't launch by itself");
            yield return new WaitForSeconds(3f);
            yield return Screen("two alarm");
            for (float t1 = Time.time; Time.time - t1 < 50f && UnitRegistry.allUnits.Any(x => x is Missile m && !m.disabled && m.targetID.Equals(a.persistentID));) yield return new WaitForSeconds(0.25f);
            yield return new WaitForSeconds(6f);
            Line("SAME at the end: " + Agreed(f));
            Line("SAME score: " + KillList(f));
            yield return new WaitForSecondsRealtime(20f);                       // (the host looks at them, too)
            Close();
        }
    }
}
