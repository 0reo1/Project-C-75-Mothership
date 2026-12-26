// The pods. Each is this mod's own model (PodModel.cs), drawn round a whole Hammerhead with its wings folded up: 3.2 m wide, 2.5 m
// high, 12.9 m long. It hangs on the Alkyon AB-4 bomber's wing pylon, a part of the game, repainted from the Mercator's own wing
// (same texture and livery). Two hang under each wing, with 3 m of air beside each: engine, pod, pod; the aileron is clear of
// them at full travel.
//
// The drone is a copy of the drop bay mount's own MountedUnit, so it launches, counts and reports as the stock ones do;
// it starts a little later, once the doors are out of its way. How it falls clear, and how the empty pod breaks away
// after it: PodRelease.cs. How a drone comes back into its pod, and what the pod has aboard for it: Recovery.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class StealthPods
    {
        internal const string TipSets = "Wingtip Stealth Pods", InnerSets = "Inner Wing Stealth Pods";
        internal const string KeySuffix = "_StealthPod_CJ1";
        internal static readonly List<WeaponMount> Mounts = new List<WeaponMount>();
        /// <summary>Stations the game's own Mercator has (saved loadouts of that length are filled up).</summary>
        internal static int StockSets = -1;

        /// <summary>
        /// Two pods under each wing: where the right one is in the Mercator's frame (the left one mirrored), and the part of the
        /// wing it hangs on. 3 m of air between the outer engine's side and the inner pod, 3 m between the two pods, each as far
        /// back as the wing is swept there: the inner pylon stands between the slat and the aileron.
        /// </summary>
        private static readonly (string both, string left, string right, string part, Vector3 at)[] Spots =
        {
            (TipSets, "Left Wingtip Stealth Pod", "Right Wingtip Stealth Pod", "wing3", new Vector3(31f, 1.02f, -12.64f)),
            (InnerSets, "Left Inner Stealth Pod", "Right Inner Stealth Pod", "wing2", new Vector3(24.5f, 0.95f, -9.85f)),
        };
        /// <summary>Stations with pods on a Mercator.</summary>
        internal static int Stations => Spots.Length * 2;
        /// <summary>The drone's own origin in the pod's frame (metres).</summary>
        private static readonly Vector3 Drone = new Vector3(0f, -1.82f, 0.094f);
        // the pylon, in the pod's frame: from inside the wing down into the pod's roof
        private const float PylonTop = 0.86f, PylonBottom = -0.10f, PylonFront = 2.2f, PylonBack = -1.9f, PylonWidth = 0.5f;

        private const float PodMass = 820f, PodDrag = 0.45f, PodRcs = 0.005f, PodCost = 0.5f;
        private const float PylonMass = 120f, PylonDrag = 0.08f, PylonRcs = 0.001f;           // what stays
        internal const float RailDelay = 0.9f, RailLength = 4.6f, DoorsOpenFor = 2.5f, DoorSpeed = 1.3f, DoorCloseSpeed = 0.7f;

        private static GameObject? _shelf, _pieces;
        /// <summary>The arrestor arm of a drop bay, and of a pod (RecoveryArm.cs).</summary>
        internal static GameObject? Arm, PodArm;

        /// <summary>What the pods can do without: should an update of the game have moved something there, only that is missing.</summary>
        internal static void Besides(string what, Action add)
        {
            try { add(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Without {what}: they don't fit this version of the game: {e}"); }
        }

        internal static void Add(AircraftDefinition mercator)
        {
            var prefab = mercator.unitPrefab;
            _shelf = new GameObject("MercatorStealthPods prefabs") { hideFlags = HideFlags.HideAndDontSave };
            _shelf.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_shelf);
            Model.Load(prefab);
            Besides("the bays' sounds", () => Recordings.Find(prefab));
            Arm = RecoveryArm.Make(_shelf.transform, pod: false);
            PodArm = RecoveryArm.Make(_shelf.transform, pod: true);
            var weapons = prefab.GetComponentInChildren<WeaponManager>(true);
            if (weapons?.hardpointSets == null) throw new InvalidOperationException("the Mercator has no weapon stations");
            Hammerheads.Add(weapons.hardpointSets, _shelf.transform);
            var tip = Spots[0];
            var pylon = Pylon.Make(prefab, Part(prefab, tip.part + "_R").transform, tip.at, PylonTop, PylonBottom, PylonFront, PylonBack, PylonWidth, out string pylonNote);
            foreach (var source in Hammerheads.All)
            {
                var mount = Make(prefab, source, pylon);
                Plugin.Register(mount);
                Mounts.Add(mount);
            }

            StockSets = weapons.hardpointSets.Length;
            var options = new WeaponMount?[] { null }.Concat(Mounts).ToList();
            var stations = new List<HardpointSet>();
            foreach (var s in Spots)
            {
                stations.Add(Station(prefab, Part(prefab, s.part + "_L"), Vector3.Scale(s.at, new Vector3(-1f, 1f, 1f)), s.left, s.both, false, options));
                stations.Add(Station(prefab, Part(prefab, s.part + "_R"), s.at, s.right, s.both, true, options));
            }
            weapons.hardpointSets = weapons.hardpointSets.Concat(stations).ToArray();
            Pad(mercator.aircraftParameters?.DefaultPlayerLoadout, weapons.hardpointSets.Length);
            foreach (var s in mercator.aircraftParameters?.StandardLoadouts ?? new StandardLoadout[0]) Pad(s?.loadout, weapons.hardpointSets.Length);
            Besides("the computer's motherships", () => CarrierPilot.Loadouts(mercator, weapons.hardpointSets));
            Plugin.Log.LogInfo($"C-75 Mercator: \"{TipSets}\" and \"{InnerSets}\" added ({string.Join(", ", Mounts.Select(m => m.mountName))}); {pylonNote}");
        }

        /// <summary>Loadouts made for the stock stations get empty ones for the new.</summary>
        internal static void Pad(Loadout? loadout, int length)
        {
            if (loadout?.mounts == null || loadout.mounts.Count == 0) return;
            while (loadout.mounts.Count < length) loadout.mounts.Add(Loadout.Mount.Empty);
        }

        private static UnitPart Part(GameObject prefab, string name) =>
            prefab.GetComponentsInChildren<UnitPart>(true).FirstOrDefault(p => p != null && p.name == name) ?? throw new InvalidOperationException($"the Mercator has no {name}");

        internal static MeshFilter? Hull(GameObject prefab) =>
            prefab.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh != null && f.sharedMesh.name == PodModel.HullName);

        private static HardpointSet Station(GameObject prefab, UnitPart part, Vector3 at, string name, string both, bool pairs, List<WeaponMount?> options)
        {
            var point = new GameObject(name.Replace(' ', '_')).transform;
            point.SetParent(part.transform, false);
            if (point.parent != part.transform) throw new InvalidOperationException("the game would not take a new hardpoint on the wing");
            point.gameObject.layer = part.gameObject.layer;
            point.SetPositionAndRotation(prefab.transform.TransformPoint(at), prefab.transform.rotation);
            var hardpoint = new Hardpoint
            {
                transform = point, part = part, bayDoors = new BayDoor[0], doorOpenDuration = DoorsOpenFor,
                BuiltInWeapons = new Weapon[0], BuiltInTurrets = new Turret[0], HardpointIndex = -1,
            };
            var pylons = AccessTools.Field(typeof(Hardpoint), "pylonOptions");
            pylons.SetValue(hardpoint, Array.CreateInstance(pylons.FieldType.GetElementType(), 0));
            return new HardpointSet
            {
                name = name, SymmetryWithPrev = pairs, SymmetryName = both, precludingHardpointSets = new List<byte>(),
                weaponOptions = options.Cast<WeaponMount>().ToList(), hardpoints = new List<Hardpoint> { hardpoint },
            };
        }

        private static WeaponMount Make(GameObject mercator, WeaponMount source, GameObject pylon)
        {
            var key = source.jsonKey + KeySuffix;
            var root = new GameObject(key) { layer = PhysicsLayers.CockpitAndExternal };
            root.transform.SetParent(_shelf!.transform, false);

            var pod = PodModel.Make(mercator, _shelf.transform, root.transform, DoorSpeed, DoorCloseSpeed);     // big doors: 0.8 s to open

            var p = UnityEngine.Object.Instantiate(pylon, root.transform);
            p.name = "Pylon";
            p.transform.localPosition = Vector3.zero;
            p.transform.localRotation = Quaternion.identity;

            // the pod's own skin, in the paint of the aircraft it hangs on
            var dress = root.AddComponent<PodPaint>();
            (dress.Pylon, dress.Skins) = (p.GetComponent<MeshRenderer>(), PodSkin.Dress(mercator, root.transform, pod));

            if (_pieces == null) _pieces = PodPieces.Make(pod, _shelf.transform);

            // the pylon takes the aircraft's livery, as its wing does
            var paint = root.AddComponent<ColorableMount>();
            AccessTools.Field(typeof(ColorableMount), "colorableRenderers").SetValue(paint, new Renderer[0]);
            AccessTools.Field(typeof(ColorableMount), "skinnableRenderers").SetValue(paint, new Renderer[] { p.GetComponent<MeshRenderer>() });

            // the drone: the drop bay's own, set in the pod
            var drone = UnityEngine.Object.Instantiate(source.prefab, root.transform);
            drone.name = "Drone";
            var unit = drone.GetComponentInChildren<MountedUnit>(true);
            var spawn = ((AircraftDefinition)unit.definition).spawnOffset;
            drone.transform.localPosition = Drone - Vector3.up * spawn.y;                      // MountedUnit draws and spawns it that much higher
            drone.transform.localRotation = Quaternion.identity;
            Set(unit, "angle", Vector3.zero);
            Set(unit, "railDelay", RailDelay);
            Set(unit, "railLength", RailLength);
            // what is shot at is the drone in the pod; gone with it (what the shots do: PodHitPatch)
            var box = unit.gameObject.AddComponent<BoxCollider>();
            box.center = unit.transform.InverseTransformPoint(root.transform.TransformPoint(new Vector3(0f, -1.25f, 0f)));
            box.size = new Vector3(3.1f, 2.4f, 10.8f);
            unit.gameObject.layer = PhysicsLayers.CockpitAndExternal;

            var release = root.AddComponent<PodRelease>();
            (release.Drone, release.Pod, release.Debris) = (unit, pod.transform, _pieces);
            (release.Mass, release.Drag, release.Rcs) = (PodMass - PylonMass, PodDrag - PylonDrag, PodRcs - PylonRcs);

            var mount = UnityEngine.Object.Instantiate(source);
            mount.name = key;
            mount.jsonKey = key;
            mount.prefab = root;
            mount.mountName = source.mountName;                                                // the station says it is a pod
            mount.emptyMass = PodMass;
            mount.mass = PodMass + unit.definition.mass;
            mount.emptyDrag = mount.drag = PodDrag;
            mount.emptyRCS = mount.RCS = PodRcs;
            mount.emptyCost = source.emptyCost + PodCost;
            mount.dontAutomaticallyAddToEncyclopedia = true;
            return mount;
        }

        private static void Set(MountedUnit unit, string field, object value) => AccessTools.Field(typeof(MountedUnit), field).SetValue(unit, value);

        /// <summary>A station for pods.</summary>
        internal static bool Is(HardpointSet set) => Spots.Any(s => s.left == set.name || s.right == set.name);
        /// <summary>The wings' drones go before the bays': the wingtips' first, left and right by turns.</summary>
        internal static int Turn(string station)
        {
            int k = Array.FindIndex(Spots, s => s.left == station || s.right == station);
            return k < 0 ? 0 : (k - Spots.Length) * 2 + (Spots[k].right == station ? 1 : 0);
        }
        internal static bool Ours(Loadout.Mount mount) => mount.WeaponMount != null && Mounts.Contains(mount.WeaponMount);
    }

    /// <summary>The drone opens its hardpoint's bay doors: on these stations, the pod's.</summary>
    [HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.SpawnMount))]
    internal static class PodDoorsPatch
    {
        private static void Postfix(Hardpoint __instance, Aircraft aircraft, Loadout.Mount mount, GameObject __result)
        {
            if (__result == null || !StealthPods.Ours(mount)) return;
            __instance.bayDoors = __result.GetComponentsInChildren<BayDoor>(true);
            __instance.doorOpenDuration = StealthPods.DoorsOpenFor;
            __result.GetComponent<PodRelease>()?.Attach(aircraft, __instance);
            var set = aircraft != null && aircraft.weaponManager != null ? aircraft.weaponManager.hardpointSets.FirstOrDefault(s => s != null && s.hardpoints.Contains(__instance)) : null;
            int turn = set != null ? StealthPods.Turn(set.name) : -1;             // -4 .. -1
            foreach (var unit in __result.GetComponentsInChildren<MountedUnit>(true)) unit.priority = turn;
            if (__result.GetComponent<PodPaint>() is PodPaint paint) paint.Place = turn + StealthPods.Stations;
        }
    }

    /// <summary>
    /// The game swaps a loadout that doesn't have as many entries as the aircraft has stations for the default one. Mercator
    /// loadouts from before the pods, or from when there was one under each wing (missions, the last one flown), keep what they
    /// had, with the new stations empty.
    /// </summary>
    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.InitializeWeaponManager))]
    internal static class OldLoadoutPatch
    {
        private static void Prefix(WeaponManager __instance)
        {
            var aircraft = AccessTools.Field(typeof(WeaponManager), "aircraft").GetValue(__instance) as Aircraft;
            if (StealthPods.StockSets > 0 && aircraft != null && aircraft.definition != null && aircraft.definition.jsonKey == Plugin.MercatorKey && aircraft.loadout?.mounts?.Count >= StealthPods.StockSets)
                StealthPods.Pad(aircraft.loadout, __instance.hardpointSets.Length);
        }
    }
}
