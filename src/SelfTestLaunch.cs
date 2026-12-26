// The self-test's parts "launchall" and "hints".
//   * launchall: "Launch all" from the wheel: all that stand ready go one after the other, by their numbers; an order reaches those that still wait, "come home" keeps them
//     aboard; in a turn they wait, and the pilot is told why; with targets selected they go for those;
//   * hints: drones on their way in, and a Mercator that turns, then pulls: the list and a message say what is wrong and by how much, and stop when it is over.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        /// <summary>The wheel by its key, to where "Launch all" is; what it said there.</summary>
        private IEnumerator WheelLaunch(System.Action<string> then, string? picture = null)
        {
            Wheel.TestHold = true; yield return new WaitForSecondsRealtime(0.3f);
            Wheel.TestPoint = new Vector2(-0.8f, 0f); yield return new WaitForSecondsRealtime(0.4f);
            then(Wheel.Text.Replace('\n', ' '));
            if (picture != null) yield return Screen(picture);
            Wheel.TestHold = false; yield return new WaitForSecondsRealtime(0.15f); Wheel.TestPoint = null;
        }

        private IEnumerator LaunchAllTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Aircraft? a = null;
            Release();
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => a = x, new Vector3(0f, 1500f, 0f));
            if (a == null) { Fail("no Mercator to launch from"); yield break; }
            Hold(a);
            var course = TestPilot.Take(a); course.Speed = 170f;
            yield return Level(3f);
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a); cams.SwitchState(cams.cockpitState);
            yield return new WaitForSeconds(1f);
            var deck = a.GetComponent<Deck>(); var f = Flight.Of(a)!;
            Deck.TestReload = 5f; Deck.HintsSaid.Clear();
            a.weaponManager.ClearTargetList();
            int Aboard() => deck.Bays.Count(b => b.Loaded) + deck.Hold.Count;
            // one in the hold that is to go, and both bays taken by others that aren't: it changes places with one of them
            deck.Hold.Add(new Deck.Stored { Kind = Hammerheads.Strike, Number = 7, Queued = true, SentAt = new List<Unit>() });
            for (float end = Time.time + 40f; Time.time < end && f.Out.Count == 0;) yield return null;
            Line($"  from the hold: {string.Join(", ", f.Out.Select(d => $"{d.Number} {d.Name}"))} out, {Aboard()} aboard");
            if (f.Out.Count != 1 || f.Out[0].Number != 7 || Aboard() != InAll) Fail("one in the hold doesn't get out while both bays are taken");
            foreach (var d in f.Out.ToList()) { d.Craft.NetworkunitState = Unit.UnitState.Returned; d.Craft.Networkdisabled = true; }
            for (float end = Time.time + 30f; Time.time < end && (deck.Hold.Count > 0 || f.Out.Count > 0);) yield return null;
            yield return new WaitForSeconds(9f);
            var planned = deck.Bays.ToDictionary(b => b.Number > 0 ? b.Number : b.Planned, b => b.Kind);
            Line($"  then aboard: {string.Join(", ", planned.OrderBy(p => p.Key).Select(p => $"{p.Key} {Hammerheads.ShortName(p.Value)}"))}");

            // six go by the wheel, by their numbers; the third order comes while some still wait
            string on = "";
            yield return WheelLaunch(s => on = s, "orders wheel launch all");
            yield return new WaitForSeconds(0.4f);
            Line($"  \"{on}\"; the list then:\n{StatusPanel.Shown}");
            if (!on.Contains("Launch all") || !on.Contains("6 ready")) Fail($"the wheel says \"{on}\" for the six that are ready");
            if (StatusPanel.Shown.Split('\n').Count(l => l.Contains("TO BE LAUNCHED")) < 5) Fail("the list doesn't show those that wait to be launched");
            var times = new List<(int number, float at)>(); var least = 999f; string pair = "";
            void Watch()
            {
                foreach (var d in f.Out) if (times.All(t => t.number != d.Number)) times.Add((d.Number, Time.time));
                foreach (var d in f.Out) foreach (var e in f.Out) if (d.Number < e.Number && d.Craft != null && e.Craft != null && Vector3.Distance(d.Craft.transform.position, e.Craft.transform.position) is float far && far < least) (least, pair) = (far, $"{d.Number} and {e.Number}, {Time.timeSinceLevelLoad - e.LaunchedAt:0.0} s after the second was let go");
            }
            // one that waits is told to hold: it goes, and holds
            f.Pick = 0; f.Toggle(4);
            string hold = f.Give(Order.Hold);
            for (float end = Time.time + 30f; Time.time < end && f.Out.Count < 4;) { Watch(); yield return null; }
            string kept = f.Give(Order.Home);
            int out_ = f.Out.Count;
            for (float end = Time.time + 9f; Time.time < end;) { Watch(); yield return null; }
            Line($"  launched: {string.Join(", ", times.Select(t => $"{t.number} at {t.at - times[0].at:0.0} s"))}; nearest to each other {least:0} m ({pair}); \"{hold}\": 4 {f.Out.FirstOrDefault(d => d.Number == 4)?.Standing}; \"{kept.Replace('\n', '/')}\" with {out_} out: {f.Out.Count} out, {Aboard()} aboard, {deck.Queue} waiting");
            if (!times.Select(t => t.number).SequenceEqual(times.Select(t => t.number).OrderBy(n => n)) || f.Out.Any(d => planned[d.Number] != d.Kind)) Fail("they don't go by their numbers, or are others than painted on");
            for (int i = 1; i < times.Count; i++) if (times[i].at - times[i - 1].at < 2f) Fail($"{times[i].number} came {times[i].at - times[i - 1].at:0.0} s after the one before");
            if (least < 9f) Fail($"two of them came within {least:0} m of each other");
            if (f.Out.All(d => d.Number != 4) || f.Out.First(d => d.Number == 4).Standing != Order.Hold) Fail("an order doesn't reach one that waits to be launched");
            // (one that was on its way out that moment may still come, and turns round)
            if (f.Out.Count > 5 || deck.Queue > 0 || f.Out.Any(d => !d.Homeward)) Fail("\"come home\" doesn't keep the others aboard, or one out there didn't hear it");

            // all home, rearmed; then once more, at two trucks, out of a turn
            for (float end = Time.time + 240f; Time.time < end && (f.Out.Count > 0 || deck.Bays.Any(b => b.Loading) || deck.Hold.Any(h => h.ReadyAt > Time.timeSinceLevelLoad));) yield return new WaitForSeconds(0.5f);
            Line($"  back: {Aboard()} aboard, numbers {string.Join(" ", deck.Numbers.OrderBy(n => n))}");
            if (Aboard() != InAll || !deck.Numbers.OrderBy(n => n).SequenceEqual(Enumerable.Range(1, InAll))) Fail("they aren't all aboard again with their numbers");
            var trucks = new List<GroundVehicle>();
            for (float end = Time.time + 90f; Time.time < end && trucks.Count < 2;) { foreach (float way in new[] { 0f, 45f, -45f, 90f, -90f, 180f }) if (trucks.Count < 2) trucks.AddRange(Trucks(a, enemy, 2 - trucks.Count, out _, way)); yield return new WaitForSeconds(1f); }
            if (trucks.Count < 2) { Fail("no room for two trucks on the ground here"); yield break; }
            foreach (var t in trucks) { hq.RpcUpdateTrackingInfo(t.persistentID); a.weaponManager.AddTargetList(t); }
            course.Bank = 45f;
            for (float end = Time.time + 20f; Time.time < end && Deck.NotNow(a) == "";) yield return null;
            yield return new WaitForSeconds(2f);
            string waits = f.LaunchAll();
            yield return new WaitForSeconds(6f);
            int early = f.Out.Count;
            Line($"  in a turn: \"{waits.Replace('\n', '/')}\"; six seconds later {early} out; said: {string.Join(" / ", Deck.HintsSaid)}; the list: {StatusPanel.Shown.Split('\n').Last()}");
            string why = StatusPanel.Shown;                                     // (before the orders that follow)
            yield return Screen("launch waits");
            // an order for one of them changes nothing about why they wait; and called home as another class they stay
            f.Pick = 0; f.Toggle(1); f.Give(Order.Escort); yield return new WaitForSeconds(0.5f);
            bool still = StatusPanel.Shown.Contains("TO LAUNCH THEM LEVEL YOUR WINGS (BANK");
            string stay = f.Give(Order.Home, Hammerheads.Jammer); yield return new WaitForSeconds(0.5f);
            int queue = deck.Queue + deck.Bays.Count(b => b.Duty != null);
            Line($"  one told to escort, the list still says why: {still}; home as a Jammer: \"{stay.Replace('\n', '/')}\", {queue} still to go");
            if (!still || queue > 0 || !stay.Contains("stay aboard")) Fail("orders to those that wait in a turn go wrong");
            f.LaunchAll();
            if (early > 0 || !waits.Contains("as soon as you level your wings (bank") || !waits.Contains($"at {trucks.Count} targets") || !Deck.HintsSaid.Any(h => h.StartsWith("The launch waits: level your wings (bank")) || !why.Contains("TO LAUNCH THEM LEVEL YOUR WINGS (BANK")) Fail("a launch out of a turn isn't held back, or its pilot isn't told why");
            course.Bank = 0f; times.Clear(); least = 999f;
            var aims = new Dictionary<int, string>();
            for (float end = Time.time + 60f; Time.time < end && times.Count < InAll;)
            {
                Watch();
                foreach (var d in f.Out) if (!aims.ContainsKey(d.Number)) { aims[d.Number] = $"{d.Name}: {d.Targets.Count}"; if (d.Kind == Hammerheads.Guardian ? d.Targets.Count > 0 : trucks.Any(t => t != null && !t.disabled && Flight.CanHurt(d, t)) && d.Targets.Count == 0) Fail($"{d.Number} ({d.Name}) goes out with {d.Targets.Count} targets"); }
                yield return null;
            }
            Line($"  level again: {string.Join(", ", times.Select(t => $"{t.number} at {t.at - times[0].at:0.0} s"))}; targets: {string.Join(", ", aims.Select(x => $"{x.Key} {x.Value}"))}; hold {deck.Hold.Count}, aboard {Aboard()}; nearest to each other {least:0} m ({pair})");
            if (least < 9f) Fail($"two of them came within {least:0} m of each other");
            if (times.Count != InAll || Aboard() > 0) Fail($"{times.Count} of {InAll} went when it was level again");
            string none = f.LaunchAll();
            Line($"  with nobody left: \"{none}\"");
            if (!none.StartsWith("No Hammerhead is ready")) Fail("\"Launch all\" with nobody left doesn't say so");
            yield return new WaitForSeconds(5f);
            var hurt = f.Out.Where(d => d.Craft != null && d.Craft.partLookup.Any(p => p != null && (p.IsDetached() || p.hitPoints < 99f))).Select(d => d.Number).ToList();
            if (hurt.Count > 0) Line($"  hurt since: {string.Join(", ", hurt)}");
            if (a.partLookup.Any(p => p != null && p.IsDetached())) Fail("the Mercator lost a part");
            foreach (var t in trucks) if (t != null) Destroy(t.gameObject);
            // one of them is gone from one moment to the next, without being shot down (another mod, somebody's mission): the others still hear what they are told
            if (f.Out.Count > 1)
            {
                int errors = _errors, left = f.Out.Count - 1; var taken = f.Out[0]; var craft = taken.Craft;
                foreach (var p in craft.partLookup.ToList()) if (p != null) Destroy(p.gameObject);
                Destroy(craft.gameObject);
                yield return new WaitForSeconds(1f);
                string told = f.Give(Order.Hold);
                yield return new WaitForSeconds(1.5f);
                Line($"  {taken.Number} taken out of the game: {f.Out.Count} on the list, \"{told.Replace('\n', '/')}\", holding {f.Out.Count(d => d.Standing == Order.Hold)}; errors {_errors - errors}");
                if (f.Out.Count != left || f.Out.Any(d => d.Standing != Order.Hold) || _errors > errors) Fail("one that is gone at once stops the others");
            }
            Deck.TestReload = 0f;
            Release();
        }

        private IEnumerator HintsTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f, (x, y, _) => (a, f) = (x, y));
            if (f == null) yield break;
            var deck = a.GetComponent<Deck>(); var course = TestPilot.Take(a);
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a); cams.SwitchState(cams.cockpitState);
            Deck.TestReload = 5f; Deck.HintsSaid.Clear();
            f.Give(Order.Home);
            // level, and nobody there yet: nothing is said
            for (float end = Time.time + 120f; Time.time < end && !f.Out.Any(d => d.Now == Doing.Approach);) yield return null;
            Line($"  the first on approach, {f.Out.Count} out; said so far: {Deck.HintsSaid.Count}; hint \"{deck.Hint}\"");
            if (Deck.HintsSaid.Count > 0 || deck.Hint != "") Fail("something is said to be wrong while all is right");
            course.Bank = 45f;
            float from = Time.time, seen = -1f, said = -1f;
            for (; Time.time - from < 25f;)
            {
                if (seen < 0f && StatusPanel.Shown.Contains("TO TAKE THEM ABOARD LEVEL YOUR WINGS (BANK ")) seen = Time.time - from;
                if (said < 0f && Deck.HintsSaid.Count > 0) { said = Time.time - from; yield return Screen("hint in the cockpit"); cams.SwitchState(cams.orbitState); yield return new WaitForSecondsRealtime(0.5f); }
                yield return null;
            }
            string wheel = Wheel.Said;
            yield return Screen("hint outside");
            cams.SwitchState(cams.cockpitState);
            yield return new WaitForSecondsRealtime(0.5f);
            Line($"  a turn: on the list after {seen:0.0} s, said after {said:0.0} s, in 25 s: {string.Join(" / ", Deck.HintsSaid)}; the list: {StatusPanel.Shown.Split('\n').Last()}; outside: \"{wheel.Replace('\n', '/')}\"");
            var text = Object.FindFirstObjectByType<StatusPanel>()?.GetComponentInChildren<TMPro.TMP_Text>();
            if (text != null && !text.font.HasCharacter('°', true)) Fail($"the list's letters ({text.font.name}) have no °");
            if (seen < 0f || said < 0f) Fail("in a turn nobody says why the drones don't come aboard");
            if (Deck.HintsSaid.Count > 2) Fail($"{Deck.HintsSaid.Count} messages in 25 s");
            if (!Deck.HintsSaid.All(h => h.Contains("can't come aboard: level your wings (bank "))) Fail("the message isn't about the turn");
            course.Bank = 0f;
            for (float end = Time.time + 20f; Time.time < end && Deck.NotNow(a) != "";) yield return null;
            yield return new WaitForSeconds(2.5f);
            Line($"  level again: \"{deck.Hint}\"");
            if (deck.Hint != "") Fail("it still says so when it is over");
            for (float end = Time.time + 200f; Time.time < end && f.Out.Count > 0;) yield return new WaitForSeconds(0.5f);
            Line($"  {f.Out.Count} still out; said in all: {string.Join(" / ", Deck.HintsSaid)}");
            if (f.Out.Count > 0) Fail($"{f.Out.Count} didn't come aboard");
            // every one of them, from what an aircraft can do here: its own figures, in both kinds of units
            var units = PlayerSettings.unitSystem;
            foreach (var u in new[] { PlayerSettings.UnitSystem.Metric, PlayerSettings.UnitSystem.Imperial }) { PlayerSettings.unitSystem = u; Line($"  {u}: \"{Deck.Snag(a, 2f)}\", \"{Deck.Snag(a)}\""); }
            PlayerSettings.unitSystem = units;
            if (Deck.Snag(a, 2f).what != "ease off the stick" || Deck.Snag(a).what != "") Fail("a hard pull isn't told from level flight");
            Deck.TestReload = 0f;
            Release();
        }
    }
}
