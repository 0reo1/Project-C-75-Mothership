// The game sends out no more aircraft of the computer's for a side than its mission allows: six, as a rule. To it a Hammerhead is such an
// aircraft, so with six of them out that side got hardly any others, and drones that go out again and again kept it that way. Now they don't
// count, whoever flies their Mercator.
// But for one thing: they were also what kept the computer from sending one mothership after the other, which stay up far longer than
// its other aircraft. So the drones of a side's third one, and of those after it, count as before.
// On the host, which sends them all.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace MercatorStealthPods
{
    [HarmonyPatch(typeof(FactionHQ), "DeployAIAircraft")]
    internal static class SideLimitPatch
    {
        /// <summary>So many of the computer's motherships on a side have drones that don't count.</summary>
        internal const int Motherships = 2;

        /// <summary>Just before it looks whether there is room for another. (The list is for nothing else, and what isn't on it can be taken off again.)</summary>
        private static void Prefix(FactionHQ __instance, List<Aircraft> ___activeAIAircraft)
        {
            if (Flight.Flights.Count == 0) return;
            var count = Flight.Flights.Where(f => f != null && f.Mother != null && !f.Mother.disabled && f.Mother.Player == null && f.Mother.NetworkHQ == __instance).Skip(Motherships).ToList();
            ___activeAIAircraft.RemoveAll(a => Flight.Ours(a, out var its) && (its == null || !count.Contains(its)));
        }
    }
}
