// The self-test's parts "decoys" and "apart": nobody sees several C-75s on top of each other.
//   * decoys: four Decoys at once each find a place far enough from the others for their disguise; sent to one place on the map they don't
//     circle there as a heap of C-75s; near another Mercator, and when their own is lost, they are Hammerheads again.
//   * apart: two of the computer's motherships that reach the same circle together drift apart.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private IEnumerator DecoysTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Pods(sets, Hammerheads.Decoy, Hammerheads.Decoy, Hammerheads.Decoy, Hammerheads.Decoy), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            if (drones.Count != 4) Fail($"{drones.Count} Decoys out");
            var mercators = new List<Aircraft> { a };
            float toMercator = float.MaxValue, toOther = float.MaxValue;
            float Far(Aircraft x, Aircraft y) => Vector3.Distance(x.transform.position, y.transform.position);
            List<Aircraft> Worn() => drones.Where(d => d != null && !d.disabled && Disguise.Wears(d)).ToList();
            // (each is asked about four times a second: a little nearer than the rule says is that)
            void Watch()
            {
                var worn = Worn();
                foreach (var d in worn)
                {
                    if (Mathf.Abs(d.RCS - def.radarSize) > 0.5f) Fail($"in disguise with a radar signature of {d.RCS:0.###}");
                    foreach (var m in mercators) if (m != null && !m.disabled) toMercator = Mathf.Min(toMercator, Far(d, m));
                    foreach (var o in worn) if (o != d) toOther = Mathf.Min(toOther, Far(d, o));
                }
            }
            string Say() => string.Join("; ", drones.Select(d => d == null || d.disabled ? "gone" : $"{(Disguise.Wears(d) ? "C-75" : "plain")} {(a != null ? Far(d, a) / 1000f : 0f):0.0} km"));
            void Near(string when)
            {
                Line($"  {when}: {Say()}; nearest in disguise: {(toMercator < 1e6f ? toMercator / 1000f : -1f):0.00} km to a Mercator, {(toOther < 1e6f ? toOther / 1000f : -1f):0.00} km to another");
                if (toMercator < 2300f || toOther < 850f) Fail($"{when}: C-75s on top of each other");
                (toMercator, toOther) = (float.MaxValue, float.MaxValue);
            }
            Time.timeScale = 2.5f;
            float t0 = Time.time;
            while (Time.time - t0 < 260f && Worn().Count < 4) { Watch(); yield return new WaitForSeconds(0.1f); }
            Line($"  all four in disguise: {(Worn().Count == 4 ? $"after {Time.time - t0:0} s" : "NO")}");
            if (Worn().Count < 4) Fail("not every Decoy puts its disguise on");
            for (float t1 = Time.time; Time.time - t1 < 60f;) { Watch(); yield return new WaitForSeconds(0.1f); }
            if (Worn().Count < 4) Fail("they don't keep it on in their places");
            Near("out in front");

            // all to one place on the map
            var ahead = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
            var there = (a.transform.position + ahead * 20000f).ToGlobalPosition();
            Line("  " + f.Give(Order.Hunt, there: there).Replace('\n', ';'));
            int least = 4, most = 0;
            for (float t1 = Time.time, next = 0f; Time.time - t1 < 240f;)
            {
                Watch();
                if (Time.time - t1 > 150f) { int n = Worn().Count; least = Mathf.Min(least, n); most = Mathf.Max(most, n); }
                if (Time.time - t1 > next) { next += 60f; Line($"    {Time.time - t1:0} s: {Say()}"); }
                yield return new WaitForSeconds(0.1f);
            }
            Near($"all sent to one place, {least} to {most} of them in disguise there");
            if (most < 1) Fail("nobody in disguise at the place");

            // another Mercator of their side comes by
            var lead = Worn().FirstOrDefault();
            if (lead != null)
            {
                bool computers = Plugin.ComputerCarriers.Value;
                Plugin.ComputerCarriers.Value = false;
                Aircraft? b = null;
                var forward = home != null ? Vector3.ProjectOnPlane(home.transform.forward, Vector3.up).normalized : Vector3.forward;
                var from = lead.transform.position + lead.transform.right * 900f + lead.transform.forward * 900f;
                b = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, def.unitPrefab, new Loadout(), 0.6f, default, from.ToGlobalPosition(), Quaternion.LookRotation(ahead, Vector3.up), ahead * 170f, null!, hq, "Self-test second", 1f, 0.8f);
                Hold(b);
                TestPilot.Take(b).Speed = 170f;
                yield return new WaitForSeconds(1.5f);
                Line($"  a second Mercator {Far(lead, b) / 1000f:0.0} km from one of them: {(Disguise.Wears(lead) ? "still a C-75" : $"a Hammerhead, radar signature {lead.RCS:0.###}")}");
                if (Disguise.Wears(lead) || lead.RCS > 1f) Fail("a Decoy is a C-75 beside another Mercator of its side");
                mercators.Add(b);
                for (float t1 = Time.time; Time.time - t1 < 60f;) { Watch(); yield return new WaitForSeconds(0.1f); }
                Near("with a second Mercator about");

                // and their own is lost
                f.Give(Order.Hunt);
                for (float t1 = Time.time; Time.time - t1 < 150f && Worn().Count < 1;) yield return new WaitForSeconds(0.1f);
                int before = Worn().Count;
                SceneSingleton<CameraStateManager>.i.SetFollowingUnit(b);       // (or the camera goes with it)
                yield return new WaitForSeconds(0.5f);
                a.NetworkunitState = Unit.UnitState.Destroyed; a.Networkdisabled = true;
                yield return new WaitForSeconds(0.5f);
                int after = Worn().Count, named = drones.Count(d => d != null && !d.disabled && d.RCS > 1f);
                Line($"  their Mercator is lost: {before} in disguise before, {after} after; {named} with a radar signature");
                if (before < 1) Fail("nobody was in disguise when it was lost");
                bool again = false;
                for (float t1 = Time.time; Time.time - t1 < 60f;) { again |= Worn().Count > 0; yield return new WaitForSeconds(0.25f); }
                if (after > 0 || named > 0 || again) Fail("Decoys keep their disguise when their Mercator is lost");
                Plugin.ComputerCarriers.Value = computers;
            }
            Time.timeScale = 1f;
            Release();
        }

        private IEnumerator ApartTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Release();
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Peace(enemy); Peace(hq);
            var forward = home != null ? Vector3.ProjectOnPlane(home.transform.forward, Vector3.up).normalized : Vector3.forward;
            var start = home != null ? home.transform.position + forward * 40000f + Vector3.up * 2500f : new Vector3(0f, Datum.LocalSeaY + 2500f, 0f);
            var right = Vector3.Cross(Vector3.up, forward);
            var both = new List<Aircraft>();
            // 250 m abreast: closer than two real ones would ever start, and the hardest case for the rule
            for (int i = 0; i < 2; i++)
                both.Add(NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, def.unitPrefab, def.aircraftParameters.StandardLoadouts.First(l => l.Name.Contains("air superiority")).loadout, 0.8f, default, (start + right * (250f * i)).ToGlobalPosition(), Quaternion.LookRotation(forward, Vector3.up), forward * 170f, null!, enemy, $"Self-test mothership {i}", 1f, 0.8f));
            for (float t1 = Time.time; Time.time - t1 < 20f && !both.All(b => b.pilots[0].currentState is CarrierPilot);) yield return new WaitForSeconds(0.5f);
            if (!both.All(b => b.pilots[0].currentState is CarrierPilot)) { Fail("the computer flies its Mercators as before"); yield break; }
            float Gap() => both.Any(b => b == null || b.disabled) ? -1f : Vector3.Distance(both[0].transform.position, both[1].transform.position);
            float t0 = Time.time, next = 0f, nearest = float.MaxValue;
            Time.timeScale = 2.5f;
            while (Time.time - t0 < 420f && Gap() >= 0f)
            {
                nearest = Mathf.Min(nearest, Gap());
                if (Time.time - t0 > next) { next += 60f; Line($"    {Time.time - t0:0} s: {Gap() / 1000f:0.0} km apart; {string.Join("; ", both.Select(b => $"{(b.pilots[0].currentState as CarrierPilot)?.Doing}, {b.speed:0} m/s, {b.radarAlt:0} m up, {Flight.Of(b)?.Out.Count ?? 0} out"))}"); }
                yield return new WaitForSeconds(0.2f);
            }
            Time.timeScale = 1f;
            Line($"  after {Time.time - t0:0} s they are {Gap() / 1000f:0.0} km apart; {nearest:0} m at the nearest");
            if (Gap() < 0f) Fail("one of the computer's motherships was lost");
            else if (Gap() < 2500f) Fail("two of the computer's motherships stay on top of each other");
            Release();
        }
    }
}
