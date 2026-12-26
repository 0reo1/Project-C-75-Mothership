// The self-test's parts for the pictures of what the mod has to offer (with "film" among them they are drawn with the cinematic graphics, SelfTestFilm.cs):
// "looks": one picture in many lights and weathers, to choose from; "gallery": all the classes of Hammerhead round about a Mercator, and a portrait of each.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        /// <summary>The time of day, how cloudy it is (0 to 1) and how high the clouds are (m).</summary>
        private static void Sky(float hour, float clouds, float height = 1800f)
        {
            var level = NetworkSceneSingleton<LevelInfo>.i;
            level.NetworktimeOfDay = hour;
            level.Networkconditions = clouds;
            level.NetworkcloudHeight = height;
            // (the game goes on to what it had in mind, else)
            foreach (var (field, value) in new[] { ("targetConditions", clouds), ("targetCloudHeight", height), ("conditionsRandomRange", 0f) }) AccessTools.Field(typeof(LevelInfo), field).SetValue(level, value);
        }

        /// <summary>A Hammerhead of that class on its own, where it is wanted: for a picture only.</summary>
        private static Aircraft Extra(WeaponMount kind, Vector3 at, Quaternion look, FactionHQ hq)
        {
            var unit = kind.prefab.GetComponentInChildren<MountedUnit>(true);
            var loadout = (Loadout)AccessTools.Field(typeof(MountedUnit), "loadout").GetValue(unit);
            var drone = (AircraftDefinition)Encyclopedia.Lookup[Plugin.DroneKey];
            return NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, drone.unitPrefab, loadout, 1f, default, at.ToGlobalPosition(), look, look * Vector3.forward * 190f, null!, hq, "Self-test extra " + kind.jsonKey, 1f, 0.5f);
        }

        /// <summary>The Mercator for the pictures, seen from outside, and which side of it the sun is on.</summary>
        private IEnumerator Star(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets, float up, Action<Aircraft, float> then)
        {
            Aircraft? a = null;
            Release();
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => a = x, new Vector3(0f, up, 0f));
            if (a == null) { Fail("no Mercator for the pictures"); yield break; }
            Hold(a);
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a);
            cams.SwitchState(cams.orbitState);
            yield return Level(6f);
            yield return null;
            then(a, RenderSettings.sun != null && Vector3.Dot(-RenderSettings.sun.transform.forward, a.transform.right) < 0f ? -1f : 1f);
        }

        private IEnumerator Looks(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; float o = 1f;
            var level = NetworkSceneSingleton<LevelInfo>.i;
            Line($"The sky as it is: {level.timeOfDay:0.0} h, clouds {level.conditions:0.00} at {level.cloudHeight:0} m, wind {level.windVelocity}; volumetric: {level.useVolumetricClouds}");
            Sky(17.2f, 0.3f);
            yield return Star(def, hq, home, sets, 700f, (x, s) => (a, o) = (x, s));
            if (a == null) yield break;
            Line($"  the Mercator is {a.GlobalPosition().y:0} m up");
            foreach (float clouds in new[] { 0.3f, 0.45f, 0.6f, 0.75f })
                foreach (float hour in new[] { 6.25f, 6.6f, 17.1f, 17.5f })
                {
                    Sky(hour, clouds, a.GlobalPosition().y - 750f);
                    yield return new WaitForSeconds(0.6f);
                    o = RenderSettings.sun != null && Vector3.Dot(-RenderSettings.sun.transform.forward, a.transform.right) < 0f ? -1f : 1f;
                    Vector3 W(float x, float y, float z) => a.transform.TransformPoint(new Vector3(x, y, z));
                    yield return Shot(string.Format(CultureInfo.InvariantCulture, "look_{0:0.00}_{1:00.00}", clouds, hour), W(o * 50f, 9f, 56f), W(o * 4f, 0f, -5f), 46f);
                }
            Release();
        }

        private IEnumerator Gallery(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; float o = 1f;
            Sky(17.3f, 0.35f);
            yield return Star(def, hq, home, sets, 900f, (x, s) => (a, o) = (x, s));
            if (a == null) yield break;
            Sky(17.3f, 0.35f, a.GlobalPosition().y - 800f);
            Vector3 W(float x, float y, float z) => a.transform.TransformPoint(new Vector3(x, y, z));
            // all the classes, in a wide wedge behind it (nearer than 150 m they would be taken for its own, and get its livery)
            var kinds = Hammerheads.All.ToList();
            var drones = new List<Aircraft>();
            for (int i = 0; i < kinds.Count; i++) { drones.Add(Extra(kinds[i], W((i % 2 == 0 ? 1f : -1f) * (190f + 30f * (i / 2)), 25f, -60f - 25f * (i / 2)), a.transform.rotation, hq)); yield return null; }
            yield return new WaitForSeconds(7f);                                // (their paint is loaded meanwhile)
            Line($"  {drones.Count(d => d != null && !d.disabled)} of {kinds.Count} there: {string.Join(", ", kinds.Select(k => Hammerheads.ShortName(k.jsonKey)))}");
            // (numbered as they stand on the picture of the loadouts: tools/pictures.py)
            var order = new[] { Hammerheads.Hive, Hammerheads.Ships, Hammerheads.Interceptor, Hammerheads.Scout, Hammerheads.Swarm, Hammerheads.Decoy, Hammerheads.Guardian, Hammerheads.Hunter, Hammerheads.Strike, Hammerheads.Jammer, Hammerheads.Gunfighter, Hammerheads.A2A, Hammerheads.A2G };
            for (int i = 0; i < kinds.Count; i++) if (drones[i] != null) Markings.Wear(drones[i], Array.IndexOf(order, kinds[i].jsonKey) + 1, kinds[i].jsonKey);
            Line($"  marked: {string.Join("; ", drones.Where(d => d != null).Select(d => Markings.On(d)))}");
            // twelve Wasps for the picture with their Hive: out of its bay their wings unfold first
            var wasps = new List<Missile>();
            var hive = drones[kinds.FindIndex(k => k.jsonKey == Hammerheads.Hive)];
            for (int i = 0; i < 12; i++) wasps.Add(NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup[i % 2 == 0 ? Missiles.Pierce : Missiles.Burst], W(0f, -120f - 12f * i, -200f), a.transform.rotation, a.transform.forward * 190f, null!, hive));
            for (float end = Time.time + 1.8f; Time.time < end;) { Open(drones); yield return null; }
            Time.timeScale = 0f;
            foreach (var d in drones) if (d != null && !d.simplePhysics) d.SetSimplePhysics();
            yield return null; yield return null;
            Alike(drones);
            void Put(Aircraft d, Vector3 at, Quaternion look) => d.transform.SetPositionAndRotation(at, look);
            void Aside() { for (int i = 0; i < drones.Count; i++) Put(drones[i], W(-o * 400f, -900f - 30f * i, -3000f), a.transform.rotation); }

            // each by itself, turned over so that one can see what it carries
            Aside();
            var sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up;
            var beside = Vector3.ProjectOnPlane(sun, Vector3.up).normalized;                // the camera stands where the light comes from, the Mercator behind it
            var place = a.transform.position - beside * 420f + Vector3.up * 160f;
            Sky(16.8f, 0.35f, a.GlobalPosition().y - 800f);
            bool some = Plugin.SelfTestParts.Value.Contains("some");             // (to try out a pose)
            for (int i = 0; i < drones.Count; i++)
            {
                var d = drones[i];
                string name = Hammerheads.ShortName(kinds[i].jsonKey).ToLowerInvariant().Replace(' ', '_');
                if (some && name != "hive") continue;
                var along = Vector3.Cross(beside, Vector3.up).normalized;
                Put(d, place, Quaternion.LookRotation(Quaternion.AngleAxis(-26f, Vector3.up) * along, Vector3.up) * Quaternion.Euler(-3f, 0f, 78f));
                Vector3 D(float x, float y, float z) => d.transform.TransformPoint(new Vector3(x, y, z));
                yield return null;
                Alike(new[] { d });                                             // (now and not before: a livery may just have come)
                yield return Shot("class_" + name, place + beside * 13f + Vector3.up * 0.6f, D(0f, -0.2f, 0.2f), 40f, 0f, 0.05f);
                yield return Shot("bay_" + name, D(0.9f, -5.2f, 3.4f), D(0f, -0.35f, -0.25f), 44f, 0f, 0.02f);
                Put(d, W(-o * 400f, -900f - 30f * i, -3000f), a.transform.rotation);
            }

            // the Hive and its Wasps, in a wedge ahead of it
            Sky(17.25f, 0.35f, a.GlobalPosition().y - 900f);
            {
                var along = Vector3.Cross(beside, Vector3.up).normalized;
                var there = Quaternion.LookRotation(Quaternion.AngleAxis(-38f, Vector3.up) * along, Vector3.up);
                Vector3 P(float x, float y, float z) => place + there * new Vector3(x, y, z);
                Put(hive, P(0f, 0.9f, -7.5f), there * Quaternion.Euler(-2f, 0f, 0f));
                for (int i = 0; i < wasps.Count; i++)
                {
                    if (wasps[i] == null) continue;
                    int row = (i + 1) / 2; float side = i == 0 ? 0f : i % 2 == 0 ? 1f : -1f;
                    var stir = Air(i, 3f, 0.35f);
                    wasps[i].transform.SetPositionAndRotation(P(side * 1.55f * row + stir.x, -0.7f + 0.16f * row + stir.y, 6.5f - 1.7f * row + stir.z), there * Quaternion.Euler(-1.5f + stir.y * 3f, 0f, -side * 5f + stir.x * 12f));
                }
                yield return null;
                yield return Shot("hive_family", P(5f, 1.7f, 10.4f), P(-0.3f, -0.15f, 0f), 48f, 0f, 0.02f, 7f);
                yield return Shot("hive_family_low", P(6f, -1.9f, 9.6f), P(-0.4f, 0.1f, 0.4f), 48f, 0f, 0.02f, 7.5f);
                yield return Shot("hive_family_beside", P(10.5f, 1.4f, 5.5f), P(0f, 0f, -0.9f), 44f, 0f, 0.02f, 10f);
                yield return Shot("hive_family_near", P(3.1f, 0.35f, 8.7f), P(-0.7f, 0f, 0f), 54f, 0f, 0.02f, 4.5f);
                foreach (var w in wasps) if (w != null) Away(w);
                Put(hive, W(-o * 400f, -1500f, -3000f), a.transform.rotation);
            }

            // and all of them with their mothership
            for (int i = 0; i < drones.Count; i++)
            {
                int row = (i + 1) / 2; float side = i == 0 ? 0f : i % 2 == 0 ? 1f : -1f;
                Put(drones[kinds.Count - 1 - i], W(side * 12.5f * row, -9f + 0.8f * row, 62f - 10f * row), a.transform.rotation * Quaternion.Euler(-1.5f, 0f, -side * 3f));
            }
            Sky(17.35f, 0.35f, a.GlobalPosition().y - 1100f);
            yield return null;
            Alike(drones);
            if (some) { yield return Shot("family_above", W(o * 42f, 21f, 100f), W(o * 0f, -7f, 21f), 53f); yield break; }
            yield return Shot("family_front", W(o * 17f, -10f, 92f), W(o * 1f, -4f, 10f), 58f, 0f, 0.08f, 45f);
            yield return Shot("family_low", W(o * 30f, -24f, 84f), W(0f, -5f, 18f), 58f, o * 4f);
            yield return Shot("family_above", W(o * 42f, 21f, 100f), W(o * 0f, -7f, 21f), 53f);
            yield return Shot("family_side", W(o * 96f, 4f, 58f), W(o * 6f, -5f, 18f), 44f);
            yield return Shot("family_behind", W(o * 26f, 17f, -72f), W(0f, -4f, 30f), 56f);
            foreach (var d in drones) if (d != null) { foreach (var p in d.partLookup) if (p != null) Destroy(p.gameObject); Destroy(d.gameObject); }
            Time.timeScale = 1f;
            yield return null;
            Release();
        }

        /// <summary>All in the Hammerhead's own skin: some have fetched a livery by now, others haven't.</summary>
        private static void Alike(IEnumerable<Aircraft> drones)
        {
            var own = ((AircraftDefinition)Encyclopedia.Lookup[Plugin.DroneKey]).unitPrefab.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m != null && m.name.StartsWith(DronePaint.Skin));
            if (own == null) return;
            foreach (var d in drones)
                if (d != null)
                    foreach (var r in d.GetComponentsInChildren<MeshRenderer>(true))
                        if (r.sharedMaterials.Any(m => m != null && m.name.StartsWith(DronePaint.Skin))) r.sharedMaterials = r.sharedMaterials.Select(m => m != null && m.name.StartsWith(DronePaint.Skin) ? own : m).ToArray();
        }

        private static void Open(IEnumerable<Aircraft> drones)
        {
            foreach (var d in drones) if (d != null) foreach (var s in d.weaponManager.hardpointSets) foreach (var h in s.hardpoints) h.SpringOpenBayDoors();
        }
    }
}
