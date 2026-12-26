// The mod's own missiles, for the Hammerhead's bays (four slots, 30 cm wide and just under 4 m long). Copies of two of the game's,
// slimmer and shorter, with less range and a smaller warhead; model, seeker and effects are the game's:
//   ARAD-58   from the ARAD-116, against radars;
//   AGM-59    from the AGM-99, against ships;
//   AAM-32    from the AAM-36, against aircraft far away.
// To the game they are units of their own: in the encyclopedia, on the map, in the kill messages, over the network.
// And two of the game's own in mounts it doesn't have: GS25 without the bomb that carries them, and Eyeballs one behind the other.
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
        internal const string Arad = "Msp_ARAD58", Agm = "Msp_AGM59", Aam = "Msp_AAM32";
        private static readonly Vector3 Whole = Vector3.one;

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
            AntiRadar = info;
            var need = info.targetRequirements;
            need.maxRange = 32000f;
            info.targetRequirements = need;
            return Mount(shelf, "AAM2_single_internal", Arad + "_internal", info, size, new[] { new Vector3(0f, -0.067f, 0.3f) }, ModelOf("ARM1"));
        }

        internal static WeaponMount AgmOne(Transform shelf)
        {
            var size = new Vector3(0.72f, 0.72f, 0.85f);
            const float part = 0.38f;                                            // of its weight, and of all that goes with it
            var (_, info) = Copy(shelf, "AShM2", Agm, "AGM-59", "Compact anti-ship missile for a drone's weapon bay. It skims the waves as the AGM-99 does, from up to 40 km, with less than half its warhead.", size, 450f * part, 0.55f, missile =>
            {
                Set(missile, "finArea", Get(missile, "finArea") * part);
                Set(missile, "blastYield", 105f);
                foreach (var m in Motors(missile)) { Set(m, "thrust", Get(m, "thrust") * part); Set(m, "fuelMass", 21f); Set(m, "burnTime", 170f); }
                var seeker = missile.GetComponent<OpticalSeekerCruiseMissile>();
                object boost = AccessTools.Field(typeof(OpticalSeekerCruiseMissile), "terminalBoost").GetValue(seeker);
                Set(boost, "Amount", Get(boost, "Amount") * part);
                Set(seeker, "terminalBoost", boost);
            });
            (info.pK, info.blastDamage, info.pierceDamage, info.massPerRound, info.costPerRound) = (0.9f, 85f, 100f, 450f * part, 0.55f);
            AntiShip = info;
            var need = info.targetRequirements;
            need.maxRange = 40000f;
            info.targetRequirements = need;
            return Mount(shelf, "AShM2_internal_single", Agm + "_internal", info, size, new[] { new Vector3(0f, -0.11f, 0f) }, weight: 450f * part);
        }

        internal static WeaponMount AamOne(Transform shelf)
        {
            var size = new Vector3(0.7f, 0.7f, 0.92f);
            const float part = 0.45f;
            var (_, info) = Copy(shelf, "AAM4", Aam, "AAM-32 Sabre", "Compact long-range air-to-air missile for a drone's weapon bay. It homes by radar as the AAM-36 does, and reaches a little over half as far.", size, 200f * part, 0.95f, missile =>
            {
                Set(missile, "finArea", Get(missile, "finArea") * part);
                Set(missile, "blastYield", Get(missile, "blastYield") * part);
                foreach (var m in Motors(missile)) { Set(m, "thrust", Get(m, "thrust") * part); Set(m, "fuelMass", Get(m, "fuelMass") * part); }
                var last = Motors(missile).Last();
                Set(last, "burnTime", Get(last, "burnTime") * 0.6f);
                Set(last, "fuelMass", Get(last, "fuelMass") * 0.6f);
            });
            (info.shortName, info.pK, info.massPerRound, info.costPerRound) = ("AAM-32", 1.3f, 200f * part, 0.95f);
            var need = info.targetRequirements;
            (need.maxRange, need.minRange) = (55000f, 3000f);
            info.targetRequirements = need;
            return Mount(shelf, "AAM4_single_internal", Aam + "_internal", info, size, new[] { new Vector3(0f, -0.1f, 0f) }, weight: 200f * part);
        }

        /// <summary>The game's 250 kg glide bomb, 11 cm higher in its bay: the game has it in the outer bays only, and the inner ones are lower, so that it stuck out through their doors.</summary>
        internal static WeaponMount GlideOne(Transform shelf)
        {
            const string from = "bomb_250_glide_internal";
            var info = Encyclopedia.WeaponLookup.TryGetValue(from, out var w) && w != null && w.info != null ? w.info : throw new InvalidOperationException($"the game has no {from}");
            return Mount(shelf, from, "Msp_Glide250_internal", info, Whole, new[] { new Vector3(0f, -0.09f, 0f) });
        }

        internal const string Small = "Msp_GS25_info";
        /// <summary>
        /// The game's pilots let everything that glides go when it could just get there with its large bombs' wings: five metres on for one down. These small ones have none, and were let
        /// go 10 and 12 km away: they flew on level, slower and slower, until their own seeker gave them up in the middle of the air. So their pilot waits until it is near enough: two
        /// metres on for one down, with what its speed is worth. (Let go 9.7 km away from 2600 m up they fell short, from 8.9 km they got there.)
        /// </summary>
        [HarmonyPatch(typeof(AIPilotCombatModes), "UseGlideBombs")]
        internal static class NotYetPatch
        {
            private static bool Prefix(bool enterMode, bool checkMode, Aircraft ___aircraft, Unit ___currentTarget, WeaponInfo ___currentWeaponInfo, float ___targetDist, float ___targetAngle, ControlInputs ___controlInputs, ref bool ___followTerrain, ref float ___aimEffort)
            {
                if (enterMode || !checkMode || ___currentWeaponInfo == null || ___currentWeaponInfo.name != Small || ___currentTarget == null || ___currentTarget.disabled || ___aircraft == null) return true;
                float worth = ___aircraft.GlobalPosition().y - ___currentTarget.GlobalPosition().y + ___aircraft.speed * ___aircraft.speed * 0.03f;
                if (worth > ___targetDist * 0.5f) return true;
                (___followTerrain, ___aimEffort, ___controlInputs.throttle) = (___targetAngle > 20f, 0.5f, 1f);      // on towards it, as the game has it
                return false;
            }
        }

        /// <summary>Three GS25 in a row. The game knows them only as what a bomb lets go; its pilots use them as they use glide bombs: from above, one for each target near the first.</summary>
        internal static WeaponMount Gs25(Transform shelf)
        {
            var info = UnityEngine.Object.Instantiate(((MissileDefinition)Encyclopedia.Lookup["submunition1"]).unitPrefab.GetComponent<Missile>().GetWeaponInfo());
            (info.name, info.glideBomb, info.massPerRound, info.maxSpeed, info.hideFlags) = (Small, true, 25f, -1f, HideFlags.DontUnloadUnusedAsset);
            var need = info.targetRequirements;
            (need.minOwnerSpeed, need.maxRange, need.minRange) = (0f, 8000f, 800f);
            info.targetRequirements = need;
            return Mount(shelf, "AGM1_single_internal", "Msp_GS25_internalx3", info, Whole, new[] { new Vector3(0f, -0.12f, 0.8f), new Vector3(0f, -0.12f, 0f), new Vector3(0f, -0.12f, -0.8f) }, ModelOf("submunition1"), 75f);
        }

        /// <summary>Two Eyeballs one behind the other. One is enough for a target: it goes there to look, not to destroy it.</summary>
        internal static WeaponMount Eyeballs(Transform shelf)
        {
            var info = UnityEngine.Object.Instantiate(((MissileDefinition)Encyclopedia.Lookup["AGM_scanner1"]).unitPrefab.GetComponent<Missile>().GetWeaponInfo());
            (info.name, info.pK, info.hideFlags) = ("Msp_Eyeball_info", 1000f, HideFlags.DontUnloadUnusedAsset);
            Eye = info;
            return Mount(shelf, "AGM1_single_internal", "Msp_Eyeball_internalx2", info, Whole, new[] { new Vector3(0f, -0.1f, 0.88f), new Vector3(0f, -0.1f, -0.88f) }, ModelOf("AGM_scanner1"), 100f);
        }
        internal const string Pierce = "Msp_WaspP", Burst = "Msp_WaspE";
        internal const float WaspTime = 240f;                                   // seconds its engine runs

        /// <summary>
        /// Three Wasps one behind the other (Wasp.cs, WaspModel.cs). They fly like the game's ALM-C450, whose copy they are, a fortieth of its weight, with the
        /// eyes of the Eyeball. One kind has the ATP-1's tip, that goes through any armour; the other bursts.
        /// </summary>
        internal static WeaponMount Wasps(Transform shelf, bool piercing)
        {
            WaspModel.Cut();
            const float weight = 22f, part = weight / 900f;
            string key = piercing ? Pierce : Burst, name = piercing ? "Wasp-P" : "Wasp-E";
            var like = Encyclopedia.Lookup[piercing ? "AGM2" : "AGM1"].unitPrefab.GetComponent<Missile>();
            var eyes = Encyclopedia.Lookup["AGM_scanner1"].unitPrefab.GetComponent<TargetDetector>();
            var (def, info) = Copy(shelf, "CruiseMissile1", key, name, piercing
                ? "Small jet drone for one flight, from a Hammerhead's weapon bay. It flies low, finds its own target, and goes through the armour of any tank."
                : "Small jet drone for one flight, from a Hammerhead's weapon bay. It flies low, finds its own target, and bursts there: for trucks, launchers and guns.", Whole, weight, 0.07f, missile =>
            {
                var g = missile.gameObject;
                Set(missile, "finArea", Get(missile, "finArea") * part);
                Set(missile, "blastYield", piercing ? 4f : 24f);
                Set(missile, "pierceDamage", piercing ? 2500f : 350f);
                foreach (var m in Motors(missile)) { Set(m, "thrust", Get(m, "thrust") * part * 0.4f); Set(m, "fuelMass", 5f); Set(m, "burnTime", WaspTime); Set(m, "delayTimer", 0.7f); }
                var (left, right) = WaspModel.Put(g, folded: true);
                var fins = AccessTools.Field(typeof(Missile), "foldingFins"); var fin = fins.FieldType.GetElementType()!; var both = Array.CreateInstance(fin, 2);
                foreach (bool l in new[] { true, false }) { object f = Activator.CreateInstance(fin); Set(f, "fin", l ? left : right); Set(f, "foldAngle", WaspModel.Fold(l)); Set(f, "deployAngle", Vector3.zero); Set(f, "deploySpeed", 1.6f); both.SetValue(f, l ? 0 : 1); }
                fins.SetValue(missile, both);
                // what is seen of its end: the small missiles' explosions
                object head = AccessTools.Field(typeof(Missile), "warhead").GetValue(missile), small = AccessTools.Field(typeof(Missile), "warhead").GetValue(like);
                foreach (string e in new[] { "airEffect", "armorEffect", "terrainEffect", "waterSurfaceEffect", "underwaterEffect", "fizzleEffect" }) Set(head, e, AccessTools.Field(head.GetType(), e).GetValue(small));
                foreach (var m in Motors(missile)) { var gone = AccessTools.Field(m.GetType(), "destructEffects"); gone.SetValue(m, Array.CreateInstance(gone.FieldType.GetElementType()!, 0)); }
                if (g.GetComponent<CapsuleCollider>() is CapsuleCollider c) (c.radius, c.height, c.center) = (0.1f, WaspModel.Long * 0.92f, Vector3.zero);
                foreach (var s in g.GetComponentsInChildren<AudioSource>(true)) (s.volume, s.maxDistance) = (s.volume * 0.3f, s.maxDistance * 0.4f);
                foreach (var cam in g.GetComponentsInChildren<Camera>(true)) cam.transform.localPosition = new Vector3(0f, 0.4f, -2.4f);
                var seeker = g.GetComponent<OpticalSeekerCruiseMissile>();
                foreach (var (field, value) in new[] { ("altitudeTarget", 25f), ("formationSpacing", 35f), ("terminalRange", 2500f), ("armRange", 900f), ("finDelay", 0.8f), ("tangibleDelay", 1.5f), ("guidanceDelay", 0.9f) }) Set(seeker, field, value);
                var sees = g.AddComponent<TargetDetector>();
                foreach (var f in typeof(TargetDetector).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Where(f => !typeof(Delegate).IsAssignableFrom(f.FieldType) && !f.IsInitOnly && f.Name is "part" or "rotators" or "shared" or "maxSpeed")) f.SetValue(sees, f.GetValue(eyes));
                foreach (var (field, value) in new (string, object)[] { ("attachedUnit", missile), ("scanner", g.transform), ("checkInterval", 1.5f), ("alertCheckInterval", 1.5f), ("visualRange", 3500f), ("magnification", 0.6f) }) AccessTools.Field(typeof(TargetDetector), field).SetValue(sees, value);
                g.AddComponent<Wasp>();
            });
            (def.length, def.width, def.height, def.radarSize, def.visibleRange) = (WaspModel.Long, 0.8f, 0.3f, 0.002f, def.visibleRange * 0.15f);
            (info.pK, info.pierceDamage, info.blastDamage, info.armorTierEffectiveness, info.massPerRound, info.costPerRound, info.fireInterval) = (piercing ? 1f : 1.1f, piercing ? 2500f : 350f, piercing ? 4f : 24f, piercing ? 7f : 3f, weight, 0.07f, 0.2f);
            var need = info.targetRequirements;
            (need.minRange, need.maxRange, need.minAlignment, need.minOwnerSpeed, need.maxAltitude, need.minValue) = (1500f, Wasp.Range, 60f, 0f, 100f, 0f);
            info.targetRequirements = need;
            if (piercing) Piercing = info; else Bursting = info;
            var mount = Mount(shelf, "AGM1_single_internal", key + "_internalx3", info, Whole, new[] { new Vector3(0f, -0.04f, 1.49f), new Vector3(0f, -0.04f, 0.23f), new Vector3(0f, -0.04f, -1.03f) }, null, weight * 3f);
            foreach (var one in mount.prefab.GetComponentsInChildren<MountedMissile>(true)) WaspModel.Put(one.gameObject, folded: true);
            return mount;
        }
        internal static WeaponInfo Piercing = null!, Bursting = null!;
        internal static WeaponInfo AntiShip = null!, AntiRadar = null!;
        internal static WeaponInfo Eye = null!;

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
        private static WeaponMount Mount(Transform shelf, string from, string key, WeaponInfo info, Vector3 size, Vector3[] places, (Mesh mesh, Material[] materials)? model = null, float weight = 0f)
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
            if (weight > 0f) (mount.mass, mount.emptyMass) = (weight, 0f);
            Plugin.Register(mount);
            return mount;
        }
    }
}
