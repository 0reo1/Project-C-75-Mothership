// Stealth pods for the C-75 Mercator's wings, each hiding a Q-4D Hammerhead.
//
// The Mercator carries Hammerheads in its drop bays only, two to a pair of bays, and the nose laser's capacitor takes one
// of the pairs. This adds two stations under each outer wing, clear of the engines and of each other ("Wingtip Stealth Pods"
// and "Inner Wing Stealth Pods" in the loadout menu; the menu's split button loads the two sides differently). Each offers every
// class of Hammerhead: the game's A2A and A2G, and this mod's own Gunfighter, Ground Strike and Jammer (Hammerheads.cs), in a pod with
// doors that open to let the drone go (StealthPods.cs); then the empty pod breaks away (PodRelease.cs). Hammerheads a
// Mercator launches are steered clear of it (Departure.cs), and come back to its bays and pods, onto an arrestor arm, to be
// rearmed (Recovery.cs).
//
// Everything is added once Blueprinter has loaded every blueprint. New mounts are registered the way Blueprinter registers
// a blueprint's mounts (encyclopedia list, key lookup, network index), so loadouts save and load.
using System;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    [BepInPlugin(Guid, "Mercator Stealth Pods", "1.0.0")]
    [BepInDependency("com.nikkorap.blueprinter")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "c75.mothership";
        internal const string MercatorKey = "CargoJet1";             // C-75 Mercator

        internal static ManualLogSource Log = null!;
        internal static ConfigEntry<bool> SelfTestRun = null!, SelfTestQuit = null!;
        internal static ConfigEntry<string> SelfTestParts = null!;
        internal static ConfigEntry<bool> Recovery = null!;
        internal static ConfigEntry<float> ReloadSeconds = null!;
        internal static Encyclopedia? Enc;
        private bool _done;

        private void Awake()
        {
            Log = Logger;
            Recovery = Config.Bind("Recovery", "Enabled", true, "Hammerheads a Mercator launched come back to it when they are done, and are rearmed aboard: twice in each drop bay, once in each wing pod, which breaks away when that is used. Off: they land at air bases, as in the game, and a pod breaks away with its first launch. The host's setting counts.");
            ReloadSeconds = Config.Bind("Recovery", "ReloadSeconds", 60f, new ConfigDescription("Seconds a recovered Hammerhead takes to be refuelled, rearmed and ready again.", new AcceptableValueRange<float>(5f, 600f)));
            SelfTestRun = Config.Bind("Developer", "SelfTest", false,
                "Once, in the next single-player mission: fly a Mercator with the pods, check them, launch the drones, take pictures (BepInEx/MercatorStealthPods-selftest). Turns itself off.");
            SelfTestQuit = Config.Bind("Developer", "SelfTestQuit", true, "Quit the game when the self-test is done.");
            SelfTestParts = Config.Bind("Developer", "SelfTestParts", "all", "Which parts of the self-test to run, separated by commas: menu, old, kit, livery, strike, launch, recover, manoeuvre, fly, takeoff; or all.");
            gameObject.AddComponent<SelfTest>();
            gameObject.AddComponent<PaintShop>();
            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(PodDoorsPatch));
            harmony.PatchAll(typeof(OldLoadoutPatch));
            harmony.PatchAll(typeof(DroneLaunchedPatch));
            harmony.PatchAll(typeof(DepartureSteeringPatch));
            foreach (var patch in new[] { typeof(ArmFittedPatch), typeof(DeckMessagePatch), typeof(HomewardPatch), typeof(LaunchOrderPatch), typeof(KeepSimplePatch) }) harmony.PatchAll(patch);
            Blueprinter.Api.StateChanged += OnBlueprinterState;
            OnBlueprinterState(Blueprinter.Api.CurrentState);
        }

        private void OnBlueprinterState(Blueprinter.Api.State state)
        {
            if (state != Blueprinter.Api.State.Ready || _done) return;
            _done = true;
            try
            {
                Enc = Encyclopedia.i;
                if (Encyclopedia.WeaponLookup == null || Encyclopedia.Lookup == null || Enc == null) { Log.LogError("The game's unit and weapon lists aren't loaded; nothing changed."); return; }
                if (!Encyclopedia.Lookup.TryGetValue(MercatorKey, out var unit) || !(unit is AircraftDefinition mercator) || mercator.unitPrefab == null)
                {
                    Log.LogError($"The C-75 Mercator ({MercatorKey}) wasn't found; nothing changed.");
                    return;
                }
                StealthPods.Add(mercator);
            }
            catch (Exception e) { Log.LogError($"Could not add the stealth pods: {e}"); }
        }

        /// <summary>A new mount, registered as Blueprinter registers a blueprint's mounts.</summary>
        internal static void Register(WeaponMount mount)
        {
            mount.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Enc!.weaponMounts.Add(mount);
            mount.Initialize();
            Encyclopedia.WeaponLookup[mount.jsonKey] = mount;
            if (Enc.IndexLookup != null)
            {
                ((INetworkDefinition)mount).LookupIndex = Enc.IndexLookup.Count;
                Enc.IndexLookup.Add(mount);
            }
        }
    }
}
