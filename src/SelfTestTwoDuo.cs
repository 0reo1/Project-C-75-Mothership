// The self-test's parts "twohost,duo" and "twojoin,duo": two friends, each with a Mercator of their own, side by side. Twelve drones out,
// twelve home: each to the one it came from, and both screens show the same.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private static bool Duo => Plugin.SelfTestParts.Value.Contains("duo");

        /// <summary>Those in the pods, and two more in the drop bays.</summary>
        private static Loadout Full(HardpointSet[] sets, params string[] kinds)
        {
            var l = Pods(sets, kinds);
            for (int i = 0; i < sets.Length; i++) if (sets[i].name == "Rear Drop Bays") l.mounts[i] = new Loadout.Mount(Hammerheads.All.First(m => m.jsonKey == Hammerheads.A2G));
            return l;
        }

        private IEnumerator DuoHost(Player me, Player other, FactionHQ hq, AircraftDefinition def, HardpointSet[] sets, Airbase? home)
        {
            Aircraft? theirs = null, mine = null;
            _player = me;
            yield return Spawn(def, other, hq, home, Full(sets, Hammerheads.Gunfighter, Hammerheads.Strike, Hammerheads.Guardian, Hammerheads.Swarm), x => theirs = x, new Vector3(0f, 1500f, 0f));
            yield return Spawn(def, me, hq, home, Full(sets, Hammerheads.Scout, Hammerheads.Strike, Hammerheads.Guardian, Hammerheads.Ships), x => mine = x, new Vector3(900f, 1500f, 0f));
            if (theirs == null || mine == null) { Fail("no two Mercators"); Finish(); yield break; }
            Hold(mine);
            TestPilot.Take(mine).Speed = 170f;
            CloseJoinMenu(hq);
            var both = new[] { mine, theirs };
            Deck.TestReload = 10f;
            yield return new WaitForSeconds(8f);
            Line($"Mine: {Same(mine)}");
            Line($"Theirs: {Same(theirs)}");
            int aboard = InAll, their = InAll;                                  // (the other one may have launched some by now)
            foreach (var bay in mine.GetComponent<Deck>().Bays.Where(b => b.Loaded).ToList())
            {
                mine.weaponStations.First(s => s.Weapons.Contains(bay.Unit)).LaunchMount(mine, null, mine.GlobalPosition() + mine.transform.forward * 50000f);
                yield return new WaitForSeconds(3f);
            }
            Flight f = Flight.Of(mine)!, g = Flight.Make(theirs);
            for (float end = Time.time + 90f; (f.Out.Count < aboard || g.Out.Count < their) && Time.time < end;) yield return new WaitForSeconds(0.5f);
            Line($"  out: mine {f.Out.Count} of {aboard}: {List(f)}");
            Line($"  out: theirs {g.Out.Count} of {their}: {List(g)}");
            if (f.Out.Count != aboard || g.Out.Count != their) Fail("not all are out, or on the wrong list");
            var whose = f.Out.ToDictionary(d => d.Craft, d => mine).Concat(g.Out.ToDictionary(d => d.Craft, d => theirs)).ToDictionary(k => k.Key, k => k.Value);
            Line("  " + f.Give(Order.Escort));
            yield return new WaitForSeconds(25f);
            Line($"  beside them: mine {string.Join(", ", f.Out.Select(d => $"{Vector3.Distance(d.Craft.transform.position, mine.transform.position):0} m"))}; theirs {string.Join(", ", g.Out.Select(d => $"{Vector3.Distance(d.Craft.transform.position, theirs.transform.position):0} m"))}");
            Line("  " + f.Give(Order.Home));
            var strangers = new HashSet<string>();
            float t0 = Time.time, next = 30f;
            Deck a = mine.GetComponent<Deck>(), b_ = theirs.GetComponent<Deck>();
            while (Time.time - t0 < 420f && (f.Out.Count > 0 || g.Out.Count > 0 || both.Any(m => m.GetComponent<Deck>().Bays.Any(b => b.Usable && !b.Loaded))))
            {
                foreach (var m in both) foreach (var c in m.GetComponent<Deck>().Coming) if (c.Drone != null && whose.TryGetValue(c.Drone, out var hers) && hers != m) strangers.Add($"{c.Drone.persistentID}");
                if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: mine {a.Recovered} back, {List(f)} | theirs {b_.Recovered} back, {List(g)}"); }
                yield return new WaitForSeconds(0.25f);
            }
            Line($"  after {Time.time - t0:0} s: mine {a.Recovered} of {aboard} back, theirs {b_.Recovered} of {their}; at the wrong one: {strangers.Count}");
            if (a.Recovered != aboard || b_.Recovered != their) Fail("not every drone came home to its own Mercator");
            if (strangers.Count > 0) Fail("drones headed for the other player's Mercator");
            yield return new WaitForSeconds(6f);
            Line("SAME the host's: " + Same(mine));
            Line("SAME the other's: " + Same(theirs));
            yield return new WaitForSecondsRealtime(12f);
            Close();
        }

        private IEnumerator DuoJoin(Aircraft a, Deck deck)
        {
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            yield return new WaitForSeconds(6f);
            var f = Flight.Of(a);
            Aircraft? hosts = UnitRegistry.allAircraft.FirstOrDefault(x => x != null && x != a && x.definition.jsonKey == Plugin.MercatorKey);
            if (f == null || hosts == null) { Fail("no list, or the host's Mercator isn't here"); Finish(); yield break; }
            Line($"  {f.Out.Count} on my list: {Said(f)}");
            Line("  " + f.Give(Order.Escort));
            yield return new WaitForSeconds(22f);
            yield return Still("two motherships", a.transform, new Vector3(-420f, 90f, -260f), new Vector3(420f, 0f, 60f), 55f);
            yield return Screen("duo list");
            Line("  " + f.Give(Order.Home));
            var other = hosts.GetComponent<Deck>();
            for (float t0 = Time.time, next = 30f; Time.time - t0 < 420f && (f.Out.Count > 0 || deck.Bays.Any(b => b.Usable && !b.Loaded) || other.Bays.Any(b => b.Usable && !b.Loaded));)
            {
                if (Time.time - t0 > next) { next += 30f; Line($"    {Time.time - t0:0} s: {Said(f)}; {deck.Bays.Count(b => b.Loaded)} ready"); }
                yield return new WaitForSeconds(0.25f);
            }
            yield return new WaitForSeconds(6f);
            Line("SAME the host's: " + Same(hosts));
            Line("SAME the other's: " + Same(a));
            if (deck.Bays.Any(b => b.Usable && !b.Loaded) || f.Out.Count > 0) Fail("mine aren't all back");
            yield return new WaitForSecondsRealtime(15f);
            Close();
        }
    }
}
