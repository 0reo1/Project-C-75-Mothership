// The figures beside a drone in the loadout menu. The game reads them from the weapon's missile, and a drone has none: it called all of them a gun that reaches 4.5 km
// and does no harm, without a price. Here they are those of what the drone carries: the longest reach, the most armour it goes through, the largest charge.
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace MercatorStealthPods
{
    [HarmonyPatch(typeof(AircraftSelectionMenu), nameof(AircraftSelectionMenu.DisplayInfo))]
    internal static class MenuInfoPatch
    {
        private static void Postfix(WeaponMount mount, TMP_Text ___weaponSeeker, TMP_Text ___weaponRange, TMP_Text ___weaponAP, TMP_Text ___weaponHE, TMP_Text ___weaponRCS, TMP_Text ___weaponCost)
        {
            if (mount == null || mount.info == null || Hammerheads.KeyOf(mount.info) == "") return;
            var arms = Deck.Arms(Hammerheads.KeyOf(mount.info)).Where(w => !w.jammer).ToList();
            float reach = arms.Select(w => w.targetRequirements.maxRange).DefaultIfEmpty(0f).Max();
            Missile? Of(WeaponInfo w) => w.weaponPrefab != null ? w.weaponPrefab.GetComponent<Missile>() : null;
            float pierce = arms.Select(w => Of(w) is Missile m ? m.GetPierce() : w.pierceDamage).DefaultIfEmpty(0f).Max(), blast = arms.Select(w => Of(w) is Missile m ? m.GetYield() : w.blastDamage).DefaultIfEmpty(0f).Max();
            ___weaponSeeker.text = "Drone";
            ___weaponRange.text = reach > 0f ? "R: " + UnitConverter.DistanceReading(reach) : "-";
            ___weaponAP.text = pierce > 0f ? $"AP: {pierce:0}" : "-";
            ___weaponHE.text = blast > 0f ? "HE: " + UnitConverter.YieldReading(blast) : "-";
            ___weaponRCS.text = "-";
            ___weaponCost.text = "C: " + UnitConverter.ValueReading(mount.info.costPerRound + mount.emptyCost);
        }
    }
}
