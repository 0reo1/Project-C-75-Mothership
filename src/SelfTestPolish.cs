// The self-test's part "polish": small things a pilot notices. Who an order is for after one that came to nothing; a drone that is lost, with its name and its row; what a
// base does with the drones aboard, and what it costs; kills that count for the pilot; the drones of a lost Mercator; the list and the messages over the map; the loadout menu's figures.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private IEnumerator PolishTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            string long_ = "Hammerhead 3 (STRIKE) lost to Größe Ünit – 12 \u2192 end";
            if (Flight.Unpack(Flight.Pack(long_)) != long_ || Flight.Unpack(new[] { 1, 99, 0 }) != "") Fail("a report to a guest doesn't arrive as it was sent");
            var said = new List<string>();
            void Heard_(System.Text.StringBuilder s) { foreach (string l in s.ToString().Split('\n')) if (l != "" && !said.Contains(l)) said.Add(l); }
            AircraftActionsReport.onTextChanged += Heard_;
            bool Told(string part) => said.Any(s => s.Contains(part));
            void Need(string part, string what) { Line($"  {what}: {said.LastOrDefault(s => s.Contains(part)) ?? "NOT SAID"}"); if (!Told(part)) Fail($"{what}: not said"); }

            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            _player!.AddAllocation(500f);
            f.Give(Order.Escort);

            // the choice outlives an order that came to nothing
            a.weaponManager.ClearTargetList();
            var two = f.Out.OrderBy(d => d.Number).Take(2).ToList();
            f.Pick = 0; foreach (var d in two) { f.Toggle(d.Number); yield return new WaitForSecondsRealtime(0.3f); }
            string none = f.Give(Order.Attack);
            bool kept = f.Out.Count(f.Picked) == 2 && two.All(f.Picked);
            string hold = f.Give(Order.Hold);
            Line($"  two picked: \"{none}\", still picked: {kept}; then \"{hold}\": {f.Out.Count(d => d.Standing == Order.Hold)} hold, picked now: {f.PickName}");
            if (!kept || f.Out.Count(d => d.Standing == Order.Hold) != 2 || f.Pick != 0) Fail("the choice of drones doesn't outlive an order that came to nothing, or outlives one that did");
            f.Give(Order.Escort);

            // what one destroys is its pilot's
            var trucks = Trucks(a, enemy, 1, out _, 0f);
            float score = _player.PlayerScore, money = _player.Allocation;
            if (trucks.Count > 0) { trucks[0].RecordDamage(drones[0].persistentID, 100f); trucks[0].ReportKilled(KillCause.None); yield return new WaitForSeconds(1.5f); }
            Line($"  a kill by a drone: score {score:0.00} > {_player.PlayerScore:0.00}, money {money:0.00} > {_player.Allocation:0.00}, on the list {f.Score}");
            if (_player.PlayerScore <= score || _player.Allocation <= money || f.Score != 1) Fail("a drone's kill earns its pilot nothing");

            // one is shot down
            var victim = f.Out.OrderBy(d => d.Number).Last();
            int gone = victim.Number;
            victim.Craft.RecordDamage(enemy.factionUnits.Select(id => UnitRegistry.TryGetUnit(id, out var u) && u != null && !u.disabled ? u.persistentID : default).First(id => !id.Equals(default(PersistentID))), 100f);
            f.Pick = 0; f.Toggle(gone);
            victim.Craft.NetworkunitState = Unit.UnitState.Destroyed; victim.Craft.Networkdisabled = true;
            yield return new WaitForSeconds(0.6f);
            Need($"Hammerhead {gone} (", "one shot down");
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a); cams.SwitchState(cams.cockpitState);
            yield return new WaitForSeconds(0.6f);
            Line("The list with it:\n" + StatusPanel.Shown);
            if (!StatusPanel.Shown.Contains("LOST")) Fail("a lost drone isn't on the list");
            string left = f.Give(Order.Hold);
            Line($"  an order for that one: \"{left}\"; {f.Out.Count(d => d.Standing == Order.Hold)} hold");
            if (f.Out.Any(d => d.Standing == Order.Hold)) Fail("an order for a lost drone went to the others");

            // over the map
            SceneSingleton<DynamicMap>.i.Maximize();
            yield return new WaitForSecondsRealtime(1f);
            f.Report("Hammerhead 1: a first message"); f.Report("Hammerhead 2: another one, somewhat longer than the first");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Full_("polish_map");
            Line($"  over the map: {StatusPanel.Drawn}; said: {Wheel.Said.Replace('\n', '/')}\n{StatusPanel.Shown}");
            if (!StatusPanel.Drawn.StartsWith("beside the map") || !Wheel.Said.Contains("first message") || !Wheel.Said.Contains("another one")) Fail("no list or no messages over the map");
            SceneSingleton<DynamicMap>.i.Minimize();
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Full_("polish_cockpit");
            if (Wheel.Said != "") Fail("the messages are there twice once the map is shut: " + Wheel.Said);
            if (!StatusPanel.Drawn.StartsWith("in the new HUD")) Fail("the list isn't back in the HUD: " + StatusPanel.Drawn);

            // home, and a base: those aboard cost nothing
            Deck.TestReload = 400f;
            var deck = a.GetComponent<Deck>();
            foreach (var d in f.Out.ToList()) d.Next = "";
            // two of them have been hit
            var hit = f.Out.Take(2).Select(d => d.Number).ToList(); var home_ = new List<int>(); var scars = new HashSet<int>();
            foreach (var d in f.Out.Take(2)) foreach (var p in d.Craft.partLookup.Where(p => p != null && p.name.ToLower().Contains("wing"))) p.ApplyDamage(35f, 0f, 0f, 0f);
            RunDown.Last = 0; int ran = 0;
            Line("Home: " + f.Give(Order.Home));
            Time.timeScale = 2.5f;
            for (float t0 = Time.time; Time.time - t0 < 260f && (deck.Bays.Count(b => b.Loading) + deck.Hold.Count < 3 || hit.Any(n => !home_.Contains(n) && f.Out.Any(d => d.Number == n))) && !a.disabled;)
            {
                ran = Mathf.Max(ran, RunDown.Last);
                foreach (var b in deck.Bays)
                    if (b.Loading && b.Number > 0)
                    {
                        if (!home_.Contains(b.Number)) home_.Add(b.Number);
                        if (b.Unit.GetComponentsInChildren<MeshRenderer>(true).Any(r => r.HasPropertyBlock() && r.sharedMaterial != null && r.sharedMaterial.name.StartsWith(DronePaint.Skin))) scars.Add(b.Number);
                    }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Line($"  taken aboard: engine sounds running down {ran}, came home in the order {string.Join(" ", home_)}; hit: {string.Join(" ", hit)}, with holes aboard: {string.Join(" ", scars)}");
            if (ran == 0 || !hit.Any(home_.Contains) || hit.Any(n => home_.Contains(n) && !scars.Contains(n)) || scars.Any(n => !hit.Contains(n))) Fail("an engine stops dead at the clamp, or the marks of a hit are gone");
            Need(" returning", "turning for home"); Need(" on approach", "on approach"); Need("rearming", "aboard");
            yield return new WaitForSeconds(12f);
            int aboard = deck.Bays.Count(b => b.Loading), held = deck.Hold.Count;
            foreach (var d in f.Out.ToList()) { d.Craft.NetworkunitState = Unit.UnitState.Returned; }                   // the rest have landed at a base, let us say
            float before = _player.Allocation, worth = f.Out.Sum(d => Hammerheads.Price(d.Kind)); int landed = f.Out.Count;
            foreach (var d in f.Out.ToList()) d.Craft.Networkdisabled = true;
            yield return new WaitForSeconds(0.5f);
            Line($"  {landed} landed at a base: {_player.Allocation - before:+0.0;-0.0} for {worth:0.0}");
            if (Mathf.Abs(_player.Allocation - before - worth) > 0.05f) Fail("what lands at a base isn't paid back");
            if (landed > 0) Need("landed at a base", "one that landed");
            var wish = deck.Bays.FirstOrDefault(b => b.Loading && b.Number > 0);
            if (wish != null) deck.Wish(wish.Number, Hammerheads.Decoy);
            float change = wish != null ? Hammerheads.Price(Hammerheads.Decoy) - Hammerheads.Price(wish.Came) : 0f;
            var places = deck.Bays.Where(b => b.Unit != null && b.Unit.ammo <= 0 && !b.Loading).Select(b => Hammerheads.Price(b.Kind)).ToList();
            var arms = deck.Bays.Where(b => b.Arm.Out).ToList();
            var base_ = FindObjectsByType<Rearmer>(FindObjectsSortMode.None).FirstOrDefault(x => x != null && x.GetComponentInParent<Unit>() is Unit u && u.NetworkHQ == hq);
            before = _player.Allocation;
            if (base_ == null) Fail("no base to rearm at");
            else
            {
                base_.ProcessRearmRequest(a, out _);
                yield return new WaitForSeconds(1.5f);
                float paid = before - _player.Allocation;
                Line($"  at the base: {aboard} aboard being rearmed, {held} in the hold, {places.Count} places empty, {arms.Count} arms out; paid {paid:0.0}, the empty places are worth {places.Sum():0.0}, the change of class {change:0.0}; loaded {deck.Bays.Count(b => b.Loaded)} of {deck.Bays.Count}, reloads {deck.Supplies}; {(wish != null ? $"wished for a Decoy: {Hammerheads.ShortName(wish.Kind)}" : "")}");
                if (paid > places.Sum() + change + 1.5f) Fail("the base sold its pilot the drones that were aboard");
                if (aboard == 0) Fail("nobody was aboard for the base");
                if (deck.Bays.Any(b => !b.Loaded || b.Loading) || deck.Supplies != Reloads || deck.Bays.Any(b => b.Unit.GetComponentsInChildren<MeshRenderer>(true).Any(r => r.HasPropertyBlock()))) Fail("a base's rearming didn't bring everything back");
                if (wish != null && wish.Kind != Hammerheads.Decoy) Fail("the class asked for is forgotten at a base");
                Need("made ready by the base", "at the base");
            }
            Deck.TestReload = 0f;
            AircraftActionsReport.onTextChanged -= Heard_;

            // the menu's figures
            var menu = Resources.FindObjectsOfTypeAll<AircraftSelectionMenu>().FirstOrDefault();
            if (menu == null) Line("  no loadout menu to look at");
            else
                foreach (var m in Hammerheads.All.Append(StealthPods.Mounts.First(x => x.jsonKey.StartsWith(Hammerheads.Ships))))
                {
                    string error = "";
                    try { menu.DisplayInfo(m); } catch (System.Exception e) { error = e.GetType().Name + ": " + e.Message; }
                    string T(string n) => (AccessTools.Field(typeof(AircraftSelectionMenu), n).GetValue(menu) as TMPro.TMP_Text)?.text ?? "-";
                    Line($"  {m.jsonKey}: {T("weaponSeeker")} | {T("weaponRange")} | {T("weaponAP")} | {T("weaponHE")} | {T("weaponRCS")} | {T("weaponCost")} {error}");
                    if (error == "" && (T("weaponSeeker") != "Drone" || !T("weaponCost").Contains("$"))) Fail("the loadout menu's figures are the old ones");
                }
            Release();
        }

        /// <summary>Pods let go low over the ground: a bang, the crack as they come apart, dust and a thud down there.</summary>
        private IEnumerator Pieces(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft? a = null;
            Release();
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => a = x, new Vector3(0f, -1450f, 0f));
            if (a == null) { Fail("no Mercator for the pods"); yield break; }
            Hold(a); TestPilot.Take(a).Speed = 150f;
            yield return new WaitForSeconds(3f);
            var heard = new List<string>();
            void Hears(string what, bool has) => heard.Add(has ? what : what + " (SILENT)");
            BaySound.Heard += Hears;
            var pods = a.GetComponent<Deck>().Bays.Where(b => b.Pod != null).Select(b => b.Pod!).ToList();
            var wing = pods[1].On!;
            float whole = wing.hitPoints;
            var hull = pods[1].Drone.GetComponent<IDamageable>();
            hull.TakeDamage(0f, 500f, 1f, 0f, 0f, PersistentID.None);
            float blown = wing.hitPoints;
            for (int i = 0; i < 5; i++) hull.TakeDamage(60f, 0f, 1f, 0f, 0f, PersistentID.None);
            Line($"  a pod is hit: {wing.name} {whole:0.0}, after a blast {blown:0.0}, after five shells {wing.hitPoints:0.0}");
            if (blown != whole || wing.hitPoints >= whole) Fail("a pod shrugs off what hits it, or counts a blast twice");
            pods[0].LetGo(quiet: true);
            yield return null;
            int quiet = heard.Count;
            foreach (var p in pods.Skip(1)) p.LetGo();
            yield return new WaitForSeconds(1f);
            var piece = FindObjectsByType<PodPiece>(FindObjectsSortMode.None);
            Line($"  {pods.Count} pods let go at {a.radarAlt:0} m: {piece.Length} pieces; heard for the quiet one {quiet}, then {string.Join(", ", heard)}");
            for (float t0 = Time.time; Time.time - t0 < 30f && !heard.Any(h => h.StartsWith("lands"));) yield return null;
            var low = piece.Where(p => p != null).OrderBy(p => p.transform.position.y).FirstOrDefault();
            yield return new WaitForSeconds(0.25f);
            if (low != null) yield return Snap("piece_down", low.transform.position + new Vector3(18f, 7f, 14f), low.transform.position, 40f);
            yield return new WaitForSeconds(5f);
            BaySound.Heard -= Hears;
            Line($"  afterwards: {string.Join(", ", heard.GroupBy(h => h).Select(g => $"{g.Count()}x {g.Key}"))}; {piece.Count(p => p != null)} pieces there");
            if (quiet != 0 || heard.Count(h => h == "pod") != pods.Count - 1 || !heard.Contains("apart") || !heard.Contains("lands")) Fail("the pods don't sound as they should");
            Release();
        }

        /// <summary>A Mercator is lost, and its pilot comes back in another one.</summary>
        private IEnumerator SecondMercator(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            f.Give(Order.Escort);
            yield return new WaitForSeconds(3f);
            var old = f.Out.Select(d => d.Craft).ToList();
            foreach (var pilot in a.pilots) if (pilot != null) pilot.SwitchState(null);
            SceneSingleton<CameraStateManager>.i.SetFollowingUnit(old[0]);
            _held.Clear();                                                      // (not Release: that takes the drones away, too)
            a.NetworkunitState = Unit.UnitState.Destroyed; a.Networkdisabled = true;
            yield return new WaitForSeconds(4f);
            Aircraft? b = null;
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => b = x, new Vector3(0f, 1500f, 0f));
            if (b == null) { Fail("no second Mercator"); yield break; }
            Hold(b); TestPilot.Take(b).Speed = 170f;
            yield return new WaitForSeconds(8f);
            var g = Flight.Of(b);
            Line($"  a new Mercator: of {old.Count} drones, {old.Count(o => o != null && !o.disabled)} alive, {g?.Out.Count} on its list: {(g != null ? List(g) : "")}");
            if (g == null || g.Out.Count == 0 || g.Out.Count != old.Count(o => o != null && !o.disabled)) { Fail("the drones of the lost Mercator aren't on the new one's list"); Release(); yield break; }
            string said = g.Give(Order.Escort);
            yield return new WaitForSeconds(20f);
            Line($"  \"{said}\": {string.Join(", ", g.Out.Select(d => $"{d.Number} {d.Craft.pilots[0].currentState?.GetType().Name}"))}");
            if (g.Out.Any(d => !(d.Craft.pilots[0].currentState is EscortPilot))) Fail("they don't obey the new Mercator");
            Release();
        }

        private IEnumerator Full_(string name)
        {
            yield return new WaitForEndOfFrame();
            var seen = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), seen.EncodeToPNG());
            Destroy(seen);
        }
    }
}
