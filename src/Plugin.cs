// C-75 Mothership: the C-75 Mercator as a carrier for Q-4D Hammerheads.
//
// The Mercator carries Hammerheads in its drop bays only, two to a pair of bays, and the nose laser's capacitor takes one
// of the pairs. This adds two stations under each outer wing, clear of the engines and of each other ("Wingtip Stealth Pods"
// and "Inner Wing Stealth Pods" in the loadout menu; the menu's split button loads the two sides differently). Each offers every
// class of Hammerhead: the game's A2A and A2G, and this mod's own (Hammerheads.cs), some with weapons of their own (Missiles.cs),
// in a pod with doors that open to let the drone go (StealthPods.cs); then the empty pod breaks away (PodRelease.cs).
//
// Hammerheads a Mercator launches are steered clear of it (Departure.cs) and kept out of the ground (GroundGuard.cs), do what
// its pilot orders (Flight.cs, EscortPilot.cs; the wheel in Wheel.cs, the list on the screen in StatusPanel.cs), and come back to its
// bays and pods, onto an arrestor arm, to be rearmed (Recovery.cs).
//
// Everything is added at the end of the game's loading screen (Loaded.cs). BepInEx is all it needs; with Blueprinter it goes in
// after that one's mods. New mounts are registered the way Blueprinter registers a blueprint's mounts (encyclopedia list, key
// lookup, network index), so loadouts save and load. If the game has changed too much for it, the main menu says so (Missing.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    [BepInPlugin(Guid, "C-75 Mothership", Version)]
    [BepInDependency("com.nikkorap.blueprinter", BepInDependency.DependencyFlags.SoftDependency)]     // not needed; where it is, it comes first
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "c75.mothership", Version = "1.1.1";
        private const string Game = "0.35";                                     // the version it is made for
        internal const string MercatorKey = "CargoJet1", DroneKey = "UCAV1";    // C-75 Mercator, Q-4D Hammerhead

        internal static ManualLogSource Log = null!;
        internal static ConfigEntry<bool> SelfTestRun = null!, SelfTestQuit = null!;
        internal static ConfigEntry<string> SelfTestParts = null!;
        internal static ConfigEntry<bool> Recovery = null!, Status = null!, Guard = null!;
        internal static ConfigEntry<float> ReloadSeconds = null!, HuntRadius = null!;
        internal static ConfigEntry<KeyCode> WheelKey = null!;
        internal static Encyclopedia? Enc;
        /// <summary>It was added, or that failed: once.</summary>
        internal static bool Tried { get; private set; }

        private void Awake()
        {
            Log = Logger;
            Recovery = Config.Bind("Recovery", "Enabled", true, "Hammerheads a Mercator launched come back to it when they are done, and are rearmed aboard: twice in each drop bay, once in each wing pod, which breaks away when that is used. Off: they land at air bases, as in the game, and a pod breaks away with its first launch. The host's setting counts.");
            ReloadSeconds = Config.Bind("Recovery", "ReloadSeconds", 60f, new ConfigDescription("Seconds a recovered Hammerhead takes to be refuelled, rearmed and ready again.", new AcceptableValueRange<float>(5f, 600f)));
            WheelKey = Config.Bind("Orders", "WheelKey", KeyCode.C, "Hold this key in a Mercator for the wheel of orders to its Hammerheads; choose with the mouse, or with the number keys 1 to 6, and let go. Tapped, it stays open: tap again to give the order. (The wheel is also in the game's own radial menu, under Hammerheads: on a gamepad, hold D-Pad Left. In the outside views that opens it directly.)");
            HuntRadius = Config.Bind("Orders", "HuntRadius", 40f, new ConfigDescription("How far from their Mercator Hammerheads look for targets of their own when they hunt freely (km). 0: anywhere, as in the game. The host's setting counts.", new AcceptableValueRange<float>(0f, 200f)));
            Status = Config.Bind("Orders", "ShowStatus", true, "The list of your Hammerheads on the screen while you fly a Mercator: what each is doing, its weapons and fuel, and the reloads left aboard.");
            Guard = Config.Bind("Orders", "GroundGuard", true, "Hammerheads launched from a Mercator pull up before they fly into the ground. The host's setting counts.");
            SelfTestRun = Config.Bind("Developer", "SelfTest", false,
                "Once, in the next single-player mission: fly a Mercator with the pods, check them, launch the drones, take pictures (BepInEx/MercatorStealthPods-selftest). Turns itself off.");
            SelfTestQuit = Config.Bind("Developer", "SelfTestQuit", true, "Quit the game when the self-test is done.");
            SelfTestParts = Config.Bind("Developer", "SelfTestParts", "all", "Which parts of the self-test to run, separated by commas: menu, old, kit, livery, strike, launch, smooth, recover, rearm, orders, obey, obeyhome, focus, aimed, wheel, escort, shield, radar, ground, manoeuvre, fly, takeoff; or all. (Alone: encyclopedia; twohost and twojoin.)");

            // on an object of its own, which nothing in the game can take away (BepInEx's is open to that by default)
            var home = new GameObject("C-75 Mothership") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(home);
            home.AddComponent<SelfTest>();
            home.AddComponent<PaintShop>();
            home.AddComponent<Loaded.Net>();
            home.AddComponent<Wheel>();
            var harmony = new Harmony(Guid);
            // what the pods and the way home need: without these nothing is added at all
            try { foreach (var patch in new[] { typeof(PodDoorsPatch), typeof(OldLoadoutPatch), typeof(DroneLaunchedPatch), typeof(DepartureSteeringPatch), typeof(ArmFittedPatch), typeof(DeckMessagePatch), typeof(HomewardPatch), typeof(LaunchOrderPatch), typeof(KeepSimplePatch), typeof(Loaded.VersionPatch), typeof(Loaded.ServerPatch), typeof(Loaded.MenuPatch) }) harmony.PatchAll(patch); }
            catch (Exception e)
            {
                harmony.UnpatchSelf();
                Tried = true;
                Unfit(e);
                return;
            }
            // the rest can each be missing (an update of the game may move something) without taking the others with it
            foreach (var patch in new[] { typeof(TargetChoicePatch), typeof(ShotsPatch), typeof(OrderMessagePatch), typeof(LaserChoicePatch), typeof(LaserSafetyPatch), typeof(WheelActionsPatch), typeof(WheelAllowedPatch), typeof(WheelTriggerPatch), typeof(WheelUpdatePatch), typeof(WheelInUsePatch), typeof(WheelViewPatch), typeof(Loaded.LinePatch) })
                try { harmony.PatchAll(patch); }
                catch (Exception e) { Log.LogError($"{patch.Name} doesn't fit this version of the game: {e.Message}"); }
        }

        private static void Unfit(Exception e)
        {
            Log.LogError(e);
            string game = Application.version.Split('_')[0];
            Missing.Say(game.StartsWith(Game)
                ? $"C-75 Mothership {Version} couldn't be added to the game.\nLook for a newer version on its GitHub page. The reason is in BepInEx\\LogOutput.log."
                : $"C-75 Mothership {Version} is made for game version {Game}. This is {game}.\nLook for a newer version on its GitHub page.");
        }

        /// <summary>The game has loaded, and Blueprinter's mods, if there are any (Loaded.cs).</summary>
        internal static void Add()
        {
            if (Tried || !Loaded.Ready) return;                                 // (not ready: the game broke its loading off, and will do it again)
            Tried = true;
            try
            {
                Enc = Encyclopedia.i;
                if (!Encyclopedia.Lookup.TryGetValue(MercatorKey, out var unit) || !(unit is AircraftDefinition mercator) || mercator.unitPrefab == null)
                    throw new InvalidOperationException($"the game has no C-75 Mercator ({MercatorKey})");
                StealthPods.Add(mercator);
                NuclearOption.Networking.NetworkManagerNuclearOption.i.SetModdedServer(true);
                Loaded.Done = true;
            }
            catch (Exception e) { Unfit(e); }
        }

        /// <summary>A new mount, registered as Blueprinter registers a blueprint's mounts.</summary>
        internal static void Register(WeaponMount mount)
        {
            mount.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Enc!.weaponMounts.Add(mount);
            mount.Initialize();
            Encyclopedia.WeaponLookup[mount.jsonKey] = mount;
            Index(mount);
        }

        /// <summary>A new missile, likewise; the game registers its prefab with the network when a game starts.</summary>
        internal static void Register(MissileDefinition missile)
        {
            missile.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Enc!.missiles.Add(missile);
            missile.CacheMass();
            Encyclopedia.Lookup[missile.jsonKey] = missile;
            Index(missile);
        }

        private static void Index(INetworkDefinition item)
        {
            Loaded.Changed = true;
            if (Enc!.IndexLookup == null) return;
            item.LookupIndex = Enc.IndexLookup.Count;
            Enc.IndexLookup.Add(item);
        }

        /// <summary>A method of the game whose name ends in a number that can change with an update, found by what comes before.</summary>
        internal static System.Reflection.MethodBase Generated(Type type, string start) =>
            AccessTools.GetDeclaredMethods(type).FirstOrDefault(m => m.Name.StartsWith(start, StringComparison.Ordinal)) ?? throw new MissingMethodException(type.Name, start);
    }
}
