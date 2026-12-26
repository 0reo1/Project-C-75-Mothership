// "ownfire": does a Gunfighter hit itself? The game flies a shell in a straight line from the muzzle and doesn't leave out who fired it, and these
// cannon sit in the belly and aim themselves. Which ways from the muzzle are free of the drone's own nose; and then they fire that way, all round.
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
        private IEnumerator OwnFire(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var kind = StealthPods.Mounts.First(m => m.jsonKey.StartsWith(Hammerheads.Gunfighter));
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, new Loadout(sets.Select(x => new Loadout.Mount(StealthPods.Is(x) ? kind : null!)).ToList()), 2500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            yield return new WaitForSeconds(8f);
            f.Out.Clear();                                                      // nobody else tells them what to do
            var craft = drones.First(d => d != null && !d.disabled);
            SceneSingleton<CameraStateManager>.i.SetFollowingUnit(craft);
            yield return new WaitForSeconds(1f);
            yield return new WaitForFixedUpdate();                              // (in between, what is drawn is up to a step away from what can be hit: two metres)
            T Of<T>(object o, string field) => (T)AccessTools.Field(o.GetType(), field).GetValue(o);
            bool Own(Vector3 at, Vector3 way, float far = 9f) => Physics.RaycastAll(at, way, far, ~(int)PhysicsLayers.ExclusionZonesMask).Any(h => h.collider.GetComponentInParent<UnitPart>()?.parentUnit == craft);
            var t = craft.transform;
            var guns = craft.GetComponentsInChildren<Gun>(true); var turrets = craft.GetComponentsInChildren<Turret>(true);
            var from = Encyclopedia.WeaponLookup["Gunpod_25mm_flex"].prefab.transform;
            foreach (var root in new[] { from, craft.weaponStations.SelectMany(s => s.Weapons).First(w => w is Gun).GetComponentInParent<Turret>().transform.parent })
                foreach (var x in root.GetComponentsInChildren<Transform>(true))
                    if (x.GetComponent<ParticleSystem>() == null) Line($"    {(root == from ? "the game's" : "ours")}: {x.name} in {x.parent?.name}: {root.InverseTransformPoint(x.position):0.00} (own {x.localPosition:0.00}, turned {x.localEulerAngles:0}) {string.Join(", ", x.GetComponents<Component>().Where(c => !(c is Transform)).Select(c => c.GetType().Name))}");
            foreach (var g in guns) Line($"    recoil on {Of<Transform>(g, "recoilTransform")?.name} at {t.InverseTransformPoint(Of<Transform>(g, "recoilTransform")?.position ?? t.position):0.00}; aimed by {string.Join(", ", turrets.Select(u => Of<Transform>(u, "elevationTransform").name))}; centre of mass at {t.InverseTransformPoint(craft.rb.worldCenterOfMass):0.00}");
            foreach (var u in turrets)
                Line($"  turret {u.name}: {Of<object>(u, "alignmentType")}, to the side {Of<float>(u, "traverseRange"):0}, from {Of<float>(u, "minElevation"):0} to {Of<float>(u, "maxElevation"):0} degrees up, {Of<float>(u, "traverseRate"):0} degrees a second; safety {(Of<Weapon>(u, "aimSafetyWeapon") != null ? "on" : "none")}; cones {string.Join(", ", (Of<FiringCone[]>(u, "firingCones") ?? new FiringCone[0]).Select(c => $"{c.GetAngle():0}"))}");
            foreach (var g in guns)
                foreach (var m in Of<Transform[]>(g, "muzzles"))
                {
                    var at = t.InverseTransformPoint(m.position); var fwd = t.InverseTransformDirection(m.forward);
                    Line($"  muzzle of {g.name} at {at:0.00}, points {fwd:0.00}, recoil {Of<float>(g, "recoilImpulse"):0}, {Of<float>(g, "fireRate"):0} a minute, {g.info.muzzleVelocity:0} m/s, pierce {g.info.pierceDamage:0}");
                    for (int up = 24; up >= -24; up -= 3)
                        Line($"    {up,3}: " + string.Concat(Enumerable.Range(-8, 17).Select(k => Own(m.position, t.rotation * Quaternion.Euler(-up, k * 3f, 0f) * Vector3.forward) ? 'X' : '.')));
                }
            // and from other places under the nose: how far up would it be free, whatever the angle to the side?
            float side = Mathf.Abs(t.InverseTransformPoint(Of<Transform[]>(guns[0], "muzzles")[0].position).x);
            foreach (float x in new[] { side, 0.3f, 0.2f, 0f })
                for (float z = 1.1f; z < 4.6f; z += 0.25f)
                {
                    var below = t.TransformPoint(new Vector3(x, -3f, z));
                    var skin = Physics.RaycastAll(below, t.up, 6f, ~(int)PhysicsLayers.ExclusionZonesMask).Where(h => h.collider.GetComponentInParent<UnitPart>()?.parentUnit == craft).OrderBy(h => h.distance).FirstOrDefault();
                    if (skin.collider == null) continue;
                    float y = -3f + skin.distance - 0.05f; int most = -20;
                    for (int up = -20; up <= 40; up++) { if (Enumerable.Range(-5, 11).Any(k => Own(t.TransformPoint(new Vector3(x, y, z)), t.rotation * Quaternion.Euler(-up, k * 3f, 0f) * Vector3.forward))) break; most = up; }
                    Line($"    port at {x:0.00}, {y:0.00}, {z:0.00} ({skin.collider.name}): free up to {most} degrees");
                }
            // and now they fire: every way the turret can point
            Time.timeScale = 1f;
            foreach (var d in drones.Where(d => d != null && !d.disabled).Take(2))
            {
                SceneSingleton<CameraStateManager>.i.SetFollowingUnit(d);
                var own = d.GetComponentsInChildren<Turret>(true); var its = d.GetComponentsInChildren<Gun>(true);
                if (own.Length == 0) continue;
                float wide = Mathf.Min(Of<float>(own[0], "traverseRange"), 30f), low = Of<float>(own[0], "minElevation"), high = Of<float>(own[0], "maxElevation");
                if (craft == null) continue;
                foreach (float part in new[] { 1f, 0.66f, 0.33f, 0f, -1f })
                    foreach (float to in new[] { -1f, 0f, 1f })
                    {
                        float up = part >= 0f ? high * part : low; int had = TestPilot.OwnHits.Count; int left = its.Sum(g => g.GetAmmoTotal());
                        if (d == null || d.disabled || own.Any(u => u == null)) { Line("  it is lost"); break; }
                        foreach (var u in own) u.SetManual(true);
                        for (float t0 = Time.time; Time.time - t0 < 1.6f && d != null && !d.disabled;)
                        {
                            foreach (var u in own) u.SetVector(d.transform.rotation * Quaternion.Euler(-up * 0.97f, to * wide * 0.9f, 0f) * Vector3.forward * 1500f);
                            if (Time.time - t0 > 1.1f) foreach (var g in its) { var st = d.weaponStations.FirstOrDefault(s => s.Weapons.Contains(g)); if (st != null) g.Fire(d, null!, d.rb.linearVelocity, st, d.GlobalPosition() + d.transform.forward * 1500f); }
                            yield return new WaitForFixedUpdate();
                        }
                        Line($"  {d?.persistentID}: {up:0} degrees up, {to * wide:0} to the side: {left - its.Sum(g => g == null ? 0 : g.GetAmmoTotal())} fired, {TestPilot.OwnHits.Count - had} into itself");
                    }
            }
            foreach (var kinds in Resources.FindObjectsOfTypeAll<Collider>().Where(c => c != null && c.enabled && !c.isTrigger && c.gameObject.scene.IsValid() && c.GetComponentInParent<Unit>() is Unit u && (u is Building || u is Scenery)).GroupBy(c => (c.GetComponentInParent<Unit>().definition?.jsonKey ?? c.GetComponentInParent<Unit>().name, c.gameObject.layer)).Where(g => g.Key.Item1.Contains("bridge") || g.Key.Item1.Contains("ower") || g.Key.layer != PhysicsLayers.Statics).GroupBy(g => g.Key.layer))
                Line($"  layer {LayerMask.LayerToName(kinds.Key)} ({kinds.Key}): {string.Join(", ", kinds.Select(k => k.Key.Item1).Distinct().Take(14))}");
            Line($"Fired in every direction: {TestPilot.OwnHits.Count} shells into themselves");
            Release();
        }
    }
}
