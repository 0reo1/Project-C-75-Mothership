// The Hammerhead classes. The game has two for the Mercator's drop bays, A2A and A2G. These are more, each a Hammerhead of the
// game's with other weapons in its two pairs of bays:
//   Gunfighter:    two 25 mm cannon in ports under the nose, that aim themselves some degrees to every side, 250 rounds each, and
//                  two IRM-S2 for what flies;
//   Strike:        two 250 kg PAB-250LR glide bombs, let go from up to 10 km, and two AGM-48;
//   Jammer:        two jammers, each half as strong as the EW-25's pod, that blind radars out to 80 km, and two AGM-48;
//   Guardian:      two lasers that shoot down missiles (GuardLaser.cs, Shield.cs) and two IRM-S2; it stays with the Mercator;
//   Radar Hunter:  two ARAD-58 (Missiles.cs) for radars, and two AGM-48 for what stands beside them;
//   Ship Killer:   four AGM-59, slimmer AGM-99, that skim the waves from 40 km;
//   Swarm:         twelve GS25, the small ones that steer to a vehicle each: for columns and camps;
//   Hive:          twelve Wasps (Wasp.cs), small jets for one flight that find their own targets: six against armour, six that burst;
//   Scout:         four Eyeballs, that fly ahead and show what is there, better eyes of its own, and two IRM-S2 for its own defence;
//   Interceptor:   four AAM-32, slimmer AAM-36, for aircraft up to 55 km away;
//   Decoy:         looks like a Mercator to radars and eyes (Decoy.cs), flies ahead of it, and has two IRM-S2 for its own defence.
// They are flown by the game's own AI, which picks its targets by what its weapons are good for. The cannon and the jammer have no
// model of their own, they are inside.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class Hammerheads
    {
        internal const string Gunfighter = "Msp_UCAV1_Gunfighter", Strike = "Msp_UCAV1_GroundStrike", Jammer = "Msp_UCAV1_Jammer", Guardian = "Msp_UCAV1_Guardian", Hunter = "Msp_UCAV1_RadarHunter",
                              Ships = "Msp_UCAV1_ShipKiller", Swarm = "Msp_UCAV1_Swarm", Scout = "Msp_UCAV1_Scout",
                              Interceptor = "Msp_UCAV1_Interceptor", Decoy = "Msp_UCAV1_Decoy", Hive = "Msp_UCAV1_Hive";
        internal const string A2A = "UCAV1_internal_A2A", A2G = "UCAV1_internal_A2G";
        /// <summary>
        /// Where a cannon's port is, in the drone's own frame, on the right (the left one mirrored by its bay): under the front of the nose. (The game doesn't
        /// leave out the aircraft that fires: under the belly, where it was, all it fired straight ahead or upwards went into the drone's own nose,
        /// and ten shells are enough to lose that. From here everything the cannon can aim at is free: 5 degrees up of 11.) The muzzle's top is just clear of the
        /// skin there; the barrel behind it comes out of the belly.
        /// </summary>
        private static readonly Vector3 Port = new Vector3(0f, -0.47f, 3.35f);
        private const float JammerPower = 6.5f;

        /// <summary>Every class a drop bay or a pod can carry: the game's two, then these.</summary>
        internal static readonly List<WeaponMount> All = new List<WeaponMount>();

        internal static void Add(HardpointSet[] stations, Transform shelf)
        {
            WeaponMount Get(string key) => Encyclopedia.WeaponLookup.TryGetValue(key, out var m) && m != null && m.prefab != null ? m : throw new InvalidOperationException($"the game has no {key}");
            WeaponMount a2a = Get(A2A), a2g = Get(A2G);
            All.Add(a2a); All.Add(a2g);
            var drone = (AircraftDefinition)a2g.prefab.GetComponentInChildren<MountedUnit>(true).definition;
            var bays = drone.unitPrefab.GetComponentInChildren<WeaponManager>(true).hardpointSets;
            if (bays == null || bays.Length < 2) throw new InvalidOperationException("the Hammerhead hasn't the two pairs of bays it had");

            var gunpod = Get("Gunpod_25mm_flex");
            var gun = Inside(gunpod, "Msp_UCAV1_Gun25", "25mm Cannon", shelf);
            // its muzzles are outside: the bay stays shut while it fires
            var fires = UnityEngine.Object.Instantiate(gunpod.info);
            (fires.name, fires.useWeaponDoors, fires.hideFlags) = ("Msp_UCAV1_Gun25_info", false, HideFlags.DontUnloadUnusedAsset);
            gun.info = fires;
            foreach (var g in gun.prefab.GetComponentsInChildren<Gun>(true)) g.info = fires;
            Transform Of(string part) => gun.prefab.GetComponentsInChildren<Transform>(true).First(t => t.name == part);
            Transform muzzle = Of("muzzle"), barrel = Of("barrel"), recoil = Of("recoil"), seat = new GameObject("seat").transform;
            var bay = bays[0].hardpoints[0].transform;
            var port = Port + Vector3.right * drone.unitPrefab.transform.InverseTransformPoint(bay.position).x;
            // it kicks where it stands, in its bay; and it turns about the port itself, or the muzzle would swing up into the nose
            seat.SetParent(gun.prefab.transform, false);
            seat.position = recoil.position;
            recoil.SetParent(seat, false);
            recoil.localPosition = Vector3.zero;
            Of("traverse").position = gun.prefab.transform.TransformPoint(bay.InverseTransformPoint(drone.unitPrefab.transform.TransformPoint(port)));
            var tip = muzzle.localPosition;
            barrel.localPosition = muzzle.localPosition = Vector3.zero;
            StealthPods.Besides("the cannon's barrels", () => Barrel(gunpod, barrel, tip));
            foreach (Transform t in muzzle) t.localPosition = Vector3.zero;                     // smoke and flash at the port

            var jammer = Inside(Get("JammingPod1"), "Msp_UCAV1_JammerUnit", "Radar Jammer", shelf);
            foreach (var j in jammer.prefab.GetComponentsInChildren<JammingPod>(true)) AccessTools.Field(typeof(JammingPod), "power").SetValue(j, JammerPower);
            (jammer.emptyMass, jammer.mass) = (120f, 120f);

            var irm = Get("AAM3_single_internal"); var agm = Get("AGM1_single_internal"); var glide = Missiles.GlideOne(shelf);
            // the drone itself may carry them too, wherever it is armed
            void Offer(HardpointSet set, params WeaponMount[] more) { foreach (var m in more) if (!set.weaponOptions.Contains(m)) set.weaponOptions.Add(m); }
            var laser = GuardLaser.Make(shelf);
            var arad = Missiles.AradOne(shelf);
            var ship = Missiles.AgmOne(shelf); var gs25 = Missiles.Gs25(shelf); var eyes = Missiles.Eyeballs(shelf); var aam = Missiles.AamOne(shelf);
            Offer(bays[0], gun, glide, jammer, laser, arad, ship, gs25, eyes, aam);
            Offer(bays[1], ship, gs25, aam);

            Class(Gunfighter, "Q-4D (Gunfighter)", "Small combat drone in airdrop configuration, with two 25 mm cannon that aim themselves and two infrared missiles. A dogfighter; for ground targets take Strike.", a2g, new[] { gun, irm }, 19f);
            Class(Strike, "Q-4D (Strike)", "Small combat drone in airdrop configuration, with two 250 kg glide bombs for buildings and armour and two AGM-48 for vehicles.", a2g, new[] { glide, agm }, 20f);
            Class(Jammer, "Q-4D (Jammer)", "Small combat drone in airdrop configuration, with two radar jammers and two AGM-48 against what they have blinded.", a2g, new[] { jammer, agm }, 21f);
            Class(Guardian, "Q-4D (Guardian)", "Small combat drone in airdrop configuration, with two automatic lasers that shoot down missiles and two infrared missiles. It flies beside the Mercator and protects it.", a2g, new[] { laser, irm }, 20f);
            Class(Hunter, "Q-4D (Radar Hunter)", "Small combat drone in airdrop configuration, with two ARAD-58 anti-radiation missiles for radars and air defences and two AGM-48.", a2g, new[] { arad, agm }, 21f);
            Class(Ships, "Q-4D (Ship Killer)", "Small combat drone in airdrop configuration, with four AGM-59 anti-ship missiles that skim the waves from up to 40 km.", a2g, new[] { ship, ship }, 22f);
            Class(Swarm, "Q-4D (Swarm)", "Small combat drone in airdrop configuration, with twelve GS25 guided submunitions. Each steers to a vehicle of its own: against columns and camps.", a2g, new[] { gs25, gs25 }, 20f);
            Class(Scout, "Q-4D (Scout)", "Small combat drone in airdrop configuration that finds targets for the others. It flies far ahead, sees further than they do, and sends its four Eyeball scout missiles on in front. Two infrared missiles for its own defence.", a2g, new[] { eyes, irm }, 20f);
            Class(Interceptor, "Q-4D (Interceptor)", "Small combat drone in airdrop configuration, with four AAM-32 missiles for aircraft up to 55 km away.", a2a, new[] { aam, aam }, 23f);
            Class(Decoy, "Q-4D (Decoy)", "Small combat drone in airdrop configuration that looks like a C-75 Mercator to radars and from afar. It flies ahead of yours and draws the first missiles. Two infrared missiles for its own defence.", a2g, new[] { null!, irm }, 19f);
            // cut from the drone itself as it is now: if that can't be done one day, everything else is there all the same
            StealthPods.Besides("the Hive", () =>
            {
                var (piercing, bursting) = (Missiles.Wasps(shelf, piercing: true), Missiles.Wasps(shelf, piercing: false));
                Offer(bays[0], piercing);
                Offer(bays[1], bursting);
                Class(Hive, "Q-4D (Hive)", "Small combat drone in airdrop configuration, with twelve Wasps: jet drones of a metre, for one flight each, that find their own targets. Six go through armour, six burst. Send it to a place on the map, and they search it.", a2g, new[] { piercing, bursting }, 24f);
            });
            foreach (var s in stations.Where(s => s?.weaponOptions != null && s.weaponOptions.Contains(a2g))) Offer(s, All.ToArray());

            void Class(string key, string name, string description, WeaponMount from, WeaponMount[] carries, float cost)
            {
                var info = UnityEngine.Object.Instantiate(from.info);
                (info.name, info.weaponName, info.shortName, info.description, info.costPerRound, info.hideFlags) = (key + "_info", name, name, description, cost, HideFlags.DontUnloadUnusedAsset);
                var prefab = UnityEngine.Object.Instantiate(from.prefab, shelf);
                prefab.name = key;
                var unit = prefab.GetComponentInChildren<MountedUnit>(true);
                unit.info = info;
                var loadout = new Loadout(carries.Select(m => new Loadout.Mount(m)).ToList());
                loadout.DebugCopyRuntimeToInspector();                                          // that is what a copy of the prefab keeps
                AccessTools.Field(typeof(MountedUnit), "loadout").SetValue(unit, loadout);
                All.Add(New(from, key, name, prefab, info));
            }
        }

        // ---------- by what they are called ----------

        /// <summary>The class a mount's weapon is of (its key, the same in a bay and in a pod).</summary>
        internal static string KeyOf(WeaponInfo info) => All.FirstOrDefault(m => m.info == info)?.jsonKey ?? "";
        internal static int IndexOf(string key) => All.FindIndex(m => m.jsonKey == key) + 1;
        internal static string KeyAt(int index) => index > 0 && index <= All.Count ? All[index - 1].jsonKey : "";

        /// <summary>What a drone of that class costs (millions).</summary>
        internal static float Price(string key) => All.FirstOrDefault(m => m.jsonKey == key)?.info.costPerRound ?? 0f;

        /// <summary>"Q-4D (Guardian)" as "GUARDIAN".</summary>
        internal static string ShortName(string key)
        {
            string name = All.FirstOrDefault(m => m.jsonKey == key)?.info.weaponName ?? "HAMMERHEAD";
            int a = name.IndexOf('('), b = name.LastIndexOf(')');
            return (a >= 0 && b > a ? name.Substring(a + 1, b - a - 1) : name).ToUpperInvariant();
        }

        /// <summary>What a pilot would call a target.</summary>
        internal static string Called(Unit unit)
        {
            string code = unit.definition != null ? unit.definition.code : "", name = unit.definition != null ? unit.definition.unitName : unit.unitName;
            return unit is Aircraft && !string.IsNullOrEmpty(code) ? code : string.IsNullOrEmpty(name) ? "target" : name;
        }

        /// <summary>The front end of the gun pod's own barrel, with its muzzle brake, so that the shells come out of something: its breech stays inside.</summary>
        private static void Barrel(WeaponMount gunpod, Transform to, Vector3 tip)
        {
            if (GameManager.IsHeadless) return;
            var from = gunpod.prefab.GetComponentsInChildren<Transform>(true).First(t => t.name == "barrel").GetComponent<MeshFilter>();
            var all = MeshCopy.Read(from.sharedMesh);
            var front = new List<int>();
            for (int i = 0; i + 2 < all.tris.Length; i += 3)
                if (all.p[all.tris[i]].z > 0.7f && all.p[all.tris[i + 1]].z > 0.7f && all.p[all.tris[i + 2]].z > 0.7f) front.AddRange(new[] { all.tris[i], all.tris[i + 1], all.tris[i + 2] });
            if (front.Count == 0) throw new InvalidOperationException("the gun pod's barrel isn't what it was");
            var mesh = new Mesh { name = "Hammerhead gun barrel", hideFlags = HideFlags.DontUnloadUnusedAsset, vertices = all.p, normals = all.n, uv = all.uv, triangles = front.ToArray() };
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            var go = new GameObject("barrel model") { layer = PhysicsLayers.CockpitAndExternal };
            go.transform.SetParent(to, false);
            go.transform.localPosition = -tip;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = from.GetComponent<MeshRenderer>().sharedMaterials.Take(1).ToArray();
        }

        /// <summary>One of the game's weapons without its housing, to sit inside the drone.</summary>
        private static WeaponMount Inside(WeaponMount from, string key, string name, Transform shelf)
        {
            var prefab = UnityEngine.Object.Instantiate(from.prefab, shelf);
            prefab.name = key;
            foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true)) UnityEngine.Object.DestroyImmediate(r);
            foreach (var f in prefab.GetComponentsInChildren<MeshFilter>(true)) UnityEngine.Object.DestroyImmediate(f);
            foreach (var c in prefab.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in prefab.GetComponentsInChildren<ColorableMount>(true)) UnityEngine.Object.DestroyImmediate(c);
            var mount = New(from, key, name, prefab, from.info);
            (mount.drag, mount.emptyDrag, mount.RCS, mount.emptyRCS) = (0f, 0f, 0f, 0f);
            return mount;
        }

        private static WeaponMount New(WeaponMount from, string key, string name, GameObject prefab, WeaponInfo info)
        {
            var mount = UnityEngine.Object.Instantiate(from);
            (mount.name, mount.jsonKey, mount.mountName, mount.prefab, mount.info, mount.dontAutomaticallyAddToEncyclopedia) = (key, key, name, prefab, info, true);
            Plugin.Register(mount);
            return mount;
        }
    }
}
