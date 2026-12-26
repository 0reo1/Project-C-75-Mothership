// The mod's own mission, "C-75 Mothership", in the game's list of single-player missions: the player starts in the air in a Mercator with
// a drone of six classes, and there is a column, an air defence, boats and aircraft for them. It is written in src/showcase.json, made by
// tools/showcase.py. The game reads its built-in missions from its own files; this one is handed to it when it asks for them.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class Showcase
    {
        internal const string Name = "C-75 Mothership";
        private static string? _json;
        private static Sprite? _picture;

        internal static bool Mine(MissionGroup group) => Loaded.Done && group == MissionGroup.BuiltIn;

        internal static string Json()
        {
            if (_json != null) return _json;
            using var s = typeof(Showcase).Assembly.GetManifestResourceStream("showcase.json") ?? throw new System.InvalidOperationException("the showcase mission isn't in the plugin");
            using var r = new StreamReader(s);
            return _json = r.ReadToEnd();
        }

        internal static Sprite Picture_()
        {
            if (_picture != null) return _picture;
            var px = Picture.Read("showcase.jpg", out int w, out int h);
            return _picture = Sprite.Create(Picture.Make("C-75 Mothership mission", px, w, h, linear: false), new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f));
        }
    }

    [HarmonyPatch(typeof(MissionGroup.ResourceGroup), nameof(MissionGroup.ResourceGroup.GetMissions))]
    internal static class ShowcaseListPatch
    {
        private static void Postfix(MissionGroup.ResourceGroup __instance, ref IEnumerable<MissionKey> __result) { if (Showcase.Mine(__instance)) __result = __result.Append(new MissionKey(Showcase.Name, __instance)).ToArray(); }
    }

    [HarmonyPatch(typeof(MissionGroup.ResourceGroup), nameof(MissionGroup.ResourceGroup.TryGetJson))]
    internal static class ShowcaseJsonPatch
    {
        private static bool Prefix(MissionGroup.ResourceGroup __instance, MissionKey key, ref string json, ref bool __result)
        {
            if (key.Key != Showcase.Name || !Showcase.Mine(__instance)) return true;
            (json, __result) = (Showcase.Json(), true);
            return false;
        }
    }

    [HarmonyPatch(typeof(MissionGroup.ResourceGroup), nameof(MissionGroup.ResourceGroup.GetPreview))]
    internal static class ShowcasePicturePatch
    {
        private static bool Prefix(MissionGroup.ResourceGroup __instance, string key, ref UniTask<Sprite> __result)
        {
            if (key != Showcase.Name || !Showcase.Mine(__instance)) return true;
            __result = UniTask.FromResult(Showcase.Picture_());
            return false;
        }
    }
}
