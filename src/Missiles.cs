// The mod's own missile, the ARAD-58: a copy of the game's ARAD-116, slimmer and shorter, because that one is half a metre too long
// for the Hammerhead's bays (four slots, 30 cm wide and just under 4 m long). Less range, a smaller warhead; model, seeker and
// effects are the game's. To the game it is a unit of its own: in the encyclopedia, on the map, in the kill messages, over the network.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mirage;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class Missiles
    {
        internal const string Arad = "Msp_ARAD58";

        private static void Set(object on, string field, object value)
        {
            var f = AccessTools.Field(on.GetType(), field) ?? throw new MissingFieldException(on.GetType().Name, field);
            f.SetValue(on, value);
        }
        private static float Get(object on, string field) => (float)AccessTools.Field(on.GetType(), field).GetValue(on);

        internal static WeaponMount AradOne(Transform shelf)
        {
            var size = new Vector3(0.64f, 0.64f, 0.8f);
            var (_, info) = Copy(shelf, "ARM1", Arad, "ARAD-58", "Compact anti-radiation missile for a drone's weapon bay. It homes on radars, as the ARAD-116 does, from half as far.", size, 140f, 0.35f, missile =>
            {
                Set(missile, "finArea", Get(missile, "finArea") * 0.41f);
                Set(missile, "blastYield", 25f);
                foreach (var m in Motors(missile)) { Set(m, "thrust", Get(m, "thrust") * 0.34f); Set(m, "fuelMass", Get(m, "fuelMass") * 0.33f); }
                Set(Motors(missile).Last(), "burnTime", 7f);
            });
            info.pK = 0.6f;
            var need = info.targetRequirements;
            need.maxRange = 32000f;
            info.targetRequirements = need;
            return Mount(shelf, "AAM2_single_internal", Arad + "_internal", info, size, new[] { new Vector3(0f, -0.067f, 0.3f) }, ModelOf("ARM1"));
        }

        private static IEnumerable<object> Motors(Missile missile) => ((Array)AccessTools.Field(typeof(Missile), "motors").GetValue(missile)).Cast<object>();

        /// <summary>One of the game's missiles as another: prefab, definition and weapon.</summary>
        private static (MissileDefinition, WeaponInfo) Copy(Transform shelf, string from, string key, string name, string description, Vector3 size, float weight, float cost, Action<Missile> change)
        {
            var stock = Encyclopedia.Lookup.TryGetValue(from, out var u) && u is MissileDefinition m ? m : throw new InvalidOperationException($"the game has no {from}");
            var prefab = UnityEngine.Object.Instantiate(stock.unitPrefab, shelf);
            prefab.name = key;
            prefab.transform.localScale = Vector3.Scale(prefab.transform.localScale, size);
            // its own number for the network: from its name, so that it is the same on every machine
            Set(prefab.GetComponent<NetworkIdentity>(), "_prefabHash", Number(key));
            var missile = prefab.GetComponent<Missile>();
            var def = UnityEngine.Object.Instantiate(stock);
            (def.name, def.jsonKey, def.unitName, def.description, def.unitPrefab) = (key, key, name, description, prefab);
            (def.length, def.width, def.height, def.value, def.dontAutomaticallyAddToEncyclopedia) = (stock.length * size.z, stock.width * size.x, stock.height * size.y, cost, true);
            var info = UnityEngine.Object.Instantiate(missile.GetWeaponInfo());
            (info.name, info.weaponName, info.shortName, info.description, info.weaponPrefab, info.maxSpeed, info.hideFlags) = (key + "_info", name, name, description, prefab, -1f, HideFlags.DontUnloadUnusedAsset);
            missile.definition = def;
            Set(missile, "info", info);
            Set(missile, "mass", weight);
            change(missile);
            Plugin.Register(def);
            return (def, info);
        }

        private static int Number(string name)
        {
            uint h = 2166136261;
            foreach (char c in name) h = (h ^ c) * 16777619;
            return h == 0 ? 1 : unchecked((int)h);
        }

        private static (Mesh, Material[]) ModelOf(string missile)
        {
            var prefab = Encyclopedia.Lookup[missile].unitPrefab;
            return (prefab.GetComponent<MeshFilter>().sharedMesh, prefab.GetComponent<MeshRenderer>().sharedMaterials);
        }

        /// <summary>A mount for a weapon bay, from one of the game's with a single missile in it: that one, resized, at each of the places.</summary>
        private static WeaponMount Mount(Transform shelf, string from, string key, WeaponInfo info, Vector3 size, Vector3[] places, (Mesh mesh, Material[] materials)? model = null)
        {
            var stock = Encyclopedia.WeaponLookup.TryGetValue(from, out var w) && w != null && w.prefab != null ? w : throw new InvalidOperationException($"the game has no {from}");
            var prefab = UnityEngine.Object.Instantiate(stock.prefab, shelf);
            prefab.name = key;
            var first = prefab.GetComponentInChildren<MountedMissile>(true);
            first.info = info;
            first.transform.localScale = Vector3.Scale(first.transform.localScale, size);
            if (model is (Mesh mesh, Material[] materials))
                foreach (var f in first.GetComponentsInChildren<MeshFilter>(true)) { f.sharedMesh = mesh; if (f.TryGetComponent<MeshRenderer>(out var r)) r.sharedMaterials = materials; }
            for (int i = places.Length - 1; i >= 0; i--)
            {
                var one = i == 0 ? first : UnityEngine.Object.Instantiate(first, first.transform.parent);
                one.name = $"{key} {i + 1}";
                one.transform.localPosition = places[i];
            }
            var mount = UnityEngine.Object.Instantiate(stock);
            (mount.name, mount.jsonKey, mount.mountName, mount.prefab, mount.info, mount.ammo, mount.dontAutomaticallyAddToEncyclopedia) = (key, key, info.weaponName, prefab, info, places.Length, true);
            Plugin.Register(mount);
            return mount;
        }
    }
}
