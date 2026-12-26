// The Decoy: a Hammerhead that looks like a Mercator. Reflectors in its inner bays give it the Mercator's radar signature, and it is
// seen from as far; so whoever looks for the Mercator sees the Decoy first, which flies some kilometres ahead of it, and shoots at that.
// On the screens of players on the other side it has the Mercator's name and its sign on the map, too (in multiplayer they are told by the
// host which ones). To its own side it is what it is.
// All of that only while it is well away from every Mercator of its side, and from every other Decoy in disguise: just out they would be
// three C-75s on top of each other. Until then it is a Hammerhead, which a radar hardly sees; and it is one again when it comes back, or
// when its Mercator is lost.
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class Disguise
    {
        internal const int Mark = 0x4D56;
        private static readonly AccessTools.FieldRef<Unit, float> Visibility = AccessTools.FieldRefAccess<Unit, float>("visibility");
        private static UnitDefinition? _as, _is;

        /// <summary>
        /// As far from the nearest Mercator the disguise goes on (it flies some 6.5 km ahead of its own), if no other one in disguise is as near
        /// as Apart. It comes off as near as Off to a Mercator, or if another one in disguise is as near as Close: then off one of the two.
        /// </summary>
        internal const float On = 4000f, Apart = 1500f, Off = 2500f, Close = 1000f;

        private sealed class Plain { internal float Rcs, Visibility; }
        private static readonly ConditionalWeakTable<Aircraft, Plain> Worn = new ConditionalWeakTable<Aircraft, Plain>();
        internal static bool Wears(Aircraft drone) => Worn.TryGetValue(drone, out _);

        /// <summary>The host, again and again: on or off, by who else is there. True: it has changed.</summary>
        internal static bool Fit(Aircraft drone)
        {
            float mercator = float.MaxValue, other = float.MaxValue; bool yields = false, on = Wears(drone);
            foreach (var a in UnitRegistry.allAircraft)
            {
                if (a == null || a == drone || a.disabled || a.definition == null || a.NetworkHQ != drone.NetworkHQ) continue;
                float far = Vector3.Distance(a.transform.position, drone.transform.position);
                if (a.definition.jsonKey == Plugin.MercatorKey) mercator = Mathf.Min(mercator, far);
                else if (Wears(a)) { other = Mathf.Min(other, far); yields |= far < Close && a.persistentID.Id < drone.persistentID.Id; }
            }
            bool to = mercator < float.MaxValue && (on ? mercator > Off && !yields : mercator > On && other > Apart);
            Put(drone, to);
            return to != on;
        }

        private static void Put(Aircraft drone, bool on) { if (on) { Wear(drone); Show(drone); } else TakeOff(drone); }

        /// <summary>To radars, and to eyes. (The game sets both when an aircraft is made, and counts its weapons to it.)</summary>
        private static void Wear(Aircraft drone)
        {
            if (!(Mercator() is AircraftDefinition big)) return;
            if (!Wears(drone)) Worn.Add(drone, new Plain { Rcs = drone.RCS, Visibility = Visibility(drone) });
            if (drone.RCS < big.radarSize) drone.RCS = big.radarSize;
            if (Visibility(drone) < big.visibleRange) Visibility(drone) = big.visibleRange;
        }

        internal static void TakeOff(Aircraft drone)
        {
            if (!Worn.TryGetValue(drone, out var plain)) return;
            Worn.Remove(drone);
            (drone.RCS, Visibility(drone)) = (plain.Rcs, plain.Visibility);
            if (drone.definition != _as || _is == null) return;
            ((Unit)drone).definition = _is;
            drone.unitName = _is.unitName;
            Redraw(drone);
        }

        private static AircraftDefinition? Mercator() => Encyclopedia.Lookup.TryGetValue(Plugin.MercatorKey, out var u) ? u as AircraftDefinition : null;

        /// <summary>The host, now and then and whenever one changes: these are Decoys, and whether they are in disguise.</summary>
        internal static void Tell(Aircraft mother, IEnumerable<Drone> decoys)
        {
            var l = decoys.Where(d => d.Craft != null).SelectMany(d => new[] { unchecked((int)d.Craft.persistentID.Id), Wears(d.Craft) ? 1 : 0 }).ToList();
            if (l.Count > 0) mother.RpcRearm(new RearmEventArgs { Rearmer = mother, Stations = l.Prepend(Mark).ToArray() });
        }

        internal static void Hear(int[] s)
        {
            if (Deck.Server) return;                                            // done already
            for (int i = 1; i + 1 < s.Length; i += 2)
                if (UnitRegistry.TryGetUnit(new PersistentID { Id = unchecked((uint)s[i]) }, out var u) && u is Aircraft craft && craft != null) Put(craft, s[i + 1] != 0);
        }

        /// <summary>On the screen of somebody on the other side: a C-75.</summary>
        private static void Show(Aircraft drone)
        {
            if (!GameManager.GetLocalHQ(out var mine) || mine == null || drone.NetworkHQ == mine || !(Mercator() is AircraftDefinition big) || drone.definition == _as) return;
            if (_as == null)
            {
                _is = drone.definition;
                _as = Object.Instantiate(drone.definition);
                (_as.name, _as.hideFlags) = (drone.definition.name, HideFlags.HideAndDontSave);
                (_as.unitName, _as.bogeyName, _as.code, _as.mapIcon, _as.mapIconSize, _as.friendlyIcon, _as.hostileIcon, _as.iconSize) = (big.unitName, big.bogeyName, big.code, big.mapIcon, big.mapIconSize, big.friendlyIcon, big.hostileIcon, big.iconSize);
            }
            ((Unit)drone).definition = _as;
            drone.unitName = big.unitName;
            Redraw(drone);
        }

        /// <summary>Its sign on the map and in the HUD, if it has been seen already.</summary>
        private static void Redraw(Aircraft drone)
        {
            var map = SceneSingleton<DynamicMap>.i;
            if (map != null && map.TryGetIcon(drone, out var icon))
            {
                icon.iconImage.sprite = drone.definition.mapIcon;
                // (one that is picked as a target has its picture and its code in the list and on the map from then)
                if (map.selectedIcons.Contains(icon) && SceneSingleton<TargetListSelector>.i is TargetListSelector list && list != null && !list.CheckExclusions(drone)) { map.DeselectIcon(drone); map.SelectIcon(drone); }
            }
            var hud = SceneSingleton<CombatHUD>.i;
            if (hud != null && hud.TryGetMarker(drone, out var marker) && marker != null) FactionIcon?.Invoke(marker, null);
        }
        private static readonly System.Reflection.MethodInfo? FactionIcon = AccessTools.Method(typeof(HUDUnitMarker), "SetFactionIcon");

        /// <summary>What it is, for the books.</summary>
        internal static UnitDefinition Real(UnitDefinition d) => d != null && d == _as ? _is! : d!;
    }

    /// <summary>A host that plays for the other side sees a C-75, too, but counts a Hammerhead: units there are and units lost.</summary>
    [HarmonyPatch]
    internal static class DecoyBooksPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() =>
            new[] { "NewUnit", "TransferOut", "LostUnit" }.Select(n => (System.Reflection.MethodBase)AccessTools.Method(typeof(MissionStatsTracker), n)).Where(m => m != null);
        private static void Prefix(Unit unit, ref UnitDefinition? __state)
        {
            if (unit == null || unit.definition == null || Disguise.Real(unit.definition) == unit.definition) return;
            (__state, unit.definition) = (unit.definition, Disguise.Real(unit.definition));
        }
        private static void Finalizer(Unit unit, UnitDefinition? __state) { if (__state != null && unit != null) unit.definition = __state; }
    }

    [HarmonyPatch(typeof(FactionHQ), nameof(FactionHQ.AddSupplyUnit))]
    internal static class DecoySupplyPatch
    {
        private static void Prefix(ref UnitDefinition unitDefinition) => unitDefinition = Disguise.Real(unitDefinition);
    }
}
