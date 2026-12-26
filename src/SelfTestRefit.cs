// The self-test for another class while a drone is rearmed.
//   * classes: the wheel's page with the classes, in every way a player may use it;
//   * refit: six drones come home, each to go out as something else: what they carry then, their numbers, the Mercator's weapon list, and the money.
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
        private IEnumerator ClassPageTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1200f, (x, y, _) => (a, f) = (x, y));
            if (f == null) yield break;
            var menu = SceneSingleton<RadialMenuMain>.i;
            if (menu == null) { Fail("no radial menu"); yield break; }
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a);
            cams.SwitchState(cams.cockpitState);
            yield return new WaitForSecondsRealtime(1f);
            // no name may be broken in two by the circle
            Wheel.TestHold = true;
            yield return new WaitForSecondsRealtime(1f);
            foreach (var m in Hammerheads.All) { string s = Lines(menu, out bool broken, Wheel.As(Hammerheads.ShortName(m.jsonKey))); Line("  " + s); if (broken || s.Split('/').Length != 2) Fail($"the wheel breaks \"{s}\""); }
            Wheel.TestHold = false;
            yield return new WaitForSecondsRealtime(0.5f);
            yield return WaysTest(a, f, menu, hq, classes: true);
            Release();
        }

        /// <summary>What a drone of that class carries, by its weapons' names.</summary>
        private static string Carries(string kind) => string.Join("+", ((Loadout)AccessTools.Field(typeof(MountedUnit), "loadout").GetValue(Hammerheads.All.First(m => m.jsonKey == kind).prefab.GetComponentInChildren<MountedUnit>(true))).mounts.Where(m => m.WeaponMount != null).Select(m => m.WeaponMount.info.weaponName).Distinct().OrderBy(n => n));
        private static string Carries(Aircraft drone) => string.Join("+", drone.weaponStations.Where(s => s.WeaponInfo != null).Select(s => s.WeaponInfo.weaponName).Distinct().OrderBy(n => n));

        /// <summary>The Mercator's weapon list is sound: every group with one kind in it, numbered by its place.</summary>
        private void Sound(Aircraft a, Deck deck, Dictionary<WeaponStation, int> others, string when)
        {
            Line($"  weapon list {when}: {deck.Groups}");
            for (int i = 0; i < a.weaponStations.Count; i++)
            {
                var s = a.weaponStations[i];
                if (s.Number != i) Fail($"a weapon group has the wrong number {when}");
                if (s.Weapons.Any(w => w is MountedUnit && w.info != s.WeaponInfo)) Fail($"a weapon group has two kinds in it {when}");
                if (s.Weapons.Count == 0) Fail($"a weapon group is empty {when}");
                if (s.Weapons.Any(w => w is MountedUnit) && s.Ammo != s.Weapons.Sum(w => w.GetAmmoTotal())) Fail($"a weapon group is counted wrong {when}");
            }
            if (others.Any(o => o.Key.Number != o.Value || !a.weaponStations.Contains(o.Key))) Fail($"another weapon changed its place in the list {when}");
            if (deck.Bays.Any(b => a.weaponStations.Count(s => s.Weapons.Contains(b.Unit)) != 1)) Fail($"a drone isn't in the weapon list once {when}");
            if (a.weaponManager.currentWeaponStation == null || !a.weaponStations.Contains(a.weaponManager.currentWeaponStation)) Fail($"the weapon in hand isn't in the list {when}");
        }

        private static void PickOne(Flight f, int number) { for (int i = 0; i < 40 && !f.PickName.StartsWith(number + " "); i++) f.PickNext(); }

        /// <summary>
        /// What many fly with: only the drop bays loaded, or a single pod under one wing. Out, home as another class and out again, until all
        /// reloads are used up.
        /// </summary>
        private IEnumerator FewTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            foreach (bool bays in new[] { true, false })
            {
                var loadout = Loadout(sets, full: true);
                for (int i = 0; i < sets.Length; i++)
                    if (StealthPods.Is(sets[i]) ? bays || !sets[i].name.StartsWith("Left Wingtip") : sets[i].name == "Rear Drop Bays" && !bays) loadout.mounts[i] = NuclearOption.SavedMission.Loadout.Mount.Empty;
                Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
                Line(bays ? "Only the drop bays loaded:" : "A single pod under the left wing:");
                yield return Airborne(def, hq, home, loadout, 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
                if (f == null) { Fail("nothing was launched"); yield break; }
                var deck = a.GetComponent<Deck>();
                var cams = SceneSingleton<CameraStateManager>.i;
                cams.SetFollowingUnit(a); cams.SwitchState(cams.cockpitState);
                _player!.AddAllocation(100f);
                Deck.TestReload = 12f;
                int each = bays ? 2 : 1, stock = deck.Supplies, launched = drones.Count;
                if (launched != each || stock != (bays ? 4 : 1)) Fail($"{launched} launched, {stock} reloads: not what was loaded");
                var kinds = new[] { Hammerheads.Swarm, Hammerheads.Guardian, Hammerheads.Interceptor };
                Time.timeScale = 3f;
                yield return new WaitForSeconds(10f);
                for (int round = 0; round < 4; round++)
                {
                    string kind = kinds[round % kinds.Length], said = f.Give(Order.Home, kind).Replace('\n', ';');
                    if (said.Contains("no place left aboard")) { Line($"  {said}"); if (bays || deck.Bays.Any(b => b.Usable)) Fail("they aren't taken back though there is room"); break; }
                    float t0 = Time.time; int before = deck.Recovered;
                    while (Time.time - t0 < 240f && (f.Out.Count > 0 || deck.Bays.Any(b => b.Loading && !float.IsInfinity(b.ReadyAt)))) yield return new WaitForFixedUpdate();
                    var ready = deck.Bays.Where(b => b.Usable && b.Loaded).ToList();
                    Line($"  {said}; {Time.time - t0:0} s later {deck.Recovered - before} aboard, ready: {(ready.Count == 0 ? "none" : string.Join(", ", ready.Select(b => $"{b.Number} {Hammerheads.ShortName(b.Kind)} in {b.Name} {b.Id}")))}; {deck.Supplies} reloads left; damage {a.partDamageTracker.GetDetachedRatio():P0}");
                    if (deck.Recovered - before != each) { Fail($"only {deck.Recovered - before} of {each} came home"); break; }
                    if (ready.Any(b => b.Kind != kind)) Fail($"told to become {Hammerheads.ShortName(kind)}, it is something else");
                    if (ready.Count == 0) break;
                    drones.Clear();
                    yield return Out(a, drones);
                    launched += drones.Count;
                    Time.timeScale = 3f;
                    yield return new WaitForSeconds(9f);
                    if (drones.Count != ready.Count || f.Out.Count != ready.Count) Fail($"{ready.Count} were ready, {drones.Count} went, {f.Out.Count} are on the list");
                }
                Time.timeScale = 1f;
                yield return new WaitForSecondsRealtime(0.5f);
                Line($"  {launched} sorties in all, {deck.Recovered} came home, {deck.Supplies} reloads left; the list:\n{StatusPanel.Shown}");
                if (launched != (bays ? 6 : 2) || deck.Supplies != 0) Fail(bays ? "from the two bays there should be six sorties" : "from one pod there should be two sorties");
                Deck.TestReload = 0f;
                Release();
                yield return new WaitForSeconds(1f);
            }
        }

        private IEnumerator RefitTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a);
            cams.SwitchState(cams.cockpitState);
            var deck = a.GetComponent<Deck>();
            Deck.TestReload = 25f;
            var others = a.weaponStations.Where(s => !s.Weapons.Any(w => w is MountedUnit)).ToDictionary(s => s, s => (int)s.Number);
            Sound(a, deck, others, "with all of them out");
            // a mission without jammers
            string jam = Hammerheads.All.First(m => m.jsonKey == Hammerheads.Jammer).name;
            hq.restrictedWeapons.Add(jam);
            Line($"  a class the mission forbids: {f.Give(Order.Home, Hammerheads.Jammer)}; offered: {string.Join(", ", Deck.Offered(a).Select(Hammerheads.ShortName))}");
            if (f.Out.Any(d => d.Homeward) || Deck.Offered(a).Contains(Hammerheads.Jammer)) Fail("a forbidden class was offered");
            hq.restrictedWeapons.Remove(jam);
            // each one something else; the fifth stays what it is, the sixth hears of it only while it is being rearmed
            var kinds = new[] { Hammerheads.Hunter, Hammerheads.Strike, Hammerheads.Jammer, Hammerheads.Gunfighter, "", Hammerheads.Guardian };
            var goal = new Dictionary<int, string>();
            float money = _player!.Allocation, price = 0f;
            float Cost(string k) => Hammerheads.All.First(m => m.jsonKey == k).info.costPerRound;
            var list = f.Out.OrderBy(d => d.Number).ToList();
            Line($"  before: {string.Join(", ", list.Select(d => $"{d.Number} {d.Name}"))}; money {money:0.0}");
            for (int i = 0; i < list.Count; i++)
            {
                goal[list[i].Number] = kinds[i] == "" ? list[i].Kind : kinds[i];
                price += Cost(goal[list[i].Number]) - Cost(list[i].Kind);
                PickOne(f, list[i].Number);
                Line("  " + f.Give(Order.Home, i == 5 ? "" : kinds[i]));
            }
            int late = list[5].Number; bool told = false, seen = false, pictured = false;
            for (float t0 = Time.time, next = 0f; Time.time - t0 < 330f && (deck.Recovered < InAll || deck.Bays.Any(b => !b.Loaded));)
            {
                if (!told && f.InWork.Any(w => w.number == late)) { told = true; yield return null; PickOne(f, late); Line($"  {Time.time - t0:0} s: \"{f.PickName}\" is aboard; {f.Give(Order.Home, kinds[5])}"); f.Pick = 0; PickOne(f, late); Line("  an order it can't follow there: " + f.Give(Order.Escort)); }
                if (told && StatusPanel.Shown.Contains("> GUARDIAN") && StatusPanel.Shown.Contains("REARMING")) { seen = true; if (!pictured && f.InWork.Count() > 2) { pictured = true; Line("The list on the screen:\n" + StatusPanel.Shown); yield return Screen("refit list"); } }
                if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {List(f)} | being rearmed: {string.Join(", ", f.InWork.Select(w => $"{w.number} {Hammerheads.ShortName(w.kind)} > {Hammerheads.ShortName(w.next == "" ? w.kind : w.next)} {w.left:0} s"))}"); }
                yield return new WaitForSeconds(0.25f);
            }
            Line($"  all aboard: {string.Join(", ", deck.Bays.OrderBy(b => b.Number).Select(b => $"{b.Number} {Hammerheads.ShortName(b.Kind)} in {b.Name} {b.Id}"))}; money {_player.Allocation:0.0}, {_player.Allocation - money:+0.0;-0.0;0} (expected {-price:+0.0;-0.0;0})");
            Sound(a, deck, others, "after the change");
            if (!told || !seen) Fail("the one told while it was rearmed isn't shown so on the list");
            if (deck.Bays.Any(b => !b.Loaded)) Fail("not all are ready again");
            foreach (var g in goal) if (deck.Bays.FirstOrDefault(b => b.Number == g.Key)?.Kind != g.Value) Fail($"{g.Key} should be a {Hammerheads.ShortName(g.Value)}");
            if (Mathf.Abs(_player.Allocation - money + price) > 0.05f) Fail("the price of the change isn't right");
            // the HUD's own weapon list
            Line($"  weapon in hand: {a.weaponManager.currentWeaponStation?.WeaponInfo.weaponName}");
            // not enough money: it stays what it is
            var outfit = AccessTools.Method(typeof(Deck), "Outfit");
            float had = _player.Allocation;
            _player.AddAllocation(-had);
            int poor = (int)outfit.Invoke(deck, new object[] { Hammerheads.Gunfighter, Hammerheads.Jammer });
            _player.AddAllocation(had - _player.Allocation);
            Line($"  without money: {(Hammerheads.KeyAt(poor & 0xFF) == Hammerheads.Gunfighter ? "stays what it is" : "CHANGES")}");
            if (Hammerheads.KeyAt(poor & 0xFF) != Hammerheads.Gunfighter) Fail("a dearer class without the money for it");
            // and out again: each with its own number, and with its new weapons
            drones.Clear();
            yield return Out(a, drones);
            yield return new WaitForSeconds(2f);
            foreach (var d in f.Out.OrderBy(d => d.Number))
            {
                string has = Carries(d.Craft), should = Carries(d.Kind);
                Line($"  out again: {d.Number} {d.Name} with {has}, {ArmsLeft(d.Craft)}");
                if (!goal.TryGetValue(d.Number, out string g) || g != d.Kind) Fail($"{d.Number} came out as a {d.Name}");
                if (has != should) Fail($"{d.Number} {d.Name} carries {has}, not {should}");
            }
            if (f.Out.Count != InAll) Fail($"{f.Out.Count} of {InAll} came out again");
            Sound(a, deck, others, "after they went out again");
            Deck.TestReload = 0f;
            Release();
        }

        // ---------- somebody joins later ----------

        /// <summary>The host's own Mercator: its drones out and home again, each as something else, some out again so that their pods are gone; then the other one may come.</summary>
        private IEnumerator LateHost(NuclearOption.Networking.Player me, FactionHQ hq, List<Airbase> bases)
        {
            Encyclopedia.Lookup.TryGetValue(Plugin.MercatorKey, out var unit);
            var def = (AircraftDefinition)unit;
            _player = me;
            var sets = def.unitPrefab.GetComponentInChildren<WeaponManager>(true).hardpointSets;
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, bases.FirstOrDefault(x => x.CurrentHQ == hq), Loadout(sets, full: true), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) { Finish(); yield break; }
            var deck = a.GetComponent<Deck>();
            Deck.TestReload = 8f;
            yield return MenuCopy(def, hq, sets, a.transform.position + Vector3.up * 2500f - a.transform.forward * 3000f);
            // (one of them a Guardian: later)
            for (int n = 1; n <= InAll; n++) { PickOne(f, n); Line("  " + f.Give(Order.Home, n == 5 ? Hammerheads.Guardian : Goals[n - 1])); }
            for (float t0 = Time.time; Time.time - t0 < 260f && deck.Bays.Any(b => !b.Loaded);) yield return new WaitForSeconds(1f);
            Line($"  {deck.Recovered} back: {Same(a)}");
            // two groups out again: their pods go
            foreach (var s in a.weaponStations.Where(s => s.WeaponInfo.weaponName.Contains("Swarm") || s.WeaponInfo.weaponName.Contains("Jammer")).ToList()) { s.LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f); s.AccountAmmo(); yield return new WaitForSeconds(5f); }
            yield return new WaitForSeconds(12f);
            Line("SAME before anybody came: " + Same(a));
            NuclearOption.Networking.Player? other = null;
            for (float end = Time.unscaledTime + 200f; other == null && Time.unscaledTime < end;) { yield return new WaitForSecondsRealtime(1f); other = FindObjectsByType<NuclearOption.Networking.Player>(FindObjectsSortMode.None).FirstOrDefault(p => p != me); }
            if (other == null) { Fail("nobody joined"); Close(); yield break; }
            yield return new WaitForSecondsRealtime(8f);
            other.SetFaction(hq, skipPreventJoin: true);
            yield return new WaitForSecondsRealtime(45f);
            Line("SAME with the other one here: " + Same(a) + $" || {f.Out.Count} out: {string.Join(", ", f.Out.OrderBy(d => d.Number).Select(d => $"{d.Number} {d.Name}"))}");
            yield return new WaitForSecondsRealtime(4f);
            // three missiles, one after the other: the host's Guardian goes out by itself, and the other one looks on
            var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Encyclopedia.Lookup.TryGetValue("trainer", out var from);
            for (int k = 0; k < 3; k++)
            {
                var way = Quaternion.Euler(0f, 25f * (k - 1), 0f) * Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
                var owner = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, ((AircraftDefinition)from).unitPrefab, new Loadout(), 0.6f, default, (a.transform.position + way * 26000f + Vector3.up * 2000f).ToGlobalPosition(), Quaternion.LookRotation(a.transform.right, Vector3.up), a.transform.right * 200f, null!, foe, "Self-test shooter", 1f, 0.5f);
                foe.RpcUpdateTrackingInfo(a.persistentID);
                var at = a.transform.position + way * 13000f + Vector3.up * 600f;
                var m = NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup["AAM2"], at, Quaternion.LookRotation(a.transform.position - at, Vector3.up), (a.transform.position - at).normalized * 350f, a, owner);
                for (float t0 = Time.time, told = 0f; Time.time - t0 < 30f && m != null && !m.disabled;)
                {
                    if (Time.time > told) { told = Time.time + 1f; foe.RpcUpdateTrackingInfo(a.persistentID); }
                    if (Vector3.Distance(m.transform.position, a.transform.position) < 120f) { Away(m); break; }
                    yield return new WaitForFixedUpdate();
                }
                yield return new WaitForSeconds(2f);
                if (owner != null) { foreach (var part in owner.partLookup) if (part != null) Destroy(part.gameObject); Destroy(owner.gameObject); }
            }
            Line($"  three missiles: {f.Out.Count(d => d.Kind == Hammerheads.Guardian)} Guardian out, {f.Shield.Stopped} shot down by laser");
            yield return new WaitForSecondsRealtime(20f);
            Close();
        }

        /// <summary>The one who comes later: how the host's Mercator looks from here, after a while.</summary>
        private IEnumerator LateJoin()
        {
            Aircraft? a = null;
            for (float end = Time.unscaledTime + 60f; a == null && Time.unscaledTime < end;) { yield return new WaitForSecondsRealtime(0.5f); a = UnitRegistry.allAircraft.FirstOrDefault(x => x != null && x.definition.jsonKey == Plugin.MercatorKey && x.GetComponent<Deck>() is Deck d && d.Bays.Count > 0); }
            if (a == null) { Fail("the host's Mercator isn't here"); Close(); yield break; }
            Line("  as it is here at first: " + Same(a));
            yield return new WaitForSecondsRealtime(35f);
            var f = Flight.Of(a);
            Line("SAME with the other one here: " + Same(a) + $" || {f?.Out.Count} out: {(f == null ? "" : string.Join(", ", f.Out.OrderBy(d => d.Number).Select(d => $"{d.Number} {d.Name}")))}");
            yield return Still("late from behind", a.transform, new Vector3(-38f, 6f, -48f), new Vector3(0f, 0f, -5f), 55f);
            Line($"  drones in the host's livery here: {DronePaint.Painted}");
            if (f == null || f.Out.Count == 0) Fail("the one who joined later isn't told about the host's drones");
            else if (DronePaint.Painted < f.Out.Count) Fail("the one who joined later doesn't see the drones in their livery");
            float beams = 0f, unfolded = 0f; bool shown = false;
            for (float t0 = Time.time; Time.time - t0 < 130f && !(beams > 0.2f && Time.time - t0 > 100f);)
            {
                var lasers = f == null ? new List<LaserBall>() : f.Out.SelectMany(d => d.Lasers).Where(l => l != null).ToList();
                if (lasers.Count > 0 && lasers.All(l => l.Out >= 1f)) unfolded += Time.deltaTime;
                var by = lasers.FirstOrDefault(l => l.Firing);
                if (by != null)
                {
                    beams += Time.deltaTime;
                    if (!shown && by.Laser.GetTarget() is Unit u) { shown = true; var c = by.Craft.transform; var aim = (u.transform.position - c.position).normalized; yield return Snap("late laser", c.position - aim * 14f + Vector3.Cross(Vector3.up, aim) * 7f + Vector3.up * 3f, c.position + aim * 30f, 60f); }
                }
                yield return null;
            }
            Line($"  the host's Guardian from here: turrets out for {unfolded:0} s, beams seen for {beams:0.0} s; {(f == null ? "" : List(f))}");
            if (unfolded < 3f || beams < 0.2f) Fail("the host's Guardian isn't seen firing here");
            Close();
        }

        private static string ArmsLeft(Aircraft d) { var (arms, _, fuel) = Arms(d); return $"{arms} ({fuel:0}% fuel)"; }
    }
}
