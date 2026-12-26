// The self-test's part "marks": the numbers and signs on the drones (Markings.cs). Those aboard have them before they go, and keep them when they do; they are the ones on the
// list; one that comes back and is made another class has that one's sign.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private IEnumerator MarksTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft? made = null;
            Release();
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => made = x, new Vector3(0f, 1500f, 0f));
            if (made == null) { Fail("no Mercator for the marks"); yield break; }
            var a = made;
            Hold(a);
            TestPilot.Take(a).Speed = 170f;
            yield return Level(4f);
            var deck = a.GetComponent<Deck>();
            foreach (var b in deck.Bays) Line($"  {b.Name} {b.Id}: {b.Kind}, to be {b.Planned}; on it: {Markings.On(b.Unit)}");
            var planned = deck.Bays.ToDictionary(b => b.Unit, b => (b.Planned, b.Kind));
            if (!deck.Bays.Select(b => b.Planned).OrderBy(n => n).SequenceEqual(Enumerable.Range(1, deck.Bays.Count))) Fail("those aboard aren't numbered from 1 on");
            string Should(int number, string kind) => $"{number} {Hammerheads.ShortName(kind)}, 8 marks";
            foreach (var b in deck.Bays) if (!Markings.On(b.Unit).StartsWith(Should(b.Planned, b.Kind))) Fail($"the one in {b.Name} {b.Id} isn't marked");
            var tip = deck.Bays.Where(b => b.Pod != null).OrderBy(b => a.transform.InverseTransformPoint(b.Unit.transform.position).x).First();
            // the first moments of the first one: its marks are where it is drawn
            var f = Flight.Of(a)!;
            var station = a.weaponStations.First(s => s.Weapons.Any(w => w is MountedUnit));
            station.LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f);
            station.AccountAmmo();
            for (float end = Time.time + 6f; Time.time < end && f.Out.Count == 0;) yield return null;
            int frames = 0, carried = 0, bare = 0, loose = 0;
            var first = f.Out.FirstOrDefault()?.Craft;
            for (float end = Time.time + 1f; first != null && Time.time < end; frames++)
            {
                yield return new WaitForEndOfFrame();
                var (shown, beside) = Markings.Seen(first);
                if (first.GetComponent<Handover>() != null) carried++;
                if (shown < 8) bare++;
                if (beside > 0) loose++;
                if (frames == 1) yield return Still("marks first moment", first.transform, new Vector3(-6f, 1.5f, 1.5f), new Vector3(0f, 0f, -0.3f), 50f);
            }
            Line($"  the first second of the first one: {frames} frames, {carried} of them drawn off its place; without all its marks in {bare}, with marks beside it in {loose}");
            if (first == null || carried == 0 || bare > 0 || loose > 0) Fail("just launched, its marks aren't on it");
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            yield return new WaitForSeconds(1f);
            foreach (var d in f.Out.OrderBy(d => d.Number))
            {
                Line($"  {d.Number} {d.Name}: {Markings.On(d.Craft)}");
                if (!Markings.On(d.Craft).StartsWith(Should(d.Number, d.Kind))) Fail($"{d.Number} isn't marked as itself");
            }
            foreach (var (number, kind) in planned.Values) if (!f.Out.Any(d => d.Number == number && d.Kind == kind)) Fail($"what was painted as {number} {Hammerheads.ShortName(kind)} went out as something else");
            yield return Still("marks folded", f.Out.Last().Craft.transform, new Vector3(-6f, 0.6f, 1.5f), new Vector3(0f, 0f, -0.3f), 50f);
            foreach (var d in f.Out) f.Do(d, Order.Escort, new List<Unit>(), a.GlobalPosition());
            yield return new WaitForSeconds(25f);
            foreach (var d in f.Out.OrderBy(d => d.Number))
            {
                yield return Still($"marks {d.Number} above", d.Craft.transform, new Vector3(-2.5f, 7f, -4f), new Vector3(0f, 0f, -0.5f), 48f);
                if (d.Number > 3) continue;
                yield return Still($"marks {d.Number} below", d.Craft.transform, new Vector3(3f, -6.5f, -2.5f), new Vector3(0f, 0f, -0.5f), 48f);
                yield return Still($"marks {d.Number} side", d.Craft.transform, new Vector3(-7.5f, 0.4f, -1f), new Vector3(0f, 0f, -0.3f), 48f);
                yield return Still($"marks {d.Number} right", d.Craft.transform, new Vector3(6f, 0.8f, 3f), new Vector3(0f, 0f, 1f), 40f);
            }
            var near = f.Out.OrderBy(d => Vector3.Distance(d.Craft.transform.position, a.transform.position)).First();
            yield return Still("marks fin", near.Craft.transform, new Vector3(-2.6f, 0.2f, -3.6f), new Vector3(-0.6f, 0.4f, -2.7f), 40f);
            yield return Still("marks nose", near.Craft.transform, new Vector3(-2.2f, 0.9f, 3.2f), new Vector3(-0.4f, 0f, 2.6f), 40f);

            // dark paint
            Line($"  how light the paint is under them: {Markings.Tones(near.Craft)}");
            Markings.TestTone = 40f;
            yield return new WaitForSeconds(0.6f);
            Line($"  on dark paint: {Markings.On(near.Craft)}");
            if (!Markings.On(near.Craft).EndsWith("8 light")) Fail("dark paint has no light marks");
            yield return Still("marks light", near.Craft.transform, new Vector3(-2.6f, 0.2f, -3.6f), new Vector3(-0.6f, 0.4f, -2.7f), 40f);
            Markings.TestTone = null;
            yield return new WaitForSeconds(0.6f);
            if (!Markings.On(near.Craft).EndsWith(" 0 light")) Fail($"back on its grey paint its marks aren't dark: {Markings.On(near.Craft)}");

            // hit: the marks go with the paint
            var wing = near.Craft.partLookup.First(p => p != null && p.name.StartsWith("wing_L"));
            wing.TakeDamage(0f, 40f, 1f, 0f, 0f, default);
            yield return new WaitForSeconds(1f);
            yield return Still("marks hit", near.Craft.transform, new Vector3(-3f, 5f, -4f), new Vector3(-1f, 0f, -0.8f), 45f);

            // back, and one of them as another class
            Deck.TestReload = 8f;
            int one = f.Out.Where(d => d != near).Min(d => d.Number);
            PickOne(f, one);
            Line("  " + f.Give(Order.Home, Hammerheads.Scout));
            for (float end = Time.time + 200f; Time.time < end && !deck.Bays.Any(b => b.Loaded && b.Number == one);) yield return new WaitForSeconds(0.5f);
            yield return new WaitForSeconds(1f);
            var back = deck.Bays.FirstOrDefault(b => b.Loaded && b.Number == one);
            if (back == null) Fail($"{one} isn't back");
            else
            {
                Line($"  {one} is back as {back.Kind}: {Markings.On(back.Unit)}");
                if (!Markings.On(back.Unit).StartsWith(Should(one, Hammerheads.Scout))) Fail("made another class, it isn't marked so");
            }
            Deck.TestReload = 0f;

            // switched off, and on again
            Plugin.DroneMarkings.Value = false;
            yield return new WaitForSeconds(0.5f);
            bool off = f.Out.All(d => Markings.On(d.Craft) == "") && f.Out.All(d => d.Craft.partLookup.Where(p => p != null).All(p => p.transform.Find("Number") == null && p.GetComponentsInChildren<MeshFilter>(true).All(m => m.sharedMesh == null || !m.sharedMesh.name.StartsWith("Hammerhead marking"))));
            Plugin.DroneMarkings.Value = true;
            yield return new WaitForSeconds(0.5f);
            bool again = f.Out.All(d => Markings.On(d.Craft).StartsWith(Should(d.Number, d.Kind)));
            Line($"  switched off: {(off ? "gone" : "STILL THERE")}; on again: {(again ? "back" : "NOT BACK")}");
            if (!off || !again) Fail("the setting doesn't count at once");

            // the Mercator is lost: its drones are still marked, also those that were too far away to see it just then
            var left = f.Out.Where(d => d.Craft != null).Select(d => (d.Craft, d.Number, d.Kind)).ToList();
            a.NetworkunitState = Unit.UnitState.Destroyed; a.Networkdisabled = true;
            yield return new WaitForSeconds(0.5f);
            foreach (var (craft, _, _) in left) Markings.Hide(craft);
            yield return new WaitForSeconds(1f);
            var on = left.Where(l => l.Craft != null).Select(l => (is_: Markings.On(l.Craft), should: Should(l.Number, l.Kind), Markings.Seen(l.Craft).shown)).ToList();
            Line($"  their Mercator lost, {f.Out.Count} on its list: {string.Join("; ", on.Select(o => $"{o.is_}, {o.shown} seen"))}");
            if (on.Count == 0 || f.Out.Count > 0 || on.Any(o => !o.is_.StartsWith(o.should)) || on.All(o => o.shown == 0)) Fail("without their Mercator they lose their marks");
            Release();
        }
    }
}
