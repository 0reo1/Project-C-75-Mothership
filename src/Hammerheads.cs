// The Hammerhead classes. The game has two for the Mercator's drop bays, A2A and A2G. These are more, each a Hammerhead of the
// game's with other weapons in its two pairs of bays:
//   Gunfighter:    two 25 mm cannon in ports in the belly, that aim themselves some degrees to every side, 250 rounds each, and
//                  two IRM-S2 for what flies;
//   Strike:        two 250 kg PAB-250LR glide bombs, let go from up to 10 km, and two AGM-48;
//   Jammer:        two jammers, each half as strong as the EW-25's pod, that blind radars out to 80 km, and two AGM-48;
//   Guardian:      two lasers that shoot down missiles (GuardLaser.cs, Shield.cs) and two IRM-S2; it stays with the Mercator;
//   Radar Hunter:  two ARAD-58 (Missiles.cs) for radars, and two AGM-48 for what stands beside them.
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
        internal const string Gunfighter = "Msp_UCAV1_Gunfighter", Strike = "Msp_UCAV1_GroundStrike", Jammer = "Msp_UCAV1_Jammer", Guardian = "Msp_UCAV1_Guardian", Hunter = "Msp_UCAV1_RadarHunter";
        internal const string A2A = "UCAV1_internal_A2A", A2G = "UCAV1_internal_A2G";
        /// <summary>Where a cannon's port is, in the drone's own frame, on the right (the left one mirrored by its bay): just under the belly, ahead of the bay doors.</summary>
        private static readonly Vector3 Port = new Vector3(0f, -0.66f, 1.35f);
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

            var gun = Inside(Get("Gunpod_25mm_flex"), "Msp_UCAV1_Gun25", "25mm Cannon", shelf);
            var muzzle = gun.prefab.GetComponentsInChildren<Transform>(true).First(t => t.name == "muzzle");
            var bay = bays[0].hardpoints[0].transform;
            var port = Port + Vector3.right * drone.unitPrefab.transform.InverseTransformPoint(bay.position).x;
            muzzle.position = gun.prefab.transform.TransformPoint(bay.InverseTransformPoint(drone.unitPrefab.transform.TransformPoint(port)));
            foreach (Transform t in muzzle) t.localPosition = Vector3.zero;                     // smoke and flash at the port

            var jammer = Inside(Get("JammingPod1"), "Msp_UCAV1_JammerUnit", "Radar Jammer", shelf);
            foreach (var j in jammer.prefab.GetComponentsInChildren<JammingPod>(true)) AccessTools.Field(typeof(JammingPod), "power").SetValue(j, JammerPower);
            (jammer.emptyMass, jammer.mass) = (120f, 120f);

            var irm = Get("AAM3_single_internal"); var agm = Get("AGM1_single_internal"); var glide = Get("bomb_250_glide_internal");
            // the drone itself may carry them too, wherever it is armed
            void Offer(HardpointSet set, params WeaponMount[] more) { foreach (var m in more) if (!set.weaponOptions.Contains(m)) set.weaponOptions.Add(m); }
            var laser = GuardLaser.Make(shelf);
            var arad = Missiles.AradOne(shelf);
            Offer(bays[0], gun, glide, jammer, laser, arad);

            Class(Gunfighter, "Q-4D (Gunfighter)", "Small combat drone in airdrop configuration, with two 25 mm cannon that aim themselves and two infrared missiles. A dogfighter; for ground targets take Strike.", a2g, new[] { gun, irm }, 19f);
            Class(Strike, "Q-4D (Strike)", "Small combat drone in airdrop configuration, with two 250 kg glide bombs for buildings and armour and two AGM-48 for vehicles.", a2g, new[] { glide, agm }, 20f);
            Class(Jammer, "Q-4D (Jammer)", "Small combat drone in airdrop configuration, with two radar jammers and two AGM-48 against what they have blinded.", a2g, new[] { jammer, agm }, 21f);
            Class(Guardian, "Q-4D (Guardian)", "Small combat drone in airdrop configuration, with two automatic lasers that shoot down missiles and two infrared missiles. It flies beside the Mercator and protects it.", a2g, new[] { laser, irm }, 20f);
            Class(Hunter, "Q-4D (Radar Hunter)", "Small combat drone in airdrop configuration, with two ARAD-58 anti-radiation missiles for radars and air defences and two AGM-48.", a2g, new[] { arad, agm }, 21f);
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
