// When the mod goes in, and how one can tell that it did.
//
// It goes in as the last step of the game's loading screen: the game's lists of units and weapons are there, and Blueprinter,
// if a player has it, has put its mods into them. Nothing but BepInEx is needed. From then on
//   * the main menu says so, in a line under the game's own version;
//   * the version the game goes by has this mod's name added, as Blueprinter does for its mods. The game lists and joins only
//     games of its own version, and players with and without the mod, or with different versions of it, can't play together;
//   * games hosted with it are marked as modded in the game's list.
using System.Collections;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.BuildScripts;
using NuclearOption.DedicatedServer;
using NuclearOption.Networking;
using NuclearOption.SceneLoading;
using UnityEngine;
using UnityEngine.UI;

namespace MercatorStealthPods
{
    internal static class Loaded
    {
        /// <summary>The game's lists are no longer what they are without the mod; everything is in the game.</summary>
        internal static bool Changed, Done;
        /// <summary>The line on the main menu.</summary>
        internal static Text? Line { get; private set; }

        /// <summary>
        /// Whether the menu that asked for it is still there doesn't matter: for some mods Blueprinter opens a mission behind its loading
        /// screen, and by then it is another one.
        /// </summary>
        private static async UniTask After(UniTask loading)
        {
            await loading;
            Plugin.Add();
        }

        /// <summary>The game has everything that this mod adds to.</summary>
        internal static bool Ready => !MainMenu.ApplicationIsQuitting && Encyclopedia.WeaponLookup != null && Encyclopedia.Lookup != null && NetworkManagerNuclearOption.IsLoaded;

        /// <summary>The end of the loading screen. Last of all patches here, so it waits for what Blueprinter does at this point.</summary>
        [HarmonyPatch(typeof(MainMenuResourceLoader), nameof(MainMenuResourceLoader.FinishLoad))]
        internal static class MenuPatch
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(ref UniTask __result) => __result = After(__result);
        }

        /// <summary>A dedicated server starts its mission as soon as that is over: there it goes in just before, as Blueprinter's mods do.</summary>
        [HarmonyPatch(typeof(MainMenuResourceLoader), "FinishLoadTasks")]
        internal static class ServerPatch
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(ref UniTask __result)
            {
                if (GameManager.IsHeadless || DedicatedServerManager.AutoRun || CommandLineArgParser.ForceSteamServerInit) __result = After(__result);
            }
        }

        /// <summary>
        /// The net under it: should the end of the loading screen pass by unnoticed, because another mod stands in the way there, it goes in
        /// a few seconds later. Only on the main menu, and not while Blueprinter is still at work: every player must have the same things in
        /// the same order.
        /// </summary>
        internal sealed class Net : MonoBehaviour
        {
            private float _since = -1f;
            private System.Reflection.PropertyInfo? _blueprinter;

            private void Start() => _blueprinter = AccessTools.TypeByName("Blueprinter.Api")?.GetProperty("CurrentState");

            private void Update()
            {
                if (Plugin.Tried) { Destroy(this); return; }
                if (MainMenu.State != MainMenu.LoadingState.Loaded || GameManager.gameState != GameState.Menu || !Ready || Busy()) { _since = -1f; return; }
                if (_since < 0f) _since = Time.unscaledTime;
                if (Time.unscaledTime - _since < 4f) return;
                Plugin.Log.LogInfo("The end of the loading screen wasn't noticed: adding everything now.");
                Plugin.Add();
            }

            private bool Busy()
            {
                var state = _blueprinter?.GetValue(null)?.ToString();
                return state != null && state != "Ready" && state != "Failed";
            }
        }

        [HarmonyPatch(typeof(Application), nameof(Application.version), MethodType.Getter)]
        internal static class VersionPatch
        {
            private static void Postfix(ref string __result) { if (Changed) __result += $"_{Plugin.Guid}-v{Plugin.Version}"; }
        }

        [HarmonyPatch(typeof(MainMenu), "Start")]
        internal static class LinePatch
        {
            private static void Postfix(MainMenu __instance) { if (!GameManager.IsHeadless) __instance.gameObject.AddComponent<Writer>(); }
        }

        private sealed class Writer : MonoBehaviour
        {
            private IEnumerator Start()
            {
                while (!Done) yield return null;                    // never, if it couldn't be added: Missing.cs tells
                var canvas = GetComponentInParent<Canvas>();
                var version = canvas == null ? null : canvas.rootCanvas.GetComponentsInChildren<Text>()
                    .FirstOrDefault(t => t.name == "VersionNumber" && t.transform.parent.GetComponent<VerticalLayoutGroup>() != null);
                if (version == null) { Plugin.Log.LogWarning("The main menu has no line with the game's version to write under."); yield break; }
                Line = Instantiate(version, version.transform.parent);
                Line.name = "C-75 Mothership version";
                Line.transform.SetSiblingIndex(version.transform.GetSiblingIndex() + 1);
                Line.text = "C-75 Mothership " + Plugin.Version;
                Line.color = new Color(0.51f, 0.81f, 0.85f);
            }
        }
    }
}
