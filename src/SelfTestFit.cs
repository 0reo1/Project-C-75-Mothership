// The self-test's part "fit": pictures from near by of what has to sit in or on something else. The Strike's bombs behind its shut doors, the
// Gunfighter's barrels and their fire, the pylons' tops ahead of the wing, and what holds the arm in a drop bay and in a pod.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private IEnumerator FitTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            var kinds = new[] { Hammerheads.Strike, Hammerheads.Gunfighter };
            int next = 0;
            var load = new Loadout(sets.Select(s =>
            {
                var m = s.weaponOptions.Where(o => o != null && kinds.Any(k => o.jsonKey.StartsWith(k))).ToList();
                return new Loadout.Mount(m.Count == 0 ? null! : m.FirstOrDefault(o => o.jsonKey.StartsWith(kinds[next % 2])) is WeaponMount w && next++ >= 0 ? w : m[0]);
            }).ToList());
            yield return Airborne(def, hq, home, load, 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            foreach (var p in new[] { 1, -1 })
                yield return Still($"pylons from above {(p > 0 ? "right" : "left")}", a.transform, new Vector3(p * 34.5f, 5.2f, -7.2f), new Vector3(p * 31f, 1.9f, -11.6f), 45f);
            yield return Still("pylon from ahead", a.transform, new Vector3(31.6f, 2.9f, -8.4f), new Vector3(31f, 1.8f, -11.6f), 45f);

            var strike = f.Out.FirstOrDefault(d => d.Kind == Hammerheads.Strike)?.Craft;
            var fighter = f.Out.FirstOrDefault(d => d.Kind == Hammerheads.Gunfighter)?.Craft;
            if (strike == null || fighter == null) { Fail("no Strike or no Gunfighter out"); yield break; }
            yield return new WaitForSeconds(4f);
            // the bombs against the doors' inner face (0.579 m under the drone's middle, 0.605 outside)
            foreach (var w in strike.weaponStations.SelectMany(s => s.Weapons).Where(w => w != null && w.info.glideBomb))
            {
                float low = w.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh != null).SelectMany(m => Read(m.sharedMesh).points.Select(p => strike.transform.InverseTransformPoint(m.transform.TransformPoint(p)).y)).DefaultIfEmpty(9f).Min();
                Line($"  Strike's bomb {w.name}: down to {low:0.000} m, the shut door is at -0.605");
                if (low < -0.60f) Fail("a bomb sticks out through the shut doors");
            }
            yield return Still("strike below", strike.transform, new Vector3(2.2f, -2.4f, 2.6f), new Vector3(0f, -0.4f, -0.3f), 45f);
            yield return Still("strike belly side", strike.transform, new Vector3(3.5f, -0.9f, 0.4f), new Vector3(0f, -0.5f, -0.2f), 45f);
            yield return Underneath(strike, "strike open");

            yield return Still("gunfighter barrels", fighter.transform, new Vector3(1.9f, -0.9f, 4.6f), new Vector3(0f, -0.45f, 3.1f), 40f);
            yield return Still("gunfighter barrels ahead", fighter.transform, new Vector3(0.5f, -0.8f, 5.6f), new Vector3(0f, -0.45f, 3.1f), 40f);
            yield return Still("gunfighter whole", fighter.transform, new Vector3(5.5f, -1.2f, 4.5f), new Vector3(0f, -0.1f, 1.2f), 45f);
            foreach (var (to, up) in new[] { (0f, 0f), (9f, 4f), (-9f, -4f) })
            {
                var turrets = fighter.GetComponentsInChildren<Turret>(true); var guns = fighter.GetComponentsInChildren<Gun>(true);
                foreach (var u in turrets) u.SetManual(true);
                for (float t0 = Time.time; Time.time - t0 < 1.4f && !fighter.disabled;)
                {
                    foreach (var u in turrets) u.SetVector(fighter.transform.rotation * Quaternion.Euler(-up, to, 0f) * Vector3.forward * 1500f);
                    if (Time.time - t0 > 1f) foreach (var g in guns) { var st = fighter.weaponStations.FirstOrDefault(s => s.Weapons.Contains(g)); if (st != null) g.Fire(fighter, null!, fighter.rb.linearVelocity, st, fighter.GlobalPosition() + fighter.transform.forward * 1500f); }
                    yield return new WaitForFixedUpdate();
                }
                yield return Still($"gunfighter fires {to:0} {up:0}", fighter.transform, new Vector3(2.6f, -1f, 4.9f), new Vector3(0f, -0.45f, 3.4f), 45f);
                foreach (var u in turrets) u.SetManual(false);
            }

            Line("Home: " + f.Give(Order.Home));
            var deck = a.GetComponent<Deck>();
            bool pod = false, bay = false;
            for (float t0 = Time.time; Time.time - t0 < 240f && !(pod && bay) && a != null && !a.disabled;)
            {
                yield return new WaitForSeconds(0.2f);
                foreach (var b in deck!.Bays.Where(b => b.Arm != null && b.Arm.Out).ToList())
                {
                    if (b.Pod != null ? pod : bay) continue;
                    if (b.Pod != null) pod = true; else bay = true;
                    yield return new WaitForSeconds(3f);
                    var arm = b.Arm!.transform;
                    if (b.Pod != null)
                    {
                        yield return Still("pod arm hinge", arm, new Vector3(0.75f, 1.25f, 1.6f), new Vector3(0f, 2.6f, 3.5f), 60f);
                        yield return Still("pod arm rams", arm, new Vector3(0.7f, 1.4f, -2.2f), new Vector3(0f, 2.9f, 0.2f), 60f);
                    }
                    else
                    {
                        yield return Still("bay arm beam", arm, new Vector3(0.9f, -1.2f, -3.6f), new Vector3(0f, 3f, 1.4f), 62f);
                        yield return Still("bay arm rail", arm, new Vector3(0.5f, 1.9f, 0.2f), new Vector3(1.3f, 3.05f, 1.7f), 60f);
                    }
                }
            }
            if (!pod || !bay) Fail($"no arm seen in {(pod ? "" : "a pod ")}{(bay ? "" : "a bay")}");
            Release();
        }
    }
}
